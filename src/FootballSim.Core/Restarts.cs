using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // Everything between the whistle and the next kick: kick-offs, dead balls, set-piece positions, celebrations and
    // intervals. Stoppages last a fixed number of ticks in the match itself, so two machines playing the same match stay
    // in step whatever they show meanwhile. The presentation fills them with close-ups and replays.
    public sealed partial class Match
    {
        // A goal: the celebration, then the time for its replays.
        public const int Celebration = 420, GoalBreak = Celebration + 1260;
        const int IntervalBreak = 1080, SkippedBreak = 32;
        // Ticks left of the current stoppage.
        public int Break => State is Phase.Play or Phase.Finished ? 0 : Math.Max(0, pause);
        // The ball is dead, or placed and not yet struck.
        bool Dead => State != Phase.Play || setPiece;
        // Play may start: the taker stands over the ball.
        public bool Placed => State == Phase.Play && setPiece;
        // Who has asked to cut the present stoppage short.
        bool skipHome, skipAway;
        // Where the taker stands and which way he faces before the kick.
        V takeSpot, takeFace;
        // What follows a stopped foul.
        V nextSpot;
        int nextTeam;
        bool nextPenalty;

        void HearSkips(Command? home, Command? away)
        {
            if (State == Phase.Play) { skipHome = skipAway = false; return; }
            skipHome |= home?.Skip ?? true;
            skipAway |= away?.Skip ?? true;
            if (!manned[0] && !manned[1] || !skipHome || !skipAway) return;
            skipHome = skipAway = false;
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
            p.RunUntil = p.IntentUntil = p.FooledUntil = -1;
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
            Carrier = Receiver = passer = shooter = -1;
            if (penalty) Tell(Moment.Penalty, team * 11 + 9);
        }

        void Restart(Phase state, int team, V spot)
        {
            Carrier = Receiver = passer = shooter = -1;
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
            takeFace = Unit(new V(Direction(team), -spot.Y * .1f));
            if (state == Phase.Corner) takeFace = Unit(new V(Direction(team) * 44, 0) - spot);
            if (state == Phase.Throw) takeFace = Unit(new V(Direction(team) * .6f, -Sign(spot.Y)));
            // The taker stands so the ball sits at the boot's contact point for a right- or left-footed strike.
            takeSpot = state == Phase.Throw ? spot - takeFace * .25f : spot - ContactPoint(default, takeFace, taker.Foot, Kick.Pass);
            taker.Cooldown = 0;
            setPiece = true;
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
                float d = state == Phase.KickOff ? Math.Abs(i % 11 - 9) : V.DistanceSquared(p.P, spot) + (p.Grounded(Tick) ? 400 : 0);
                // A free kick within range goes to the best striker of the ball among those near it.
                if (state == Phase.FreeKick && InRange(team, spot)) d = 900 + d * .3f - 1800 * p.Skill;
                if (d < near) { near = d; id = i; }
            }
            return id;
        }

        bool InRange(int team, V spot) => Dist(spot, new V(Direction(team) * End, 0)) < 30 && Abs(spot.Y) < 20;

        void Place(Player taker)
        {
            taker.P = takeSpot;
            taker.Face = takeFace;
            taker.Velocity = default;
        }

        // The time before a restart: everyone walks or jogs to his place. Returns whether play resumes this tick.
        bool Resume()
        {
            if (Clock <= Duration) Added++;
            pause--;
            if (State == Phase.Stopped) { Linger(); return false; }
            if (State == Phase.Throw) Ball.H = 1.95f;
            var taker = Players[Last];
            bool ready = State == Phase.KickOff || Approach(taker);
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
            if (pause > 0 || !ready && pause > -1200) return false;
            Place(taker);
            State = Phase.Play;
            pause = 0;
            // The taker starts in possession of the dead ball.
            Carrier = Last;
            taker.Decision = Tick + (InRange(taker.Team, Ball.P) && restartKind == Phase.FreeKick ? 110 : 45);
            if (restartKind == Phase.Throw) taker.Holding = true;
            return true;
        }

        // Down on the grass: slide to a halt and stay there.
        void Lie(Player p)
        {
            p.Velocity *= 1 - 5 * Dt;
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
            p.Move(new Command { Move = far < .25f ? default : Unit(gap) * Math.Clamp(far * .35f, .2f, far > 9 ? 1 : hurry), Jockey = far < 1.5f }, Ball.P);
        }

        // The taker runs up to the ball and settles into the exact spot. Returns whether he is there.
        bool Approach(Player p)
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
            p.Velocity = Limit(gap * 3, 1.2f);
            p.Travel();
            p.Advance(Dt);
            float angle = Atan2(Cross2(p.Face, takeFace), V.Dot(p.Face, takeFace));
            p.Face = Unit(Rotate(p.Face, Math.Clamp(angle, -5 * Dt, 5 * Dt)));
            return far < .05f && Abs(angle) < .05f;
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

        // The scorer runs to the corner with his team-mates after him; the others trudge back.
        void Celebrate()
        {
            BallInNet();
            int scorers = 1 - conceding, age = GoalBreak - pause;
            var hero = Players[OwnGoal ? scorers * 11 + 9 : Last];
            V corner = new V(Direction(scorers) * 45, hero.P.Y >= 0 ? 29.5f : -29.5f);
            for (int i = 0; i < 22 && age < GoalBreak; i++)
            {
                var p = Players[i];
                if (p.SentOff) continue;
                if (p.Slide > 0) { SlideStep(p); continue; }
                if (p.Grounded(Tick)) { Lie(p); continue; }
                p.KickKind = Kick.None;
                V to = p == hero ? corner
                    : p.Team == scorers ? p.Keeper ? p.P : hero.P + Rotate(new V(1.15f, 0), p.Id * 1.9f)
                    : new V((Slot(p).X - 18) * Direction(p.Team), Slot(p).Y);
                V gap = to - p.P;
                float far = Len(gap);
                bool glad = p.Team == scorers;
                float hurry = p == hero ? age < 300 ? 1 : 0 : glad ? far < .8f ? 0 : 1 : age < 150 ? 0 : .3f;
                p.Move(new Command { Move = far < .3f ? default : Unit(gap) * hurry, Sprint = glad && far > 3 }, hero.P);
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

        // Places in metres from the goal line and across, on the side of the corner, for the ten outfield players from the
        // foremost back. The first list attacks the box, the second defends it.
        static readonly V[] CornerRuns =
            { new V(5, 3), new V(6, -4.2f), new V(7.5f, .4f), new V(11, -1.6f), new V(9.5f, -8), new V(18, 3), new V(9, 5.5f), new V(8.5f, -2.6f), new V(49, -8), new V(47, 9) };
        static readonly V[] CornerGuards =
            { new V(46, 3), new V(17, 1), new V(12, 8), new V(10, -5.5f), new V(10, 3), new V(10.5f, -1), new V(5, -3.4f), new V(5, 0), new V(5, 3.2f), new V(1.6f, 3.6f) };

        // Set-piece places. Returns false when the ordinary shape applies.
        bool SetPlace(Player p, bool attack, out V place)
        {
            place = default;
            if (p.Keeper || p.Id == Last) return false;
            int role = 10 - p.Id % 11, dir = Direction(p.Team);
            float side = Sign(Ball.P.Y);
            if (restartKind == Phase.Corner)
            {
                V spot = (attack ? CornerRuns : CornerGuards)[role];
                // The attackers wait a few metres out and attack their spots as the ball is struck.
                float wait = attack && role != 5 && spot.X < 20 && !Players[Last].Kicking(Tick) ? 4.5f : 0;
                place = new V((attack ? dir : -dir) * (End - spot.X - wait), side * spot.Y);
                return true;
            }
            if (restartKind != Phase.FreeKick || !InRange(attack ? p.Team : 1 - p.Team, Ball.P)) return false;
            float goal = (attack ? dir : -dir) * End;
            V to = new V(goal, 0) - Ball.P;
            if (!attack)
            {
                int wall = Len(to) < 23 ? 4 : 3;
                if (role < 1 || role > wall) return false;
                // The wall covers the near post, shoulder to shoulder at ten yards.
                V line = Unit(new V(goal, side * Post * .55f) - Ball.P);
                place = Ball.P + line * 9.15f + Left(line) * ((role - 1 - (wall - 1) * .5f) * .56f);
                return true;
            }
            if (role > 3) return false;
            place = new V(goal - dir * 13.5f, side * (role - 1.5f) * -5);
            return true;
        }

        // Opponents stay ten yards from a placed ball, two metres at a throw-in.
        V KeepOff(V target)
        {
            float room = restartKind == Phase.Throw ? 2.5f : 9.15f;
            V gap = target - Ball.P;
            if (gap.LengthSquared() >= room * room) return target;
            V goal = new V(-Direction(Last / 11) * End, 0);
            return Ball.P + (gap.LengthSquared() < .04f ? -Unit(goal - Ball.P) : Unit(gap)) * room;
        }
    }
}
