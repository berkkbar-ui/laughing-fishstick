using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // One pending edge per controller, consumed on a valid contact or switch.
    public struct ActionBuffer
    {
        public const int Lifetime = 18;
        public Act Pending { get; private set; }
        public int Remaining { get; private set; }
        public void Queue(Act action)
        {
            Pending = action;
            Remaining = Lifetime;
        }

        public Act Read(bool available)
        {
            if (Remaining == 0) return Act.None;
            var action = Pending;
            if (--Remaining == 0 || (available && action == Act.Switch)) Clear();
            return available ? action : Act.None;
        }

        public void Clear() => this = default;
    }

    public sealed partial class Match
    {
        // Last records touch attribution, Carrier tracks the player in possession (the ball may roll between touches).
        public int Carrier { get; private set; } = -1;

        // Scenario and test setup: hand the ball to a player where it lies.
        public void GiveBall(int id)
        {
            Carrier = id;
            Last = id;
            Receiver = passer = shooter = -1;
            setPiece = false;
            if (id >= 0) { Players[id].TouchTick = Tick; Selected[id / 11] = id; }
        }
        // Ticks from a standing-tackle lunge to the moment the boot arrives.
        public const int Lunge = 9;
        // Outfield slide duration. Keepers dive for DiveTicks instead.
        public const int SlideTicks = 58;

        // Individual dribble touches. The ball rolls freely between touches; each touch is made by the foot that is
        // swinging forward at that moment and sends the ball to where the player will be at the next touch.
        void Dribble(Player p, Command order)
        {
            V rel = Ball.P - p.P;
            float dist = Len(rel);
            float limit = p.TouchKind == 2 ? 7.5f : 3.2f;
            // Heavy touch or the ball got away: possession is lost and the ball becomes loose.
            if (dist > limit || Ball.H > 1.2f)
            {
                Carrier = -1;
                Ball.Step();
                Loose(null, null);
                return;
            }
            // An opponent closer to a ball that has left the carrier's feet nicks it.
            if (dist > .7f)
                for (int p1 = 0; p1 < 22; p1++)
                {
                    var o = Players[p1];
                    if (!o.SentOff && o.Team != p.Team && o.Cooldown <= 0 && o.Slide == 0 && !o.Kicking(Tick)
                        && V.DistanceSquared(o.P, Ball.P) < .36f && V.DistanceSquared(o.P, Ball.P) < dist * dist)
                    {
                        Carrier = -1;
                        Ball.Step();
                        Receive(o, orders[o.Id], false);
                        Teams[o.Team].Interceptions++;
                        return;
                    }
                }
            Ball.Step();
            rel = Ball.P - p.P;
            dist = Len(rel);

            // Shielding: an opponent close behind the carrier.
            p.Shield = 0;
            for (int p2 = 0; p2 < 22; p2++)
            {
                var opponent = Players[p2];
                if (opponent.Team == p.Team || opponent.SentOff) continue;
                var gap = opponent.P - p.P;
                if (gap.LengthSquared() < 3.24f && V.Dot(gap, p.Face) < -.22f)
                    p.Shield = Max(p.Shield, 1 - Len(gap) / 1.8f);
            }

            V want = order.Move.LengthSquared() > .01f ? Unit(order.Move) : default;
            float speed = Len(p.Velocity);
            bool close = order.Jockey || speed < 2.4f || p.Shield > .3f;
            bool knock = order.Sprint && speed > 5.5f && want != default && Space(p.Team, p.P + want * 6) > 5.5f
                && Tick - p.TouchTick > 50 && !close;
            V heading = want != default ? want : speed > .5f ? Unit(p.Velocity) : p.Face;
            // Never dribble into your own goal mouth: near your own line the touch goes across.
            int own = -Direction(p.Team);
            if (p.P.X * own > End - 8 && Abs(p.P.Y) < 12 && heading.X * own > .3f)
                heading = Unit(new V(0, p.P.Y >= 0 ? 1 : -1) + new V(-own * .3f, 0));
            // Under pressure the ball is kept nearer the boot: touches shorten as the nearest opponent closes in.
            float near = Max(0, 1 - (Space(p.Team, p.P) - 1) / 4);
            float lead = close ? .5f : .55f + .1f * speed * (1 - .7f * near);
            float ahead = V.Dot(rel, heading), side = Abs(Cross2(heading, rel));
            int since = Tick - p.TouchTick;
            bool behind = ahead < lead * .45f && speed > .6f;
            bool astray = side > .42f;
            bool stopped = want == default && speed < .6f && dist > .62f;
            bool cut = want != default && Ball.Velocity.LengthSquared() > .3f && V.Dot(Unit(Ball.Velocity), want) < .6f && dist < .9f;
            if (since < 8 || dist > 1.3f || !(behind || astray || stopped || cut || knock && dist < .9f)) return;

            // The touching foot: the one in late swing, else the one on the ball's side.
            int foot = Cross2(p.Face, rel) > 0 ? 0 : 1;
            float best = 9;
            for (int f = 0; f < 2; f++)
            {
                float u = p.FootPhase(f);
                float score = Abs(u - .85f) + (f == foot ? 0 : .12f);
                if (score < best) { best = score; foot = f; }
            }
            if (speed < 1.2f) foot = Cross2(p.Face, rel) > 0 ? 0 : 1;

            // The touch is weighted for the speed the carrier will have along the new heading, not his current speed:
            // a sharp turn is a soft cut or drag-back that the body can follow.
            float along = Max(0, V.Dot(p.Velocity, heading));
            bool turning = want != default && along < speed * .5f && speed > 1.5f;
            if (turning) { close = true; knock = false; }
            float targetSpeed = want == default ? 0 : Math.Clamp(Max(along + 1.2f, 2.5f), 0, order.Sprint ? p.Pace * .92f : 5.4f * .9f);
            if (turning) targetSpeed = 1.5f;
            if (knock) targetSpeed = along;
            float interval = knock ? 1.0f : close ? .34f : Math.Clamp(2 * StepLength(Max(speed, 1)) / Max(speed, 1), .45f, .72f) * (1 - .35f * near);
            // Knock-on: pushed about two metres beyond where the sprinter will be a second later.
            if (knock) lead = 1.4f + .08f * Min(Space(p.Team, p.P + want * 6), 12);
            V goalPoint = p.P + heading * (targetSpeed * interval + lead);
            if (want == default && speed < .6f) goalPoint = p.P + p.Face * .4f;
            V move = goalPoint - Ball.P;
            float d = Len(move);
            float s0 = d / interval + .5f * 1.6f * interval;
            float pressure = Max(0, 1 - Space(p.Team, p.P) / 3.5f);
            float sloppy = (1 - p.Skill) * (.6f + pressure) * (order.Sprint ? 1.4f : .8f) * (Rand() - .5f) * .25f;
            Ball.Velocity = Rotate(Unit(move), sloppy) * Min(s0, knock ? 11 : 10);
            // A sharp turn is a drag-back or cut: the ball is rolled gently onto the new line for the body to follow.
            if (turning) Ball.Velocity = Rotate(heading, sloppy) * Math.Clamp(1.4f + .5f * Max(0, V.Dot(rel, heading)), 1.2f, 2.6f);
            Ball.Lift = 0;
            Ball.Spin *= .5f;
            p.TouchTick = Tick;
            p.TouchFoot = foot;
            p.TouchKind = knock ? 2 : close ? 0 : 1;
            if (knock) Teams[p.Team].Dribbles++;
        }

        // A keeper (or throw-in taker) holding the ball.
        void HoldBall(Player p)
        {
            Ball.P = p.P + p.Face * (p.Keeper ? .28f : .25f);
            Ball.H = p.Keeper ? 1.05f : 2.0f;
            Ball.Velocity = p.Velocity;
            Ball.Lift = 0;
            Ball.Spin = 0;
        }

        // Ticks a keeper may hold the ball (six seconds).
        public const int HoldLimit = 720;

        void HoldStep(Player p, Command order, bool human)
        {
            // A human who has not released the ball has it punted upfield, started early enough to leave in time.
            // Every other release has a shorter wind-up, so a late press still beats the limit.
            if (human && p.Keeper && Tick - p.HoldTick >= HoldLimit - WindUp(Kick.Punt, 1))
                order = new Command { Action = Act.Shoot, Power = 1, Move = new V(Direction(p.Team), 0) };
            if (order.Action is >= Act.Pass and <= Act.Shoot)
            {
                RequestKick(p, order, human);
                if (p.Kicking(Tick)) { KickMotion(p, order); return; }
            }
            // Keepers may walk with the ball; throw-in takers stand on the line.
            if (!p.Keeper || restartKind == Phase.Throw) order.Move = default;
            order.Sprint = false;
            p.Move(order, Ball.P, true);
            // Release within six seconds.
            if (!human && Tick >= p.Decision + 600) p.Decision = Tick;
        }

        void StartTackle(Player p, Command order)
        {
            if (p.Cooldown > 0 || Tick - p.LungeTick < Lunge + 22 || p.Kicking(Tick)) return;
            float d = Dist(p.P, Ball.P);
            p.TackleTick = Tick;
            Teams[p.Team].Tackles++;
            if (order.Sprint && Len(p.Velocity) > 4f && d > 1.3f && d < 6.5f && V.Dot(p.Face, Unit(Ball.P - p.P)) > .35f)
            {
                // Assisted slide: steer toward where the ball will be when the boot arrives, within 25 degrees.
                float speed = Max(Len(p.Velocity) * 1.1f, 7f);
                float arrive = Math.Clamp((d - .92f) / speed, .05f, .5f);
                V pred = Ball.P + Ball.Velocity * arrive;
                V aim = Unit(pred - p.P);
                // A CPU slider has already lined up on its own interception point (move and face agree): keep it.
                bool planned = order.Move != default && V.Dot(Unit(order.Move), p.Face) > .995f;
                if (!planned && V.Dot(aim, p.Face) > .9f) p.Face = aim;
                p.Slide = SlideTicks;
                p.Velocity = p.Face * speed;
                p.Cooldown = 0;
                p.KickResult = 0;
                Teams[p.Team].Slides++;
                return;
            }
            p.LungeTick = Tick;
            p.LungeFoot = Cross2(p.Face, Ball.P - p.P) > 0 ? 0 : 1;
            V to = Unit(Ball.P + Ball.Velocity * (Lunge * Dt) - p.P);
            if (to != default && V.Dot(to, p.Face) > 0) p.Face = Unit(Lerp(p.Face, to, .7f));
            Teams[p.Team].StandingTackles++;
        }

        // The lunging boot arrives: it wins the ball if the ball is there, otherwise the tackler is off balance.
        void ResolveLunge(Player p)
        {
            V foot = p.P + p.Face * .72f + Left(p.Face) * (p.LungeFoot == 0 ? .14f : -.14f);
            Player? c = Carrier >= 0 ? Players[Carrier] : null;
            if (c != null && c.Team == p.Team) return;
            float reach = .6f;
            if (c != null && V.Dot(p.P - c.P, c.Face) < 0) reach *= 1 - c.Shield * .5f;
            if (Ball.H < .6f && Dist(foot, Ball.P) < reach && !(c != null && c.Holding))
            {
                Teams[p.Team].StandingWon++;
                if (c != null) { c.Cooldown = Math.Max(c.Cooldown, 14); if (c.Kicking(Tick)) { c.KickKind = Kick.None; Teams[c.Team].Whiffs++; Teams[c.Team].Dispossessed++; } }
                Carrier = -1;
                passer = shooter = Receiver = -1;
                Last = p.Id;
                p.LastAction = Tick;
                p.Contact = Touch.Tackle;
                Selected[p.Team] = p.Id;
                if (Dist(p.P, Ball.P) < .95f && Rand() < .55f)
                {
                    // Block tackle: the ball stays with the tackler.
                    Carrier = p.Id;
                    Ball.Velocity = p.Velocity + p.Face * .6f;
                    p.TouchTick = Tick; p.TouchKind = 3; p.TouchFoot = p.LungeFoot;
                    p.Cooldown = 6;
                }
                else
                {
                    V away = c != null ? Unit(Ball.P - c.P) : p.Face;
                    Ball.Velocity = Unit(away + p.Face) * (3 + 2.5f * Rand());
                    p.Cooldown = 12;
                }
                Ball.Lift = 0;
                return;
            }
            p.Cooldown = 26;
            p.Down = 18;
            // Clipping the carrier's standing leg from behind is a foul; from the front it is a fair miss.
            if (c != null && Dist(foot, c.P) < .4f && V.Dot(c.Face, p.Face) > .5f && Rand() < .4f)
                Award(p, c);
        }

        void SlideStep(Player p)
        {
            if (p.Keeper) { DiveStep(p); return; }
            p.Slide--;
            p.Velocity *= 1 - 1.1f * Dt;
            p.P += p.Velocity * Dt;
            p.P.X = Math.Clamp(p.P.X, -End - 1.5f, End + 1.5f);
            p.P.Y = Math.Clamp(p.P.Y, -Side - 1.5f, Side + 1.5f);
            p.Stride = (p.Stride + Dt * 4) % (2 * PI);
            int age = SlideTicks - p.Slide;
            if (p.KickResult == 0 && age >= 3 && age <= 42 && Ball.H < .45f && State == Phase.Play)
            {
                // The leading boot sweeps along the ground ahead of the hip.
                V leg = p.P + p.Face * .92f;
                V hip = p.P + p.Face * .3f;
                if (Dist(leg, Ball.P) < .5f || Dist(hip, Ball.P) < .45f)
                {
                    p.KickResult = 1;
                    var stats = Teams[p.Team];
                    stats.SlidesWon++;
                    if (Carrier >= 0 && Players[Carrier].Team != p.Team)
                    {
                        var c = Players[Carrier];
                        // The dispossessed player cannot trap the clearance again in the same tick.
                        c.Cooldown=Math.Max(c.Cooldown,14);
                        if (c.Kicking(Tick)) { c.KickKind = Kick.None; Teams[c.Team].Whiffs++; Teams[c.Team].Dispossessed++; }
                    }
                    Carrier = -1;
                    passer = shooter = Receiver = -1;
                    Last = p.Id;
                    p.LastAction = Tick;
                    p.Contact = Touch.Tackle;
                    Ball.Velocity = p.Face * (Len(p.Velocity) * .65f + 1.5f) + Left(p.Face) * (Rand() - .5f) * 3;
                    Ball.Lift = .5f;
                }
            }
            if (p.Slide == 0) { p.Cooldown = 52; p.Down = 46; }
            else if (p.Cooldown > 0) p.Cooldown--;
        }

        // Where a CPU receiver sends the first touch: forward into space if open, away from the nearest opponent otherwise.
        V FirstTouchDirection(Player p)
        {
            int dir = Direction(p.Team);
            V forward = new V(dir, 0);
            float open = Space(p.Team, p.P + forward * 4);
            if (open > 4) return forward;
            V away = default;
            for (int p3 = 0; p3 < 22; p3++)
            {
                var o = Players[p3];
                if (!o.SentOff && o.Team != p.Team && V.DistanceSquared(o.P, p.P) < 25)
                    away += Unit(p.P - o.P);
            }
            if (away == default) return default;
            away = Unit(away + forward * .5f);
            // Never cushion the ball back toward your own goal mouth.
            if (p.P.X * dir < -30 && away.X * dir < .2f) away = Unit(new V(dir * .4f, Sign(p.P.Y + .01f)));
            return away;
        }

        // In possession the switch button sends the best-placed team-mate on a run in behind.
        void CallRun(int team)
        {
            int dir = Direction(team);
            float line = Line(team);
            Player? best = null;
            float bestScore = float.MinValue;
            for (int p4 = 0; p4 < 22; p4++)
            {
                var q = Players[p4];
                if (q.SentOff || q.Team != team || q.Keeper || q.Id == Carrier || q.RunUntil > Tick) continue;
                float ax = q.P.X * dir;
                float score = ax * .8f + Min(10, Space(team, q.P + new V(dir * 8, 0))) * 2 - Abs(q.P.Y) * .1f;
                if (score > bestScore) { bestScore = score; best = q; }
            }
            if (best == null) return;
            best.RunUntil = Tick + 200;
            float y = Math.Clamp(best.P.Y * .7f, -24, 24);
            best.RunTarget = new V(dir * Min(End - 6, Max(line + 9, best.P.X * dir + 14)), y);
            Teams[team].Runs++;
        }

        public int PreviewTarget(int id, V aim, float power=.34f, Assist assist=Assist.Assisted)
        {
            if (id < 0 || id >= Players.Length || (id != Carrier && id != Last)) return -1;
            if(assist==Assist.Manual)return -1;
            int target = Choose(Players[id], aim, true,power);
            if(target>=0 && assist==Assist.Semi && aim!=default &&
                V.Dot(Unit(Players[target].P-Ball.P),Unit(aim))<.93f)return -1;

            return target;
        }
    }
}
