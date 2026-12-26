using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // Timed strikes: shots, passes, headers and throws. A strike is requested, winds up for a known number of ticks and
    // launches the ball only if the ball is at the striking boot (head, hands) at the contact tick.
    public sealed partial class Match
    {
        static Kick KindFor(Act act) => act switch
        {
            Act.Shoot => Kick.Shot,
            Act.Through => Kick.Through,
            Act.Loft => Kick.Loft,
            Act.Cross => Kick.Cross,
            _ => Kick.Pass
        };

        // A chipped or threaded and chipped through ball flies like a loft and lands in the runner's path.
        static Kick KindFor(in Command c) => c.Action == Act.Through && c.Style is Style.Chip or Style.Power ? Kick.Loft : KindFor(c.Action);

        static Touch TouchFor(Kick k) => k switch
        {
            Kick.Shot or Kick.Volley or Kick.Punt => Touch.Laces,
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
            if (kind == Kick.Punt) return Unit(new V(dir, 0));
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
            // From his own half nobody shoots: he clears it.
            if (human && cmd.Action == Act.Shoot && !p.Holding && Ball.P.X * Direction(p.Team) < -8) (cmd.Action, cmd.Style, cmd.Power) = (Act.Loft, Style.Driven, Max(cmd.Power, .75f));
            Kick kind = KindFor(cmd);
            if (p.Holding) kind = kind is Kick.Shot or Kick.Loft or Kick.Cross ? (p.Keeper ? Kick.Punt : Kick.Throw) : Kick.Throw;
            if (own)
            {
                float power = human ? cmd.Power : p.PlanPower;
                StartKick(p, kind, cmd, human, Tick + WindUp(kind, power, cmd.Style));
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
                if (at == Kick.Header && b.H > 2.45f + .12f * p.Is(Stat.Jumping)) continue;
                // He does not commit to a ball for which his last steps cannot turn his run in time (see KickMotion). The body turns toward the strike direction at the wind-up turn rate (see KickMotion).
                float turnAngle = Turn(p.Face, aimDir);
                V face = Unit(Rotate(p.Face, Math.Clamp(turnAngle, -8 * Dt * k, 8 * Dt * k)));
                int foot = ChooseFoot(p, p.Face, Ball.P - p.P, aimDir);
                V need = b.P - ContactPoint(default, face, foot, at);
                float t = k * Dt, run = Dist(p.P, need);
                float can = p.Reach(speed, t) + .12f;
                if (run <= can && Dist(p.P + p.Velocity * t, need) <= .5f * Stretch * t * t + .16f)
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
            p.KickGiveGo = human && (cmd.Jockey || cmd.GiveGo) && kind is Kick.Pass or Kick.Through;
            p.KickStyle = cmd.Style;
            p.KickDir = KickDirection(p, kind, cmd, human);
            if (p.KickDir == default) p.KickDir = p.Face;
            if (kind is Kick.Shot or Kick.Cross) p.KickFeint = Rand() - Rand();
            V rel = Ball.P - p.P;
            p.KickFoot = kind is Kick.Header or Kick.Throw ? p.Foot : ChooseFoot(p, p.Face, rel, p.KickDir);
            p.IntentUntil = -1;
        }

        // Body during the wind-up: decelerate into the strike, turn toward its direction and plant beside the ball.
        void KickMotion(Player p, Command order)
        {
            int k = Math.Max(0, p.KickStrike - Tick);
            bool own = Carrier == p.Id;
            if (p.KickHuman && Restyle(p, order, k, own)) return;
            if (!own && Carrier >= 0)
            {
                // Someone else took the ball: abandon the strike.
                p.KickKind = Kick.None;
                p.Cooldown = 12;
                Teams[p.Team].Whiffs++;
                p.Move(order, Ball.P);
                return;
            }
            float angle = Turn(p.Face, p.KickDir);
            float turn = Dt * (own ? 11f : 8f);
            p.Face = Unit(Rotate(p.Face, Math.Clamp(angle, -turn, turn)));
            if (own && !RunsUp)
            {
                float approach = p.KickKind is Kick.Shot ? 5.2f : p.KickKind is Kick.Throw or Kick.Punt ? 1.6f : 3.8f;
                if (setPiece) approach = p.KickKind is Kick.Shot or Kick.Cross or Kick.Loft ? 2.4f : 1.2f;
                V want = p.Face * Min(approach, Max(Len(p.Velocity), setPiece ? approach : 0));
                p.Velocity += Limit(want - p.Velocity, Studs * Dt);
            }
            else
            {
                // Meet the ball: steer so the contact point coincides with the ball at the strike tick.
                var b = own ? Ball : Ball.After(k);
                V face = Unit(Rotate(p.Face, Math.Clamp(angle, -turn * k, turn * k)));
                V need = b.P - (ContactPoint(default, face, p.KickFoot, p.KickKind));
                V want = Limit((need - p.P) / Max(1, k) / Dt, p.Pace);
                p.Velocity += Limit(want - p.Velocity, Stretch * Dt);
            }
            p.Advance(Dt);
            p.Travel();
            p.Cooldown--;
        }

        // In possession during a wind-up the ball is rolled onto the contact point by the last touch.
        void GuideBall(Player p)
        {
            if (p.Holding) { HoldBall(p); return; }
            int k = Math.Max(1, p.KickStrike - Tick);
            float angle = Turn(p.Face, p.KickDir);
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
                Kick.Header => Ball.H > 1.15f && Ball.H < 2.55f + .12f * p.Is(Stat.Jumping),
                Kick.Volley => Ball.H is > .2f and < 1.55f,
                Kick.Throw or Kick.Punt => p.Holding,
                _ => Ball.H < .5f
            };
            if (!own && (miss > (kind is Kick.Volley or Kick.Header ? .55f : .45f) || !height))
            {
                Log?.Invoke($"t{Tick} p{p.Id} MISS {kind} miss {miss:F2} ballH {Ball.H:F2} own {own} speed {Len(Ball.Velocity):F1} last {Last} carrier {Carrier}");
                // Swing and miss: the animation plays out without contact.
                p.KickKind = Kick.None;
                p.Cooldown = 16;
                Teams[p.Team].Whiffs++; Teams[p.Team].Misses++;
                return;
            }
            if (kind == Kick.Header && Outjumped(p))
            {
                p.KickKind = Kick.None;
                p.Cooldown = 16;
                return;
            }
            if ((offside & (1 << p.Id)) != 0)
            {
                p.KickKind = Kick.None;
                Tell(Moment.Offside, p.Id);
                Restart(Phase.FreeKick, 1 - p.Team, Ball.P);
                return;
            }
            // Physical contact: the ball centre is at the boot (or head or hands) at this tick.
            // A possession strike was rolled onto the boot by GuideBall, so the residual here is millimetres.
            if (own && !RunsUp && kind is not (Kick.Throw or Kick.Punt)) { Ball.P = contact; Ball.H = R; }

            V strikeBall = Ball.P; float strikeH = Ball.H;
            LaunchBall(p, kind);
            float contactH = kind switch { Kick.Header => 1.75f, Kick.Throw or Kick.Punt => Ball.H, Kick.Volley => Ball.H, _ => R };
            Contacted?.Invoke(new ContactEvent(Tick, p.Id, kind, false, kind is Kick.Throw or Kick.Punt ? Ball.P : contact, contactH,
                strikeBall, strikeH, p.Face, Unit(Ball.Velocity), p.KickFoot));
            p.KickKind = Kick.None;
            p.KickResult = 0;
        }

        // What a man brings to a duel in the air: the leap, the timing, and the shoulders to make room for both.
        static float InTheAir(Player p) => .14f * p.Is(Stat.Jumping) + .06f * p.Is(Stat.Heading) + .06f * p.Is(Stat.Strength) + (p.Has(Talent.Tower) ? .15f : 0);

        // Two men go up for the same ball. That, and being on the side it comes from, decide who gets his head to it.
        bool Outjumped(Player p)
        {
            for (int i = (1 - p.Team) * 11 + 1; i < (1 - p.Team) * 11 + 11; i++)
            {
                var o = Players[i];
                if (o.KickKind != Kick.Header || o.KickStrike < Tick || o.KickStrike > Tick + 10 || V.DistanceSquared(o.P, p.P) > 1.4f) continue;
                // The defender faces the ball, the attacker has to find it on the run.
                float nearer = V.Dot(o.P - p.P, Unit(Ball.Velocity)), facing = InBox(p.P, Direction(p.Team)) ? -.18f : .18f;
                return Rand() > Math.Clamp(.5f + facing + InTheAir(p) - InTheAir(o) + .3f * nearer, .1f, .9f);
            }
            return false;
        }

        // The ball leaves the boot, head or hands: book-keeping common to every strike, then a shot or a pass.
        void LaunchBall(Player p, Kick kind)
        {
            int t = p.Team;
            var stats = Teams[t];
            if (passer >= 0 && passer != p.Id && passer / 11 == t) stats.Completed++;
            Carrier = -1;
            Last = p.Id;
            Receiver = passer = shooter = striker = -1;
            if (p.Keeper && kind is Kick.Throw or Kick.Punt) released = Tick + Reflex;
            offside = 0;
            var origin = restartKind;
            bool aimed = Aimed;
            restartKind = Phase.Play;
            setPiece = false;
            p.Holding = false;
            Selected[t] = p.Id;
            p.LastAction = Tick;
            p.Contact = TouchFor(kind);
            p.Cooldown = FollowThrough(kind);
            p.Decision = Tick + 40;
            float composure = Composed(p, kind);
            if (aimed && kind == Kick.Shot) ShootFreeKick(p, composure * p.Rate(Stat.FreeKicks));
            else if (aimed && kind == Kick.Cross) Deliver(p, composure * p.Rate(origin == Phase.Corner ? Stat.Crossing : Stat.FreeKicks), origin);
            else if (kind == Kick.Shot || kind is Kick.Volley or Kick.Header && p.KickAct == Act.Shoot)
                Shoot(p, kind, composure);
            else
                Send(p, kind, composure, origin);
        }

        // How cleanly he can strike the ball here. What he makes of it depends on the kind of kick.
        float Composed(Player p, Kick kind)
        {
            float pressure = Max(0, 1 - Space(p.Team, p.P) / 4), execution = p.KickHuman ? 1 : .8f + .1f * Grade(p.Team);
            bool weak = p.KickFoot != p.Foot && kind is not (Kick.Header or Kick.Throw);
            return execution * p.Balance * (weak ? .78f + .22f * p.WeakFoot : 1)
                * (1 - (.34f - .25f * p.Is(Stat.Composure)) * pressure) * (kind == Kick.Volley ? .86f : kind == Kick.Header ? .82f : 1)
                * (1 - .1f * Len(p.Velocity) / 8);
        }

        // The books and the keeper's view of a shot as it leaves the boot.
        void CountShot(Player p, Kick kind, float composure)
        {
            int t = p.Team, dir = Direction(t);
            float distance = Dist(Ball.P, new V(dir * End, 0));
            var stats = Teams[t];
            stats.Shots++;
            // Over 16 700 shots one went in this much more often than the value by which the computer decides, which knows no luck.
            float xg = Xg(Ball.P, t, composure);
            stats.Xg += kind == Kick.Header ? .5f * xg : Min(.95f, .035f + 1.13f * xg);
            stats.ShotDistance += distance;
            if (InBox(Ball.P, dir)) stats.ShotsInBox++;
            if (distance > 20) stats.LongShots++;
            if (kind == Kick.Header) stats.Headers++;
            if (kind == Kick.Volley) stats.Volleys++;
            shooter = striker = p.Id;
            shotTick = Tick;
            keeperPace = Len(Players[(1 - t) * 11].Velocity);
            keeperGap = Dist(Players[(1 - t) * 11].P, Ball.P);
        }

        // His standing for a shot of a kind from a distance, in steps from 75: finishing in the box, long shots from outside it.
        static float Marksman(Player p, Kick kind, float distance) => kind switch
        {
            Kick.Volley => 1.6f * p.Is(Stat.Volleys),
            Kick.Header => 1.25f * p.Is(Stat.Heading),
            _ => 1.4f * p.Is(Stat.Finishing) + (p.Is(Stat.LongShots) - 1.4f * p.Is(Stat.Finishing)) * Math.Clamp((distance - 15) / 5, 0, 1)
        };

        // The help with shots, as a share of the usual error: the better the marksman, the more he makes of it.
        static float Helped(float eye) => .37f - .06f * eye;

        void Shoot(Player p, Kick kind, float composure)
        {
            int t = p.Team, dir = Direction(t);
            bool human = p.KickHuman;
            V toGoal = new V(dir * End, 0) - Ball.P;
            float distance = Len(toGoal), eye = Marksman(p, kind, distance);
            composure *= Player.Rate(eye);
            CountShot(p, kind, composure);
            float aim = ShotAim(p, kind, toGoal, distance);
            // From long range a shot at full pace gives accuracy away: about one in three is on target from 25 m.
            float beyond = Max(0, distance - 16), spread = (1.88f + distance * .188f + .033f * beyond * beyond) * (1.65f - composure) * (1 - .12f * eye)
                * (human ? p.KickAssist == Assist.Assisted ? Helped(eye) : .43f : Level[t] switch { 0 => .75f, 1 => .6f, 2 => .445f, _ => .39f });
            float error = Math.Clamp((Rand() + Rand() + Rand() - 1.5f) * 2 * spread, -Post * 2.2f, Post * 2.2f);
            error *= Min(1.3f, distance / Max(1, Abs(toGoal.X)));
            float power = human ? p.KickPower : Math.Clamp(.45f + .3f * composure + Max(0, distance - 14) * .02f, 0, 1);
            var shot = Technique(p, kind, distance, power, composure);
            // A human who holds the button too long leans back and sends it over.
            float height = shot.Height + (Rand() + Rand() - 1) * spread * shot.Error * .55f
                + (human && p.KickStyle != Style.Low ? Max(0, power - (p.KickAssist == Assist.Assisted ? .87f : .82f)) * 11 * Min(1.4f, distance / 16) : 0);
            Ball.Spin = shot.Spin;
            Ball.Top = shot.Top;
            V target = new V(dir * End, Ball.P.Y + toGoal.Y + aim + error * shot.Error);
            // A header pressed down hits the ground a few steps in front of the line.
            if (kind == Kick.Header && p.KickStyle == Style.Low) (target, height) = (Lerp(Ball.P, target, Math.Clamp(1 - 2.5f / distance, .3f, 1)), R);
            Ball.Launch(target, Max(R, height), shot.Speed);
            // The run-up adds a little, up to what the hardest strikers reach: about 120 km/h, or 135 with a full backswing.
            Ball.Velocity = Limit(Ball.Velocity + p.Velocity * .1f, p.KickStyle == Style.Power ? 37.5f : 33.5f);
            if (OnTarget(dir)) Teams[t].ShotsOnTarget++;
        }

        readonly struct ShotShape
        {
            public readonly float Speed, Height, Spin, Top, Error;
            public ShotShape(float speed, float height, float spin, float top, float error)
            {
                Speed = speed; Height = height; Spin = spin; Top = top; Error = error;
            }
        }

        // How each way of striking the ball leaves the boot: horizontal speed, height at the goal line, spin, and its share
        // of the usual error.
        ShotShape Technique(Player p, Kick kind, float distance, float power, float composure)
        {
            // The inside of the right foot bends the ball to the left, that of the left foot to the right.
            float inside = p.KickFoot == 1 ? Bend(p) : -Bend(p);
            float corner = .35f + 1.45f * Rand(), hard = 1 + .075f * p.Is(Stat.ShotPower);
            // Headed at goal: hard to place with a man climbing all over him. Pressed down it bounces in front of the line.
            if (kind == Kick.Header) return new ShotShape(10 + 5 * power, p.KickStyle == Style.Low ? R : p.KickHuman ? .4f + 1.7f * power : .3f + 1.7f * Rand(), 0, 0, Space(p.Team, p.P) < 1.2f ? 3 : 1.9f);
            if (kind == Kick.Volley) return new ShotShape((18 + 10 * power + 3 * composure) * hard, corner, 6 * inside, 12, 1.1f);
            return p.KickStyle switch
            {
                Style.Finesse => new ShotShape((15.5f + 7 * power + 3 * composure) * hard, .5f + 1.4f * power, 50 * inside, 8, .68f * (1 - .08f * p.Is(Stat.Curve)) * (p.Has(Talent.Curler) ? .75f : 1)),
                Style.Low => new ShotShape((19 + 9 * power + 2 * composure) * hard, .18f, 4 * inside, 25, .9f),
                Style.Power => new ShotShape((24 + 9 * power + 2 * composure) * hard, .5f + 1.2f * power, 0, 0, p.Has(Talent.Hammer) ? .95f : 1.35f),
                // Over the keeper and down under the bar.
                Style.Chip => new ShotShape(Math.Clamp(4.8f + distance * .40f + 2 * (power - .6f), 6, 13), .8f, 0, -30, .8f),
                _ => new ShotShape((16 + power * 10 + composure * 3) * hard, p.KickHuman ? .3f + 1.3f * power : corner, 9 * inside, 10, 1)
            };
        }

        // How much a man bends the ball, as a share of the usual.
        static float Bend(Player p) => (1 + .3f * p.Is(Stat.Curve)) * (p.Has(Talent.Curler) ? 1.15f : 1);

        // Lateral aim on the goal line: the stick picks a side, otherwise the side the keeper leaves open.
        float ShotAim(Player p, Kick kind, V toGoal, float distance)
        {
            var keeper = Players[(1 - p.Team) * 11];
            // Assisted, he leaves himself a little more room inside the post.
            float corner = p.KickHuman && p.KickAssist == Assist.Assisted ? 2.85f : 3.05f;
            if (p.KickHuman && Abs(p.KickAim.Y) > .15f) return Math.Clamp(p.KickAim.Y * 1.25f, -1, 1) * corner;
            float aim = keeper.P.Y - Ball.P.Y * .12f > 0 ? -corner : corner;
            if (p.KickHuman || kind == Kick.Header) return aim;
            // Compare shooting corridors at the predicted time of interception.
            float best = float.NegativeInfinity;
            for (int lane = -1; lane <= 1; lane++)
            {
                float y = lane * 2.65f;
                float value = Corridor(p.Team, toGoal + new V(0, y), distance) + .32f * Min(2, Abs(y - keeper.P.Y)) - .1f * Abs(y);
                if (value > best) { best = value; aim = y; }
            }
            return aim;
        }

        // Clearance (at most 3 m) between a shot along the ray and the nearest defender who could step into it.
        float Corridor(int team, V ray, float distance)
        {
            float clearance = 3;
            for (int i = 0; i < 22; i++)
            {
                var defender = Players[i];
                if (defender.Team == team || defender.SentOff) continue;
                V rel = defender.P - Ball.P;
                float fraction = V.Dot(rel, ray) / Max(.01f, ray.LengthSquared());
                if (fraction <= 0 || fraction > 1) continue;
                V drift = defender.Velocity * Min(.28f, distance * fraction / 24);
                clearance = Min(clearance, Len(rel + drift - ray * fraction) - (defender.Keeper ? .8f : .36f));
            }
            return clearance;
        }

        // Whether the flight crosses the goal mouth, including lift, drag and spin.
        bool OnTarget(int dir)
        {
            var probe = Ball;
            for (int i = 0; i < 180; i++)
            {
                probe.Step();
                if (dir * probe.P.X >= End) return Abs(probe.P.Y) < Post && probe.H < Bar;
            }
            return false;
        }

        // The angle from one direction to another, left positive.
        static float Turn(V from, V to) => Atan2(Cross2(from, to), V.Dot(from, to));

        static bool Airborne(Kick kind) => kind is Kick.Loft or Kick.Cross or Kick.Punt;

        // His standing for a pass of a kind over a distance, in steps from 75.
        static float Passer(Player p, Kick kind, float d)
        {
            if (kind == Kick.Header) return p.Is(Stat.Heading);
            if (kind == Kick.Cross) return p.Is(Stat.Crossing);
            if (kind is Kick.Throw or Kick.Punt) return p.Keeper ? p.Is(Stat.Distribution) : 0;
            float feet = p.Is(Stat.ShortPassing) + (p.Is(Stat.LongPassing) - p.Is(Stat.ShortPassing)) * Math.Clamp((d - 18) / 10, 0, 1);
            // Threading a ball takes an eye for the gap as much as a foot.
            return kind == Kick.Through ? .5f * (feet + p.Is(Stat.Vision)) : feet;
        }

        // The passing family: destination, technique and pace.
        void Send(Player p, Kick kind, float composure, Phase origin)
        {
            int t = p.Team;
            bool human = p.KickHuman, air = Airborne(kind);
            V dest = Destination(p, kind, out int id);
            V delta = new V(Math.Clamp(dest.X, -End + .5f, End - .5f), Math.Clamp(dest.Y, -Side + .5f, Side - .5f)) - Ball.P;
            float d = Len(delta), feel = Passer(p, kind, d);
            composure *= Player.Rate(feel);
            float residual = kind == Kick.Through ? 5.5f + 3 * (human ? p.KickPower : .5f) : 5 + (human ? 3 * p.KickPower + (p.KickAssist == Assist.Assisted ? 1.2f : 0) : 2);
            if (p.KickStyle == Style.Driven && !air) residual += kind == Kick.Through ? 2.5f : 5;
            float launch = kind switch
            {
                Kick.Throw => Max(7, Sqrt(d * Gravity * .9f)),
                Kick.Punt => Max(18, Sqrt(d * 10.5f)),
                Kick.Loft when p.KickStyle is not (Style.Driven or Style.Power) => Loft(d),
                Kick.Cross when p.KickStyle == Style.Ground => Launch(d, 8),
                _ when air => Whip(d),
                _ => Launch(d, residual)
            };
            // The boot can only send the ball within about 75 degrees of where the body faces (inside or outside of the foot).
            // Assisted, the outside of the boot and the heel help a little further round.
            float widest = human && p.KickAssist == Assist.Assisted ? 1.6f : 1.3f;
            bool boot = kind is not (Kick.Throw or Kick.Punt) && delta.LengthSquared() > .01f;
            if (boot && Abs(Turn(p.Face, delta)) > widest) composure *= .8f;
            float err = (Rand() + Rand() - 1) * (.13f + .6f * (1 - composure)) * (human ? p.KickAssist == Assist.Assisted ? .32f : .45f : 1) * (air ? 1.8f : 1);
            if (p.KickStyle is Style.Driven or Style.Power) err *= 1.35f;
            if (p.KickStyle == Style.Ground) err *= 1.2f;
            err *= 1 - .12f * feel;
            if (kind == Kick.Cross && p.Has(Talent.Server) || kind != Kick.Cross && d > 23 && p.Has(Talent.Switcher)) err *= .65f;
            // Hands can hurry it too.
            if (kind is Kick.Throw or Kick.Punt && p.Keeper && p.KickStyle == Style.Driven) launch *= 1.3f;
            V aimed = Rotate(delta, err);
            float off = Turn(p.Face, aimed);
            if (boot && Abs(off) > widest) aimed = Rotate(p.Face, Sign(off) * widest) * d;
            float reach = Len(aimed);
            Ball.Spin = Ball.Top = 0;
            if (kind == Kick.Header)
            {
                // Down to a team-mate's feet, or up and away.
                bool away = p.KickAct is Act.Loft or Act.Cross;
                Ball.Velocity = Unit(aimed) * (away ? 9 + 4 * Rand() : Math.Clamp(1.1f * reach, 6, 13));
                Ball.Lift = away ? 4.5f + 2 * Rand() : 1;
                if (away) id = -1;
            }
            else if (kind == Kick.Cross && p.KickStyle == Style.Ground)
            {
                Ball.Velocity = Unit(aimed) * Min(28, launch);
                Ball.Lift = 0;
            }
            else if (kind == Kick.Throw || kind == Kick.Punt || air)
            {
                if (kind == Kick.Throw) Ball.H = p.Keeper ? 1.6f : 2.0f;
                if (kind == Kick.Punt) Ball.H = .5f;
                // Backspin holds a lob up; a cross bends with the foot that struck it.
                if (air) Ball.Top = -22;
                if (kind == Kick.Cross) { Ball.Spin = (p.KickFoot == 1 ? 26 : -26) * Bend(p); Ball.Top = 0; }
                float height = kind switch { Kick.Cross => p.KickStyle == Style.Low ? .6f : 1.7f, Kick.Throw => .7f, Kick.Loft => .8f, _ => R };
                // The bouncing lob comes down early and runs on.
                if (kind == Kick.Loft && p.KickStyle == Style.Driven) { aimed *= .72f; reach *= .72f; height = R; Ball.Top = 0; }
                // A keeper's kick goes only as far as his leg sends it.
                Ball.Launch(Ball.P + aimed, height, Min(p.Keeper && kind != Kick.Throw ? 23.5f + 3.7f * p.Is(Stat.KickLength) : 30, launch * (1 + reach * .003f)));
            }
            else
            {
                Ball.Velocity = Unit(aimed) * Min(30, launch);
                Ball.Lift = 0;
            }

            if (origin is not (Phase.Throw or Phase.Corner or Phase.GoalKick)) FlagOffside(p);
            through = kind == Kick.Through || human && p.KickAct == Act.Through;
            if (id >= 0) Receiver = Selected[t] = id;
            passer = p.Id;
            var stats = Teams[t];
            stats.Attempts++;
            if (kind == Kick.Cross) stats.Crosses++;
            if (kind == Kick.Through) stats.Throughs++;
            if (p.KickGiveGo || !human && p.PlanAct == Act.Pass && giveGo == p.Id) StartGiveAndGo(p);
            p.PlanTarget = -1;
        }

        // Where a pass is meant to go, and to whom (-1 when it is played into space).
        V Destination(Player p, Kick kind, out int id)
        {
            int t = p.Team, dir = Direction(t);
            bool human = p.KickHuman, air = Airborne(kind);
            if (!human && p.PlanTarget >= 0 && p.PlanTarget / 11 == t && !Players[p.PlanTarget].SentOff)
            {
                id = p.PlanTarget;
                if (p.PlanAct == Act.Through || kind == Kick.Cross || Players[id].Keeper) return p.PlanDest;
                // Lead a moving receiver by the flight time.
                float flight = Dist(Ball.P, p.PlanDest) / (air ? 18 : 15);
                return Lerp(p.PlanDest, Players[id].P + Players[id].Velocity * flight, .6f);
            }
            if (!human && kind == Kick.Header && p.KickAct == Act.Loft) { id = -1; return p.PlanDest; }
            if (!human && kind == Kick.Punt)
            {
                id = Choose(p, new V(dir, 0), false);
                return id >= 0 ? Players[id].P + new V(dir * 6, 0) : Ball.P + new V(dir * 45, 0);
            }
            V aim = p.KickAim == default ? p.Face : Unit(p.KickAim);
            id = human && p.KickAssist == Assist.Manual ? -1 : Choose(p, human ? p.KickAim : aim, human, p.KickPower);
            if (id >= 0 && human && !InStickLine(id, p.KickAim, p.KickAssist)) id = -1;
            // The through-ball button throws in exactly where the stick points.
            if (kind == Kick.Throw && human && p.KickAct == Act.Through) id = -1;
            if (id >= 0)
            {
                var q = Players[id];
                if (kind == Kick.Cross) return new V(dir * 44, Math.Clamp(q.P.Y, -6, 6));
                if (kind == Kick.Through || human && p.KickAct == Act.Through) return ThroughSpace(p, q, human ? p.KickPower : .5f);
                return human ? Meeting(p, q, air) : q.P + q.Velocity * .4f;
            }
            if (kind == Kick.Cross) return new V(dir * 44, Ball.P.Y * .2f);
            // Pass into space along the stick: the hold sets the distance.
            float reach = kind == Kick.Throw ? 8 + 16 * p.KickPower : kind == Kick.Punt ? 55 : air ? 18 + 32 * p.KickPower : 6 + 30 * p.KickPower;
            return Ball.P + aim * reach;
        }

        // Where a man on the move and a pass played to him now meet. Semi-assisted passes lead him only a little. Assisted ones go to his feet or a good
        // step to either side of them, wherever an opponent has the longest way.
        V Meeting(Player p, Player q, bool air)
        {
            V at = q.P;
            for (int i = 0; i < 2; i++) at = q.P + q.Velocity * Min(1.1f, Dist(Ball.P, at) / (air ? 19 : 14.5f));
            bool full = p.KickAssist == Assist.Assisted;
            at = Lerp(q.P + q.Velocity * .4f, at, full ? .8f : .3f);
            if (!full || air) return at;
            V across = Unit(at - Ball.P), best = at;
            float most = 0;
            for (int side = 0; side < 3; side++)
            {
                V spot = at + new V(-across.Y, across.X) * (side == 0 ? 0 : side == 1 ? 1.3f : -1.3f);
                float safe = PassSafety(p, spot, Launch(Dist(Ball.P, spot), 7), false, q.Id) + (side == 0 ? .03f : 0);
                if (safe > most) (most, best) = (safe, spot);
            }
            return best;
        }

        // Semi-assisted passing only snaps to a team-mate close to the stick direction.
        bool InStickLine(int id, V aim, Assist assist) =>
            assist != Assist.Semi || aim == default || V.Dot(Unit(Players[id].P - Ball.P), Unit(aim)) >= .93f;

        void FlagOffside(Player p)
        {
            int dir = Direction(p.Team);
            float line = Line(p.Team);
            for (int i = 0; i < 22; i++)
            {
                var mate = Players[i];
                if (!mate.SentOff && mate.Team == p.Team && mate.Id != p.Id && mate.P.X * dir > line) offside |= 1 << mate.Id;
            }
        }

        // Give-and-go: the passer bursts forward for the return ball.
        void StartGiveAndGo(Player p)
        {
            int dir = Direction(p.Team);
            p.Dart(new V(Math.Clamp(p.P.X + dir * 16, -End + 3, End - 6), p.P.Y * .7f), Tick + 200);
            sides[p.Team].GiveGoFrom = p.Id;
            sides[p.Team].GiveGoUntil = Tick + 240;
            Teams[p.Team].GiveAndGo++;
        }
        int giveGo = -1;

    }
}
