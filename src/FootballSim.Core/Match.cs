using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    public sealed class Stats
    {
        public Stats Copy() => (Stats)MemberwiseClone();
        public int Goals, Attempts, Completed, Shots, Saves, Possession, Penalties, Kicks, RushTicks, Blocks, Fouls, Tackles, Dives;
        public float Xg;
        // Shot locations and technique.
        public int ShotsInBox, ShotsOnTarget, LongShots, Headers, Volleys;
        public float ShotDistance;
        // Build-up.
        public int Crosses, Throughs, OneTouch, GiveAndGo, Runs, Interceptions, Whiffs, Dribbles, FirstTouches, Misses, Dispossessed;
        // Tackles: slides and their ball contact, standing tackles and the balls they won.
        public int Slides, SlidesWon, StandingTackles, StandingWon, Catches, Parries, SlideFouls, TripFouls;
    }

    public sealed partial class Match
    {
        public Player[] Players = new Player[22];
        public Stats[] Teams =
        {
            new Stats(),
            new Stats()
        };
        public int[] Selected =
        {
            9,
            20
        };
        readonly Shape homeShape, awayShape;
        // The player a switch press takes over: the outfield team-mate closest to where the ball will be, with a bonus for
        // being goal-side of it when defending. Deterministic, never the current player or the keeper.
        public int NextSwitch(int team)
        {
            var ahead = Ball.P + Ball.Velocity * .6f;
            int own = -Direction(team), best = -1;
            float bestScore = float.MaxValue;
            for (int i = 0; i < 22; i++)
            {
                var q = Players[i];
                if (q.SentOff || q.Team != team || q.Keeper || q.Id == Selected[team]) continue;
                float score = Dist(q.P, ahead);
                if (Last / 11 != team && (q.P.X - ahead.X) * own > 0) score -= 3;
                if (score < bestScore) { bestScore = score; best = q.Id; }
            }
            return best >= 0 ? best : Selected[team];
        }
        Command[] orders = new Command[22];
        // Whether each team has a human at the controls this tick, who then steers the selected player.
        bool[] manned = new bool[2];
        bool Human(Player p) => manned[p.Team] && p.Id == Selected[p.Team];
        readonly int half;
        readonly bool knockout;
        // CPU difficulty per team: 0 Beginner, 1 Amateur, 2 Professional (baseline), 3 World Class.
        // Decision tempo, reading of the game, execution and keeper reactions change; physical attributes do not.
        public int[] Level = { 2, 2 };
        uint seed;
        public int Tick, Period, Clock, Added, Last, Receiver = -1;
        public int Direction(int team) => (team + Period) % 2 == 0 ? 1 : -1;
        public Ball Ball;
        public Phase State;
        public int Remaining => Duration + Added - Clock;

        int Duration => Period < 2 ? half : half / 3;
        public float Minute => (Period < 2 ? 45 * Period : 90 + 15 * (Period - 2)) + Clock * 45f / half;

        public int ScoringTeam => 1 - conceding;
        public bool Advantage => advantageEnd > Tick;
        public bool OwnGoal => State == Phase.Goal && Last / 11 == conceding;
        public string IntervalTitle => Period switch { 1 => "EXTRA TIME", 2 => "EXTRA TIME BREAK", _ => "HALF TIME" };
        // Replays show the build-up: ten seconds of history at 60 samples per second, played back at 0.6x.
        public const int ReplaySamples = 1200, ReplayLength = 2000;
        public const float ReplayRate = (float)ReplaySamples / ReplayLength;
        int manualHome, manualAway, advantageEnd, advantageTeam;
        V foulSpot;
        Phase restartKind;
        int conceding;
        bool through, setPiece;
        int pause, passer = -1, shooter = -1, offside = 0, penaltyTeam, flight;
        public int PenaltyTeam => penaltyTeam;
        // The tick of the latest shot strike and the team that took it (for keepers and statistics).
        int shotTick = -1000;

        float Rand()
        {
            seed = unchecked(seed * 1664525 + 1013904223);
            return (seed >> 8) / 16777216f;
        }

        // Short matches compress a game's events into minutes, as arcade football does; a regulation-length match
        // plays at a patient, real-football tempo: longer on the ball, fewer speculative shots.
        public bool Quick => half <= 120 * 300;

        // Every physical contact with the ball (boot, head, hands) as it happens: tests and the presentation
        // use it to check and to synchronise contact. Not part of the simulation state.
        public event Action<ContactEvent>? Contacted;
        public Match(uint seed = 1, Shape a = 0, Shape b = 0, int halfSeconds = 2700, bool knockout = true)
        {
            this.seed = seed;
            half = halfSeconds * 120;
            this.knockout = knockout;
            homeShape = a;
            awayShape = b;
            for (int i = 0; i < 22; i++)
            {
                Players[i] = new Player
                {
                    Id = i,
                    Pace = 7.2f + Rand(),
                    Skill = .79f + .19f * Rand()
                };
                float foot = Rand();
                Players[i].Foot = foot < .24f ? 0 : 1;
                Players[i].WeakFoot = foot > .94f ? .9f : .35f + .3f * Rand();
            }

            Kickoff();
        }

        V Slot(Player p)
        {
            int i = p.Id % 11;
            if (i == 0)
                return new V(-50, 0);
            Shape s = p.Team == 0 ? homeShape : awayShape;
            int back = s == Shape.ThreeFiveTwo ? 3 : 4, mid = s == Shape.FourThreeThree ? 3 : s == Shape.FourFourTwo ? 4 : 5;
            int row = i <= back ? 0 : i <= back + mid ? 1 : 2;
            int count = row == 0 ? back : row == 1 ? mid : 10 - back - mid;
            int col = i - 1 - (row == 0 ? 0 : row == 1 ? back : back + mid);
            return new V((row - 1) * 14, (col - (count - 1) * .5f) * Min(19, 54f / count));
        }

        // Formation row: 0 defence, 1 midfield, 2 attack.
        int Row(Player p) => p.Keeper ? -1 : Slot(p).X < -1 ? 0 : Slot(p).X > 1 ? 2 : 1;

        public void Step(Command? home = null, Command? away = null)
        {
            if (State == Phase.Finished) return;
            Tick++;
            manned[0] = home.HasValue;
            manned[1] = away.HasValue;
            if (State is Phase.Shootout or Phase.Penalty) { Penalty(home, away); return; }
            if (State == Phase.Interval) { Rest(); return; }
            if (Clock >= Duration + Added) { EndPeriod(); return; }
            Clock++;
            if (State != Phase.Play && !Resume()) return;

            // A restart is over once its taker no longer has the ball.
            if (setPiece && Carrier < 0) setPiece = false;
            Teams[Last / 11].Possession++;
            if (Tick % 10 == 0 || pause == 0)
            {
                Think(0);
                Think(1);
                pause = -1;
            }

            Switch(0, home);
            Switch(1, away);
            for (int i = 0; i < 22; i++)
                if (!Players[i].SentOff) Play(Players[i], home, away);

            Separate();
            if (advantageEnd > 0 && Tick < advantageEnd && Last / 11 != advantageTeam)
            {
                Restart(Phase.FreeKick, advantageTeam, foulSpot);
                return;
            }
            if (Foul() || !ResolveTouches()) return;
            MoveBall();
            if (State == Phase.Play) CheckLines();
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
            pause = 360;
            if (Period % 2 == 0) return;
            if (!knockout || Teams[0].Goals != Teams[1].Goals)
                State = Phase.Finished;
            else if (Period == 3)
            {
                State = Phase.Shootout;
                penaltyTeam = 0;
                SetPenalty();
            }
        }

        // The dead-ball time before a restart. Returns whether play resumes this tick.
        bool Resume()
        {
            if (Clock <= Duration) Added++;
            if (State == Phase.Goal)
            {
                Celebrate();
                if (--pause <= 0) Kickoff(conceding);
                return false;
            }
            if (State == Phase.Throw) Ball.H = 1.95f;
            if (--pause > 0) return false;
            State = Phase.Play;
            // The taker starts in possession of the dead ball.
            Carrier = Last;
            if (restartKind == Phase.Throw) Players[Last].Holding = true;
            return true;
        }

        void Celebrate()
        {
            // Let the scored ball travel into the back and side netting before the restart.
            Ball.Step();
            float sign = Direction(1 - conceding);
            Ball.P.X = sign * Math.Clamp(sign * Ball.P.X, End + R, End + 1.8f - R);
            Ball.P.Y = Math.Clamp(Ball.P.Y, -Post + R, Post - R);
            Ball.H = Min(Ball.H, Bar - R);
            if (sign * Ball.P.X >= End + 1.8f - R) Ball.Velocity.X *= -.14f;
            if (Abs(Ball.P.Y) >= Post - R) Ball.Velocity.Y *= -.18f;
            if (Ball.H >= Bar - R) Ball.Lift *= -.2f;
            // Players slow to a stop and celebrate or trudge back.
            for (int i = 0; i < 22; i++)
            {
                var p = Players[i];
                p.Velocity *= 1 - 2 * Dt;
                p.P += p.Velocity * Dt;
                p.Advance(Dt);
            }
        }

        void Switch(int team, Command? input)
        {
            if (input?.Action != Act.Switch) return;
            // In possession the switch button calls a team-mate's run instead of changing player.
            V look = input.Value.Look;
            if (Carrier >= 0 && Carrier == Selected[team] && Players[Carrier].Team == team)
            {
                CallRun(team);
                return;
            }
            Selected[team] = look == default ? NextSwitch(team) : SwitchTowards(team, look);
            if (team == 0) manualHome = Tick + 240; else manualAway = Tick + 240;
        }

        // The order a player follows this tick: the controller's for the selected player, otherwise the CPU's.
        Command Order(Player p, Command? input, bool human)
        {
            var order = input ?? Bot(p);
            if (input.HasValue && Receiver == p.Id && order.Move == default && order.Action == Act.None)
                order.Move = Bot(p).Move;
            if (order.Action == Act.Switch) order.Action = Act.None;
            if (human) order = Defend(p, order);
            else if (p.Id == pressing[p.Team] && Tick <= pressUntil[p.Team]) order = Close(p, order);
            if (!human && p.FooledUntil > Tick) order = new Command { Move = p.FooledMove };
            // A pass pressed before the ball arrives stays pending for a one-touch strike.
            if (human && order.Action == Act.None && p.IntentUntil >= Tick)
            {
                order.Action = p.Intent.Action;
                order.Power = p.Intent.Power;
                order.Assist = p.Intent.Assist;
                if (order.Move == default) order.Move = p.Intent.Move;
            }
            return order;
        }

        // One player's tick: carry on with a slide, strike or hold, start a new action, or run.
        void Play(Player p, Command? home, Command? away)
        {
            bool human = Human(p);
            var order = orders[p.Id] = Order(p, human ? (p.Team == 0 ? home : away) : null, human);

            if (p.Slide > 0) { SlideStep(p); return; }
            if (p.Kicking(Tick)) { KickMotion(p, order); return; }
            if (p.KickKind != Kick.None && Tick > p.KickStrike) p.KickKind = Kick.None;
            if (p.Tricking(Tick)) { TrickMotion(p); return; }
            if (order.Trick != Trick.None && StartTrick(p, order)) return;
            if (p.Holding && p.Id == Carrier) { HoldStep(p, order, human); return; }
            if (p.Keeper && p.Cooldown <= 0) KeeperReact(p);
            if (p.Slide > 0) { SlideStep(p); return; }

            if (order.Action is >= Act.Pass and <= Act.Shoot)
                RequestKick(p, order, human);
            else if (order.Action is Act.Tackle or Act.Slide && !p.Keeper && Carrier != p.Id)
                StartTackle(p, order);
            if (p.Slide > 0 || p.Kicking(Tick)) return;

            // A set-piece taker waits over the dead ball until he strikes it.
            if (setPiece && p.Id == Carrier) { order.Move = default; order.Sprint = false; }
            if (p.LungeTick > Tick - 14 && p.LungeTick > 0) order.Move *= .3f;
            if (p.Id == Carrier && !p.Holding && !setPiece) order.Move = FollowBall(p, order.Move);
            p.Move(order, Ball.P, p.Id == Carrier);
            if (p.Rushing) Teams[p.Team].RushTicks++;
        }

        // A carrier whose ball has run ahead goes after it rather than leaving it to roll loose.
        V FollowBall(Player p, V move)
        {
            V toBall = Ball.P + Ball.Velocity * .15f - p.P;
            float gap = Len(toBall);
            if (gap <= .85f) return move;
            float w = Math.Clamp((gap - .85f) / .5f, 0, 1);
            float len = Max(Len(move), .8f);
            return Unit(move * (1 - w) + Unit(toBall) * w * len) * len;
        }

        // Timed events that fall on this tick: boot-ball contact and standing-tackle lunges.
        // Returns whether play goes on.
        bool ResolveTouches()
        {
            for (int i = 0; i < 22; i++)
            {
                var p = Players[i];
                if (p.SentOff) continue;
                if (p.KickKind != Kick.None && p.KickStrike == Tick) Strike(p);
                if (State != Phase.Play) return false;
                if (p.LungeTick > 0 && p.LungeTick + Lunge == Tick) ResolveLunge(p);
                if (State != Phase.Play) return false;
            }
            return true;
        }

        void MoveBall()
        {
            if (Carrier < 0)
            {
                Ball.Step();
                Loose();
                return;
            }
            var c = Players[Carrier];
            if (c.Holding) HoldBall(c);
            else if (c.Kicking(Tick)) GuideBall(c);
            else if (c.Tricking(Tick)) TrickBall(c);
            else if (setPiece) { Ball.Velocity = default; Ball.Lift = 0; Ball.H = R; }
            else Dribble(c, orders[c.Id]);
        }

        // Goals, goal kicks, corners and throw-ins.
        void CheckLines()
        {
            // A ball held in a keeper's hands or a thrower's hands is never out of play.
            if (Carrier >= 0 && Players[Carrier].Holding)
            {
                var h = Players[Carrier];
                if (h.Keeper) h.P.X = Math.Clamp(h.P.X, -End + .5f, End - .5f);
                HoldBall(h);
                return;
            }
            float end = Sign(Ball.P.X), side = Sign(Ball.P.Y);
            if (Abs(Ball.P.X) > End + R)
            {
                int attacking = Direction(0) == end ? 0 : 1;
                if (Ball.InMouth)
                {
                    Carrier = -1;
                    Score(attacking);
                }
                else if (Last / 11 == attacking)
                    Restart(Phase.GoalKick, 1 - attacking, new V(47 * end, 0));
                else
                    Restart(Phase.Corner, attacking, new V(End * end, Ball.P.Y > 0 ? 34 : -34));
            }
            else if (Abs(Ball.P.Y) > Side + R)
                Restart(Phase.Throw, 1 - Last / 11, new V(Ball.P.X, side * 34));
        }

        void Score(int team)
        {
            Teams[team].Goals++;
            conceding = 1 - team;
            State = Phase.Goal;
            pause = 240;
        }

        public static bool InBox(V spot, int attack) => spot.X * attack >= 36 && Abs(spot.Y) <= 20.16f;
        bool Hands(Player p) => p.Keeper && p.P.X * Direction(p.Team) < -36 && Abs(p.P.Y) < 20.16f;

    }

    public readonly struct ContactEvent
    {
        public readonly int Tick, Player, Foot;
        public readonly Kick Kind;
        public readonly bool Save;
        public readonly V Point, Ball, Face, Direction;
        public readonly float PointHeight, BallHeight;
        public ContactEvent(int tick, int player, Kick kind, bool save, V point, float pointHeight, V ball, float ballHeight, V face, V direction, int foot)
        {
            Tick = tick; Player = player; Kind = kind; Save = save; Point = point; PointHeight = pointHeight;
            Ball = ball; BallHeight = ballHeight; Face = face; Direction = direction; Foot = foot;
        }
        public float Gap => DetMath.Sqrt(V.DistanceSquared(Point, Ball) + (PointHeight - BallHeight) * (PointHeight - BallHeight));
    }
}
