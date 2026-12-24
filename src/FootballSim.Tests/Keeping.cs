using System.Reflection;
using static FootballSim.Tests.Scenes;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// Goalkeepers: dives, chances faced, and at most six seconds with the ball.
public class Keeping(ITestOutputHelper log)
{
    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void KeepersDiveBothWaysAndOnlyWhenTheShotNeedsIt(int side)
    {
        int dives = 0, saved = 0;
        for (uint seed = 1; seed <= 200; seed++)
        {
            var m = UnderWay(seed * 977 + 5);
            foreach (var q in m.Players) if (!q.Keeper) { q.P = new V(q.Id * 2 - 22, q.Id < 11 ? 31 : -31); q.Velocity = default; }
            var keeper = m.Players[11]; keeper.P = new V(51f, 0); keeper.Velocity = default; keeper.Face = -V.UnitX;
            m.Players[9].P = new V(30, 0);
            m.Ball = new Ball { P = new V(30, 0), H = .3f };
            m.Step(new Command { Action = Act.Shoot, Move = new V(0, side), Power = .7f }, new Command());
            int ticks = 0;
            for (; ticks < 40 && m.Ball.Velocity.Length() < 14; ticks++)
                m.Step(new Command { Action = Act.Shoot, Move = new V(0, side), Power = .7f }, new Command());
            // Where it will pass him. A poor shot may go across to the other corner.
            var ball = m.Ball;
            while (ball.P.X < keeper.P.X && ball.Velocity.X > 1) ball.Step();
            for (int i = 0; i < 200 && m.State == Phase.Play; i++) m.Step(new Command(), new Command());
            if (keeper.DiveTick > 0)
            {
                dives++;
                Assert.True(keeper.DiveDir.Y * ball.P.Y >= 0, "a dive goes to the side of the shot");
                if (m.Teams[1].Saves > 0) saved++;
            }
        }
        log.WriteLine($"side {side}: {dives} dives, {saved} saves in 200 shots");
        Assert.True(dives >= 80, "keeper should dive at shots that beat his standing reach");
        Assert.InRange(saved, 1, dives - 1);
    }

    [Fact]
    public void AKeeperComesOutToALoneAttackerAndStandsUp()
    {
        var m = Scene(3, 30, 4);
        var keeper = m.Players[11];
        for (int i = 1; i < 9; i++) m.Players[i].P = new V(-40, i * 3);
        float nearest = 99;
        for (int i = 0; i < 360 && m.Last == 9 && m.State == Phase.Play; i++)
        {
            m.Step(new Command { Move = V.UnitX });
            nearest = Math.Min(nearest, V.Distance(keeper.P, m.Ball.P));
        }
        Assert.True(m.Teams[1].RushTicks > 20, $"he stayed on his line: {m.Teams[1].RushTicks} ticks, keeper {keeper.P}, ball {m.Ball.P}, last {m.Last}");
        Assert.True(keeper.P.X < 47, $"he only came to {keeper.P.X:F1}");
        Assert.True(nearest < 4);
    }

    [Theory]
    [InlineData(1f, 2.35f)] // over his head: he jumps
    [InlineData(-.5f, 1.2f)] // at his chest: he stands
    public void AHighBallIsCaughtInTheAir(float lift, float height)
    {
        int saved = 0;
        for (uint seed = 1; seed <= 20; seed++)
        {
            var m = Scene((int)seed, 30, 0);
            var keeper = m.Players[11];
            (keeper.P, keeper.Face) = (new V(51, 0), -V.UnitX);
            var ball = new Ball { P = new V(32, 0), H = MathGame.R };
            ball.Launch(new V(51, .1f), height, 20);
            m.Players[9].P = new V(31, 0);
            m.Release(ball, true);
            for (int i = 0; i < 200 && keeper.SaveTick < 0 && m.State == Phase.Play; i++) m.Step();
            if (keeper.SaveTick < 0) continue;
            saved++;
            Assert.Equal(lift > 0, keeper.DiveTick > 0 && keeper.DiveDir == default);
        }
        Assert.True(saved >= 16, $"{saved} of 20 straight at him were stopped");
    }

    [Fact]
    public void APassBackIsMetAndPlayedOnWithTheFeet()
    {
        var m = Scene(4, -25, 6);
        var keeper = m.Players[0];
        keeper.P = new V(-46, 0);
        m.Players[9].PlanTarget = 0;
        m.Step(new Command { Action = Act.Pass, Move = V.Normalize(keeper.P - m.Players[9].P), Power = .5f });
        for (int i = 0; i < 400 && m.Carrier != 0; i++) m.Step(new Command());
        Assert.Equal(0, m.Carrier);
        Assert.False(keeper.Holding, "a pass back may not be picked up");
    }

    [Fact]
    public void Chances()
    {
        int central = 0;
        foreach (float lateral in new[]
        {
            0,
            12
        }

        )
        {
            int goals = 0, saves = 0;
            float xg = 0;
            for (int i = 0; i < 160; i++)
            {
                var m = Scene(i, 41, lateral);
                m.Players[11].P = new V(50 + i % 3 * .7f, (i % 9 - 4) * .3f);
                m.Step(new Command { Action = Act.Shoot, Move = new V(0, i % 2 == 0 ? .8f : -.8f) });
                for (int j = 0; j < 145 && m.State == Phase.Play && m.Last == 9; j++)
                    m.Step(new Command());
                // Read after the wind-up: the shot is not struck, and has no xG, on the tick it is requested.
                xg += m.Teams[0].Xg;
                goals += m.Teams[0].Goals;
                saves += m.Teams[1].Saves;
            }

            log.WriteLine($"Lateral {lateral} n=160 saves {saves} goals {goals} xG/shot {xg / 160:F3}");
            if (lateral == 0)
            {
                central = goals;
                // Measured over 20 blocks of 160 seeds: goals 38-52 (mean 44), saves 71-91 (mean 84) and xG .346 per shot. The bands are
                // two and a half deviations. Before players had permanent stats it was the same.
                Assert.InRange(goals, 29, 59);
                Assert.InRange(saves, 69, 98);
            }
            else
            {
                Assert.True(goals < central);
                // Measured the same way: goals 31-49.
                Assert.InRange(goals, 22, 58);
            }
        }
    }

    static Match InHand(uint seed)
    {
        var m = new Match(seed) { State = Phase.Play, Tick = 500, Last = 20 };
        foreach (var p in m.Players) { p.P = new V(p.Id * 2 - 22, p.Team == 0 ? 20 : -20); p.Velocity = default; }
        var keeper = m.Players[0];
        keeper.P = new V(-48, 0); keeper.Face = V.UnitX;
        m.Players[11].P = new V(50, 0);
        m.Selected[0] = 0;
        return m;
    }

    // The keeper gathers a slow ball standing up.
    static Match Gathered()
    {
        var m = InHand(3);
        m.Ball = new Ball { P = new V(-47.6f, 0), H = 1, Velocity = new V(-5, 0) };
        typeof(Match).GetMethod("Receive", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(m, [m.Players[0], new Command(), true]);
        Assert.True(m.Players[0].Holding);
        return m;
    }

    // The keeper catches the ball early in a dive (at full stretch he can only parry). Whether he holds on is seeded.
    static Match Caught()
    {
        for (uint seed = 1; seed <= 40; seed++)
        {
            var m = InHand(seed);
            var keeper = m.Players[0];
            keeper.Slide = Match.DiveTicks - 11; keeper.DiveDir = V.UnitY; keeper.DiveH = 1;
            m.Ball = new Ball { P = Match.DiveHands(keeper, 12), H = 1, Velocity = new V(-5, 0) };
            m.Step(new Command());
            if (keeper.Holding) return m;
        }
        throw new InvalidOperationException("no dive held the ball");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnIdleHumanKeeperPuntsUpfieldBySevenHundredAndTwentyTicks(bool dive)
    {
        var m = dive ? Caught() : Gathered();
        int gained = m.Tick;
        while (m.Carrier == 0 && m.Tick < gained + 1000) m.Step(new Command());
        Assert.True(m.Tick - gained <= 720, $"still held after {m.Tick - gained} ticks");
        Assert.True(m.Tick - gained > 600, $"released early after {m.Tick - gained} ticks");
        Assert.False(m.Players[0].Holding);
        Assert.Equal(Touch.Laces, m.Players[0].Contact);
        Assert.True(m.Ball.Velocity.X > 10 && m.Ball.Lift > 0, "the release is a punt upfield");
    }

    [Fact]
    public void AnEarlierManualKickStillWorks()
    {
        var m = Gathered();
        for (int i = 0; i < 100; i++) m.Step(new Command());
        int pressed = m.Tick;
        m.Step(new Command { Action = Act.Pass, Move = V.UnitX, Power = .3f });
        while (m.Carrier == 0 && m.Tick < pressed + 200) m.Step(new Command());
        Assert.InRange(m.Tick - pressed, 30, 45);
        Assert.Equal(Touch.Instep, m.Players[0].Contact);
        Assert.Equal(1, m.Teams[0].Attempts);
    }

    [Fact]
    public void AHumanThrowInStillWaitsForThePlayer()
    {
        var m = new Match();
        typeof(Match).GetMethod("Restart", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(m, [Phase.Throw, 0, new V(0, 34)]);
        for (int i = 0; i < 1500; i++) m.Step(new Command());
        Assert.Equal(Phase.Play, m.State);
        Assert.True(m.Carrier >= 0 && m.Players[m.Carrier].Holding);
        m.Step(new Command { Action = Act.Pass, Move = -V.UnitY });
        for (int i = 0; i < 60 && m.Teams[0].Attempts == 0; i++) m.Step(new Command());
        Assert.Equal(1, m.Teams[0].Attempts);
    }
}
