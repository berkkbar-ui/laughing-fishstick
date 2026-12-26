using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // The help with passes that a person gets who plays Assisted. He points roughly at somebody, and the ball goes where that man reaches it before the
    // others, at the pace that suits. It cannot make room where there is none: a man who is marked, or behind an opponent, is as hard to find as ever.
    public sealed partial class Match
    {
        // Semi-assisted passing only snaps to a team-mate close to the stick direction.
        bool InStickLine(int id, V aim, Assist assist) =>
            assist != Assist.Semi || aim == default || V.Dot(Unit(Players[id].P - Ball.P), Unit(aim)) >= .93f;

        // Where a man on the move and a pass played to him now meet. Semi-assisted passes lead him only a little. Assisted ones go to his feet or a good
        // step to either side of them, wherever an opponent has the longest way.
        V Meeting(Player p, Player q, bool air)
        {
            V at = q.P;
            for (int i = 0; i < 2; i++) at = q.P + q.Velocity * Min(1.1f, Dist(Ball.P, at) / (air ? 19 : 14.5f));
            bool full = p.KickAssist == Assist.Assisted;
            at = Lerp(q.P + q.Velocity * .4f, at, full ? .8f : .3f);
            if (!full || air) return at;
            V across = Unit(at - Ball.P), best = at;
            float most = 0;
            for (int side = 0; side < 3; side++)
            {
                V spot = at + new V(-across.Y, across.X) * (side == 0 ? 0 : side == 1 ? 1.3f : -1.3f);
                float safe = PassSafety(p, spot, Launch(Dist(Ball.P, spot), 7), false, q.Id) + (side == 0 ? .03f : 0);
                if (safe > most) (most, best) = (safe, spot);
            }
            return best;
        }

        // Help reaches as far as a roughly pointed stick: half the way to the next of the eight directions of a keyboard, and a little. Whoever points further
        // past his man than that plays it past him too, by most of what is beyond.
        V Astray(Player p, Player q, V spot)
        {
            if (p.KickAim == default) return spot;
            float off = Turn(Unit(q.P - Ball.P), Unit(p.KickAim)), beyond = Max(0, Abs(off) - .48f);
            return Ball.P + Rotate(spot - Ball.P, Sign(off) * .7f * beyond);
        }

        // How many seconds the first opponent comes after the ball or after the receiver, whoever of the two is later. Nobody needs more than a second.
        float Ahead(Player q, V spot, float flight)
        {
            float mine = Max(flight, Arrive(q, spot, .6f, .1f)), first = mine + 1;
            for (int i = (1 - q.Team) * 11; i < (2 - q.Team) * 11; i++)
            {
                var o = Players[i];
                if (!o.SentOff) first = Min(first, Arrive(o, spot, o.Keeper ? 1.4f : .9f, .15f));
            }
            return first - mine;
        }

        // Where a lofted ball comes down for him: around the place that his run takes him to, on the side away from the others. ahead: further on, over the
        // heads of the defence, for a through ball that is chipped.
        V Drop(Player p, Player q, bool ahead)
        {
            float hangs = Dist(Ball.P, q.P) / (Loft(Dist(Ball.P, q.P)) * Hang);
            V natural = q.P + q.Velocity * Min(1.3f, .7f * hangs), best = natural;
            if (ahead) natural = best = q.P + Unit(q.Velocity + new V(Direction(p.Team) * 3.5f, 0)) * (5 + 5 * p.KickPower);
            float most = float.MinValue;
            for (int ring = 0; ring < 3; ring++)
                for (int i = 0; i < (ring == 0 ? 1 : 8); i++)
                {
                    float turn = i * PI / 4;
                    V spot = natural + new V(Cos(turn), Sin(turn)) * (2.5f * ring);
                    if (Abs(spot.X) > End - 4 || Abs(spot.Y) > Side - 3) continue;
                    float d = Dist(Ball.P, spot);
                    float launch = Loft(d), flight = d / (launch * Hang), late = Max(0, Arrive(q, spot, .6f, .1f) - flight);
                    float value = PassSafety(p, spot, launch, true, q.Id) + .5f * Ahead(q, spot, flight) - .8f * late - .03f * ring;
                    if (value > most) (most, best) = (value, spot);
                }
            return best;
        }
        // The share of its first pace that a ball in the air keeps on average.
        const float Hang = .9f;

        // Where he can take a ball in the air: at the height of his chest or lower, not where it is still above his head.
        V Under(Player p)
        {
            var b = Ball;
            float speed = Len(p.Velocity);
            for (int k = 5; k <= 420; k += 5)
            {
                for (int i = 0; i < 5; i++) b.Step();
                if (b.H < 1.2f && Dist(p.P, b.P) <= p.Reach(speed, k * Dt) + .3f) break;
            }
            return b.P;
        }

        // Where a through ball goes for him, and how fast: into the grass ahead of him, so that he runs onto it before anybody else and can take it in his stride.
        V Lead(Player p, Player q, out float pace)
        {
            int dir = Direction(p.Team);
            V run = Unit(q.Velocity + new V(dir * 3.5f, 0)), best = q.P + run * 5;
            float most = float.MinValue;
            pace = Launch(Dist(Ball.P, best), 5);
            for (int far = 0; far < 6; far++)
                for (int side = -1; side <= 1; side++)
                {
                    V spot = q.P + Rotate(run, side * .4f) * (2 + 2.5f * far);
                    if (spot.X * dir > End - 4 || Abs(spot.Y) > Side - 1.5f) continue;
                    float d = Dist(Ball.P, spot);
                    for (int fast = 0; fast < 3; fast++)
                    {
                        float launch = Launch(d, 3 + 1.75f * fast);
                        if (!Meets(q, Unit(spot - Ball.P), launch, out V where, out float when, out float speed)) continue;
                        float value = PassSafety(p, where, launch, false, q.Id) + .25f * Ahead(q, where, when) - .2f * Max(0, speed - Easy) + 1.2f * Threat(where, p.Team) + .012f * far * (1 + 2 * p.KickPower);
                        if (value > most) (most, best, pace) = (value, spot, launch);
                    }
                }
            return best;
        }
        // A rolling ball faster than this, in metres a second, begins to be hard to take: see Control.
        const float Easy = 8;

        // Where, when and how fast a ball rolls that he can get to first, if he can before it is out.
        bool Meets(Player q, V way, float launch, out V where, out float when, out float speed)
        {
            for (float s = 3; s < 60; s++)
            {
                where = Ball.P + way * s;
                when = RollTime(launch, s);
                if (float.IsInfinity(when) || Abs(where.X) > End - 1 || Abs(where.Y) > Side - 1) break;
                if (Arrive(q, where, .6f, .1f) > when) continue;
                speed = Sqrt(Max(0, (launch * launch + RollDecel / Drag) * Exp(-2 * Drag * s) - RollDecel / Drag));
                return true;
            }
            (where, when, speed) = (default, 0, 0);
            return false;
        }
    }
}
