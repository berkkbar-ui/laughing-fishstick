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
        int[] chaser = new int[2], cover = new int[2];
        // The player a Switch press would take control of.
        // Best outfield team-mate to take over: closest to where the ball will be, with a bonus for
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

        public void Step(Command? home = null, Command? away = null)
        {
            if (State == Phase.Finished)
                return;
            Tick++;
            manned[0] = home.HasValue;
            manned[1] = away.HasValue;
            if (State is Phase.Shootout or Phase.Penalty)
            {
                Penalty(home, away);
                return;
            }

            if (State == Phase.Interval)
            {
                if (--pause <= 0)
                {
                    Period++;
                    Clock = Added = 0;
                    Kickoff();
                }

                return;
            }

            if (Clock >= Duration + Added)
            {
                Carrier = -1;
                State = Phase.Interval;
                pause = 360;
                if (Period % 2 == 1)
                {
                    if (!knockout || Teams[0].Goals != Teams[1].Goals)
                        State = Phase.Finished;
                    else if (Period == 3)
                    {
                        State = Phase.Shootout; penaltyTeam = 0;
                        SetPenalty();
                    }
                }

                return;
            }

            Clock++;
            if (State != Phase.Play)
            {
                if (Clock <= Duration)
                    Added++;
                if (State == Phase.Goal)
                {
                    // Let the scored ball travel into the back and side netting before the restart.
                    Ball.Step();
                    float sign = Direction(1 - conceding);
                    Ball.P.X = sign * Math.Clamp(sign * Ball.P.X, End + R, End + 1.8f - R);
                    Ball.P.Y = Math.Clamp(Ball.P.Y, -Post + R, Post - R);
                    Ball.H = Min(Ball.H, Bar - R);
                    if (sign * Ball.P.X >= End + 1.8f - R)
                        Ball.Velocity.X *= -.14f;
                    if (Abs(Ball.P.Y) >= Post - R)
                        Ball.Velocity.Y *= -.18f;
                    if (Ball.H >= Bar - R)
                        Ball.Lift *= -.2f;
                    // Players slow to a stop and celebrate or trudge back.
                    for (int i = 0; i < 22; i++) { var p = Players[i]; p.Velocity *= 1 - 2 * Dt; p.P += p.Velocity * Dt; p.Advance(Dt); }
                    if (--pause <= 0)
                        Kickoff(conceding);
                    return;
                }

                if (State == Phase.Throw) Ball.H = 1.95f;
                if (--pause > 0)
                    return;
                State = Phase.Play;
                // The taker starts in possession of the dead ball.
                Carrier = Last;
                if (restartKind == Phase.Throw) { Players[Last].Holding = true; }
            }

            // A restart is over once its taker no longer has the ball.
            if (setPiece && Carrier < 0) setPiece = false;
            Teams[Last / 11].Possession++;
            if (Tick % 10 == 0 || pause == 0)
            {
                Think(0);
                Think(1);
                pause = -1;
            }

            for (int t = 0; t < 2; t++)
            {
                Command? input = t == 0 ? home : away;
                if (input?.Action == Act.Switch)
                {
                    // In possession the switch button calls a team-mate's run instead of changing player.
                    if (Carrier >= 0 && Carrier == Selected[t] && Players[Carrier].Team == t)
                        CallRun(t);
                    else
                    {
                        Selected[t] = NextSwitch(t);
                        if (t == 0) manualHome = Tick + 240; else manualAway = Tick + 240;
                    }
                }
            }

            for (int n = 0; n < 22; n++)
            {
                var p = Players[n];
                if (p.SentOff) continue;
                bool human = Human(p);
                var input = human ? (p.Team == 0 ? home : away) : null;
                var order = input ?? Bot(p);
                if (input.HasValue && Receiver == p.Id && order.Move == default && order.Action == Act.None)
                    order.Move = Bot(p).Move;
                if (order.Action == Act.Switch) order.Action = Act.None;
                // A pass pressed before the ball arrives stays pending for a one-touch strike.
                if (human && order.Action == Act.None && p.IntentUntil >= Tick)
                {
                    order.Action = p.Intent.Action; order.Power = p.Intent.Power; order.Assist = p.Intent.Assist;
                    if (order.Move == default) order.Move = p.Intent.Move;
                }
                orders[p.Id] = order;

                if (p.Slide > 0) { SlideStep(p); continue; }
                if (p.Kicking(Tick)) { KickMotion(p, order); continue; }
                if (p.KickKind != Kick.None && Tick > p.KickStrike) p.KickKind = Kick.None;
                if (p.Holding && p.Id == Carrier) { HoldStep(p, order, human); continue; }
                if (p.Keeper && p.Slide == 0 && p.Cooldown <= 0) KeeperReact(p);
                if (p.Slide > 0) { SlideStep(p); continue; }

                if (order.Action is >= Act.Pass and <= Act.Shoot)
                    RequestKick(p, order, human);
                else if (order.Action == Act.Tackle && !p.Keeper && Carrier != p.Id)
                    StartTackle(p, order);
                if (p.Slide > 0 || p.Kicking(Tick)) continue;

                // A set-piece taker waits over the dead ball until he strikes it.
                if (setPiece && p.Id == Carrier) { order.Move = default; order.Sprint = false; }
                if (p.LungeTick > Tick - 14 && p.LungeTick > 0) order.Move *= .3f;
                if (p.Id == Carrier && !p.Holding && !setPiece)
                {
                    // A carrier whose ball has run ahead goes after it rather than leaving it to roll loose.
                    V toBall = Ball.P + Ball.Velocity * .15f - p.P;
                    float gap = Len(toBall);
                    if (gap > .85f)
                    {
                        float w = Math.Clamp((gap - .85f) / .5f, 0, 1);
                        float len = Max(Len(order.Move), .8f);
                        order.Move = Unit(order.Move * (1 - w) + Unit(toBall) * w * len) * len;
                    }
                }
                p.Move(order, Ball.P, p.Id == Carrier);
                if (p.Rushing)
                    Teams[p.Team].RushTicks++;
            }

            Separate();
            if (advantageEnd > 0 && Tick < advantageEnd && Last / 11 != advantageTeam)
            {
                Restart(Phase.FreeKick, advantageTeam, foulSpot); return;
            }
            if (Foul()) return;

            // Timed events that resolve this tick: boot-ball contact, standing-tackle lunges.
            for (int i = 0; i < 22; i++)
            {
                var p = Players[i];
                if (p.SentOff) continue;
                if (p.KickKind != Kick.None && p.KickStrike == Tick) Strike(p);
                if (State != Phase.Play) return;
                if (p.LungeTick > 0 && p.LungeTick + Lunge == Tick) ResolveLunge(p);
                if (State != Phase.Play) return;
            }

            if (Carrier >= 0)
            {
                var c = Players[Carrier];
                if (c.Holding) HoldBall(c);
                else if (c.Kicking(Tick)) GuideBall(c);
                else if (setPiece) { Ball.Velocity = default; Ball.Lift = 0; Ball.H = R; }
                else Dribble(c, orders[c.Id]);
            }
            else
            {
                Ball.Step();
                Loose();
            }
            if (State != Phase.Play)
                return;
            // A ball held in a keeper's hands or a thrower's hands is never out of play.
            if (Carrier >= 0 && Players[Carrier].Holding)
            {
                var h = Players[Carrier];
                if (h.Keeper) h.P.X = Math.Clamp(h.P.X, -End + .5f, End - .5f);
                HoldBall(h);
                return;
            }
            if (Abs(Ball.P.X) > End + R)
            {
                int attacking = Direction(0) == Sign(Ball.P.X) ? 0 : 1;
                if (Abs(Ball.P.Y) < Post - R && Ball.H < Bar - R)
                {
                    Teams[attacking].Goals++;
                    conceding = 1 - attacking;
                    Carrier = -1;
                    State = Phase.Goal;
                    pause = 240;
                }
                else if (Last / 11 == attacking)
                    Restart(Phase.GoalKick, 1 - attacking, new V(47 * Sign(Ball.P.X), 0));
                else
                    Restart(Phase.Corner, attacking, new V(End * Sign(Ball.P.X), Ball.P.Y > 0 ? 34 : -34));
            }
            else if (Abs(Ball.P.Y) > Side + R)
                Restart(Phase.Throw, 1 - Last / 11, new V(Ball.P.X, Sign(Ball.P.Y) * 34));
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

        public static bool InBox(V spot, int attack) => spot.X * attack >= 36 && Abs(spot.Y) <= 20.16f;
        bool Hands(Player p) => p.Keeper && p.P.X * Direction(p.Team) < -36 && Abs(p.P.Y) < 20.16f;

        // Bodies cannot overlap. A hard collision with the carrier staggers the lighter mover and may knock the ball loose.
        void Separate()
        {
            for (int i = 0; i < 21; i++)
                for (int j = i + 1; j < 22; j++)
                {
                    var a = Players[i];
                    var b = Players[j];
                    if (a.SentOff || b.SentOff) continue;
                    V diff = a.P - b.P;
                    if (diff.LengthSquared() >= .36f)
                        continue;
                    V n = diff == default ? new V(1, 0) : Unit(diff);
                    float closing = V.Dot(b.Velocity - a.Velocity, n);
                    V push = n * .3f - diff * .5f;
                    a.P += push;
                    b.P -= push;
                    if (closing > 3.2f && a.Team != b.Team && a.Slide == 0 && b.Slide == 0)
                    {
                        // Both bodies absorb the impact; whoever was hit harder from behind or the side stumbles.
                        var hit = V.Dot(a.Velocity, -n) > V.Dot(b.Velocity, n) ? b : a;
                        var other = hit == a ? b : a;
                        hit.StumbleTick = Tick;
                        hit.StumbleDir = hit == a ? n : -n;
                        hit.Velocity = hit.Velocity * .55f + hit.StumbleDir * closing * .25f;
                        other.Velocity *= .8f;
                        if (hit.Id == Carrier && Rand() < .35f)
                        {
                            Carrier = -1;
                            Ball.Velocity += hit.StumbleDir * 1.5f + other.Velocity * .3f;
                        }
                    }
                }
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
                if (shot.HasValue ? shot.Value.Action != Act.Shoot : --pause > 0)
                    return;
                // The penalty is a timed strike too: wind-up, boot contact, then flight.
                taker.KickKind = Kick.Shot; taker.KickFoot = taker.Foot; taker.KickStart = Tick;
                taker.KickStrike = Tick + WindUp(Kick.Shot, .8f); taker.KickAim = new V(0, shot?.Move.Y ?? 0);
                taker.KickHuman = shot.HasValue;
                flight = -1;
                return;
            }
            if (flight < 0)
            {
                taker.Advance(Dt);
                if (Tick < taker.KickStrike) return;
                float aim = taker.KickHuman ? taker.KickAim.Y * 3.2f : (Rand() > .5f ? 1 : -1) * 2.8f;
                Ball.P = ContactPoint(taker.P, taker.Face, taker.KickFoot, Kick.Shot);
                Ball.Velocity = new V(dir * 25, (aim + (Rand() - .5f) * 2.4f) * 25 / 11);
                Ball.Lift = 3 + Rand() * 4;
                taker.LastAction = Tick; taker.Contact = Touch.Laces; taker.KickKind = Kick.None;
                Carrier = -1;
                shooter = Last = taker.Id;
                keeper.Slide = 0;
                keeper.DiveFor = -1000;
                keeper.Face = new V(-dir, 0);
                float side = dive?.Move.Y ?? (Rand() > .5f ? 1 : -1);
                keeper.Target = new V(dir * 52, side * 3);
                if (dive.HasValue && Abs(side) > .15f)
                {
                    keeper.Slide = DiveTicks;
                    keeper.DiveSide = Sign(side);
                    keeper.DiveH = 1.15f;
                    keeper.Velocity = new V(0, keeper.DiveSide * 2.4f);
                    keeper.DiveTick = Tick;
                    keeper.DiveFor = Tick;
                    Teams[keeper.Team].Dives++;
                }
                if (live) { Teams[k].Shots++; Teams[k].ShotsInBox++; Teams[k].ShotDistance += 11; }
                flight = 100;
                shotTick = Tick;
            }

            if (keeper.Slide > 0) DiveStep(keeper);
            else
            {
                if (!dive.HasValue) KeeperReact(keeper);
                if (keeper.Slide > 0) DiveStep(keeper);
                else keeper.Move(new Command { Move = Limit(keeper.Target - keeper.P, 1), Sprint = true }, Ball.P);
            }
            Ball.Step();
            bool save = keeper.SaveTick == Tick;
            if (!save && keeper.Slide == 0 && Ball.H < DiveHandHeight(18, Ball.H) + .2f && Dist(keeper.P, Ball.P) < 1.05f)
            {
                RecordSave(keeper, Len(Ball.Velocity) < 18, keeper.P + Limit(Ball.P - keeper.P, .95f), Math.Clamp(Ball.H, .2f, 2.3f));
                save = true;
            }
            if (!save && dir * Ball.P.X < End + R && --flight > 0)
                return;
            keeper.Holding = false;
            if (Carrier == keeper.Id) Carrier = -1;
            if (live)
            {
                State = Phase.Play; offside = 0; shooter = passer = Receiver = -1;
                if (save) { if (keeper.Slide == 0) Teams[1 - k].Saves++; Last = keeper.Id; keeper.LastAction = Tick; keeper.Contact = Touch.Save; Ball.Velocity = new V(-dir * 6, 3); keeper.Cooldown = 24; }
                else if (dir * Ball.P.X >= End + R && Abs(Ball.P.Y) < Post - R && Ball.H < Bar - R) { Teams[k].Goals++; conceding = 1 - k; State = Phase.Goal; pause = 240; }
                else if (dir * Ball.P.X >= End + R) Restart(Phase.GoalKick, 1 - k, new V(dir * 47, 0));
                return;
            }
            if (!save && Ball.P.X >= End + R && Abs(Ball.P.Y) < Post - R && Ball.H < Bar - R)
                Teams[k].Penalties++;
            Teams[k].Kicks++;
            var a = Teams[0];
            var b = Teams[1];
            if ((a.Kicks <= 5 && b.Kicks <= 5 && (a.Penalties > b.Penalties + 5 - b.Kicks || b.Penalties > a.Penalties + 5 - a.Kicks)) || (a.Kicks >= 5 && a.Kicks == b.Kicks && a.Penalties != b.Penalties))
                State = Phase.Finished;
            else
            {
                penaltyTeam = 1 - k;
                SetPenalty();
            }
        }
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
