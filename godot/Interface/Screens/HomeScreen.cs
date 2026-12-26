using Godot;

// The first page: what there is to do, on a panel at the left, and beside it on the pitch the captain of the player's club.
internal sealed class HomeScreen(Menu menu) : Screen(menu)
{
    public const float Panel = 620;
    public override float Cover => 0;

    // Another kind of match is another line here.
    public override void Build()
    {
        const float from = 336, high = 112;
        Entry(from, Panel + 20, high, "Kick off", () => Menu.Enter(Menu.Page.Setup), "Against the computer, or two at this machine");
        Entry(from + high, Panel + 20, high, "Play online", () => Menu.Enter(Menu.Page.Online), "Against a friend, with a code");
        Entry(from + 2 * high, Panel + 20, high, "My team", () => Menu.Squad(0), "Line-up, bench, formation and roles");
        Entry(from + 3 * high, Panel + 20, high, "Settings", () => Menu.Enter(Menu.Page.Settings), "Picture, sound, camera, help and controls");
    }

    public override void Behind()
    {
        Paint.Box(-400, -200, 400 + Panel, 1300, Palette.Paper);
        // The kick-off spot in its circle.
        Paint.Line(-400, 118, 82, 118, Palette.Ink, 9);
        Paint.Arc(136, 118, 54, 0, Mathf.Tau, Palette.Ink, 9);
        Paint.Dot(136, 118, 11, Paint.Lead);
        Paint.Text("Football", 64, 232, 26, Palette.Quiet, 0, Painter.Title);
        Paint.Text("Kick Off", 60, 304, 84, Palette.Ink, 0, Painter.Title);
        for (int i = 1; i < Rows.Count; i++) Paint.Box(Left, Rows[i].Area.Position.Y, Panel - Left - 40, 1, Palette.Track);
        Plate();
    }

    // Whose captain that is.
    private void Plate()
    {
        var team = Fixture.Teams[0];
        var club = Fixture.Club(0);
        const float w = 470, h = 96, x = Right - w, y = 768;
        Paint.Sheet(x, y, w, h);
        Paint.Box(x, y, h, h, club.Shirt);
        Paint.Crest(club, x + h / 2, y + h / 2, .68f);
        Paint.Text(club.Name, x + h + 20, y + 46, 34, Palette.Ink, 0, Painter.Title);
        Paint.Text($"{Fixture.Shapes[(int)team.Shape]},  captain {Fixture.Player(Fixture.Captain(0))}", x + h + 21, y + 74, 17, Palette.Quiet, 0, Painter.Plain);
        Paint.Text(Painter.Number(team.Rating), x + w - 22, y + 64, 46, Palette.Ink, -1, Painter.Figures);
    }
}
