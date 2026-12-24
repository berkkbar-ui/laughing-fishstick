using System.Diagnostics;
using Xunit.Abstractions;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// Whole matches between computer teams: scoring, variety, shape, tempo and difficulty.
public class Realism(ITestOutputHelper log)
{
    private sealed record Result(int Goals, int Shots, double Xg, double Pass, double Possession, int Saves,
        double Depth, double Width, double OffBallSpeed, double KeeperLine);

    private static Result Play(uint seed, Shape home, Shape away)
    {
        var m = new Match(seed, home, away, knockout: false);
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

    // Matches played to the end, several at once.
    private static Match[] Whole(int count, Func<uint, Match> kickoff) => Enumerable.Range(0, count).AsParallel().AsOrdered().Select(i =>
    {
        var m = kickoff((uint)i);
        while (m.State != Phase.Finished) m.Step();
        return m;
    }).ToArray();

    // Goals scatter by about 1.8 a match, so it takes sixty matches to place their mean within a quarter of a goal.
    [Fact]
    public void MatchesStayRealistic()
    {
        var results = Enumerable.Range(1, 60).AsParallel().AsOrdered().Select(i => Play((uint)(i * 97 + 5), (Shape)(i % 3), (Shape)(i / 3 % 3))).ToArray();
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
        Assert.True(results.Count(r => r.Goals == 0) <= 8, "too many goalless matches");
        Assert.True(results.All(r => r.Goals <= 9), "no absurd scorelines");
        Assert.InRange(results.Average(r => r.Depth), 22, 50);
        Assert.InRange(results.Average(r => r.Width), 38, 62);
        Assert.InRange(results.Average(r => r.OffBallSpeed), 1, 5);
        Assert.InRange(results.Average(r => r.Pass), .64, .9);
        Assert.All(results, r => Assert.InRange(r.Possession, 0, .17));
    }

    // No formation may be the only right one: each pairing is played at about half the length, eight times.
    [Fact]
    public void NoFormationBreaksTheGame()
    {
        var goals = Enumerable.Range(0, 9).AsParallel().AsOrdered().Select(pair =>
        {
            int sum = 0;
            for (uint i = 0; i < 8; i++)
            {
                var m = new Match(i * 61 + 3, (Shape)(pair / 3), (Shape)(pair % 3), 1500, false);
                while (m.State != Phase.Finished) m.Step();
                sum += m.Teams[0].Goals + m.Teams[1].Goals;
            }
            return sum / 8.0;
        }).ToArray();
        for (int i = 0; i < 9; i++) log.WriteLine($"{(Shape)(i / 3)} - {(Shape)(i % 3)}: {goals[i]:F2} goals in 2 x 25 minutes");
        Assert.All(goals, g => Assert.InRange(g, 0, 3.5));
        Assert.InRange(goals.Average(), .7, 2.2);
    }

    [Fact]
    public void HigherDifficultyBeatsLowerOverManySeeds()
    {
        double strong = 0, weak = 0; int goalsStrong = 0, goalsWeak = 0, targetStrong = 0, targetWeak = 0;
        foreach (var m in Whole(24, i => new Match(i * 131 + 9, Shape.FourThreeThree, Shape.FourThreeThree, 600) { Level = { [0] = 3, [1] = 0 } }))
        {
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

    [Fact]
    public void ShotsComeFromGoodPositionsAndAttacksUseVariety()
    {
        const int matches = 60;
        int shots = 0, box = 0, far = 0, crosses = 0, throughs = 0, runs = 0, slides = 0, slidesWon = 0, standing = 0, standingWon = 0;
        foreach (var m in Whole(matches, i => new Match(9001 + i, halfSeconds: 180, knockout: false)))
        {
            foreach (var s in m.Teams)
            {
                shots += s.Shots; box += s.ShotsInBox; far += s.LongShots; crosses += s.Crosses; throughs += s.Throughs;
                runs += s.Runs; slides += s.Slides; slidesWon += s.SlidesWon; standing += s.StandingTackles; standingWon += s.StandingWon;
            }
        }
        log.WriteLine($"{matches} matches: shots {shots} in box {box} ({box * 100.0 / shots:F0}%) beyond 20 m {far}; crosses {crosses} " +
            $"through balls {throughs} runs {runs}; slides {slidesWon}/{slides} won, standing tackles {standingWon}/{standing} won");
        // Shot selection: most shots from inside the box, long shots a minority (reference range, not a quota).
        Assert.InRange(box / (double)shots, .45, .8);
        Assert.InRange(far / (double)shots, .1, .45);
        Assert.True(shots >= matches * 4, "too few shots for short matches");
        // Variety in attack.
        Assert.True(crosses >= matches, "crosses");
        Assert.True(throughs >= matches, "through balls");
        Assert.True(runs >= matches * 40, "runs in behind and overlaps");
        // Tackling: a slide is timed to reach the ball, a standing tackle is a duel that goes either way.
        Assert.True(slides >= matches / 2);
        // (v0.1.0 CPU slides touched the ball 34% of the time; a dribbler may still play it away mid-slide.)
        Assert.True(slidesWon / (double)slides >= .38, $"slides with contact {slidesWon}/{slides}");
        Assert.InRange(standingWon / (double)standing, .4, .7);
    }

    [Fact]
    public void BothTeamsDrawFromTheSamePaceAndSkill()
    {
        const int matches = 100;
        var pace = new double[2];
        var skill = new double[2];
        for (uint seed = 1; seed <= matches; seed++)
            foreach (var p in new Match(seed).Players)
            {
                Assert.InRange(p.Pace, 7.2f, 8.2f);
                Assert.InRange(p.Skill, .79f, .98f);
                pace[p.Team] += p.Pace / (matches * 11);
                skill[p.Team] += p.Skill / (matches * 11);
            }
        // Four standard errors of the difference between two means of 1100 uniform draws.
        Assert.InRange(pace[0] - pace[1], -.05, .05);
        Assert.InRange(skill[0] - skill[1], -.01, .01);
    }
}
