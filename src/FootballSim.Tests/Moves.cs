using Xunit.Abstractions;
using static FootballSim.Tests.Scenes;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// The finer moves on and off the ball: kinds of crosses and lobs, bluffs, long touches, shielding, pulling and dummies.
public class Moves(ITestOutputHelper log)
{
    // The ball a tick after home 9 has struck it.
    private static Ball Strike(V from, Command order, uint seed = 21)
    {
        var m = Carrier(seed, from);
        m.Step(order, new Command());
        for (int i = 0; i < 120; i++)
        {
            if (m.Players[9].LastAction == m.Tick && m.Carrier != 9) return m.Ball;
            m.Step(new Command { Move = order.Move }, new Command());
        }
        throw new InvalidOperationException("No kick");
    }

    private static float Peak(Ball b)
    {
        float top = 0;
        for (int i = 0; i < 240; i++) { b.Step(); top = Math.Max(top, b.H); }
        return top;
    }

    [Fact]
    public void ACrossCanBeLoftedLowOrAlongTheGround()
    {
        float High(Style style) => Peak(Strike(new V(38, 24), new Command { Action = Act.Cross, Power = .5f, Style = style, Move = -V.UnitY }));
        float lofted = High(Style.Normal), low = High(Style.Low), ground = High(Style.Ground);
        log.WriteLine($"cross {lofted:F1} m, low {low:F1} m, ground {ground:F2} m high");
        Assert.True(lofted > low + .5f && low > ground + .2f && ground < .4f);
    }

    [Fact]
    public void ABouncingLobIsFlatterThanALob()
    {
        float lob = Peak(Strike(new V(-10, 0), new Command { Action = Act.Loft, Power = .6f, Move = V.UnitX }));
        float bouncing = Peak(Strike(new V(-10, 0), new Command { Action = Act.Loft, Power = .6f, Move = V.UnitX, Style = Style.Driven }));
        log.WriteLine($"lob {lob:F1} m, bouncing lob {bouncing:F1} m high");
        Assert.True(bouncing < lob - .8f);
    }

    [Fact]
    public void ALowFinesseShotBendsAndStaysDown()
    {
        Ball low = Strike(new V(34, 4), new Command { Action = Act.Shoot, Power = .6f, Style = Style.LowFinesse }), high = Strike(new V(34, 4), new Command { Action = Act.Shoot, Power = .9f, Style = Style.Finesse });
        Assert.True(Math.Abs(low.Spin) > 20);
        Assert.True(Peak(low) < Peak(high));
    }

    [Fact]
    public void AShotFromTheOwnHalfIsAClearance()
    {
        var ball = Strike(new V(-35, 5), new Command { Action = Act.Shoot, Power = .6f, Move = V.UnitX });
        Assert.True(ball.Lift > 3 && ball.Velocity.X > 12);
    }

    [Theory]
    [InlineData(Act.Shoot)]
    [InlineData(Act.Cross)]
    public void PassDuringTheBackswingTurnsAKickIntoABluff(Act kick)
    {
        var m = Carrier(21, new V(30, 20));
        m.Step(new Command { Action = kick, Power = .6f }, new Command());
        for (int i = 0; i < 40 && !m.Players[9].Kicking(m.Tick); i++) m.Step(new Command(), new Command());
        Assert.True(m.Players[9].Kicking(m.Tick));
        m.Step(new Command { Trick = Trick.FakeShot, Look = V.UnitX }, new Command());
        Assert.Equal(Trick.FakeShot, m.Players[9].Trick);
        for (int i = 0; i < 60; i++) m.Step(new Command(), new Command());
        Assert.Equal(9, m.Carrier);
        Assert.Equal(0, m.Teams[0].Shots);
    }

    [Fact]
    public void ALongTouchRunsAwayFromTheFoot()
    {
        float Far(bool knock)
        {
            var m = Carrier(21, new V(-20, 0));
            for (int i = 0; i < 90; i++) m.Step(new Command { Move = V.UnitX, Sprint = true }, new Command());
            m.Step(new Command { Move = V.UnitX, Sprint = true, Trick = knock ? Trick.Knock : Trick.None, Look = V.UnitX }, new Command());
            float far = 0;
            for (int i = 0; i < 60; i++)
            {
                m.Step(new Command { Move = V.UnitX, Sprint = true }, new Command());
                far = Math.Max(far, V.Distance(m.Ball.P, m.Players[9].P));
            }
            return far;
        }
        float plain = Far(false), knocked = Far(true);
        log.WriteLine($"ball at most {plain:F1} m ahead, knocked on {knocked:F1} m");
        Assert.True(knocked > plain + .8f);
    }

    [Fact]
    public void ShieldingTurnsTheBodyBetweenTheManAndTheBall()
    {
        var m = Carrier(21, V.Zero);
        for (int i = 0; i < 200; i++)
        {
            (m.Players[12].P, m.Players[12].Velocity) = (m.Players[9].P + new V(1.2f, 0), default);
            m.Step(new Command { Jockey = true }, new Command());
        }
        var p = m.Players[9];
        Assert.Equal(9, m.Carrier);
        log.WriteLine($"ball {(m.Ball.P - p.P).X:F2} m from him, opponent {(m.Players[12].P - p.P).X:F2} m, shield {p.Shield:F2}");
        Assert.True(p.Shield > .2f);
        // The opponent is in front of where he faced, the ball ends up on the far side.
        Assert.True(V.Dot(p.Face, V.UnitX) < 0);
        Assert.True(m.Ball.P.X < p.P.X);
    }

    [Fact]
    public void PullingAShirtSlowsTheCarrierAndIsSeenSoonerOrLater()
    {
        float free = 0, held = 0;
        int fouls = 0;
        for (uint seed = 1; seed <= 30; seed++)
            foreach (bool pull in new[] { false, true })
            {
                var m = Duel(false, seed);
                var (a, c) = (m.Players[9], m.Players[12]);
                int before = m.Teams[0].Fouls;
                (a.P, a.Face, a.Velocity) = (c.P - new V(.75f, 0), V.UnitX, new V(3, 0));
                c.Velocity = new V(3, 0);
                for (int i = 0; i < 70; i++) m.Step(new Command { Move = V.UnitX, Sprint = true, Pull = pull }, new Command { Move = V.UnitX, Sprint = true });
                if (!pull) free += c.Velocity.X;
                else if (m.Teams[0].Fouls > before) fouls++;
                else held += c.Velocity.X;
            }
        (free, held) = (free / 30, held / Math.Max(1, 30 - fouls));
        log.WriteLine($"carrier at {free:F1} m/s after .6 s, held back {held:F1} m/s; {fouls} fouls in 30 pulls");
        Assert.True(held < free - .8f);
        Assert.InRange(fouls, 3, 20);
    }

    [Fact]
    public void ADummyLetsThePassRunThrough()
    {
        bool Touched(bool dummy)
        {
            var m = Carrier(21, V.Zero);
            var q = m.Players[4];
            (q.P, q.Velocity, q.Face) = (new V(12, 0), default, -V.UnitX);
            m.Step(new Command { Action = Act.Pass, Power = .7f, Move = V.UnitX }, new Command());
            for (int i = 0; i < 240; i++)
            {
                m.Step(new Command { Press = dummy }, new Command());
                if (m.Carrier == 4) return true;
            }
            return false;
        }
        Assert.True(Touched(false));
        Assert.False(Touched(true));
    }

    [Fact]
    public void ATeammateComesShortWhenAsked()
    {
        var m = Carrier(21, V.Zero);
        var near = m.Players.Where(p => p.Team == 0 && p.Id != 9 && !p.Keeper && V.Distance(p.P, V.Zero) >= 7).MinBy(p => V.Distance(p.P, V.Zero))!;
        float before = V.Distance(near.P, m.Players[9].P);
        m.Step(new Command { Action = Act.Support }, new Command());
        Assert.True(near.RunUntil > m.Tick);
        for (int i = 0; i < 120; i++) m.Step(new Command(), new Command());
        Assert.True(V.Distance(near.P, m.Players[9].P) < before - 2);
    }

    [Fact]
    public void ASliderWhoMissesCanGetUpSooner()
    {
        int Down(bool again)
        {
            var m = Duel(false);
            var p = m.Players[9];
            m.Players[12].P = new V(20, 20);
            m.Ball = new Ball { P = new V(20.5f, 20), H = MathGame.R };
            for (int i = 0; i < 20; i++) m.Step(new Command { Move = -V.UnitX, Sprint = true }, new Command());
            m.Selected[0] = 9;
            m.Step(new Command { Move = -V.UnitX, Action = Act.Slide }, new Command());
            Assert.True(p.Slide > 0);
            for (int i = 1; i < 300; i++)
            {
                m.Selected[0] = 9;
                m.Step(new Command { Action = again && i % 10 == 0 ? Act.Slide : Act.None }, new Command());
                if (p.Slide <= 0 && !p.Grounded(m.Tick) && i > 5) return i;
            }
            return 300;
        }
        int slow = Down(false), quick = Down(true);
        log.WriteLine($"back on his feet after {slow} ticks, with a second press {quick}");
        Assert.True(quick < slow - 10);
    }

    [Fact]
    public void AKeeperPutsTheBallDownToPlayOn()
    {
        var m = UnderWay(4);
        var k = m.Players[0];
        (k.P, k.Face) = (new V(-46, 0), V.UnitX);
        foreach (var p in m.Players) if (p.Team == 1) p.P = new V(20, p.Id * 2 - 32);
        m.GiveBall(0);
        (k.Holding, k.HoldTick) = (true, m.Tick);
        for (int i = 0; i < 30; i++) m.Step(new Command(), new Command());
        Assert.True(k.Holding);
        m.Step(new Command { Action = Act.Through }, new Command());
        Assert.False(k.Holding);
        Assert.Equal(0, m.Carrier);
        Assert.True(m.Ball.H < .3f);
    }
}
