using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // Timed strikes and ball reception. A strike is requested, winds up for a known number of ticks and
    // launches the ball only if the ball is at the striking boot (head, hands) at the contact tick.
    public sealed partial class Match
    {
        // Expected-goal model of an unobstructed strike from (distance to goal line, lateral offset).
        // Calibrated so an open shot from the penalty spot is ~0.35, from 20 m ~0.11 and from 25 m ~0.06.
        public static float Quality(float distance, float lateral, float composure)
        {
            float x = Max(.01f, distance);
            float angle = Atan2(2 * Post * x, x * x + lateral * lateral - Post * Post);
            if (angle < 0) angle += PI;
            float range = Sqrt(x * x + lateral * lateral);
            return Math.Clamp(.95f * (1 - Exp(-1.6f * angle)) * Exp(-.09f * Max(0, range - 5) - .07f * Max(0, range - 18)) * composure, .003f, .9f);
        }

        // Shot value from a point for a team: geometry, defenders inside the shooting cone and the keeper's position.
        public float Xg(V ball, int team, float composure = 1)
        {
            int dir = Direction(team);
            V goal = new V(dir * End, 0), to = goal - ball;
            float dist = Len(to);
            float xg = Quality(End - ball.X * dir, Abs(ball.Y), composure);
            if (dist < .5f) return xg;
            V axis = to / dist;
            for (int p1 = 0; p1 < 22; p1++)
            {
                var o = Players[p1];
                if (o.SentOff || o.Team == team || o.Keeper) continue;
                V v = o.P - ball;
                float along = V.Dot(v, axis);
                if (along < .25f || along > dist) continue;
                float lateral = Abs(Cross2(axis, v)), cone = Post * along / dist + .32f;
                if (lateral > cone) continue;
                // A body close to the shooter covers most of the cone; one near the goal covers little.
                float cover = Math.Clamp(.62f / cone, 0, 1) * (1 - lateral / cone * .6f);
                xg *= 1 - Math.Clamp(cover * .85f, 0, .9f);
            }
            var keeper = Players[(1 - team) * 11];
            if (!keeper.SentOff)
            {
                V angle = Unit(Unit(ball - goal - new V(0, Post)) + Unit(ball - goal + new V(0, Post)));
                V ideal = goal + angle * Math.Clamp(dist * .18f, 1, 6);
                xg *= 1 + .4f * Math.Clamp(Dist(keeper.P, ideal) / 2.5f, 0, 1.5f);
            }
            return Math.Clamp(xg, .002f, .92f);
        }

        static Kick KindFor(Act act) => act switch
        {
            Act.Shoot => Kick.Shot,
            Act.Through => Kick.Through,
            Act.Loft => Kick.Loft,
            Act.Cross => Kick.Cross,
            _ => Kick.Pass
        };

        static Touch TouchFor(Kick k) => k switch
        {
            Kick.Shot or Kick.Volley or Kick.Punt or Kick.Clear => Touch.Laces,
            Kick.Header => Touch.Header,
            _ => Touch.Instep
        };

        // Foot choice: the stronger foot unless the ball sits on the other side or the target is across the body.
        static int ChooseFoot(Player p, V face, V ballRel, V toTarget)
        {
            float s = (p.Foot == 1 ? 1 : -1) * (.35f + .9f * (1 - p.WeakFoot));
            s -= Cross2(face, ballRel) * 3.2f;
            s += Cross2(face, Unit(toTarget)) * 1.1f;
            return s >= 0 ? 1 : 0;
        }

        // Direction a strike will travel, chosen when it starts so the body can turn toward it.
        V KickDirection(Player p, Kick kind, Command cmd, bool human)
        {
            int dir = Direction(p.Team);
            if (kind is Kick.Shot or Kick.Volley || (kind == Kick.Header && cmd.Action == Act.Shoot))
                return Unit(new V(dir * End, human ? cmd.Move.Y * 2.5f : 0) - Ball.P);
            if (!human && p.PlanTarget >= 0) return Unit(p.PlanDest - Ball.P);
            if (kind is Kick.Clear or Kick.Punt) return Unit(new V(dir, 0));
            if (human)
            {
                int id = Choose(p, cmd.Move, true, cmd.Power);
                if (cmd.Assist == Assist.Manual || id < 0) return cmd.Move == default ? p.Face : Unit(cmd.Move);
                return Unit(Players[id].P - Ball.P);
            }
            return p.Face;
        }

        void RequestKick(Player p, Command cmd, bool human)
        {
            if (p.Keeper && p.Slide > 0) return;
            bool own = Carrier == p.Id && Dist(p.P, Ball.P) < 2.4f;
            if (p.Cooldown > 0 && !own)
            {
                p.Intent = cmd; p.IntentUntil = Tick + 40;
                return;
            }
            Kick kind = KindFor(cmd.Action);
            if (p.Holding) kind = kind is Kick.Shot or Kick.Loft or Kick.Cross ? (p.Keeper ? Kick.Punt : Kick.Throw) : p.Keeper ? Kick.Throw : Kick.Throw;
            if (own)
            {
                float power = human ? cmd.Power : p.PlanPower;
                StartKick(p, kind, cmd, human, Tick + WindUp(kind, power));
                return;
            }
            // One-touch: meet a ball that is on its way, if it can be reached with a full wind-up.
            if (Carrier >= 0 && Players[Carrier].Team == p.Team) return;
            int minWind = kind == Kick.Shot ? 14 : 11;
            V aimDir = KickDirection(p, kind, cmd, human);
            int k = FindStrike(p, ref kind, cmd, minWind, aimDir == default ? p.Face : aimDir);
            if (k > 0)
            {
                bool incoming = Receiver == p.Id || (passer >= 0 && passer / 11 == p.Team);
                if (incoming) Teams[p.Team].OneTouch++;
                StartKick(p, kind, cmd, human, Tick + k);
            }
            else { p.Intent = cmd; p.IntentUntil = Tick + 50; }
        }

        // First tick at which the ball can be met with the requested technique, or -1.
        int FindStrike(Player p, ref Kick kind, Command cmd, int minWind, V aimDir)
        {
            var b = Ball;
            float speed = Len(p.Velocity);
            for (int k = 1; k <= 78; k++)
            {
                b.Step();
                if (k < minWind) continue;
                Kick at = b.H > 1.3f ? Kick.Header : b.H > .36f ? Kick.Volley : kind;
                if (at == Kick.Header && b.H > 2.75f) continue;
                // Don't commit to a ball that would require reversing momentum faster
                // than the 22 m/s² acceleration used by KickMotion.
                // The body turns toward the strike direction at the wind-up turn rate (see KickMotion).
                float turnAngle = Atan2(Cross2(p.Face, aimDir), V.Dot(p.Face, aimDir));
                V face = Unit(Rotate(p.Face, Math.Clamp(turnAngle, -8 * Dt * k, 8 * Dt * k)));
                int foot = ChooseFoot(p, p.Face, Ball.P - p.P, aimDir);
                V need = b.P - ContactPoint(default, face, foot, at);
                float t = k * Dt, run = Dist(p.P, need);
                float can = Min(p.Pace, speed + 6 * t) * t + .12f;
                if (run <= can && Dist(p.P+p.Velocity*t,need) <= 11*t*t+.14f)
                {
                    kind = at;
                    return k;
                }
            }
            return -1;
        }

        void StartKick(Player p, Kick kind, Command cmd, bool human, int strike)
        {
            p.KickKind = kind;
            p.KickStart = Tick;
            p.KickStrike = strike;
            p.KickAct = cmd.Action;
            p.KickPower = human ? cmd.Power : p.PlanPower;
            p.KickHuman = human;
            p.KickAim = cmd.Move;
            p.KickAssist = cmd.Assist;
            p.KickGiveGo = human && cmd.Jockey && kind is Kick.Pass or Kick.Through;
            p.KickDir = KickDirection(p, kind, cmd, human);
            if (p.KickDir == default) p.KickDir = p.Face;
            V rel = Ball.P - p.P;
            p.KickFoot = kind is Kick.Header or Kick.Throw ? p.Foot : ChooseFoot(p, p.Face, rel, p.KickDir);
            p.IntentUntil = -1;
        }

        // Body during the wind-up: decelerate into the strike, turn toward its direction and plant beside the ball.
        void KickMotion(Player p, Command order)
        {
            int k = Math.Max(0, p.KickStrike - Tick);
            bool own = Carrier == p.Id;
            if (!own && Carrier >= 0)
            {
                // Someone else took the ball: abandon the strike.
                p.KickKind = Kick.None;
                p.Cooldown = 12;
                Teams[p.Team].Whiffs++;
                p.Move(order, Ball.P);
                return;
            }
            float angle = Atan2(Cross2(p.Face, p.KickDir), V.Dot(p.Face, p.KickDir));
            float turn = Dt * (own ? 11f : 8f);
            p.Face = Unit(Rotate(p.Face, Math.Clamp(angle, -turn, turn)));
            if (own)
            {
                float approach = p.KickKind is Kick.Shot ? 5.2f : p.KickKind is Kick.Throw or Kick.Punt ? 1.6f : 3.8f;
                if (setPiece) approach = p.KickKind is Kick.Shot or Kick.Cross or Kick.Loft ? 2.4f : 1.2f;
                V want = p.Face * Min(approach, Max(Len(p.Velocity), setPiece ? approach : 0));
                p.Velocity += Limit(want - p.Velocity, 14 * Dt);
            }
            else
            {
                // Meet the ball: steer so the contact point coincides with the ball at the strike tick.
                var b = Ball.After(k);
                V face = Unit(Rotate(p.Face, Math.Clamp(angle, -turn * k, turn * k)));
                V need = b.P - (ContactPoint(default, face, p.KickFoot, p.KickKind));
                V want = Limit((need - p.P) / Max(1, k) / Dt, p.Pace);
                p.Velocity += Limit(want - p.Velocity, 22 * Dt);
            }
            p.Advance(Dt);
            p.P += p.Velocity * Dt;
            p.P.X = Math.Clamp(p.P.X, -End - 1.5f, End + 1.5f);
            p.P.Y = Math.Clamp(p.P.Y, -Side - 1.5f, Side + 1.5f);
            p.Cooldown--;
        }

        // In possession during a wind-up the ball is rolled onto the contact point by the last touch.
        void GuideBall(Player p)
        {
            if (p.Holding) { HoldBall(p); return; }
            int k = Math.Max(1, p.KickStrike - Tick);
            float angle = Atan2(Cross2(p.Face, p.KickDir), V.Dot(p.Face, p.KickDir));
            V face = Unit(Rotate(p.Face, Math.Clamp(angle, -9 * Dt * k, 9 * Dt * k)));
            V contact = ContactPoint(p.P + p.Velocity * (k * Dt), face, p.KickFoot, p.KickKind);
            V v = (contact - Ball.P) / (k * Dt);
            Ball.Velocity = Limit(v, 11);
            Ball.P += Ball.Velocity * Dt;
            Ball.H = R;
            Ball.Lift = 0;
            Ball.Spin *= .9f;
        }

        void Strike(Player p)
        {
            var kind = p.KickKind;
            bool own = Carrier == p.Id;
            V contact = ContactPoint(p.P, p.Face, p.KickFoot, kind);
            float miss = Dist(Ball.P, contact);
            bool height = kind switch
            {
                Kick.Header => Ball.H is > 1.15f and < 2.8f,
                Kick.Volley => Ball.H is > .2f and < 1.55f,
                Kick.Throw or Kick.Punt => p.Holding,
                _ => Ball.H < .5f
            };
            if (!own && (miss > (kind is Kick.Volley or Kick.Header ? .55f : .45f) || !height))
            {
                Tactics(p, $"MISS {kind} miss {miss:F2} ballH {Ball.H:F2} own {own} speed {Len(Ball.Velocity):F1} last {Last} carrier {Carrier}");
                // Swing and miss: the animation plays out without contact.
                p.KickKind = Kick.None;
                p.Cooldown = 16;
                Teams[p.Team].Whiffs++; Teams[p.Team].Misses++;
                return;
            }
            if ((offside & (1 << p.Id)) != 0)
            {
                p.KickKind = Kick.None;
                Restart(Phase.FreeKick, 1 - p.Team, Ball.P);
                return;
            }
            // Physical contact: the ball centre is at the boot (or head or hands) at this tick.
            // A possession strike was rolled onto the boot by GuideBall, so the residual here is millimetres.
            if (own && kind is not (Kick.Throw or Kick.Punt)) { Ball.P = contact; Ball.H = R; }

            V strikeBall = Ball.P; float strikeH = Ball.H;
            LaunchBall(p, kind);
            float contactH = kind switch { Kick.Header => 1.75f, Kick.Throw or Kick.Punt => Ball.H, Kick.Volley => Ball.H, _ => R };
            Contacted?.Invoke(new ContactEvent(Tick, p.Id, kind, false, kind is Kick.Throw or Kick.Punt ? Ball.P : contact, contactH,
                strikeBall, strikeH, p.Face, Unit(Ball.Velocity), p.KickFoot));
            p.KickKind = Kick.None;
            p.KickResult = 0;
        }

        void LaunchBall(Player p, Kick kind)
        {
            int t = p.Team, dir = Direction(t);
            var stats = Teams[t];
            bool human = p.KickHuman;
            if (passer >= 0 && passer != p.Id && passer / 11 == t) stats.Completed++;
            int previous = Last;
            Carrier = -1;
            Last = p.Id;
            Receiver = passer = shooter = -1;
            offside = 0;
            var origin = restartKind; restartKind = Phase.Play;
            setPiece = false;
            p.Holding = false;
            Selected[t] = p.Id;
            p.LastAction = Tick;
            p.Contact = TouchFor(kind);
            p.Cooldown = FollowThrough(kind);
            p.Decision = Tick + 40;
            float pressure = Max(0, 1 - Space(t, p.P) / 4);
            V goal = new V(dir * End, 0), toGoal = goal - Ball.P;
            float distance = Len(toGoal);
            float execution = human ? 1 : .8f + .1f * Level[t];
            bool weak = p.KickFoot != p.Foot && kind is not (Kick.Header or Kick.Throw);
            float composure = execution * p.Skill * p.Balance * (weak ? .78f + .22f * p.WeakFoot : 1)
                * (1 - .34f * pressure) * (kind == Kick.Volley ? .86f : kind == Kick.Header ? .82f : 1)
                * (1 - .1f * Len(p.Velocity) / 8);
            bool shot = kind == Kick.Shot || (kind is Kick.Volley or Kick.Header && p.KickAct == Act.Shoot);
            if (shot)
            {
                float xg = Xg(Ball.P, t, composure);
                stats.Shots++;
                stats.Xg += xg;
                stats.ShotDistance += distance;
                if (InBox(Ball.P, dir)) stats.ShotsInBox++;
                if (distance > 20) stats.LongShots++;
                if (kind == Kick.Header) stats.Headers++;
                if (kind == Kick.Volley) stats.Volleys++;
                shooter = p.Id;
                shotTick = Tick;
                var keeper = Players[(1 - t) * 11];
                // Aim: the stick picks a side; otherwise aim for the side the keeper leaves open.
                float aim = human && Abs(p.KickAim.Y) > .15f ? Math.Clamp(p.KickAim.Y, -1, 1) * 3.1f
                    : (keeper.P.Y - Ball.P.Y * .12f > 0 ? -3.05f : 3.05f);
                // Compare shooting corridors at the predicted time of interception.
                if(Quick && !human && kind!=Kick.Header){
                    float bestLane=float.NegativeInfinity;
                    for(int lane=0;lane<3;lane++){
                        float y=lane==0?-2.65f:lane==1?0:2.65f;
                        V ray=toGoal+new V(0,y);
                        float clearance=3;
                        for(int i=0;i<22;i++){
                            var defender=Players[i];
                            if(defender.Team==t || defender.SentOff)continue;
                            V rel=defender.P-Ball.P;
                            float fraction=V.Dot(rel,ray)/Max(.01f,ray.LengthSquared());
                            if(fraction<=0 || fraction>1) continue;
                            var drift=defender.Velocity*Min(.28f,distance*fraction/24);
                            float margin=Len(rel+drift-ray*fraction)-(defender.Keeper?.8f:.36f);
                            clearance=Min(clearance,margin);
                        }
                        float value=clearance+.32f*Min(2,Abs(y-keeper.P.Y))-.1f*Abs(y);
                        if(value>bestLane){bestLane=value;aim=y;}
                    }
                }
                float spread = (2.0f + distance * .2f) * (1.65f - composure)
                    * (human ? .43f : Level[t] switch { 0 => .72f, 1 => .55f, 2 => .43f, _ => .36f });
                float error = Math.Clamp((Rand() + Rand() + Rand() - 1.5f) * 2 * spread, -Post * 2.2f, Post * 2.2f);
                error *= Min(1.3f, distance / Max(1, Abs(toGoal.X)));
                float power = human ? p.KickPower : Math.Clamp(.45f + .3f * composure + Max(0, distance - 14) * .02f, 0, 1);
                float speed = kind == Kick.Header ? 12 + 6 * power : 16 + power * 10 + composure * 3 + (kind == Kick.Volley ? 2 : 0);
                Ball.Velocity = Unit(toGoal + new V(0, aim + error)) * speed + p.Velocity * .15f;
                Ball.Lift = kind == Kick.Header ? (Ball.H > 1.9f ? -2.5f : 0) + (Rand() - .5f) * 2
                    : Max(.2f, distance * .13f + (human ? Max(0, power - .82f) * 22 : 0) + (Rand() - .5f) * 2.2f + (kind == Kick.Volley ? 1.5f : 0));
                Ball.Spin = (Rand() - .5f) * 8 + aim * .6f;
                // Count shots whose flight crosses the goal mouth, including lift, drag and spin.
                var probe = Ball;
                for (int i = 0; i < 180; i++)
                {
                    probe.Step();
                    if (dir * probe.P.X < End) continue;
                    if (Abs(probe.P.Y) < Post && probe.H < Bar) stats.ShotsOnTarget++;
                    break;
                }
                return;
            }

            // Passing family: destination, technique and pace.
            int id = -1;
            V dest;
            bool air = kind is Kick.Loft or Kick.Cross or Kick.Punt or Kick.Clear;
            if (!human && p.PlanTarget >= 0 && p.PlanTarget / 11 == t && !Players[p.PlanTarget].SentOff)
            {
                id = p.PlanTarget;
                var q = Players[id];
                // Lead a moving receiver by the flight time.
                float flight = Dist(Ball.P, p.PlanDest) / (air ? 18 : 15);
                dest = p.PlanAct == Act.Through || kind == Kick.Cross ? p.PlanDest : Lerp(p.PlanDest, q.P + q.Velocity * flight, .6f);
            }
            else if (kind is Kick.Clear or Kick.Punt && !human)
            {
                id = Choose(p, new V(dir, 0), false);
                dest = id >= 0 ? Players[id].P + new V(dir * 6, 0) : Ball.P + new V(dir * 45, 0);
            }
            else
            {
                V aimDir = p.KickAim == default ? p.Face : Unit(p.KickAim);
                bool manual = human && p.KickAssist == Assist.Manual;
                id = manual ? -1 : Choose(p, human ? p.KickAim : aimDir, human, p.KickPower);
                if (id >= 0 && human && p.KickAssist == Assist.Semi && p.KickAim != default
                    && V.Dot(Unit(Players[id].P - Ball.P), aimDir) < .93f) id = -1;
                if (id >= 0)
                {
                    var q = Players[id];
                    dest = q.P + q.Velocity * .4f;
                    if (kind == Kick.Through) dest = ThroughSpace(p, q, human ? p.KickPower : .5f);
                    if (kind == Kick.Cross) dest = new V(dir * 44, Math.Clamp(q.P.Y, -6, 6));
                }
                else
                {
                    // Pass into space along the stick: the hold sets the distance.
                    float reach = kind == Kick.Throw ? 8 + 16 * p.KickPower : kind == Kick.Punt ? 55 : air ? 18 + 32 * p.KickPower : 6 + 30 * p.KickPower;
                    dest = Ball.P + aimDir * reach;
                    if (kind == Kick.Cross) dest = new V(dir * 44, Ball.P.Y * .2f);
                }
            }
            dest = new V(Math.Clamp(dest.X, -End + .5f, End - .5f), Math.Clamp(dest.Y, -Side + .5f, Side - .5f));
            V delta = dest - Ball.P;
            float d = Len(delta);
            float residual = kind == Kick.Through ? 5.5f + 3 * (human ? p.KickPower : .5f) : 5 + (human ? 3 * p.KickPower : 2);
            float launch = kind switch
            {
                Kick.Throw => Max(7, Sqrt(d * Gravity * .9f)),
                Kick.Punt => Max(18, Sqrt(d * 10.5f)),
                _ when air => Max(11, Sqrt(d * 12)),
                _ => Launch(d, residual)
            };
            // The boot can only send the ball within about 75 degrees of where the body faces (inside or outside of the foot).
            if (kind is not (Kick.Throw or Kick.Punt) && delta.LengthSquared() > .01f)
            {
                float off = Atan2(Cross2(p.Face, delta), V.Dot(p.Face, delta));
                if (Abs(off) > 1.3f) { delta = Rotate(p.Face, Sign(off) * 1.3f) * Len(delta); composure *= .8f; }
            }
            float err = (Rand() - .5f) * (.04f + .17f * (1 - composure)) * (human ? .45f : 1);
            Ball.Velocity = Rotate(Unit(delta), err) * Min(30, launch);
            if (kind == Kick.Throw)
            {
                Ball.H = p.Keeper ? 1.5f : 2.0f;
                Ball.Lift = d * 4.2f / Max(7, launch) - (p.Keeper ? 1.5f : 0);
            }
            else if (kind == Kick.Punt) { Ball.H = .5f; Ball.Lift = d * 4.9f / launch; }
            else Ball.Lift = air ? d * 5.3f / launch : kind == Kick.Header ? 1.5f : 0;
            Ball.Spin = air ? 8 * Sign(Cross2(p.Face, delta)) : 0;
            if (origin is not (Phase.Throw or Phase.Corner or Phase.GoalKick))
            {
                float line = Line(t);
                for (int p2 = 0; p2 < 22; p2++)
                {
                    var mate = Players[p2];
                        if (!mate.SentOff && mate.Team == t && mate.Id != p.Id && mate.P.X * dir > line) offside |= 1 << mate.Id;
                }
            }
            through = kind == Kick.Through;
            if (id >= 0) Receiver = Selected[t] = id;
            passer = p.Id;
            stats.Attempts++;
            if (kind == Kick.Cross) stats.Crosses++;
            if (kind == Kick.Through) stats.Throughs++;
            // Give-and-go: the passer bursts forward for the return ball.
            if (p.KickGiveGo || (!human && p.PlanAct == Act.Pass && giveGo == p.Id))
            {
                p.RunUntil = Tick + 200;
                p.RunTarget = new V(Math.Clamp(p.P.X + dir * 16, -End + 3, End - 6), p.P.Y * .7f);
                giveGoFrom[t] = p.Id; giveGoUntil[t] = Tick + 240;
                stats.GiveAndGo++;
            }
            p.PlanTarget = -1;
        }
        void Tactics(Player p, string text) => Log?.Invoke($"t{Tick} p{p.Id} {text}");
        int giveGo = -1;
        int[] giveGoFrom = { -1, -1 }, giveGoUntil = { 0, 0 };

        // A through ball is played into the space ahead of the runner, short of the keeper.
        V ThroughSpace(Player p, Player q, float power)
        {
            int dir = Direction(p.Team);
            V run = Unit(q.Velocity + new V(dir * 3.5f, 0));
            V best = q.P + run * 6;
            float bestScore = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                V spot = q.P + run * (4 + 3 * i + 4 * power);
                spot.X = dir * Min(spot.X * dir, End - 7);
                float d = Dist(Ball.P, spot);
                float safe = PassSafety(p, spot, Launch(d, 3), false, q.Id);
                float score = safe * Threat(spot, p.Team);
                if (score > bestScore) { bestScore = score; best = spot; }
            }
            return best;
        }

        // Loose ball: the nearest player who can legally play it brings it under control, heads, chests or blocks it.
        void Loose(Command? home, Command? away)
        {
            int hit = -1;
            float best = float.MaxValue;
            for (int p3 = 0; p3 < 22; p3++)
            {
                var p = Players[p3];
                if (p.SentOff || p.Cooldown > 0 || p.Slide > 0 || p.Kicking(Tick)) continue;
                if (p.Id == Last && Tick - p.LastAction < 30 && p.Contact != Touch.Control && p.Contact != Touch.Chest) continue;
                float d = V.DistanceSquared(p.P, Ball.P);
                bool hands = Hands(p);
                // Standing hands: generous for slow balls, tight for a struck shot the keeper has to react to.
                float reach = hands ? (p.Rushing ? 1.3f : Len(Ball.Velocity) > 16 ? .45f : 1.0f) : p.Id == Receiver ? .85f : .68f;
                float top = hands ? 2.6f : 1.95f;
                if (Ball.H > top || d > reach * reach || d >= best) continue;
                best = d;
                hit = p.Id;
            }
            if (hit < 0) return;
            var r = Players[hit];
            bool human = hit == Selected[r.Team] && (r.Team == 0 ? home : away).HasValue;
            Receive(r, orders[hit], human);
        }

        void Receive(Player p, Command cmd, bool human)
        {
            int t = p.Team, dir = Direction(t);
            if ((offside & (1 << p.Id)) != 0)
            {
                Restart(Phase.FreeKick, 1 - t, Ball.P);
                return;
            }
            var stats = Teams[t];
            float speed = Len(Ball.Velocity);
            bool hands = Hands(p) && Last / 11 != t;
            bool fresh = Last != p.Id;
            if (passer >= 0 && passer != p.Id && passer / 11 == t) stats.Completed++;
            else if (passer >= 0 && passer / 11 != t) stats.Interceptions++;
            bool wasShot = shooter >= 0;
            Last = p.Id;
            Receiver = passer = shooter = -1; offside = 0;
            restartKind = Phase.Play;
            Selected[t] = p.Id;
            p.LastAction = Tick;
            float pressure = Max(0, 1 - Space(t, p.P) / 4);
            if (hands)
            {
                // A keeper gathers the ball into his hands: a save if it was a shot.
                if (wasShot) stats.Saves++;
                bool hold = speed < 22 || Rand() < .4f;
                // Standing save: the hands go to the ball within arm's reach of the body.
                V reachTo = Ball.P - p.P;
                RecordSave(p, hold, p.P + Limit(reachTo, .95f), Math.Clamp(Ball.H, .2f, 2.3f));
                p.Contact = Touch.Save;
                p.Cooldown = hold ? 0 : 18;
                if (hold)
                {
                    stats.Catches++;
                    p.Holding = true;
                    p.HoldTick = Tick;
                    Carrier = p.Id;
                    p.Decision = Tick + 140 + (int)(Rand() * 120);
                    HoldBall(p);
                }
                else
                {
                    stats.Parries++;
                    float side = Ball.P.Y - p.P.Y >= 0 ? 1 : -1;
                    Ball.Velocity = Unit(new V(dir, side * 1.6f)) * Math.Clamp(speed * .3f, 5, 9);
                    Ball.Lift = 2.5f;
                }
                return;
            }
            // Time on the ball: a receiver in space settles and looks up before choosing; a pressed one acts quickly.
            if (fresh) p.Decision = Tick + (human ? 0 : (int)((14 + 10 * (3 - Level[t])) + Rand() * 22 + Math.Min(Space(t, p.P), 8) * 7 + (Quick ? 0 : 60 + Rand() * 90)));
            if (speed > 18 && fresh)
            {
                // A fast ball into a body is a block, not a controlled touch.
                p.Contact = Touch.Block;
                stats.Blocks++;
                p.Cooldown = 22;
                Ball.Velocity = Reflect(Ball.Velocity, Unit(Ball.P - p.P)) * .38f + p.Velocity * .25f;
                Ball.Lift = Rand() * 3;
                return;
            }
            if (Ball.H > 1.55f)
            {
                // Unplanned header: nod it on toward the attacking direction or away from goal.
                p.Contact = Touch.Header;
                p.Cooldown = 30;
                V away = Unit(new V(dir * 2, (Rand() - .5f) * 2));
                Ball.Velocity = away * Math.Clamp(speed * .5f + 4, 6, 12);
                Ball.Lift = 2 + Rand() * 2;
                return;
            }
            // First touch: cushion it, or push it into space along the stick. Pressure and pace make it heavier.
            V intent = human ? cmd.Move : FirstTouchDirection(p);
            bool push = intent.LengthSquared() > .1f;
            V along = push ? Unit(intent) : p.Face;
            float lead = !push ? .45f : human ? (cmd.Sprint ? 2.3f : 1.1f) : 1.0f;
            float quality = Math.Clamp(p.Skill * (1 - .45f * pressure) * (1 - Max(0, speed - 8) / 30) * (Ball.H > .5f ? .85f : 1), .2f, 1);
            V aim = p.P + p.Velocity * .3f + along * lead;
            V roll = (aim - Ball.P) / .3f;
            float sloppy = (1 - quality) * (Rand() - .5f) * 1.6f;
            Ball.Velocity = Limit(Rotate(roll, sloppy) * (1 + (1 - quality) * (Rand() - .3f)), 12);
            p.Contact = Ball.H > .84f ? Touch.Chest : Touch.Control;
            if (Ball.H > R) { Ball.Lift = -1.5f; Ball.H = Min(Ball.H, .9f); } else Ball.Lift = 0;
            Ball.Spin *= .2f;
            Carrier = p.Id;
            p.Target = p.P + (push ? along : new V(dir, 0)) * 2;
            p.TouchTick = Tick;
            p.TouchKind = 3;
            p.TouchFoot = Cross2(p.Face, Ball.P - p.P) > 0 ? 0 : 1;
            p.Cooldown = 6;
            stats.FirstTouches++;
        }
    }
}
