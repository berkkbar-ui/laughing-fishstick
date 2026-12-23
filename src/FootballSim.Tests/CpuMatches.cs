using Xunit.Abstractions;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// Full CPU-versus-CPU regulation matches over many seeds: scoring rate, variety, shape and keepers.
public class CpuMatches(ITestOutputHelper log)
{
    private sealed record Result(int Goals, int Shots, double Xg, double Pass, double Possession, int Saves,
        double Depth, double Width, double OffBallSpeed, double KeeperLine);

    private static Result Play(uint seed)
    {
        var m = new Match(seed, knockout: false);
        double depth = 0, width = 0, offBall = 0, keeperLine = 0;
        long samples = 0, offSamples = 0, keeperSamples = 0;
        while (m.State != Phase.Finished && m.Tick < 1300000)
        {
            m.Step();
            if (m.Tick % 120 != 0 || m.State != Phase.Play) continue;
            for (int t = 0; t < 2; t++)
            {
                int dir = m.Direction(t);
                var field = m.Players.Where(p => p.Team == t && !p.Keeper).ToArray();
                depth += field.Max(p => p.P.X * dir) - field.Min(p => p.P.X * dir);
                width += field.Max(p => p.P.Y) - field.Min(p => p.P.Y);
                samples++;
                foreach (var p in field.Where(p => p.Id != m.Carrier))
                {
                    offBall += p.Velocity.Length();
                    offSamples++;
                }
                var k = m.Players[t * 11];
                keeperLine += 52.5 - Math.Abs(k.P.X);
                keeperSamples++;
            }
        }
        Assert.Equal(Phase.Finished, m.State);
        var a = m.Teams[0]; var b = m.Teams[1];
        return new Result(a.Goals + b.Goals, a.Shots + b.Shots, a.Xg + b.Xg,
            (a.Completed + b.Completed) / (double)(a.Attempts + b.Attempts),
            Math.Abs(.5 - a.Possession / (double)(a.Possession + b.Possession)),
            a.Saves + b.Saves, depth / samples, width / samples, offBall / offSamples, keeperLine / keeperSamples);
    }

    [Fact]
    public void ThirtyMatchesStayRealistic()
    {
        var results = Enumerable.Range(1, 30).Select(i => Play((uint)(i * 97 + 5))).ToArray();
        for (int i = 0; i < results.Length; i++)
        {
            var r = results[i];
            log.WriteLine($"match {i + 1,2}: goals {r.Goals} shots {r.Shots,2} xG {r.Xg:F2} passes {r.Pass:P0} saves {r.Saves} " +
                $"depth {r.Depth:F1} width {r.Width:F1} off-ball {r.OffBallSpeed:F2} m/s");
        }
        double goals = results.Average(r => r.Goals);
        double sd = Math.Sqrt(results.Average(r => Math.Pow(r.Goals - goals, 2)));
        log.WriteLine($"MEAN goals {goals:F2} (sd {sd:F2}), shots {results.Average(r => r.Shots):F1}, xG {results.Average(r => r.Xg):F2}, " +
            $"pass {results.Average(r => r.Pass):P1}, depth {results.Average(r => r.Depth):F1}, width {results.Average(r => r.Width):F1}, " +
            $"off-ball speed {results.Average(r => r.OffBallSpeed):F2}, keeper off line {results.Average(r => r.KeeperLine):F1} m");
        log.WriteLine($"goal distribution: {string.Join(' ', results.GroupBy(r => r.Goals).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}"))}");
        Assert.InRange(goals, 2.2, 3.0);
        Assert.InRange(sd, .9, 2.4);
        Assert.True(results.Count(r => r.Goals == 0) <= 4, "too many goalless matches");
        Assert.True(results.All(r => r.Goals <= 9), "no absurd scorelines");
        Assert.InRange(results.Average(r => r.Depth), 22, 50);
        Assert.InRange(results.Average(r => r.Width), 38, 62);
        Assert.InRange(results.Average(r => r.OffBallSpeed), 1, 5);
        Assert.InRange(results.Average(r => r.Pass), .64, .9);
        Assert.All(results, r => Assert.InRange(r.Possession, 0, .17));
    }

    [Fact]
    public void HigherDifficultyBeatsLowerOverManySeeds()
    {
        double strong = 0, weak = 0; int goalsStrong = 0, goalsWeak = 0, targetStrong = 0, targetWeak = 0;
        for (uint i = 0; i < 24; i++)
        {
            var m = new Match(i * 131 + 9, Shape.FourThreeThree, Shape.FourThreeThree, 600) { Level = { [0] = 3, [1] = 0 } };
            while (m.State != Phase.Finished) m.Step();
            strong += m.Teams[0].Xg; weak += m.Teams[1].Xg;
            goalsStrong += m.Teams[0].Goals; goalsWeak += m.Teams[1].Goals;
            targetStrong += m.Teams[0].ShotsOnTarget; targetWeak += m.Teams[1].ShotsOnTarget;
        }
        log.WriteLine($"World Class xG {strong:F1} goals {goalsStrong} on target {targetStrong} - Beginner xG {weak:F1} goals {goalsWeak} on target {targetWeak} over 24 matches");
        Assert.True(strong > weak * 1.1);
        // xG contains a difficulty multiplier of up to 1.1 / .8 = 1.375, so it cannot show on its own that the stronger
        // side plays better. Measured over four blocks of 24 matches: on target 2.7-4.0 times, goals 3.2-17 times.
        Assert.True(targetStrong > targetWeak * 2, $"on target {targetStrong} against {targetWeak}");
        Assert.True(goalsStrong > goalsWeak * 2, $"goals {goalsStrong} against {goalsWeak}");
    }
}
