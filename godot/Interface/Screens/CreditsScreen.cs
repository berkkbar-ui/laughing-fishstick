using System.IO;
using System.Linq;

// CREDITS.txt in three columns: each work with its first line as a heading.
internal sealed class CreditsScreen(Menu menu) : Screen(menu)
{
    private const float High = 22;
    private static readonly string[][] works = Read();

    private static string[][] Read()
    {
        using var reader = new StreamReader(typeof(CreditsScreen).Assembly.GetManifestResourceStream("credits")!);
        return [.. reader.ReadToEnd().ReplaceLineEndings("\n").Trim().Split("\n\n").Select(work => work.Split('\n'))];
    }

    public override void Build() => Button(Right - 300, Bottom - 60, 300, 60, "Back", Menu.Leave);

    public override void Behind()
    {
        Paint.Panel(Left, Top, Right - Left, Bottom - Top);
        float x = Left + 24, y = Top + 40;
        foreach (var work in works)
        {
            if (y + High * work.Length > Bottom - 20) (x, y) = (x + 486, Top + 40);
            for (int i = 0; i < work.Length; i++, y += High) Paint.Fit(work[i], x, y, i == 0 ? 22 : 17, i == 0 ? Palette.Lime : Palette.Paper, 470, i == 0 ? Painter.Semi : Painter.Plain);
            y += 13;
        }
    }
}
