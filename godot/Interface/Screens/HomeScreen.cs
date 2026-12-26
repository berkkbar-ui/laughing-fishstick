using Godot;
using FootballSim;

// The first page: what there is to do on tiles with a picture each, and beside them on the pitch the captain of the player's club, in the dark.
internal sealed class HomeScreen(Menu menu) : Screen(menu)
{
    private static readonly Texture2D[] pictures = [Picture("match"), Picture("online"), Picture("team"), Picture("settings")];
    private const float Round = 12, Gap = 14;
    public override float Cover => 0;
    public override bool Whole => true;

    private static Texture2D Picture(string name) => GD.Load<Texture2D>($"res://textures/tile_{name}.webp");

    // One large tile and a row of small ones. Another kind of match is another tile here.
    public override void Build()
    {
        const float top = 124, wide = 980, high = 416, narrow = (wide - 2 * Gap) / 3, low = 270;
        Tile(Left, top, wide, high, "Kick off", () => Menu.Enter(Menu.Page.Setup), "Against the computer, or two at this machine");
        Tile(Left, top + high + Gap, narrow, low, "Play online", () => Menu.Enter(Menu.Page.Online), "Against a friend, with a code");
        Tile(Left + narrow + Gap, top + high + Gap, narrow, low, "My team", () => Menu.Squad(0), "Line-up, formation and roles");
        Tile(Left + 2 * (narrow + Gap), top + high + Gap, narrow, low, "Settings", () => Menu.Enter(Menu.Page.Settings), "Picture, sound, help and controls");

        void Tile(float x, float y, float w, float h, string name, System.Action act, string help) => Rows.Add(new(new(x, y, w, h), name, Look.Bare, act, Help: help));
    }

    // The stadium sinks into the dark on the left, and at the top and the bottom.
    public override void Behind()
    {
        Color dark = Palette.Coal, clear = new(dark, 0);
        Paint.Box(-400, -200, 1200, 1300, new(dark, .985f));
        Paint.Shade(800, -200, 640, 1300, new(dark, .985f), new(dark, .10f));
        Paint.Shade(800, -200, 1200, 380, dark, dark, clear, clear);
        Paint.Shade(800, 600, 1200, 300, clear, clear, dark, dark);
        Paint.Box(800, 900, 1200, 200, dark);
    }

    public override void Over()
    {
        Menu.Words();
        for (int i = 0; i < Rows.Count; i++) if (i != Menu.Cursor) Tile(i, false);
        Tile(Menu.Cursor, true);
        Captain();
        // What the buttons do.
        const float y = 868;
        float x = Paint.Hint(Prompts.Menu("A"), "Select", Left, y) + 28;
        Paint.Hint(Prompts.Menu("B"), "Quit", x, y);
        Paint.Text(Menu.Version, Right, y + 6, 17, Palette.Ash, -1, Painter.Body);
    }

    private void Tile(int i, bool on)
    {
        var (row, large) = (Rows[i], i == 0);
        var area = on ? row.Area.Grow(large ? 5 : 4) : row.Area;
        Paint.Card(pictures[i], area, Round, Colors.White, Colors.White);
        // Dark enough at the bottom for what is written there, and all over while the cursor is elsewhere.
        var dark = Palette.Coal;
        Paint.Card(null, area, Round, new(dark, on ? 0 : .30f), new(dark, on ? .82f : .90f));
        if (on) Paint.Ring(area.Grow(4), Round + 4, Palette.Ember, 4);
        float x = area.Position.X + (large ? 30 : 22), low = area.End.Y - (large ? 30 : 22);
        // What it is for is said once the cursor is there.
        if (on) Paint.Text(row.Help, x, low, large ? 21 : 18, Palette.Chalk, 0, Painter.Body);
        Paint.Text(row.Name, x, on ? low - (large ? 34 : 28) : low, large ? 50 : 30, Palette.Chalk, 0, Painter.Name);
    }

    // Who stands there, and for whom.
    private void Captain()
    {
        int captain = Fixture.Captain(0);
        var (club, team) = (Fixture.Club(0), Fixture.Teams[0]);
        string name = Fixture.Player(captain), number = Painter.Number(Fixture.Number(captain));
        const float y = 806;
        Paint.Text(name, Right, y - 28, 36, Palette.Chalk, -1, Painter.Name);
        Paint.Text(number, Right - Painter.Width(name, 36, Painter.Name) - 14, y - 28, 36, Palette.Ember, -1, Painter.Name);
        Paint.Text($"Captain, {club.Name}", Right, y, 19, Palette.Ash, -1, Painter.Body);
        // His club at the top.
        Paint.Crest(club, Right - 20, 62, .34f);
        Paint.Text(club.Name, Right - 54, 59, 21, Palette.Chalk, -1, Painter.Name);
        Paint.Text($"{Fixture.Shapes[(int)team.Shape]}   Overall {team.Rating}", Right - 54, 81, 16, Palette.Ash, -1, Painter.Body);
    }
}
