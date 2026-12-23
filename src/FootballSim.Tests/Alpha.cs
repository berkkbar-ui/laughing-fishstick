using V = System.Numerics.Vector2;
using System.Reflection;
namespace FootballSim.Tests;

public class Alpha
{
    static void Invoke(Match m, string name, params object[] args) =>
        typeof(Match).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(m, args);
    [Fact]
    public void PreviewIsReadOnlyThroughKick()
    {
        var m = new Match(); for (int i = 0; i < 240; i++) m.Step(new Command());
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
    public void CpuSlides()
    {
        // CPU defenders slide only when the boot is predicted to reach the ball first, so a slide is a rarer,
        // deliberate event: at least one must happen across three short matches.
        for (uint seed = 1; seed <= 3; seed++)
        {
            var m = new Match(seed, halfSeconds: 180);
            for (int t = 0; t < 43200; t++) { m.Step(); if (m.Players.Any(p => !p.Keeper && p.Slide > 0)) return; }
        }
        Assert.Fail("No committed challenge");
    }
    [Fact]
    public void CountSlideOnce()
    {
        var m = new Match(2) { State = Phase.Play, Tick = 321 };
        var p = m.Players[1]; p.P = V.Zero; p.Face = V.UnitX; p.Velocity = V.UnitX * 6; m.Selected[0] = 1;
        m.Ball = new Ball { P = new V(6, 0), H = .11f };
        for (int i = 0; i < 60; i++) m.Step(new Command { Sprint = true, Action = i == 0 ? Act.Tackle : Act.None });
        Assert.Equal(1, m.Teams[0].Tackles);
    }
    [Theory]
    [InlineData(36, Phase.Penalty)]
    [InlineData(35, Phase.FreeKick)]
    public void BoxDecision(float x, Phase result)
    {
        var m = new Match() { State = Phase.Play }; var p = m.Players[9]; p.P = new V(x, 0);
        m.Ball = new Ball { P = p.P, H = .11f };
        Invoke(m, "Receive", p, new Command(), true);
        m.Players[12].Slide = 15; m.Players[12].P = p.P - new V(.7f, 0); m.Players[12].Face = V.UnitX;
        Invoke(m, "Foul"); Assert.Equal(result, m.State);
    }
    [Fact]
    public void HumanMustShoot()
    {
        var m = new Match { State = Phase.Shootout }; Invoke(m, "SetPenalty");
        for (int i = 0; i < 500; i++) m.Step(new Command());
        Assert.Equal(0, m.Teams[0].Kicks); Assert.Equal(V.Zero, m.Ball.Velocity);
        // The penalty is a timed strike: wind-up, then the boot meets the ball.
        m.Step(new Command { Action = Act.Shoot });
        for (int i = 0; i < 80 && m.Ball.Velocity.X <= 0; i++) m.Step(new Command());
        Assert.True(m.Ball.Velocity.X > 0);
    }
    [Theory]
    [InlineData(Phase.Play, true)]
    [InlineData(Phase.Throw, false)]
    [InlineData(Phase.GoalKick, false)]
    [InlineData(Phase.Corner, false)]
    public void OffsideThirdRunner(Phase origin, bool whistle)
    {
        var m = new Match(); Invoke(m, "Restart", origin, 0, V.Zero); m.State = Phase.Play;
        foreach (var p in m.Players) p.P = new V(10, p.Id);
        m.Players[9].P = V.Zero; m.Players[7].P = new V(7, 0); m.Players[10].P = new V(30, 0);
        var passer = m.Players[9];
        m.GiveBall(9);
        passer.KickHuman = true; passer.KickAim = V.UnitX; passer.KickPower = .34f; passer.KickAssist = global::FootballSim.Assist.Assisted;
        Invoke(m, "LaunchBall", passer, Kick.Pass);
        Assert.NotEqual(10, m.Receiver);
        Invoke(m, "Receive", m.Players[10], new Command(), true);
        Assert.Equal(whistle, m.State == Phase.FreeKick);
    }
    [Fact]
    public void OwnGoal()
    {
        var m = new Match { State = Phase.Play, Last = 12, Ball = new Ball { P = new V(52.6f, 0), H = .11f, Velocity = new V(20, 0) } };
        m.Step(); Assert.True(m.OwnGoal); Assert.Equal(0, m.ScoringTeam); Assert.Equal(1, m.Teams[0].Goals);
    }
    [Fact]
    public void SwitchSurvivesThink()
    {
        var m = new Match { State = Phase.Play, Tick = 8, Last = 11, Ball = new Ball { P = new V(45, 20), H = .11f } };
        m.Step(new Command { Action = Act.Switch }); int id = m.Selected[0];
        m.Players[id].P = new V(-40, 0); m.Step(new Command()); Assert.Equal(id, m.Selected[0]);
    }
    [Fact] public void PeriodTitles() { Assert.Equal("EXTRA TIME", new Match { Period = 1 }.IntervalTitle); Assert.Equal("EXTRA TIME BREAK", new Match { Period = 2 }.IntervalTitle); }
    [Fact] public void ReplayRateMatchesTape() => Assert.Equal(Match.ReplaySamples, Match.ReplayLength * Match.ReplayRate, 3);
}
