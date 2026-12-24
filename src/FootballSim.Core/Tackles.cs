using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // Standing lunges, slides and body contact.
    public sealed partial class Match
    {
        // Ticks from a standing-tackle lunge to the moment the boot arrives.
        public const int Lunge = 9;
        // Outfield slide duration. Keepers dive for DiveTicks instead.
        public const int SlideTicks = 58;

        void StartTackle(Player p, Command order)
        {
            if (p.Cooldown > 0 || Tick - p.LungeTick < Lunge + 22 || p.Kicking(Tick)) return;
            float d = Dist(p.P, Ball.P);
            p.TackleTick = Tick;
            Teams[p.Team].Tackles++;
            if (order.Action == Act.Slide || order.Sprint && Len(p.Velocity) > 4f && d > 1.3f && d < 6.5f && V.Dot(p.Face, Unit(Ball.P - p.P)) > .35f)
            {
                // Assisted slide: steer toward where the ball will be when the boot arrives, within 25 degrees.
                float speed = Max(Len(p.Velocity) * 1.1f, 7f);
                float arrive = Math.Clamp((d - .92f) / speed, .05f, .5f);
                V pred = Ball.P + Ball.Velocity * arrive;
                V aim = Unit(pred - p.P);
                // A CPU slider has already lined up on its own interception point (move and face agree): keep it.
                bool planned = order.Move != default && V.Dot(Unit(order.Move), p.Face) > .995f;
                if (!planned && V.Dot(aim, p.Face) > .9f) p.Face = aim;
                p.Slide = SlideTicks;
                p.Velocity = p.Face * speed;
                p.Cooldown = 0;
                p.KickResult = 0;
                Teams[p.Team].Slides++;
                return;
            }
            p.LungeTick = Tick;
            p.LungeFoot = Cross2(p.Face, Ball.P - p.P) > 0 ? 0 : 1;
            V to = Unit(Ball.P + Ball.Velocity * (Lunge * Dt) - p.P);
            if (to != default && V.Dot(to, p.Face) > 0) p.Face = Unit(Lerp(p.Face, to, .7f));
            Teams[p.Team].StandingTackles++;
        }

        // The lunging boot arrives: it wins the ball if the ball is there, otherwise the tackler is off balance.
        void ResolveLunge(Player p)
        {
            V foot = p.P + p.Face * .72f + Left(p.Face) * (p.LungeFoot == 0 ? .14f : -.14f);
            Player? c = Carrier >= 0 ? Players[Carrier] : null;
            if (c != null && c.Team == p.Team) return;
            if (Ball.H < .6f && Dist(foot, Ball.P) < .6f && (c == null || !c.Holding && Rand() < Duel(p, c)))
            {
                Teams[p.Team].StandingWon++;
                WinBall(p, c);
                Selected[p.Team] = p.Id;
                if (Dist(p.P, Ball.P) < .95f && Rand() < .55f)
                {
                    // Block tackle: the ball stays with the tackler.
                    Carrier = p.Id;
                    Ball.Velocity = p.Velocity + p.Face * .6f;
                    p.TouchTick = Tick; p.TouchKind = 3; p.TouchFoot = p.LungeFoot;
                    p.Cooldown = 6;
                }
                else
                {
                    V away = c != null ? Unit(Ball.P - c.P) : p.Face;
                    Ball.Velocity = Unit(away + p.Face) * (3 + 2.5f * Rand());
                    p.Cooldown = 12;
                }
                Ball.Lift = 0;
                return;
            }
            p.Cooldown = 26;
            p.Down = 18;
            // A boot that misses the ball may find the carrier's leg: usually from behind, seldom from the front.
            if (c != null && Dist(foot, c.P) < .55f && Rand() < TripRisk * Math.Clamp(.45f + .55f * V.Dot(c.Face, p.Face), .1f, 1))
                Award(p, c);
        }

        const float TripRisk = .8f;

        // The chance that a boot which reaches the ball also takes it: better the further the ball is from its carrier and
        // the more squarely he is met, worse against a body in the way, a stronger man or better feet.
        float Duel(Player p, Player c)
        {
            float exposed = Dist(Ball.P, c.P), front = V.Dot(Unit(p.P - c.P), c.Face);
            return Math.Clamp(.5f + .8f * (exposed - .55f) + .12f * front - .4f * c.Shield + .5f * (p.Strength - c.Strength) + .9f * (p.Skill - c.Skill), .08f, .92f);
        }

        void SlideStep(Player p)
        {
            if (p.Keeper) { DiveStep(p); return; }
            p.Slide--;
            p.Velocity *= 1 - 1.1f * Dt;
            p.Travel();
            p.Stride = (p.Stride + Dt * 4) % (2 * PI);
            int age = SlideTicks - p.Slide;
            if (p.KickResult == 0 && age >= 3 && age <= 42 && Ball.H < .45f && State == Phase.Play)
            {
                // The leading boot sweeps along the ground ahead of the hip.
                V leg = p.P + p.Face * .92f;
                V hip = p.P + p.Face * .3f;
                if (Dist(leg, Ball.P) < .5f || Dist(hip, Ball.P) < .45f)
                {
                    p.KickResult = 1;
                    Teams[p.Team].SlidesWon++;
                    WinBall(p, Carrier >= 0 && Players[Carrier].Team != p.Team ? Players[Carrier] : null);
                    Ball.Velocity = p.Face * (Len(p.Velocity) * .65f + 1.5f) + Left(p.Face) * (Rand() - .5f) * 3;
                    Ball.Lift = .5f;
                }
            }
            if (p.Slide == 0) { p.Cooldown = 52; p.Down = 46; }
            else if (p.Cooldown > 0) p.Cooldown--;
        }

        // A second press gets a slider who missed back on his feet sooner.
        void GetUp(Player p)
        {
            if (p.Keeper || p.Slide <= 0 || SlideTicks - p.Slide < 34) return;
            p.Slide = 0;
            p.Cooldown = 30;
            p.Down = 26;
        }

        // A hand on the shirt of a carrier who is getting away. It slows them both down, and sooner or later the referee sees it.
        void Grab(Player p)
        {
            var c = Carrier >= 0 ? Players[Carrier] : null;
            if (c == null || c.Team == p.Team || c.Holding || Dist(c.P, p.P) > 1.25f || V.Dot(c.Face, p.P - c.P) > .35f) { p.Grip = 0; return; }
            p.Grip++;
            float hold = .9f * Math.Clamp(1 + 1.2f * (p.Strength - c.Strength), .6f, 1.4f);
            if (Len(c.Velocity) > 2.5f) c.Velocity *= 1 - hold * Dt;
            p.Velocity += Limit(c.Velocity - p.Velocity, 4 * Dt);
            p.Brace = c.Brace = 1;
            p.BraceSide = Cross2(p.Face, c.P - p.P) >= 0 ? 1 : -1;
            c.BraceSide = Cross2(c.Face, p.P - c.P) >= 0 ? 1 : -1;
            if (p.Grip > 36 && Rand() < .011f) Award(p, c);
        }

        // A tackler's touch takes the ball off its carrier, if it has one, and leaves it loose.
        void WinBall(Player p, Player? loser)
        {
            if (loser != null)
            {
                // The dispossessed player cannot trap the ball again in the same tick.
                loser.Cooldown = Math.Max(loser.Cooldown, 14);
                if (loser.Kicking(Tick))
                {
                    loser.KickKind = Kick.None;
                    Teams[loser.Team].Whiffs++;
                    Teams[loser.Team].Dispossessed++;
                }
            }
            Carrier = passer = shooter = striker = Receiver = -1;
            Last = p.Id;
            p.LastAction = Tick;
            p.Contact = Touch.Tackle;
        }

        // How much of a push a player withstands: his strength, more so while he shields the ball with his feet set.
        // Set for the challenge, a defender pushes harder too.
        float Might(Player p) => p.Strength * (1 + .7f * p.Shield + (p.Jockeying ? .2f : 0)) * (Tick - p.StumbleTick < 60 || p.Grounded(Tick) ? .5f : 1);

        // Bodies cannot overlap: whoever has more might gives less ground. Opponents who meet lean on each other, and a hard
        // knock staggers the one who takes more of it and may shake the ball loose.
        void Separate()
        {
            for (int i = 0; i < 21; i++)
                for (int j = i + 1; j < 22; j++)
                {
                    var a = Players[i];
                    var b = Players[j];
                    if (a.SentOff || b.SentOff) continue;
                    V diff = a.P - b.P;
                    if (diff.LengthSquared() >= .36f) continue;
                    float gap = Len(diff), ma = Might(a), mb = Might(b), share = mb / (ma + mb);
                    V n = gap < .001f ? new V(1, 0) : diff / gap;
                    a.P += n * ((.6f - gap) * share);
                    b.P -= n * ((.6f - gap) * (1 - share));
                    if (a.Team == b.Team || a.Slide > 0 || b.Slide > 0) continue;
                    a.Brace = b.Brace = 1;
                    a.BraceSide = Cross2(a.Face, -n);
                    b.BraceSide = Cross2(b.Face, n);
                    float closing = V.Dot(b.Velocity - a.Velocity, n);
                    if (closing <= 0) continue;
                    // The momentum into each other is spent, each taking the share his opponent's might deals him.
                    a.Velocity += n * (closing * .8f * share);
                    b.Velocity -= n * (closing * .8f * (1 - share));
                    Knock(a, b, n, closing * share);
                    Knock(b, a, -n, closing * (1 - share));
                }
        }

        void Knock(Player p, Player by, V push, float impact)
        {
            if (impact < 1.7f || Tick - p.StumbleTick < 60) return;
            p.StumbleTick = Tick;
            p.StumbleDir = push;
            p.Velocity *= .7f;
            if (p.Id != Carrier || p.Holding || Rand() >= .35f) return;
            Carrier = -1;
            Ball.Velocity += push * 1.5f + by.Velocity * .3f;
        }
    }
}
