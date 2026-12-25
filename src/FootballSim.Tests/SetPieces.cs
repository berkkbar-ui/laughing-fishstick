using static FootballSim.Tests.Scenes;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// Free kicks, corners and penalties with someone at the controls, and how often the CPU scores from them.
public class SetPieces(ITestOutputHelper log)
{
    // A set piece for the home side, played until the referee lets it be taken.
    private static Match Given(Phase kind, V spot, uint seed = 5, Command? away = null)
    {
        var m = UnderWay(seed);
        m.Stage(kind, 0, spot);
        for (int i = 0; i < 1500 && !m.Placed; i++) m.Step(new Command(), away);
        Assert.True(m.Placed);
        return m;
    }

    // Gives one order, then holds another, until the ball has been struck. Returns the ball as it leaves the boot.
    private static Ball Take(Match m, Command order, Command then = default)
    {
        int taker = m.Last;
        m.Step(order, new Command());
        for (int i = 0; i < 400; i++)
        {
            m.Step(then, new Command());
            if (m.Players[taker].LastAction == m.Tick) return m.Ball;
        }
        throw new InvalidOperationException("The set piece was not taken");
    }

    [Fact]
    public void TheTakerWaitsForAnOrderAndAimsWithTheSticks()
    {
        var m = Given(Phase.FreeKick, new V(29, 3));
        Assert.True(m.Shooting);
        var before = m.Routine;
        for (int i = 0; i < 60; i++) m.Step(new Command { Move = V.UnitY }, new Command());
        Assert.True(m.Routine.Mark.Y > before.Mark.Y + 1.5f);
        var stand = m.Players[m.Last].P;
        for (int i = 0; i < 90; i++) m.Step(new Command { Look = V.UnitY }, new Command());
        Assert.NotEqual(before.Angle, m.Routine.Angle);
        Assert.True(V.Distance(stand, m.Players[m.Last].P) > .5f, "he walks to the new start of his run-up");
        Assert.Equal(V.Zero, m.Ball.Velocity);
        Assert.True(m.Placed);
    }

    [Fact]
    public void TheStickBendsAFreeKickDuringTheRunUp()
    {
        float left = 0, right = 0;
        for (uint seed = 1; seed <= 12; seed++)
            foreach (int side in new[] { 1, -1 })
            {
                // Half of the takers are left-footed: each foot bends the ball its own way to begin with.
                var m = Given(Phase.FreeKick, new V(29, 0), seed);
                foreach (var p in m.Players) p.Be(p.Who.Footed((int)(seed % 2)), p.Place, p.Role);
                var ball = Take(m, new Command { Action = Act.Shoot, Power = .6f }, new Command { Move = new V(0, side) });
                // Positive spin bends to the left of its flight, towards +y here.
                if (side > 0) left += ball.Spin; else right += ball.Spin;
            }
        log.WriteLine($"mean spin {left / 12:F0} to the left, {right / 12:F0} to the right");
        Assert.True(left > 0 && right < 0);
    }

    [Fact]
    public void AWallJumpsOnTimeAndABallAlongTheGroundPassesUnderIt()
    {
        var m = Given(Phase.FreeKick, new V(30, 0), away: new Command());
        int wall = Enumerable.Range(11, 11).Count(i => V.Distance(m.Players[i].P, m.Ball.P) is > 8.4f and < 10 && Math.Abs(m.Players[i].P.Y) < 3);
        Assert.InRange(wall, 3, 6);
        m.Step(new Command(), new Command { Rush = true });
        float highest = 0;
        for (int i = 0; i < 80; i++)
        {
            m.Step(new Command(), new Command());
            highest = Math.Max(highest, m.Players.Max(p => Match.Rise(p, m.Tick)));
        }
        Assert.InRange(highest, .35f, .5f);
        Assert.All(m.Players, p => Assert.Equal(0, Match.Rise(p, m.Tick)));
    }

    [Fact]
    public void ACornerComesDownAtItsMark()
    {
        double off = 0;
        int n = 0;
        for (uint seed = 1; seed <= 20; seed++)
        {
            var m = Given(Phase.Corner, new V(MathGame.End - .45f, 33.55f), seed);
            for (int i = 0; i < 20; i++) m.Step(new Command { Move = -V.UnitX }, new Command());
            var mark = m.Routine.Mark;
            var ball = Take(m, new Command { Action = Act.Cross, Power = .5f });
            while (ball.Lift > 0 || ball.H > 1.9f) ball.Step();
            off += V.Distance(ball.P, mark);
            n++;
        }
        log.WriteLine($"corners come down {off / n:F1} m from the mark");
        Assert.InRange(off / n, .1, 3.5);
    }

    [Fact]
    public void HeightAndPaceOfACornerFollowTheButton()
    {
        float Peak(Style style)
        {
            var ball = Take(Given(Phase.Corner, new V(MathGame.End - .45f, 33.55f)), new Command { Action = Act.Cross, Power = .4f, Style = style });
            float top = 0;
            for (int i = 0; i < 200; i++) { ball.Step(); top = Math.Max(top, ball.H); }
            return top;
        }
        float lofted = Peak(Style.Normal), low = Peak(Style.Low), ground = Peak(Style.Ground);
        log.WriteLine($"highest point lofted {lofted:F1} m, low {low:F1} m, along the ground {ground:F1} m");
        Assert.True(lofted > low + .8f && low > ground + .3f && ground < .5f);
    }

    [Fact]
    public void TheManInTheBoxCanBeTakenOverAndCallsForTheBall()
    {
        var m = Given(Phase.Corner, new V(MathGame.End - .45f, 33.55f));
        int taker = m.Last;
        m.Step(new Command { Action = Act.Switch }, new Command());
        int man = m.Selected[0];
        Assert.NotEqual(taker, man);
        Assert.True(m.Players[man].P.X > 30);
        m.Step(new Command { Action = Act.Cross, Power = .4f }, new Command());
        for (int i = 0; i < 300 && m.Placed; i++) m.Step(new Command(), new Command());
        Assert.False(m.Placed);
        Assert.Equal(taker, m.Last);
    }

    // Somebody who never takes his kick would keep his opponent waiting, online for ever.
    [Theory]
    [InlineData(Phase.KickOff)]
    [InlineData(Phase.Throw)]
    [InlineData(Phase.GoalKick)]
    [InlineData(Phase.Corner)]
    [InlineData(Phase.FreeKick)]
    [InlineData(Phase.Penalty)]
    [InlineData(Phase.Shootout)]
    public void NobodyCanHoldUpTheMatchByNotTakingAKick(Phase kick)
    {
        var m = UnderWay(4);
        m.Stage(kick, 0, kick switch { Phase.Corner => new(MathGame.End, MathGame.Side), Phase.Throw => new(10, MathGame.Side), Phase.GoalKick => new(-47, 5), Phase.FreeKick => new(20, 3), _ => default });
        int kicks = m.Teams[0].Kicks, taker = m.Last, waited = 0;
        while (waited < 3600 && (kick == Phase.Shootout ? m.Teams[0].Kicks == kicks : m.Last == taker && m.Players[taker].LastAction != m.Tick))
        {
            m.Step(new Command(), new Command());
            waited++;
        }
        log.WriteLine($"{kick}: taken after {waited / 120f:F0} s");
        Assert.InRange(waited, 1500, 3300);
    }

    [Fact]
    public void APenaltyGoesWhereTheStickPointsAndTooFarMisses()
    {
        float Side(float stick, float power, out float height)
        {
            float y = 0;
            height = 0;
            for (uint seed = 1; seed <= 16; seed++)
            {
                var m = UnderWay(seed);
                m.Stage(Phase.Penalty, 0, default);
                for (int i = 0; i < 60; i++) m.Step(new Command(), new Command());
                int taker = m.Last;
                m.Step(new Command { Action = Act.Shoot, Power = power }, new Command());
                for (int i = 0; i < 400 && m.Players[taker].LastAction != m.Tick; i++) m.Step(new Command { Move = new V(0, stick) }, new Command());
                var at = AtGoal(m.Ball);
                y += at.Y / 16;
                height += at.H / 16;
            }
            return y;
        }
        float half = Side(.6f, .5f, out float low), full = Side(1, .5f, out _), other = Side(-.6f, .95f, out float high);
        log.WriteLine($"stick .6: {half:F1} m, stick 1: {full:F1} m, stick -.6: {other:F1} m; height {low:F1} and {high:F1} m");
        Assert.InRange(half, 1.6f, MathGame.Post);
        Assert.True(full > MathGame.Post);
        Assert.InRange(other, -MathGame.Post, -1.6f);
        Assert.True(high > low + .8f);
    }

    [Fact]
    public void APenaltyTheComputerTakesForSomebodyWhoWaitsGoesWhereItWouldForItsOwnMan()
    {
        float Wide(Command? home)
        {
            float wide = 0;
            for (uint seed = 1; seed <= 24; seed++)
            {
                var m = UnderWay(seed);
                m.Stage(Phase.Penalty, 0, default);
                int taker = m.Last;
                for (int i = 0; i < 2800 && m.Players[taker].LastAction != m.Tick; i++) m.Step(home, new Command());
                Assert.Equal(m.Tick, m.Players[taker].LastAction);
                wide += Math.Abs(AtGoal(m.Ball).Y) / 24;
            }
            return wide;
        }
        float own = Wide(null), idle = Wide(new Command());
        log.WriteLine($"{own:F2} m from the middle for its own man, {idle:F2} m for somebody who waits");
        Assert.InRange(idle, own - .4f, own + .4f);
    }

    [Fact]
    public void AKeeperAtTheControlsDivesWhereHeIsTold()
    {
        int right = 0, wrong = 0;
        for (uint seed = 1; seed <= 24; seed++)
            foreach (int side in new[] { 1, -1 })
            {
                var m = UnderWay(seed);
                m.Stage(Phase.Penalty, 0, default);
                for (int i = 0; i < 60; i++) m.Step(new Command(), new Command());
                int taker = m.Last, saves = m.Teams[1].Saves;
                m.Step(new Command { Action = Act.Shoot, Power = .45f }, new Command());
                bool struck = false;
                for (int i = 0; i < 700 && m.State == Phase.Penalty; i++)
                {
                    float near = V.Distance(m.Players[taker].P, m.Ball.P);
                    m.Step(new Command { Move = new V(0, .5f) }, new Command { Look = !struck && near < 1.25f ? new V(0, side) : default });
                    struck |= m.Players[taker].LastAction == m.Tick;
                }
                if (m.Teams[1].Saves > saves) { if (side > 0) right++; else wrong++; }
            }
        log.WriteLine($"24 penalties half way to one side: {right} saved diving there, {wrong} diving the other way");
        Assert.True(right >= 8 && wrong <= 2);
    }

    [Fact]
    public void CpuPenaltiesGoInAboutThreeTimesOutOfFour()
    {
        int goals = 0, kicks = 0;
        var gate = new object();
        Parallel.For(0, 2000, i =>
        {
            var m = new Match((uint)(i * 13 + 5));
            while (m.State != Phase.Play) m.Step();
            m.Stage(Phase.Penalty, i % 2, default);
            for (int t = 0; t < 1200 && m.State == Phase.Penalty; t++) m.Step();
            lock (gate) { kicks++; goals += m.State == Phase.Goal ? 1 : 0; }
        });
        log.WriteLine($"{goals} of {kicks} penalties scored");
        Assert.InRange(goals / (double)kicks, .7, .85);
    }

    [Fact]
    public void AShootoutRemembersWhichKicksWentIn()
    {
        var m = new Match(3, halfSeconds: 60) { State = Phase.Play };
        m.Stage(Phase.Shootout, 0, default);
        for (int i = 0; i < 60000 && m.State == Phase.Shootout; i++) m.Step();
        Assert.Equal(Phase.Finished, m.State);
        foreach (var t in m.Teams)
        {
            Assert.InRange(t.Kicks, 3, 20);
            Assert.Equal(t.Penalties, System.Numerics.BitOperations.PopCount(t.Converted));
            Assert.Equal(0u, t.Converted >> t.Kicks);
        }
        Assert.NotEqual(m.Teams[0].Penalties, m.Teams[1].Penalties);
    }
}
