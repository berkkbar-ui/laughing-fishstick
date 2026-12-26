using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // Everything between the whistle and the next kick: kick-offs, dead balls, celebrations and intervals. Stoppages last a fixed number of ticks in the match itself, so two machines playing the same match stay
    // in step whatever they show meanwhile. The presentation fills them with close-ups and replays.
    public sealed partial class Match
    {
        // A goal: the celebration, then the time for its replays.
        public const int Celebration = 780, GoalBreak = Celebration + 1260;
        const int IntervalBreak = 1800, SkippedBreak = 32;
        // Ticks left of the current stoppage.
        public int Break => State is Phase.Play or Phase.Finished ? 0 : Math.Max(0, pause);
        // The ball is dead, or placed and not yet struck.
        bool Dead => State != Phase.Play || setPiece;
        // Play may start: the taker stands over the ball.
        public bool Placed => State == Phase.Play && setPiece;
        // Whether everybody waits for the ball to come back into play, which is the time for changes.
        public bool Halted => State is Phase.Stopped or Phase.Throw or Phase.Corner or Phase.GoalKick or Phase.FreeKick or Phase.Goal or Phase.Interval;
        // Whether somebody is lining up a shot at a free kick or a penalty (see Preview).
        public bool Lining => Shooting || State is Phase.Penalty or Phase.Shootout && duel is Duel11.Waiting or Duel11.RunUp;
        public bool Throwing => restartKind == Phase.Throw;
        // Where the taker stands and which way he faces before the kick, and how far up the pitch a throw-in was given.
        V takeSpot, takeFace;
        // Since when the ball may be played.
        int placed;
        float throwSpot;
        // What follows a stopped foul.
        V nextSpot;
        int nextTeam;
        bool nextPenalty;

        void HearSkips(Command? home, Command? away)
        {
            TeamState a = sides[0], b = sides[1];
            if (State == Phase.Play) { a.Skipping = b.Skipping = false; return; }
            a.Skipping |= home?.Skip ?? true;
            b.Skipping |= away?.Skip ?? true;
            if (!a.Manned && !b.Manned || !a.Skipping || !b.Skipping) return;
            a.Skipping = b.Skipping = false;
            if (State is Phase.Goal or Phase.Interval or Phase.Stopped or Phase.KickOff) pause = Math.Min(pause, SkippedBreak);
        }

        void Kickoff(int team = -1)
        {
            for (int i = 0; i < 22; i++)
            {
                var p = Players[i];
                V basePos = Slot(p);
                ClearActions(p);
                p.FallTick = p.StumbleTick = -1000;
                if (p.SentOff) continue;
                p.P = new V(p.Keeper ? -50 : basePos.X - 18, basePos.Y) * Direction(p.Team);
                if (Len(p.P) < 9.2f)
                    p.P.X = -10 * Direction(p.Team);
                p.Velocity = default;
                p.Face = new V(Direction(p.Team), 0);
                p.Cooldown = 0;
            }

            Restart(Phase.KickOff, team < 0 ? Period % 2 : team, default);
            Tell(Moment.KickOff, Last);
        }

        static void ClearActions(Player p)
        {
            p.KickKind = Kick.None;
            p.KickStrike = -1000;
            p.Trick = Trick.None;
            p.Holding = p.Jockeying = p.Rushing = false;
            p.Slide = p.Down = 0;
            p.RunUntil = p.RunTurn = p.IntentUntil = p.FooledUntil = p.PushUntil = -1;
        }

        // The whistle for a foul. Play stands still while the referee deals with it.
        void Stop(int team, V spot, bool penalty, int ticks)
        {
            State = Phase.Stopped;
            pause = ticks;
            nextTeam = team;
            nextSpot = spot;
            nextPenalty = penalty;
            advantageEnd = 0;
            Carrier = Receiver = passer = shooter = striker = -1;
            if (penalty) Tell(Moment.Penalty, InPlace(team, 9).Id);
        }

        void Restart(Phase state, int team, V spot)
        {
            Carrier = Receiver = passer = shooter = striker = -1;
            State = restartKind = state;
            pause = state switch { Phase.KickOff => 260, Phase.Throw => 130, Phase.FreeKick => 200, _ => 240 };
            Ball = new Ball { P = spot, H = R };
            offside = 0;
            advantageEnd = 0;
            for (int i = 0; i < 22; i++)
            {
                var p = Players[i];
                p.KickKind = Kick.None;
                p.Trick = Trick.None;
                p.Holding = false;
                p.RunUntil = -1;
            }
            var taker = Players[Taker(state, team, spot)];
            Last = Selected[team] = taker.Id;
            taker.Cooldown = 0;
            setPiece = true;
            throwSpot = spot.X;
            Prepare(taker);
            if (state == Phase.KickOff) Place(taker);
            if (state == Phase.Corner) Tell(Moment.Corner, taker.Id);
        }

        // The keeper takes goal kicks, the centre-forward kicks off, and otherwise the nearest player on his feet goes.
        int Taker(Phase state, int team, V spot)
        {
            if (state == Phase.GoalKick) return team * 11;
            int id = -1;
            float near = float.MaxValue;
            for (int i = team * 11 + 1; i < team * 11 + 11; i++)
            {
                var p = Players[i];
                if (p.SentOff) continue;
                float d = state == Phase.KickOff ? Math.Abs(p.Spot - (sides[team].Shape is Shape.FourTwoThreeOne ? 10 : 9)) : V.DistanceSquared(p.P, spot) + (p.Grounded(Tick) ? 400 : 0);
                // A free kick within range and a corner go to the best at it among those near.
                if (state == Phase.FreeKick && InRange(team, spot)) d = d * .3f - 300 * p.Is(Stat.FreeKicks);
                if (state == Phase.Corner) d = d * .5f - 600 * p.Is(Stat.Crossing);
                if (d < near) { near = d; id = i; }
            }
            return id;
        }

        void Place(Player taker)
        {
            taker.P = takeSpot;
            taker.Face = takeFace;
            taker.Velocity = default;
        }

        // Whoever has not taken a dead ball after this time has it taken by the computer, so that nobody can keep the other one waiting.
        const int TimeToKick = 15 * 120;
        bool Overdue => setPiece && Tick > placed + TimeToKick;

        // The time before a restart: everyone walks or jogs to his place. Play goes on from the next tick.
        void Resume(Command? home, Command? away)
        {
            if (Clock <= Duration) Added++;
            pause--;
            if (State == Phase.Stopped) { Linger(); return; }
            if (State == Phase.Throw) Ball.H = 1.95f;
            var taker = Players[Last];
            Direct(ref home, ref away);
            bool ready = State == Phase.KickOff || WalkUp(taker) & WallReady();
            if (State != Phase.KickOff)
            {
                if (Tick % 10 == 0)
                {
                    Think(0);
                    Think(1);
                }
                for (int i = 0; i < 22; i++)
                    if (i != Last) WalkTo(Players[i], .62f);
                Separate();
            }
            // A taker who is held up for ten seconds is put in place.
            if (pause > 0 || !ready && pause > -1200) return;
            if (State is Phase.KickOff or Phase.Throw || Dist(taker.P, takeSpot) > 1) Place(taker);
            State = Phase.Play;
            pause = 0;
            placed = Tick;
            // The taker starts in possession of the dead ball.
            Carrier = Last;
            taker.Decision = Tick + (Shooting ? 110 : 45);
            if (restartKind == Phase.Throw) taker.Holding = true;
        }

        // Brought down, he flies on for a moment, then slides and rolls to a stop on the grass and stays there.
        void Lie(Player p)
        {
            float speed = Len(p.Velocity);
            if (Tick - p.FallTick > 30 && speed > 0) p.Velocity *= Max(0, speed - 8 * Dt) / speed;
            p.Travel();
            p.Cooldown--;
        }

        // Walk or jog to the target of the team plan, then watch the ball.
        void WalkTo(Player p, float hurry)
        {
            if (p.SentOff) return;
            if (p.Slide > 0) { SlideStep(p); return; }
            if (p.Grounded(Tick)) { Lie(p); return; }
            V gap = p.Target - p.P;
            float far = Len(gap);
            p.Move(new Command { Move = far < .25f ? default : Unit(gap) * Math.Clamp(far * .35f, .2f, far > 9 ? 1 : hurry), Jockey = far < 1.5f, Sprint = far > 12 }, Ball.P);
        }

        // The taker goes to where he waits and settles there. Returns whether he is there.
        bool WalkUp(Player p)
        {
            if (p.Slide > 0) { SlideStep(p); return false; }
            if (p.Grounded(Tick)) { Lie(p); return false; }
            V gap = takeSpot - p.P;
            float far = Len(gap);
            if (far > .7f)
            {
                p.Move(new Command { Move = Unit(gap) * Math.Clamp(far * .4f, .3f, 1), Sprint = far > 14 }, Ball.P);
                return false;
            }
            Settle(p);
            return State != Phase.Throw || far < .05f && Len(p.Velocity) < .05f && V.Dot(p.Face, takeFace) > .998f;
        }

        // After the whistle: players slow down and drift towards their places while the ball rolls to a stop.
        void Linger()
        {
            Ball.Step();
            for (int i = 0; i < 22; i++)
            {
                var p = Players[i];
                if (p.SentOff) { p.Velocity *= 1 - 3 * Dt; p.Travel(); p.Advance(Dt); continue; }
                p.Target = Lerp(p.P, new V(p.Keeper ? -Direction(p.Team) * 49 : nextSpot.X * .5f, Slot(p).Y * Direction(p.Team)), .12f);
                WalkTo(p, .24f);
            }
            Separate();
            if (pause > 0) return;
            if (!nextPenalty) { Restart(Phase.FreeKick, nextTeam, nextSpot); return; }
            State = Phase.Penalty;
            penaltyTeam = nextTeam;
            SetPenalty();
        }

        void Rest()
        {
            if (--pause > 0) return;
            Period++;
            Clock = Added = 0;
            Kickoff();
        }

        void EndPeriod()
        {
            Carrier = -1;
            State = Phase.Interval;
            pause = IntervalBreak;
            if (Period % 2 == 0) { Tell(Moment.HalfTime); return; }
            if (!knockout || Teams[0].Goals != Teams[1].Goals)
            {
                State = Phase.Finished;
                Tell(Moment.FullTime);
            }
            else if (Period == 3)
            {
                State = Phase.Shootout;
                penaltyTeam = 0;
                SetPenalty();
            }
        }

        // How the scorer celebrates.
        public enum Rejoice { KneeSlide, Whirl, Listen, Leap, Flip, Sky }
        public Rejoice Party => (Rejoice)((Last * 7 + 3 * Teams[0].Goals + 5 * Teams[1].Goals + Period) % 6);
        // Ticks until he stops to do it, and until the others may come close.
        const int Stunt = 250, Crowded = 440;

        // The scorer runs towards the corner, to those behind the goal or to those along the side, and after two seconds he slides on his knees, jumps, or
        // listens to the stands, before his team-mates close in around him. The others trudge back.
        void Celebrate()
        {
            BallInNet();
            int scorers = 1 - conceding, age = GoalBreak - pause;
            var hero = OwnGoal ? InPlace(scorers, 9) : Players[Last];
            var party = OwnGoal ? Rejoice.Sky : Party;
            float bank = hero.P.Y >= 0 ? 1 : -1;
            V corner = party switch
            {
                Rejoice.Listen => new V(Direction(scorers) * 50.5f, bank * 14),
                Rejoice.Leap => new V(Direction(scorers) * 36, bank * 31.5f),
                _ => new V(Direction(scorers) * 45, bank * 29.5f)
            };
            float apart = party is Rejoice.Whirl or Rejoice.Flip or Rejoice.Leap && age < Crowded ? 2.8f : .9f;
            for (int i = 0; i < 22 && age < GoalBreak; i++)
            {
                var p = Players[i];
                if (p.SentOff) continue;
                if (p.Slide > 0) { SlideStep(p); continue; }
                if (p.Grounded(Tick)) { Lie(p); continue; }
                p.KickKind = Kick.None;
                // On his knees over the wet grass.
                if (p == hero && party == Rejoice.KneeSlide && age > Stunt - 20 && Len(p.Velocity) > .5f)
                {
                    p.Velocity *= 1 - 1.3f * Dt;
                    p.Travel();
                    continue;
                }
                V to = p == hero ? corner
                    : p.Team == scorers ? p.Keeper ? p.P : hero.P + Unit(p.P - hero.P) * apart
                    : new V((Slot(p).X - 18) * Direction(p.Team), Slot(p).Y);
                bool glad = p.Team == scorers;
                V gap = to - p.P;
                float far = Len(gap);
                // He runs around the others, and an opponent leaves the scorer to his team-mates.
                V way = Unit(gap);
                foreach (var o in Players)
                    if (o != p && !o.SentOff && !(glad && o == hero)) way += Unit(p.P - o.P) * ((o == hero ? 3 : 1.5f) * Max(0, 1 - Dist(o.P, p.P) / (o == hero ? 6 : 1.6f)));
                float hurry = p == hero ? far > 1 ? age < 240 ? 1 : party == Rejoice.Sky ? .3f : 0 : 0 : glad ? Math.Clamp((far - .1f) / 2, 0, 1) : Dist(p.P, hero.P) < 5 ? .7f : age < 150 ? 0 : .3f;
                p.Move(new Command { Move = far < .3f && Len(way) < 1.2f ? default : Unit(way) * hurry, Sprint = glad && far > 3 }, hero.P);
            }
            Separate();
            if (--pause <= 0) Kickoff(conceding);
        }

        // The scored ball travels into the back and side netting and drops.
        void BallInNet()
        {
            Ball.Step();
            float sign = Direction(1 - conceding);
            Ball.P.X = sign * Math.Clamp(sign * Ball.P.X, End + R, End + 1.8f - R);
            Ball.P.Y = Math.Clamp(Ball.P.Y, -Post + R, Post - R);
            Ball.H = Min(Ball.H, Bar - R);
            if (sign * Ball.P.X >= End + 1.8f - R) Ball.Velocity.X *= -.14f;
            if (Abs(Ball.P.Y) >= Post - R) Ball.Velocity.Y *= -.18f;
            if (Ball.H >= Bar - R) Ball.Lift *= -.2f;
        }
    }
}
