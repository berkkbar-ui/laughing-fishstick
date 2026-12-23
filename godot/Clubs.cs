using Godot;

// A club: its colours and its eleven. The index in All is also the number of its kit sheet (tools/blender/textures.py).
// All clubs and names are invented.
internal sealed record Club(string Name, string Short, Color Shirt, Color Shorts, Color Second, Color Trim, Color Print, string[] Squad)
{
    public static readonly Club[] All =
    [
        new("Harbour", "HBR", new("1f5fc4"), new("0c1b3d"), new("4a83d8"), new("0d2149"), new("fbfbf6"),
            ["Reed", "Okafor", "Costa", "Ishikawa", "Bennett", "Silva", "Navarro", "Arslan", "Doyle", "Vega", "Bako"]),
        new("Atlas", "ATL", new("c8232e"), new("f6f1e7"), new("f4efe6"), new("7c0f18"), new("fbfbf6"),
            ["Novak", "Santos", "Kane", "Idris", "Paz", "Andersen", "Keller", "Torres", "Aydin", "Park", "Sato"]),
        new("Union", "UNI", new("f2c01d"), new("14171d"), new("14171d"), new("14171d"), new("10141c"),
            ["Lindqvist", "Mensah", "Duarte", "Wolff", "Petrov", "Achebe", "Romano", "Haddad", "Quinn", "Moreau", "Tanaka"]),
        new("Rovers", "ROV", new("5b2a8c"), new("f1ecf7"), new("f1ecf7"), new("2b1147"), new("fbfbf6"),
            ["Walsh", "Diallo", "Ferrer", "Kowalski", "Marsh", "Osei", "Lund", "Baptiste", "Rahman", "Castro", "Yilmaz"])
    ];
    public const int KeeperSheet = 4;
    public static Color KeeperShirt(int team) => new(team == 0 ? "19c98f" : "f07ab4");
}

// What the two sides agree on before a match.
internal sealed class Fixture
{
    public static readonly int[] HalfMinutes = [3, 5, 10, 45];
    public static readonly string[] Shapes = ["4-3-3", "4-4-2", "3-5-2"], Levels = ["Beginner", "Amateur", "Professional", "World Class"];
    public readonly int[] Clubs = [0, 1], Shape = [0, 0];
    public bool TwoPlayers;
    public int Half, Level = 2;
    public Club Club(int team) => global::Club.All[Clubs[team]];
    public string Player(int id) => Club(id / 11).Squad[id % 11];

    public FootballSim.Match Kickoff(uint seed)
    {
        var match = new FootballSim.Match(seed, (FootballSim.Shape)Shape[0], (FootballSim.Shape)Shape[1], HalfMinutes[Half] * 60);
        // The level is the opponent's. Against the CPU the player's own team-mates stay at the baseline.
        match.Level[0] = TwoPlayers ? Level : 2;
        match.Level[1] = Level;
        return match;
    }
}
