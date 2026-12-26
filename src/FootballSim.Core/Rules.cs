using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // Fouls and cards.
    public sealed partial class Match
    {
        // A slider who takes man before ball is penalised; the ball-first challenge is legal and the carrier goes down.
        bool Foul()
        {
            for (int i = 0; i < 22; i++)
            {
                var p = Players[i];
                if (p.Slide <= 0 || p.Keeper || p.SentOff) continue;
                int victimId = Carrier >= 0 ? Carrier : (Last / 11 != p.Team && Dist(Players[Last].P, Ball.P) < 2 ? Last : -1);
                if (victimId < 0) continue;
                var victim = Players[victimId];
                if (victim.Team == p.Team || victim.FallTick > Tick - 60) continue;
                // The sliding boot reaches ahead of the body; the body sweeps through the carrier's standing leg.
                V legs = p.P + p.Face * .55f;
                if (V.DistanceSquared(legs, victim.P) > .62f * .62f && V.DistanceSquared(p.P, victim.P) > .55f * .55f) continue;
                if (p.KickResult == 1)
                {
                    // Ball won first: the carrier is upended without a foul.
                    BringDown(victim);
                    continue;
                }
                if (Award(p, victim)) return true;
            }
            return false;
        }

        // The leg that is taken from under him costs a runner some of his pace, the grass takes the rest: see Lie.
        void BringDown(Player p)
        {
            p.FallTick = Tick;
            p.Velocity *= .75f;
        }

        // A standing foul is booked above this speed (m/s) when the boot arrives. Tacklers slow to about 2.4 m/s for a
        // jockeyed lunge, so this picks out those still running: 17% of 289 standing fouls over 120 full matches.
        const float BookedLunge = 3;

        // Laws of the Game 2025/26, Law 12, as far as the match knows what they ask about. Denying an obvious goal-scoring opportunity is a sending-off, or a
        // caution where the penalty restores it or play goes on. Stopping a promising attack is a caution, and so is the fourth foul of one man. A slide
        // from behind at full pace endangers the opponent, which is serious foul play.
        const float Dangerous = 8.2f;
        const int Persistent = 4;

        // How many opponents other than the keeper and the fouler could still come between a man and the goal.
        int Between(Player victim, Player fouler)
        {
            int dir = Direction(victim.Team), count = 0;
            for (int i = (1 - victim.Team) * 11 + 1; i < (1 - victim.Team) * 11 + 11; i++)
            {
                var o = Players[i];
                if (o == fouler || o.SentOff || o.Down > 0) continue;
                // Level with him counts if he is near enough to get there.
                float ahead = (o.P.X - victim.P.X) * dir;
                if (ahead > -1 && Abs(o.P.Y - victim.P.Y * (1 - Math.Clamp(ahead / 30, 0, 1))) < 6 + .35f * Max(0, ahead)) count++;
            }
            return count;
        }

        // What a foul takes away: 2 an obvious chance to score, 1 a promising attack, 0 neither.
        int Denied(Player victim, Player fouler)
        {
            int dir = Direction(victim.Team);
            float left = Dist(victim.P, new V(dir * End, 0));
            if (victim.Velocity.X * dir < 2.5f || Dist(Ball.P, victim.P) > 2.5f || left > 42) return 0;
            int between = Between(victim, fouler);
            return between == 0 && left < 30 && Abs(victim.P.Y) < 20 ? 2 : between <= 1 ? 1 : 0;
        }

        // Returns whether play stopped. When advantage is played the victim runs on and the tick continues.
        bool Award(Player p, Player victim)
        {
            Teams[p.Team].Fouls++;
            bool slide = p.Slide > 0;
            int booked = p.Bookings;
            if (slide) Teams[p.Team].SlideFouls++; else Teams[p.Team].TripFouls++;
            p.Slide = 0;
            p.Cooldown = 60;
            p.Down = 40;
            Moment call = Moment.Foul;
            float speed = Len(p.Velocity);
            bool box = InBox(victim.P, Direction(victim.Team)), behind = V.Dot(p.Face, victim.Face) > .35f;
            bool goesOn = !box && victim.Velocity.X * Direction(victim.Team) > 3 && Space(victim.Team, victim.P + victim.Face * 4) > 3;
            int denied = Denied(victim, p);
            p.Offences++;
            if (slide && behind && speed > Dangerous || denied == 2 && !box && !goesOn) p.Bookings = 2;
            else if ((slide ? behind || speed > 7 : speed > BookedLunge) || denied == 2 || denied == 1 && !box && !goesOn || p.Offences == Persistent) p.Bookings++;
            if (p.Bookings > booked)
            {
                call = p.SentOff ? Moment.Red : Moment.Yellow;
                if (p.SentOff) Selected[p.Team] = NextSwitch(p.Team);
            }
            if (goesOn)
            {
                advantageEnd = Tick + 100; advantageTeam = victim.Team; foulSpot = victim.P;
                // Play goes on, but the card counts.
                if (call != Moment.Foul) Tell(call, p.Id, victim.Id);
                return false;
            }
            BringDown(victim);
            Tell(call, p.Id, victim.Id);
            Stop(victim.Team, victim.P, box, call == Moment.Foul ? box ? 300 : 110 : 420);
            return true;
        }
    }
}
