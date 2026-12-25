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

        // Returns whether play stopped. When advantage is played the victim runs on and the tick continues.
        bool Award(Player p, Player victim)
        {
            Teams[p.Team].Fouls++;
            bool slide = p.Slide > 0;
            if (slide) Teams[p.Team].SlideFouls++; else Teams[p.Team].TripFouls++;
            p.Slide = 0;
            p.Cooldown = 60;
            p.Down = 40;
            Moment call = Moment.Foul;
            float speed = Len(p.Velocity);
            if (slide ? V.Dot(p.Face, victim.Face) > .35f || speed > 7 : speed > BookedLunge)
            {
                p.Bookings++;
                call = p.SentOff ? Moment.Red : Moment.Yellow;
                if (p.SentOff) Selected[p.Team] = NextSwitch(p.Team);
            }
            bool box = InBox(victim.P, Direction(victim.Team));
            if (!box && victim.Velocity.X * Direction(victim.Team) > 3 && Space(victim.Team, victim.P + victim.Face * 4) > 3)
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
