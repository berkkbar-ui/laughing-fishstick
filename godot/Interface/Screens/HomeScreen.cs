using Godot;
using FootballSim;

// The first page: what there is to do on tiles with a picture each, and beside them on the pitch the captain of the player's club.
internal sealed class HomeScreen(Menu menu) : Screen(menu)
{
    private static readonly Texture2D[] pictures = [Picture("match"), Picture("online"), Picture("team")];
    private const float Label = 84;
    public override float Cover => 0;

    private static Texture2D Picture(string name) => GD.Load<Texture2D>($"res://textures/tile_{name}.webp");

    // Another kind of match is another tile here.
    public override void Build()
    {
        const float wide = 552, narrow = 340, gap = 8, high = 540, small = (high - gap) / 2;
        Tile(Left, Top, wide, high, "Kick off", () => Menu.Enter(Menu.Page.Setup), "Against the computer, or two at this machine");
        Tile(Left + wide + gap, Top, narrow, small, "Play online", () => Menu.Enter(Menu.Page.Online), "Against a friend, with a code");
        Tile(Left + wide + gap, Top + small + gap, narrow, small, "My team", () => Menu.Squad(0), "Line-up, formation and roles");
        Tile(Left, Top + high + gap, wide + gap + narrow, Label, "Settings", () => Menu.Enter(Menu.Page.Settings), "Picture, sound, camera, help and controls");

        void Tile(float x, float y, float w, float h, string name, System.Action act, string help) => Rows.Add(new(new(x, y, w, h), name, Look.Bare, act, Help: help));
    }

    public override void Over()
    {
        for (int i = 0; i < Rows.Count; i++)
        {
            var (row, on) = (Rows[i], Menu.Cursor == i);
            var (at, size) = (row.Area.Position, row.Area.Size);
            float line = at.Y + size.Y - Label;
            if (i < pictures.Length) Fill(pictures[i], new(at, new(size.X, size.Y - Label)), on);
            Paint.Box(at.X, line, size.X, Label, on ? Palette.Navy : Palette.Paper);
            if (on) Paint.Box(at.X, line, size.X, 4, Palette.Lime);
            Paint.Text(Painter.Caps(row.Name), at.X + 20, line + 43, i == 0 ? 42 : 35, on ? Palette.Lime : Palette.Ink, 0, Painter.Title);
            Paint.Text(row.Help, at.X + 20, line + 70, 21, on ? Palette.Paper : Palette.Quiet);
        }
        // Who stands there.
        int captain = Fixture.Captain(0);
        string name = Painter.Caps(Fixture.Player(captain));
        float w = Painter.Width(name, 32, Painter.Title) + 150;
        const float y = 744;
        Paint.Plate(Right - w, y, w, 48, new(Palette.Night, .9f), 20, 0);
        Paint.Text(Painter.Number(Fixture.Number(captain)), Right - w + 30, y + 35, 32, Palette.Lime, 0, Painter.Figures);
        Paint.Text(name, Right - w + 72, y + 35, 32, Palette.Paper, 0, Painter.Title);
        Paint.Box(Right - 52, y, 52, 48, Fixture.Club(0).Shirt);
        Paint.Crest(Fixture.Club(0), Right - 26, y + 24, .34f);
    }

    // A picture that fills a tile, whatever the shape of either. It is brighter under the cursor.
    private void Fill(Texture2D picture, Rect2 to, bool on)
    {
        var size = picture.GetSize();
        float scale = Mathf.Max(to.Size.X / size.X, to.Size.Y / size.Y);
        var part = to.Size / scale;
        Paint.Board.DrawTextureRectRegion(picture, to, new((size - part) / 2, part), on ? Colors.White : new(.74f, .74f, .82f));
    }
}
