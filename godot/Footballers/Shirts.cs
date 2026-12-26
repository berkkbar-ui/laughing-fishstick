using Godot;

// What is printed on the kits: one cell each for the names and numbers of the 22 players, then the two clubs' badges.
// Lettering is white on a black outline; cloth.gdshader gives both their colours.
internal sealed class Shirts
{
    public const int Columns = 6, Rows = 4, Badge = 22;
    private const int Cell = 320;
    private readonly SubViewport page;
    private readonly Label[] names = new Label[22], numbers = new Label[22];
    private readonly Painter badges;
    private Fixture? fixture;

    public Shirts(Node parent)
    {
        page = new SubViewport { Size = new(Columns * Cell, Rows * Cell), TransparentBg = true, Disable3D = true };
        parent.AddChild(page);
        var font = GD.Load<Font>("res://fonts/Print.ttf");
        for (int i = 0; i < names.Length; i++)
        {
            var corner = Corner(i);
            names[i] = Print("", corner, .22f * Cell, 60, 5);
            numbers[i] = Print("", corner + new Vector2(0, .24f * Cell), .76f * Cell, 236, 14);
        }
        badges = new Painter(page, DrawBadges);
        badges.Board.Size = page.Size;

        Label Print(string text, Vector2 at, float height, int size, int outline)
        {
            // A box of its own for each word keeps tall figures out of the cell below.
            var box = new Control { Position = at, Size = new(Cell, height), ClipContents = true };
            page.AddChild(box);
            var label = new Label
            {
                Text = text,
                Position = new(0, height / 2 - size),
                Size = new(Cell, size * 2),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center
            };
            label.AddThemeFontOverride("font", font);
            label.AddThemeFontSizeOverride("font_size", size);
            label.AddThemeColorOverride("font_color", Colors.White);
            label.AddThemeColorOverride("font_outline_color", Colors.Black);
            label.AddThemeConstantOverride("outline_size", outline);
            box.AddChild(label);
            return label;
        }
    }

    public Texture2D Texture => page.GetTexture();

    // The corner of a cell as shares of the page.
    public static Vector2 Place(int cell) => new(cell % Columns / (float)Columns, cell / Columns / (float)Rows);

    private static Vector2 Corner(int cell) => new Vector2(cell % Columns, cell / Columns) * Cell;

    // men: the numbers of all 22.
    public void Print(Fixture fixture, (int Number, bool Band)[] men)
    {
        this.fixture = fixture;
        for (int i = 0; i < names.Length; i++) (names[i].Text, numbers[i].Text) = (fixture.Named(i / 11, men[i].Number).ToUpperInvariant(), $"{men[i].Number}");
        badges.Board.QueueRedraw();
        page.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    private void DrawBadges()
    {
        if (fixture == null) return;
        for (int t = 0; t < 2; t++)
        {
            var middle = Corner(Badge + t) + Vector2.One * Cell / 2;
            badges.Crest(fixture.Club(t), middle.X, middle.Y, 2.4f);
        }
    }
}
