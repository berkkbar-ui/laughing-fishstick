using Xunit.Abstractions;
using static FootballSim.Tests.Scenes;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// Switching, runs, transitions, shape and fatigue.
public class Teamwork(ITestOutputHelper log)
{
    [Fact]
    public void SwitchTakesTheTeammateNearestTheBallAndNeverTheKeeper()
    {
        var m = Carrier(21, new V(-20, 0));
        m.Ball = new Ball { P = new V(30, 10), H = MathGame.R };
        m.GiveBall(-1);
        int next = m.NextSwitch(0);
        Assert.NotEqual(9, next);
        Assert.False(m.Players[next].Keeper);
        Assert.Equal(0, m.Players[next].Team);
        float d = V.Distance(m.Players[next].P, m.Ball.P);
        foreach (var q in m.Players)
            if (q.Team == 0 && !q.Keeper && q.Id != 9) Assert.True(V.Distance(q.P, m.Ball.P) >= d - 3.01f);
        m.Step(new Command { Action = Act.Switch }, new Command());
        Assert.Equal(next, m.Selected[0]);
    }

    [Fact]
    public void SwitchInPossessionCallsATeammateRunInstead()
    {
        var m = Carrier(21, new V(-20, 0));
        Assert.Equal(9, m.Carrier);
        // The same moment without the order: the team may send a man of its own accord in that very tick.
        var other = Carrier(21, new V(-20, 0));
        other.Step(new Command(), new Command());
        m.Step(new Command { Action = Act.Switch }, new Command());
        Assert.Equal(9, m.Selected[0]);
        Assert.Equal(other.Teams[0].Runs + 1, m.Teams[0].Runs);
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
            p.P = V.Zero; p.Velocity = default; p.Face = V.UnitX;
            for (int i = 0; i < 480; i++) { p.Stamina = stamina; p.P = new V(0, p.P.Y); p.Move(new Command { Move = V.UnitX, Sprint = true }, new V(50, 0)); }
            return p.Velocity.Length();
        }
        float fresh = Top(1), tired = Top(.3f), spent = Top(0);
        log.WriteLine($"sprint speed fresh {fresh:F2}, tired {tired:F2}, spent {spent:F2} m/s");
        Assert.True(fresh > tired * 1.02f && tired > spent);
        Assert.True(spent > fresh * .8f);
    }

    [Fact]
    public void SwitchSurvivesThink()
    {
        var m = new Match { State = Phase.Play, Tick = 8, Last = 11, Ball = new Ball { P = new V(45, 20), H = .11f } };
        m.Step(new Command { Action = Act.Switch }); int id = m.Selected[0];
        m.Players[id].P = new V(-40, 0); m.Step(new Command()); Assert.Equal(id, m.Selected[0]);
    }

    [Fact]
    public void Transition()
    {
        int completed = 0;
        float gain = 0;
        for (int i = 0; i < 60; i++)
        {
            var m = Scene(i, -10, 0);
            m.Players[10].P = new V(1, i % 9 - 4);
            m.Players[12].P = new V(9, i % 11 - 5);
            if (i % 3 == 0)
                m.Players[13].P = new V(-3, i % 5 - 2);
            m.Step(new Command { Action = Act.Through, Move = V.UnitX });
            for (int j = 0; j < 360 && m.Last == 9; j++)
                m.Step();
            gain += 10 + m.Ball.P.X;
            completed += m.Teams[0].Completed;
        }

        log.WriteLine($"Through counter completed {completed}/60 mean advance {gain / 60:F1} m");
        Assert.InRange(completed, 20, 59);
        // The pass is a timed strike (about a sixth of a second of wind-up), so the counter gains a little less
        // ground than the old instantaneous kick did; it must still move the ball well forward on average.
        Assert.True(gain > 480);
    }

    [Fact]
    public void Recovery()
    {
        var m = Scene(15, 31, 8);
        var outfield = m.Players.Skip(12).ToArray();
        for (int i = 0; i < 10; i++)
            outfield[i].P = new V(i - 6, i * 5 - 23);
        for (int j = 0; j < 600; j++)
            m.Step(new Command());
        float depth = outfield.Max(p => p.P.X) - outfield.Min(p => p.P.X);
        float mean = outfield.Average(p => p.P.X);
        log.WriteLine($"After 5s recovery mean x {mean:F1} m block depth {depth:F1} m");
        Assert.True(mean > 15 && depth < 34);
    }

    [Fact]
    public void LocalActions()
    {
        var m = Scene(8, 12, 0);
        m.Players[12].P = new V(14, 1);
        var before = m.Selected[1];
        m.Step(new Command { Action = Act.Shoot }, new Command { Action = Act.Switch });
        // The switch is immediate; the shot is struck when the wind-up reaches the ball.
        Assert.NotEqual(before, m.Selected[1]);
        Assert.Equal(0, m.Teams[0].Shots);
        Assert.True(m.Players[9].Kicking(m.Tick));
        for (int i = 0; i < 60 && m.Teams[0].Shots == 0; i++) m.Step(new Command(), new Command());
        Assert.Equal(1, m.Teams[0].Shots);
    }
}
