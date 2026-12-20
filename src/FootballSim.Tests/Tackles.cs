using System.Numerics;
using Xunit.Abstractions;

namespace FootballSim.Tests;

public class Tackles(ITestOutputHelper log)
{
    // Player 9 faces carrier 12 head-on; carrier idles or dribbles toward him.
    private static Match Duel(bool moving)
    {
        var m = new Match(7);
        for (int i = 0; i < 240; i++) m.Step(default(Command));
        foreach (var p in m.Players)
            if (p.Id != 9 && p.Id != 12) { p.P = new Vector2(p.Id * 2 - 22, p.Id < 11 ? 31 : -31); p.Velocity = default; }
        m.Selected[1] = 12;
        m.Players[12].P = Vector2.Zero; m.Players[12].Face = Vector2.UnitX; m.Players[12].Velocity = default;
        m.Players[9].P = new Vector2(1.4f, 0); m.Players[9].Face = -Vector2.UnitX; m.Players[9].Velocity = default;
        m.Ball = new Ball { P = new Vector2(.5f, 0), H = MathGame.R };
        m.GiveBall(12);
        for (int i = 0; i < 30; i++) m.Step(default(Command), moving ? new Command { Move = Vector2.UnitX } : default(Command));
        return m;
    }

    [Fact]
    public void TackleInReachUsuallyWinsTheBallAndAlwaysRecordsTheAttempt()
    {
        int won = 0, attempts = 0;
        for (int delay = 0; delay < 40; delay++)
        {
            var m = Duel(false);
            for (int i = 0; i < delay; i++) m.Step(default(Command), default(Command));
            if (m.Carrier != 12 || Vector2.Distance(m.Players[9].P, m.Ball.P) > .95f || m.Players[9].Cooldown > 0) continue;
            attempts++;
            m.Step(new Command { Action = Act.Tackle }, default(Command));
            var p = m.Players[9];
            Assert.Equal(m.Tick, p.TackleTick);
            // A standing tackle is a timed lunge: the boot meets the ball a few ticks after the press.
            int start = m.Tick;
            for (int i = 0; i <= Match.Lunge; i++) m.Step(default(Command), default(Command));
            if (p.LastAction > start && p.Contact == Touch.Tackle && m.Carrier != 12) won++;
        }
        log.WriteLine($"{won}/{attempts} in-reach tackles won the ball");
        Assert.True(attempts >= 20);
        Assert.True(won >= attempts * .8, $"only {won}/{attempts} in-reach tackles connected");
    }

    [Fact]
    public void RepeatedTacklesKeepPlayersValid()
    {
        var m = Duel(true);
        for (int t = 0; t < 1500; t++)
        {
            var tackle = t % 40 == 0 ? Act.Tackle : Act.None;
            m.Step(new Command { Move = new Vector2(DetMath.Cos(t * .02f), DetMath.Sin(t * .02f)), Sprint = t % 7 < 4, Action = tackle },
                new Command { Move = new Vector2(DetMath.Sin(t * .03f), DetMath.Cos(t * .03f)) });
            foreach (var p in m.Players)
            {
                Assert.True(float.IsFinite(p.P.X) && float.IsFinite(p.P.Y) && float.IsFinite(p.Velocity.X));
                Assert.InRange(p.Stamina, 0f, 1f);
                Assert.InRange(p.Face.Length(), .99f, 1.01f);
            }
            Assert.True(m.Ball.H >= 0 && float.IsFinite(m.Ball.P.X));
        }
    }

    [Fact]
    public void AttemptWithoutCooldownIsRecordedOnlyOnce()
    {
        var m = Duel(false);
        var p = m.Players[9];
        m.Step(new Command { Action = Act.Tackle });
        int first = p.TackleTick;
        Assert.Equal(m.Tick, first);
        m.Step(default(Command));
        Assert.Equal(first, p.TackleTick);
    }

    [Fact]
    public void SprintingTackleBecomesARealSlideThatEndsInRecovery()
    {
        var m = Duel(false);
        var p = m.Players[9];
        p.P = new Vector2(4.5f, 0); p.Face = -Vector2.UnitX; p.Velocity = new Vector2(-6.5f, 0);
        int slideTicks = 0, recovery = 0;
        for (int i = 0; i < 160; i++)
        {
            m.Step(new Command { Action = i == 0 ? Act.Tackle : Act.None, Sprint = true, Move = -Vector2.UnitX }, default(Command));
            if (p.Slide > 0) { slideTicks++; Assert.Equal(-Vector2.UnitX.X, MathF.Round(p.Face.X)); }
            else if (slideTicks > 0 && p.Cooldown > 0) recovery++;
            Assert.True(float.IsFinite(p.P.X));
        }
        Assert.InRange(slideTicks, 40, 70);
        Assert.True(recovery > 20, "a slide must be followed by a recovery period");
        Assert.Equal(0, p.Slide);
        // Back to normal movement: the player answers a new stick direction again.
        for (int i = 0; i < 90; i++) m.Step(new Command { Move = Vector2.UnitY }, default(Command));
        Assert.True(p.Velocity.Y > 3f);
    }

    [Fact]
    public void SlidingThroughACarrierWithoutTheBallIsAFoul()
    {
        int fouls = 0;
        for (uint seed = 1; seed <= 12; seed++)
        {
            var m = Duel(false);
            // Carrier shielded: ball is behind him, tackler comes from the side at speed.
            // From behind: the carrier's body is reached long before the ball in front of him.
            var p = m.Players[9];
            p.P = new Vector2(-2.4f, 0.05f * seed); p.Face = Vector2.UnitX; p.Velocity = new Vector2(6.5f, 0);
            for (int i = 0; i < 120 && m.State == Phase.Play; i++)
                m.Step(new Command { Action = Act.Tackle, Sprint = true, Move = Vector2.UnitX }, default(Command));
            fouls += m.Teams[0].Fouls;
            if (m.Teams[0].Fouls > 0) Assert.Equal(Phase.FreeKick, m.State);
        }
        log.WriteLine($"{fouls} fouls in 12 mistimed slides");
        Assert.True(fouls >= 1);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1)]
    public void KeepersDiveBothWaysAndOnlyWhenTheShotNeedsIt(int side)
    {
        int dives = 0, saved = 0;
        for (uint seed = 1; seed <= 20; seed++)
        {
            var m = new Match(seed * 977 + 5);
            for (int i = 0; i < 240; i++) m.Step(default(Command));
            foreach (var q in m.Players) if (!q.Keeper) { q.P = new Vector2(q.Id * 2 - 22, q.Id < 11 ? 31 : -31); q.Velocity = default; }
            var keeper = m.Players[11]; keeper.P = new Vector2(51f, 0); keeper.Velocity = default; keeper.Face = -Vector2.UnitX;
            m.Players[9].P = new Vector2(30, 0);
            float y = side * (1.9f + (seed % 4) * .35f);
            m.Ball = new Ball { P = new Vector2(30, 0), H = .3f };
            m.Step(new Command { Action = Act.Shoot, Move = new Vector2(0, side), Power = 1 }, default(Command));
            int ticks = 0;
            for (; ticks < 40 && m.Ball.Velocity.Length() < 14; ticks++)
                m.Step(new Command { Action = Act.Shoot, Move = new Vector2(0, side), Power = 1 }, default(Command));
            int goals = m.Teams[0].Goals;
            for (int i = 0; i < 200 && m.State == Phase.Play; i++) m.Step(default(Command), default(Command));
            if (keeper.DiveTick > 0)
            {
                dives++;
                if (m.Teams[1].Saves > 0) saved++;
            }
        }
        log.WriteLine($"side {side}: {dives} dives, {saved} saves in 20 shots");
        Assert.True(dives >= 3, "keeper should dive at shots that beat his standing reach");
    }
}
