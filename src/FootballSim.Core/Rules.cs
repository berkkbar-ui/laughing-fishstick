using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // Kick-offs, restarts, fouls, penalties and shootouts.
    public sealed partial class Match
    {
        void Kickoff(int team = -1)
        {
            for (int i = 0; i < 22; i++)
            {
                var p = Players[i];
                V basePos = Slot(p);
                ClearActions(p);
                if (p.SentOff) { p.P = new V(0, 45); continue; }
                p.P = new V(p.Keeper ? -50 : basePos.X - 18, basePos.Y) * Direction(p.Team);
                if (Len(p.P) < 9.2f)
                    p.P.X = -10 * Direction(p.Team);
                p.Velocity = default;
                p.Face = new V(Direction(p.Team), 0);
                p.Cooldown = 0;
            }

            Restart(Phase.KickOff, team < 0 ? Period % 2 : team, default);
        }

        static void ClearActions(Player p)
        {
            p.KickKind = Kick.None;
            p.KickStrike = -1000;
            p.Holding = false;
            p.Slide = p.Down = 0;
            p.RunUntil = -1;
        }

        void Restart(Phase state, int team, V spot)
        {
            Carrier = -1;
            State = state;
            pause = state == Phase.KickOff ? 240 : 150;
            Ball = new Ball
            {
                P = spot,
                H = R
            };
            Receiver = passer = shooter = -1;
            offside = 0;
            advantageEnd = 0;
            restartKind = state;
            int id = team * 11 + 9;
            if (Players[id].SentOff)
                for (int i = team * 11 + 1; i < team * 11 + 11; i++)
                    if (!Players[i].SentOff) { id = i; break; }
            if (state == Phase.GoalKick)
                id = team * 11;
            else if (state != Phase.KickOff)
                for (int i = 0; i < 22; i++)
                {
                    var p = Players[i];
                    if (!p.SentOff && p.Team == team && !p.Keeper && V.DistanceSquared(p.P, spot) < V.DistanceSquared(Players[id].P, spot))
                        id = p.Id;
                }
            for (int i = 0; i < 22; i++)
            {
                var p = Players[i];
                p.Velocity = default;
                p.Slide = p.Down = 0;
                p.KickKind = Kick.None;
                p.Holding = false;
                if (p.Team != team && Dist(p.P, spot) < 5)
                    p.P = spot + Unit(p.P - spot + new V(.01f, 0)) * 5;
            }

            Last = Selected[team] = id;
            var taker = Players[id];
            taker.Face = Unit(new V(Direction(team), -spot.Y * .1f));
            if (state == Phase.Throw) taker.Face = Unit(new V(Direction(team) * .6f, -Sign(spot.Y)));
            // The taker stands so the ball sits at the boot's contact point for a right- or left-footed strike.
            int foot = taker.Foot;
            taker.P = state == Phase.Throw ? spot - taker.Face * .25f : spot - (ContactPoint(default, taker.Face, foot, Kick.Pass));
            taker.Cooldown = 0;
            taker.Decision = Tick + 45;
            setPiece = true;
        }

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
                    victim.FallTick = Tick;
                    victim.Velocity *= .3f;
                    continue;
                }
                if (Award(p, victim)) return true;
            }
            return false;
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
            float speed = Len(p.Velocity);
            if (slide ? V.Dot(p.Face, victim.Face) > .35f || speed > 7 : speed > BookedLunge)
            {
                p.Bookings++;
                if (p.SentOff) { p.P = new V(0, 45); Selected[p.Team] = NextSwitch(p.Team); }
            }
            bool box = InBox(victim.P, Direction(victim.Team));
            if (!box && victim.Velocity.X * Direction(victim.Team) > 3 && Space(victim.Team, victim.P + victim.Face * 4) > 3)
            {
                advantageEnd = Tick + 100; advantageTeam = victim.Team; foulSpot = victim.P;
                return false;
            }
            victim.FallTick = Tick;
            victim.Velocity *= .2f;
            if (box)
            {
                advantageEnd = 0;
                State = Phase.Penalty; penaltyTeam = victim.Team; Carrier = -1; SetPenalty();
            }
            else Restart(Phase.FreeKick, victim.Team, victim.P);
            return true;
        }

        void SetPenalty()
        {
            pause = 240;
            flight = 0;
            int k = penaltyTeam;
            int dir = State == Phase.Penalty ? Direction(k) : 1;
            int candidate = 10 - Teams[k].Kicks % 11;
            while (Players[11 * k + candidate].SentOff) candidate = (candidate + 10) % 11;
            Last = Selected[k] = 11 * k + candidate;
            Selected[1 - k] = 11 * (1 - k);
            for (int i = 0; i < 22; i++)
            {
                var p = Players[i];
                p.Slide = p.Down = p.Cooldown = 0;
                p.KickKind = Kick.None;
                p.Holding = false;
                if (p.SentOff) continue;
                p.P = State == Phase.Penalty ? new V(dir * (p.Keeper ? -49 : 30 - p.Team * 2), (p.Id % 11 - 5) * 3) : new V(-5 + p.Id % 11 * 1.4f, 5 * p.Team);
                p.Velocity = default;
                p.Face = V.UnitX;
            }

            var taker = Players[Last];
            taker.Face = new V(dir, 0); Players[Selected[1 - k]].Face = new V(-dir, 0);
            Ball = new Ball
            {
                P = new V(dir * 41.5f, 0),
                H = R
            };
            taker.P = Ball.P - ContactPoint(default, taker.Face, taker.Foot, Kick.Shot);
            Players[Selected[1 - k]].P = new V(dir * 52.4f, 0);
        }

        // A penalty, in play or in a shootout: wait for the taker, wind up, strike, then follow the flight.
        void Penalty(Command? home, Command? away)
        {
            int k = penaltyTeam;
            var keeper = Players[Selected[1 - k]];
            var taker = Players[Last];
            var shot = k == 0 ? home : away;
            var dive = k == 0 ? away : home;
            bool live = State == Phase.Penalty;
            int dir = live ? Direction(k) : 1;
            if (flight == 0)
            {
                if (shot.HasValue ? shot.Value.Action != Act.Shoot : --pause > 0) return;
                // The penalty is a timed strike too: wind-up, boot contact, then flight.
                taker.KickKind = Kick.Shot;
                taker.KickFoot = taker.Foot;
                taker.KickStart = Tick;
                taker.KickStrike = Tick + WindUp(Kick.Shot, .8f);
                taker.KickAim = new V(0, shot?.Move.Y ?? 0);
                taker.KickHuman = shot.HasValue;
                flight = -1;
                return;
            }
            if (flight < 0)
            {
                taker.Advance(Dt);
                if (Tick < taker.KickStrike) return;
                StrikePenalty(taker, dir);
                SendKeeper(keeper, dir, dive);
                if (live) { Teams[k].Shots++; Teams[k].ShotsInBox++; Teams[k].ShotDistance += 11; }
                flight = 100;
                shotTick = Tick;
            }

            bool save = KeepPenalty(keeper, dive.HasValue);
            if (!save && dir * Ball.P.X < End + R && --flight > 0) return;
            keeper.Holding = false;
            if (Carrier == keeper.Id) Carrier = -1;
            if (live) FinishPenalty(keeper, save, dir);
            else FinishShootoutKick(save);
        }

        void StrikePenalty(Player taker, int dir)
        {
            float aim = taker.KickHuman ? taker.KickAim.Y * 3.2f : (Rand() > .5f ? 1 : -1) * 2.8f;
            Ball.P = ContactPoint(taker.P, taker.Face, taker.KickFoot, Kick.Shot);
            Ball.Velocity = new V(dir * 25, (aim + (Rand() - .5f) * 2.4f) * 25 / 11);
            Ball.Lift = 3 + Rand() * 4;
            taker.LastAction = Tick;
            taker.Contact = Touch.Laces;
            taker.KickKind = Kick.None;
            Carrier = -1;
            shooter = Last = taker.Id;
        }

        // The keeper picks a side at the strike. A human's stick starts the dive at once.
        void SendKeeper(Player keeper, int dir, Command? dive)
        {
            keeper.Slide = 0;
            keeper.DiveFor = -1000;
            keeper.Face = new V(-dir, 0);
            float side = dive?.Move.Y ?? (Rand() > .5f ? 1 : -1);
            keeper.Target = new V(dir * 52, side * 3);
            if (!dive.HasValue || Abs(side) <= .15f) return;
            keeper.Slide = DiveTicks;
            keeper.DiveSide = Sign(side);
            keeper.DiveH = 1.15f;
            keeper.Velocity = new V(0, keeper.DiveSide * 2.4f);
            keeper.DiveTick = Tick;
            keeper.DiveFor = Tick;
            Teams[keeper.Team].Dives++;
        }

        // Moves the keeper and the ball. Returns whether the shot was saved this tick.
        bool KeepPenalty(Player keeper, bool human)
        {
            if (keeper.Slide == 0 && !human) KeeperReact(keeper);
            if (keeper.Slide > 0) DiveStep(keeper);
            else keeper.Move(new Command { Move = Limit(keeper.Target - keeper.P, 1), Sprint = true }, Ball.P);
            Ball.Step();
            if (keeper.SaveTick == Tick) return true;
            if (keeper.Slide != 0 || Ball.H >= DiveHandHeight(18, Ball.H) + .2f || Dist(keeper.P, Ball.P) >= 1.05f) return false;
            RecordSave(keeper, Len(Ball.Velocity) < 18, keeper.P + Limit(Ball.P - keeper.P, .95f), Math.Clamp(Ball.H, .2f, 2.3f));
            return true;
        }

        void FinishPenalty(Player keeper, bool save, int dir)
        {
            State = Phase.Play;
            offside = 0;
            shooter = passer = Receiver = -1;
            bool over = dir * Ball.P.X >= End + R;
            if (save)
            {
                if (keeper.Slide == 0) Teams[keeper.Team].Saves++;
                Last = keeper.Id;
                keeper.LastAction = Tick;
                keeper.Contact = Touch.Save;
                keeper.Cooldown = 24;
                Ball.Velocity = new V(-dir * 6, 3);
            }
            else if (over && Ball.InMouth) Score(penaltyTeam);
            else if (over) Restart(Phase.GoalKick, 1 - penaltyTeam, new V(dir * 47, 0));
        }

        void FinishShootoutKick(bool save)
        {
            int k = penaltyTeam;
            if (!save && Ball.P.X >= End + R && Ball.InMouth) Teams[k].Penalties++;
            Teams[k].Kicks++;
            Stats a = Teams[0], b = Teams[1];
            // Decided early when one side cannot be caught within five kicks, then by sudden death.
            bool beyondReach = a.Kicks <= 5 && b.Kicks <= 5
                && (a.Penalties > b.Penalties + 5 - b.Kicks || b.Penalties > a.Penalties + 5 - a.Kicks);
            if (beyondReach || a.Kicks >= 5 && a.Kicks == b.Kicks && a.Penalties != b.Penalties)
            {
                State = Phase.Finished;
                return;
            }
            penaltyTeam = 1 - k;
            SetPenalty();
        }
    }
}
