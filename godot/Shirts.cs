using Godot;

// Names and numbers for the backs of the shirts: an atlas of 6 x 4 cells, one per player. The last cells stay blank.
internal sealed class Shirts
{
    public const int Columns = 6, Rows = 4, Blank = 23;
    private const int Cell = 256;
    private readonly SubViewport page;
    private readonly Label[] names = new Label[22];

    public Shirts(Node parent)
    {
        page = new SubViewport { Size = new(Columns * Cell, Rows * Cell), TransparentBg = true, Disable3D = true };
        parent.AddChild(page);
        var font = GD.Load<Font>("res://fonts/BarlowCondensed-Bold.ttf");
        for (int i = 0; i < names.Length; i++)
        {
            var corner = new Vector2(i % Columns, i / Columns) * Cell;
            names[i] = Print("", corner, .22f * Cell, 54);
            Print($"{i % 11 + 1}", corner + new Vector2(0, .24f * Cell), .76f * Cell, 212);
        }

        Label Print(string text, Vector2 at, float height, int size)
        {
            var label = new Label
            {
                Text = text,
                Position = at,
                Size = new(Cell, height),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ClipText = true
            };
            label.AddThemeFontOverride("font", font);
            label.AddThemeFontSizeOverride("font_size", size);
            label.AddThemeColorOverride("font_color", Colors.White);
            page.AddChild(label);
            return label;
        }
    }

    public Texture2D Texture => page.GetTexture();

    public void Print(Fixture fixture)
    {
        for (int i = 0; i < names.Length; i++) names[i].Text = fixture.Player(i).ToUpperInvariant();
        page.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }
}
