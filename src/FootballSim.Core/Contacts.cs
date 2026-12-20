using System;
using V = System.Numerics.Vector2;
using static System.MathF;
using static FootballSim.MathGame;

namespace FootballSim
{
    public sealed partial class Match
    {
        public static float Quality(float distance, float lateral, float composure)
        {
            float angle = Atan2(2 * Post * Max(.01f, distance), distance * distance + lateral * lateral - Post * Post);
            return Math.Clamp(angle * .25f * composure, .005f, .88f);
        }

        void Contact(Player p, Command cmd, bool human)
        {
            Carrier = -1;
            int t = p.Team, dir = Direction(t);
            if ((offside & (1<<p.Id))!=0)
            {
                Restart(Phase.FreeKick, 1 - t, Ball.P);
                return;
            }

            var stats = Teams[t];
            float pressure = Max(0, 1 - Space(t, p.P) / 4);
            float speed = Ball.Velocity.Length();
            bool hands = Hands(p) && Last / 11 != t;
            bool saved = hands && shooter >= 0;
            if (saved)
                stats.Saves++;
            if (passer >= 0 && passer != p.Id && passer / 11 == t)
                stats.Completed++;
            bool fresh = Last != p.Id;
            int previous = Last;
            Last = p.Id;
            Receiver = passer = shooter = -1;offside=0;
            var origin=restartKind;restartKind=Phase.Play;
            Selected[t] = p.Id;
            p.LastAction = Tick;
            if (fresh)
                p.Decision = Tick + (int)((Quick ? 65 + Rand()*135 : 185 + Rand() * 345) * (human ? 1 : 1.24f - .12f * Level[t]));
            V goal = new V(dir * End, 0), toGoal = goal - Ball.P;
            float distance = toGoal.Length();
            float facing = V.Dot(p.Face, Unit(toGoal));
            float execution = human ? 1 : .8f + .1f * Level[t];
            float composure = execution * p.Skill * p.Balance * (.82f + .18f * facing) * (1 - .38f * pressure) * (1 - .12f * Abs(Sin(Tick * .071f)) * p.Velocity.Length() / 8);
            bool header = Ball.H > 1.55f;
            Act act = cmd.Action;
            if (hands)
            {
                p.Contact = Touch.Save;
                p.Cooldown = 22;
                p.Decision = Tick + 40;
                Ball.Velocity = new V(dir * 1.8f, 0);
                Ball.Lift = -Ball.H * 3;
                Ball.Spin = 0;
                if (speed > 19 && Rand() > .58f)
                {
                    float side=Sign(p.P.Y);
                    if(Quick && side==0)side=Ball.P.Y>=0?1:-1;
                    Ball.Velocity = Unit(p.Face + new V(dir, side * (Quick?3:2))) * (Quick?Math.Clamp(speed*.32f,6,10):7);
                    Ball.Lift = 2;
                }

                return;
            }

            if (speed > 18 && fresh && !header && act != Act.Shoot)
            {
                p.Contact = Touch.Block;
                stats.Blocks++;
                p.Cooldown = 25;
                Ball.Velocity = V.Reflect(Ball.Velocity, Unit(Ball.P - p.P)) * .43f + p.Velocity * .25f;
                Ball.Lift = Rand() * 3;
                return;
            }

            if (!human || p.Keeper && act == Act.None && Tick >= p.Decision)
            {
                if (p.P.X * dir < -35 && Abs(p.P.Y) < 20)
                    act = Act.Pass;
                else if ((distance < (Quick?29:21.5f) && Abs(p.P.Y) < 15 && facing > -.25f && (Tick >= p.Decision || distance < (Quick?23:16.5f) || header)))
                    act = Act.Shoot;
                else if (Tick >= p.Decision || pressure > .76f && !fresh || p.Keeper && !fresh)
                {
                    act = Abs(p.P.Y) > 14 && p.P.X * dir > 30 ? Act.Cross : Rand() < .11f ? Act.Through : Rand() < .09f ? Act.Loft : Act.Pass;
                }
            }

            if (act == Act.Shoot)
            {
                float xg = Quality(Abs(toGoal.X), Abs(toGoal.Y), composure);
                if (Space(t, p.P) > 6)
                    xg = Min(.86f, xg * (1 + Max(0, 1 - Abs(toGoal.Y) / 12) * 1.5f));
                stats.Shots++;
                stats.Xg += xg;
                shooter = p.Id;
                // Aim: stick left/right picks a side of the goal; neutral picks the side away from the keeper.
                var keeperAt = Players[(1 - t) * 11].P.Y;
                float aim = human && Abs(cmd.Move.Y) > .15f ? Math.Clamp(cmd.Move.Y, -1, 1) * 3.1f
                    : keeperAt > 0 ? -2.3f : 2.3f;
                // Bounded error: shrinks with composure, grows gently with distance, capped at two goal widths of miss.
                float spread = (2.4f + distance * .25f) * (1.65f - composure) * (human ? .43f : Quick ? (Level[t] switch {0=>1.28f,1=>.84f,2=>.55f,_=>.43f}) : half>=2700*120 ? 2.15f : 1.9f);
                float error = Math.Clamp((Rand() + Rand() + Rand() - 1.5f) * 2 * spread, -Post * 2.2f, Post * 2.2f);
                error *= Min(1.3f, distance / Max(1, Abs(toGoal.X)));
                float power = cmd.Power > 0 ? cmd.Power : .36f + .52f * composure;
                if(Quick && !human)power=Min(1,power+Math.Clamp((distance-10)*.014f,0,.22f));
                Ball.Velocity = Unit(toGoal + new V(0, aim + error)) * (header ? 16 : 16 + power * 9 + composure * 3) + p.Velocity * .17f;
                // Loft rises with distance; random part is small so clean strikes stay on frame.
                Ball.Lift = Max(.2f, distance * (Quick||human?.15f:.17f) + (Rand() - .5f) * 2.4f);
                Ball.Spin = (Rand() - .5f) * 8 + aim * .6f;
                p.Contact = header ? Touch.Header : Touch.Laces;
                p.Cooldown = 36;
                return;
            }

            if (act >= Act.Pass && act <= Act.Cross)
            {
                int id = Choose(p, cmd.Move, human, cmd.Power);
                if (id >= 0)
                {
                    var target = Players[id];
                    V dest = target.P + target.Velocity * .4f;
                    if (act == Act.Through)
                        dest += Quick ? new V(dir*8,target.Velocity.Y*.3f) : new V(dir*6,0);
                    if (act == Act.Cross)
                        dest = new V(dir * 43, dest.Y * .23f);
                    V delta = dest - Ball.P;
                    float d = delta.Length();
                    bool air = act == Act.Cross || act == Act.Loft;
                    float launch = air ? Max(11, Sqrt(d * 12)) : Launch(d, act == Act.Through ? 13 : 11);
                    if(human&&!air)launch*=.93f+.21f*cmd.Power;
                Ball.Velocity = Rotate(Unit(delta), (Rand() - .5f) * (.045f + .18f * (1 - composure)) * (human ? .4f : 1)) * Min(29, launch);
                    Ball.Lift = air ? d * 5.3f / launch : 0;
                    Ball.Spin = air ? 8 * Sign(delta.Y) : 0;
                    if(origin is not (Phase.Throw or Phase.Corner or Phase.GoalKick)){
                        float line=Line(t);
                        foreach(var mate in Players)
                            if(!mate.SentOff && mate.Team==t && mate.Id!=p.Id && mate.P.X*dir>line)offside|=1<<mate.Id;
                    }
                    through = act == Act.Through;
                    Receiver = Selected[t] = id;
                    passer = p.Id;
                    stats.Attempts++;
                    p.Cooldown = 45;
                    p.Contact = header ? Touch.Header : Touch.Instep;
                    return;
                }
            }

            bool tackle = act == Act.Tackle && previous / 11 != t;
            p.Contact = tackle ? Touch.Tackle : header ? Touch.Header : Ball.H > .84f ? Touch.Chest : Touch.Control;
            if (!tackle && Ball.H < .38f && speed < 18.1f)
            {
                Carrier = p.Id;
                p.Cooldown = 10;
                return;
            }
            V move = Unit(cmd.Move);
            float push = tackle ? 4 : cmd.Move.Length() * (cmd.Sprint ? 8 : 5.7f) * (1.17f - .18f * pressure);
            Ball.Velocity = p.Velocity * .61f + move * (Min(push, p.Velocity.Length() + 2) * .48f) + Ball.Velocity * (fresh ? .13f : .025f);
            Ball.Velocity += Limit(p.P + move * .48f - Ball.P, 1) * 3;
            Ball.Lift = Ball.H > R ? -2 : 0;
            Ball.Spin *= .2f;
            p.Cooldown = tackle ? 28 : 12;
        }
    }
}
