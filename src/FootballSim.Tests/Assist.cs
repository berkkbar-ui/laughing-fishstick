using System.Numerics;
using Xunit.Abstractions;

namespace FootballSim.Tests;

// Assisted passing and shooting: stick direction is intent, the preview is the pass, and aim is bounded.
public class Assist(ITestOutputHelper log)
{
    private static readonly Vector2[] Mates = { new(12, 10), new(12, -10), new(-12, 2), new(14, 0), new(6, 18) };

    private static Match Carrier(uint seed, Vector2 at)
    {
        var m = new Match(seed);
        for (int i = 0; i < 240; i++) m.Step(default(Command));
        foreach (var p in m.Players)
            if (p.Id != 9) { p.P = new Vector2(p.Id * 3 - 33, p.Id < 11 ? 33 : -33); p.Velocity = default; }
        // Five outfield team-mates at known places, opponents parked out of every lane.
        for (int i = 0; i < Mates.Length; i++) { m.Players[1 + i].P = Mates[i] + at; m.Players[1 + i].Velocity = default; }
        var c = m.Players[9];
        c.P = at; c.Face = Vector2.UnitX; c.Velocity = default;
        m.Selected[0] = 9;
        m.Ball = new Ball { P = at + c.Face * .5f, H = MathGame.R };
        for (int i = 0; i < 30 && m.Carrier != 9; i++) m.Step(default(Command), default(Command));
        return m;
    }

    [Fact]
    public void StickDirectionPicksTheReceiverAndPreviewMatchesThePass()
    {
        int checkedAims = 0;
        foreach (var mate in Mates)
        {
            var m = Carrier(11, Vector2.Zero);
            Assert.Equal(9, m.Carrier);
            var target = m.Players[1 + Array.IndexOf(Mates, mate)];
            var aim = Vector2.Normalize(target.P - m.Players[9].P);
            int preview = m.PreviewTarget(9, aim);
            Assert.Equal(preview, m.PreviewTarget(9, aim));   // deterministic
            Assert.Equal(target.Id, preview);
            for (int i = 0; i < 40 && m.Receiver < 0; i++)
                m.Step(new Command { Action = Act.Pass, Move = aim }, default(Command));
            Assert.Equal(preview, m.Receiver);
            checkedAims++;
        }
        Assert.Equal(Mates.Length, checkedAims);
    }

    [Fact]
    public void PreviewDoesNotChangeMatchState()
    {
        var a = Carrier(5, Vector2.Zero); var b = Carrier(5, Vector2.Zero);
        for (int i = 0; i < 50; i++) a.PreviewTarget(9, new Vector2(DetMath.Cos(i), DetMath.Sin(i)));
        for (int i = 0; i < 300; i++)
        {
            var cmd = new Command { Move = Vector2.UnitX, Sprint = true };
            a.Step(cmd, default(Command)); b.Step(cmd, default(Command));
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
                var m = Carrier(k * 7919 + 3, new Vector2(52.5f - range, 0));
                if (m.Carrier != 9) continue;
                for (int i = 0; i < 40 && m.Ball.Velocity.Length() < 14; i++)
                    m.Step(new Command { Action = Act.Shoot, Move = new Vector2(0, stick), Power = .7f }, default(Command));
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
    public void SwitchTakesTheTeammateNearestTheBallAndNeverTheKeeper()
    {
        var m = Carrier(21, new Vector2(-20, 0));
        m.Ball = new Ball { P = new Vector2(30, 10), H = MathGame.R };
        m.GiveBall(-1);
        int next = m.NextSwitch(0);
        Assert.NotEqual(9, next);
        Assert.False(m.Players[next].Keeper);
        Assert.Equal(0, m.Players[next].Team);
        float d = Vector2.Distance(m.Players[next].P, m.Ball.P);
        foreach (var q in m.Players)
            if (q.Team == 0 && !q.Keeper && q.Id != 9) Assert.True(Vector2.Distance(q.P, m.Ball.P) >= d - 3.01f);
        m.Step(new Command { Action = Act.Switch }, default(Command));
        Assert.Equal(next, m.Selected[0]);
    }

    [Fact]
    public void SwitchInPossessionCallsATeammateRunInstead()
    {
        var m = Carrier(21, new Vector2(-20, 0));
        Assert.Equal(9, m.Carrier);
        int runs = m.Teams[0].Runs;
        m.Step(new Command { Action = Act.Switch }, default(Command));
        Assert.Equal(9, m.Selected[0]);
        Assert.Equal(runs + 1, m.Teams[0].Runs);
        var runner = m.Players.Where(p => p.Team == 0).MaxBy(p => p.RunUntil)!;
        Assert.True(runner.RunUntil > m.Tick);
        Assert.False(runner.Keeper);
        // The run goes forward, past the carrier.
        Assert.True(runner.RunTarget.X * m.Direction(0) > m.Players[9].P.X * m.Direction(0));
    }

    [Fact]
    public void FatigueSlowsSprintingGraduallyButNeverStopsAPlayer()
    {
        float Top(float stamina)
        {
            var m = new Match(3);
            var p = m.Players[4];
            p.P = Vector2.Zero; p.Velocity = default; p.Face = Vector2.UnitX;
            for (int i = 0; i < 480; i++) { p.Stamina = stamina; p.P = new Vector2(0, p.P.Y); p.Move(new Command { Move = Vector2.UnitX, Sprint = true }, new Vector2(50, 0)); }
            return p.Velocity.Length();
        }
        float fresh = Top(1), tired = Top(.3f), spent = Top(0);
        log.WriteLine($"sprint speed fresh {fresh:F2}, tired {tired:F2}, spent {spent:F2} m/s");
        Assert.True(fresh > tired * 1.02f && tired > spent);
        Assert.True(spent > fresh * .8f);
    }
}
