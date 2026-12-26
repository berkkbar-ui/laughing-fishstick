using Godot;
using FootballSim;
using System;
using System.Linq;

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
    // The change colours of the visitors, for matches in which somebody could take the two teams for one.
    private static readonly Club[] Changes =
    [
        All[0] with { Shirt = new("eef1f5"), Shorts = new("eef1f5"), Second = new("4a83d8"), Print = new("0d2149") },
        All[1] with { Shirt = new("23262d"), Shorts = new("23262d"), Second = new("c8232e"), Trim = new("7c0f18") },
        All[2] with { Shirt = new("14171d"), Shorts = new("f2c01d"), Second = new("f2c01d"), Trim = new("f2c01d"), Print = new("f2c01d") },
        All[3] with { Shirt = new("f1ecf7"), Shorts = new("5b2a8c"), Second = new("5b2a8c"), Print = new("2b1147") }
    ];
    public const int KeeperSheet = 4;
    public int Index => Array.FindIndex(All, c => c.Short == Short);
    public string Name => Squads.Clubs[Index].Name;
    public Club Change => Changes[Index];

    // What a goalkeeper can wear, and what each side wears against each other one: whether the visitors change, and both keepers' colours.
    private static readonly Color[] KeeperShirts = [new("2fd0a0"), new("f59ac0"), new("f58220"), new("35b8e0"), new("b4dc3c"), new("0e8f86"), new("ff6f61"), new("9b6be0"), new("f7ee5a"), new("8c3b2a")];
    public static readonly Color Official = new("1c1f25");
    public const float Alike = .15f;
    private static readonly (bool Change, Color Home, Color Away)[,] Strips = Choose();
    public static (bool Change, Color Home, Color Away) Strip(int home, int away) => Strips[home, away];

    // The next club against which neither side has to change its shirts.
    public static int Unlike(int club) => Enumerable.Range(1, All.Length).Select(i => (club + i) % All.Length).First(other => !Strips[club, other].Change && !Strips[other, club].Change);

    private static (bool, Color, Color)[,] Choose()
    {
        var result = new (bool, Color, Color)[All.Length, All.Length];
        var grass = new Color("60903e");
        for (int h = 0; h < All.Length; h++)
            for (int a = 0; a < All.Length; a++)
            {
                bool change = h == a || Palette.Apart(All[h].Shirt, All[a].Shirt) < Alike;
                Color home = All[h].Shirt, away = (change ? Changes[a] : All[a]).Shirt;
                // As far as possible from everybody else on the pitch, and a little less strictly from the grass and from the keeper at the other end.
                float Clear(Color c) => Mathf.Min(Mathf.Min(Palette.Apart(c, home), Palette.Apart(c, away)), Mathf.Min(Palette.Apart(c, Official), Palette.Apart(c, grass) * 1.3f));
                var first = KeeperShirts.MaxBy(Clear);
                result[h, a] = (change, first, KeeperShirts.MaxBy(c => Mathf.Min(Clear(c), Palette.Apart(c, first) * 1.4f)));
            }
        return result;
    }
}

// What the two sides agree on before a match.
internal sealed class Fixture
{
    public static readonly int[] HalfMinutes = [3, 4, 5, 6];
    public static readonly string[] Shapes = ["4-3-3", "4-4-2", "3-5-2", "4-2-3-1", "5-3-2", "3-4-3"], Levels = ["Beginner", "Amateur", "Professional", "World Class"];
    public readonly Lineup[] Teams = [Lineup.Of(0), Lineup.Of(1)];
    // Each club as it was last sent out, with everything that has been changed about it.
    private readonly Lineup?[] known = new Lineup?[global::Club.All.Length];
    public Lineup Known(int club) => known[club] ?? Lineup.Of(club);
    public void Send(int side, Lineup team) => Teams[side] = known[team.Club] = team;
    // Remember a club that does not play now.
    public void Keep(Lineup team) => known[team.Club] = team;
    public bool TwoPlayers;
    // The side of the person at this machine. When two play at it, the other side is the second one's.
    public int Seat;
    // Hour: when the match is played, see Stadium.HourNames.
    public int Half, Level = 2, Hour = 2;
    // The level that would make for a closer match after one that was won or lost by so many goals, or null when this one fits.
    public int? Fitting(int margin) => TwoPlayers ? null : margin >= 2 && Level < Levels.Length - 1 ? Level + 1 : margin <= -2 && Level > 0 ? Level - 1 : null;

    // What a side wears. The visitors change when their shirts could be taken for the others, also by somebody who does not see every colour.
    public Club Club(int team) => global::Club.All[Teams[team].Club] is var club && team == 1 && global::Club.Strip(Teams[0].Club, Teams[1].Club).Change ? club.Change : club;
    public Color Keeper(int team) => global::Club.Strip(Teams[0].Club, Teams[1].Club) is var strip && team == 0 ? strip.Home : strip.Away;
    // Whether somebody at this machine plays this side.
    public bool Ours(int team) => team == Seat || TwoPlayers;
    // Players by their id in the match, 0 to 21.
    public int Number(int id) => (Match?.Players[id].Who ?? Teams[id / 11].Players[id % 11]).Number;
    public string Player(int id) => Named(id / 11, Number(id));
    public string Named(int team, int number) => Squads.Clubs[Teams[team].Club].Names[number - 1];
    // Who wears the armband, by his id in the match: the number ten, or the next in line while he is not on the pitch. then: the numbers of all 22 at
    // another moment.
    public int Captain(int team, int[]? then = null)
    {
        foreach (int number in (ReadOnlySpan<int>)[10, 4, 8, 3, 7, 6, 2, 5, 9])
            for (int id = team * 11 + 1; id < team * 11 + 11; id++)
                if ((then?[id] ?? Number(id)) == number) return id;
        return team * 11 + 1;
    }
    // The match that is played with it, in which others may have come on.
    public Match? Match;

    // What was agreed with an opponent on another machine. The hour is this machine's own affair.
    public static Fixture Agreed(MatchSetup setup, int seat, int hour)
    {
        var fixture = new Fixture { Seat = seat, Hour = hour, Half = Math.Max(0, Array.IndexOf(HalfMinutes, setup.HalfSeconds / 60)) };
        (fixture.Teams[0], fixture.Teams[1]) = (setup.Home, setup.Away);
        return fixture;
    }

    // The level is the opponent's. Against the CPU the player's own team-mates stay at Professional.
    public Match Kickoff(uint seed) =>
        new MatchSetup(seed, Teams[0], Teams[1], HalfMinutes[Half] * 60, true, TwoPlayers ? Level : 2, Level).Kickoff();
}
