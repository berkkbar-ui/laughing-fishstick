using static FootballSim.Tests.Scenes;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// Low, finesse and power shots, and what the taker of a free kick or a penalty is shown before he strikes.
public class Shooting(ITestOutputHelper log)
{
    private readonly record struct Shot(Ball Ball, int WindUp, bool Struck);

    // Home 9 shoots from a point. again: what the button pressed once more during the backswing adds.
    private static Shot Shoot(uint seed, V from, Command order, Command? again = null, Action<Match>? scene = null)
    {
        var m = Carrier(seed, from);
        m.Players[11].P = new V(MathGame.End - 1, 0);
        scene?.Invoke(m);
        int start = m.Tick;
        m.Step(order, scene == null ? new Command() : null);
        for (int i = 0; i < 160; i++)
        {
            if (m.Players[9].LastAction == m.Tick && m.Players[9].Contact == Touch.Laces) return new Shot(m.Ball, m.Tick - start, true);
            m.Step(i == 8 && again is Command c ? c : new Command { Move = order.Move }, scene == null ? new Command() : null);
        }
        return new Shot(m.Ball, 0, false);
    }

    private static Command Strike(Style style, float power, float side = 0) => new() { Action = Act.Shoot, Style = style, Power = power, Move = new V(0, side) };

    [Theory]
    [InlineData(Style.Normal)]
    [InlineData(Style.Finesse)]
    [InlineData(Style.Power)]
    public void TheButtonPressedAgainMakesAnyShotANormalLowShot(Style first)
    {
        for (uint seed = 1; seed <= 8; seed++)
        {
            var twice = new Command { Style = Style.Low };
            Shot again = Shoot(seed, new V(34, 4), Strike(first, .6f), twice), low = Shoot(seed, new V(34, 4), Strike(Style.Normal, .6f), twice);
            Assert.True(again.Struck && Math.Abs(again.Ball.Spin) < 8);
            // A power shot has had a longer backswing by then, which changes the step he strikes from but not the kind of shot.
            if (first == Style.Power) Assert.Equal(low.Ball.Velocity.Length(), again.Ball.Velocity.Length(), 1f);
            else Assert.Equal(low.Ball.Velocity, again.Ball.Velocity);
        }
    }

    [Fact]
    public void APowerShotTakesLongerFliesFasterAndStraysFurther()
    {
        foreach (float power in new[] { .34f, .6f, .8f, 1 })
        {
            float[] pace = new float[2], wind = new float[2], stray = new float[2];
            for (int k = 0; k < 2; k++)
            {
                var side = new List<float>();
                for (uint seed = 1; seed <= 60; seed++)
                {
                    var shot = Shoot(seed, new V(32, 0), Strike(k == 1 ? Style.Power : Style.Normal, power, .5f));
                    pace[k] += shot.Ball.Velocity.Length() / 60;
                    wind[k] += shot.WindUp / 60f;
                    side.Add(AtGoal(shot.Ball).Y);
                }
                stray[k] = MathF.Sqrt(side.Average(y => (y - side.Average()) * (y - side.Average())));
            }
            log.WriteLine($"power {power:F2}: {pace[0]:F1} and {pace[1]:F1} m/s (+{pace[1] / pace[0] - 1:P0}), wind-up {wind[0]:F0} and {wind[1]:F0} ticks, straying {stray[0]:F2} and {stray[1]:F2} m");
            Assert.True(pace[1] >= 1.15f * pace[0]);
            Assert.True(wind[1] >= wind[0] + 15);
            Assert.True(stray[1] > 1.1f * stray[0]);
        }
    }

    // A computer defender comes towards him, two and a half metres away.
    [Fact]
    public void ADefenderHasTimeToGetInTheWayOfAPowerShot()
    {
        int[] stopped = new int[2];
        for (int k = 0; k < 2; k++)
            for (uint seed = 1; seed <= 60; seed++)
            {
                var shot = Shoot(seed, new V(32, 0), Strike(k == 1 ? Style.Power : Style.Normal, .7f), scene: m =>
                {
                    m.Players[13].P = new V(34.5f, seed % 2 == 0 ? .8f : -.8f);
                    (m.Players[13].Face, m.Players[13].Velocity) = (-V.UnitX, new V(-3, 0));
                });
                if (!shot.Struck) stopped[k]++;
            }
        log.WriteLine($"a defender near: {stopped[0]} of 60 normal shots and {stopped[1]} of 60 power shots were stopped before the boot met the ball");
        Assert.True(stopped[1] >= stopped[0] + 15);
    }

    // One run of 200 shots says little: luck alone moves the gap between two equal kinds of shot by four points either way.
    [Fact]
    public void FromEighteenMetresPowerShotsScoreAsOftenAsNormalOnes()
    {
        const int Runs = 20, Shots = 200;
        int[] Goals(Style style)
        {
            var goals = new int[Runs];
            Parallel.For(0, Runs * Shots, i =>
            {
                float side = i % 5 * 3 - 6, aim = i % 2 == 0 ? .8f : -.8f;
                var m = Carrier((uint)i + 1, new V(MathGame.End - MathF.Sqrt(18 * 18 - side * side), side));
                m.Players[11].P = new V(MathGame.End - 1.5f, side * .15f);
                m.Players[11].Velocity = default;
                m.Step(Strike(style, .7f, aim), null);
                for (int t = 0; t < 360 && m.State == Phase.Play; t++) m.Step(new Command { Move = new V(0, aim) }, null);
                if (m.State == Phase.Goal) Interlocked.Increment(ref goals[i / Shots]);
            });
            return goals;
        }
        int[] normal = Goals(Style.Normal), power = Goals(Style.Power);
        double a = normal.Average() / Shots, b = power.Average() / Shots;
        int near = Enumerable.Range(0, Runs).Count(r => Math.Abs(normal[r] - power[r]) <= .05 * Shots);
        log.WriteLine($"from 18 m {a:P1} of the normal and {b:P1} of the power shots go in; {near} of {Runs} runs of {Shots} shots end within five points");
        log.WriteLine("runs: " + string.Join("  ", normal.Zip(power, (x, y) => $"{x * 100 / Shots}/{y * 100 / Shots}")));
        Assert.True(Math.Abs(a - b) <= .05);
    }

    // Where the balls of many seeds cross the goal line, against the marker the taker saw as he struck.
    private (float Inside, V Spread) Marked(Func<uint, Match> stage, Command order, int holding)
    {
        int inside = 0, struck = 0;
        V spread = default;
        for (uint seed = 1; seed <= 200; seed++)
        {
            var m = stage(seed);
            int taker = m.Last;
            Ball seen = default;
            for (int i = 0; i < 900 && m.Players[taker].LastAction != m.Tick; i++)
            {
                if (m.Lining) seen = m.Preview(m.Routine.Running ? m.Routine.Order.Power : order.Power, order.Style, out spread);
                m.Step(i < holding ? order : new Command { Move = order.Move }, new Command());
            }
            if (m.Players[taker].LastAction != m.Tick) continue;
            struck++;
            var (at, was) = (AtGoal(m.Ball), AtGoal(seen));
            if (new V((at.Y - was.Y) / spread.X, (at.H - was.H) / spread.Y).Length() < 1) inside++;
        }
        Assert.True(struck > 190);
        log.WriteLine($"power {order.Power:F2}, held for {holding} ticks: {inside} of {struck} inside a marker of {spread.X:F2} by {spread.Y:F2} m");
        return (inside / (float)struck, spread);
    }

    [Fact]
    public void TheMarkerOfAFreeKickGrowsWithPowerAndTellsTheTruth()
    {
        Match Stage(uint seed)
        {
            var m = UnderWay(seed);
            m.Stage(Phase.FreeKick, 0, new V(31, 6));
            for (int i = 0; i < 1200 && !m.Placed; i++) m.Step(new Command(), new Command());
            for (int i = 0; i < 60; i++) m.Step(new Command(), new Command());
            return m;
        }
        var soft = Marked(Stage, Strike(Style.Normal, .6f), 1);
        var hard = Marked(Stage, Strike(Style.Normal, .85f), 1);
        Assert.InRange(soft.Inside, .8f, .97f);
        Assert.InRange(hard.Inside, .8f, .97f);
        Assert.True(hard.Spread.X > 1.1f * soft.Spread.X);
    }

    [Fact]
    public void TheMarkerOfAPenaltyGrowsWithPowerAndWithHoldingTooLong()
    {
        Match Stage(uint seed)
        {
            var m = UnderWay(seed);
            m.Stage(Phase.Penalty, 0, default);
            for (int i = 0; i < 60; i++) m.Step(new Command(), new Command());
            return m;
        }
        var soft = Marked(Stage, Strike(Style.Normal, .5f, .5f), 1);
        var hard = Marked(Stage, Strike(Style.Normal, 1, .5f), 1);
        var late = Marked(Stage, Strike(Style.Normal, 1, .5f), 60);
        foreach (var kick in new[] { soft, hard, late }) Assert.InRange(kick.Inside, .8f, .97f);
        Assert.True(hard.Spread.X > 1.2f * soft.Spread.X);
        Assert.True(late.Spread.X > 1.5f * hard.Spread.X);
    }
}
