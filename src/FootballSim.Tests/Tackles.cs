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
            if (p.LastAction == m.Tick && p.Contact == Touch.Tackle && m.Carrier != 12) won++;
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
            m.Step(new Command { Move = new Vector2(MathF.Cos(t * .02f), MathF.Sin(t * .02f)), Sprint = t % 7 < 4, Action = tackle },
                new Command { Move = new Vector2(MathF.Sin(t * .03f), MathF.Cos(t * .03f)) });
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
}
