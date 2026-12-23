using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// A human's first touch follows the stick however the ball came loose.
public class FirstTouch
{
    // Away 12 loses control of the ball beside home 9, whose stick points along Y.
    static float TouchDirection(float fromCarrier, float stick)
    {
        var m = new Match(5) { State = Phase.Play, Tick = 501 };
        foreach (var p in m.Players) { p.P = new V(p.Id * 2 - 42, p.Team == 0 ? 31 : -31); p.Velocity = default; }
        m.Players[12].P = new V(fromCarrier, 0); m.Players[12].Face = -V.UnitX;
        m.Players[9].P = new V(-.4f, 0); m.Players[9].Face = V.UnitX;
        m.Ball = new Ball { P = default, H = MathGame.R };
        m.GiveBall(12);
        m.Selected[0] = 9;
        m.Step(new Command { Move = new V(0, stick) }, new Command());
        Assert.Equal(9, m.Carrier);
        return m.Ball.Velocity.Y;
    }

    [Theory]
    [InlineData(.9f)] // nicked off the carrier's toe
    [InlineData(4f)]  // run out of the carrier's reach
    public void FollowsTheStickWhenADribblerLosesTheBall(float fromCarrier)
    {
        Assert.True(TouchDirection(fromCarrier, 1) > 1);
        Assert.True(TouchDirection(fromCarrier, -1) < -1);
    }
}
