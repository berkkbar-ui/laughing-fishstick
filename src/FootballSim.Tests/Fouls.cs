using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// What the referee does with a foul: advantage, free kick or penalty.
public class Fouls
{
    static readonly Command Run = new() { Move = V.UnitX };

    // Home 9 carries the ball toward +X at the given speed with away 12 sliding through him from behind.
    // The slide is past the ages at which the boot can win the ball, so the first step is always a foul.
    static Match SlideFoul(float x, float speed)
    {
        var m = new Match { State = Phase.Play };
        foreach (var p in m.Players) { p.P = new V(p.Id * 2 - 42, p.Team == 0 ? 31 : -31); p.Velocity = default; }
        var victim = m.Players[9];
        victim.P = new V(x, 0); victim.Face = V.UnitX; victim.Velocity = V.UnitX * speed;
        var slider = m.Players[12];
        slider.P = new V(x - .7f, 0); slider.Face = V.UnitX; slider.Velocity = V.UnitX * speed; slider.Slide = 15;
        m.Ball = new Ball { P = new V(x + .9f, 0), H = MathGame.R, Velocity = V.UnitX * speed };
        m.GiveBall(9);
        return m;
    }

    [Fact]
    public void AdvantageIsPlayedForAVictimRunningAtGoal()
    {
        var m = SlideFoul(0, 5);
        var victim = m.Players[9];
        float ball = m.Ball.P.X;
        m.Step(Run);
        Assert.Equal(1, m.Teams[1].Fouls);
        Assert.Equal(Phase.Play, m.State);
        Assert.True(m.Advantage);
        Assert.Equal(9, m.Carrier);
        Assert.True(victim.Velocity.X > 4.5f, $"victim slowed to {victim.Velocity.X:F2} m/s");
        Assert.True(victim.FallTick < 0, "victim was knocked down");
        Assert.True(m.Ball.P.X > ball + .02f, "the rest of the tick must still move the ball");

        // Nobody on the other team plays the ball: the window closes and the match goes on.
        for (int i = 0; i < 100; i++) m.Step(Run);
        Assert.False(m.Advantage);
        Assert.Equal(Phase.Play, m.State);
        m.GiveBall(13);
        m.Step();
        Assert.Equal(Phase.Play, m.State);
    }

    [Fact]
    public void PlayReturnsForTheFreeKickWhenTheOtherTeamTouchesTheBall()
    {
        var m = SlideFoul(0, 5);
        m.Step(Run);
        for (int i = 0; i < 20; i++) m.Step(Run);
        Assert.True(m.Advantage);
        Assert.True(m.Ball.P.X > 1.2f);
        m.GiveBall(13);
        m.Step(Run);
        Assert.Equal(Phase.FreeKick, m.State);
        Assert.False(m.Advantage);
        Assert.Equal(0, m.Last / 11);
        Assert.InRange(m.Ball.P.X, -.1f, .1f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(2f)]
    public void ASlowVictimGetsTheFreeKickAtOnce(float speed)
    {
        var m = SlideFoul(0, speed);
        m.Step(Run);
        Assert.Equal(Phase.FreeKick, m.State);
        Assert.False(m.Advantage);
        Assert.Equal(0, m.Last / 11);
    }

    [Fact]
    public void AFoulInTheBoxIsAPenaltyEvenAtSpeedAndEndsAnyAdvantage()
    {
        var m = SlideFoul(34, 5);
        m.Step(Run);
        Assert.True(m.Advantage);
        for (int i = 0; i < 60 && m.Players[9].P.X < 36.5f; i++) m.Step(Run);
        Assert.True(m.Advantage);
        var slider = m.Players[13];
        slider.P = m.Players[9].P - new V(.7f, 0); slider.Face = V.UnitX; slider.Velocity = m.Players[9].Velocity; slider.Slide = 15;
        m.Step(Run);
        Assert.Equal(Phase.Penalty, m.State);
        Assert.Equal(0, m.PenaltyTeam);
        Assert.False(m.Advantage, "an old advantage must not interrupt play after the penalty");
    }
}
