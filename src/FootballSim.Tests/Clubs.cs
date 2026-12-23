namespace FootballSim.Tests;

// Clubs are kits and crests. Both teams draw pace and skill from the same distribution.
public class Clubs
{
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
