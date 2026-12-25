using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // Penalties, in play and in a shootout. The taker chooses his run-up, sets off, picks his corner on the way and strikes
    // the ball as hard and as high as he dares. The keeper moves along his line and goes when he wants to.
    public sealed partial class Match
    {
        enum Duel11 : byte { Waiting, RunUp, Flight, Over }
        Duel11 duel;
        int penaltyTeam, flight;
        public int PenaltyTeam => penaltyTeam;
        // Whether a side's kick in the shootout is over though the next man has not stepped up yet.
        public bool Taken(int team) => State == Phase.Shootout && duel == Duel11.Over && penaltyTeam == team;
        int PenaltyEnd => State == Phase.Penalty ? Direction(penaltyTeam) : 1;

        // Ticks a shootout lingers on a kick before the next man steps up.
        const int Reaction = 150;

        void SetPenalty()
        {
            pause = 200;
            flight = 0;
            duel = Duel11.Waiting;
            int k = penaltyTeam, dir = PenaltyEnd;
            Last = Selected[k] = PenaltyTaker(k, Teams[k].Kicks);
            Selected[1 - k] = 11 * (1 - k);
            Carrier = Receiver = passer = shooter = -1;
            Ball = new Ball { P = new V(dir * (End - 11), 0), H = R };
            for (int i = 0; i < 22; i++)
            {
                var p = Players[i];
                ClearActions(p);
                p.Cooldown = 0;
                p.Velocity = default;
                if (p.SentOff) continue;
                p.P = State == Phase.Penalty ? AroundTheBox(p, dir) : OnHalfway(p);
                p.Face = Unit(Ball.P - p.P);
            }
            var taker = Players[Last];
            float inside = taker.Foot == 1 ? 1 : -1;
            routine = new Routine { Caller = -1, Short = -1, Mark = new V(dir * End, 0), Angle = inside * .45f, Back = 3 };
            setPiece = false;
            StancePenalty(taker);
            Place(taker);
            var keeper = Players[Selected[1 - k]];
            keeper.P = new V(dir * (End - .1f), 0);
            keeper.Face = new V(-dir, 0);
        }

        // The best at it goes first. The keeper is the last.
        int PenaltyTaker(int team, int kicks)
        {
            int able = 0;
            for (int i = team * 11; i < team * 11 + 11; i++) if (!Players[i].SentOff) able++;
            int turn = kicks % able;
            for (int i = team * 11; i < team * 11 + 11; i++)
            {
                if (Players[i].SentOff) continue;
                int before = 0;
                for (int j = team * 11; j < team * 11 + 11; j++)
                    if (!Players[j].SentOff && (Nerve(j) > Nerve(i) || Nerve(j) == Nerve(i) && j > i)) before++;
                if (before == turn) return i;
            }
            return team * 11 + 10;
            int Nerve(int id) => Players[id].Keeper ? 0 : Players[id].Who[Stat.Penalties];
        }

        // Outside the box and its arc, the two sides mixed, ready for a rebound. The other keeper stays at home.
        V AroundTheBox(Player p, int dir)
        {
            if (p.Keeper) return new V(-dir * 40, 0);
            int slot = (p.Id % 11 - 1) * 2 + p.Team;
            float y = (slot - 9.5f) * 1.9f, arc = Abs(y) < 9.3f ? 11 + Sqrt(9.3f * 9.3f - y * y) : 0;
            return new V(dir * (End - Max(17.1f, arc) - .7f * (slot % 3)), y);
        }

        // Shoulder to shoulder on the halfway line, one side on each side of the spot. The resting keeper waits beside the box.
        V OnHalfway(Player p)
        {
            if (p.Keeper) return p.Team == penaltyTeam ? new V(End - 14, 23) : new V(End, 0);
            return new V(-.5f, (p.Team == 0 ? -1 : 1) * (2 + .72f * (p.Id % 11)));
        }

        void StancePenalty(Player taker)
        {
            V way = Unit(new V(PenaltyEnd * End, 0) - Ball.P);
            takeSpot = Ball.P - ContactPoint(default, way, taker.Foot, Kick.Shot) - Rotate(way, -routine.Angle) * routine.Back;
            takeFace = Unit(Ball.P - takeSpot);
        }

        void Penalty(Command? home, Command? away)
        {
            int k = penaltyTeam;
            Player keeper = Players[Selected[1 - k]], taker = Players[Last];
            Command? shot = k == 0 ? home : away, dive = k == 0 ? away : home;
            switch (duel)
            {
                case Duel11.Waiting:
                    pause--;
                    if (shot is Command c && pause > -TimeToKick) Ready(c);
                    else if (pause <= 0) PlanPenalty(taker);
                    StancePenalty(taker);
                    Settle(taker);
                    Hold(keeper, dive);
                    return;
                case Duel11.RunUp:
                    Hold(keeper, dive);
                    bool aims = shot.HasValue && !routine.Planned;
                    if (aims) Steer(shot!.Value);
                    Approach(taker, aims);
                    if (taker.KickKind == Kick.None || Tick < taker.KickStrike) return;
                    StrikePenalty(taker);
                    duel = Duel11.Flight;
                    flight = 150;
                    return;
                case Duel11.Flight:
                    // He leaves the ground so that he is at full stretch when the ball gets there.
                    if (!dive.HasValue && keeper.DiveFor < shotTick && (End - Abs(Ball.P.X)) < Abs(Ball.Velocity.X) * .3f) Guess(keeper);
                    bool save = KeepPenalty(keeper);
                    taker.Move(default, Ball.P);
                    if (State == Phase.Penalty) FollowIn();
                    if (!save && PenaltyEnd * Ball.P.X < End + R && --flight > 0) return;
                    if (State == Phase.Penalty) { FinishPenalty(save); return; }
                    duel = Duel11.Over;
                    flight = Reaction;
                    conceding = 1 - k;
                    if (!save && Ball.P.X >= End + R && Ball.InMouth)
                    {
                        Teams[k].Penalties++;
                        Teams[k].Converted |= 1u << Teams[k].Kicks % 32;
                        Tell(Moment.Goal, Last);
                    }
                    else if (!save) Tell(Moment.Miss, Last);
                    return;
                default:
                    // The scored ball drops into the net, a missed one runs on.
                    if (Ball.P.X > End && Ball.InMouth) BallInNet();
                    else if (Carrier < 0) Ball.Step();
                    if (keeper.Slide > 0) DiveStep(keeper);
                    taker.Move(default, Ball.P);
                    if (--flight <= 0) FinishShootoutKick();
                    return;
            }
        }

        // Before he sets off he may choose a wider or straighter, longer or shorter run-up. Forward on the stick starts it.
        void Ready(Command c)
        {
            int dir = PenaltyEnd;
            routine.Angle = Math.Clamp(routine.Angle + c.Look.Y * dir * 1.3f * Dt, -1.25f, 1.25f);
            routine.Back = Math.Clamp(routine.Back - c.Look.X * dir * 2.2f * Dt, 1.8f, 5);
            if (pause > 150 || c.Move.X * dir < .5f && c.Action != Act.Shoot) return;
            duel = Duel11.RunUp;
            routine.Order = new Command { Action = Act.Shoot, Power = .34f };
            Steer(c);
        }

        // On the way the stick picks the corner. Pushed all the way to the side it points past the post.
        void Steer(Command c)
        {
            ref var order = ref routine.Order;
            routine.Mark.Y += (c.Move.Y * 4.3f - routine.Mark.Y) * 8 * Dt;
            (order.Jockey, order.Sprint) = (c.Jockey, c.Sprint);
            if (c.Action == Act.Shoot)
            {
                if (order.Power >= 1 && c.Power >= 1) routine.Late += Dt;
                (order.Power, order.Style) = (c.Power, c.Style);
            }
            else if (c.Style == Style.Low) order.Style = Style.Low;
        }

        // The CPU: mostly hard and low into a corner, now and then up high, from the inside of the foot or down the middle.
        void PlanPenalty(Player taker)
        {
            duel = Duel11.RunUp;
            routine.Planned = true;
            float side = Rand() < .5f ? -1 : 1, nerve = Rand();
            routine.Mark.Y = nerve > .93f ? 0 : side * (3.15f - (1.45f - .4f * taker.Is(Stat.Penalties)) * Rand());
            routine.Order = new Command
            {
                Action = Act.Shoot,
                Power = .34f + .66f * (nerve > .93f ? .4f : .05f + .6f * Rand() * Rand()),
                Style = Rand() < .3f ? Style.Finesse : Style.Normal,
                Jockey = Rand() < .2f,
                Sprint = Rand() < .25f
            };
            routine.Back += 1.2f * Rand();
            taker.PlanPower = routine.Order.Power;
        }

        // Jogging, held up or at a sprint, as the triggers say. A CPU player who stutters does so halfway.
        void Approach(Player p, bool human)
        {
            var order = routine.Order;
            if (p.KickKind != Kick.None) { KickMotion(p, order); return; }
            V way = Unit(new V(PenaltyEnd * End, routine.Mark.Y * .4f) - Ball.P), gap = Ball.P - ContactPoint(default, way, p.Foot, Kick.Shot) - p.P;
            float far = Len(gap), speed = Max(1.4f, V.Dot(p.Velocity, Unit(gap)));
            bool slow = order.Jockey && (human || far is > 1.1f and < 2);
            int wind = WindUp(Kick.Shot, .6f);
            if (far <= speed * wind * Dt)
            {
                StartKick(p, Kick.Shot, order, human, Tick + wind);
                p.KickFoot = p.Foot;
                p.KickDir = way;
                KickMotion(p, order);
                return;
            }
            p.Velocity += Limit(Unit(gap) * (slow ? 1.5f : order.Sprint ? 6 : 4.3f) - p.Velocity, (slow ? 12 : 7.5f) * Dt);
            FaceTowards(p, gap, 7);
            p.Advance(Dt);
            p.Travel();
        }

        void StrikePenalty(Player taker)
        {
            int dir = PenaltyEnd;
            Contacted?.Invoke(new ContactEvent(Tick, taker.Id, Kick.Shot, false, ContactPoint(taker.P, taker.Face, taker.KickFoot, Kick.Shot), R,
                Ball.P, Ball.H, taker.Face, new V(dir, 0), taker.KickFoot));
            float across = Rand() + Rand() + Rand() - 1.5f;
            Ball = PenaltyKick(taker, across, Rand() + Rand() - 1, out _);
            taker.LastAction = Tick;
            taker.Contact = Touch.Laces;
            taker.KickKind = Kick.None;
            routine.Order = default;
            shooter = striker = Last = taker.Id;
            shotTick = Tick;
            keeperPace = 0;
            keeperGap = 11;
            if (State != Phase.Penalty) return;
            var stats = Teams[taker.Team];
            stats.Shots++;
            stats.ShotsInBox++;
            stats.ShotDistance += 11;
            stats.Xg += .76f;
            if (OnTarget(dir)) stats.ShotsOnTarget++;
        }

        // The ball as it leaves the boot. across and up say how luck has it, from -1.5 to 1.5 and from -1 to 1. spread: see Preview.
        Ball PenaltyKick(Player taker, float across, float up, out V spread)
        {
            var order = routine.Order;
            var ball = Ball;
            float held = Held(order.Power), run = Len(taker.Velocity) - 4;
            // Power costs him accuracy, and so does holding on to it for too long.
            float wild = ((.44f - .31f * taker.Is(Stat.Penalties)) * (taker.Has(Talent.Specialist) ? .75f : 1) + .08f * Max(0, run)) * (1 + .5f * held + 2 * routine.Late);
            // A longer and faster run-up puts more on the ball, and makes it harder to place.
            float speed = 20 + 1.5f * taker.Is(Stat.Penalties) + 6.5f * held + .9f * run + .7f * (routine.Back - 3), height = .2f + 2.75f * held;
            ball.Spin = ball.Top = 0;
            if (order.Style == Style.Finesse) { speed -= 3; wild *= .65f; ball.Spin = taker.Foot == 1 ? 30 : -30; }
            if (order.Style == Style.Power) { speed += 4; wild *= 1.35f; }
            // The chip down the middle.
            if (order.Style == Style.Chip) { speed = 10 + 2 * held; height = .7f + 1.2f * held; ball.Top = -20; }
            if (order.Style == Style.Low) height = .16f;
            spread = new V(1.65f, .85f) * wild;
            ball.Launch(new V(PenaltyEnd * End, routine.Mark.Y + across * 1.6f * wild), Max(R + .02f, height + up * wild), speed);
            return ball;
        }

        // Before the strike the keeper sways along his line. The right stick throws him to a side, high or low.
        void Hold(Player keeper, Command? order)
        {
            if (keeper.Slide > 0) { StayDown(keeper); DiveStep(keeper); return; }
            int dir = PenaltyEnd;
            if (order is Command c && c.Look.LengthSquared() > .3f && duel == Duel11.RunUp)
            {
                Dive(keeper, c.Look.Y, 1.1f + 1.1f * c.Look.X * dir);
                return;
            }
            float want = order is Command d ? d.Move.Y * 1.4f : .55f * Sin(Tick * .024f + keeper.Id) - keeper.P.Y;
            if (Abs(keeper.P.Y) > 2.2f && want * keeper.P.Y > 0) want = 0;
            keeper.Velocity += Limit(new V(0, want) - keeper.Velocity, 9 * Dt);
            FaceTowards(keeper, new V(-dir, 0), 6);
            keeper.Advance(Dt);
            keeper.Travel();
        }

        void Dive(Player keeper, float side, float height)
        {
            keeper.Face = new V(-PenaltyEnd, 0);
            keeper.DiveFor = Tick;
            if (Abs(side) < .25f) { GoDown(keeper, default, 2, 30); return; }
            keeper.Velocity = new V(0, Sign(side) * 3.8f * (1 + .2f * keeper.Is(Stat.Spring)));
            GoDown(keeper, new V(0, Sign(side)), Math.Clamp(height, .2f, 2.2f), DiveTicks);
        }

        // A CPU keeper commits himself to a side. Better ones read the run-up more often. Now and then one stays where he is.
        void Guess(Player keeper)
        {
            keeper.DiveFor = shotTick;
            float side = Rand();
            side = side < .08f ? 0 : side < .3f + .06f * Grade(keeper.Team) + (keeper.Has(Talent.Mindreader) ? .2f : 0) ? routine.Mark.Y : Rand() < .5f ? -1 : 1;
            Dive(keeper, Abs(side) < .3f ? 0 : Sign(side), .3f + 1.1f * Rand());
        }

        // Whoever goes too early lies there with his arms out until the ball has passed.
        void StayDown(Player keeper)
        {
            if (keeper.Slide != 1 || PenaltyEnd * Ball.P.X >= End) return;
            keeper.Slide++;
            keeper.DiveH = Max(.25f, keeper.DiveH - 4 * Dt);
        }

        // Moves the keeper and the ball. Returns whether the shot was saved this tick.
        bool KeepPenalty(Player keeper)
        {
            StayDown(keeper);
            if (keeper.Slide > 0) DiveStep(keeper);
            else keeper.Move(default, Ball.P);
            Ball.Step();
            if (keeper.SaveTick == Tick) return true;
            if (keeper.Slide != 0 || Ball.H >= 2.2f || Dist(keeper.P, Ball.P) >= 1.05f) return false;
            Gather(keeper, Len(Ball.Velocity));
            return true;
        }

        // As the ball is struck everyone outside the box sets off after it.
        void FollowIn()
        {
            int dir = PenaltyEnd;
            for (int i = 0; i < 22; i++)
            {
                var p = Players[i];
                if (p.SentOff || p.Keeper || i == Last) continue;
                p.Move(new Command { Move = Unit(new V(dir * (End - 5), p.P.Y * .45f) - p.P), Sprint = true }, Ball.P);
            }
        }

        void FinishPenalty(bool save)
        {
            int dir = PenaltyEnd;
            State = Phase.Play;
            restartKind = Phase.Play;
            offside = 0;
            if (save) return;
            shooter = passer = Receiver = -1;
            if (dir * Ball.P.X < End + R) return;
            if (Ball.InMouth)
            {
                Score(penaltyTeam);
                return;
            }
            Tell(Moment.Miss, Last);
            Restart(Phase.GoalKick, 1 - penaltyTeam, new V(dir * 47, Ball.P.Y > 0 ? 5 : -5));
        }

        void FinishShootoutKick()
        {
            int k = penaltyTeam;
            Players[Selected[1 - k]].Holding = false;
            Carrier = -1;
            Teams[k].Kicks++;
            Stats a = Teams[0], b = Teams[1];
            // Decided early when one side cannot be caught within five kicks, then by sudden death.
            bool beyondReach = a.Kicks <= 5 && b.Kicks <= 5
                && (a.Penalties > b.Penalties + 5 - b.Kicks || b.Penalties > a.Penalties + 5 - a.Kicks);
            if (beyondReach || a.Kicks >= 5 && a.Kicks == b.Kicks && a.Penalties != b.Penalties)
            {
                State = Phase.Finished;
                Tell(Moment.FullTime);
                return;
            }
            penaltyTeam = 1 - k;
            SetPenalty();
        }
    }
}
