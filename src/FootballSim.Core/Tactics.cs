using System;
using V = System.Numerics.Vector2;
using static System.MathF;
using static FootballSim.MathGame;

namespace FootballSim
{
    public sealed partial class Match
    {
        float Space(int team, V point)
        {
            float d = 400;
            for (int i = 11 * (1 - team); i < 11 * (2 - team); i++)
                d = Min(d, V.DistanceSquared(point, Players[i].P));
            return Sqrt(d);
        }

        float Line(int team)
        {
            float first = -53, second = -53;
            foreach (var q in Players)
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

            return Max(0, Max(second, Ball.P.X * Direction(team)));
        }

        void Think(int team)
        {
            int dir = Direction(team);
            V goal = new V(-dir * End, 0), b = Ball.P;
            bool attack = Last / 11 == team;
            float bx = b.X * dir, line = Line(team);
            float urgency = Period % 2 == 1 && Remaining < half * .3f ? Sign(Teams[1 - team].Goals - Teams[team].Goals) * 4 : 0;
            float speed = Ball.Velocity.Length();
            V lead = b + Unit(Ball.Velocity) * Roll(speed, .38f);
            float first = 99999, second = 99999;
            for (int i = team * 11 + 1; i < team * 11 + 11; i++)
            {
                var p = Players[i]; if(p.SentOff)continue;
                float d = V.DistanceSquared(p.P + p.Velocity * .16f, lead);
                if (i == Receiver)
                    d = -2;
                else if (i == Last && speed < 10 && V.Distance(p.P, b) < 2.4f)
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

            if (!attack && Tick>=(team==0?manualHome:manualAway) && V.Distance(Players[Selected[team]].P, b) > 15)
                Selected[team] = chaser[team];
            for (int i = team * 11; i < team * 11 + 11; i++)
            {
                var p = Players[i];
                if (p.Keeper)
                {
                    float dist = V.Distance(goal, b);
                    p.Rushing = !attack && dist < 16 && Abs(b.Y) < 9 && (speed < 15 || p.Rushing || Abs(Ball.Velocity.Y) < 10) && first > 5;
                    V angle = Unit(Unit(b - goal - new V(0, Post)) + Unit(b - goal + new V(0, Post)));
                    p.Target = goal + angle * Math.Clamp(dist * (Quick ? .16f+.012f*Level[team]:.19f), 1, 6);
                    if (p.Rushing && speed < 13 || attack && Last == i && speed < 9 && dist < 15)
                        p.Target = lead;
                    if (!attack && shooter >= 0 && Tick - Players[shooter].LastAction < 20)
                        p.Target = p.P;
                    else if (!attack && Ball.Velocity.X * dir < -12 && dist < 24)
                    {
                        float t = (p.P.X - b.X) / Ball.Velocity.X;
                        p.Target.X = p.P.X;
                        p.Target.Y = Math.Clamp(b.Y + Ball.Velocity.Y * Math.Clamp(t, 0, .65f), -3.4f, 3.4f);
                    }

                    continue;
                }

                if (i == chaser[team])
                {
                    if (i == Receiver)
                    {
                        V axis = Unit(Ball.Velocity);
                        float along = V.Dot(p.P - b, axis);
                        p.Target = b + axis * Max(0, Min(along + (through ? 4 : -1), Roll(speed, 3)));
                        continue;
                    }

                    if (!attack && bx > -8 && speed > 3 && speed < 9 && first > 6)
                    {
                        p.Target = lead + Unit(goal - b) * 4;
                        continue;
                    }

                    p.Target = lead;
                    if (i == Last && speed < 10 && V.Distance(p.P, b) < 1.7f)
                    {
                        V run = Unit(new V(dir * End, 0) - b) * 1.05f;
                        foreach (var q in Players)
                            if (q.Team != team && V.DistanceSquared(p.P, q.P) < 16)
                                run += Unit(p.P - q.P) * .73f;
                        p.Target = b + Unit(run) * 2;
                    }

                    continue;
                }

                if (!attack && i == cover[team] && (speed < 6 || bx < 0))
                {
                    p.Target = lead + Unit(goal - b) * 3;
                    continue;
                }

                V slot = Slot(p);
                bool wide = Abs(slot.Y) > 16;
                float x = bx * .68f + slot.X + (attack ? -2 : -9) + urgency;
                if (attack && wide && slot.X <= 0 && slot.Y * dir * b.Y > 0)
                    x += Quick?18:11;
                if(Quick && attack && slot.X>0) x=Max(x, Min(line-1,bx+17));
                if(Quick && attack && slot.X==0) x+=7;
                if(Quick && !attack && slot.X<0)x+=4;
                if (attack && slot.X > 0)
                    x = Max(x, Min(line - 1, bx + 10));
                x = Math.Clamp(x, -43, attack ? Min(48, line - .6f) : 48);
                float width = attack ? 1.15f : .76f;
                if (bx > 28 && slot.X > 0)
                    width *= .58f;
                float y = slot.Y * dir * width + .32f * b.Y;
                p.Target = new V(dir * x, Math.Clamp(y, -30, 30));
                if (!attack)
                {
                    float best = 64;
                    foreach (var q in Players)
                        if (q.Team != team)
                        {
                            V shadow = q.P + Unit(b - q.P) * 1.8f;
                            float d = V.DistanceSquared(shadow, p.Target);
                            if (d < best)
                            {
                                best = d;
                                p.Target = V.Lerp(p.Target, shadow, Quick ? .46f + .07f*Level[team] : .6f);
                            }
                        }
                }
            }
        }

        Command Bot(Player p)
        {
            V delta = p.Target - p.P;
            var c = new Command
            {
                Move = Limit(delta * 1.5f, 1),
                Sprint = delta.LengthSquared() > 25 || p.Id == chaser[p.Team] && p.Team != Last / 11 || p.Keeper
            };
            if (p.Team != Last / 11 && !p.Keeper && Ball.Velocity.LengthSquared() < 70 && V.DistanceSquared(p.P, Ball.P) < 1.1f && p.Cooldown <= 0)
                c.Action = Act.Tackle;
            if(p.Team!=Last/11 && !p.Keeper && Carrier>=0 && p.Id==chaser[p.Team] && p.Cooldown<=0 && p.Slide==0 && p.Velocity.Length()>4 &&
                V.DistanceSquared(p.P,Ball.P) is >2.25f and <10 && V.Dot(p.Face,Unit(Ball.P-p.P))>.82f &&
                (Quick ? (Tick+37*p.Id)%191==0 : Tick%2557==0) && Ball.H<.45f){
                c.Sprint=true;c.Action=Act.Tackle;
            }
            if (p.Id == Last && V.Distance(p.P, Ball.P) < 2 && !p.Keeper)
                {c.Move *= Quick ? 1f : .74f; if(Quick)c.Sprint=true;}
            return c;
        }


        // Receiver choice. For humans it is fully deterministic and led by the stick direction
        // (alignment, then lane safety, distance and offside); CPU keeps its seeded variation.
        int Choose(Player p, V aim, bool human, float hold = .34f)
        {
            int id = -1, dir = Direction(p.Team);
            float best = float.MinValue, line = Line(p.Team);
            bool steering = human && aim.LengthSquared() > .09f;
            foreach (var q in Players)
            {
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
                foreach (var o in Players)
                    if (o.Team != p.Team)
                    {
                        V relative = o.P + o.Velocity * .25f - Ball.P;
                        float t = Math.Clamp(V.Dot(relative, run) / (runLength * runLength), 0, 1);
                        if (t > .06f)
                            lane = Min(lane, V.Distance(relative, t * run));
                    }

                float score = (p.P.X * dir < -30 ? delta.X * dir * .72f : 0) + Min(9, Space(p.Team, q.P)) + .24f * dir * delta.X - Abs(d - 12) * .72f + lane * 2.3f;
                if (!human)
                    score += Rand() * 5 + (Quick ? .56f*dir*delta.X : 0);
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
