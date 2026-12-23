using Xunit.Abstractions;
using static FootballSim.Tests.Scenes;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// Possession is a series of touches: first touch, close control, shielding and pressure.
public class Dribbling(ITestOutputHelper log)
{
    private static Match OpenField()
    {
        var m = UnderWay(7);
        foreach (var player in m.Players)
            if (player.Id != 9) player.P = new V(player.Id * 2 - 22, 32);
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
        foreach (var dir in new[] { V.UnitX, -V.UnitX, V.UnitY, -V.UnitY })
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
                if (tick > 120) Assert.InRange(V.Dot(delta, p.Face), .2f, 1.6f);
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
            m.Step(new Command { Move = V.UnitX, Sprint = fast });
            Assert.Equal(p.Id, m.Carrier);
            float ahead = V.Dot(m.Ball.P - p.P, p.Face);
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
        m.Players[12].P = m.Players[9].P - V.UnitX * .8f;
        m.Step(new Command());
        Assert.True(m.Players[9].Shield > .3f);
        var buffer = new ActionBuffer();
        buffer.Queue(Act.Pass);
        int pressed = m.Tick, released = -1;
        for (int i = 0; i < 60 && released < 0; i++)
        {
            m.Step(new Command { Action = buffer.Read(true), Move = V.UnitY });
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
        var kick = new Command { Action = Act.Pass, Move = V.UnitY };
        for (int i = 0; i < 20; i++)
        {
            Assert.True(m.PreviewTarget(9, kick.Move) >= 0);
            m.Step(kick); copy.Step(kick);
            Assert.Equal(m.Ball.P, copy.Ball.P);
        }
    }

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

    [Fact]
    public void DribbleTouchesFollowTheStride()
    {
        // A dribble touch is played by a foot in its swing, never by the planted foot.
        var m = new Match(5, halfSeconds: 180);
        int touches = 0, planted = 0;
        var last = new int[22];
        while (m.State != Phase.Finished)
        {
            m.Step();
            if (m.Carrier < 0) continue;
            var p = m.Players[m.Carrier];
            if (p.TouchTick != m.Tick || p.TouchKind == 3 || last[p.Id] == m.Tick) continue;
            last[p.Id] = m.Tick;
            if (p.Velocity.Length() < 2) continue;
            touches++;
            float phase = p.FootPhase(p.TouchFoot);
            if (phase < .3f) planted++;
        }
        log.WriteLine($"{touches} running touches, {planted} with a foot in early stance");
        Assert.True(touches > 100);
        Assert.True(planted / (double)touches < .1);
    }
}
