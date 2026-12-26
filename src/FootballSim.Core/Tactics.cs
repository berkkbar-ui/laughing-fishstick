using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // Team play off the ball: pressing, runs, support, marking and the shape in between.
    public sealed partial class Match
    {
        int PossessionTeam => Carrier >= 0 ? Carrier / 11 : Last / 11;

        // Team shape, planned every tenth tick: who presses and covers, who runs, and where everyone else stands.
        void Think(int team)
        {
            int dir = Direction(team);
            V goal = new V(-dir * End, 0), b = Ball.P;
            bool attack = PossessionTeam == team;
            float line = Line(team), speed = Len(Ball.Velocity);
            Coach(team);
            V lead = b + Unit(Ball.Velocity) * Roll(speed, .38f);
            PickPressers(team, lead, speed);
            if (!attack && Tick >= sides[team].ManualUntil && Dist(Players[Selected[team]].P, b) > 15)
                Selected[team] = sides[team].Chaser;
            var carrier = Carrier >= 0 ? Players[Carrier] : Dead ? Players[Last] : null;
            if (attack && carrier != null && !Dead)
            {
                PlanRun(carrier, line);
                PlanOverlap(carrier);
            }

            Span<int> marks = stackalloc int[11];
            if (!attack) PickMarks(team, marks);
            int supports = 0;
            for (int i = team * 11; i < team * 11 + 11; i++)
            {
                var p = Players[i];
                if (p.SentOff || i == Carrier || Dead && i == Last) continue;
                if (p.Keeper) Guard(p, goal, attack, lead);
                else if (Dead && SetPlace(p, attack, out V place)) p.Target = place;
                else if (i == Receiver) p.Target = ReceivePoint(p, speed);
                else if (i == sides[team].Chaser && Carrier < 0 && !Dead && (!attack || Receiver < 0)) p.Target = lead;
                else if (attack) p.Target = AttackPoint(p, carrier, line, ref supports);
                else p.Target = DefendPoint(p, carrier, goal, lead, marks[i - team * 11]);
                p.Haste = Hastens(p, attack, marks[i - team * 11]);
                // Whoever does not know his place is never quite where he should be.
                if (p.Strange > 0 && !p.Keeper && !Dead && i != Receiver && i != sides[team].Chaser)
                    p.Target += new V(Sin(Tick * .0031f + 1.7f * i), Sin(Tick * .0043f + 2.9f * i)) * (5 * p.Strange);
                if (Dead && !attack && !p.Keeper) p.Target = KeepOff(p.Target);
            }
        }

        // Who runs as fast as he can to where he belongs: whoever has the ball behind him while the others attack, whose man is getting away, who covers
        // the one at the ball, and who goes along when his side breaks.
        bool Hastens(Player p, bool attack, int mark)
        {
            int dir = Direction(p.Team);
            if (Dead || p.Keeper) return false;
            if (attack) return Breaking(p.Team) && Row(p) >= 1;
            if (p.Id == sides[p.Team].Cover) return true;
            if (mark >= 0 && Bursting(Players[mark]) && Dist(Players[mark].P, Ball.P) < 35) return true;
            // Near his own goal a good marker does not leave his man a yard, a poor one notices late that he has.
            if (mark >= 0 && Players[mark].P.X * dir < -20 && Dist(p.P, p.Target) > 1.9f - 1.3f * p.Is(Stat.Marking)) return true;
            return (p.P.X - Ball.P.X) * dir > 3 && Dist(p.P, p.Target) > 6 && Last >= 0 && Len(Players[Last].Velocity) > 4;
        }

        // Whether he plays his position in a certain way. Somebody lost in it has enough to do with the position itself.
        static bool Plays(Player p, Role role) => p.Role == role && p.Strange < .5f;

        // How gladly a man runs in behind, in metres of open space he would forgo for it.
        static float Eager(Player p) => 2.1f * p.Is(Stat.Movement) - 4 * p.Strange + (p.Strange >= .5f ? 0 : p.Role switch
        {
            Role.Runner => 2.5f, Role.Attacks or Role.CutsInside => 1, Role.TracksBack => -1.5f, Role.Target or Role.Link => -3, _ => 0
        });

        // How soon a defender can be where a man running with the ball will be by then. Whoever trails him never is.
        static float Confront(Player p, Player carrier)
        {
            float there = 0;
            for (float t = 0; t < 2; t += .2f)
            {
                there = Arrive(p, carrier.P + carrier.Velocity * t, 1, 0);
                if (there <= t + .2f) return there;
            }
            return 2 + there;
        }

        // The two outfield players nearest a loose ball become chaser and cover. Against a man on the ball it is the two who can
        // confront him first, and the one already at it stays at it unless somebody is clearly better placed.
        void PickPressers(int team, V lead, float speed)
        {
            float first = 99999, second = 99999;
            int before = sides[team].Chaser;
            for (int i = team * 11 + 1; i < team * 11 + 11; i++)
            {
                var p = Players[i];
                if (p.SentOff) continue;
                float d = i == Receiver ? -2
                    : i == Carrier || i == Last && speed < 10 && Dist(p.P, Ball.P) < 2.4f ? -1
                    : Carrier >= 0 && Carrier / 11 != team ? Confront(p, Players[Carrier]) - (i == before ? .15f : 0)
                    : V.DistanceSquared(p.P + p.Velocity * .16f, lead);
                if (d < first)
                {
                    second = first;
                    sides[team].Cover = sides[team].Chaser;
                    sides[team].Chaser = i;
                    first = d;
                }
                else if (d < second)
                {
                    second = d;
                    sides[team].Cover = i;
                }
            }
            if (Carrier < 0 && !Dead && Receiver >= 0 && Receiver / 11 != team && Tick - Players[Last].LastAction >= Reading(team)) StepIn(team);
        }

        // Ticks until the computer's defenders set out for a pass: from a third of a second down to a fifth, which is what people take to see and decide.
        int Reading(int team) => (int)(40 - 5 * Grade(team));

        // Reading a pass: the defender who can get to its path before the receiver does steps in and goes for it.
        void StepIn(int team)
        {
            const int stride = 6;
            var b = Ball;
            var to = Players[Receiver];
            for (int k = 0; k < 26; k++)
            {
                float t = k * stride * Dt;
                if (b.H < 1.3f)
                {
                    int best = -1;
                    float first = t;
                    for (int i = team * 11 + 1; i < team * 11 + 11; i++)
                    {
                        var p = Players[i];
                        if (p.SentOff || p.Cooldown > 20 || p.Slide > 0) continue;
                        // Nobody runs faster than ten metres a second: most are ruled out without the exact sum.
                        if (Dist(p.P, b.P) * .1f > first + .06f) continue;
                        float there = Arrive(p, b.P, .6f + .25f * p.Is(Stat.Interceptions), Max(0, .12f - .12f * p.Is(Stat.Interceptions) - (p.Has(Talent.Reader) ? .06f : 0)) + .3f * p.Strange);
                        if (there < first) { first = there; best = i; }
                    }
                    if (best >= 0)
                    {
                        if (best != sides[team].Chaser) { sides[team].Cover = sides[team].Chaser; sides[team].Chaser = best; }
                        return;
                    }
                    if (Arrive(to, b.P, .8f, 0) <= t) return;
                }
                for (int i = 0; i < stride; i++) b.Step();
            }
        }

        // Plan one run in behind per think when the carrier can play forward.
        void PlanRun(Player carrier, float line)
        {
            int team = carrier.Team, dir = Direction(team), runners = 0;
            float bx = Ball.P.X * dir;
            for (int i = team * 11; i < team * 11 + 11; i++)
                if (Players[i].RunUntil > Tick) runners++;
            bool breaking = Breaking(team);
            if (runners >= (breaking || sides[team].Mentality > 0 ? 3 : 2) || bx <= -30 || V.Dot(carrier.Face, new V(dir, 0)) <= .2f
                || Tick < sides[team].NextRun || Rand() >= (.32f + .06f * Grade(team)) * 2.2f * (breaking ? 2 : 1)) return;
            Player? runner = null;
            float bestGap = 3, across = 0;
            for (int i = team * 11 + 1; i < team * 11 + 11; i++)
            {
                var q = Players[i];
                if (q.SentOff || i == Carrier || q.RunUntil > Tick || Row(q) == 0 || Plays(q, Role.Holds)) continue;
                float ax = q.P.X * dir;
                if (ax < bx - 5 || ax > line + .5f) continue;
                float eager = Eager(q);
                // The hole in the back line that is easiest to reach from where he is.
                for (int k = -2; k <= 2; k++)
                {
                    float y = Math.Clamp(q.P.Y + 5.5f * k, -26, 26), gap = Space(team, new V(dir * (line + 5), y)) - .55f * Math.Abs(k) + eager;
                    if (gap > bestGap) { bestGap = gap; runner = q; across = y; }
                }
            }
            if (runner == null) return;
            Send(runner, new V(dir * Min(End - 7, line + 10), across * .85f), breaking);
            sides[team].NextRun = Tick + (int)((breaking ? 32 : 73) * (1 - .25f * sides[team].Mentality) * (sides[team].Plan switch { Call.Possession => 1.6f, Call.LongBall => .75f, _ => 1 }));
            Teams[team].Runs++;
        }

        // Send a man on a run. A clever one does not always go straight there: he may show for the ball first and then spin away
        // behind his marker, or hold his run on the line and go a moment later.
        void Send(Player p, V goal, bool direct)
        {
            int dir = Direction(p.Team);
            float kind = direct || Level[p.Team] == 0 ? 0 : Rand();
            // Not everyone waits for the ball to be played. Good movers do more often.
            p.Dart(goal, Tick + 170, Rand() < .5f - .2f * p.Is(Stat.Movement) ? 1.2f * Rand() : -.3f);
            if (kind < .5f) return;
            V first = kind < .8f ? p.P + Unit(Ball.P - p.P) * 4 : new V(dir * (Line(p.Team) - .6f), Lerp(p.P, goal, .35f).Y);
            p.RunTarget = first;
            p.RunTurn = Tick + (kind < .8f ? 48 : 62);
            p.RunUntil += p.RunTurn - Tick;
        }

        // The nearest free man comes towards the carrier for a short pass.
        void ComeShort(Player carrier)
        {
            Player? best = null;
            float near = 26;
            for (int i = carrier.Team * 11 + 1; i < carrier.Team * 11 + 11; i++)
            {
                var q = Players[i];
                float d = Dist(q.P, carrier.P);
                if (q.SentOff || i == carrier.Id || d < 7 || d >= near) continue;
                near = d;
                best = q;
            }
            if (best == null) return;
            best.Dart(carrier.P + Unit(best.P - carrier.P) * 6, Tick + 150);
        }

        // Overlap: the full-back on the ball side goes outside a wide carrier in the attacking half.
        void PlanOverlap(Player carrier)
        {
            int team = carrier.Team, dir = Direction(team);
            float bx = Ball.P.X * dir;
            if (Abs(carrier.P.Y) <= 15 || bx <= -5 || Tick < sides[team].NextOverlap || Rand() >= .25f) return;
            for (int i = team * 11 + 1; i < team * 11 + 11; i++)
            {
                var q = Players[i];
                float y = Station(q).Y;
                if (q.SentOff || Row(q) != 0 || Abs(y) <= 15 || Sign(y * dir) != Sign(carrier.P.Y) || q.RunUntil >= Tick || !Plays(q, Role.Overlaps)) continue;
                sides[team].NextOverlap = Tick + 480;
                q.Dart(new V(dir * Min(End - 10, bx + 12), Sign(carrier.P.Y) * 29), Tick + 180);
                Teams[team].Runs++;
                return;
            }
        }

        // Where the intended receiver meets a pass: along its line on the ground, under it in the air.
        V ReceivePoint(Player p, float speed)
        {
            V b = Ball.P;
            if (Ball.H > R)
                return b + Ball.Velocity * Max(.2f, (Ball.Lift + Sqrt(Max(0, Ball.Lift * Ball.Lift + 2 * Gravity * (Ball.H - 1)))) / Gravity);
            V axis = Unit(Ball.Velocity);
            float along = V.Dot(p.P - b, axis);
            return b + axis * Max(0, Min(along + (through ? 4 : -1), Roll(speed, 3)));
        }

        V AttackPoint(Player p, Player? carrier, float line, ref int supports)
        {
            int team = p.Team, dir = Direction(team), row = Row(p);
            V b = Ball.P, slot = Station(p);
            float bx = b.X * dir, bold = sides[team].Mentality;
            var plan = sides[team].Plan;
            if (p.RunUntil > Tick)
            {
                if (p.RunTurn >= 0 && Tick >= p.RunTurn) (p.RunTarget, p.RunTurn) = (p.RunNext, -1);
                V run = p.RunTarget;
                // Hold the line until the ball is played.
                if (run.X * dir > line + p.Early && Last != p.Id) run.X = dir * (line + p.Early);
                if (Dist(p.P, p.RunTarget) < 1.5f && p.RunTurn < 0) p.RunUntil = -1;
                return run;
            }
            // In possession the team steps up: forwards play on the last defender's shoulder,
            // midfield level with or just behind the ball, the back line about 25 m behind it.
            bool wide = Abs(slot.Y) > 16;
            float x = bx * .66f + slot.X * 1.05f + 3 + 2.4f * bold;
            if (row == 2) x = Max(x, line - (Abs(slot.Y) < 6 ? 1.2f : 3.5f));
            if (row == 1) x = Max(x, bx - 3 + 1.5f * bold);
            // A bold side sends its full-backs up as well.
            if (row == 0) x = Max(x, Min(bx - 26 + (wide ? 6 : 2) * bold, 5 + (wide ? 5 : 1) * Max(0, bold)));
            if (row >= 1 && Breaking(team)) x += 5;
            if (wide && row >= 1 && slot.Y * dir * b.Y > 0) x += 8;
            float y = slot.Y * dir * (wide ? 1.2f : 1.05f) + .3f * b.Y;
            if (p.Strange < .5f) (x, y) = Interpret(p, x, y, slot.Y * dir, bx, line);
            x = Math.Clamp(x, -43, Min(48, line - .6f));
            V target = new V(dir * x, Math.Clamp(y, -31, 31));
            if (carrier != null && Abs(b.Y) > 13 && bx > 26)
            {
                // Box arrivals for the cross: near post, far post and the penalty spot.
                float s = Sign(b.Y);
                if (row == 2 && slot.Y * dir * s >= 0) target = new V(dir * Min(line - .3f, 47), s * 2.5f);
                else if (row == 2) target = new V(dir * Min(line - .3f, 46), -s * 3.5f);
                else if (row == 1 && Abs(slot.Y) < 15 && !Plays(p, Role.Holds)) target = Plays(p, Role.Attacks) ? new V(dir * Min(line - .3f, 41), -s) : new V(dir * Min(line - .3f, 36), s * 4);
            }
            else if (carrier != null && (row >= 1 ? supports < (plan == Call.Possession ? 3 : 2) && Dist(p.P, b) < 22 : supports < 1 && Dist(p.P, b) < 18))
            {
                target = Support(p, carrier, line, target);
                supports++;
            }
            return sides[team].GiveGoFrom == p.Id && Tick < sides[team].GiveGoUntil ? p.RunTarget : target;
        }

        // What a man's role makes of his place while his team has the ball. side: the middle of his place across the pitch.
        (float X, float Y) Interpret(Player p, float x, float y, float side, float bx, float line) => p.Role switch
        {
            // Beside the holding man, one more to pass to and one more to come through the middle.
            Role.StepsUp => (Max(x, Min(bx - 13, 12)), .55f * y),
            Role.StaysHome => (x - 6, y),
            Role.Overlaps => (x + 6, y),
            Role.TucksIn => (x + 9, .45f * side + .3f * Ball.P.Y),
            Role.Holds => (Min(x, bx - 11), .8f * y),
            Role.Attacks => (Max(x, Min(bx + 7, line - 5)), y),
            // With the ball on the far side he comes in a little: nobody finds him out there.
            Role.HugsTheLine => (x, Sign(side) * (Ball.P.Y * side < -100 ? 22 : 30)),
            Role.CutsInside when bx > 0 => (x, .5f * side + .3f * Ball.P.Y),
            Role.TracksBack => (x - 5, y),
            Role.Target => (Max(x, line - .8f), .5f * side + .15f * Ball.P.Y),
            Role.Link => (Min(x, Max(line - 10, bx + 5)), y),
            _ => (x, y)
        };

        // How far up the pitch, in metres from his place, he waits while the others have the ball.
        static float Idle(Player p) => p.Strange >= .5f ? 0 : p.Role switch
        {
            Role.TracksBack => -6, Role.HugsTheLine or Role.CutsInside or Role.Runner => 2, Role.Link => -5, Role.Holds => -2, Role.Attacks => 3, _ => 0
        };

        // Defending: press, cover, then a compact block with goal-side marking.
        V DefendPoint(Player p, Player? carrier, V goal, V lead, int marked)
        {
            int team = p.Team, dir = Direction(team);
            V b = Ball.P;
            float bx = b.X * dir;
            if (p.Id == sides[team].Chaser)
            {
                // A keeper with the ball in his hands is left alone.
                if (carrier is { Holding: true, Keeper: true }) return carrier.P + new V(-dir * 11, 0);
                V threat = carrier != null ? carrier.P + carrier.Velocity * Math.Clamp(Dist(p.P, carrier.P) / 12, .3f, .9f) : lead;
                return threat + Unit(goal - threat) * (carrier == null ? 0 : (bx < -22 || Hunting(team) ? 1 : Math.Clamp(1.35f - .3f * p.Is(Stat.Aggression), 1, 1.8f)));
            }
            bool hunting = Hunting(team);
            if (p.Id == sides[team].Cover && bx < 25)
            {
                var presser = Players[sides[team].Chaser];
                // The second man shuts the way out behind the first.
                if (hunting && carrier != null) return carrier.P + Unit(carrier.P - presser.P) * 2.4f;
                return presser.P + Unit(goal - presser.P) * 4.5f + new V(0, -Sign(b.Y) * 1.5f);
            }
            V zone = Zone(p);
            if (marked < 0 || InForce(team, Call.Trap) && Row(p) == 0) return zone;
            var mark = Players[marked];
            // Goal-side and a step off: tight near goal or on a runner, zonal in midfield.
            float own = mark.P.X * dir;
            float gap = (own < -30 ? 1.4f : own < -15 ? 2.1f : hunting ? 2.2f : 3.4f) * (1 - .5f * p.Is(Stat.Marking)) * (Plays(p, Role.StepsOut) ? .65f : 1);
            V goalSide = mark.P + mark.Velocity * (.25f + .15f * p.Is(Stat.Marking)) + Unit(goal - mark.P) * gap + Unit(b - mark.P) * .6f;
            float w = Bursting(mark) ? .84f : own < -30 ? .8f : own < -10 ? .7f : .4f;
            w += .24f * p.Is(Stat.Marking) - .35f * p.Strange + (Plays(p, Role.StepsOut) ? .15f : 0);
            if (Dist(mark.P, b) > 30) w *= .4f;
            return Lerp(zone, goalSide, Math.Clamp(w + .04f * (Grade(team) - 2), 0, .9f));
        }

        // Running in behind, by plan or by pace toward the other goal.
        bool Bursting(Player p) => p.RunUntil > Tick || V.Dot(p.Velocity, new V(Direction(p.Team), 0)) > 4;

        // Where a defender stands with nobody to mark: the shape moves with the ball and narrows towards it. The wide men of a
        // front three come back beside the midfield, so that the team defends with eight or nine.
        V Zone(Player p)
        {
            int dir = Direction(p.Team);
            V slot = Station(p);
            var side = sides[p.Team];
            float bx = Ball.P.X * dir, step = 1.8f * side.Mentality + (Hunting(p.Team) ? 5 : 0);
            // A side that counters lets the others come as far as the middle.
            if (side.Plan == Call.Counter) step -= 4 * Math.Clamp(bx / 25, 0, 1);
            // The line steps up together, to leave whoever is behind it offside.
            if (InForce(p.Team, Call.Trap) && Row(p) == 0) step += 9;
            if (Row(p) == 2 && Abs(slot.Y) > 12) slot.X -= 5 * Math.Clamp((18 - bx) / 18, 0, 1);
            float x = Math.Clamp(bx * .66f + slot.X - 9 + step + Idle(p), -45.5f, 30);
            // The back line keeps the gaps between its men small.
            return new V(dir * x, Math.Clamp(slot.Y * dir * (Row(p) == 0 ? .58f : .8f) + .35f * Ball.P.Y, -30, 30));
        }

        // Share out the attackers, the most dangerous pairing first, so that no two defenders follow the same man.
        void PickMarks(int team, Span<int> mark)
        {
            mark.Fill(-1);
            Span<V> zone = stackalloc V[11];
            for (int i = 1; i < 11; i++) zone[i] = Zone(Players[team * 11 + i]);
            int dir = Direction(team), taken = 0;
            for (int round = 0; round < 10; round++)
            {
                int who = -1, whom = -1;
                float bestRisk = 0;
                for (int j = (1 - team) * 11 + 1; j < (1 - team) * 11 + 11; j++)
                {
                    var a = Players[j];
                    if (a.SentOff || j == Carrier || (taken & (1 << j)) != 0) continue;
                    float danger = Math.Clamp((a.P.X * -dir + End) / (2 * End), 0, 1);
                    for (int i = 1; i < 11; i++)
                    {
                        int id = team * 11 + i;
                        if (mark[i] >= 0 || Players[id].SentOff || id == sides[team].Chaser || id == sides[team].Cover) continue;
                        float far = Dist(a.P, zone[i]);
                        float risk = (Bursting(a) ? 1.6f : 1) * (1 + 2 * danger) / (2 + far);
                        if (far > 18 || risk <= bestRisk) continue;
                        bestRisk = risk;
                        who = i;
                        whom = j;
                    }
                }
                if (who < 0) return;
                mark[who] = whom;
                taken |= 1 << whom;
            }
        }

        // A support position: an angle off the carrier with a clear lane and space around it.
        V Support(Player p, Player carrier, float line, V fallback)
        {
            int dir = Direction(p.Team);
            V best = fallback;
            float bestScore = float.MinValue;
            for (int i = 0; i < 9; i++)
            {
                float a = (i - 4) * .38f;
                for (int r = 0; r < 2; r++)
                {
                    float dist = 9 + 6 * r;
                    V spot = carrier.P + Rotate(new V(dir, 0), a) * dist;
                    if (Abs(spot.Y) > Side - 2 || Abs(spot.X) > End - 3 || spot.X * dir > line - .5f) continue;
                    float lane = 9;
                    for (int n = 0; n < 22; n++)
                    {
                        var o = Players[n];
                        if (o.SentOff || o.Team == p.Team) continue;
                        V rel = o.P - carrier.P, path = spot - carrier.P;
                        float t = Math.Clamp(V.Dot(rel, path) / path.LengthSquared(), 0, 1);
                        lane = Min(lane, Dist(o.P, carrier.P + path * t));
                    }
                    float score = Min(lane, 5) * 1.5f + Min(Space(p.Team, spot), 7) + (spot.X - carrier.P.X) * dir * .25f - Dist(p.P, spot) * .25f;
                    if (score > bestScore) { bestScore = score; best = spot; }
                }
            }
            return best;
        }
    }
}
