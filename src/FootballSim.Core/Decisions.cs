using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // What each CPU player does with and around the ball.
    public sealed partial class Match
    {
        // Receives one line per CPU decision and missed kick, for debugging (see tools/Lab).
        public Action<string>? Log;

        Command Bot(Player p)
        {
            V delta = p.Target - p.P;
            bool attack = PossessionTeam == p.Team, chasing = p.Id == sides[p.Team].Chaser;
            var c = new Command
            {
                Move = Limit(delta * 1.5f, 1),
                Sprint = delta.LengthSquared() > 25 || chasing && !attack || p.Keeper || p.RunUntil > Tick
            };
            if (p.Id == Carrier) return Carry(p, c);
            bool pending = p.IntentUntil >= Tick;
            // Ball chasers and receivers run to the earliest point where they can meet the ball.
            if (Carrier < 0 && !p.Keeper && (p.Id == Receiver || chasing && (Receiver < 0 || Receiver / 11 != p.Team)) && p.Cooldown <= 0)
            {
                // A through ball is run onto: the receiver keeps going and meets it ahead of him, not by coming back.
                V meet = Intercept(p, out float when, p.Id == Receiver && through && attack ? Direction(p.Team) : 0);
                V to = meet - p.P;
                c.Move = to.LengthSquared() < .0004f ? default : Limit(to * 4, 1);
                c.Sprint = Len(to) > 2.5f || when > .6f || !attack;
                if (!pending && (!attack || p.Id != Receiver)) return c;
            }
            if (pending)
            {
                var order = p.Intent;
                order.Move = c.Move;
                return order;
            }
            if (p.Keeper) return c;
            if (attack) return Carrier < 0 && Receiver == p.Id ? MeetCross(p, c) : c;
            if (Carrier >= 0) return p.Cooldown <= 0 && p.Slide == 0 ? Challenge(p, c, Players[Carrier]) : c;
            return chasing ? ChaseDown(p, c) : c;
        }

        // Attackers meet aerial balls into the box with a planned header or volley.
        Command MeetCross(Player p, Command c)
        {
            if (p.Cooldown > 0 || p.Kicking(Tick) || Ball.H <= .5f && Ball.Lift <= 1) return c;
            var arrive = Ball.After(30);
            if (Dist(arrive.P, p.P) >= 3.2f || arrive.H <= .4f) return c;
            if (InBox(Ball.P + Ball.Velocity * .4f, Direction(p.Team)))
            {
                c.Action = Act.Shoot;
                return c;
            }
            c.Action = Act.Pass;
            p.PlanTarget = Choose(p, new V(Direction(p.Team), 0), false);
            if (p.PlanTarget >= 0) p.PlanDest = Players[p.PlanTarget].P;
            return c;
        }

        // The presser jockeys at arm's length and tackles only when the ball is exposed.
        Command Challenge(Player p, Command c, Player carrier)
        {
            const float soon = Lunge * Dt;
            float toBall = Dist(p.P, Ball.P);
            bool chasing = p.Id == sides[p.Team].Chaser;
            if (chasing && Dist(p.P, carrier.P) < 3.2f && Len(carrier.Velocity) < 6.5f)
            {
                c.Jockey = true;
                c.Sprint = false;
            }
            V bp = Ball.P + Ball.Velocity * soon;
            float exposed = Dist(bp, carrier.P + carrier.Velocity * soon);
            // Over a full match he waits for his moment instead of diving in.
            float rate = (.0025f + .0015f * Level[p.Team]) * (Quick ? 1 : .5f);
            if ((chasing || p.Id == sides[p.Team].Cover) && Dist(p.P + p.Velocity * soon, bp) < 1.2f
                && (exposed > .6f || carrier.Shield < .2f && V.Dot(p.P - carrier.P, carrier.Face) > .3f)
                && Rand() < rate * (exposed > .8f ? 6 : 1))
            {
                c.Action = Act.Tackle;
                c.Sprint = false;
                return c;
            }
            // Last-ditch slide: only when the boot will reach the ball's predicted position before the carrier's next touch.
            if (Len(p.Velocity) > 4.5f && toBall is > 2f and < 6f && (exposed > .85f || carrier.TouchKind == 2 && exposed > .6f) && Slide(p, out V aim))
            {
                bool danger = carrier.P.X * Direction(carrier.Team) > 15 || V.Dot(carrier.P - p.P, new V(-Direction(p.Team), 0)) > 0;
                if (danger && Rand() < .12f + .04f * Level[p.Team]) return Lunging(p, c, aim);
            }
            return c;
        }

        // A loose ball running away from a chaser who cannot catch it on foot.
        Command ChaseDown(Player p, Command c)
        {
            if (Len(p.Velocity) <= 5 || Ball.H >= .4f || Len(Ball.Velocity) <= 2) return c;
            float toBall = Dist(p.P, Ball.P);
            var rival = Players[sides[1 - p.Team].Chaser];
            if (toBall is > 2.5f and < 6f && Dist(rival.P, Ball.P) > toBall + 1 && Slide(p, out V aim) && Rand() < .04f)
                return Lunging(p, c, aim);
            return c;
        }

        static Command Lunging(Player p, Command c, V aim)
        {
            p.Face = aim;
            c.Action = Act.Tackle;
            c.Sprint = true;
            c.Move = aim;
            return c;
        }

        // Earliest reachable point on the ball's path (where the boot meets it), and the time to get there.
        V Intercept(Player p, out float when, int forward = 0)
        {
            var b = Ball;
            float speed = Len(p.Velocity);
            for (int k = 0; k <= 150; k += 5)
            {
                if (k > 0) for (int j = 0; j < 5; j++) b.Step();
                float t = k * Dt;
                if (b.H > 2.2f) continue;
                if (forward != 0 && (b.P.X - p.P.X) * forward < -.3f && Len(b.Velocity) > 2.5f) continue;
                float can = Min(p.Pace, speed + 5 * t) * t + .45f;
                if (Dist(p.P, b.P) <= can)
                {
                    when = t;
                    return b.P - Unit(b.P - p.P) * .35f;
                }
            }
            when = 1.25f;
            return b.P;
        }

        // Predictive slide: the leading boot (0.92 m ahead of the hip) must meet the ball's predicted position.
        bool Slide(Player p, out V aim)
        {
            aim = default;
            float v0 = Max(Len(p.Velocity) * 1.1f, 7);
            // Only within the part of the slide where the boot sweeps the ground (ages 3 to 42).
            for (int k = 6; k <= 39; k++)
            {
                var b = Ball.After(k);
                float t = k * Dt;
                float travel = v0 * (1 - Exp(-1.1f * t)) / 1.1f;
                V to = b.P - p.P;
                float need = Len(to) - .92f;
                if (Abs(need - travel) < .25f && V.Dot(Unit(to), p.Face) > .85f && b.H < .4f)
                {
                    // Never through the carrier's body: the ball must be nearer than him along the line.
                    if (Carrier >= 0)
                    {
                        var c = Players[Carrier];
                        if (c.Kicking(Tick) && c.KickStrike <= Tick + k + 2) return false;
                        V predicted = c.P + c.Velocity * t;
                        if (Dist(predicted, b.P) < .63f) continue;
                        float along = V.Dot(c.P - p.P, Unit(to));
                        if (along < Len(to) - .2f && Abs(Cross2(Unit(to), c.P - p.P)) < .55f) return false;
                        // ...and the boot must arrive before the carrier can play his next touch.
                        float reach = (Dist(c.P, b.P) - .7f) / Max(Len(c.Velocity), 2.5f);
                        if (reach < t + .06f) continue;
                    }
                    aim = Unit(to);
                    return true;
                }
            }
            return false;
        }

        // The best option found so far for a CPU carrier. The best value of each kind is kept for the decision log.
        struct Plan
        {
            public Act Action;
            public V Point;
            public int Target;
            public float Power, Value, Shot, Pass, Through, Cross, Dribble;

            public void Offer(ref float kind, float value, Act action, V point, int target, float power)
            {
                kind = Max(kind, value);
                if (value <= Value) return;
                Value = value;
                Action = action;
                Point = point;
                Target = target;
                Power = power;
            }
        }

        // Judgement varies from choice to choice, less at higher difficulty.
        float Jitter(int team) => 1 + (.12f * (3 - Level[team]) + .06f) * (Rand() - .5f);

        // The CPU carrier compares shooting, passing, crossing and dribbling by the value each is likely to produce.
        Command Carry(Player p, Command c)
        {
            if (p.Kicking(Tick)) return c;
            if (Tick < p.Decision)
            {
                if (p.Holding) return c;
                c.Move = Limit((p.Target - p.P) * 1.5f, 1);
                c.Sprint = Space(p.Team, p.P + p.Face * 4) > 6 && !setPiece;
                c.Jockey = p.Shield > .3f;
                return c;
            }
            float pressure = Max(0, 1 - Space(p.Team, p.P) / 4);
            var plan = Decide(p, pressure);
            p.PlanTarget = plan.Target;
            p.PlanDest = plan.Point;
            p.PlanAct = plan.Action;
            p.PlanPower = plan.Power;
            giveGo = plan.Action == Act.Pass && plan.Target >= 0 && Ball.P.X * Direction(p.Team) > 10 && Rand() < .3f ? p.Id : -1;
            p.Decision = Tick + 8 + 5 * (3 - Level[p.Team]) + (int)(Rand() * 6) + (Quick ? 0 : 30 + (int)(Rand() * 40));
            if (plan.Action == Act.None)
            {
                p.Target = plan.Point;
                // Committed to a carry: keep going for a few strides before reconsidering.
                p.Decision += 18 + (int)(Math.Min(Space(p.Team, p.P), 6) * 4);
                float room = Space(p.Team, plan.Point);
                c.Move = Limit(plan.Point - p.P, 1);
                c.Sprint = room > 5;
                c.Jockey = pressure > .6f && room < 2;
                TakeOn(p, ref c, plan.Point);
                return c;
            }
            if (plan.Action == Act.Shoot && !p.Holding) c.Style = ShotStyle(p, pressure);
            c.Action = p.Holding && plan.Action is Act.Loft or Act.Cross ? Act.Shoot : plan.Action;
            c.Power = plan.Power;
            c.Move = Unit(plan.Point - p.P);
            return c;
        }

        // A defender in the way: beat him with a move, more often the better the level and the footwork.
        void TakeOn(Player p, ref Command c, V way)
        {
            if (Level[p.Team] == 0 || Tick - p.TrickTick < 240) return;
            Player? foe = null;
            float near = 2.7f;
            for (int i = (1 - p.Team) * 11 + 1; i < (1 - p.Team) * 11 + 11; i++)
            {
                var o = Players[i];
                float d = Dist(o.P, p.P);
                if (o.SentOff || o.Grounded(Tick) || d >= near) continue;
                near = d;
                foe = o;
            }
            if (foe == null || Rand() > (.12f + .07f * Level[p.Team] + 1.2f * (p.Skill - .88f)) * (Quick ? 1 : .3f)) return;
            V gap = Unit(foe.P - p.P), forward = new V(Direction(p.Team), 0);
            float ahead = V.Dot(gap, p.Face);
            if (ahead > .55f && near > 1.1f)
            {
                // Go past him on the side with more room, after pretending to go the other way.
                float left = Space(p.Team, p.P + Rotate(p.Face, .9f) * 4), right = Space(p.Team, p.P + Rotate(p.Face, -.9f) * 4);
                float side = left >= right ? 1 : -1;
                bool goalward = V.Dot(p.Face, forward) > -.2f;
                c.Move = Rotate(p.Face, side * .85f);
                c.Look = Rotate(p.Face, -side * 1.5f);
                float pick = Rand();
                c.Trick = !goalward ? Trick.Drag : InBox(Ball.P, Direction(p.Team)) && pick < .4f ? Trick.FakeShot : pick < .35f ? Trick.Stepover : pick < .75f ? Trick.Feint : Trick.Roll;
                if (c.Trick == Trick.Roll) c.Look = Rotate(p.Face, side * 1.5f);
            }
            else if (ahead < .2f && near < 1.5f && V.Dot(p.Face, forward) < .3f)
            {
                // Back to goal with a man on him: roll him.
                c.Move = way == default ? forward : Unit(way - p.P);
                c.Look = Left(p.Face) * (Cross2(p.Face, gap) > 0 ? -1 : 1);
                c.Trick = Trick.Spin;
            }
        }

        // How to strike: over a keeper who has come out, curled into the far corner, driven low from close by, or with full power.
        Style ShotStyle(Player p, float pressure)
        {
            int dir = Direction(p.Team);
            V goal = new V(dir * End, 0);
            var keeper = Players[(1 - p.Team) * 11];
            float distance = Dist(Ball.P, goal), off = Dist(keeper.P, goal), room = Dist(keeper.P, Ball.P);
            if (Level[p.Team] == 0 || Ball.H > .4f) return Style.Normal;
            if (off > 4.5f && room is > 3 and < 11 && distance > 9 && Rand() < .55f) return Style.Chip;
            // The foot whose inside bends the ball in from this side.
            bool opens = Abs(Ball.P.Y) > 3 && Ball.P.Y * dir > 0 == (p.Foot == 1);
            if (distance is > 13 and < 25 && opens && pressure < .5f && Rand() < .6f) return Style.Finesse;
            if (distance > 21 && pressure < .4f && Rand() < .45f) return Style.Power;
            return distance < 14 && Rand() < .4f ? Style.Low : Style.Normal;
        }

        Plan Decide(Player p, float pressure)
        {
            int dir = Direction(p.Team);
            V forward = new V(dir, 0);
            var plan = new Plan
            {
                Point = p.P + forward * 2,
                Target = -1,
                Power = .5f,
                Shot = -1,
                Pass = -1,
                Through = -1,
                Cross = -1,
                Dribble = -1,
                // Holding the ball is worth less the nearer the goal: the defence is setting itself, so act while the chance is there.
                Value = Threat(Ball.P, p.Team) * (1 - .75f * pressure) * (Quick || Ball.P.X * dir > 28 ? .85f : 1.55f)
            };
            bool restart = restartKind is Phase.Throw or Phase.Corner or Phase.GoalKick;
            if (!p.Holding && !restart) ConsiderShot(ref plan, p, pressure);

            // Passes to feet, into space ahead of runners, and crosses into the box.
            float line = Line(p.Team);
            bool wide = Abs(Ball.P.Y) > 12 && Ball.P.X * dir > 26;
            for (int i = p.Team * 11 + 1; i < p.Team * 11 + 11; i++)
            {
                var q = Players[i];
                if (q.SentOff || q.Id == p.Id) continue;
                // Never play a ball across the face of your own goal.
                if (q.P.X * dir < -38 && Abs(q.P.Y) < 22) continue;
                float d = Dist(Ball.P, q.P + q.Velocity * .5f);
                if (d < 4 || d > 55) continue;
                if (restart || q.P.X * dir <= line)
                {
                    ConsiderPass(ref plan, p, q);
                    if (!p.Holding) ConsiderThrough(ref plan, p, q);
                }
                if (wide && !p.Holding) ConsiderCross(ref plan, p, q);
            }

            // Pressed in his own half, he can always go back to the keeper if the way is clear.
            var back = Players[p.Team * 11];
            if (!p.Keeper && !setPiece && pressure > .35f && Ball.P.X * dir < 0 && Space(p.Team, back.P) > 12 && Dist(back.P, Ball.P) < 28) ConsiderPass(ref plan, p, back);
            if (!p.Holding && !setPiece && !p.Keeper) ConsiderDribble(ref plan, p);
            if ((setPiece || p.Keeper && !p.Holding) && plan.Action == Act.None)
            {
                // A restart must be taken, and a keeper does not dribble: play the safest pass.
                plan.Action = Act.Pass;
                plan.Target = Choose(p, forward, false);
                if (plan.Target >= 0) plan.Point = Players[plan.Target].P;
            }
            if (p.Holding && plan.Action == Act.None && Tick >= p.Decision + 200) { plan.Action = Act.Shoot; plan.Target = -1; }
            Log?.Invoke($"t{Tick} p{p.Id} at ({Ball.P.X:F0},{Ball.P.Y:F0}) press {pressure:F2} -> {plan.Action} {plan.Target} value {plan.Value:F3} | shot {plan.Shot:F3} pass {plan.Pass:F3} through {plan.Through:F3} cross {plan.Cross:F3} dribble {plan.Dribble:F3}");
            return plan;
        }

        // Shooting: the value is the expected goal from here.
        void ConsiderShot(ref Plan plan, Player p, float pressure)
        {
            int dir = Direction(p.Team);
            float distance = Dist(Ball.P, new V(dir * End, 0));
            if (distance >= 34) return;
            float xg = Xg(Ball.P, p.Team, p.Skill * (1 - .3f * pressure));
            // Inside the box a shot is rarely wrong: the alternatives are crowded and the chance is gone in a moment.
            float value = xg * (InBox(Ball.P, dir) ? (Quick ? 2.3f : .32f) : (Quick ? 1.35f : 1.0f)) * Jitter(p.Team);
            // A clear chance close in is always taken, whatever the tempo.
            if (xg > .3f) value = Max(value, xg * 2f);
            // Recycle a screened speculative attempt if the defenders have closed the lane.
            if (Quick && distance > 20 && xg < .045f && pressure < .75f) value *= .32f;
            plan.Offer(ref plan.Shot, value, Act.Shoot, plan.Point, -1, .8f);
        }

        // The gain if the ball arrives, less what the other side gains if it does not.
        float PassValue(int team, V dest, float safe, float risk) =>
            safe * Threat(dest, team) * Room(dest, team) - (1 - safe) * Threat(Ball.P, 1 - team) * risk;

        void ConsiderPass(ref Plan plan, Player p, Player q)
        {
            V feet = q.P + q.Velocity * .5f;
            float d = Dist(Ball.P, feet);
            bool air = d > 32 || p.Holding;
            float safe = PassSafety(p, feet, air ? Max(11, Sqrt(d * 12)) : Launch(d, 6), air, q.Id);
            float value = PassValue(p.Team, feet, safe, .35f) * Jitter(p.Team);
            if (sides[p.Team].GiveGoFrom == q.Id && Tick < sides[p.Team].GiveGoUntil) value += .02f;
            plan.Offer(ref plan.Pass, value, air && !p.Holding ? Act.Loft : Act.Pass, feet, q.Id, Math.Clamp(d / 35, .2f, 1));
        }

        // Through ball into the space ahead of a runner who is onside now.
        void ConsiderThrough(ref Plan plan, Player p, Player q)
        {
            int dir = Direction(p.Team);
            V forward = new V(dir, 0);
            bool running = q.RunUntil > Tick || V.Dot(q.Velocity, forward) > 3.5f;
            if (!running || q.P.X * dir <= Ball.P.X * dir - 4) return;
            for (int lead = 4; lead <= 12; lead += 4)
            {
                V space = q.P + Unit(q.Velocity + forward * 4) * lead;
                space.X = dir * Min(space.X * dir, End - 6);
                space.Y = Math.Clamp(space.Y, -Side + 2, Side - 2);
                float d = Dist(Ball.P, space);
                float pace = Launch(d, Quick ? 7 : 4);
                // Compare the runner's arrival to the pass with the actual through-ball speed.
                if (Quick && Arrive(q, space, .8f, 0) > RollTime(pace, d) + .35f) continue;
                float safe = PassSafety(p, space, pace, false, q.Id);
                plan.Offer(ref plan.Through, PassValue(p.Team, space, safe, .3f) * Jitter(p.Team), Act.Through, space, q.Id, .5f);
            }
        }

        // Cross for a team-mate attacking the box.
        void ConsiderCross(ref Plan plan, Player p, Player q)
        {
            int dir = Direction(p.Team);
            V spot = q.Target;
            if (!InBox(spot, dir) || Abs(spot.Y) >= 9) return;
            float safe = PassSafety(p, spot, Max(11, Sqrt(Dist(Ball.P, spot) * 12)), true, q.Id);
            // A cross is worth the header or volley it creates: contested in the air, so about half the spot's quality.
            float header = Quality(Max(.5f, End - spot.X * dir), Abs(spot.Y), 1) * .55f;
            float value = safe * Math.Max(header, Threat(spot, p.Team) * .5f) * (.6f + .4f * Room(spot, p.Team)) * Jitter(p.Team);
            plan.Offer(ref plan.Cross, value, Act.Cross, spot, q.Id, .6f);
        }

        // Dribbling: carry into the best open lane.
        void ConsiderDribble(ref Plan plan, Player p)
        {
            V forward = new V(Direction(p.Team), 0);
            for (int i = -3; i <= 3; i++)
            {
                V point = p.P + Rotate(forward, i * .5f) * 5.5f;
                float keep = DribbleKeep(p, point);
                // Carrying is slower than a pass or shot: the defence recovers while it happens, so its gain is discounted.
                float value = (keep * keep * Threat(point, p.Team) * .82f - (1 - keep) * Threat(p.P, 1 - p.Team) * .35f) * Jitter(p.Team);
                plan.Offer(ref plan.Dribble, value, Act.None, point, -1, plan.Power);
            }
        }
    }
}
