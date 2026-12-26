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
        // Which kicks of a shootout went in: one bit for each, the first one lowest.
        public uint Converted;
        // Tackles: slides and their ball contact, standing tackles and the balls they won.
        public int Slides, SlidesWon, StandingTackles, StandingWon, Catches, Parries, SlideFouls, TripFouls;
    }

    // What one team is up to, besides its score.
    sealed class TeamState
    {
        public TeamState Copy()
        {
            var copy = (TeamState)MemberwiseClone();
            copy.Waiting = (ValueTuple<int, int>[])Waiting.Clone();
            return copy;
        }
        // Someone is at the controls of this team this tick and steers its selected player. Skipping: has asked to cut the stoppage short.
        public bool Manned, Skipping;
        // The players pressing and covering, and until when the player keeps a selection he made himself.
        public int Chaser, Cover, ManualUntil;
        // Ticks before which no new run or overlap is planned.
        public int NextRun, NextOverlap;
        public int GiveGoFrom = -1, GiveGoUntil;
        // The team-mate called to press, until when, and until when the keeper is called out.
        public int Pressing = -1, PressUntil = -1, CalledOut = -1;
        // What it has been told to do (see Coaching.cs).
        public int Mentality, TrapUntil = -1, HuntUntil = -1;
        public Call Plan;
        public bool Swapped, Joined;
        // The formation it plays now, the changes that wait for the ball to be out of play, how many have been made and who has gone off, by shirt number.
        public Shape Shape;
        public (int Id, int Bench)[] Waiting = [];
        public int Changes;
        public uint Gone;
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
        // Who plays where. A person's team starts with its club's plan, like the computer's.
        readonly (Lineup Home, Lineup Away) lineups;
        public Lineup Lineup(int team) => team == 0 ? lineups.Home : lineups.Away;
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
        TeamState[] sides = { new TeamState(), new TeamState() };
        Command[] orders = new Command[22];
        bool Human(Player p) => sides[p.Team].Manned && p.Id == Selected[p.Team];
        readonly int half;
        readonly bool knockout;
        // CPU difficulty per team: 0 Beginner, 1 Amateur, 2 Professional (baseline), 3 World Class.
        // Decision tempo, reading of the game, execution and keeper reactions change; physical attributes do not.
        public int[] Level = { 2, 2 };
        // How much a level counts for where it acts by degrees: reactions, judgement and daring. The steps are chosen so that each level scores about
        // as much more against the one below it (Lab -- play 2400 240 HIGHER LOWER).
        static readonly float[] Grades = { .3f, 1, 2, 3.6f };
        float Grade(int team) => Grades[Level[team]];
        uint seed;
        public int Tick, Period, Clock, Added, Last, Receiver = -1;
        public int Direction(int team) => (team + Period) % 2 == 0 ? 1 : -1;
        public Ball Ball;
        public Phase State;
        public int Remaining => Duration + Added - Clock;

        int Duration => Period < 2 ? half : half / 3;
        public float Minute => (Period < 2 ? 45 * Period : 90 + 15 * (Period - 2)) + Clock * 45f / half;

        // The side ahead on goals, then on penalties, or -1.
        public int Winner
        {
            get
            {
                int lead = Teams[0].Goals - Teams[1].Goals;
                if (lead == 0) lead = Teams[0].Penalties - Teams[1].Penalties;
                return lead > 0 ? 0 : lead < 0 ? 1 : -1;
            }
        }
        public int ScoringTeam => 1 - conceding;
        public bool Advantage => advantageEnd > Tick;
        public bool OwnGoal => State == Phase.Goal && Last / 11 == conceding;
        public string IntervalTitle => Period switch { 1 => "EXTRA TIME", 2 => "EXTRA TIME BREAK", _ => "HALF TIME" };
        int advantageEnd, advantageTeam;
        V foulSpot;
        Phase restartKind;
        int conceding;
        bool through, setPiece;
        int pause, passer = -1, shooter = -1, offside = 0;
        // The team that had the ball last, and since when.
        int holders, turnover = -10000;
        // For a few seconds after winning the ball a team breaks forward, and after losing it high up a team hunts to win it back.
        bool Breaking(int team) => holders == team && Tick - turnover < (sides[team].Plan switch { Call.Counter => 960, Call.Possession => 240, _ => 600 }) && Ball.P.X * Direction(team) < 25;
        bool Hunting(int team) => holders != team && (InForce(team, Call.Hunt) || sides[team].Plan == Call.Pressure && Ball.P.X * Direction(team) > -10
            || Level[team] > 0 && Tick - turnover < (420 + 60 * Grade(team)) * (sides[team].Plan == Call.Counter ? .5f : 1) && Ball.P.X * Direction(team) > -5);
        // The tick of the latest shot strike and the team that took it (for keepers and statistics).
        int shotTick = -1000;
        public int ShotTick => shotTick;
        // Who gets the goal when his shot goes in off somebody.
        int striker = -1;
        // Nobody may interfere with a keeper letting go of the ball: opponents cannot touch it before this tick.
        int released = -1000;

        float Rand()
        {
            // PCG RXS-M-XS. The scrambling keeps matches of neighbouring seeds from running alike.
            unchecked
            {
                seed = seed * 747796405 + 2891336453;
                uint x = (seed >> (int)(seed >> 28) + 4 ^ seed) * 277803737;
                return ((x >> 22 ^ x) >> 8) / 16777216f;
            }
        }

        // Every physical contact with the ball (boot, head, hands) as it happens: tests and the presentation
        // use it to check and to synchronise contact. Not part of the simulation state.
        public event Action<ContactEvent>? Contacted;
        // Goals, cards and the like, for commentary, sound and pictures. Not part of the simulation state either.
        public event Action<Incident>? Happened;
        void Tell(Moment kind, int player = -1, int other = -1) => Happened?.Invoke(new Incident(Tick, kind, player, other));
        // Ordinary men on both sides, for tests and trials.
        public Match(uint seed = 1, Shape a = 0, Shape b = 0, int halfSeconds = 240, bool knockout = true)
            : this(seed, FootballSim.Lineup.Plain(0, a), FootballSim.Lineup.Plain(1, b), halfSeconds, knockout) { }

        public Match(uint seed, Lineup home, Lineup away, int halfSeconds = 240, bool knockout = true)
        {
            this.seed = seed;
            half = halfSeconds * 120;
            this.knockout = knockout;
            lineups = (home, away);
            for (int i = 0; i < 22; i++)
            {
                var side = Lineup(i / 11);
                Players[i] = new Player { Id = i, Spot = i % 11 };
                Enter(Players[i], side.Players[i % 11], side.Position(i % 11), side.Roles[i % 11]);
            }
            for (int t = 0; t < 2; t++) (sides[t].Plan, sides[t].Shape) = (Lineup(t).Plan, Lineup(t).Shape);

            Kickoff();
        }

        V Slot(Player p)
        {
            var place = Positions.Of(sides[p.Team].Shape)[p.Spot];
            return new V(place.X, place.Y);
        }

        // Formation row: 0 defence, 1 midfield, 2 attack.
        int Row(Player p) => p.Keeper ? -1 : Station(p).X < -7 ? 0 : Station(p).X > 7 ? 2 : 1;

        public void Step(Command? home = null, Command? away = null)
        {
            if (State == Phase.Finished) return;
            Tick++;
            sides[0].Manned = home.HasValue;
            sides[1].Manned = away.HasValue;
            HearSkips(home, away);
            Hear(0, home ?? default);
            Hear(1, away ?? default);
            if (State is Phase.KickOff or Phase.Throw or Phase.GoalKick or Phase.Corner or Phase.FreeKick or Phase.Interval) for (int t = 0; t < 2; t++) Substitute(t);
            if (State is Phase.Shootout or Phase.Penalty) { Penalty(home, away); return; }
            // The clock stops for the interval and while a goal is celebrated and replayed.
            if (State == Phase.Interval) { Rest(); return; }
            if (State == Phase.Goal) { Celebrate(); return; }
            if (Clock >= Duration + Added) { EndPeriod(); return; }
            Clock++;
            if (State != Phase.Play) { Resume(home, away); return; }

            // A restart is over once its taker no longer has the ball.
            if (setPiece && Carrier < 0) setPiece = false;
            Teams[Last / 11].Possession++;
            if (Carrier >= 0 && Carrier / 11 != holders) (holders, turnover) = (Carrier / 11, Tick);
            if (Tick % 10 == 0 || pause == 0) PlanTeams();
            else
                foreach (var p in Players) p.Target += p.Drift;

            Direct(ref home, ref away);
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

        // Both teams think. Between two plans a target that moves steadily moves on, so that nobody runs in jerks.
        void PlanTeams()
        {
            Span<V> before = stackalloc V[22];
            for (int i = 0; i < 22; i++) before[i] = Players[i].Target;
            Think(0);
            Think(1);
            pause = -1;
            for (int i = 0; i < 22; i++)
            {
                var p = Players[i];
                V step = p.Target == before[i] ? default : p.Target - p.Planned;
                // A new idea is a jump, not movement.
                p.Drift = (step - p.Shift).LengthSquared() < .04f ? step / 10 : default;
                p.Shift = step;
                p.Planned = p.Target;
            }
        }

        void Switch(int team, Command? input)
        {
            if (input?.Action == Act.Support && Carrier >= 0 && Carrier == Selected[team]) ComeShort(Players[Carrier]);
            if (input?.Action != Act.Switch) return;
            // In possession the switch button calls a team-mate's run instead of changing player.
            V look = input.Value.Look;
            if (RunsUp && team == Last / 11) return;
            if (Carrier >= 0 && Carrier == Selected[team] && Players[Carrier].Team == team)
            {
                CallRun(team);
                return;
            }
            Selected[team] = look == default ? NextSwitch(team) : SwitchTowards(team, look);
            sides[team].ManualUntil = Tick + 240;
        }

        // The order a player follows this tick: the controller's for the selected player, otherwise the CPU's.
        Command Order(Player p, Command? input, bool human)
        {
            var order = input ?? Bot(p);
            if (order.Action is Act.Switch or Act.Support) order.Action = Act.None;
            if (human) order = Defend(p, order);
            else if (p.Id == sides[p.Team].Pressing && Tick <= sides[p.Team].PressUntil) order = Close(p, order);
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
            // The wall belongs to the team plan until the free kick has been struck.
            bool human = Human(p) && !(Shooting && p.Team != Last / 11) && !(Overdue && p.Id == Carrier);
            var order = orders[p.Id] = Order(p, human ? (p.Team == 0 ? home : away) : null, human);

            if (human && order.Action == Act.Slide) GetUp(p);
            if (p.Slide > 0) { SlideStep(p); return; }
            if (p.Grounded(Tick)) { Lie(p); return; }
            if (p.Kicking(Tick)) { KickMotion(p, order); return; }
            if (p.KickKind != Kick.None && Tick > p.KickStrike) p.KickKind = Kick.None;
            if (p.Tricking(Tick)) { TrickMotion(p); return; }
            if (order.Trick == Trick.Knock) KnockOn(p, order.Look);
            else if (order.Trick != Trick.None && StartTrick(p, order)) return;
            if (p.Holding && p.Id == Carrier) { HoldStep(p, order, human); return; }
            if (RunsUp && p.Id == Carrier) { TakeSetPiece(p, order, human); return; }
            if (p.Keeper && p.Cooldown <= 0) KeeperReact(p);
            if (p.Slide > 0) { SlideStep(p); return; }

            if (order.Action is >= Act.Pass and <= Act.Shoot)
                RequestKick(p, order, human);
            else if (order.Action is Act.Tackle or Act.Slide && !p.Keeper && Carrier != p.Id)
                StartTackle(p, order, human);
            if (p.Slide > 0 || p.Kicking(Tick)) return;

            // At a kick-off he waits over the ball.
            if (setPiece && p.Id == Carrier) { order.Move = default; order.Sprint = false; }
            if (p.LungeTick > Tick) (order.Move, order.Sprint, order.Jockey) = (Unit(Ball.P + Ball.Velocity * .08f - p.P), true, false);
            else if (p.LungeTick > Tick - 14 && p.LungeTick > 0) order.Move *= .3f;
            if (p.Id == Carrier && !p.Holding && !setPiece) order.Move = FollowBall(p, order.Move);
            if (human && Receiver == p.Id && Carrier < 0) order = Meet(p, order);
            if (order.Pull && !setPiece) Grab(p);
            p.Move(order, Ball.P, p.Id == Carrier);
            if (order.Jockey && p.Id == Carrier && !setPiece) TurnAway(p, order.Move);
            StandOff(p);
            if (p.Rushing) Teams[p.Team].RushTicks++;
        }

        // The man a pass is meant for runs to meet it by himself. Whoever plays goes on holding the stick, and until the ball is there that says where to
        // take it next, not where to run: it only bends his way a little. Without help it moves him as always.
        Command Meet(Player p, Command order)
        {
            if (order.Assist == Assist.Manual && order.Move != default) return order;
            var run = Bot(p);
            if (order.Assist == Assist.Assisted && Ball.H > 1.5f && run.Action == Act.None) run = Go(p, Under(p) - p.P, default, true, 16);
            V way = Unit(run.Move), aside = order.Move - way * V.Dot(order.Move, way);
            order.Move = Limit(run.Move + aside * (order.Assist == Assist.Assisted ? .2f : .45f), 1);
            order.Sprint = run.Sprint || order.Sprint && through;
            order.Jockey = false;
            return order;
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
            else if (c.Kicking(Tick) && !RunsUp) GuideBall(c);
            else if (c.Tricking(Tick)) TrickBall(c);
            else if (setPiece) { Ball.Top = 0; Ball.Velocity = default; Ball.Lift = 0; Ball.H = R; }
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
                {
                    if (shooter >= 0) Tell(Moment.Miss, shooter);
                    // From the corner of the six-yard box on the side where it went out.
                    Restart(Phase.GoalKick, 1 - attacking, new V(47 * end, Ball.P.Y > 0 ? 5 : -5));
                }
                else
                    // Inside the quarter circle.
                    Restart(Phase.Corner, attacking, new V((End - .45f) * end, Ball.P.Y > 0 ? Side - .45f : .45f - Side));
            }
            else if (Abs(Ball.P.Y) > Side + R)
                Restart(Phase.Throw, 1 - Last / 11, new V(Ball.P.X, side * 34));
        }

        void Score(int team)
        {
            Teams[team].Goals++;
            conceding = 1 - team;
            if (striker >= 0 && striker / 11 == team && Players[Last].Contact is Touch.Save or Touch.Block) Last = striker;
            State = Phase.Goal;
            pause = GoalBreak;
            Tell(Moment.Goal, Last);
        }

        public static bool InBox(V spot, int attack) => spot.X * attack >= 36 && Abs(spot.Y) <= 20.16f;
        bool Hands(Player p) => p.Keeper && p.P.X * Direction(p.Team) < -36 && Abs(p.P.Y) < 20.16f;

    }

    public enum Moment : byte { KickOff, Goal, Save, Miss, Foul, Yellow, Red, Penalty, Offside, Corner, HalfTime, FullTime, Change }

    // Something worth telling the audience: who did it and, for a foul, who suffered it. A change: who came on, and the number that went off.
    public readonly record struct Incident(int Tick, Moment Kind, int Player, int Other);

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
