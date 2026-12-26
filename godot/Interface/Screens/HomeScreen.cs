using Godot;
using FootballSim;

// The first page: what there is to do on a few plain tiles, and beside them on the pitch, in full light, the captain of the player's club.
internal sealed class HomeScreen(Menu menu) : Screen(menu)
{
    private const float Wide = 820, Gap = 16, Upper = 196;
    private const int Round = 22;
    public override float Cover => 0;
    public override bool Whole => true;

    // One large tile and a row of small ones. Another kind of match is another tile here.
    public override void Build()
    {
        const float high = 300, narrow = (Wide - 2 * Gap) / 3, low = 190, second = Upper + high + Gap;
        Tile(Left, Upper, Wide, high, "Kick off", () => Menu.Enter(Menu.Page.Setup), "Against the computer, or two at this machine");
        Tile(Left, second, narrow, low, "Play online", () => Menu.Enter(Menu.Page.Online), "A friend and a code");
        Tile(Left + narrow + Gap, second, narrow, low, "My team", () => Menu.Squad(0), $"{Fixture.Club(0).Name}, {Fixture.Shapes[(int)Fixture.Teams[0].Shape]}");
        Tile(Left + 2 * (narrow + Gap), second, narrow, low, "Settings", () => Menu.Enter(Menu.Page.Settings), "Picture, sound, controls");

        void Tile(float x, float y, float w, float h, string name, System.Action act, string help) => Rows.Add(new(new(x, y, w, h), name, Look.Bare, act, Help: help));
    }

    // The stadium sinks into the dark behind the tiles and nowhere else: nothing lies over the man.
    public override void Behind()
    {
        Color dark = Palette.Coal, clear = new(dark, 0);
        const float from = 480, to = 1040, step = (to - from) / 16;
        Paint.Box(-400, -200, 400 + from, 1300, new(dark, Deep(from)));
        for (float x = from; x < to; x += step) Paint.Shade(x, -200, step, 1300, new(dark, Deep(x)), new(dark, Deep(x + step)));
        // His name needs a little of it as well.
        Paint.Shade(1040, 730, 960, 170, clear, clear, new(dark, .78f), clear);

        static float Deep(float x) => .97f * (1 - Mathf.SmoothStep(from, to, x));
    }

    public override void Over()
    {
        float kick = Left + Painter.Width("Football ", 40, Painter.Name);
        Paint.Text("Football", Left, 118, 40, Palette.Chalk, 0, Painter.Name);
        Paint.Text("Kick Off", kick, 118, 40, Palette.Ember, 0, Painter.Name);
        Paint.Text(Menu.Version, kick + Painter.Width("Kick Off", 40, Painter.Name) + 16, 118, 17, Palette.Ash, 0, Painter.Body);
        for (int i = 0; i < Rows.Count; i++) Tile(i);
        // The line around the chosen one glides from tile to tile.
        Paint.Surface(Menu.Light.Grow(5), Round + 5, default, 0, Palette.Ember, 3);
        Captain();
        // What the buttons do.
        const float y = 822;
        float x = Paint.Hint(Prompts.Menu("A"), "Select", Left, y) + 28;
        Paint.Hint(Prompts.Menu("B"), "Quit", x, y);
    }

    private void Tile(int i)
    {
        var (row, large) = (Rows[i], i == 0);
        // How far the light has come to this tile, from 0 to 1.
        float on = 1 - Mathf.Clamp((Menu.Light.GetCenter() - row.Area.GetCenter()).Length() / 160, 0, 1);
        Paint.Surface(row.Area, Round, Palette.Tile.Lerp(Palette.Lifted, on), on);
        float x = row.Area.Position.X + (large ? 34 : 24), low = row.Area.End.Y - (large ? 34 : 26);
        Paint.Text(row.Help, x, low, large ? 21 : 17, Palette.Ash.Lerp(Palette.Chalk, on * .6f), 0, Painter.Body);
        Paint.Text(row.Name, x, low - (large ? 38 : 30), large ? 54 : 29, Palette.Chalk, 0, Painter.Name);
        if (large) Fixtures(row.Area);
    }

    // Who will play whom, as it was chosen last.
    private void Fixtures(Rect2 area)
    {
        float x = area.End.X - 224, y = area.Position.Y + 96;
        for (int side = 0; side < 2; side++) Paint.Crest(Fixture.Club(side), x + side * 150, y, .78f);
        Paint.Text("v", x, y + 8, 24, Palette.Ash, 150, Painter.Name);
    }

    // Who stands there, and for whom.
    private void Captain()
    {
        int captain = Fixture.Captain(0);
        string name = Fixture.Player(captain), number = Painter.Number(Fixture.Number(captain));
        const float y = 828;
        Paint.Text(name, Right, y - 28, 36, Palette.Chalk, -1, Painter.Name);
        Paint.Text(number, Right - Painter.Width(name, 36, Painter.Name) - 14, y - 28, 36, Palette.Ember, -1, Painter.Name);
        Paint.Text($"Captain, {Fixture.Club(0).Name}", Right, y, 19, Palette.Chalk, -1, Painter.Body);
    }
}
