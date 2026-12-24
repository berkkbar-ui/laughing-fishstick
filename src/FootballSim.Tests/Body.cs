using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// How footballers run, brake and turn, against what has been measured on professionals.
public class Body(ITestOutputHelper log)
{
    private const float Dt = MathGame.Dt;

    private static Player Runner(float speed = 0)
    {
        var p = new Match(3).Players[4];
        (p.P, p.Velocity, p.Face, p.Pace, p.Drive, p.Grip, p.Stamina) = (new V(-40, 0), V.UnitX * speed, V.UnitX, 8.8f, MathGame.PushOff, MathGame.Studs, 1);
        return p;
    }

    // Professionals push off with 7.4 to 7.8 N per kilogram, and the push is gone at 9.0 to 9.3 m/s. The two numbers give the
    // whole sprint: 10 m in about 2.1 s from the first movement and 30 m in about 4.4 s.
    [Fact]
    public void ASprintFadesAsTheForceDoes()
    {
        var p = Runner();
        float start = 0, middle = 0, ten = 0, thirty = 0;
        for (int i = 1; i <= 700; i++)
        {
            float before = p.Velocity.X;
            p.Move(new Command { Move = V.UnitX, Sprint = true }, new V(50, 0));
            float a = (p.Velocity.X - before) / Dt, run = p.P.X + 40;
            if (i == 6) start = a;
            if (before < 5 && p.Velocity.X >= 5) middle = a;
            if (ten == 0 && run >= 10) ten = i * Dt;
            if (thirty == 0 && run >= 30) thirty = i * Dt;
        }
        log.WriteLine($"acceleration {start:F1} m/s2 at the start and {middle:F1} at 5 m/s, 10 m in {ten:F2} s, 30 m in {thirty:F2} s, top speed {p.Velocity.X:F2} m/s");
        Assert.InRange(start, 6.8f, 7.9f);
        Assert.InRange(middle, 3, 4.2f);
        Assert.InRange(ten, 1.95f, 2.25f);
        Assert.InRange(thirty, 4.2f, 4.7f);
        Assert.InRange(p.Velocity.X, 8.5f, 8.85f);
    }

    // The CPU judges who gets to a ball first with the formula, so it has to agree with the legs.
    [Fact]
    public void ThePredictedRunIsTheRun()
    {
        foreach (float speed in new[] { 0f, 3, 7 })
        {
            var p = Runner(speed);
            for (int i = 1; i <= 360; i++)
            {
                p.Move(new Command { Move = V.UnitX, Sprint = true }, new V(50, 0));
                p.Stamina = 1;
                if (i % 60 != 0) continue;
                float run = p.P.X + 40;
                Assert.Equal(run, p.Reach(speed, i * Dt), .35f);
                Assert.Equal(i * Dt, p.RunTime(speed, p.Reach(speed, i * Dt)), .03f);
            }
        }
    }

    // Players brake harder than they speed up, with peaks of 6 to 7.5 m/s2 out of a sprint.
    [Fact]
    public void StoppingFromASprintTakesSeveralMetres()
    {
        var p = Runner(8.5f);
        float peak = 0, time = 0;
        for (int i = 0; i < 240 && p.Velocity.X > .3f; i++, time += Dt)
        {
            float before = p.Velocity.X;
            p.Move(default, new V(50, 0));
            if (i < 60) peak = Math.Max(peak, (before - p.Velocity.X) / Dt);
        }
        log.WriteLine($"stops from 8.5 m/s in {time:F2} s and {p.P.X + 40:F1} m, peak in the first half second {peak:F1} m/s2");
        Assert.InRange(peak, 6, 9.2f);
        Assert.InRange(p.P.X + 40, 3.8f, 6.5f);
        Assert.InRange(time, .9f, 1.5f);
    }

    // The force that turns him is the same that brakes him: the faster the run, the wider the bend.
    [Fact]
    public void ABendGrowsWithTheSquareOfTheSpeed()
    {
        float Width(float speed)
        {
            var p = Runner(speed);
            for (int i = 0; i < 240 && p.Velocity.X > 0; i++)
            {
                var way = MathGame.Unit(p.Velocity);
                p.Move(new Command { Move = MathGame.Rotate(way, .25f) * (speed / p.Pace), Sprint = true }, p.P + way * 9);
            }
            return p.P.Y;
        }
        float slow = Width(4), fast = Width(8);
        log.WriteLine($"a quarter turn takes {slow:F1} m at 4 m/s and {fast:F1} m at 8 m/s");
        Assert.InRange(fast, .8f * 64 / MathGame.Studs, 1.6f * 64 / MathGame.Studs);
        Assert.True(fast > slow * 2);
    }

    [Fact]
    public void NoOneEverPushesHarderThanHisStudsHold()
    {
        float most = 0;
        for (uint seed = 1; seed < 5; seed++)
        {
            var m = new Match(seed);
            var before = new V[22];
            for (int t = 0; t < 6000; t++)
            {
                for (int i = 0; i < 22; i++) before[i] = m.Players[i].Velocity;
                m.Step();
                if (m.State != Phase.Play) continue;
                foreach (var p in m.Players)
                {
                    bool free = m.Tick - p.KickStrike > 1 && !p.Tricking(m.Tick) && p.Slide == 0 && !p.Grounded(m.Tick) && m.Tick - p.StumbleTick > 60 && m.Tick - p.LungeTick > 60 && m.Tick - p.DiveTick > 200 && p.Brace == 0;
                    if (!free) continue;
                    most = Math.Max(most, (p.Velocity - before[p.Id]).Length() / Dt);
                }
            }
        }
        log.WriteLine($"hardest push in open play {most:F1} m/s2");
        Assert.InRange(most, 6, 11);
    }
}
