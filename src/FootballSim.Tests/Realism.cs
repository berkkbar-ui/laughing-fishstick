namespace FootballSim.Tests;

// Whole matches between computer teams, at the half lengths the menu offers: scoring, fairness, variety, shape and difficulty.
public class Realism(ITestOutputHelper log)
{
    private sealed record Result(Match Match, double Depth, double Width, double OffBall);

    private static readonly int[] Lengths = [180, 240, 300, 360];

    // Forty matches of each length, played once for all tests that look at them.
    private static readonly Lazy<Result[][]> Season = new(() =>
        Lengths.Select((half, k) => Enumerable.Range(0, 40).AsParallel().AsOrdered().Select(i =>
            Play(new Match((uint)(i * 97 + 5 + k), (Shape)(i % 3), (Shape)(i / 3 % 3), half, false))).ToArray()).ToArray());

    private static Result Play(Match m)
    {
        double depth = 0, width = 0, offBall = 0;
        int samples = 0;
        while (m.State != Phase.Finished)
        {
            m.Step();
            if (m.Tick % 120 != 0 || m.State != Phase.Play) continue;
            for (int t = 0; t < 2; t++)
            {
                var field = m.Players.Where(p => p.Team == t && !p.Keeper && !p.SentOff).ToArray();
                depth += field.Max(p => p.P.X) - field.Min(p => p.P.X);
                width += field.Max(p => p.P.Y) - field.Min(p => p.P.Y);
                offBall += field.Where(p => p.Id != m.Carrier).Average(p => p.Velocity.Length());
                samples++;
            }
        }
        return new Result(m, depth / samples, width / samples, offBall / samples);
    }

    private static int Goals(Match m) => m.Teams[0].Goals + m.Teams[1].Goals;

    // About one goal for every six minutes of play, whatever the length: 1.00, 1.42, 1.70 and 2.10 over at least 240 matches each.
    // A mean of forty has a standard error of .15 to .23, and the bands lie more than one below and three above.
    [Fact]
    public void GoalsGrowWithTheLengthOfTheHalves()
    {
        double[] low = [.8, .95, 1.35, 1.7], high = [1.65, 1.95, 2.4, 2.9];
        for (int k = 0; k < 4; k++)
        {
            var goals = Season.Value[k].Select(r => Goals(r.Match)).ToArray();
            log.WriteLine($"2 x {Lengths[k] / 60} minutes: {goals.Average():F2} goals, {Season.Value[k].Average(r => r.Match.Teams.Sum(t => t.Shots)):F1} shots, " +
                $"xG {Season.Value[k].Average(r => r.Match.Teams.Sum(t => t.Xg)):F2}, most {goals.Max()}, goalless {goals.Count(g => g == 0)}");
            Assert.InRange(goals.Average(), low[k], high[k]);
            Assert.True(goals.Max() <= 10, "absurd scoreline");
        }
    }

    // Neither end, nor the team that is given first, has an advantage.
    [Fact]
    public void TheMatchIsFairToBothTeams()
    {
        var all = Season.Value.SelectMany(r => r).Select(r => r.Match).ToArray();
        double Sum(int team, Func<Stats, double> what) => all.Sum(m => what(m.Teams[team]));
        double goals = Sum(0, t => t.Goals) / (Sum(0, t => t.Goals) + Sum(1, t => t.Goals));
        double shots = Sum(0, t => t.Shots) / (Sum(0, t => t.Shots) + Sum(1, t => t.Shots));
        double ball = Sum(0, t => t.Possession) / (Sum(0, t => t.Possession) + Sum(1, t => t.Possession));
        log.WriteLine($"home share of goals {goals:P1}, shots {shots:P1}, possession {ball:P1}");
        Assert.InRange(goals, .4, .6);
        Assert.InRange(shots, .45, .55);
        Assert.InRange(ball, .47, .53);
    }

    [Fact]
    public void AttacksUseTheWholeGame()
    {
        var all = Season.Value.SelectMany(r => r).ToArray();
        var teams = all.SelectMany(r => r.Match.Teams).ToArray();
        double Each(Func<Stats, double> what) => teams.Sum(what) / all.Length;
        double shots = Each(t => t.Shots), box = Each(t => t.ShotsInBox) / shots, far = Each(t => t.LongShots) / shots, pass = Each(t => t.Completed) / Each(t => t.Attempts);
        double slid = Each(t => t.SlidesWon) / Each(t => t.Slides), stood = Each(t => t.StandingWon) / Each(t => t.StandingTackles);
        log.WriteLine($"a match: shots {shots:F1}, in the box {box:P0}, beyond 20 m {far:P0}, passes {pass:P1}, crosses {Each(t => t.Crosses):F1}, through balls {Each(t => t.Throughs):F1}, " +
            $"runs {Each(t => t.Runs):F0}, slides won {slid:P0} of {Each(t => t.Slides):F1}, standing tackles won {stood:P0} of {Each(t => t.StandingTackles):F1}; " +
            $"depth {all.Average(r => r.Depth):F1} m, width {all.Average(r => r.Width):F1} m, off the ball {all.Average(r => r.OffBall):F2} m/s");
        Assert.InRange(box, .45, .8);
        Assert.InRange(far, .1, .45);
        Assert.InRange(pass, .64, .9);
        Assert.True(Each(t => t.Crosses) >= 2 && Each(t => t.Throughs) >= 2 && Each(t => t.Runs) >= 40, "variety");
        // A slide is timed to reach the ball; a standing tackle is a duel that goes either way.
        Assert.True(Each(t => t.Slides) >= .5 && slid >= .38, "slides");
        Assert.InRange(stood, .4, .7);
        Assert.InRange(all.Average(r => r.Depth), 22, 50);
        Assert.InRange(all.Average(r => r.Width), 38, 62);
        Assert.InRange(all.Average(r => r.OffBall), 1, 5);
    }

    // No formation may be the only right one: every pair meets thirty times, and none takes much more than its share of the goals.
    [Fact]
    public void NoFormationBreaksTheGame()
    {
        var won = new int[3];
        var lost = new int[3];
        var games = Enumerable.Range(0, 180).AsParallel().AsOrdered().Select(i =>
            Play(new Match((uint)(i * 61 + 3), (Shape)(i % 6 is 0 or 1 ? 0 : i % 6 is 2 or 3 ? 1 : 2), (Shape)(i % 6 is 2 or 4 ? 0 : i % 6 is 0 or 5 ? 1 : 2), 240, false)).Match).ToArray();
        for (int i = 0; i < games.Length; i++)
        {
            int home = i % 6 is 0 or 1 ? 0 : i % 6 is 2 or 3 ? 1 : 2, away = i % 6 is 2 or 4 ? 0 : i % 6 is 0 or 5 ? 1 : 2;
            won[home] += games[i].Teams[0].Goals; lost[home] += games[i].Teams[1].Goals;
            won[away] += games[i].Teams[1].Goals; lost[away] += games[i].Teams[0].Goals;
        }
        for (int s = 0; s < 3; s++)
        {
            log.WriteLine($"{(Shape)s}: {won[s]} goals for, {lost[s]} against in {games.Length * 2 / 3} matches");
            Assert.InRange(won[s] / (double)(won[s] + lost[s]), .38, .62);
        }
    }

    [Fact]
    public void HigherDifficultyBeatsLower()
    {
        // Neighbours are too close to tell apart in forty matches (58 % of the goals for the better one over four hundred).
        foreach (var (high, low, edge) in new[] { (2, 0, 1.25), (3, 1, 1.25), (3, 0, 2) })
        {
            var games = Enumerable.Range(0, 40).AsParallel().Select(i =>
                Play(new Match((uint)(i * 131 + 9), halfSeconds: 360, knockout: false) { Level = { [i % 2] = high, [1 - i % 2] = low } }).Match).ToArray();
            double Sum(int level, Func<Stats, double> what) => games.Sum(m => what(m.Teams[m.Level[0] == level ? 0 : 1]));
            log.WriteLine($"level {high} against {low}: goals {Sum(high, t => t.Goals)} - {Sum(low, t => t.Goals)}, on target {Sum(high, t => t.ShotsOnTarget)} - {Sum(low, t => t.ShotsOnTarget)}, xG {Sum(high, t => t.Xg):F1} - {Sum(low, t => t.Xg):F1}");
            Assert.True(Sum(high, t => t.ShotsOnTarget) > Sum(low, t => t.ShotsOnTarget) * edge, $"level {high} hardly beats {low}");
        }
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
