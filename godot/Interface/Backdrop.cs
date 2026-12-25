using Godot;

// Behind the menus stands the player's club: its sash across the whole picture and its crest as large as a poster, which both move a little. On the pages
// behind the first one the crest is gone and the sash has drawn back.
internal sealed class Backdrop
{
    private static readonly Vector2 Middle = new(1150, 372);
    private const float Size = 4.9f;
    private readonly ColorRect cloth = new() { Size = new(1600, 900), MouseFilter = Control.MouseFilterEnum.Ignore, Material = Shaders.Material("backdrop") };
    private readonly Painter poster, echo;
    private Club? club;
    // 1 on the first page, 0 on the others.
    private float open = 1, time;

    public Backdrop(Node layer)
    {
        layer.AddChild(cloth);
        echo = new(layer, Rings);
        poster = new(layer, Poster);
        poster.Board.PivotOffset = Middle;
    }

    private void Set(string name, Variant value) => ((ShaderMaterial)cloth.Material).SetShaderParameter(name, value);

    // Every picture. shown: whether it is there at all. home: whether this is the first page.
    public void Update(float dt, Club wears, bool shown, bool home)
    {
        cloth.Visible = echo.Board.Visible = poster.Board.Visible = shown;
        if (!shown) return;
        if (club != wears)
        {
            club = wears;
            foreach (var (name, color) in new[] { ("shirt", wears.Shirt), ("trim", wears.Trim), ("second", wears.Second), ("ink", Palette.Ink) }) Set(name, color);
            poster.Board.QueueRedraw();
        }
        time += dt;
        open = Settings.Tested ? home ? 1 : 0 : Mathf.MoveToward(open, home ? 1 : 0, dt * 3.5f);
        float there = Mathf.SmoothStep(0, 1, open);
        Set("open", there);
        echo.Board.Visible = poster.Board.Visible = there > 0;
        if (there == 0) return;
        poster.Board.Modulate = new(1, 1, 1, there);
        poster.Board.Position = new((1 - there) * 260, 5 * Mathf.Sin(time * .6f));
        echo.Board.Modulate = poster.Board.Modulate;
        echo.Board.QueueRedraw();
    }

    private void Poster()
    {
        if (club == null) return;
        poster.Crest(club, Middle.X, Middle.Y, Size);
        // Half of it lies in the shade.
        poster.Shade(Middle.X, Middle.Y, Size * 1.07f, new(Palette.Ink, .16f));
        poster.Text(club.Name.ToUpperInvariant(), Middle.X - 300, 806, 128, club.Print, 600, Painter.Bold);
    }

    // Outlines of the crest that grow away from it and fade.
    private void Rings()
    {
        for (int i = 0; i < 4; i++)
        {
            float way = (i + time * .09f) % 4;
            echo.Outline(Middle.X, Middle.Y, Size * 1.13f + way * .85f, new(Palette.Ice, .17f * Mathf.Min(way * 3, 1) * (1 - way / 4)), 3);
        }
    }
}
