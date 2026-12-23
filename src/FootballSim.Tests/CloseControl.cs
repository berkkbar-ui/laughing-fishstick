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
        m.GiveBall(9);
        return m;
    }

    // Dribbling is a sequence of touches, not a glued ball: between touches the ball rolls free a stride ahead.
    // Turning through 90 and 180 degrees at a jog keeps possession with soft cuts; the ball never ends up behind.
    [Fact]
    public void JogTurnsKeepTheBallInFrontWithRealTouches()
    {
        var m = OpenField();
        var p = m.Players[9];
        int last = p.TouchTick, touches = 0, feet = 0;
        foreach (var dir in new[] { Vector2.UnitX, -Vector2.UnitX, Vector2.UnitY, -Vector2.UnitY })
        {
            float far = 0;
            for (int tick = 0; tick < 150; tick++)
            {
                m.Step(new Command { Move = dir });
                Assert.True(p.Id == m.Carrier, $"lost the ball turning {dir} at tick {tick}: ball {m.Ball.P} carrier at {p.P} now {m.Carrier} last {m.Last} state {m.State} kick {p.KickKind} sel {m.Selected[0]}");
                Assert.Equal(MathGame.R, m.Ball.H);
                var delta = m.Ball.P - p.P;
                far = Math.Max(far, delta.Length());
                if (p.TouchTick != last) { touches++; feet |= 1 << p.TouchFoot; last = p.TouchTick; }
                // Once the turn is made (after one second) the ball is ahead of the body.
                if (tick > 120) Assert.InRange(Vector2.Dot(delta, p.Face), .2f, 1.6f);
            }
            log.WriteLine($"{dir}: furthest {far:F2} m");
            Assert.True(far < 2.2f, $"ball ran {far:F2} m from the carrier while turning {dir}");
        }
        log.WriteLine($"{touches} touches, feet mask {feet}");
        Assert.True(touches >= 15, "a jogging dribble is made of repeated touches");
        Assert.Equal(3, feet);
    }

    // In open space a sprint pushes the ball ahead (knock-on) and the carrier runs onto it again.
    [Fact]
    public void SprintKnockOnIsRecollected()
    {
        var m = OpenField();
        var p = m.Players[9];
        float jog = 0, sprint = 0;
        int knocks = 0;
        for (int tick = 0; tick < 480; tick++)
        {
            bool fast = tick >= 120;
            m.Step(new Command { Move = Vector2.UnitX, Sprint = fast });
            Assert.Equal(p.Id, m.Carrier);
            float ahead = Vector2.Dot(m.Ball.P - p.P, p.Face);
            if (fast) sprint = Math.Max(sprint, ahead); else if (tick > 60) jog = Math.Max(jog, ahead);
            if (p.TouchTick == m.Tick && p.TouchKind == 2) knocks++;
        }
        log.WriteLine($"jog max ahead {jog:F2} m, sprint max ahead {sprint:F2} m, knock-ons {knocks}");
        Assert.True(knocks >= 1);
        Assert.True(sprint > jog + .5f);
        Assert.True(sprint < 5f);
    }

    // A carrier pressed from behind shields; a pass pressed under pressure is still released after its wind-up,
    // with no extra input latency on top of the swing itself.
    [Fact]
    public void ShieldAgainstRearPressAndReleaseAfterTheSwing()
    {
        var m = OpenField();
        m.Players[12].P = m.Players[9].P - Vector2.UnitX * .8f;
        m.Step(default(Command));
        Assert.True(m.Players[9].Shield > .3f);
        var buffer = new ActionBuffer();
        buffer.Queue(Act.Pass);
        int pressed = m.Tick, released = -1;
        for (int i = 0; i < 60 && released < 0; i++)
        {
            m.Step(new Command { Action = buffer.Read(true), Move = Vector2.UnitY });
            if (m.Teams[0].Attempts == 1) released = m.Tick;
        }
        Assert.True(released > 0, "the pass was never released");
        int swing = MathGame.WindUp(Kick.Pass, .34f);
        log.WriteLine($"pass released {released - pressed} ticks after the press (wind-up {swing})");
        Assert.InRange(released - pressed, swing - 2, swing + 6);
        Assert.Equal(-1, m.Carrier);
        Assert.True(m.Ball.Velocity.Length() > 8);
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
        for (int i = 0; i < 17; i++) Assert.Equal(Act.None, buffer.Read(false));
        Assert.Equal(action, buffer.Read(true));
        Assert.Equal(Act.None, buffer.Read(true));
        buffer.Queue(action);
        for (int i = 0; i < 18; i++) buffer.Read(false);
        Assert.Equal(Act.None, buffer.Read(true));
    }

    [Fact]
    public void TargetPreviewLeavesReplayUnchanged()
    {
        var m = OpenField();
        var copy = m.Snapshot();
        var kick = new Command { Action = Act.Pass, Move = Vector2.UnitY };
        for (int i = 0; i < 20; i++)
        {
            Assert.True(m.PreviewTarget(9, kick.Move) >= 0);
            m.Step(kick); copy.Step(kick);
            Assert.Equal(m.Ball.P, copy.Ball.P);
        }
    }
}
