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
            bool hurry = chasing && !attack || p.Keeper || p.RunUntil > Tick || !attack && InForce(p.Team, Call.Trap) && Row(p) == 0 || p.Haste;
            // Forward with the attack he goes quickly, everywhere else he takes his time, most of all when the others have the ball in front of the block.
            // Once his side has the ball in the other half nobody strolls: whoever arrives late there is no help to it.
            float soon = !attack ? (Row(p) == 0 ? 2.6f : 4.6f) - 1.2f * p.Is(Stat.Marking) : delta.X * Direction(p.Team) > 0 && Ball.P.X * Direction(p.Team) > -10 ? 1.2f : 3;
            var c = hurry ? Go(p, delta, p.Drift / Dt, true, p.Keeper ? 6 : 4)
                : attack && Ball.P.X * Direction(p.Team) > 0 ? Go(p, delta, p.Drift / Dt, false, 4) : Drift(p, delta, p.Drift / Dt, soon);
            if (p.Id == Carrier) return Carry(p, c);
            bool pending = p.IntentUntil >= Tick;
            // Ball chasers and receivers run to the earliest point where they can meet the ball.
            if (Carrier < 0 && !p.Keeper && (p.Id == Receiver || chasing && (Receiver < 0 || Receiver / 11 != p.Team)) && p.Cooldown <= 0)
            {
                // A through ball is run onto: the receiver keeps going and meets it ahead of him, not by coming back.
                V meet = Intercept(p, out float when, p.Id == Receiver && through && attack ? Direction(p.Team) : 0);
                V to = meet - p.P;
                c = Go(p, to, default, Len(to) > 2.5f || when > .6f || !attack, 16);
                if (!pending && !attack) ClearBox(p, ref c);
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
            if (!ClearBox(p, ref c) && chasing) return ChaseDown(p, c);
            return c;
        }

        // A high ball coming down in his own box is headed away, by whoever can get to it. A low one is struck away first time by
        // the nearest when an opponent is there too.
        bool ClearBox(Player p, ref Command c)
        {
            bool high = Ball.H > .5f || Ball.Lift > 1;
            if (p.Cooldown > 0 || p.Slide > 0 || !high && Len(Ball.Velocity) < 8 || Tick - Players[Last].LastAction < Reflex) return false;
            int dir = Direction(p.Team);
            if (Dist(Ball.P + Ball.Velocity * .3f, p.P) > 4.5f) return false;
            var arrive = Ball.After(high ? 36 : 22);
            float space = Space(p.Team, arrive.P);
            if (!InBox(arrive.P, -dir) || (high ? arrive.H is < 1 or > 4 : space > 2.2f) || Dist(arrive.P, p.P) > (high ? 3 : Min(1.8f, Space(1 - p.Team, arrive.P) + .01f))) return false;
            c.Action = Act.Loft;
            p.PlanTarget = -1;
            // Away from the middle, back towards the side it came from unless that is where the danger is. Pressed beside his goal and with his
            // back to the pitch he can only put it behind.
            float side = p.P.Y >= 0 ? 1 : -1;
            bool behind = space < 2.2f && p.Face.X * dir < -.1f && Abs(arrive.P.Y) > Post + 1 && arrive.P.X * dir < -End + 12;
            p.PlanDest = behind ? new V(-dir * (End + 9), p.P.Y + side * 5) : p.P + new V(dir * 20, side * 11);
            p.PlanAct = Act.Loft;
            p.PlanPower = .7f;
            return true;
        }

        // Keep up with a place in the team without hurry: walk when it is near, jog when it is further, run when it is far. soon: how many seconds he takes
        // over the way there. Nobody shuffles about for half a metre.
        static Command Drift(Player p, V way, V flow, float soon)
        {
            float far = Len(way);
            V go = Limit(flow, 1.2f) + way / soon * Math.Clamp((far - .4f) / .8f, 0, 1);
            float speed = Len(go);
            if (speed < .5f) go = default;
            return new Command { Move = Limit(go, p.Pace) / p.Pace, Sprint = true };
        }

        // Run to a point, which may be moving, and stop on it: he closes on it at a speed he can still brake from in the distance
        // left. Going for the ball he brakes late. Without hurry a player jogs, and opens up to a sprint as the way gets longer.
        static Command Go(Player p, V way, V flow, bool hurry, float brake = 4)
        {
            float far = Len(way), most = hurry ? p.Pace : Jog + (p.Pace - Jog) * Math.Clamp((far - 4) / 3, 0, 1);
            V close = far < .02f ? default : way / far * Min(brake * far, Sqrt(1.6f * Studs * far));
            return new Command { Move = Limit(flow + close, most) / p.Pace, Sprint = true };
        }

        // A ball in the air is attacked in the box and headed on when an opponent is there too. With time, it is brought down.
        Command MeetCross(Player p, Command c)
        {
            if (p.Cooldown > 0 || p.Kicking(Tick) || Ball.H <= .5f && Ball.Lift <= 1) return c;
            if (Dist(Ball.P + Ball.Velocity * .25f, p.P) > 4.5f) return c;
            var arrive = Ball.After(30);
            if (Dist(arrive.P, p.P) >= 3.2f || arrive.H <= .4f) return c;
            // Headed at goal from no further than the penalty spot or so: beyond it a header has neither pace nor aim.
            if (Quality(End - arrive.P.X * Direction(p.Team), Abs(arrive.P.Y), 1) > .27f)
            {
                c.Action = Act.Shoot;
                return c;
            }
            if (Space(p.Team, arrive.P) > 1.6f) return c;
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
            // He stands off side-on while the carrier is slow or comes straight at him; from one who is running past him he turns and runs.
            float pace = Len(carrier.Velocity);
            if (chasing && Dist(p.P, carrier.P) < 3.2f && (pace < 3.8f || pace < 6.5f && V.Dot(carrier.Velocity, Unit(p.P - carrier.P)) > .85f * pace))
            {
                c.Jockey = true;
                c.Sprint = false;
            }
            V bp = Ball.P + Ball.Velocity * soon;
            float exposed = Dist(bp, carrier.P + carrier.Velocity * soon);
            // From behind in his own box he stays on his feet: a mistimed tackle there is a penalty.
            if (InBox(carrier.P, Direction(carrier.Team)) && V.Dot(p.Face, carrier.Face) > .1f) return c;
            // The long backswing of a power shot leaves the ball to whoever sees it in time and is close enough.
            if (SeesKick(p, carrier) && carrier.KickKind == Kick.Shot && carrier.KickStyle == Style.Power && toBall < 3.5f)
            {
                (c.Move, c.Jockey, c.Sprint) = (Unit(bp - p.P), false, true);
                if (Dist(p.P + p.Velocity * soon, bp) < 1.15f && carrier.KickStrike - Tick > Lunge) (c.Action, c.Sprint) = (Act.Tackle, false);
                return c;
            }
            float rate = (.0025f + .0015f * Grade(p.Team)) * (1 + .7f * p.Is(Stat.Aggression));
            // Within shooting range nobody can wait for the swing, because it is over before he has seen it: he goes in on the guess that a shot is coming.
            rate *= carrier.P.X * Direction(carrier.Team) > 25 ? 6 : 1.6f;
            if ((chasing || p.Id == sides[p.Team].Cover) && Dist(p.P + p.Velocity * soon, bp) < 1.2f
                && (exposed > .6f || carrier.Shield < .2f && V.Dot(p.P - carrier.P, carrier.Face) > .3f)
                && Rand() < rate * (exposed > .8f ? 6 : 1))
            {
                c.Action = Act.Tackle;
                c.Sprint = false;
                return c;
            }
            if (Smothers(p, carrier, out V across) && Rand() < .24f + .12f * Grade(p.Team) + .14f * p.Is(Stat.Aggression)) return Lunging(p, c, across);
            // Last-ditch slide: only when the boot will reach the ball's predicted position before the carrier's next touch.
            if (Len(p.Velocity) > 4 && toBall is > 1.8f and < 6f && (exposed > .75f || carrier.TouchKind == 2 && exposed > .6f) && Slide(p, out V aim))
            {
                bool danger = carrier.P.X * Direction(carrier.Team) > 15 || V.Dot(carrier.P - p.P, new V(-Direction(p.Team), 0)) > 0;
                if (danger && Rand() < .36f + .12f * Grade(p.Team) + .1f * p.Is(Stat.Aggression)) return Lunging(p, c, aim);
            }
            return c;
        }

        // Ticks that the computer's players need to react to what somebody does: 0.30 s down to 0.18 s by level.
        int Awareness(int team) => Level[team] switch { 0 => 36, 1 => 31, 2 => 26, _ => 21 };

        // Whether a defender has had the time to see that the other one is about to kick.
        bool SeesKick(Player p, Player carrier) => carrier.Kicking(Tick) && Tick - carrier.SwingStart >= Awareness(p.Team) - 4 * p.Is(Stat.Reactions);

        // Where he thinks the ball will go. The body of the kicker deceives a beginner by up to 23 degrees and the best by up to 11.
        V ReadKick(Player p, Player carrier) => Rotate(carrier.KickDir, carrier.KickFeint * (.42f - .06f * Grade(p.Team)));

        // Throwing himself in front of a shot or a cross: his boot must cross the line of the ball just as it comes past.
        bool Smothers(Player p, Player carrier, out V aim)
        {
            aim = default;
            if (!SeesKick(p, carrier) || carrier.KickKind is not (Kick.Shot or Kick.Cross) || carrier.P.X * Direction(carrier.Team) < 25) return false;
            V to = Ball.P + ReadKick(p, carrier) * 1.6f - p.P;
            float t = (carrier.KickStrike - Tick + 9) * Dt, v0 = Max(Len(p.Velocity) * 1.1f, 7);
            aim = Unit(to);
            return V.Dot(aim, p.Face) > .3f && Abs(Len(to) - .92f - v0 * (1 - Exp(-1.1f * t)) / 1.1f) < .4f;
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
            c.Action = Act.Slide;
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
                float can = p.Reach(speed, t) + .45f;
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
                        if (SeesKick(p, c) && c.KickStrike <= Tick + k + 2) return false;
                        V predicted = c.P + c.Velocity * t;
                        if (Dist(predicted, b.P) < .63f) continue;
                        float along = V.Dot(c.P - p.P, Unit(to));
                        if (along < Len(to) - .2f && Abs(Cross2(Unit(to), c.P - p.P)) < .55f) return false;
                        // ...and the boot must arrive before the carrier can play his next touch.
                        float reach = (Dist(c.P, b.P) - .7f) / Max(Len(c.Velocity), 2.5f);
                        if (reach < t + .12f) continue;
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
            // Nothing better on: keep the ball rather than go somewhere with it.
            public bool Hold;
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
        float Jitter(int team) => 1 + Max(.02f, .12f * (3 - Grade(team)) + .06f) * (Rand() - .5f);

        // The CPU carrier compares shooting, passing, crossing and dribbling by the value each is likely to produce.
        Command Carry(Player p, Command c)
        {
            if (p.Kicking(Tick)) return c;
            if (p.Keeper && !p.Holding)
            {
                // The ball at a keeper's feet is played on at once, and hoofed upfield when somebody comes for it.
                if (Space(p.Team, p.P) < 11) return Hoof(p, c);
                p.Decision = Math.Min(p.Decision, Tick + 45);
            }
            // With somebody at the controls of his team, the taker waits for the call.
            if (setPiece && (routine.Running || sides[p.Team].Manned && !Overdue)) return c;
            if (Tick < p.Decision)
            {
                if (p.Holding || setPiece) return c;
                c.Move = Limit((p.Target - p.P) * 1.5f, p.Holds && Space(p.Team, p.P) > 4 ? .45f : 1);
                c.Sprint = !p.Holds && Space(p.Team, p.P + p.Face * 4) > 6 && !setPiece;
                c.Jockey = p.Shield > .3f;
                return c;
            }
            if (Aimed) return PlanSetPiece(p, c);
            float pressure = Max(0, 1 - Space(p.Team, p.P) / 4);
            var plan = Decide(p, pressure);
            // Trapped deep in his own half with nothing on: up the pitch with it.
            if (plan.Hold && pressure > .35f && Ball.P.X * Direction(p.Team) < -26) return Hoof(p, c);
            p.PlanTarget = plan.Target;
            p.PlanDest = plan.Point;
            p.PlanAct = plan.Action;
            p.PlanPower = plan.Power;
            giveGo = plan.Action == Act.Pass && plan.Target >= 0 && Ball.P.X * Direction(p.Team) > 10 && Rand() < .3f ? p.Id : -1;
            p.Decision = Tick + 8 + (int)(5 * (3 - Grade(p.Team)) + Rand() * 6);
            if (plan.Action == Act.None)
            {
                p.Target = plan.Point;
                // Committed to a carry: keep going for a few strides before reconsidering.
                p.Decision += 18 + (int)(Math.Min(Space(p.Team, p.P), 6) * 4);
                float room = Space(p.Team, plan.Point);
                c.Move = Limit(plan.Point - p.P, plan.Hold && pressure == 0 ? .45f : 1);
                c.Sprint = room > 5 && !plan.Hold;
                c.Jockey = pressure > .6f && (room < 2 || plan.Hold);
                p.Holds = plan.Hold;
                if (!plan.Hold) TakeOn(p, ref c, plan.Point);
                return c;
            }
            if (plan.Action == Act.Shoot && !p.Holding) c.Style = ShotStyle(p, pressure);
            c.Action = p.Holding && plan.Action is Act.Loft or Act.Cross ? Act.Shoot : plan.Action;
            c.Power = plan.Power;
            c.Move = Unit(plan.Point - p.P);
            return c;
        }

        // Get rid of it: long and high, to whoever is furthest from trouble upfield.
        Command Hoof(Player p, Command c)
        {
            int dir = Direction(p.Team);
            float best = float.MinValue;
            for (int i = p.Team * 11 + 1; i < p.Team * 11 + 11; i++)
            {
                var q = Players[i];
                float far = Dist(q.P, p.P), score = Min(Space(p.Team, q.P), 8) + .25f * (q.P.X - p.P.X) * dir - .1f * Abs(q.P.Y);
                if (q.SentOff || far is < 25 or > 60 || score <= best) continue;
                best = score;
                p.PlanTarget = i;
                p.PlanDest = q.P;
            }
            if (best == float.MinValue) { p.PlanTarget = -1; p.PlanDest = p.P + new V(dir * 45, 0); }
            p.PlanAct = c.Action = Act.Loft;
            p.PlanPower = c.Power = .8f;
            c.Move = Unit(p.PlanDest - p.P);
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
            if (foe == null || Rand() > .12f + .07f * Grade(p.Team) + .05f * p.Is(Stat.Dribbling) + (p.Has(Talent.Showman) ? .12f : 0)) return;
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
            if (distance is > 13 and < 25 && opens && pressure < .5f && Rand() < (p.Has(Talent.Curler) ? .85f : .6f)) return Style.Finesse;
            if (distance > (p.Has(Talent.Hammer) ? 17 : 21) && pressure < .4f && Rand() < (p.Has(Talent.Hammer) ? .75f : .45f)) return Style.Power;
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
                Value = float.MinValue
            };
            bool restart = restartKind is Phase.Throw or Phase.Corner or Phase.GoalKick;
            if (!p.Holding && !restart) ConsiderShot(ref plan, p, pressure);

            // Passes to feet, into space ahead of runners, and crosses into the box.
            float line = Line(p.Team);
            bool wide = Abs(Ball.P.Y) > 12 && Ball.P.X * dir > 26;
            // What he does not see he cannot play. The man next to him he always sees.
            float blind = Math.Clamp(.2f - .18f * p.Is(Stat.Vision), 0, .6f);
            for (int i = p.Team * 11 + 1; i < p.Team * 11 + 11; i++)
            {
                var q = Players[i];
                if (q.SentOff || q.Id == p.Id) continue;
                bool missed = Rand() < blind;
                if (missed && V.DistanceSquared(p.P, q.P) > 144) continue;
                // Never play a ball across the face of your own goal.
                if (q.P.X * dir < -38 && Abs(q.P.Y) < 22) continue;
                float d = Dist(Ball.P, q.P + q.Velocity * .5f);
                if (d < 4 || d > 55) continue;
                // From where he stands the passer cannot tell a step from level.
                if (restart || q.P.X * dir <= line + 1)
                {
                    ConsiderPass(ref plan, p, q);
                    if (!p.Holding && !missed) ConsiderThrough(ref plan, p, q);
                }
                if (wide && !p.Holding) ConsiderCross(ref plan, p, q);
            }

            // Pressed in his own half, he can always go back to the keeper if the way is clear.
            var back = Players[p.Team * 11];
            if (!p.Keeper && !setPiece && pressure > .35f && Ball.P.X * dir < 0 && Space(p.Team, back.P) > 12 && Dist(back.P, Ball.P) < 28) ConsiderPass(ref plan, p, back);
            if (!p.Holding && !setPiece && !p.Keeper) ConsiderDribble(ref plan, p, pressure);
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
            if (distance >= 31) return;
            float xg = Xg(Ball.P, p.Team, Player.Rate(Marksman(p, Ball.H > .4f ? Kick.Volley : Kick.Shot, distance)) * (1 - .3f * pressure));
            // Inside the box a shot is rarely wrong: the alternatives are crowded and the chance is gone in a moment.
            float value = xg * (InBox(Ball.P, dir) ? 2.8f : 1.3f) * Jitter(p.Team) - (1 - xg) * Loss;
            // A clear chance close in is always taken.
            if (xg > .3f) value = Max(value, xg * 2f);
            // Recycle a screened speculative attempt if the defenders have closed the lane.
            if (distance > 20 && xg < .045f && pressure < .75f) value *= .32f;
            plan.Offer(ref plan.Shot, value, Act.Shoot, plan.Point, -1, .8f);
        }

        // What giving the ball away costs beyond the ground lost: the rest of the move. What a high ball, which takes longer to control and gives everybody
        // time to get there, and a through ball that does not go behind anybody are worth less than one to feet.
        const float Loss = .004f, HighBall = .015f, Pointless = .02f;

        // Ground gained counts for itself, and more in a short match, which leaves no time to build up patiently.
        // A side that counters or plays it long values it more, one that keeps the ball less.
        float Gain(int team, V dest) => .0026f * (dest.X - Ball.P.X) * Direction(team)
            * (sides[team].Plan switch { Call.LongBall => 1.35f, Call.Counter => 1.15f, Call.Possession => .65f, _ => 1 } + .08f * sides[team].Mentality);

        // The gain if the ball arrives, less what the other side gains if it does not.
        float PassValue(int team, V dest, float safe, float risk) =>
            safe * (Threat(dest, team) * Room(dest, team) + Gain(team, dest)) - (1 - safe) * (Threat(Ball.P, 1 - team) * risk + Loss);

        void ConsiderPass(ref Plan plan, Player p, Player q)
        {
            int dir = Direction(p.Team);
            V feet = q.P + q.Velocity * .5f;
            if (q.Keeper)
            {
                // Back to the keeper: outside the posts, where a bad ball does no harm.
                feet.Y = (Ball.P.Y > 0 ? 1 : -1) * (Post + 2.5f);
                if (Abs(Ball.P.Y) < Post + 4) return;
            }
            float d = Dist(Ball.P, feet);
            bool air = d > 32 || p.Holding;
            float safe = PassSafety(p, feet, air ? Loft(d) : Launch(d, 6), air, q.Id);
            float value = PassValue(p.Team, feet, safe, .35f) * Jitter(p.Team) - (air ? HighBall : 0);
            // A pass towards his own line that runs on a few metres is a corner.
            if ((feet + Unit(feet - Ball.P) * 9).X * dir < -End) value -= .015f;
            if (sides[p.Team].GiveGoFrom == q.Id && Tick < sides[p.Team].GiveGoUntil) value += .02f;
            plan.Offer(ref plan.Pass, value, air && !p.Holding ? Act.Loft : Act.Pass, feet, q.Id, Math.Clamp(d / 35, .2f, 1));
        }

        // Through ball into the space ahead of a runner who is onside now.
        void ConsiderThrough(ref Plan plan, Player p, Player q)
        {
            int dir = Direction(p.Team);
            V forward = new V(dir, 0);
            bool running = q.RunUntil > Tick || V.Dot(q.Velocity, forward) > 5;
            if (!running || q.P.X * dir <= Ball.P.X * dir - 4) return;
            for (int lead = 4; lead <= 12; lead += 4)
            {
                V space = q.P + Unit(q.Velocity + forward * 4) * lead;
                space.X = dir * Min(space.X * dir, End - 6);
                space.Y = Math.Clamp(space.Y, -Side + 2, Side - 2);
                float d = Dist(Ball.P, space);
                float pace = Launch(d, 7);
                // Compare the runner's arrival to the pass with the actual through-ball speed.
                if (Arrive(q, space, .8f, 0) > RollTime(pace, d) + .35f) continue;
                float safe = PassSafety(p, space, pace, false, q.Id);
                bool behind = q.RunUntil > Tick || space.X * dir > Line(p.Team) - 3;
                plan.Offer(ref plan.Through, PassValue(p.Team, space, safe, .5f) * Jitter(p.Team) - (behind ? 0 : Pointless), Act.Through, space, q.Id, .5f);
            }
        }

        // Cross for a team-mate attacking the box.
        void ConsiderCross(ref Plan plan, Player p, Player q)
        {
            int dir = Direction(p.Team);
            V spot = q.Target;
            if (!InBox(spot, dir) || Abs(spot.Y) >= 9) return;
            float safe = PassSafety(p, spot, Whip(Dist(Ball.P, spot)), true, q.Id);
            // A cross is worth the header or volley it creates: contested in the air, so about a third of the spot's quality.
            float header = Quality(Max(.5f, End - spot.X * dir), Abs(spot.Y), 1) * .36f;
            float value = safe * Math.Max(header, Threat(spot, p.Team) * .5f) * (.6f + .4f * Room(spot, p.Team)) * Jitter(p.Team);
            plan.Offer(ref plan.Cross, value, Act.Cross, spot, q.Id, .6f);
        }

        // Running with the ball in any direction, or just keeping it: away from the opponent, across him or back.
        void ConsiderDribble(ref Plan plan, Player p, float pressure)
        {
            int dir = Direction(p.Team);
            V forward = new V(dir, 0), safest = p.P;
            float best = -1, sure = 0;
            for (int i = 0; i < 12; i++)
            {
                V way = Rotate(forward, i * PI / 6), point = p.P + way * 5.5f;
                float keep = DribbleKeep(p, point), ahead = V.Dot(way, forward);
                // Carrying is slower than a pass or shot: the defence recovers while it happens, so its gain is discounted.
                float value = (keep * keep * (Threat(point, p.Team) * .82f + Gain(p.Team, point)) - (1 - keep) * (Threat(p.P, 1 - p.Team) * .35f + Loss)) * Jitter(p.Team);
                plan.Offer(ref plan.Dribble, value, Act.None, point, -1, plan.Power);
                // Turning round takes time, and the ball is exposed meanwhile. Nor is there any safety near his own goal line.
                float ease = keep + .06f * ahead + .08f * V.Dot(way, p.Face) - Max(0, -30 - point.X * dir) * .03f;
                if (ease <= best) continue;
                best = ease; sure = keep; safest = point;
            }
            // Holding the ball is worth less the nearer the goal: the defence is setting itself, so act while the chance is there.
            float held = sure * Threat(Ball.P, p.Team) * (1 - .75f * pressure) * .5f - (1 - sure) * Loss;
            if (held <= plan.Value) return;
            plan.Offer(ref plan.Dribble, held, Act.None, safest, -1, plan.Power);
            plan.Hold = true;
        }
    }
}
