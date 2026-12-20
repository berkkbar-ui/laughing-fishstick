using System;
using V = System.Numerics.Vector2;
using static System.MathF;
using static FootballSim.MathGame;

namespace FootballSim
{
    public sealed class Stats
    {
        public Stats Copy() => (Stats)MemberwiseClone();
        public int Goals, Attempts, Completed, Shots, Saves, Possession, Penalties, Kicks, RushTicks, Blocks, Fouls, Tackles, Dives;
        public float Xg;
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
        readonly Shape[] shapes;
        int[] chaser = new int[2], cover = new int[2];
        // The player a Switch press would take control of.
        // Best outfield team-mate to take over: closest to where the ball will be, with a bonus for
        // being goal-side of it when defending. Deterministic, never the current player or the keeper.
        public int NextSwitch(int team)
        {
            var ahead = Ball.P + Ball.Velocity * .6f;
            int own = -Direction(team), best = -1;
            float bestScore = float.MaxValue;
            foreach (var q in Players)
            {
                if (q.SentOff || q.Team != team || q.Keeper || q.Id == Selected[team]) continue;
                float score = V.Distance(q.P, ahead);
                if (Last / 11 != team && (q.P.X - ahead.X) * own > 0) score -= 3;
                if (score < bestScore) { bestScore = score; best = q.Id; }
            }
            return best >= 0 ? best : Selected[team];
        }
        Command[] orders = new Command[22];
        readonly int half;
        readonly bool knockout;
        // CPU difficulty per team: 0 Beginner, 1 Amateur, 2 Professional (baseline), 3 World Class.
        // Only decision tempo and execution consistency change; speed and attributes are untouched.
        public int[] Level = { 2, 2 };
        uint seed;
        public int Tick, Period, Clock, Added, Last, Receiver = -1;
        public int Direction(int team) => (team + Period) % 2 == 0 ? 1 : -1;
        public Ball Ball;
        public Phase State;
        public int Remaining => Duration + Added - Clock;

        int Duration => Period < 2 ? half : half / 3;
        public float Minute => (Period < 2 ? 45 * Period : 90 + 15 * (Period - 2)) + Clock * 45f / half;

        public int ScoringTeam => 1-conceding;
        public bool Advantage => advantageEnd>Tick;
        public bool OwnGoal => State == Phase.Goal && Last/11 == conceding;
        public string IntervalTitle => Period switch {1=>"EXTRA TIME",2=>"EXTRA TIME BREAK",_=>"HALF TIME"};
        public const int ReplaySamples=180, ReplayLength=300;
        public const float ReplayRate=(float)ReplaySamples/ReplayLength;
        bool Quick => half <= 120*300;
        int manualHome, manualAway, advantageEnd, advantageTeam;
        V foulSpot;
        Phase restartKind;
        int conceding;
        bool through;
        int pause, passer = -1, shooter = -1, offside = 0, penaltyTeam, flight;
        public int PenaltyTeam => penaltyTeam;

        float Rand()
        {
            seed = unchecked(seed * 1664525 + 1013904223);
            return (seed >> 8) / 16777216f;
        }

        public Match(uint seed = 1, Shape a = 0, Shape b = 0, int halfSeconds = 2700, bool knockout = true, int home = 0, int away = 1)
        {
            this.seed = seed;
            half = halfSeconds * 120;
            this.knockout = knockout;
            shapes = new[]
            {
                a,
                b
            };
            for (int i = 0; i < 22; i++)
            {
                int style = i < 11 ? home : away;
                Players[i] = new Player
                {
                    Id = i,
                    Pace = 7.2f + Rand() + .15f * style,
                    Skill = .79f + .19f * Rand() - .02f * style
                };
            }

            Kickoff();
        }

        V Slot(Player p)
        {
            int i = p.Id % 11;
            if (i == 0)
                return new V(-50, 0);
            Shape s = shapes[p.Team];
            int back = s == Shape.ThreeFiveTwo ? 3 : 4, mid = s == Shape.FourThreeThree ? 3 : s == Shape.FourFourTwo ? 4 : 5;
            int row = i <= back ? 0 : i <= back + mid ? 1 : 2;
            int count = row == 0 ? back : row == 1 ? mid : 10 - back - mid;
            int col = i - 1 - (row == 0 ? 0 : row == 1 ? back : back + mid);
            return new V((row - 1) * 14, (col - (count - 1) * .5f) * Min(19, 54f / count));
        }

        void Kickoff(int team = -1)
        {
            foreach (var p in Players)
            {
                V basePos = Slot(p);
                if(p.SentOff){p.P=new V(0,45);continue;}
                p.P = new V(p.Keeper ? -50 : basePos.X - 18, basePos.Y) * Direction(p.Team);
                if (p.P.Length() < 9.2f)
                    p.P.X = -10 * Direction(p.Team);
                p.Velocity = default;
                p.Face = new V(Direction(p.Team), 0);
                p.Cooldown = 0;
            }

            Restart(Phase.KickOff, team < 0 ? Period % 2 : team, default);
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
            if(Players[id].SentOff) id=Array.FindIndex(Players,q=>q.Team==team&&!q.Keeper&&!q.SentOff);
            if (state == Phase.GoalKick)
                id = team * 11;
            else if (state != Phase.KickOff)
                foreach (var p in Players)
                    if (!p.SentOff && p.Team == team && !p.Keeper && V.DistanceSquared(p.P, spot) < V.DistanceSquared(Players[id].P, spot))
                        id = p.Id;
            foreach (var p in Players)
            {
                p.Velocity = default;
                p.Slide=p.Down=0;
                if (p.Team != team && V.Distance(p.P, spot) < 5)
                    p.P = spot + Unit(p.P - spot + new V(.01f, 0)) * 5;
            }

            Last = Selected[team] = id;
            var taker = Players[id];
            taker.Face = Unit(new V(Direction(team), -spot.Y * .1f));
            taker.P = spot - taker.Face * .4f;
            taker.Cooldown = 0;
            taker.Decision = Tick + 45;
        }

        public void Step(Command? home = null, Command? away = null)
        {
            if (State == Phase.Finished)
                return;
            Tick++;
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
                        State = Phase.Shootout; penaltyTeam=0;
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
                    if (--pause <= 0)
                        Kickoff(conceding);
                    return;
                }

                if (--pause > 0)
                    return;
                State = Phase.Play;
            }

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
                    Selected[t] = NextSwitch(t);
                    if(t==0) manualHome=Tick+240; else manualAway=Tick+240;
                }
            }

            int hit = -1;
            float best = float.MaxValue;
            foreach (var p in Players)
            {
                if(p.SentOff)continue;
                var input = p.Id == Selected[p.Team] ? (p.Team == 0 ? home : away) : null;
                var order = input ?? Bot(p);
                if (input.HasValue && Receiver == p.Id && order.Move == default)
                    order.Move = Bot(p).Move;
                // A committed slide (or a keeper's dive) carries its own momentum; steering is locked.
                if (p.Slide == 0 && order.Action == Act.Tackle && p.Cooldown <= 0 && !p.Keeper && Carrier != p.Id
                    && p.Velocity.Length() > 4f && order.Sprint && V.DistanceSquared(p.P, Ball.P) > 1.69f && V.DistanceSquared(p.P, Ball.P) < 42.25f
                    && V.Dot(p.Face, Unit(Ball.P - p.P)) > .35f)
                {
                    p.Slide = 58;
                    p.Velocity = p.Face * Max(p.Velocity.Length() * 1.1f, 7f);
                    p.Cooldown = 0;
                }
                if (p.Keeper && p.Slide == 0 && p.Cooldown <= 0) TryDive(p);
                if (p.Slide > 0)
                {
                    order.Action = p.Keeper ? Act.None : Act.Tackle;
                    p.Slide--;
                    p.Velocity *= 1 - (p.Keeper ? 2.4f : 1.1f) * Dt;
                    p.P += p.Velocity * Dt;
                    p.P.X = Math.Clamp(p.P.X, -End, End);
                    p.P.Y = Math.Clamp(p.P.Y, -Side, Side);
                    p.Stride = (p.Stride + Dt * 4) % (2 * PI);
                    if (p.Slide == 0) { p.Cooldown = p.Keeper ? 30 : 52; p.Down = p.Keeper ? 36 : 46; }   // getting up / missed-tackle recovery
                    else if(p.Cooldown>0)p.Cooldown--;
                    orders[p.Id] = order;
                }
                else
                {
                    orders[p.Id] = order;
                    p.Move(order, Ball.P, p.Id == Carrier);
                }
                if (order.Action == Act.Tackle && (p.Cooldown <= 0 || p.Slide > 0) && (p.Slide==57 || p.Slide==0 && Tick - p.TackleTick > 40))
                {
                    p.TackleTick = Tick;
                    Teams[p.Team].Tackles++;
                }
                if (p.Rushing)
                    Teams[p.Team].RushTicks++;
                if (p.Cooldown > 0)
                    continue;
                float d = V.DistanceSquared(p.P, Ball.P);
                bool hands = Hands(p);
                float reach = hands ? (p.Rushing ? 1.49f : 1.16f + Min(p.Slide > 0 ? .68f : .58f, Abs(p.Velocity.Y) * .12f)) : p.Slide > 0 ? 1.15f + .45f * Max(0, V.Dot(p.Face, Unit(Ball.P - p.P))) : order.Action == Act.Tackle ? .72f + .28f * Max(0, V.Dot(p.Face, Unit(Ball.P - p.P))) : p.Id == Last ? .73f : p.Id == Receiver ? .9f : .61f;
                if (Carrier >= 0 && p.Id != Carrier)
                {
                    var owner = Players[Carrier];
                    if (p.Team == owner.Team) continue;
                    if (V.Dot(p.P - owner.P, owner.Face) < 0) reach *= 1 - owner.Shield * .58f;
                }
                if (Ball.H > (hands ? 2.65f : 2.06f) || d > reach * reach || d >= best)
                    continue;
                if (Carrier < 0 && p.Id == Last && order.Action == Act.None && d > .28f && V.Dot(Ball.Velocity - p.Velocity, Ball.P - p.P) > 0)
                    continue;
                best = d;
                hit = p.Id;
            }

            Separate();
            if(advantageEnd>0 && Tick<advantageEnd && (Last/11!=advantageTeam || hit>=0 && hit/11!=advantageTeam)){
                Restart(Phase.FreeKick,advantageTeam,foulSpot);return;
            }
            if (Foul()) return;
            if (hit >= 0)
                Contact(Players[hit], orders[hit], hit == Selected[hit / 11] && (hit < 11 ? home : away).HasValue);
            if (State != Phase.Play)
                return;
            if (Carrier >= 0) Carry();
            else Ball.Step();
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

        // A keeper commits to a dive when a shot will cross the line out of his standing reach.
        void TryDive(Player p)
        {
            int dir = Direction(p.Team);
            if (shooter < 0 || Last / 11 == p.Team || Ball.Velocity.X * dir > -9 || Ball.H > 2.4f) return;
            float goalX = -dir * End, t = (goalX - Ball.P.X) / Ball.Velocity.X;
            if (t < .07f || t > .5f) return;
            float miss = Ball.P.Y + Ball.Velocity.Y * t - p.P.Y;
            if(Quick)miss+=.0035f*Ball.Spin*Ball.Velocity.X*t*t;
            if (Abs(miss) < .8f || Abs(miss) > 4.1f) return;
            // Reaction: the keeper cannot launch until a short moment after the strike.
            if (Tick - Players[shooter].LastAction < (Quick?18-3*Level[p.Team]:9)) return;
            p.Face = Unit(new V(dir, 0));
            p.Velocity = new V(p.Velocity.X * .3f, Sign(miss) * Min(7.4f, 2.2f + Abs(miss) / Max(t, .18f) * .95f));
            p.Slide = 34;
            p.TackleTick = -1000;
            p.DiveTick = Tick;
            Teams[p.Team].Dives++;
        }

        // A slider who takes man before ball is penalised; the ball-first challenge is legal.
        bool Foul()
        {
            foreach (var p in Players)
            {
                if (p.Slide <= 0 || p.Keeper || Carrier < 0) continue;
                var victim = Players[Carrier];
                if (victim.Team == p.Team || V.DistanceSquared(p.P, victim.P) > .75f * .75f) continue;
                if (V.DistanceSquared(p.P, Ball.P) < 1.0f && Ball.H < .5f && V.Dot(p.Face, Ball.P - p.P) > 0) continue;
                Teams[p.Team].Fouls++;
                p.Slide = 0;
                p.Cooldown = 60;
                victim.FallTick=Tick;
                if (V.Dot(p.Face,victim.Face)>.35f || p.Velocity.Length()>7) {
                    p.Bookings++;
                    if(p.SentOff){p.P=new V(0,45);Selected[p.Team]=NextSwitch(p.Team);}
                }
                if (InBox(victim.P,Direction(victim.Team))) {
                    State=Phase.Penalty; penaltyTeam=victim.Team;Carrier=-1;SetPenalty();
                } else if (victim.Velocity.X*Direction(victim.Team)>3 && Space(victim.Team,victim.P+victim.Face*4)>3) {
                    advantageEnd=Tick+100; advantageTeam=victim.Team;foulSpot=victim.P;
                } else Restart(Phase.FreeKick, victim.Team, victim.P);
                return true;
            }
            return false;
        }

        public static bool InBox(V spot,int attack) => spot.X*attack>=36 && Abs(spot.Y)<=20.16f;
        bool Hands(Player p) => p.Keeper && p.P.X * Direction(p.Team) < -36 && Abs(p.P.Y) < 20.16f;
        void Separate()
        {
            for (int i = 0; i < 21; i++)
                for (int j = i + 1; j < 22; j++)
                {
                    var a = Players[i];
                    var b = Players[j];
                    if(a.SentOff||b.SentOff)continue;
                    V diff = a.P - b.P;
                    if (diff.LengthSquared() >= .36f)
                        continue;
                    V push = diff == default ? new V(.3f, 0) : Unit(diff) * .3f - diff * .5f;
                    a.P += push;
                    b.P -= push;
                }
        }

        void SetPenalty()
        {
            pause = 240;
            flight = 0;
            int k = penaltyTeam;
            int dir=State==Phase.Penalty?Direction(k):1;
            int candidate=10-Teams[k].Kicks%11;
            while(Players[11*k+candidate].SentOff)candidate=(candidate+10)%11;
            Last = Selected[k] = 11 * k + candidate;
            Selected[1 - k] = 11 * (1 - k);
            foreach (var p in Players)
            {
                p.Slide=p.Down=p.Cooldown=0;
                if(p.SentOff)continue;
                p.P = State==Phase.Penalty ? new V(dir*(p.Keeper?-49:30-p.Team*2), (p.Id%11-5)*3) : new V(-5 + p.Id % 11 * 1.4f, 5 * p.Team);
                p.Velocity = default;
                p.Face = V.UnitX;
            }

            Players[Last].Face=new V(dir,0);Players[Selected[1-k]].Face=new V(-dir,0);
            Players[Last].P = new V(dir*41, 0);
            Players[Selected[1 - k]].P = new V(dir*52.4f, 0);
            Ball = new Ball
            {
                P = new V(dir*41.5f, 0),
                H = R
            };
        }

        void Penalty(Command? home, Command? away)
        {
            int k = penaltyTeam;
            var keeper = Players[Selected[1 - k]];
            var shot = k == 0 ? home : away;
            var dive = k == 0 ? away : home;
            bool live=State==Phase.Penalty;
            int dir=live?Direction(k):1;
            if (flight == 0)
            {
                if (shot.HasValue ? shot.Value.Action != Act.Shoot : --pause > 0)
                    return;
                float aim = shot?.Move.Y * 3.2f ?? (Rand() > .5f ? 1 : -1) * 2.8f;
                Ball.Velocity = new V(dir*25, (aim + (Rand() - .5f) * 2.4f) * 25 / 11);
                Ball.Lift = 3 + Rand() * 4;
                Players[Last].LastAction=Tick;Players[Last].Contact=Touch.Laces;
                keeper.Target = new V(dir*52, (dive?.Move.Y ?? (Rand() > .5f ? 1 : -1)) * 3);
                if(Abs(keeper.Target.Y)>1)keeper.DiveTick=Tick+1;
                if(live)Teams[k].Shots++;
                flight = 100;
            }

            keeper.Move(new Command { Move = Limit(keeper.Target - keeper.P, 1), Sprint = true }, Ball.P);
            Ball.Step();
            bool save = V.Distance(keeper.P, Ball.P) < 1.17f && Ball.H < 2.38f;
            if (!save && dir*Ball.P.X < End + R && --flight > 0)
                return;
            if(live){
                State=Phase.Play;offside=0;shooter=passer=Receiver=-1;
                if(save){Teams[1-k].Saves++;Last=keeper.Id;keeper.LastAction=Tick;keeper.Contact=Touch.Save;Ball.Velocity=new V(-dir*6,3);keeper.Cooldown=24;}
                else if(dir*Ball.P.X>=End+R && Abs(Ball.P.Y)<Post-R && Ball.H<Bar-R){Teams[k].Goals++;conceding=1-k;State=Phase.Goal;pause=240;}
                else if(dir*Ball.P.X>=End+R)Restart(Phase.GoalKick,1-k,new V(dir*47,0));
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
}
