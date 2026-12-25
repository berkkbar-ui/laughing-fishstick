using System.Reflection;
using static FootballSim.Tests.Scenes;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// Fouls, advantage, penalties, offside, goals and restarts.
public class Refereeing
{
    static readonly Command Run = new() { Move = V.UnitX };

    // Home 9 carries the ball toward +X at the given speed with away 12 sliding through him from behind.
    // The slide is past the ages at which the boot can win the ball, so the first step is always a foul.
    static Match SlideFoul(float x, float speed)
    {
        var m = new Match { State = Phase.Play };
        foreach (var p in m.Players) { p.P = new V(p.Id * 2 - 42, p.Team == 0 ? 31 : -31); p.Velocity = default; }
        var victim = m.Players[9];
        victim.P = new V(x, 0); victim.Face = V.UnitX; victim.Velocity = V.UnitX * speed;
        var slider = m.Players[12];
        slider.P = new V(x - .7f, 0); slider.Face = V.UnitX; slider.Velocity = V.UnitX * speed; slider.Slide = 15;
        m.Ball = new Ball { P = new V(x + .9f, 0), H = MathGame.R, Velocity = V.UnitX * speed };
        m.GiveBall(9);
        return m;
    }

    [Fact]
    public void AdvantageIsPlayedForAVictimRunningAtGoal()
    {
        var m = SlideFoul(0, 5);
        var victim = m.Players[9];
        float ball = m.Ball.P.X;
        var told = new List<Moment>();
        m.Happened += e => told.Add(e.Kind);
        m.Step(Run);
        Assert.Equal(1, m.Teams[1].Fouls);
        // The slide from behind is a booking, and everybody hears of it although play goes on.
        Assert.Equal(1, m.Players[12].Bookings);
        Assert.Equal([Moment.Yellow], told);
        Assert.Equal(Phase.Play, m.State);
        Assert.True(m.Advantage);
        Assert.Equal(9, m.Carrier);
        Assert.True(victim.Velocity.X > 4.5f, $"victim slowed to {victim.Velocity.X:F2} m/s");
        Assert.True(victim.FallTick < 0, "victim was knocked down");
        Assert.True(m.Ball.P.X > ball + .02f, "the rest of the tick must still move the ball");

        // Nobody on the other team plays the ball: the window closes and the match goes on.
        for (int i = 0; i < 100; i++) m.Step(Run);
        Assert.False(m.Advantage);
        Assert.Equal(Phase.Play, m.State);
        m.GiveBall(13);
        m.Step();
        Assert.Equal(Phase.Play, m.State);
    }

    [Fact]
    public void PlayReturnsForTheFreeKickWhenTheOtherTeamTouchesTheBall()
    {
        var m = SlideFoul(0, 5);
        m.Step(Run);
        for (int i = 0; i < 20; i++) m.Step(Run);
        Assert.True(m.Advantage);
        Assert.True(m.Ball.P.X > 1.2f);
        m.GiveBall(13);
        m.Step(Run);
        Assert.Equal(Phase.FreeKick, m.State);
        Assert.False(m.Advantage);
        Assert.Equal(0, m.Last / 11);
        Assert.InRange(m.Ball.P.X, -.1f, .1f);
    }

    [Theory]
    [InlineData(0f)]
    [InlineData(2f)]
    public void ASlowVictimGetsTheFreeKickAtOnce(float speed)
    {
        var m = SlideFoul(0, speed);
        m.Step(Run);
        Whistle(m);
        Assert.Equal(Phase.FreeKick, m.State);
        Assert.False(m.Advantage);
        Assert.Equal(0, m.Last / 11);
    }

    [Fact]
    public void AFoulInTheBoxIsAPenaltyEvenAtSpeedAndEndsAnyAdvantage()
    {
        var m = SlideFoul(34, 5);
        m.Step(Run);
        Assert.True(m.Advantage);
        for (int i = 0; i < 60 && m.Players[9].P.X < 36.5f; i++) m.Step(Run);
        Assert.True(m.Advantage);
        var slider = m.Players[13];
        slider.P = m.Players[9].P - new V(.7f, 0); slider.Face = V.UnitX; slider.Velocity = m.Players[9].Velocity; slider.Slide = 15;
        m.Step(Run);
        Whistle(m);
        Assert.Equal(Phase.Penalty, m.State);
        Assert.Equal(0, m.PenaltyTeam);
        Assert.False(m.Advantage, "an old advantage must not interrupt play after the penalty");
    }

    // An away player lunges through the back of home 9 and misses the ball. Whether a clip is a foul is seeded.
    static Match StandingFoul(float speed, int id = 12)
    {
        for (uint seed = 1; seed <= 40; seed++)
        {
            var m = new Match(seed) { State = Phase.Play, Tick = 500 };
            foreach (var p in m.Players) { p.P = new V(p.Id * 2 - 42, p.Team == 0 ? 31 : -31); p.Velocity = default; }
            var victim = m.Players[9];
            victim.P = default; victim.Face = V.UnitX;
            var tackler = m.Players[id];
            tackler.P = new V(-.8f, 0); tackler.Face = V.UnitX; tackler.Velocity = V.UnitX * speed;
            m.Ball = new Ball { P = new V(.9f, 0), H = MathGame.R };
            m.GiveBall(9);
            tackler.LungeTick = m.Tick + 1 - Match.Lunge;
            m.Step(new Command());
            if (m.Teams[1].Fouls == 0) continue;
            Assert.Equal(1, m.Teams[1].TripFouls);
            Whistle(m);
            Assert.Equal(Phase.FreeKick, m.State);
            return m;
        }
        throw new InvalidOperationException("no lunge was a foul");
    }

    [Fact]
    public void AStandingFoulAtJockeyingSpeedIsNotBooked() => Assert.Equal(0, StandingFoul(2.4f).Players[12].Bookings);

    [Fact]
    public void AStandingFoulAtARunIsBooked() => Assert.Equal(1, StandingFoul(4.5f).Players[12].Bookings);

    // Players resolve in order, so a foul by the last one must end the tick as well.
    [Theory]
    [InlineData(12)]
    [InlineData(21)]
    public void TheFreeKickIsUntouchedUntilItIsTaken(int tackler)
    {
        var m = StandingFoul(2.4f, tackler);
        Assert.Equal(-1, m.Carrier);
        Assert.Equal(V.Zero, m.Ball.Velocity);
    }

    [Fact]
    public void ASlideFromBehindIsBookedAtAnySpeed()
    {
        var m = SlideFoul(0, 0);
        m.Step(Run);
        Assert.Equal(1, m.Teams[1].SlideFouls);
        Assert.Equal(1, m.Players[12].Bookings);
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
        Invoke(m, "Foul");
        Whistle(m);
        Assert.Equal(result, m.State);
    }

    [Fact]
    public void HumanMustShoot()
    {
        var m = new Match { State = Phase.Shootout }; Invoke(m, "SetPenalty");
        for (int i = 0; i < 500; i++) m.Step(new Command());
        Assert.Equal(0, m.Teams[0].Kicks); Assert.Equal(V.Zero, m.Ball.Velocity);
        // The order starts the run-up, at the end of which the boot meets the ball.
        m.Step(new Command { Action = Act.Shoot });
        for (int i = 0; i < 240 && m.Ball.Velocity.X <= 0; i++) m.Step(new Command());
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
        passer.KickHuman = true; passer.KickAim = V.UnitX; passer.KickPower = .34f; passer.KickAssist = Assist.Assisted;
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

    [Fact] public void PeriodTitles() { Assert.Equal("EXTRA TIME", new Match { Period = 1 }.IntervalTitle); Assert.Equal("EXTRA TIME BREAK", new Match { Period = 2 }.IntervalTitle); }

    [Theory]
    [InlineData(52.55f, 0, 9, Phase.Goal)]
    [InlineData(52.55f, 9, 9, Phase.GoalKick)]
    [InlineData(52.55f, 9, 12, Phase.Corner)]
    [InlineData(0, 34.1f, 9, Phase.Throw)]
    public void Restarts(float x, float y, int last, Phase expected)
    {
        var m = Scene(33, 1, 2);
        m.Last = last;
        m.Ball = new Ball
        {
            P = new V(x, y),
            Velocity = new V(14, 7),
            H = .11f
        };
        m.Step();
        Assert.Equal(expected, m.State);
        if (expected == Phase.Goal)
        {
            Assert.Equal(1, m.Teams[0].Goals);
            for (int i = 0; i < Match.GoalBreak - 1; i++)
            {
                m.Step();
                Assert.InRange(m.Ball.P.X, 52.6f, 54.3f);
            }

            m.Step();
            Assert.Equal(Phase.KickOff, m.State);
            Assert.Equal(1, m.Last / 11);
        }
    }

    [Fact]
    public void ShootoutAndReplay()
    {
        var m = new Match(12, halfSeconds: 3);
        var replay = new Match(12, halfSeconds: 3);
        for (int i = 0; i < 30000 && m.State != Phase.Finished; i++)
        {
            m.Step();
            replay.Step();
            Assert.Equal(m.Ball.P, replay.Ball.P);
        }

        Assert.Equal(Phase.Finished, m.State);
        Assert.Equal(3, m.Period);
        Assert.NotEqual(m.Teams[0].Penalties, m.Teams[1].Penalties);
    }
}
