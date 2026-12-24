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
            float urgency = Period % 2 == 1 && Remaining < half * .3f ? Sign(Teams[1 - team].Goals - Teams[team].Goals) * 4 : 0;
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
            if (!attack) PickMarks(team, urgency, marks);
            int supports = 0;
            for (int i = team * 11; i < team * 11 + 11; i++)
            {
                var p = Players[i];
                if (p.SentOff || i == Carrier || Dead && i == Last) continue;
                if (p.Keeper) Guard(p, goal, attack, lead);
                else if (Dead && SetPlace(p, attack, out V place)) p.Target = place;
                else if (i == Receiver) p.Target = ReceivePoint(p, speed);
                else if (i == sides[team].Chaser && Carrier < 0 && !Dead && (!attack || Receiver < 0)) p.Target = lead;
                else if (attack) p.Target = AttackPoint(p, carrier, line, urgency, ref supports);
                else p.Target = DefendPoint(p, carrier, goal, lead, urgency, marks[i - team * 11]);
                if (Dead && !attack && !p.Keeper) p.Target = KeepOff(p.Target);
            }
        }

        // The two outfield players nearest the ball become chaser and cover. 
        void PickPressers(int team, V lead, float speed)
        {
            float first = 99999, second = 99999;
            for (int i = team * 11 + 1; i < team * 11 + 11; i++)
            {
                var p = Players[i];
                if (p.SentOff) continue;
                float d = i == Receiver ? -2
                    : i == Carrier || i == Last && speed < 10 && Dist(p.P, Ball.P) < 2.4f ? -1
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
            if (Carrier < 0 && !Dead && Receiver >= 0 && Receiver / 11 != team && Tick - Players[Last].LastAction >= 28 - 5 * Level[team]) StepIn(team);
        }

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
                        float there = Arrive(p, b.P, .6f, 0);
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
            if (runners >= (breaking ? 3 : 2) || bx <= -30 || V.Dot(carrier.Face, new V(dir, 0)) <= .2f
                || Tick < sides[team].NextRun || Rand() >= (.2f + .05f * Level[team]) * (breaking ? 2 : 1)) return;
            Player? runner = null;
            float bestGap = 0;
            for (int i = team * 11 + 1; i < team * 11 + 11; i++)
            {
                var q = Players[i];
                if (q.SentOff || i == Carrier || q.RunUntil > Tick || Row(q) == 0) continue;
                float ax = q.P.X * dir;
                if (ax < bx - 5 || ax > line + .5f) continue;
                float gap = Space(team, new V(dir * (line + 6), q.P.Y));
                if (gap > bestGap) { bestGap = gap; runner = q; }
            }
            if (runner == null || bestGap <= 3) return;
            runner.RunUntil = Tick + 170;
            sides[team].NextRun = Tick + (breaking ? 90 : 240);
            runner.RunTarget = new V(dir * Min(End - 7, line + 10), Math.Clamp(runner.P.Y * .75f, -22, 22));
            Teams[team].Runs++;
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
                float y = Slot(q).Y;
                if (q.SentOff || Row(q) != 0 || Abs(y) <= 15 || Sign(y * dir) != Sign(carrier.P.Y) || q.RunUntil >= Tick) continue;
                q.RunUntil = Tick + 180;
                sides[team].NextOverlap = Tick + 480;
                q.RunTarget = new V(dir * Min(End - 10, bx + 12), Sign(carrier.P.Y) * 29);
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

        V AttackPoint(Player p, Player? carrier, float line, float urgency, ref int supports)
        {
            int team = p.Team, dir = Direction(team), row = Row(p);
            V b = Ball.P, slot = Slot(p);
            float bx = b.X * dir;
            if (p.RunUntil > Tick)
            {
                V run = p.RunTarget;
                // Stay onside until the ball is played.
                if (run.X * dir > line - .3f && Last != p.Id) run.X = dir * (line - .3f);
                if (Dist(p.P, p.RunTarget) < 1.5f) p.RunUntil = -1;
                return run;
            }
            // In possession the team steps up: forwards play on the last defender's shoulder,
            // midfield level with or just behind the ball, the back line about 25 m behind it.
            bool wide = Abs(slot.Y) > 16;
            float x = bx * .66f + slot.X * 1.05f + 3 + urgency;
            if (row == 2) x = Max(x, line - (Abs(slot.Y) < 6 ? 1.2f : 3.5f));
            if (row == 1) x = Max(x, bx - 3);
            if (row == 0) x = Max(x, Min(bx - 26, 5));
            if (row >= 1 && Breaking(team)) x += 5;
            if (wide && row >= 1 && slot.Y * dir * b.Y > 0) x += 8;
            x = Math.Clamp(x, -43, Min(48, line - .6f));
            float y = slot.Y * dir * (wide ? 1.2f : 1.05f) + .3f * b.Y;
            V target = new V(dir * x, Math.Clamp(y, -31, 31));
            if (carrier != null && Abs(b.Y) > 13 && bx > 26)
            {
                // Box arrivals for the cross: near post, far post and the penalty spot.
                float s = Sign(b.Y);
                if (row == 2 && slot.Y * dir * s >= 0) target = new V(dir * Min(line - .3f, 47), s * 2.5f);
                else if (row == 2) target = new V(dir * Min(line - .3f, 46), -s * 3.5f);
                else if (row == 1 && Abs(slot.Y) < 8) target = new V(dir * Min(line - .3f, 40), -s * 1);
            }
            else if (carrier != null && (row >= 1 ? supports < 2 && Dist(p.P, b) < 22 : supports < 1 && Dist(p.P, b) < 18))
            {
                target = Support(p, carrier, line, target);
                supports++;
            }
            return sides[team].GiveGoFrom == p.Id && Tick < sides[team].GiveGoUntil ? p.RunTarget : target;
        }

        // Defending: press, cover, then a compact block with goal-side marking.
        V DefendPoint(Player p, Player? carrier, V goal, V lead, float urgency, int marked)
        {
            int team = p.Team, dir = Direction(team);
            V b = Ball.P;
            float bx = b.X * dir;
            if (p.Id == sides[team].Chaser)
            {
                // A keeper with the ball in his hands is left alone.
                if (carrier is { Holding: true, Keeper: true }) return carrier.P + new V(-dir * 11, 0);
                V threat = carrier != null ? carrier.P + carrier.Velocity * .3f : lead;
                return threat + Unit(goal - threat) * (carrier == null ? 0 : (bx < -22 || Hunting(team) ? 1 : 1.35f));
            }
            bool hunting = Hunting(team);
            if (p.Id == sides[team].Cover && bx < 25)
            {
                var presser = Players[sides[team].Chaser];
                // The second man shuts the way out behind the first.
                if (hunting && carrier != null) return carrier.P + Unit(carrier.P - presser.P) * 2.4f;
                return presser.P + Unit(goal - presser.P) * 4.5f + new V(0, -Sign(b.Y) * 1.5f);
            }
            V zone = Zone(p, urgency);
            if (marked < 0) return zone;
            var mark = Players[marked];
            // Goal-side and a step off: tight near goal or on a runner, zonal in midfield.
            float own = mark.P.X * dir;
            float gap = own < -30 ? 1.4f : own < -15 ? 2.1f : hunting ? 2.2f : 3.4f;
            V goalSide = mark.P + mark.Velocity * .25f + Unit(goal - mark.P) * gap + Unit(b - mark.P) * .6f;
            float w = Bursting(mark) ? .84f : own < -30 ? .58f : own < -15 ? .48f : .36f;
            if (Dist(mark.P, b) > 30) w *= .4f;
            return Lerp(zone, goalSide, Math.Clamp(w + .04f * (Level[team] - 2), 0, .9f));
        }

        // Running in behind, by plan or by pace toward the other goal.
        bool Bursting(Player p) => p.RunUntil > Tick || V.Dot(p.Velocity, new V(Direction(p.Team), 0)) > 4;

        // Where a defender stands with nobody to mark: the shape moves with the ball and narrows towards it. The wide men of a
        // front three come back beside the midfield, so that the team defends with eight or nine.
        V Zone(Player p, float urgency)
        {
            int dir = Direction(p.Team);
            V slot = Slot(p);
            float bx = Ball.P.X * dir;
            if (Row(p) == 2 && Abs(slot.Y) > 12) slot.X -= 11 * Math.Clamp((18 - bx) / 18, 0, 1);
            float x = Math.Clamp(bx * .66f + slot.X - 9 + urgency * .5f + (Hunting(p.Team) ? 5 : 0), -45.5f, 30);
            return new V(dir * x, Math.Clamp(slot.Y * dir * .72f + .35f * Ball.P.Y, -30, 30));
        }

        // Share out the attackers, the most dangerous pairing first, so that no two defenders follow the same man.
        void PickMarks(int team, float urgency, Span<int> mark)
        {
            mark.Fill(-1);
            Span<V> zone = stackalloc V[11];
            for (int i = 1; i < 11; i++) zone[i] = Zone(Players[team * 11 + i], urgency);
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
                        if (far > 13 || risk <= bestRisk) continue;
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
