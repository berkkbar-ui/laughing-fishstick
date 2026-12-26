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

        // How far in front of him the boot of a standing tackle comes down, and how far it wins the ball round there.
        const float Boot = .72f, Sweep = .6f;

        // Two different things that never turn into each other: the standing tackle, with a step or two towards the ball if a person asks for it from a
        // little too far away, and the slide.
        void StartTackle(Player p, Command order, bool human)
        {
            if (p.Cooldown > 0 || Tick - p.LungeTick < Lunge + 22 || p.Kicking(Tick)) return;
            float d = Dist(p.P, Ball.P);
            p.TackleTick = Tick;
            Teams[p.Team].Tackles++;
            if (order.Action == Act.Slide)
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
            p.LungeTick = Tick + (human ? StepIn(p) : 0);
            p.LungeFoot = Cross2(p.Face, Ball.P - p.P) > 0 ? 0 : 1;
            V to = Unit(Ball.P + Ball.Velocity * (Lunge * Dt) - p.P);
            if (to != default && V.Dot(to, p.Face) > 0) p.Face = Unit(Lerp(p.Face, to, .7f));
            Teams[p.Team].StandingTackles++;
        }

        // The ticks a person's player runs at the ball before his boot goes out: none when it is within reach, and none when it is too far for a tackle.
        int StepIn(Player p)
        {
            const int longest = 26;
            for (int n = 0; n <= longest; n += 2)
            {
                var at = Ball.After(n + Lunge);
                float run = Max(Len(p.Velocity), 5) * (n + Lunge) * Dt;
                if (at.H < .6f && Dist(at.P, p.P) < Boot + Sweep * .6f + run && V.Dot(Unit(at.P - p.P), p.Face) > .1f) return n;
            }
            return 0;
        }

        // The lunging boot arrives: it wins the ball if the ball is there, otherwise the tackler is off balance.
        void ResolveLunge(Player p)
        {
            V foot = p.P + p.Face * Boot + Left(p.Face) * (p.LungeFoot == 0 ? .14f : -.14f);
            bool human = Human(p);
            Player? c = Carrier >= 0 ? Players[Carrier] : null;
            if (c != null && c.Team == p.Team) return;
            if (Ball.H < .6f && Dist(foot, Ball.P) < Sweep + .04f * p.Is(Stat.StandingTackle) + (human ? .1f : 0) && (c == null || !c.Holding && Rand() < Duel(p, c) + (human ? Timing : 0)))
            {
                Teams[p.Team].StandingWon++;
                WinBall(p, c);
                Selected[p.Team] = p.Id;
                if (Dist(p.P, Ball.P) < (human ? 1.4f : .95f) && Rand() < (human ? .85f : .55f))
                {
                    // Block tackle: the ball stays with the tackler, who comes away with it while the other one is still falling into where it was.
                    Carrier = p.Id;
                    if (human && c != null)
                    {
                        // He puts his weight behind the ball, which stops him, and goes on with it.
                        V way = Past(p, c);
                        (Ball.Velocity, p.Velocity) = (way * 3.4f, way * Min(Len(p.Velocity), 2.6f));
                    }
                    else Ball.Velocity = p.Velocity + p.Face * .6f;
                    if (c != null) Beaten(c, p.Face);
                    p.TouchTick = Tick; p.TouchKind = 3; p.TouchFoot = p.LungeFoot;
                    p.Cooldown = human ? 20 : 6;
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
            p.Cooldown = Sooner(p, 26);
            p.Down = Sooner(p, 18);
            // A boot that misses the ball may find the carrier's leg: usually from behind, seldom from the front.
            if (c != null && Dist(foot, c.P) < .55f && Rand() < TripRisk * (1 - .2f * p.Is(Stat.StandingTackle)) * Math.Clamp(.45f + .55f * V.Dot(c.Face, p.Face), .1f, 1))
                Award(p, c);
        }

        const float TripRisk = .8f;
        // Whoever presses the button at the right moment has judged better than a throw of the dice.
        const float Timing = .14f;

        // Where the winner of a tackle takes the ball: where he wants to go, but round the other man and not into him.
        V Past(Player p, Player c)
        {
            V foe = Unit(c.P - Ball.P), way = orders[p.Id].Move == default ? p.Face : Unit(orders[p.Id].Move);
            float across = Cross2(foe, way), side = Abs(across) > .1f ? Sign(across) : p.LungeFoot == 0 ? 1 : -1;
            return V.Dot(foe, way) < .2f ? way : Rotate(foe, side * 1.35f);
        }

        // He has lost the ball to a clean tackle: a stumble, and his run is over.
        void Beaten(Player p, V push)
        {
            p.StumbleTick = Tick;
            p.StumbleDir = push;
            p.Velocity *= .6f;
            p.Cooldown = Math.Max(p.Cooldown, 40);
        }

        // Ticks until he is ready again after a challenge: fewer the quicker he reacts.
        static int Sooner(Player p, int ticks) => (int)(ticks * (1 - .15f * p.Is(Stat.Reactions)));

        // The chance that a boot which reaches the ball also takes it: better the further the ball is from its carrier and
        // the more squarely he is met and the better the tackler, worse against a body in the way, a stronger man or better feet.
        float Duel(Player p, Player c)
        {
            float exposed = Dist(Ball.P, c.P), front = V.Dot(Unit(p.P - c.P), c.Face);
            return Math.Clamp(.5f + .8f * (exposed - .55f) + .12f * front - (c.Has(Talent.Oak) ? .6f : .4f) * c.Shield
                + .13f * p.Is(Stat.StandingTackle) - .05f * c.Is(Stat.Dribbling) - .02f * c.Is(Stat.BallControl) + .05f * (p.Is(Stat.Strength) - c.Is(Stat.Strength)), .08f, .92f);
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
                float sweep = .5f + .07f * p.Is(Stat.SlidingTackle) + (p.Has(Talent.Sweeper) ? .08f : 0);
                if (Dist(leg, Ball.P) < sweep || Dist(hip, Ball.P) < sweep - .05f)
                {
                    p.KickResult = 1;
                    Teams[p.Team].SlidesWon++;
                    WinBall(p, Carrier >= 0 && Players[Carrier].Team != p.Team ? Players[Carrier] : null);
                    // The best of them come away with it instead of knocking it out of play.
                    Ball.Velocity = p.Face * (p.Has(Talent.Sweeper) ? Len(p.Velocity) * .5f : Len(p.Velocity) * .65f + 1.5f) + Left(p.Face) * (Rand() - .5f) * 3;
                    Ball.Lift = .5f;
                }
            }
            // Whoever has got the ball is up again sooner than whoever has missed it.
            if (p.Slide == 0) (p.Cooldown, p.Down) = p.KickResult == 1 ? (Sooner(p, 34), Sooner(p, 30)) : (Sooner(p, 52), Sooner(p, 46));
            else if (p.Cooldown > 0) p.Cooldown--;
        }

        // A second press gets a slider who missed back on his feet sooner.
        void GetUp(Player p)
        {
            if (p.Keeper || p.Slide <= 0 || SlideTicks - p.Slide < 34) return;
            p.Slide = 0;
            p.Cooldown = Sooner(p, 30);
            p.Down = Sooner(p, 26);
        }

        // A hand on the shirt of a carrier who is getting away. It slows them both down, and sooner or later the referee sees it.
        void Grab(Player p)
        {
            var c = Carrier >= 0 ? Players[Carrier] : null;
            if (c == null || c.Team == p.Team || c.Holding || Dist(c.P, p.P) > 1.25f || V.Dot(c.Face, p.P - c.P) > .35f) { p.Clutch = 0; return; }
            p.Clutch++;
            float hold = .9f * Math.Clamp(1 + .12f * (p.Is(Stat.Strength) - c.Is(Stat.Strength)), .6f, 1.4f);
            if (Len(c.Velocity) > 2.5f) c.Velocity *= 1 - hold * Dt;
            p.Velocity += Limit(c.Velocity - p.Velocity, 4 * Dt);
            p.Brace = c.Brace = 1;
            p.BraceSide = Cross2(p.Face, c.P - p.P) >= 0 ? 1 : -1;
            c.BraceSide = Cross2(c.Face, p.P - c.P) >= 0 ? 1 : -1;
            if (p.Clutch > 36 && Rand() < .011f) Award(p, c);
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
        // Set for the challenge, a defender pushes harder too, and so does whoever likes a fight.
        float Might(Player p) => (1 + .21f * p.Is(Stat.Strength) + (p.Id == Carrier ? 0 : .04f * p.Is(Stat.Aggression)))
            * (1 + (p.Has(Talent.Oak) ? 1.1f : .7f) * p.Shield + (p.Jockeying ? .2f : 0)) * (Tick - p.StumbleTick < 60 || p.Grounded(Tick) ? .5f : 1);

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
            if (impact < 1.7f * (1 + .2f * p.Is(Stat.Balance)) || Tick - p.StumbleTick < 60) return;
            p.StumbleTick = Tick;
            p.StumbleDir = push;
            p.Velocity *= .7f;
            if (p.Id != Carrier || p.Holding || Rand() >= .35f * (1 - .4f * p.Is(Stat.Balance))) return;
            Carrier = -1;
            Ball.Velocity += push * 1.5f + by.Velocity * .3f;
        }
    }
}
