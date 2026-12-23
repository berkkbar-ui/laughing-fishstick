using Godot;

// Names and numbers for the backs of the shirts, drawn once into an atlas of 6 x 4 cells, one per player.
public partial class KickOff
{
    private const int LetterColumns = 6, LetterRows = 4, LetterCell = 256;
    internal static ViewportTexture Letters { get; private set; } = null!;

    private void PrintLetters()
    {
        var page = new SubViewport
        {
            Size = new(LetterColumns * LetterCell, LetterRows * LetterCell),
            TransparentBg = true,
            Disable3D = true,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Once
        };
        AddChild(page);
        var font = GD.Load<Font>("res://fonts/BarlowCondensed-Bold.ttf");
        for (int i = 0; i < 22; i++)
        {
            var corner = new Vector2(i % LetterColumns, i / LetterColumns) * LetterCell;
            Print(Names[i].ToUpperInvariant(), corner, .22f * LetterCell, 54);
            Print($"{i % 11 + 1}", corner + new Vector2(0, .24f * LetterCell), .76f * LetterCell, 212);
        }
        Letters = page.GetTexture();

        void Print(string text, Vector2 at, float height, int size)
        {
            var label = new Label
            {
                Text = text,
                Position = at,
                Size = new(LetterCell, height),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
                ClipText = true
            };
            label.AddThemeFontOverride("font", font);
            label.AddThemeFontSizeOverride("font_size", size);
            label.AddThemeColorOverride("font_color", Colors.White);
            page.AddChild(label);
        }
    }
}
