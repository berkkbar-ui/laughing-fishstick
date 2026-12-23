using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // What a player at the controls adds to the basic orders: skill moves, shot styles, containing, pressing and
    // directional switching. CPU players do not use these, so a match without a human is unaffected.
    public sealed partial class Match
    {
        int[] pressing = { -1, -1 }, pressUntil = { -1, -1 }, calledOut = { -1, -1 };

        public static int TrickTicks(Trick trick) => trick switch
        {
            Trick.Stepover => 54,
            Trick.Feint => 48,
            Trick.Roll => 46,
            Trick.Drag => 54,
            Trick.Spin => 88,
            Trick.FakeShot => 48,
            _ => 0
        };

        // Share of the move after which the ball and the body leave on the new line.
        static float TurnPoint(Trick trick) => trick switch { Trick.Roll => .2f, Trick.Drag => .3f, Trick.Spin => .35f, _ => .5f };

        bool StartTrick(Player p, Command cmd)
        {
            if (Carrier != p.Id || p.Holding || p.Keeper || setPiece || Ball.H > R + .1f || Dist(Ball.P, p.P) > 1.35f || Tick - p.TrickTick < 66) return false;
            V face = p.Face, stick = cmd.Move == default ? default : Unit(cmd.Move);
            float side = Cross2(face, cmd.Look) >= 0 ? 1 : -1;
            // The angle of the way out from the facing: chosen with the left stick, within what each move allows.
            float wish = stick == default ? 0 : Atan2(Cross2(face, stick), V.Dot(face, stick));
            float exit = cmd.Trick switch
            {
                Trick.Stepover => stick == default || Abs(wish) < .15f ? -side * .55f : Math.Clamp(wish, -1.1f, 1.1f),
                Trick.Feint => stick == default || Abs(wish) < .15f ? -side * .8f : Math.Clamp(wish, -1.3f, 1.3f),
                Trick.Roll => side * 1.35f,
                Trick.Drag => stick == default || Abs(wish) < 1.7f ? PI * .98f * side : wish,
                Trick.Spin => stick == default ? side * .4f : Math.Clamp(wish, -.8f, .8f),
                _ => stick == default ? -side * 1.2f : Math.Clamp(wish, -2.4f, 2.4f)
            };
            p.Trick = cmd.Trick;
            p.TrickTick = Tick;
            p.TrickFrom = face;
            p.TrickExit = Unit(Rotate(face, exit));
            p.TrickSpeed = Len(p.Velocity);
            p.KickFoot = side > 0 ? 0 : 1;
            p.IntentUntil = -1;
            Teams[p.Team].Dribbles++;
            TrickMotion(p);
            return true;
        }

        void TrickMotion(Player p)
        {
            int age = Tick - p.TrickTick, total = TrickTicks(p.Trick);
            if (Carrier != p.Id) { p.Trick = Trick.None; return; }
            float u = age / (float)total, turn = TurnPoint(p.Trick);
            bool leaving = u >= turn;
            float pace = p.Trick switch
            {
                Trick.Roll => 2.9f,
                Trick.Drag => leaving ? 2.6f + 2.4f * (u - turn) : .6f,
                Trick.FakeShot => leaving ? 4.2f : 1.6f,
                Trick.Spin => Math.Clamp(p.TrickSpeed * .85f, 2.4f, 5),
                // The burst out of a feint is the reward for it.
                _ => leaving ? Math.Clamp(p.TrickSpeed * 1.05f + 1.2f, 3.6f, p.Pace * .92f) : Math.Clamp(p.TrickSpeed * .8f, 1.2f, 4.6f)
            };
            V heading = leaving ? p.TrickExit : p.TrickFrom;
            p.Velocity += Limit(heading * pace - p.Velocity, 15 * Dt);
            if (leaving && p.Trick != Trick.Roll)
            {
                float angle = Atan2(Cross2(p.Face, heading), V.Dot(p.Face, heading));
                p.Face = Unit(Rotate(p.Face, Math.Clamp(angle, -10 * Dt, 10 * Dt)));
            }
            p.Shield = 0;
            p.Advance(Dt);
            p.Travel();
            p.Cooldown--;
            if (age == (int)(total * turn)) Deceive(p);
        }

        // The ball stays with the feet: before the turn ahead of the body, after it on the way out.
        void TrickBall(Player p)
        {
            if (Dist(Ball.P, p.P) > 1.6f) { Carrier = -1; p.Trick = Trick.None; Ball.Step(); Loose(); return; }
            float u = (Tick - p.TrickTick) / (float)TrickTicks(p.Trick);
            V lead = u >= TurnPoint(p.Trick) ? p.TrickExit * .58f : p.TrickFrom * .5f;
            V move = p.P + p.Velocity * .1f + lead - Ball.P;
            Ball.Velocity = Limit(move / .11f, 7.5f);
            Ball.P += Ball.Velocity * Dt;
            Ball.H = R;
            Ball.Lift = 0;
            Ball.Spin = 0;
            if (Tick - p.TouchTick > 22) { p.TouchTick = Tick; p.TouchKind = 9; p.TouchFoot = p.KickFoot; }
        }

        // CPU defenders close in front may bite: they step the way the move pretended to go.
        void Deceive(Player p)
        {
            for (int i = (1 - p.Team) * 11; i < (1 - p.Team) * 11 + 11; i++)
            {
                var o = Players[i];
                V gap = o.P - p.P;
                if (o.SentOff || o.Keeper || gap.LengthSquared() > 7.5f || V.Dot(gap, p.TrickFrom) < -.3f) continue;
                float chance = .30f + 1.4f * (p.Skill - .79f) + .07f * (3 - Level[o.Team]);
                if (Rand() >= chance) continue;
                o.FooledUntil = Tick + 34 + (int)(Rand() * 22);
                float away = Cross2(p.TrickFrom, p.TrickExit) >= 0 ? -1 : 1;
                o.FooledMove = Unit(Left(p.TrickFrom) * away - p.TrickFrom * .3f) * .7f;
            }
        }

        // A second press of shoot during the backswing keeps the ball down; pass during the backswing turns the shot into a fake.
        bool Restyle(Player p, Command order, int left, bool own)
        {
            if (p.KickKind != Kick.Shot || left < 5) return false;
            if (order.Style == Style.Low && p.KickStyle == Style.Normal) p.KickStyle = Style.Low;
            if (order.Trick != Trick.FakeShot || !own || setPiece) return false;
            p.KickKind = Kick.None;
            p.TrickTick = -1000;
            return StartTrick(p, order);
        }

        // Replace the flight of a normal shot by a finesse, low, power or chipped one with the same aim and error.
        void StyleShot(Player p, float distance, float aim, float error, float power, float composure)
        {
            V goal = new V(Direction(p.Team) * End, 0) - Ball.P;
            V carried = p.Velocity * .15f;
            switch (p.KickStyle)
            {
                case Style.Finesse:
                {
                    // The inside of the foot bends the ball: it starts outside the post and curls in.
                    float speed = 15 + 7 * power + 3 * composure, time = distance / (speed * .88f);
                    Ball.Spin = p.KickFoot == 1 ? 34 : -34;
                    float bend = .5f * .007f * Ball.Spin * speed * time * time * Direction(p.Team);
                    Ball.Velocity = Unit(goal + new V(0, Math.Clamp(aim, -3.2f, 3.2f) + error * .62f - bend)) * speed + carried;
                    Ball.Lift = .8f + distance * .15f + Max(0, power - .85f) * 14;
                    break;
                }
                case Style.Low:
                    Ball.Velocity = Unit(goal + new V(0, aim + error * .9f)) * (19 + 9 * power + 2 * composure) + carried;
                    Ball.Lift = .5f + .02f * distance;
                    Ball.Spin *= .4f;
                    break;
                case Style.Power:
                    Ball.Velocity = Unit(goal + new V(0, aim * .9f + error * 1.25f)) * (24 + 9 * power + 2 * composure) + carried;
                    Ball.Lift = Max(.6f, distance * .1f) + Max(0, power - .9f) * 16;
                    Ball.Spin *= .25f;
                    break;
                case Style.Chip:
                {
                    // High enough over the keeper to come down under the bar.
                    float speed = Math.Clamp(5.5f + distance * .55f + 3 * (power - .6f), 7, 17), time = distance / (speed * .94f);
                    Ball.Velocity = Unit(goal + new V(0, aim * .75f + error * .8f)) * speed;
                    Ball.Lift = (1.1f + .5f * Gravity * time * time) / time;
                    Ball.Spin = 0;
                    break;
                }
            }
        }

        // The orders of a defending human: contain, second-man press, calling the keeper out, and the jockeying stance.
        Command Defend(Player p, Command order)
        {
            int team = p.Team;
            p.Jockeying = order.Jockey && Carrier != p.Id && Dist(p.P, Ball.P) < 14;
            if (Carrier < 0 || Players[Carrier].Team == team) return order;
            if (order.Rush) calledOut[team] = Tick + 10;
            if (order.Press)
            {
                if (pressUntil[team] < Tick || pressing[team] == p.Id) pressing[team] = NearestMate(p, Players[Carrier].P);
                pressUntil[team] = Tick + 10;
            }
            return order.Contain && !p.Keeper ? Shadow(p, order) : order;
        }

        // Stay goal-side of the carrier, two metres off, facing the ball.
        Command Shadow(Player p, Command order)
        {
            var c = Players[Carrier];
            V own = new V(-Direction(p.Team) * End, 0);
            V spot = c.P + c.Velocity * .3f + Unit(own - c.P) * (1.9f - .5f * Math.Clamp(V.Dot(order.Move, Unit(c.P - p.P)), -1, 1));
            V gap = spot - p.P;
            float far = Len(gap);
            order.Move = Limit(gap * 1.6f, 1);
            order.Jockey = far < 3.2f;
            order.Sprint = order.Sprint || far > 5;
            p.Jockeying = far < 4;
            return order;
        }

        // The called second man runs at the carrier and jockeys once he is there.
        Command Close(Player p, Command order)
        {
            if (Carrier < 0 || Players[Carrier].Team == p.Team || p.Keeper) return order;
            var c = Players[Carrier];
            V gap = c.P + c.Velocity * .35f - p.P;
            float far = Len(gap);
            order.Move = Unit(gap);
            order.Sprint = far > 2.2f;
            if (far < 1.25f && p.Cooldown <= 0 && Tick % 24 == p.Id % 24) order.Action = Act.Tackle;
            return order;
        }

        int NearestMate(Player p, V spot)
        {
            int best = -1;
            float near = 1e9f;
            for (int i = p.Team * 11 + 1; i < p.Team * 11 + 11; i++)
            {
                var q = Players[i];
                float d = V.DistanceSquared(q.P, spot);
                if (q.SentOff || i == p.Id || d >= near) continue;
                near = d;
                best = i;
            }
            return best;
        }

        // The team-mate best in line with the right stick, seen from the player now under control.
        public int SwitchTowards(int team, V look)
        {
            V from = Players[Selected[team]].P, along = Unit(look);
            int best = Selected[team];
            float bestScore = float.MaxValue;
            for (int i = team * 11 + 1; i < team * 11 + 11; i++)
            {
                var q = Players[i];
                if (q.SentOff || i == Selected[team]) continue;
                V gap = q.P - from;
                float far = V.Dot(gap, along), off = Abs(Cross2(along, gap));
                if (far < .5f) continue;
                float score = far + off * 1.8f;
                if (score < bestScore) { bestScore = score; best = i; }
            }
            return best;
        }
    }
}
