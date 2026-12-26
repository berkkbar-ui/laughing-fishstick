using static FootballSim.Tests.Scenes;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// Lunges, slides and what they win.
public class Tackling(ITestOutputHelper log)
{
    [Fact]
    public void TackleInReachUsuallyWinsTheBallAndAlwaysRecordsTheAttempt()
    {
        int won = 0, attempts = 0;
        for (int delay = 0; delay < 40; delay++)
        {
            var m = Duel(false);
            for (int i = 0; i < delay; i++) m.Step(new Command(), new Command());
            if (m.Carrier != 12 || V.Distance(m.Players[9].P, m.Ball.P) > .95f || m.Players[9].Cooldown > 0) continue;
            attempts++;
            m.Step(new Command { Action = Act.Tackle }, new Command());
            var p = m.Players[9];
            Assert.Equal(m.Tick, p.TackleTick);
            // A standing tackle is a timed lunge: the boot meets the ball a few ticks after the press.
            int start = m.Tick;
            for (int i = 0; i <= Match.Lunge; i++) m.Step(new Command(), new Command());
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
            m.Step(new Command { Move = new V(DetMath.Cos(t * .02f), DetMath.Sin(t * .02f)), Sprint = t % 7 < 4, Action = tackle },
                new Command { Move = new V(DetMath.Sin(t * .03f), DetMath.Cos(t * .03f)) });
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
        m.Step(new Command());
        Assert.Equal(first, p.TackleTick);
    }

    [Fact]
    public void ASlideIsARealSlideThatEndsInRecovery()
    {
        var m = Duel(false);
        var p = m.Players[9];
        p.P = new V(4.5f, 0); p.Face = -V.UnitX; p.Velocity = new V(-6.5f, 0);
        int slideTicks = 0, recovery = 0;
        for (int i = 0; i < 160; i++)
        {
            m.Step(new Command { Action = i == 0 ? Act.Slide : Act.None, Sprint = true, Move = -V.UnitX }, new Command());
            if (p.Slide > 0) { slideTicks++; Assert.InRange(p.Face.X, -1.01f, -.99f); }
            else if (slideTicks > 0 && p.Cooldown > 0) recovery++;
            Assert.True(float.IsFinite(p.P.X));
        }
        Assert.InRange(slideTicks, 40, 70);
        Assert.True(recovery > 20, "a slide must be followed by a recovery period");
        Assert.Equal(0, p.Slide);
        // Back to normal movement: the player answers a new stick direction again.
        for (int i = 0; i < 90; i++) m.Step(new Command { Move = V.UnitY }, new Command());
        Assert.True(p.Velocity.Y > 3f);
    }

    // The standing tackle stays on its feet at any speed, and a step or two take it to a ball that is just out of reach.
    [Fact]
    public void AStandingTackleNeverSlidesAndStepsUpToTheBall()
    {
        int won = 0, tried = 0;
        for (uint seed = 1; seed <= 40; seed++)
            foreach (float away in new[] { 1.4f, 2f, 2.4f })
            {
                var m = new Match(seed) { State = Phase.Play, Tick = 1200, Last = 12 };
                foreach (var q in m.Players) q.P = new V(-40 + q.Id * 2, 30 + q.Team * 3);
                var (p, foe) = (m.Players[9], m.Players[12]);
                (foe.P, foe.Face) = (V.Zero, V.UnitX);
                (p.P, p.Face, p.Velocity) = (new V(.4f + away, 0), -V.UnitX, new V(-3.5f, 0));
                m.Ball = new Ball { P = new V(.4f, 0), H = MathGame.R };
                m.GiveBall(12);
                m.Selected[0] = 9;
                tried++;
                for (int i = 0; i < 50; i++)
                {
                    m.Step(new Command { Action = i == 0 ? Act.Tackle : Act.None, Sprint = true, Move = -V.UnitX }, new Command());
                    Assert.Equal(0, m.Players[9].Slide);
                }
                if (m.Teams[0].StandingWon > 0) won++;
            }
        log.WriteLine($"{won} of {tried} tackles from up to 2.4 m win the ball");
        Assert.InRange(won / (double)tried, .5, .95);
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
            p.P = new V(-2.4f, 0.05f * seed); p.Face = V.UnitX; p.Velocity = new V(6.5f, 0);
            for (int i = 0; i < 120 && m.State == Phase.Play; i++)
                m.Step(new Command { Action = Act.Slide, Sprint = true, Move = V.UnitX }, new Command());
            fouls += m.Teams[0].Fouls;
            if (m.Teams[0].Fouls == 0) continue;
            Whistle(m);
            Assert.Equal(Phase.FreeKick, m.State);
        }
        log.WriteLine($"{fouls} fouls in 12 mistimed slides");
        Assert.True(fouls >= 1);
    }

    [Fact]
    public void CpuSlides()
    {
        // CPU defenders slide only when the boot is predicted to reach the ball first, so a slide is a rare, deliberate event.
        double slides = Enumerable.Range(1, 40).AsParallel().Average(seed =>
        {
            var m = new Match((uint)seed, halfSeconds: 180);
            while (m.State != Phase.Finished) m.Step();
            return m.Teams.Sum(t => t.Slides);
        });
        log.WriteLine($"{slides:F1} slides a match");
        Assert.InRange(slides, 1.2, 4);
    }

    [Fact]
    public void CountSlideOnce()
    {
        var m = new Match(2) { State = Phase.Play, Tick = 321 };
        var p = m.Players[1]; p.P = V.Zero; p.Face = V.UnitX; p.Velocity = V.UnitX * 6; m.Selected[0] = 1;
        m.Ball = new Ball { P = new V(6, 0), H = .11f };
        for (int i = 0; i < 60; i++) m.Step(new Command { Sprint = true, Action = i == 0 ? Act.Slide : Act.None });
        Assert.Equal((1, 1), (m.Teams[0].Tackles, m.Teams[0].Slides));
    }

    [Fact]
    public void SlideCannotBeTrappedByVictimOnSameTick()
    {
        var m = UnderWay();
        m.GiveBall(12);
        var p = m.Players[9];
        var o = m.Players[12];
        o.P = default; o.Face = V.UnitX;
        p.P = new V(2.75f, 0); p.Face = -V.UnitX; p.Velocity = p.Face * 7;
        m.Ball = new Ball { P = new V(.45f, 0), H = MathGame.R };
        for (int t = 0; t < 50; t++)
        {
            m.Step(new Command { Action = t == 0 ? Act.Slide : Act.None, Sprint = true, Move = -V.UnitX }, new Command());
            if (p.LastAction == m.Tick && p.Contact == Touch.Tackle)
            {
                Assert.NotEqual(12, m.Carrier);
                Assert.True(o.Cooldown > 0);
                return;
            }
        }
        Assert.Fail("Slide never reached the ball");
    }

    // One against one from a run: going round the defender beats him more often than going straight at him and costs the ball less often, and
    // the ball is hardly ever knocked too far ahead to reach.
    [Fact]
    public void TakingAManOn()
    {
        (int Beat, int Tackled, int Astray) Try(bool round)
        {
            int beat = 0, tackled = 0, astray = 0;
            for (int i = 0; i < 240; i++)
            {
                var m = Scene(i, 0, 0);
                var (man, foe) = (m.Players[9], m.Players[12]);
                foe.P = new V(6 + i % 6 * .3f, i % 15 * .3f - 2);
                (man.Velocity, man.Face, m.Ball.Velocity) = (new V(5, 0), V.UnitX, new V(5.5f, 0));
                for (int j = 0; j < 240 && m.Last < 11; j++)
                {
                    float ahead = foe.P.X - m.Ball.P.X;
                    float side = !round ? i % 7 * .3f - .9f : ahead is > -.3f and < 3 ? m.Ball.P.Y >= foe.P.Y ? 1.1f : -1.1f : 0;
                    m.Step(new Command { Move = V.Normalize(new V(1, side)), Sprint = round || i % 2 == 0 });
                }
                if (m.Last >= 11) tackled++;
                else if (V.Distance(m.Ball.P, man.P) > 2.2f) astray++;
                else if (m.Ball.P.X > foe.P.X + 1) beat++;
            }
            log.WriteLine($"{(round ? "round him" : "straight at him")}: beaten {beat}, tackled {tackled}, astray {astray} of 240");
            return (beat, tackled, astray);
        }
        // Measured over 2400: straight at him 18 % beaten and 38 % tackled, round him 31 % and 21 %. The bands are two and a half deviations.
        var (straight, round) = (Try(false), Try(true));
        Assert.InRange(straight.Beat, 28, 58);
        Assert.InRange(straight.Tackled, 72, 110);
        Assert.InRange(round.Beat, 56, 92);
        Assert.InRange(round.Tackled, 34, 66);
        Assert.True(straight.Astray + round.Astray < 24);
    }
}
