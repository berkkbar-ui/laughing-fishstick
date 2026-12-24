using Godot;
using FootballSim;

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
    public const int KeeperSheet = 4;
    public static Color KeeperShirt(int team) => new(team == 0 ? "19c98f" : "f07ab4");
    public string Name => Squads.Clubs[System.Array.IndexOf(All, this)].Name;
}

// What the two sides agree on before a match.
internal sealed class Fixture
{
    public static readonly int[] HalfMinutes = [3, 4, 5, 6];
    public static readonly string[] Shapes = ["4-3-3", "4-4-2", "3-5-2"], Levels = ["Beginner", "Amateur", "Professional", "World Class"];
    public readonly Lineup[] Teams = [Lineup.Of(0), Lineup.Of(1)];
    public bool TwoPlayers;
    // Hour: when the match is played, see Stadium.HourNames.
    public int Half, Level = 2, Hour = 2;
    public Club Club(int team) => global::Club.All[Teams[team].Club];
    // Players by their id in the match, 0 to 21.
    public int Number(int id) => Teams[id / 11].Players[id % 11].Number;
    public string Player(int id) => Squads.Clubs[Teams[id / 11].Club].Names[Number(id) - 1];

    // The level is the opponent's. Against the CPU the player's own team-mates stay at Professional.
    public Match Kickoff(uint seed) =>
        new MatchSetup(seed, Teams[0], Teams[1], HalfMinutes[Half] * 60, true, TwoPlayers ? Level : 2, Level).Kickoff();
}
