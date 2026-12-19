using System.Numerics;
using Xunit.Abstractions;

namespace FootballSim.Tests;

public class CloseControl(ITestOutputHelper log)
{
    private static Match OpenField()
    {
        var m = new Match(7);
        for (int i = 0; i < 240; i++) m.Step(default(Command));
        foreach (var player in m.Players)
            if (player.Id != 9) player.P = new Vector2(player.Id * 2 - 22, 32);
        return m;
    }

    [Fact]
    public void PivotAndSprintStayInFront()
    {
        var m = OpenField();
        var p = m.Players[9];
        float min = 1, jog = 0, sprint = 0;
        foreach (var dir in new[] { Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY, -Vector2.UnitY })
        {
            for (int tick = 0; tick < 125; tick++)
            {
                var fast = tick >= 78;
                m.Step(new Command { Move = dir, Sprint = fast });
                var delta = m.Ball.P - p.P;
                float forward = Vector2.Dot(delta,p.Face);
                min = Math.Min(forward,min);
                if (fast) sprint = Math.Max(sprint,forward);
                else jog = Math.Max(jog,forward);
                Assert.Equal(p.Id,m.Carrier);
                Assert.InRange(forward,.44f,.76f);
                Assert.InRange(delta.Length(),.44f,.76f);
                Assert.Equal(MathGame.R,m.Ball.H);
            }
        }
        log.WriteLine($"Pocket min {min:F3} m, max jog {jog:F3} m, max sprint {sprint:F3} m");
        Assert.True(sprint > jog + .05f);
    }

    [Fact]
    public void ShieldAgainstRearPressAndReleaseOnContact()
    {
        var m = OpenField();
        m.Players[12].P = m.Players[9].P - Vector2.UnitX*.8f;
        m.Step(default(Command));
        Assert.True(m.Players[9].Shield > .3f);
        var buffer = new ActionBuffer();
        buffer.Queue(Act.Pass);
        int wait = m.Players[9].Cooldown;
        Assert.InRange(wait,1,ActionBuffer.Lifetime);
        for (int i = 0; i < wait; i++)
        {
            m.Step(new Command { Action = buffer.Read(true), Move = Vector2.UnitY });
            Assert.Equal(i == wait-1 ? 1 : 0, m.Teams[0].Attempts);
        }
        Assert.Equal(-1,m.Carrier);
        Assert.True(m.Ball.Velocity.Length()>8);
    }

    [Theory]
    [InlineData(Act.Pass)]
    [InlineData(Act.Through)]
    [InlineData(Act.Cross)]
    [InlineData(Act.Shoot)]
    [InlineData(Act.Tackle)]
    [InlineData(Act.Switch)]
    public void BufferExpiresAt150Milliseconds(Act action)
    {
        var buffer = new ActionBuffer();
        buffer.Queue(action);
        for (int i = 0; i < 17; i++) Assert.Equal(Act.None,buffer.Read(false));
        Assert.Equal(action,buffer.Read(true));
        Assert.Equal(Act.None,buffer.Read(true));
        buffer.Queue(action);
        for (int i = 0; i < 18; i++) buffer.Read(false);
        Assert.Equal(Act.None,buffer.Read(true));
    }

    [Fact]
    public void TargetPreviewLeavesReplayUnchanged()
    {
        var m = OpenField();
        var copy = m.Snapshot();
        var kick = new Command { Action = Act.Pass, Move = Vector2.UnitY };
        for (int i = 0; i < 20; i++)
        {
            Assert.True(m.PreviewTarget(9,kick.Move)>=0);
            m.Step(kick); copy.Step(kick);
            Assert.Equal(m.Ball.P,copy.Ball.P);
        }
    }
}
