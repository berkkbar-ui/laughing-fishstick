using System.Diagnostics;
using Xunit.Abstractions;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

public class Telemetry(ITestOutputHelper log)
{
    [Theory]
    [InlineData(13)]
    [InlineData(42)]
    [InlineData(73)]
    [InlineData(101)]
    public void Regulation(int seed)
    {
        var m = new Match((uint)seed, knockout: false);
        var timer = Stopwatch.StartNew();
        while (m.State != Phase.Finished && m.Tick < 1300000)
            m.Step();
        double ms = timer.Elapsed.TotalMilliseconds / m.Tick;
        log.WriteLine($"Seed {seed} ticks {m.Tick} ms/tick {ms:F5}");
        for (int team = 0; team < 2; team++)
        {
            var s = m.Teams[team];
            int faced = s.Saves + m.Teams[1 - team].Goals;
            string rate = faced == 0 ? "n/a" : $"{100.0 * s.Saves / faced:F1}%";
            log.WriteLine($"goals {s.Goals} shots {s.Shots} xG {s.Xg:F2} " +
                $"passes {s.Completed}/{s.Attempts} {100.0 * s.Completed / s.Attempts:F1}% " +
                $"possession {100.0 * s.Possession / m.Teams.Sum(t => t.Possession):F1}% " +
                $"saves {s.Saves}/{faced} {rate} blocks {s.Blocks}");
        }
        Assert.InRange(m.Teams.Sum(t => t.Shots), 8, 55);
        Assert.InRange(m.Teams.Sum(t => t.Goals), 0, 9);
        foreach (var s in m.Teams)
        {
            Assert.InRange((double)s.Completed / s.Attempts, .64, .96);
            Assert.InRange((double)s.Possession / m.Teams.Sum(a => a.Possession), .34, .66);
        }

        Assert.Equal(Phase.Finished, m.State);
        Assert.True(ms < 8);
        Assert.True(m.Tick >= 648000);
    }

    static Match Scene(int seed, float x, float y)
    {
        var m = new Match((uint)seed)
        {
            State = Phase.Play,
            Tick = 1199,
            Last = 9
        };
        foreach (var p in m.Players)
            p.P = new V(-40 + p.Id * 2, 25 + p.Team * 4);
        m.Players[11].P = new V(51, 0);
        m.Players[9].P = new V(x, y);
        m.Ball = new Ball
        {
            P = new V(x + .35f, y),
            H = .11f
        };
        return m;
    }

    [Fact]
    public void Pressure()
    {
        int beat = 0, hold = 0, loss = 0;
        for (int i = 0; i < 120; i++)
        {
            var m = Scene(i, 0, 0);
            m.Players[12].P = new V(2 + i % 6 * .3f, i % 15 * .3f - 2);
            var input = new Command
            {
                Move = V.Normalize(new V(1, i % 7 * .3f - .9f)),
                Sprint = i % 2 == 0
            };
            for (int j = 0; j < 120; j++)
            {
                m.Step(input);
                if (m.Last >= 11)
                    break;
            }

            if (m.Last >= 11 || V.Distance(m.Ball.P, m.Players[9].P) > 2.2f)
                loss++;
            else if (m.Ball.P.X > m.Players[12].P.X + 1)
                beat++;
            else
                hold++;
        }

        log.WriteLine($"Pressure n=120 beat {beat} hold {hold} loss {loss}");
        // Measured over 20 blocks of 120 seeds: loss 56-68, beat 6-14.
        Assert.InRange(loss, 48, 76);
        Assert.InRange(beat, 3, 20);
    }

    [Fact]
    public void Chances()
    {
        int central = 0;
        foreach (float lateral in new[]
        {
            0,
            12
        }

        )
        {
            int goals = 0, saves = 0, rush = 0;
            float xg = 0;
            for (int i = 0; i < 160; i++)
            {
                var m = Scene(i, 41, lateral);
                m.Players[11].P = new V(50 + i % 3 * .7f, (i % 9 - 4) * .3f);
                m.Step(new Command { Action = Act.Shoot, Move = new V(0, i % 2 == 0 ? .8f : -.8f) });
                for (int j = 0; j < 145 && m.State == Phase.Play && m.Last == 9; j++)
                    m.Step(default(Command));
                // Read after the wind-up: the shot is not struck, and has no xG, on the tick it is requested.
                xg += m.Teams[0].Xg;
                goals += m.Teams[0].Goals;
                saves += m.Teams[1].Saves;
                if (m.Teams[1].RushTicks > 0)
                    rush++;
            }

            log.WriteLine($"Lateral {lateral} n=160 rush {rush} saves {saves} goals {goals} xG/shot {xg / 160:F3}");
            if (lateral == 0)
            {
                central = goals;
                Assert.True(rush > 0);
                // Measured over 20 blocks of 160 seeds: goals 44-62, saves 67-86 and xG .35 per shot (55 goals).
                Assert.InRange(goals, 35, 71);
                Assert.InRange(saves, 57, 95);
            }
            else
            {
                Assert.True(goals < central);
                // Measured the same way: goals 16-30.
                Assert.InRange(goals, 9, 37);
            }
        }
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
            m.Step(default(Command));
        float depth = outfield.Max(p => p.P.X) - outfield.Min(p => p.P.X);
        float mean = outfield.Average(p => p.P.X);
        log.WriteLine($"After 5s recovery mean x {mean:F1} m block depth {depth:F1} m");
        Assert.True(mean > 15 && depth < 34);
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

    [Fact]
    public void RollAndFlight()
    {
        var b = new Ball
        {
            Velocity = V.UnitX * 12,
            H = .11f
        };
        for (int i = 0; i < 240; i++)
            b.Step();
        Assert.InRange(Math.Abs(b.P.X - MathGame.Roll(12, 2)), 0, .05f);
        b.Lift = 6;
        b.Spin = 25;
        bool bounce = false;
        for (int i = 0; i < 240; i++)
        {
            float before = b.Lift;
            b.Step();
            bounce |= before < 0 && b.Lift > 0;
        }

        Assert.True(bounce && b.P.Y > 0);
    }

    [Fact]
    public void GoalFrameUsesPostAndBarTubeCentres()
    {
        var inside = new Ball { P = new V(52.3f, MathGame.Post - MathGame.R - .01f), H = MathGame.R, Velocity = V.UnitX * 20 };
        for (int i = 0; i < 4; i++) inside.Step();
        Assert.True(inside.Velocity.X > 0, "a ball fully inside the post should not strike the tube");

        var post = new Ball { P = new V(52.3f, MathGame.Post + MathGame.Tube), H = 1.2f, Velocity = V.UnitX * 20 };
        for (int i = 0; i < 4; i++) post.Step();
        Assert.True(post.Velocity.X < 0, "a ball on the post axis should rebound");

        var under = new Ball { P = new V(52.3f, 0), H = MathGame.Bar - MathGame.R - .01f, Lift = 0, Velocity = V.UnitX * 20 };
        for (int i = 0; i < 4; i++) under.Step();
        Assert.True(under.Velocity.X > 0, "a ball fully under the bar should not strike the tube");

        var bar = new Ball { P = new V(52.3f, 0), H = MathGame.Bar + MathGame.Tube, Lift = 0, Velocity = V.UnitX * 20 };
        for (int i = 0; i < 4; i++) bar.Step();
        Assert.True(bar.Velocity.X < 0 || bar.Lift > 0, "a ball on the bar axis should rebound");
    }

    [Fact]
    public void ReconcileAndReplay()
    {
        var m = new Match(54);
        var client = new Prediction(m);
        Match? checkpoint = null;
        for (int i = 1; i <= 600; i++)
        {
            var c = new Command
            {
                Move = V.UnitX,
                Sprint = true
            };
            client.Advance(new Frame(i, i < 321 ? default : c, default));
            m.Step(c, default(Command));
            if (i == 320)
                checkpoint = m.Snapshot();
        }

        client.Reconcile(checkpoint!);
        Assert.Equal(m.Ball.P, client.World.Ball.P);
        Assert.Equal(m.Players.Select(p => p.P), client.World.Players.Select(p => p.P));
    }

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
            for (int i = 0; i < 239; i++)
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
