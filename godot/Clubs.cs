using Godot;
using FootballSim;
using System;

// A club's colours. The index in All is also its number in Squads.txt, which holds its name and players, and the number of its
// kit sheet (tools/blender/textures.py). All clubs and names are invented.
internal sealed record Club(string Short, Color Shirt, Color Shorts, Color Second, Color Trim, Color Print)
{
    public static readonly Club[] All =
    [
        new("HBR", new("1f5fc4"), new("0c1b3d"), new("4a83d8"), new("0d2149"), new("fbfbf6")),
        new("ATL", new("c8232e"), new("f6f1e7"), new("f4efe6"), new("7c0f18"), new("fbfbf6")),
        new("UNI", new("f2c01d"), new("14171d"), new("14171d"), new("14171d"), new("10141c")),
        new("ROV", new("5b2a8c"), new("f1ecf7"), new("f1ecf7"), new("2b1147"), new("fbfbf6"))
    ];
    // The change colours of the visitors when both sides play with the same club.
    private static readonly Club[] Changes =
    [
        All[0] with { Shirt = new("eef1f5"), Shorts = new("eef1f5"), Second = new("4a83d8"), Print = new("0d2149") },
        All[1] with { Shirt = new("23262d"), Shorts = new("23262d"), Second = new("c8232e"), Trim = new("7c0f18") },
        All[2] with { Shirt = new("14171d"), Shorts = new("f2c01d"), Second = new("f2c01d"), Trim = new("f2c01d"), Print = new("f2c01d") },
        All[3] with { Shirt = new("f1ecf7"), Shorts = new("5b2a8c"), Second = new("5b2a8c"), Print = new("2b1147") }
    ];
    public const int KeeperSheet = 4;
    public static Color KeeperShirt(int team) => new(team == 0 ? "19c98f" : "f07ab4");
    public int Index => Array.FindIndex(All, c => c.Short == Short);
    public string Name => Squads.Clubs[Index].Name;
    public Club Change => Changes[Index];
}

// What the two sides agree on before a match.
internal sealed class Fixture
{
    public static readonly int[] HalfMinutes = [3, 4, 5, 6];
    public static readonly string[] Shapes = ["4-3-3", "4-4-2", "3-5-2"], Levels = ["Beginner", "Amateur", "Professional", "World Class"];
    public readonly Lineup[] Teams = [Lineup.Of(0), Lineup.Of(1)];
    public bool TwoPlayers;
    // The side of the person at this machine. When two play at it, the other side is the second one's.
    public int Seat;
    // Hour: when the match is played, see Stadium.HourNames.
    public int Half, Level = 2, Hour = 2;
    // The level that would make for a closer match after one that was won or lost by so many goals, or null when this one fits.
    public int? Fitting(int margin) => TwoPlayers ? null : margin >= 2 && Level < Levels.Length - 1 ? Level + 1 : margin <= -2 && Level > 0 ? Level - 1 : null;

    public Club Club(int team) => team == 1 && Teams[0].Club == Teams[1].Club ? global::Club.All[Teams[1].Club].Change : global::Club.All[Teams[team].Club];
    // Whether somebody at this machine plays this side.
    public bool Ours(int team) => team == Seat || TwoPlayers;
    // Players by their id in the match, 0 to 21.
    public int Number(int id) => Teams[id / 11].Players[id % 11].Number;
    public string Player(int id) => Squads.Clubs[Teams[id / 11].Club].Names[Number(id) - 1];

    // What was agreed with an opponent on another machine. The hour is this machine's own affair.
    public static Fixture Agreed(MatchSetup setup, int seat, int hour)
    {
        var fixture = new Fixture { Seat = seat, Hour = hour, Half = Math.Max(0, Array.IndexOf(HalfMinutes, setup.HalfSeconds / 60)) };
        (fixture.Teams[0], fixture.Teams[1]) = (setup.Home, setup.Away);
        return fixture;
    }

    // The setup of a match against somebody on another machine, who names his own team. Everyone's team-mates are Professional.
    public MatchSetup Offer(uint seed) => new(seed, Teams[0], Teams[1], HalfMinutes[Half] * 60, true, 2, 2);

    // The level is the opponent's. Against the CPU the player's own team-mates stay at Professional.
    public Match Kickoff(uint seed) =>
        new MatchSetup(seed, Teams[0], Teams[1], HalfMinutes[Half] * 60, true, TwoPlayers ? Level : 2, Level).Kickoff();
}
