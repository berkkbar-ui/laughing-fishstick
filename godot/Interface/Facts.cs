using FootballSim;
using System;

// The figures of a match side by side: at half time, beside the pause menu and behind the result.
internal static class Facts
{
    public const float Height = 520;

    private static readonly string[] Names = ["Possession", "Shots", "On target", "Pass accuracy", "Tackles won", "Saves", "Fouls"];
    private static string Unit(int row) => row is 0 or 3 ? "%" : "";

    private static (int, int) Figures(Match match, int row)
    {
        var (a, b) = (match.Teams[0], match.Teams[1]);
        int share = (int)Math.Round(100.0 * a.Possession / Math.Max(1, a.Possession + b.Possession));
        return row switch
        {
            0 => (share, 100 - share),
            1 => (a.Shots, b.Shots),
            2 => (a.ShotsOnTarget, b.ShotsOnTarget),
            3 => (a.Completed * 100 / Math.Max(1, a.Attempts), b.Completed * 100 / Math.Max(1, b.Attempts)),
            4 => (a.StandingWon + a.SlidesWon, b.StandingWon + b.SlidesWon),
            5 => (a.Saves, b.Saves),
            _ => (a.Fouls, b.Fouls)
        };
    }

    // The first few of them one at a time, on a strip under the score while the ball is out of play. open: how far it has come out, from 0 to 1.
    public const int Strips = 5;
    public static void Strip(Painter paint, Fixture fixture, Match match, int row, float x, float y, float open)
    {
        const float w = 464, h = 42;
        paint.Box(x, y, w * open, h, Palette.Panel);
        if (open < .9f) return;
        var (left, right) = Figures(match, row);
        paint.Box(x, y, 6, h, fixture.Club(0).Shirt);
        paint.Box(x + w - 6, y, 6, h, fixture.Club(1).Shirt);
        paint.Text(Painter.Number(left) + Unit(row), x + 24, y + 31, 29, Palette.Ice, 0, Painter.Bold);
        paint.Text(Painter.Number(right) + Unit(row), x + w - 24, y + 31, 29, Palette.Ice, -1, Painter.Bold);
        paint.Text(Names[row], x, y + 30, 25, Palette.Muted, w);
    }

    public static void Draw(Painter paint, Fixture fixture, Match match, float x, float y, float w, string title)
    {
        var (a, b) = (match.Teams[0], match.Teams[1]);
        float middle = x + w / 2, reach = w * .36f;
        paint.Box(x, y, w, Height, Palette.Panel, 6);
        paint.Text(title, x, y + 46, 30, Palette.Accent, w, Painter.Bold);
        for (int t = 0; t < 2; t++)
        {
            float at = t == 0 ? x + w * .15f : x + w * .85f;
            paint.Crest(fixture.Club(t), at, y + 92, .9f);
            paint.Text(fixture.Club(t).Name.ToUpperInvariant(), at - 120, y + 178, 28, Palette.Ice, 240, Painter.Bold);
        }
        paint.Text(Painter.Number(a.Goals), middle - 140, y + 146, 92, Palette.Ice, 110, Painter.Bold);
        paint.Box(middle - 13, y + 111, 26, 6, Palette.Muted);
        paint.Text(Painter.Number(b.Goals), middle + 30, y + 146, 92, Palette.Ice, 110, Painter.Bold);
        if (a.Kicks + b.Kicks > 0) paint.Text($"{a.Penalties} - {b.Penalties} on penalties", x, y + 180, 25, Palette.Muted, w);
        for (int i = 0; i < Names.Length; i++)
        {
            var (left, right) = Figures(match, i);
            Row(i, Names[i], left, right, Unit(i));
        }

        // Whoever has more has the longer bar.
        void Row(int row, string name, int left, int right, string unit = "")
        {
            float top = y + 208 + row * 43, sum = Math.Max(1, left + right);
            paint.Text(Painter.Number(left) + unit, x + 40, top + 26, 28, Palette.Ice, 0, Painter.Bold);
            paint.Text(Painter.Number(right) + unit, x + w - 40, top + 26, 28, Palette.Ice, -1, Painter.Bold);
            paint.Text(name, x, top + 20, 23, Palette.Muted, w);
            paint.Box(middle - reach, top + 29, reach * 2, 5, Palette.Track);
            paint.Box(middle - 2 - (reach - 2) * left / sum, top + 29, (reach - 2) * left / sum, 5, left >= right ? Palette.Accent : Palette.Muted);
            paint.Box(middle + 2, top + 29, (reach - 2) * right / sum, 5, right >= left ? Palette.Accent : Palette.Muted);
        }
    }
}
