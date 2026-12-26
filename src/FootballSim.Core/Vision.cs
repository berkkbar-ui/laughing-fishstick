using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // Reading the game: what a position is worth and whether a pass, shot or run would come off.
    // Nothing here changes the match, except that a CPU choice draws from the seeded generator.
    public sealed partial class Match
    {
        public float Space(int team, V point)
        {
            float d = 400;
            for (int i = 11 * (1 - team); i < 11 * (2 - team); i++)
                if (!Players[i].SentOff) d = Min(d, V.DistanceSquared(point, Players[i].P));
            return Sqrt(d);
        }

        float Line(int team)
        {
            float first = -53, second = -53;
            for (int i = 0; i < 22; i++)
            {
                var q = Players[i];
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

        // Time for a player to get within reach of a point from his current velocity, after a reaction delay.
        static float Arrive(Player o, V pt, float reach, float reaction)
        {
            V to = pt - o.P;
            float d = Len(to) - reach;
            if (d <= 0) return reaction * .5f;
            return o.RunTime(V.Dot(o.Velocity, to) / (d + reach), d) + reaction;
        }

        // Expected-goal model of an unobstructed strike from (distance to goal line, lateral offset).
        // An open shot from the penalty spot is ~0.35, from 20 m ~0.11.
        public static float Quality(float distance, float lateral, float composure)
        {
            float x = Max(.01f, distance);
            float angle = Atan2(2 * Post * x, x * x + lateral * lateral - Post * Post);
            if (angle < 0) angle += PI;
            float range = Sqrt(x * x + lateral * lateral);
            return Math.Clamp(.95f * (1 - Exp(-1.6f * angle)) * Exp(-.09f * Max(0, range - 5) - .07f * Max(0, range - 18)) * composure, .003f, .9f);
        }

        // Shot value from a point for a team: geometry, defenders inside the shooting cone and the keeper's position.
        public float Xg(V ball, int team, float composure = 1)
        {
            int dir = Direction(team);
            V goal = new V(dir * End, 0), to = goal - ball;
            float dist = Len(to);
            float xg = Quality(End - ball.X * dir, Abs(ball.Y), composure);
            if (dist < .5f) return xg;
            V axis = to / dist;
            for (int i = 0; i < 22; i++)
            {
                var o = Players[i];
                if (o.SentOff || o.Team == team || o.Keeper) continue;
                V v = o.P - ball;
                float along = V.Dot(v, axis);
                if (along < .25f || along > dist) continue;
                float lateral = Abs(Cross2(axis, v)), cone = Post * along / dist + .32f;
                if (lateral > cone) continue;
                // A body close to the shooter covers most of the cone; one near the goal covers little.
                float cover = Math.Clamp(.62f / cone, 0, 1) * (1 - lateral / cone * .6f);
                xg *= 1 - Math.Clamp(cover * .65f, 0, .9f);
            }
            var keeper = Players[(1 - team) * 11];
            if (!keeper.SentOff)
            {
                V angle = Unit(Unit(ball - goal - new V(0, Post)) + Unit(ball - goal + new V(0, Post)));
                V ideal = goal + angle * Math.Clamp(dist * .18f, 1, 6);
                xg *= 1 + .4f * Math.Clamp(Dist(keeper.P, ideal) / 2.5f, 0, 1.5f);
            }
            return Math.Clamp(xg, .002f, .92f);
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
        float Room(V dest, int team) => Math.Clamp(.7f + Space(team, dest) / 14, .8f, 1);

        // Probability a pass from the ball to dest arrives: each opponent races the ball to points along its path. A defender reads
        // most of it from the backswing and starts almost with the ball.
        float PassSafety(Player p, V dest, float launch, bool air, int receiver)
        {
            V from = Ball.P;
            V path = dest - from;
            float d = Len(path);
            if (d < 1) return 1;
            float safe = 1;
            int dir = Direction(p.Team);
            // When the ball passes the points at a sixth, a third and so on of its way.
            Span<float> passes = stackalloc float[6];
            for (int i = 0; i < 6; i++)
            {
                float s = (i + 1) / 6f;
                passes[i] = air ? s * d / launch : Min(9, RollTime(launch, s * d));
            }
            for (int n = 0; n < 22; n++)
            {
                var o = Players[n];
                if (o.SentOff || o.Team == p.Team) continue;
                if (o.Keeper && !InBox(dest, dir) && !air) continue;
                // A body right in front of the boot blocks the ball before anyone can react.
                V rel = o.P - from;
                float along = V.Dot(rel, path) / d, wide = Abs(Cross2(path, rel)) / d;
                if (along is > 0 and < 2.4f && wide < .75f) safe *= wide < Body + .1f ? .15f : .6f;
                // Later than this he is no danger at all, and nobody runs faster than ten metres a second.
                float margin = 1.3f, reach = o.Keeper ? 1.4f : .9f;
                for (int i = 1; i <= 6; i++)
                {
                    float s = i / 6f;
                    if (air && s > .15f && s < .8f) continue;
                    V pt = from + path * s;
                    V run = pt - o.P;
                    if ((Len(run) - reach) * .1f - passes[i - 1] > margin) continue;
                    // Turning to chase a ball played in behind costs a defender about a third of a second.
                    float turn = V.Dot(o.Face, run) < -.3f * Len(run) ? .35f : 0;
                    margin = Min(margin, Arrive(o, pt, reach, .08f + turn) - passes[i - 1]);
                }
                safe *= 1 - 1 / (1 + Exp(margin * 7));
            }
            // The longer it hangs, the less exact it is and the longer the receiver has to wait for it.
            if (air) safe *= 1 - .006f * d;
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

        // A through ball is played into the space ahead of the runner, short of the keeper.
        V ThroughSpace(Player p, Player q, float power)
        {
            int dir = Direction(p.Team);
            V run = Unit(q.Velocity + new V(dir * 3.5f, 0));
            V best = q.P + run * 6;
            float bestScore = float.MinValue;
            for (int i = 0; i < 4; i++)
            {
                V spot = q.P + run * (4 + 3 * i + 4 * power);
                spot.X = dir * Min(spot.X * dir, End - 7);
                float d = Dist(Ball.P, spot);
                float safe = PassSafety(p, spot, Launch(d, 3), false, q.Id);
                float score = safe * Threat(spot, p.Team);
                if (score > bestScore) { bestScore = score; best = spot; }
            }
            return best;
        }

        // Chance of keeping the ball carrying it to a point: each opponent races the carrier to points on the way.
        float DribbleKeep(Player p, V point)
        {
            float keep = 1;
            V path = point - p.P;
            float len = Max(.1f, Len(path));
            float pace = Max(3.5f, Min(Len(p.Velocity) + 1.5f, 6.5f));
            for (int n = 0; n < 22; n++)
            {
                var o = Players[n];
                if (o.SentOff || o.Team == p.Team || o.Keeper) continue;
                float margin = 9;
                for (int i = 1; i <= 4; i++)
                    margin = Min(margin, Arrive(o, p.P + path * (i / 4f), .8f, 0) - len * i / 4f / pace);
                keep *= 1 - .85f / (1 + Exp(margin * 6));
            }
            if (Abs(point.X) > End - 1 || Abs(point.Y) > Side - 1) keep *= .3f;
            return keep * (.7f + .3f * p.Rate(Stat.Dribbling));
        }

        // Receiver choice. For humans it is fully deterministic and led by the stick direction
        // (alignment, then lane safety, distance and offside); CPU keeps its seeded variation.
        int Choose(Player p, V aim, bool human, float hold = .34f, Act act = Act.Pass)
        {
            int id = -1, dir = Direction(p.Team);
            float best = float.MinValue, line = Line(p.Team);
            bool steering = human && aim.LengthSquared() > .09f, over = human && act == Act.Loft;
            for (int i = 0; i < 22; i++)
            {
                var q = Players[i];
                if (q.SentOff || q.Team != p.Team || q.Id == p.Id)
                    continue;
                V delta = q.P - Ball.P;
                float d = Len(delta);
                if (d < 2)
                    continue;
                float alignment = steering ? V.Dot(Unit(aim), Unit(delta)) : 0;
                // The keeper is only a candidate when the player deliberately points at him.
                if (q.Keeper && !(human && alignment > .8f))
                    continue;
                float lane = 5;
                V lead = q.P + q.Velocity * Min(.6f, d / 20);
                V run = lead - Ball.P;
                float runLength = Max(.1f, Len(run));
                for (int j = 0; j < 22; j++)
                {
                    var o = Players[j];
                    if (o.Team == p.Team || o.SentOff) continue;
                    V relative = o.P + o.Velocity * .25f - Ball.P;
                    float t = Math.Clamp(V.Dot(relative, run) / (runLength * runLength), 0, 1);
                    if (t > .06f) lane = Min(lane, Dist(relative, t * run));
                }
                // Whoever stands under a high ball does not matter, only who is near him where it comes down.
                if (over) lane = Min(5, Space(p.Team, lead));

                float score = (p.P.X * dir < -30 ? delta.X * dir * .72f : 0) + Min(9, Space(p.Team, q.P)) + (steering ? .08f : .24f) * dir * delta.X - Abs(d - 12) * (steering ? .15f : .72f) + lane * 2.3f;
                if (!human)
                    score += Rand() * 5;
                if (q.P.X * dir > line && !q.Keeper)
                    score -= 25;
                if (steering)
                {
                    score += alignment * 70 + (alignment > .55f ? 10 : -20);
                    // Whoever plays means the man he points at, not a freer one beside him: 25 degrees off weigh as much as the best passing lane.
                    float off = Turn(aim, delta) / .436f;
                    score -= Min(14 * off * off, 60);
                }
                if (human && hold > 0)
                    score -= Abs(d - ((over ? 14 : 6) + hold * 30)) * .5f;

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
