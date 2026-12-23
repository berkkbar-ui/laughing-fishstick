using Xunit.Abstractions;
using static FootballSim.Tests.Scenes;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// Stick direction is intent, the preview is the pass, and shot aim is bounded.
public class Passing(ITestOutputHelper log)
{
    [Fact]
    public void StickDirectionPicksTheReceiverAndPreviewMatchesThePass()
    {
        int checkedAims = 0;
        foreach (var mate in Mates)
        {
            var m = Carrier(11, V.Zero);
            Assert.Equal(9, m.Carrier);
            var target = m.Players[1 + Array.IndexOf(Mates, mate)];
            var aim = V.Normalize(target.P - m.Players[9].P);
            int preview = m.PreviewTarget(9, aim);
            Assert.Equal(preview, m.PreviewTarget(9, aim));   // deterministic
            Assert.Equal(target.Id, preview);
            for (int i = 0; i < 40 && m.Receiver < 0; i++)
                m.Step(new Command { Action = Act.Pass, Move = aim }, new Command());
            Assert.Equal(preview, m.Receiver);
            checkedAims++;
        }
        Assert.Equal(Mates.Length, checkedAims);
    }

    [Fact]
    public void PreviewDoesNotChangeMatchState()
    {
        var a = Carrier(5, V.Zero); var b = Carrier(5, V.Zero);
        for (int i = 0; i < 50; i++) a.PreviewTarget(9, new V(DetMath.Cos(i), DetMath.Sin(i)));
        for (int i = 0; i < 300; i++)
        {
            var cmd = new Command { Move = V.UnitX, Sprint = true };
            a.Step(cmd, new Command()); b.Step(cmd, new Command());
        }
        Assert.Equal(a.Ball.P, b.Ball.P);
        Assert.Equal(a.Players[3].P, b.Players[3].P);
    }

    [Theory]
    [InlineData(12f)]
    [InlineData(20f)]
    public void ShotAimMovesTheBallToTheChosenSideOfTheGoal(float range)
    {
        int onFrame = 0, framed = 0, total = 0;
        float Mean(float stick)
        {
            float sum = 0; int n = 0; onFrame = 0;
            for (uint k = 1; k <= 60; k++)
            {
                var m = Carrier(k * 7919 + 3, new V(52.5f - range, 0));
                if (m.Carrier != 9) continue;
                for (int i = 0; i < 40 && m.Ball.Velocity.Length() < 14; i++)
                    m.Step(new Command { Action = Act.Shoot, Move = new V(0, stick), Power = .7f }, new Command());
                var v = m.Ball.Velocity; int dir = m.Direction(0);
                float t = (MathGame.End * dir - m.Ball.P.X) / v.X;
                float y = m.Ball.P.Y + v.Y * t; sum += y; n++; if (DetMath.Abs(y) < MathGame.Post) onFrame++;
            }
            framed += onFrame; total += n; return sum / n;
        }
        float left = Mean(-1), right = Mean(1);
        log.WriteLine($"range {range}: stick -1 -> {left:F2} m, +1 -> {right:F2} m at the goal line");
        log.WriteLine($"on frame {framed}/{total}");
        Assert.True(framed >= total * (range < 15 ? .5 : .3), "assisted aim should keep most shots on frame");
        Assert.True(right - left > 3.5f, "aim should separate the two sides");
        Assert.InRange(left, -4.5f, -1); Assert.InRange(right, 1, 4.5f);
    }

    [Fact]
    public void PreviewIsReadOnlyThroughKick()
    {
        var m = UnderWay();
        var b = m.Snapshot();
        for (int i = 0; i < 48; i++)
        {
            var c = new Command { Action = i >= 6 ? Act.Pass : Act.None, Move = V.UnitX, Power = .34f };
            b.PreviewTarget(9, V.UnitX); b.PreviewTarget(9, V.UnitY); m.Step(c); b.Step(c);
            Assert.Equal(m.Receiver, b.Receiver);
        }
        Assert.True(m.Receiver >= 0);
    }

    [Fact]
    public void ManualPassDoesNotAdvertiseAReceiver()
    {
        var m = UnderWay();
        Assert.Equal(-1, m.PreviewTarget(9, V.UnitX, 1, Assist.Manual));
        Assert.True(m.PreviewTarget(9, V.UnitX, .3f, Assist.Assisted) >= 0);
    }
}
