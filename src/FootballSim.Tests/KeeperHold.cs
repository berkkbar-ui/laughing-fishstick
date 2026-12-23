using System.Reflection;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// A keeper may hold the ball for six seconds (720 ticks). A human who does nothing has it punted for him.
public class KeeperHold
{
    static Match Scene(uint seed)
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
        var m = Scene(3);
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
            var m = Scene(seed);
            var keeper = m.Players[0];
            keeper.Slide = Match.DiveTicks - 11; keeper.DiveSide = 1; keeper.DiveH = 1;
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
