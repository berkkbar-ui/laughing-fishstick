using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    public sealed partial class Match
    {
        float Space(int team, V point)
        {
            float d = 400;
            for (int i = 11 * (1 - team); i < 11 * (2 - team); i++)
                if (!Players[i].SentOff) d = Min(d, V.DistanceSquared(point, Players[i].P));
            return Sqrt(d);
        }

        float Line(int team)
        {
            float first = -53, second = -53;
            for (int p1 = 0; p1 < 22; p1++)
            {
                var q = Players[p1];
                if (!q.SentOff && q.Team != team)
                {
                    float x = q.P.X * Direction(team);
                    if (x > first)
                    {
                        second = first;
                        first = x;
                    }
                    else
                        second = Max(second, x);
                }
            }

            return Max(0, Max(second, Ball.P.X * Direction(team)));
        }

        int[] nextRun = { 0, 0 }, nextOverlap = { 0, 0 };
        public static Action<string>? Log;
        int PossessionTeam => Carrier >= 0 ? Carrier / 11 : Last / 11;

        // Time for a player to reach a point (within reach) from his current velocity, accelerating at the
        // simulation's limit toward his top speed, after a reaction delay.
        static float Arrive(Player o, V pt, float reach, float reaction)
        {
            V to = pt - o.P;
            float d = to.Length() - reach;
            if (d <= 0) return reaction * .5f;
            float v0 = Max(0, V.Dot(o.Velocity, to) / (d + reach));
            const float a = 8.5f;
            float vmax = Max(o.Pace, 6.5f);
            float tAcc = Max(0, (vmax - v0) / a);
            float dAcc = v0 * tAcc + .5f * a * tAcc * tAcc;
            float t = d <= dAcc ? (-v0 + Sqrt(v0 * v0 + 2 * a * d)) / a : tAcc + (d - dAcc) / vmax;
            return t + reaction;
        }

        // Value of having the ball at a point: the chance the move ends in a goal from there (xT-like).
        public float Threat(V point, int team)
        {
            int dir = Direction(team);
            float ax = point.X * dir;
            float progress = Math.Clamp((ax + End) / (2 * End), 0, 1);
            float spot = Quality(Max(.5f, End - ax), Abs(point.Y), 1);
            float central = ax > 15 ? 1 - .6f * Math.Clamp((Abs(point.Y) - 9) / 22, 0, 1) : 1;
            return .012f + .09f * progress * progress * central + .62f * spot * (ax > 30 ? 1 : .5f);
        }

        // A receiver closed down on arrival rarely gets to use the position: discount by the space around it.
        float Room(V dest, int team) => Math.Clamp(.4f + Space(team, dest) / 7f, .5f, 1);

        // Probability a pass from the ball to dest arrives: each opponent races the ball to points along its path.
        float PassSafety(Player p, V dest, float launch, bool air, int receiver)
        {
            V from = Ball.P;
            V path = dest - from;
            float d = path.Length();
            if (d < 1) return 1;
            float safe = 1;
            int dir = Direction(p.Team);
            for (int p2 = 0; p2 < 22; p2++)
            {
                var o = Players[p2];
                if (o.SentOff || o.Team == p.Team) continue;
                if (o.Keeper && !InBox(dest, dir) && !air) continue;
                float worst = 0;
                for (int i = 1; i <= 6; i++)
                {
                    float s = i / 6f;
                    if (air && s > .15f && s < .8f) continue;
                    V pt = from + path * s;
                    float tb = air ? s * d / launch : RollTime(launch, s * d);
                    if (float.IsInfinity(tb)) tb = 9;
                    float reach = o.Keeper ? 1.4f : .9f;
                    V run = pt - o.P;
                    // Turning to chase a ball played in behind costs a defender about a third of a second.
                    float turn = V.Dot(o.Face, run) < -.3f * run.Length() ? .35f : 0;
                    float to = Arrive(o, pt, reach, .22f + turn);
                    float margin = to - tb;
                    worst = Max(worst, 1 / (1 + Exp(margin * 7)));
                }
                safe *= 1 - worst;
            }
            if (receiver >= 0)
            {
                var q = Players[receiver];
                float tEnd = air ? d / launch : RollTime(launch, d);
                float tr = Arrive(q, dest, .6f, .1f);
                if (float.IsInfinity(tEnd)) safe *= .5f;
                else if (tr > tEnd + .8f) safe *= .65f;
            }
            return safe;
        }

        // Chance of keeping the ball carrying it to a point: each opponent races the carrier to points on the way.
        float DribbleKeep(Player p, V point)
        {
            float keep = 1;
            V path = point - p.P;
            float len = Max(.1f, path.Length());
            float pace = Max(3.5f, Min(p.Velocity.Length() + 1.5f, 6.5f));
            for (int p3 = 0; p3 < 22; p3++)
            {
                var o = Players[p3];
                if (o.SentOff || o.Team == p.Team || o.Keeper) continue;
                float worst = 0;
                for (int i = 1; i <= 4; i++)
                {
                    V pt = p.P + path * (i / 4f);
                    float tc = len * i / 4f / pace;
                    float to = Arrive(o, pt, .8f, .2f);
                    worst = Max(worst, .85f / (1 + Exp((to - tc) * 6)));
                }
                keep *= 1 - worst;
            }
            if (Abs(point.X) > End - 1 || Abs(point.Y) > Side - 1) keep *= .3f;
            return keep * (.7f + .3f * p.Skill);
        }

        void Think(int team)
        {
            int dir = Direction(team);
            V goal = new V(-dir * End, 0), b = Ball.P;
            bool attack = PossessionTeam == team;
            float bx = b.X * dir, line = Line(team);
            float urgency = Period % 2 == 1 && Remaining < half * .3f ? Sign(Teams[1 - team].Goals - Teams[team].Goals) * 4 : 0;
            float speed = Ball.Velocity.Length();
            V lead = b + Unit(Ball.Velocity) * Roll(speed, .38f);
            float first = 99999, second = 99999;
            for (int i = team * 11 + 1; i < team * 11 + 11; i++)
            {
                var p = Players[i]; if (p.SentOff) continue;
                float d = V.DistanceSquared(p.P + p.Velocity * .16f, lead);
                if (i == Receiver)
                    d = -2;
                else if (i == Carrier || i == Last && speed < 10 && V.Distance(p.P, b) < 2.4f)
                    d = -1;
                if (d < first)
                {
                    second = first;
                    cover[team] = chaser[team];
                    chaser[team] = i;
                    first = d;
                }
                else if (d < second)
                {
                    second = d;
                    cover[team] = i;
                }
            }

            if (!attack && Tick >= (team == 0 ? manualHome : manualAway) && V.Distance(Players[Selected[team]].P, b) > 15)
                Selected[team] = chaser[team];
            var carrier = Carrier >= 0 ? Players[Carrier] : null;
            bool wideFinal = attack && carrier != null && Abs(b.Y) > 13 && bx > 26;
            int supports = 0, runners = 0;
            for (int p4 = 0; p4 < 22; p4++)
            {
                var q = Players[p4];
                    if (q.Team == team && q.RunUntil > Tick) runners++;
            }
            // Plan one run in behind per think when the carrier can play forward.
            if (attack && carrier != null && carrier.Team == team && runners < 2 && bx > -30 && V.Dot(carrier.Face, new V(dir, 0)) > .2f
                && Tick >= nextRun[team] && Rand() < .2f + .05f * Level[team])
            {
                Player? runner = null;
                float bestGap = 0;
                for (int p5 = 0; p5 < 22; p5++)
                {
                    var q = Players[p5];
                    if (q.Team != team || q.SentOff || q.Keeper || q.Id == Carrier || q.RunUntil > Tick || Row(q) == 0) continue;
                    float ax = q.P.X * dir;
                    if (ax < bx - 5 || ax > line + .5f) continue;
                    float gap = Space(team, new V(dir * (line + 6), q.P.Y));
                    if (gap > bestGap) { bestGap = gap; runner = q; }
                }
                if (runner != null && bestGap > 3)
                {
                    runner.RunUntil = Tick + 170;
                    nextRun[team] = Tick + 240;
                    runner.RunTarget = new V(dir * Min(End - 7, line + 10), Math.Clamp(runner.P.Y * .75f, -22, 22));
                    Teams[team].Runs++;
                }
            }
            // Overlap: the full-back on the ball side goes outside a wide carrier in the attacking half.
            if (attack && carrier != null && carrier.Team == team && Abs(carrier.P.Y) > 15 && bx > -5 && Tick >= nextOverlap[team] && Rand() < .25f)
                for (int p6 = 0; p6 < 22; p6++)
                {
                    var q = Players[p6];
                        if (q.Team == team && !q.SentOff && Row(q) == 0 && Abs(Slot(q).Y) > 15 && Sign(Slot(q).Y * dir) == Sign(carrier.P.Y) && q.RunUntil < Tick)
                        {
                            q.RunUntil = Tick + 180;
                            nextOverlap[team] = Tick + 480;
                            q.RunTarget = new V(dir * Min(End - 10, bx + 12), Sign(carrier.P.Y) * 29);
                            Teams[team].Runs++;
                            break;
                        }
                }

            for (int i = team * 11; i < team * 11 + 11; i++)
            {
                var p = Players[i];
                if (p.SentOff) continue;
                if (p.Id == Carrier) continue;
                if (p.Keeper)
                {
                    Keep(p, team, goal, attack, first, lead, speed);
                    continue;
                }
                if (i == Receiver)
                {
                    V axis = Unit(Ball.Velocity);
                    float along = V.Dot(p.P - b, axis);
                    p.Target = b + axis * Max(0, Min(along + (through ? 4 : -1), Roll(speed, 3)));
                    if (Ball.H > R) p.Target = b + Ball.Velocity * Max(.2f, (Ball.Lift + Sqrt(Max(0, Ball.Lift * Ball.Lift + 2 * 9.81f * (Ball.H - 1)))) / 9.81f);
                    continue;
                }
                if (i == chaser[team] && Carrier < 0 && (!attack || Receiver < 0))
                {
                    p.Target = lead;
                    continue;
                }

                V slot = Slot(p);
                bool wide = Abs(slot.Y) > 16;
                int row = Row(p);
                if (attack)
                {
                    if (p.RunUntil > Tick)
                    {
                        p.Target = p.RunTarget;
                        // Stay onside until the ball is played.
                        if (Receiver != p.Id && p.Target.X * dir > line - .3f && Last != p.Id) p.Target.X = dir * (line - .3f);
                        if (V.Distance(p.P, p.RunTarget) < 1.5f) p.RunUntil = -1;
                        continue;
                    }
                    // In possession the team steps up: forwards play on the last defender's shoulder,
                    // midfield level with or just behind the ball, the back line about 25 m behind it.
                    float x = bx * .66f + slot.X * 1.05f + 3 + urgency;
                    if (row == 2) x = Max(x, line - (Abs(slot.Y) < 6 ? 1.2f : 3.5f));
                    if (row == 1) x = Max(x, bx - 3);
                    if (row == 0) x = Max(x, Min(bx - 26, 5));
                    if (wide && row >= 1 && slot.Y * dir * b.Y > 0) x += 8;
                    x = Math.Clamp(x, -43, Min(48, line - .6f));
                    float y = slot.Y * dir * (wide ? 1.2f : 1.05f) + .3f * b.Y;
                    p.Target = new V(dir * x, Math.Clamp(y, -31, 31));
                    if (wideFinal)
                    {
                        // Box arrivals for the cross: near post, far post and the penalty spot.
                        float s = Sign(b.Y);
                        if (row == 2 && slot.Y * dir * s >= 0) p.Target = new V(dir * Min(line - .3f, 47), s * 2.5f);
                        else if (row == 2) p.Target = new V(dir * Min(line - .3f, 46), -s * 3.5f);
                        else if (row == 1 && Abs(slot.Y) < 8) p.Target = new V(dir * Min(line - .3f, 40), -s * 1);
                    }
                    else if (carrier != null && supports < 2 && V.Distance(p.P, b) < 22 && row >= 1 || carrier != null && supports < 1 && row == 0 && V.Distance(p.P, b) < 18)
                    {
                        p.Target = Support(p, carrier, line);
                        supports++;
                    }
                    if (giveGoFrom[team] == p.Id && Tick < giveGoUntil[team]) p.Target = p.RunTarget;
                }
                else
                {
                    // Defending: press, cover, then a compact block with goal-side marking.
                    if (i == chaser[team])
                    {
                        V threat = carrier != null ? carrier.P + carrier.Velocity * .3f : lead;
                        p.Target = threat + Unit(goal - threat) * (carrier != null ? 1.9f : 0);
                        continue;
                    }
                    if (i == cover[team] && bx < 25)
                    {
                        var presser = Players[chaser[team]];
                        p.Target = presser.P + Unit(goal - presser.P) * 4.5f + new V(0, -Sign(b.Y) * 1.5f);
                        continue;
                    }
                    float x = bx * .66f + slot.X - 9 + urgency * .5f;
                    x = Math.Clamp(x, -45.5f, 30);
                    float width = .72f;
                    float y = slot.Y * dir * width + .35f * b.Y;
                    p.Target = new V(dir * x, Math.Clamp(y, -30, 30));
                    // Mark the most dangerous attacker near this zone, goal-side, and follow runners.
                    Player? mark = null;
                    float bestRisk = 0;
                    for (int p7 = 0; p7 < 22; p7++)
                    {
                        var a = Players[p7];
                        if (a.SentOff || a.Team == team || a.Keeper || a.Id == Carrier) continue;
                        float dz = V.Distance(a.P, p.Target);
                        if (dz > 13) continue;
                        float danger = Math.Clamp((a.P.X * -dir + 52.5f) / 105, 0, 1);
                        float run = a.RunUntil > Tick || V.Dot(a.Velocity, new V(-dir, 0)) > 4 ? 1.6f : 1;
                        float risk = run * (1 + 2 * danger) / (2 + dz);
                        if (risk > bestRisk) { bestRisk = risk; mark = a; }
                    }
                    if (mark != null)
                    {
                        // Goal-side and a step off: tight near goal or on a runner, zonal in midfield.
                        float own = mark.P.X * dir;
                        bool runner = mark.RunUntil > Tick || V.Dot(mark.Velocity, new V(-dir, 0)) > 4;
                        float gap = own < -30 ? 2.0f : own < -15 ? 2.8f : 4.2f;
                        V goalSide = mark.P + mark.Velocity * .25f + Unit(goal - mark.P) * gap + Unit(b - mark.P) * .6f;
                        float w = runner ? .75f : own < -30 ? .55f : own < -15 ? .45f : .3f;
                        if (V.Distance(mark.P, b) > 30) w *= .4f;
                        p.Target = V.Lerp(p.Target, goalSide, Math.Clamp(w + .04f * (Level[team] - 2), 0, .9f));
                    }
                }
            }
        }

        // A support position: an angle off the carrier with a clear lane and space around it.
        V Support(Player p, Player carrier, float line)
        {
            int dir = Direction(p.Team);
            V best = p.Target;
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
                    for (int p8 = 0; p8 < 22; p8++)
                    {
                        var o = Players[p8];
                        if (o.SentOff || o.Team == p.Team) continue;
                        V rel = o.P - carrier.P, path = spot - carrier.P;
                        float t = Math.Clamp(V.Dot(rel, path) / path.LengthSquared(), 0, 1);
                        lane = Min(lane, V.Distance(o.P, carrier.P + path * t));
                    }
                    float score = Min(lane, 5) * 1.5f + Min(Space(p.Team, spot), 7) + (spot.X - carrier.P.X) * dir * .25f - V.Distance(p.P, spot) * .25f;
                    if (score > bestScore) { bestScore = score; best = spot; }
                }
            }
            return best;
        }

        void Keep(Player p, int team, V goal, bool attack, float first, V lead, float speed)
        {
            V b = Ball.P;
            int dir = Direction(team);
            float dist = V.Distance(goal, b);
            p.Rushing = !attack && dist < 16 && Abs(b.Y) < 10 && shooter < 0 && (speed < 15 || p.Rushing) && first > 5 && Ball.H < 1.5f;
            V angle = Unit(Unit(b - goal - new V(0, Post)) + Unit(b - goal + new V(0, Post)));
            p.Target = goal + angle * Math.Clamp(dist * (.16f + .012f * Level[team]), 1, 6);
            if (p.Rushing && speed < 13 || attack && Last == p.Id && speed < 9 && dist < 15)
                p.Target = lead;
            // Claim a cross dropping into the six-yard area.
            if (!attack && Ball.H > 1 && Ball.Lift < 3)
            {
                var land = Ball.After(40);
                if (V.Distance(land.P, goal) < 9 && land.H < 2.6f) p.Target = land.P;
            }
            if (Carrier < 0 && shooter < 0 && dist < 22 && V.Dot(Ball.Velocity, goal - b) > 0 && Ball.H < 1.6f)
            {
                V meet = Intercept(p, out float when);
                if (when < 1.2f && V.Distance(meet, goal) < 18) p.Target = meet;
            }
            if (!attack && shooter >= 0 && Tick - shotTick < ReactionTicks(team))
                p.Target = p.P;
        }

        Command Bot(Player p)
        {
            V delta = p.Target - p.P;
            bool attack = PossessionTeam == p.Team;
            var c = new Command
            {
                Move = Limit(delta * 1.5f, 1),
                Sprint = delta.LengthSquared() > 25 || p.Id == chaser[p.Team] && !attack || p.Keeper || p.RunUntil > Tick
            };
            if (p.Id == Carrier) return Carry(p, c);
            // Ball chasers and receivers run to the earliest point where they can meet the ball.
            if (Carrier < 0 && !p.Keeper && (p.Id == Receiver || p.Id == chaser[p.Team] && (Receiver < 0 || Receiver / 11 != p.Team)) && p.Cooldown <= 0)
            {
                // A through ball is run onto: the receiver keeps going and meets it ahead of him, not by coming back.
                V meet = Intercept(p, out float when, p.Id == Receiver && through && attack ? Direction(p.Team) : 0);
                V to = meet - p.P;
                c.Move = to.LengthSquared() < .0004f ? default : Limit(to * 4, 1);
                c.Sprint = to.Length() > 2.5f || when > .6f || !attack;
                if (p.IntentUntil >= Tick) { var i = p.Intent; i.Move = c.Move; return i; }
                if (!attack || p.Id != Receiver) return c;
            }
            if (p.IntentUntil >= Tick) { var i = p.Intent; i.Move = c.Move; return i; }
            if (p.Keeper) return c;
            // Attackers meet aerial balls into the box with a planned header or volley.
            if (attack && Carrier < 0 && Receiver == p.Id && p.Cooldown <= 0 && !p.Kicking(Tick) && (Ball.H > .5f || Ball.Lift > 1))
            {
                bool box = InBox(Ball.P + Ball.Velocity * .4f, Direction(p.Team));
                var arrive = Ball.After(30);
                if (V.Distance(arrive.P, p.P) < 3.2f && arrive.H > .4f)
                {
                    c.Action = box ? Act.Shoot : Act.Pass;
                    if (!box) { p.PlanTarget = Choose(p, new V(Direction(p.Team), 0), false); if (p.PlanTarget >= 0) p.PlanDest = Players[p.PlanTarget].P; }
                }
            }
            if (attack) return c;
            // Defending: the presser jockeys at arm's length and tackles only when the ball is exposed.
            if (Carrier >= 0 && Players[Carrier].Team != p.Team && p.Cooldown <= 0 && p.Slide == 0)
            {
                var carrier = Players[Carrier];
                float toCarrier = V.Distance(p.P, carrier.P), toBall = V.Distance(p.P, Ball.P);
                if (p.Id == chaser[p.Team] && toCarrier < 3.2f && carrier.Velocity.Length() < 6.5f)
                {
                    c.Jockey = true;
                    c.Sprint = false;
                }
                V bp = Ball.P + Ball.Velocity * (Lunge * Dt);
                float exposed = V.Distance(bp, carrier.P + carrier.Velocity * (Lunge * Dt));
                float rate = .0025f + .0015f * Level[p.Team];
                bool role = p.Id == chaser[p.Team] || p.Id == cover[p.Team];
                if (role && V.Distance(p.P + p.Velocity * (Lunge * Dt), bp) < 1.2f && (exposed > .6f || carrier.Shield < .2f && V.Dot(p.P - carrier.P, carrier.Face) > .3f)
                    && Rand() < rate * (exposed > .8f ? 6 : 1))
                {
                    c.Action = Act.Tackle;
                    c.Sprint = false;
                    return c;
                }
                // Last-ditch slide: only when the boot will reach the ball's predicted position before the carrier's next touch.
                if (p.Velocity.Length() > 4.5f && toBall is > 2f and < 6f && (exposed > .85f || carrier.TouchKind == 2 && exposed > .6f) && Slide(p, out V aim))
                {
                    bool danger = carrier.P.X * Direction(carrier.Team) > 15 || V.Dot(carrier.P - p.P, new V(-Direction(p.Team), 0)) > 0;
                    if (danger && Rand() < .12f + .04f * Level[p.Team])
                    {
                        c.Action = Act.Tackle; c.Sprint = true; c.Move = aim;
                        p.Face = aim;
                    }
                }
            }
            else if (Carrier < 0 && p.Id == chaser[p.Team] && p.Velocity.Length() > 5 && Ball.H < .4f && Ball.Velocity.Length() > 2)
            {
                // A loose ball running away from a chaser who cannot catch it on foot.
                float toBall = V.Distance(p.P, Ball.P);
                var nearest = Players[chaser[1 - p.Team]];
                if (toBall is > 2.5f and < 6f && V.Distance(nearest.P, Ball.P) > toBall + 1 && Slide(p, out V aim) && Rand() < .04f)
                {
                    c.Action = Act.Tackle; c.Sprint = true; c.Move = aim; p.Face = aim;
                }
            }
            return c;
        }

        // Earliest reachable point on the ball's path (where the boot meets it), and the time to get there.
        V Intercept(Player p, out float when, int forward = 0)
        {
            var b = Ball;
            float speed = p.Velocity.Length();
            for (int k = 0; k <= 150; k += 5)
            {
                if (k > 0) for (int j = 0; j < 5; j++) b.Step();
                float t = k * Dt;
                if (b.H > 2.2f) continue;
                if (forward != 0 && (b.P.X - p.P.X) * forward < -.3f && b.Velocity.Length() > 2.5f) continue;
                float can = Min(p.Pace, speed + 5 * t) * t + .45f;
                if (V.Distance(p.P, b.P) <= can)
                {
                    when = t;
                    return b.P - Unit(b.P - p.P) * .35f;
                }
            }
            when = 1.25f;
            return b.P;
        }

        // Predictive slide: the leading boot (0.9 m ahead of the hip) must meet the ball's predicted position.
        bool Slide(Player p, out V aim)
        {
            aim = default;
            float v0 = Max(p.Velocity.Length() * 1.1f, 7);
            var b = Ball;
            // Only within the part of the slide where the boot sweeps the ground (ages 3 to 42).
            for (int k = 6; k <= 39; k += 3)
            {
                b = Ball.After(k);
                float t = k * Dt;
                float travel = v0 * (1 - Exp(-1.1f * t)) / 1.1f;
                V to = b.P - p.P;
                float need = to.Length() - .92f;
                if (Abs(need - travel) < .25f && V.Dot(Unit(to), p.Face) > .85f && b.H < .4f)
                {
                    // Never through the carrier's body: the ball must be nearer than him along the line.
                    if (Carrier >= 0)
                    {
                        var c = Players[Carrier];
                        if(c.Kicking(Tick) && c.KickStrike<=Tick+k+2)return false;
                        V predicted=c.P+c.Velocity*t;
                        if(V.Distance(predicted,b.P)<.63f)continue;
                        float along = V.Dot(c.P - p.P, Unit(to));
                        if (along < to.Length() - .2f && Abs(Cross2(Unit(to), c.P - p.P)) < .55f) return false;
                        // ...and the boot must arrive before the carrier can play his next touch.
                        float reach = (V.Distance(c.P, b.P) - .7f) / Max(c.Velocity.Length(), 2.5f);
                        if (reach < t + .06f) continue;
                    }
                    aim = Unit(to);
                    return true;
                }
            }
            return false;
        }

        // The CPU carrier compares shooting, passing, crossing and dribbling by the value each is likely to produce.
        Command Carry(Player p, Command c)
        {
            int dir = Direction(p.Team);
            if (p.Kicking(Tick)) return c;
            if (Tick < p.Decision && !p.Holding)
            {
                c.Move = Limit((p.Target - p.P) * 1.5f, 1);
                c.Sprint = Space(p.Team, p.P + p.Face * 4) > 6 && !setPiece;
                c.Jockey = p.Shield > .3f;
                return c;
            }
            if (Tick < p.Decision) return c;
            int level = Level[p.Team];
            float dbgShot = -1, dbgPass = -1, dbgThrough = -1, dbgCross = -1, dbgDribble = -1;
            float noise = .12f * (3 - level) + .06f;
            float Jitter() => 1 + noise * (Rand() - .5f);
            float pressure = Max(0, 1 - Space(p.Team, p.P) / 4);
            V forward = new V(dir, 0);
            // Holding the ball is worth less the nearer the goal: the defence is setting itself, so act while the chance is there.
            float bestValue = Threat(Ball.P, p.Team) * (1 - .75f * pressure) * (Quick || Ball.P.X * dir > 28 ? .85f : 1.55f);
            Act bestAct = Act.None;
            V bestPoint = p.P + forward * 2;
            int bestTarget = -1;
            float bestPower = .5f;

            // Shooting: value is the expected goal from here.
            float distance = V.Distance(Ball.P, new V(dir * End, 0));
            if (!p.Holding && distance < 34 && restartKind != Phase.Corner && restartKind != Phase.Throw && restartKind != Phase.GoalKick)
            {
                float xg = Xg(Ball.P, p.Team, p.Skill * (1 - .3f * pressure));
                // Inside the box a shot is rarely wrong: the alternatives are crowded and the chance is gone in a moment.
                float value = xg * (InBox(Ball.P, dir) ? (Quick ? 2.3f : .32f) : (Quick ? 1.35f : 1.0f)) * Jitter();
                // A clear chance close in is always taken, whatever the tempo.
                if (xg > .3f) value = Max(value, xg * 2f);
                // Recycle a screened speculative attempt if the defenders have closed the lane.
                if(Quick && distance>20 && xg<.045f && pressure<.75f)value*=.32f;
                dbgShot = value;
                if (value > bestValue) { bestValue = value; bestAct = Act.Shoot; bestPower = .8f; }
            }

            // Passes to feet, into space ahead of runners, and crosses into the box.
            bool wide = Abs(Ball.P.Y) > 12 && Ball.P.X * dir > 26;
            for (int p9 = 0; p9 < 22; p9++)
            {
                var q = Players[p9];
                if (q.SentOff || q.Team != p.Team || q.Id == p.Id) continue;
                if (q.Keeper) continue;
                // Never play a ball across the face of your own goal.
                if (q.P.X * dir < -38 && Abs(q.P.Y) < 22) continue;
                float line = Line(p.Team);
                bool offsideNow = q.P.X * dir > line && restartKind is not (Phase.Throw or Phase.Corner or Phase.GoalKick);
                V feet = q.P + q.Velocity * .5f;
                float d = V.Distance(Ball.P, feet);
                if (d < 4 || d > 55) continue;
                if (!offsideNow)
                {
                    bool air = d > 32 || p.Holding;
                    float launch = air ? Max(11, Sqrt(d * 12)) : Launch(d, 6);
                    float safe = PassSafety(p, feet, launch, air, q.Id);
                    float value = (safe * Threat(feet, p.Team) * Room(feet, p.Team) - (1 - safe) * Threat(Ball.P, 1 - p.Team) * .35f) * Jitter();
                    if (giveGoFrom[p.Team] == q.Id && Tick < giveGoUntil[p.Team]) value += .02f;
                    dbgPass = Max(dbgPass, value);
                    if (value > bestValue)
                    {
                        bestValue = value; bestAct = p.Holding ? Act.Pass : air ? Act.Loft : Act.Pass; bestPoint = feet; bestTarget = q.Id; bestPower = Math.Clamp(d / 35, .2f, 1);
                    }
                }
                // Through ball into the space ahead of a runner who is onside now.
                bool running = q.RunUntil > Tick || V.Dot(q.Velocity, forward) > 3.5f;
                if (!p.Holding && running && !q.Keeper && !offsideNow && q.P.X * dir > Ball.P.X * dir - 4)
                {
                    for (int lead = 4; lead <= 12; lead += 4)
                    {
                        V space = q.P + Unit(q.Velocity + forward * 4) * lead;
                        space.X = dir * Min(space.X * dir, End - 6);
                        space.Y = Math.Clamp(space.Y, -Side + 2, Side - 2);
                        float ds = V.Distance(Ball.P, space);
                        float pace=Launch(ds, Quick ? 7 : 4);
                        float eta=RollTime(pace,ds);
                        // Compare the runner's arrival to the pass with the actual through-ball speed.
                        if(Quick && Arrive(q,space,.8f,0)>eta+.35f)continue;
                        float safe = PassSafety(p, space, pace, false, q.Id);
                        float value = (safe * Threat(space, p.Team) * Room(space, p.Team) - (1 - safe) * Threat(Ball.P, 1 - p.Team) * .3f) * Jitter();
                        dbgThrough = Max(dbgThrough, value);
                        if (value > bestValue) { bestValue = value; bestAct = Act.Through; bestPoint = space; bestTarget = q.Id; bestPower = .5f; }
                    }
                }
                // Cross for a team-mate attacking the box.
                if (wide && !p.Holding && InBox(q.Target, dir) && Abs(q.Target.Y) < 9)
                {
                    float dc = V.Distance(Ball.P, q.Target);
                    float launch = Max(11, Sqrt(dc * 12));
                    float safe = PassSafety(p, q.Target, launch, true, q.Id);
                    // A cross is worth the header or volley it creates: contested in the air, so about half the spot's quality.
                    float header = Quality(Max(.5f, End - q.Target.X * dir), Abs(q.Target.Y), 1) * .55f;
                    float value = safe * Math.Max(header, Threat(q.Target, p.Team) * .5f) * (.6f + .4f * Room(q.Target, p.Team)) * Jitter();
                    dbgCross = Max(dbgCross, value);
                    if (value > bestValue) { bestValue = value; bestAct = Act.Cross; bestPoint = q.Target; bestTarget = q.Id; bestPower = .6f; }
                }
            }

            // Dribbling: carry into the best open lane.
            if (!p.Holding && !setPiece)
                for (int i = -3; i <= 3; i++)
                {
                    V way = Rotate(forward, i * .5f);
                    V point = p.P + way * 5.5f;
                    float keep = DribbleKeep(p, point);
                    // Carrying is slower than a pass or shot: the defence recovers while it happens, so its gain is discounted.
                    float value = (keep * keep * Threat(point, p.Team) * .82f - (1 - keep) * Threat(p.P, 1 - p.Team) * .35f) * Jitter();
                    dbgDribble = Max(dbgDribble, value);
                    if (value > bestValue) { bestValue = value; bestAct = Act.None; bestPoint = point; bestTarget = -1; }
                }

            if (setPiece && bestAct == Act.None)
            {
                // A restart must be taken: play the safest pass.
                bestAct = Act.Pass;
                bestTarget = Choose(p, forward, false);
                if (bestTarget >= 0) bestPoint = Players[bestTarget].P;
            }
            if (p.Holding && bestAct == Act.None && Tick >= p.Decision + 200) { bestAct = Act.Shoot; bestTarget = -1; }
            Log?.Invoke($"t{Tick} p{p.Id} at ({Ball.P.X:F0},{Ball.P.Y:F0}) press {pressure:F2} -> {bestAct} {bestTarget} value {bestValue:F3} | shot {dbgShot:F3} pass {dbgPass:F3} through {dbgThrough:F3} cross {dbgCross:F3} dribble {dbgDribble:F3}");
            p.PlanTarget = bestTarget;
            p.PlanDest = bestPoint;
            p.PlanAct = bestAct;
            p.PlanPower = bestPower;
            giveGo = bestAct == Act.Pass && bestTarget >= 0 && Ball.P.X * dir > 10 && Rand() < .3f ? p.Id : -1;
            p.Decision = Tick + 8 + 5 * (3 - level) + (int)(Rand() * 6) + (Quick ? 0 : 30 + (int)(Rand() * 40));
            if (bestAct == Act.None)
            {
                p.Target = bestPoint;
                // Committed to a carry: keep going for a few strides before reconsidering.
                p.Decision += 18 + (int)(Math.Min(Space(p.Team, p.P), 6) * 4);
                c.Move = Limit((bestPoint - p.P), 1);
                c.Sprint = Space(p.Team, bestPoint) > 5;
                c.Jockey = pressure > .6f && Space(p.Team, bestPoint) < 2;
                return c;
            }
            if (p.Holding && bestAct is Act.Loft or Act.Cross) bestAct = Act.Shoot;
            c.Action = bestAct;
            c.Power = bestPower;
            c.Move = Unit(bestPoint - p.P);
            return c;
        }

        // Receiver choice. For humans it is fully deterministic and led by the stick direction
        // (alignment, then lane safety, distance and offside); CPU keeps its seeded variation.
        int Choose(Player p, V aim, bool human, float hold = .34f)
        {
            int id = -1, dir = Direction(p.Team);
            float best = float.MinValue, line = Line(p.Team);
            bool steering = human && aim.LengthSquared() > .09f;
            for (int p10 = 0; p10 < 22; p10++)
            {
                var q = Players[p10];
                if (q.SentOff || q.Team != p.Team || q.Id == p.Id)
                    continue;
                V delta = q.P - Ball.P;
                float d = delta.Length();
                if (d < 2)
                    continue;
                float alignment = steering ? V.Dot(Unit(aim), Unit(delta)) : 0;
                // The keeper is only a candidate when the player deliberately points at him.
                if (q.Keeper && !(human && alignment > .8f))
                    continue;
                float lane = 5;
                V lead = q.P + q.Velocity * Min(.6f, d / 20);
                V run = lead - Ball.P;
                float runLength = Max(.1f, run.Length());
                for (int p11 = 0; p11 < 22; p11++)
                {
                    var o = Players[p11];
                        if (o.Team != p.Team && !o.SentOff)
                        {
                            V relative = o.P + o.Velocity * .25f - Ball.P;
                            float t = Math.Clamp(V.Dot(relative, run) / (runLength * runLength), 0, 1);
                            if (t > .06f)
                                lane = Min(lane, V.Distance(relative, t * run));
                        }
                }

                float score = (p.P.X * dir < -30 ? delta.X * dir * .72f : 0) + Min(9, Space(p.Team, q.P)) + .24f * dir * delta.X - Abs(d - 12) * .72f + lane * 2.3f;
                if (!human)
                    score += Rand() * 5;
                if (q.P.X * dir > line && !q.Keeper)
                    score -= 25;
                if (steering)
                    score += alignment * 70 + (alignment > .55f ? 10 : -20);
                if (human && hold > 0)
                    score -= Abs(d - (6 + hold * 30)) * .5f;

                if (score > best)
                {
                    best = score;
                    id = q.Id;
                }
            }

            return id;
        }
    }
}
