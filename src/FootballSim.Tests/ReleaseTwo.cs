using V = System.Numerics.Vector2;
namespace FootballSim.Tests;

public class ReleaseTwo
{
    [Fact]
    public void TapeCoversTenSeconds()
    {
        Assert.Equal(120 * 10, Match.ReplaySamples);
        Assert.Equal(.6f, Match.ReplayRate, 4);
    }
    [Fact]
    public void ManualPassDoesNotAdvertiseAReceiver()
    {
        var m = new Match();
        for (int i = 0; i < 240; i++) m.Step(new Command());
        Assert.Equal(-1, m.PreviewTarget(9, V.UnitX, 1, FootballSim.Assist.Manual));
        Assert.True(m.PreviewTarget(9, V.UnitX, .3f, FootballSim.Assist.Assisted) >= 0);
    }
    [Fact]
    public void SlideCannotBeTrappedByVictimOnSameTick()
    {
        var m = new Match();
        for (int i = 0; i < 240; i++) m.Step(new Command());
        m.GiveBall(12);
        var p = m.Players[9];
        var o = m.Players[12];
        o.P = default; o.Face = V.UnitX;
        p.P = new V(2.75f, 0); p.Face = -V.UnitX; p.Velocity = p.Face * 7;
        m.Ball = new Ball { P = new V(.45f, 0), H = MathGame.R };
        for (int t = 0; t < 50; t++)
        {
            m.Step(new Command { Action = t == 0 ? Act.Tackle : Act.None, Sprint = true, Move = -V.UnitX }, new Command());
            if (p.LastAction == m.Tick && p.Contact == Touch.Tackle)
            {
                Assert.NotEqual(12, m.Carrier);
                Assert.True(o.Cooldown > 0);
                return;
            }
        }
        Assert.Fail("Slide never reached the ball");
    }
}
