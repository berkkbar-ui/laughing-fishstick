using FootballSim;

// The first page: both teams face each other, and everything about the match between them stands underneath.
internal sealed class MatchScreen(Menu menu) : Screen(menu)
{
    private const float Band = 694, High = 118;
    private readonly TeamCard home = new(menu, () => (menu.Fixture, 0), Left, "Home", 0), away = new(menu, () => (menu.Fixture, 1), Right - TeamCard.Width, "Away", 1);
    public override float Cover => 0;
    // Kick off, so that one press is enough.
    public override int First => 2;

    // Online both may have the same club. Here there are two.
    public override void Opened()
    {
        if (Fixture.Teams[0].Club != Fixture.Teams[1].Club) return;
        Fixture.Send(1, Fixture.Known(Club.Unlike(Fixture.Teams[0].Club)));
        Menu.Changed();
    }

    public override void Build()
    {
        Choice(Left, Band, 266, High, "Opponent", () => Fixture.TwoPlayers ? "Player 2" : "Computer", _ => { Fixture.TwoPlayers = !Fixture.TwoPlayers; Menu.Changed(); }, Look.Tile);
        Choice(Left + 278, Band, 266, High, "Difficulty", () => Fixture.Levels[Fixture.Level], d => { Fixture.Level = Turned(Fixture.Level, d, Fixture.Levels.Length); Menu.Changed(); }, Look.Tile);
        Button(Left + 556, Band, 360, High, "Kick off", () => Menu.Start(), true, Icon.Ball);
        Choice(Right - 544, Band, 266, High, "Half length", () => $"{Fixture.HalfMinutes[Fixture.Half]} min", d => { Fixture.Half = Turned(Fixture.Half, d, Fixture.HalfMinutes.Length); Menu.Changed(); }, Look.Tile);
        Choice(Right - 266, Band, 266, High, "Kick-off time", () => Stadium.HourNames[Fixture.Hour], d => { Fixture.Hour = Turned(Fixture.Hour, d, Stadium.HourNames.Length); Menu.Changed(); }, Look.Tile);
        home.Build(Rows);
        away.Build(Rows);
    }

    public override void Behind()
    {
        home.Behind("Player 1");
        away.Behind(Fixture.TwoPlayers ? "Player 2" : "Computer");
    }

    public override void Over()
    {
        home.Over();
        away.Over();
    }
}
