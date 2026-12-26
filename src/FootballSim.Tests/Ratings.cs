using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// The players' permanent stats, positions and roles, and what each of them does in a match.
public class Ratings(ITestOutputHelper log)
{
    private static Lineup With(Lineup team, Stat stat, int value, params int[] places)
    {
        foreach (int i in places) team = team.With(i, team.Players[i].With(stat, value));
        return team;
    }

    private static readonly int[] Field = [.. Enumerable.Range(1, 10)];

    // Open play with the ball at a point, home 9 beside it and everyone else on the touchline.
    private static Match Scene(uint seed, Lineup home, Lineup away, V ball)
    {
        var m = new Match(seed, home, away) { State = Phase.Play, Tick = 1199, Last = 9 };
        foreach (var p in m.Players) p.P = new V(-40 + p.Id * 2, 30 + p.Team * 3);
        (m.Players[0].P, m.Players[11].P) = (new V(-51, 0), new V(51, 0));
        (m.Players[9].P, m.Players[9].Face) = (ball - V.UnitX * .35f, V.UnitX);
        m.Ball = new Ball { P = ball, H = MathGame.R };
        return m;
    }

    // Home 9 strikes the ball in one particular way, without the run-up and the backswing.
    private static Match Kick(uint seed, Stat stat, int value, V from, Kick kind, Act act, V to, Style style = Style.Normal, float power = .6f, float height = MathGame.R, V? foe = null)
    {
        var m = Scene(seed, With(Lineup.Plain(0), stat, value, 9), Lineup.Plain(1), from);
        if (foe is V near) m.Players[14].P = from + near;
        var p = m.Players[9];
        m.Players[10].P = to;
        m.Ball.H = height;
        m.GiveBall(9);
        (p.KickHuman, p.KickAct, p.KickStyle, p.KickPower, p.KickFoot, p.KickAim) = (act == Act.Shoot, act, style, power, 1, new V(0, .8f));
        (p.PlanTarget, p.PlanDest, p.PlanAct, p.Face) = (10, to, act, MathGame.Unit(to - from));
        Scenes.Invoke(m, "LaunchBall", p, kind);
        return m;
    }

    private static double Mean(int games, Func<uint, double> what) => Enumerable.Range(1, games).AsParallel().Average(i => what((uint)i * 7919));

    // How far from a point the ball first comes down to a height, or passes when it rolls.
    private static double Miss(Match m, V to)
    {
        var b = m.Ball;
        V from = b.P;
        for (int i = 0; i < 600 && V.Dot(b.P - from, to - from) < (to - from).LengthSquared() * .999f && (b.H > MathGame.R || b.Lift != 0 || i < 5 || b.Velocity.LengthSquared() > .1f); i++) b.Step();
        return MathGame.Dist(b.P, to);
    }

    // Whether a shot at the goal on the right goes in with nobody to stop it.
    private static bool Straight(Match m)
    {
        var b = m.Ball;
        for (int i = 0; i < 300 && b.P.X < MathGame.End; i++) b.Step();
        return b.P.X >= MathGame.End && b.InMouth;
    }

    // Eleven of a value against eleven at 75, played out by the computer.
    private static double Whole(int games, Stat stat, int value, int[] places, Func<Match, double> result) => Mean(games, seed =>
    {
        var m = new Match(seed, With(Lineup.Plain(0), stat, value, places), Lineup.Plain(1), 180, false);
        while (m.State != Phase.Finished) m.Step();
        return result(m);
    });

    private static double Runs(uint seed, int value)
    {
        var m = new Match(seed, With(Lineup.Plain(0), Stat.Movement, value, 9), Lineup.Plain(1), 180, false);
        int runs = 0;
        for (bool running = false; m.State != Phase.Finished; running = m.Players[9].RunUntil > m.Tick)
        {
            m.Step();
            if (!running && m.Players[9].RunUntil > m.Tick) runs++;
        }
        return runs;
    }

    private static Player Alone(Stat stat, int value, Position position = Position.CM)
    {
        var p = new Player { Id = position == Position.GK ? 0 : 5, Face = V.UnitX };
        p.Be(Profile.Plain(1, position).With(stat, value), position, Roles.Usual(position));
        return p;
    }

    private static double TimeTo(Player p, float metres)
    {
        int i = 0;
        for (; p.P.X < metres && i < 2000; i++) p.Move(new Command { Move = V.UnitX, Sprint = true }, new V(50, 0));
        return i / 120.0;
    }

    private static double TopSpeed(Player p)
    {
        for (int i = 0; i < 700; i++) p.Move(new Command { Move = V.UnitX, Sprint = true }, new V(50, 0));
        return p.Velocity.X;
    }

    // A shot at the keeper on the right from 14 to 20 metres, watched until it is over. Returns the match.
    private static Match Shot(uint seed, Stat stat, int value, float speed, Func<Random, V> aim, float height)
    {
        var dice = new Random((int)seed);
        var m = Scene(seed, Lineup.Plain(0), With(Lineup.Plain(1), stat, value, 0), new V(36, dice.NextSingle() * 10 - 5));
        for (int i = 0; i < 60; i++) { m.GiveBall(9); m.Players[11].Move(new Command { Move = MathGame.Limit((m.Players[11].Target - m.Players[11].P) * .3f, 1) }, m.Ball.P); Scenes.Invoke(m, "Think", 1); }
        m.Players[11].Velocity = default;
        m.Players[9].LastAction = m.Tick;
        var b = m.Ball;
        b.Launch(aim(dice), height, speed);
        m.Release(b, true);
        for (int i = 0; i < 240 && m.State == Phase.Play && m.Teams[1].Saves == 0; i++) m.Step();
        return m;
    }

    private static V Corner(Random dice) => new(MathGame.End, (dice.Next(2) * 2 - 1) * (2.2f + 1.1f * dice.NextSingle()));

    // What each stat controls, as one number: how to measure it, whether more is better, and by what factor 90 has to beat 60.
    private sealed record Trial(Func<int, double> Measure, bool More, double Factor, string What);

    private static readonly Dictionary<Stat, Trial> Trials = new()
    {
        [Stat.Acceleration] = new(v => TimeTo(Alone(Stat.Acceleration, v), 8), false, 1.05, "seconds for the first 8 m"),
        [Stat.SprintSpeed] = new(v => TopSpeed(Alone(Stat.SprintSpeed, v)), true, 1.1, "m/s at full speed"),
        [Stat.Finishing] = new(v => Mean(3000, s => Straight(Kick(s, Stat.Finishing, v, new V(40, 4), FootballSim.Kick.Shot, Act.Shoot, new V(52.5f, 0))) ? 1 : 0), true, 1.12, "of shots from 13 m between the posts"),
        [Stat.LongShots] = new(v => Mean(3000, s => Straight(Kick(s, Stat.LongShots, v, new V(27, 4), FootballSim.Kick.Shot, Act.Shoot, new V(52.5f, 0), power: .5f)) ? 1 : 0), true, 1.2, "of shots from 26 m between the posts"),
        [Stat.ShotPower] = new(v => Mean(50, s => MathGame.Len(Kick(s, Stat.ShotPower, v, new V(35, 0), FootballSim.Kick.Shot, Act.Shoot, new V(52.5f, 0)).Ball.Velocity)), true, 1.1, "m/s off the boot"),
        [Stat.Movement] = new(v => Mean(72, s => Runs(s, v)), true, 1.3, "runs in behind a match"),
        [Stat.Volleys] = new(v => Mean(3000, s => Straight(Kick(s, Stat.Volleys, v, new V(40, 4), FootballSim.Kick.Volley, Act.Shoot, new V(52.5f, 0), height: .8f)) ? 1 : 0), true, 1.12, "of volleys from 13 m between the posts"),
        [Stat.Penalties] = new(v => Mean(1500, s => Penalty(s, With(Lineup.Plain(0), Stat.Penalties, v, Field), Lineup.Plain(1))), true, 1.08, "of penalties scored"),
        [Stat.ShortPassing] = new(v => Mean(1500, s => Miss(Kick(s, Stat.ShortPassing, v, V.Zero, FootballSim.Kick.Pass, Act.Pass, new V(14, 0)), new V(14, 0))), false, 1.4, "m off target over 14 m"),
        [Stat.LongPassing] = new(v => Mean(1500, s => Miss(Kick(s, Stat.LongPassing, v, V.Zero, FootballSim.Kick.Loft, Act.Loft, new V(38, 0)), new V(38, 0))), false, 1.4, "m off target over 38 m"),
        [Stat.Vision] = new(v => Mean(1500, s => Spotted(s, v)), true, 1.3, "of runs into space found at once"),
        [Stat.Crossing] = new(v => Mean(1500, s => Miss(Kick(s, Stat.Crossing, v, new V(40, 28), FootballSim.Kick.Cross, Act.Cross, new V(43, 0)), new V(43, 0))), false, 1.4, "m off target with a cross"),
        [Stat.Curve] = new(v => Mean(50, s => Bow(Kick(s, Stat.Curve, v, new V(30, 8), FootballSim.Kick.Shot, Act.Shoot, new V(52.5f, 0), Style.Finesse))), true, 1.4, "m of bend on a curled shot"),
        [Stat.FreeKicks] = new(v => Mean(1500, s => FreeKick(s, v)), true, 1.2, "of free kicks at goal on target"),
        [Stat.Dribbling] = new(v => Mean(1500, s => Fooled(s, Stat.Dribbling, v, Stat.Dribbling, 75)), true, 1.5, "of opponents sent the wrong way"),
        [Stat.BallControl] = new(v => Mean(1500, s => FirstTouch(s, v)), false, 1.4, "m from where he wants the ball after a hard pass"),
        [Stat.Agility] = new(v => TurnRound(Alone(Stat.Agility, v)), false, 1.1, "seconds to turn round at a run"),
        [Stat.Balance] = new(v => Mean(1500, s => Barged(s, v)), false, 1.4, "of knocks that shake the ball loose"),
        [Stat.Reactions] = new(v => Mean(1500, s => Fooled(s, Stat.Reactions, 75, Stat.Reactions, v)), false, 1.3, "of moves that fool him"),
        [Stat.Composure] = new(v => Mean(3000, s => Straight(Kick(s, Stat.Composure, v, new V(38, 4), FootballSim.Kick.Shot, Act.Shoot, new V(52.5f, 0), foe: new V(-.9f, .3f))) ? 1 : 0), true, 1.08, "of shots with a man at his shoulder between the posts"),
        [Stat.Marking] = new(v => Mean(72, s => Gap(s, v)), false, 1.1, "m between an attacker near goal and his nearest defender"),
        [Stat.StandingTackle] = new(v => Mean(1500, s => Tackle(s, v)), true, 1.3, "of standing tackles that win the ball"),
        [Stat.SlidingTackle] = new(v => Mean(1500, s => SlideAt(s, v)), true, 1.2, "of slides at a rolling ball that reach it"),
        [Stat.Interceptions] = new(v => Whole(72, Stat.Interceptions, v, Field, m => m.Teams[0].Interceptions), true, 1.12, "interceptions a match"),
        [Stat.Heading] = new(v => Mean(3000, s => Straight(Kick(s, Stat.Heading, v, new V(43, 3), FootballSim.Kick.Header, Act.Shoot, new V(52.5f, 0), height: 1.8f)) ? 1 : 0), true, 1.2, "of headers from 10 m between the posts"),
        [Stat.Strength] = new(v => Shoulder(v), true, 1.15, "of the ground held shoulder to shoulder"),
        [Stat.Stamina] = new(v => Spent(Alone(Stat.Stamina, v)), true, 1.3, "of his energy left after 30 s of sprinting"),
        [Stat.Aggression] = new(v => Whole(24, Stat.Aggression, v, Field, m => m.Teams[0].StandingTackles + m.Teams[0].Slides), true, 1.25, "tackles a match"),
        [Stat.Jumping] = new(v => Mean(1500, s => InTheAir(s, v)), true, 1.3, "of duels in the air won"),
        [Stat.Reach] = new(v => MathGame.Dist(Match.DiveHands(Diving(v, Stat.Reach), 30), default), true, 1.1, "m from hip to hand at full stretch"),
        [Stat.Spring] = new(v => Mean(600, s => Off(Shot(s, Stat.Spring, v, 24, Corner, .8f))), true, 1.08, "m covered in a dive for the corner"),
        [Stat.Catching] = new(v => Held(Stat.Catching, v), true, 1.2, "of saves that he holds"),
        [Stat.Parrying] = new(v => Spilled(v), false, 1.3, "of parries that fall in front of goal"),
        [Stat.KickLength] = new(v => Mean(50, s => Punt(s, Stat.KickLength, v, 70).Carry), true, 1.25, "m carried by a kick from the hands"),
        [Stat.Distribution] = new(v => Mean(1500, s => Punt(s, Stat.Distribution, v, 35).Off), false, 1.4, "m off target with a kick from the hands"),
        [Stat.Reading] = new(v => Mean(600, s => Late(s, v)), false, 1.2, "ticks until he moves for a shot"),
        [Stat.Recovery] = new(v => GetsUp(v), false, 1.4, "ticks on the ground after a dive"),
        [Stat.Rush] = new(v => TimeTo(Alone(Stat.Rush, v, Position.GK), 8), false, 1.05, "seconds off his line for 8 m"),
        [Stat.Stride] = new(v => TopSpeed(Alone(Stat.Stride, v, Position.GK)), true, 1.1, "m/s at full speed"),
        [Stat.Angles] = new(v => Mean(600, s => Astray(s, v)), false, 1.5, "m from the line that halves the angle"),
        [Stat.Command] = new(v => Mean(600, s => Claims(s, v)), true, 1.3, "of crosses into his box claimed")
    };

    public static TheoryData<Stat> Every => [.. Enum.GetValues<Stat>()];

    // Nothing is there for show: at whatever a stat controls, 90 clearly beats 60, all else equal.
    [Theory]
    [MemberData(nameof(Every))]
    public void NinetyBeatsSixty(Stat stat)
    {
        var trial = Trials[stat];
        double low = trial.Measure(60), high = trial.Measure(90);
        log.WriteLine($"{stat}: {low:0.###} at 60, {high:0.###} at 90 ({trial.What})");
        double factor = trial.More ? high / low : low / high;
        Assert.True(factor > trial.Factor, $"{stat}: {low:0.###} at 60 and {high:0.###} at 90 {trial.What}, a factor of {factor:0.##}");
    }

    private static double Penalty(uint seed, Lineup home, Lineup away)
    {
        var m = new Match(seed, home, away) { State = Phase.Play };
        m.Stage(Phase.Penalty, 0, default);
        for (int i = 0; i < 2000 && m.State == Phase.Penalty; i++) m.Step();
        return m.Teams[0].Goals;
    }

    // The carrier has a runner clean through on the far side: does his next ball go there?
    private static double Spotted(uint seed, int value)
    {
        var m = Scene(seed, With(Lineup.Plain(0), Stat.Vision, value, 9), Lineup.Plain(1), new V(5, 0));
        for (int i = 12; i < 16; i++) m.Players[i].P = new V(32, -24 + 7 * (i - 11));
        var runner = m.Players[10];
        (runner.P, runner.Velocity, runner.Face) = (new V(21, 14), new V(6.5f, 0), V.UnitX);
        runner.Dart(new V(45, 12), m.Tick + 200);
        m.GiveBall(9);
        m.Players[9].Decision = 0;
        m.Step();
        return m.Players[9].PlanTarget == 10 ? 1 : 0;
    }

    // How far a shot strays from the straight line between its two ends.
    private static double Bow(Match m)
    {
        var path = new List<V>();
        for (var b = m.Ball; b.P.X < MathGame.End && path.Count < 300; b.Step()) path.Add(b.P);
        V along = MathGame.Unit(path[^1] - path[0]);
        return path.Max(p => Math.Abs(MathGame.Cross2(along, p - path[0])));
    }

    private static double FreeKick(uint seed, int value)
    {
        var m = new Match(seed, With(Lineup.Plain(0), Stat.FreeKicks, value, Field), Lineup.Plain(1)) { State = Phase.Play };
        m.Stage(Phase.FreeKick, 0, new V(31, 2));
        for (int i = 0; i < 2400 && m.Teams[0].Shots == 0; i++) m.Step();
        return m.Teams[0].ShotsOnTarget;
    }

    // A step-over at a defender: does he fall for it?
    private static double Fooled(uint seed, Stat his, int first, Stat theirs, int second)
    {
        var m = Scene(seed, With(Lineup.Plain(0), his, first, 9), With(Lineup.Plain(1), theirs, second, 3), V.Zero);
        (m.Players[14].P, m.Players[14].Face) = (new V(2, 0), -V.UnitX);
        m.GiveBall(9);
        int until = -1;
        for (int i = 0; i < 40; i++)
        {
            m.Step(new Command { Move = V.UnitX * .5f, Trick = i == 0 ? Trick.Stepover : Trick.None, Look = V.UnitY });
            until = Math.Max(until, m.Players[14].FooledUntil);
        }
        return until > 0 ? 1 : 0;
    }

    // A pass at 15 m/s to his feet: how far the ball is from half a metre in front of him a moment later.
    private static double FirstTouch(uint seed, int value)
    {
        var m = Scene(seed, With(Lineup.Plain(0), Stat.BallControl, value, 9), Lineup.Plain(1), V.Zero);
        m.Players[14].P = new V(2.2f, 1);
        m.Players[9].P = V.Zero;
        m.Ball = new Ball { P = new V(.5f, 0), Velocity = new V(-15, 0), H = MathGame.R };
        m.Last = 8;
        Scenes.Invoke(m, "Cushion", m.Players[9], new Command(), true, 15f);
        for (int i = 0; i < 36; i++) m.Ball.Step();
        return MathGame.Dist(m.Ball.P, new V(.5f, 0));
    }

    private static double TurnRound(Player p)
    {
        TopSpeed(p);
        int i = 0;
        for (; p.Velocity.X > -4 && i < 1000; i++) p.Move(new Command { Move = MathGame.Unit(new V(-1, .2f)), Sprint = true }, p.P);
        return i / 120.0;
    }

    // Run into by an opponent at 5 to 9 m/s.
    private static double Barged(uint seed, int value)
    {
        var m = Scene(seed, With(Lineup.Plain(0), Stat.Balance, value, 9), Lineup.Plain(1), V.Zero);
        m.GiveBall(9);
        (m.Players[14].P, m.Players[14].Velocity, m.Players[14].Face) = (m.Players[9].P + new V(0, .55f), new V(0, -5 - new Random((int)seed).NextSingle() * 4), -V.UnitY);
        Scenes.Invoke(m, "Separate");
        return m.Carrier == 9 ? 0 : 1;
    }

    // While the other side has the ball in the half that he defends, how free are those of its men who are near both the goal and the ball?
    private static double Gap(uint seed, int value)
    {
        var m = new Match(seed, With(Lineup.Plain(0), Stat.Marking, value, Field), Lineup.Plain(1), 180, false);
        double sum = 0;
        int count = 0;
        while (m.State != Phase.Finished)
        {
            m.Step();
            if (m.Tick % 12 != 0 || m.State != Phase.Play || m.Carrier < 11 || m.Ball.P.X * m.Direction(0) > -10) continue;
            for (int i = 17; i < 22; i++)
            {
                if (i == m.Carrier || m.Players[i].P.X * m.Direction(0) > -MathGame.End + 30 || MathGame.Dist(m.Players[i].P, m.Ball.P) > 25) continue;
                count++;
                sum += Enumerable.Range(1, 10).Min(j => MathGame.Dist(m.Players[i].P, m.Players[j].P));
            }
        }
        return sum / count;
    }

    private static double Tackle(uint seed, int value)
    {
        var m = Scene(seed, With(Lineup.Plain(0), Stat.StandingTackle, value, 9), Lineup.Plain(1), new V(.55f, 0));
        (m.Players[14].P, m.Players[14].Face) = (new V(1.1f, 0), -V.UnitX);
        m.Players[9].P = new V(-.15f, 0);
        m.GiveBall(14);
        Scenes.Invoke(m, "ResolveLunge", m.Players[9]);
        return m.Teams[0].StandingWon;
    }

    // A ball rolls across his way, somewhere near the reach of his boot.
    private static double SlideAt(uint seed, int value)
    {
        var dice = new Random((int)seed);
        var m = Scene(seed, With(Lineup.Plain(0), Stat.SlidingTackle, value, 9), Lineup.Plain(1), new V(3 + dice.NextSingle(), .35f + .4f * dice.NextSingle()));
        var p = m.Players[9];
        (p.P, p.Velocity, p.Face, p.Slide) = (V.Zero, new V(7.5f, 0), V.UnitX, Match.SlideTicks);
        m.Last = 14;
        for (int i = 0; i < 45 && m.Teams[0].SlidesWon == 0; i++) Scenes.Invoke(m, "SlideStep", p);
        return m.Teams[0].SlidesWon;
    }

    // The share of the push he deals out to an opponent of 75.
    private static double Shoulder(int value)
    {
        var m = Scene(1, With(Lineup.Plain(0), Stat.Strength, value, 9), Lineup.Plain(1), V.Zero);
        (m.Players[9].P, m.Players[14].P) = (V.Zero, new V(0, .4f));
        Scenes.Invoke(m, "Separate");
        return (m.Players[14].P.Y - .4f) / .2f;
    }

    private static double Spent(Player p)
    {
        for (int i = 0; i < 3600; i++) { p.Move(new Command { Move = V.UnitX, Sprint = true }, new V(50, 0)); p.P = default; }
        return p.Stamina;
    }

    private static double InTheAir(uint seed, int value)
    {
        var m = Scene(seed, With(Lineup.Plain(0), Stat.Jumping, value, 9), Lineup.Plain(1), V.Zero);
        (m.Players[9].P, m.Players[14].P) = (new V(0, .3f), new V(0, -.3f));
        (m.Players[14].KickKind, m.Players[14].KickStrike) = (FootballSim.Kick.Header, m.Tick);
        m.Ball.H = 2;
        return (bool)typeof(Match).GetMethod("Outjumped", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(m, [m.Players[9]])! ? 0 : 1;
    }

    private static Player Diving(int value, Stat stat)
    {
        var k = Alone(stat, value, Position.GK);
        k.DiveDir = V.UnitY;
        return k;
    }

    // How far across the goal a dive has taken his hands.
    private static double Off(Match m) => Math.Abs(m.Players[11].P.Y);

    private static double Held(Stat stat, int value)
    {
        var all = Enumerable.Range(1, 900).AsParallel().Select(i => Shot((uint)i * 7919, stat, value, 21, d => new V(MathGame.End, d.NextSingle() * 5 - 2.5f), .9f).Teams[1]).ToArray();
        return all.Sum(t => t.Catches) / (double)all.Sum(t => t.Saves);
    }

    private static double Spilled(int value)
    {
        var parried = Enumerable.Range(1, 1500).AsParallel().Select(i => Shot((uint)i * 7919, Stat.Parrying, value, 27, d => new V(MathGame.End, d.NextSingle() * 6 - 3), .9f))
            .Where(m => m.Teams[1].Parries > 0).ToArray();
        return parried.Count(m => { var b = m.Ball.After(100); return Math.Abs(b.P.Y) < 9 && b.P.X < 50; }) / (double)parried.Length;
    }

    private static (double Carry, double Off) Punt(uint seed, Stat stat, int value, float far)
    {
        var m = Scene(seed, With(Lineup.Plain(0), stat, value, 0), Lineup.Plain(1), new V(-45, 0));
        var k = m.Players[0];
        (k.P, k.Face, k.Holding) = (new V(-45, 0), V.UnitX, true);
        m.Players[10].P = new V(-45 + far, 0);
        m.GiveBall(0);
        (k.PlanTarget, k.PlanDest, k.PlanAct) = (10, m.Players[10].P, Act.Shoot);
        Scenes.Invoke(m, "LaunchBall", k, FootballSim.Kick.Punt);
        var b = m.Ball;
        V from = b.P;
        do b.Step(); while (b.H > MathGame.R + .01f);
        return (MathGame.Dist(b.P, from), Math.Abs(b.P.Y));
    }

    private static double Late(uint seed, int value)
    {
        var m = Scene(seed, Lineup.Plain(0), With(Lineup.Plain(1), Stat.Reading, value, 0), new V(30, 0));
        var b = m.Ball;
        b.Launch(new V(MathGame.End, 3), .5f, 24);
        m.Players[9].LastAction = m.Tick;
        m.Release(b, true);
        V before = m.Players[11].P;
        int i = 0;
        for (; i < 120 && m.Players[11].Slide == 0 && MathF.Abs(m.Players[11].Velocity.Y) < .25f; i++) m.Step();
        return i;
    }

    private static double GetsUp(int value)
    {
        var m = Scene(3, Lineup.Plain(0), With(Lineup.Plain(1), Stat.Recovery, value, 0), new V(0, 0));
        var k = m.Players[11];
        Scenes.Invoke(m, "GoDown", k, V.UnitY, .5f, 1);
        Scenes.Invoke(m, "DiveStep", k);
        return k.Down;
    }

    private static double Astray(uint seed, int value)
    {
        var dice = new Random((int)seed);
        V ball = new(25 + 15 * dice.NextSingle(), 24 * dice.NextSingle() - 12), goal = new(MathGame.End, 0);
        var m = Scene(seed, Lineup.Plain(0), With(Lineup.Plain(1), Stat.Angles, value, 0), ball);
        m.GiveBall(9);
        Scenes.Invoke(m, "Guard", m.Players[11], goal, false, ball);
        V way = MathGame.Unit(MathGame.Unit(ball - goal - new V(0, MathGame.Post)) + MathGame.Unit(ball - goal + new V(0, MathGame.Post)));
        return Math.Abs(MathGame.Cross2(way, m.Players[11].Target - goal)) + .01;
    }

    // A cross that would come down seven to twelve metres in front of goal with nobody else near.
    private static double Claims(uint seed, int value)
    {
        var dice = new Random((int)seed);
        var m = Scene(seed, Lineup.Plain(0), With(Lineup.Plain(1), Stat.Command, value, 0), new V(40, 28));
        var b = m.Ball;
        b.Launch(new V(52.5f - 7 - 5 * dice.NextSingle(), dice.NextSingle() * 6 - 3), 1.6f, 18);
        m.Players[9].LastAction = m.Tick;
        m.Release(b);
        for (int i = 0; i < 220 && m.State == Phase.Play; i++) m.Step();
        return m.Teams[1].Catches > 0 ? 1 : 0;
    }

    [Fact]
    public void EveryPlayerIsTheSameInEveryMatch()
    {
        for (int a = 0; a < Squads.Clubs.Length; a++)
        {
            Lineup home = Lineup.Of(a), away = Lineup.Of((a + 1) % Squads.Clubs.Length);
            string Written(Match m) => string.Join('|', m.Players.Select(p => $"{p.Who.Number} {string.Join(',', Enum.GetValues<Stat>().Select(s => p.Who[s]))} {p.Pace} {p.Drive} {p.Grip} {p.Foot} {p.WeakFoot} {p.Place} {p.Role}"));
            string first = Written(new Match(1, home, away));
            for (uint seed = 2; seed <= 100; seed++) Assert.Equal(first, Written(new Match(seed * 7919, home, away)));
        }
    }

    [Fact]
    public void TheFileIsComplete()
    {
        Assert.Equal(4, Squads.Clubs.Length);
        Assert.Equal(72, Squads.Clubs.SelectMany(c => c.Names).Distinct().Count());
        Assert.All(Squads.Weights, w => Assert.Equal(100, w.Sum(x => x)));
        foreach (var (main, i) in Squads.Mains.Select((w, i) => (w, i)))
        {
            Assert.Equal(100, main.Sum(x => x));
            Assert.InRange(main.Count(x => x > 0), 2, 6);
            // Goalkeepers' stats and the others' do not mix.
            Assert.All(Enumerable.Range(0, Profile.All).Where(k => main[k] > 0), k => Assert.Equal(i >= 6, k >= Profile.Outfield));
        }
        // Every detailed stat belongs to exactly one main stat.
        for (int k = 0; k < Profile.All; k++) Assert.Single(Squads.Mains, w => w[k] > 0);
        var played = Squads.Clubs.SelectMany(c => c.Players).SelectMany(p => new[] { p.Main, p.Second, p.Third }).Distinct();
        Assert.Equal(Enum.GetValues<Position>(), played.Order());
        foreach (var club in Squads.Clubs)
        {
            Assert.Equal(18, club.Players.Length);
            Assert.Equal(Enumerable.Range(1, 18), club.Players.Select(p => (int)p.Number));
            Assert.True(Lineup.Of(club.Index).Official);
            Assert.Equal(club.Players[11..], Lineup.Of(club.Index).Bench);
            for (int i = 0; i < 18; i++)
            {
                var p = club.Players[i];
                // Two goalkeepers, one in goal and one on the bench.
                Assert.Equal(i is 0 or 11, p.Keeper);
                Assert.All(Enumerable.Range(p.Keeper ? Profile.Outfield : 0, p.Keeper ? 12 : 29), k => Assert.InRange(p[(Stat)k], 1, 99));
                Assert.Contains(club.Roles[i], Roles.Of(Positions.Line(p.Main)).ToArray());
                // A main position is his best one, and out of position he is worth less.
                foreach (var other in Enum.GetValues<Position>()) Assert.True(other == p.Main || p.Overall(other) <= p.Overall() + 1, $"{club.Names[i]} as {other}");
            }
        }
    }

    [Fact]
    public void PositionsLookTheirPart()
    {
        var all = Squads.Clubs.SelectMany(c => c.Players).ToArray();
        double Of(Main main, params Position[] at) => all.Where(p => at.Contains(p.Main)).Average(p => p.Of(main));
        Position[] centre = [Position.CB], wing = [Position.LW, Position.RW, Position.LM, Position.RM];
        foreach (var main in Enum.GetValues<Main>().Take(6)) log.WriteLine($"{main}: centre-backs {Of(main, centre):F0}, wingers {Of(main, wing):F0}");
        Assert.True(Of(Main.Defending, centre) > Of(Main.Defending, wing) + 10 && Of(Main.Physical, centre) > Of(Main.Physical, wing) + 5);
        Assert.True(Of(Main.Pace, wing) > Of(Main.Pace, centre) + 5 && Of(Main.Dribbling, wing) > Of(Main.Dribbling, centre) + 5);
    }

    [Fact]
    public void ASwapKeepsElevenMenAndCostsThemTheirPlace()
    {
        var team = Lineup.Of(0);
        var swapped = team.Swap(2, 10);
        Assert.True(swapped.Official);
        Assert.Equal((team.Players[2], team.Players[10]), (swapped.Players[10], swapped.Players[2]));
        Assert.True(swapped.Overall(2) < team.Overall(2) - 10 && swapped.Overall(10) < team.Overall(10) - 10 && swapped.Rating < team.Rating);
        Assert.Contains(swapped.Roles[2], Roles.Of(Line.Centre).ToArray());
        Assert.True(team.Swap(0, 3).Equals(team), "the goalkeeper stays in goal");
        Assert.True(swapped.Swap(2, 10).With(2, team.Roles[2]).With(10, team.Roles[10]).Equals(team));
        var bytes = new byte[Lineup.Size];
        swapped.Write(bytes);
        Assert.True(swapped.Equals(Lineup.Read(bytes)));
        // Nobody improves a player on the way to the opponent.
        Assert.False(team.With(9, team.Players[9].With(Stat.Finishing, 99)).Official);
        // Every formation has a place for everybody.
        foreach (var shape in Enum.GetValues<Shape>())
            foreach (var club in Squads.Clubs)
                Assert.True(Lineup.Of(club.Index, shape) is { Official: true } any && Enumerable.Range(0, 11).All(i => any.Players[i].Fit(any.Position(i)) > .2f));
    }
}
