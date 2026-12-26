using System.IO;
using System.Linq;

// CREDITS.txt in two columns: each work with its first line as a heading.
internal sealed class CreditsScreen(Menu menu) : Screen(menu)
{
    private static readonly string[][] works = Read();
    public override float Cover => .88f;

    private static string[][] Read()
    {
        using var reader = new StreamReader(typeof(CreditsScreen).Assembly.GetManifestResourceStream("credits")!);
        return [.. reader.ReadToEnd().ReplaceLineEndings("\n").Trim().Split("\n\n").Select(work => work.Split('\n'))];
    }

    public override void Build() => Button(Right - 300, Bottom - 72, 300, 56, "Back", Menu.Leave);

    public override void Behind()
    {
        float x = Left, y = Top + 34;
        foreach (var work in works)
        {
            if (y + 21 * work.Length > Bottom - 6) (x, y) = (820, Top + 34);
            for (int i = 0; i < work.Length; i++, y += 21) Paint.Text(work[i], x, y, i == 0 ? 18 : 14, i == 0 ? Palette.Ice : Palette.Muted, 0, i == 0 ? null : Painter.Medium);
            y += 13;
        }
    }
}
