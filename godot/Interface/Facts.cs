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
        const float w = 432, h = 40;
        if (open < .05f) return;
        paint.Glass(x, y, w * open, h, 9);
        if (open < .9f) return;
        var (left, right) = Figures(match, row);
        for (int t = 0; t < 2; t++) paint.Box(t == 0 ? x + 10 : x + w - 14, y + 9, 4, h - 18, fixture.Club(t).Shirt, 2);
        paint.Text(Painter.Number(left) + Unit(row), x + 26, y + 30, 27, Palette.Ice, 0, Painter.Bold);
        paint.Text(Painter.Number(right) + Unit(row), x + w - 26, y + 30, 27, Palette.Ice, -1, Painter.Bold);
        paint.Text(Names[row], x, y + 26, 17, Palette.Muted, w, Painter.Medium);
    }

    public static void Draw(Painter paint, Fixture fixture, Match match, float x, float y, float w, string title)
    {
        var (a, b) = (match.Teams[0], match.Teams[1]);
        float middle = x + w / 2, reach = w * .36f;
        paint.Glass(x, y, w, Height, 16);
        for (int t = 0; t < 2; t++)
        {
            var club = fixture.Club(t);
            paint.Fade(t == 0 ? x + 1 : middle, y + 1, w / 2 - 1, 190, t == 0 ? 0 : 0, new(club.Shirt, t == 0 ? .5f : 0), new(club.Shirt, t == 0 ? 0 : .5f), true);
            float at = t == 0 ? x + w * .15f : x + w * .85f;
            paint.Crest(club, at, y + 82, .86f);
            paint.Text(club.Name.ToUpperInvariant(), at - 120, y + 172, 32, Palette.Ice, 240, Painter.Head);
        }
        paint.Text(title, x, y + 42, 26, Palette.Accent, w, Painter.Head);
        paint.Text(Painter.Number(a.Goals), middle - 140, y + 144, 108, Palette.Ice, 110, Painter.Bold);
        paint.Box(middle - 13, y + 104, 26, 6, Palette.Muted, 3);
        paint.Text(Painter.Number(b.Goals), middle + 30, y + 144, 108, Palette.Ice, 110, Painter.Bold);
        if (a.Kicks + b.Kicks > 0) paint.Text($"{a.Penalties} - {b.Penalties} on penalties", x, y + 178, 18, Palette.Muted, w);
        for (int i = 0; i < Names.Length; i++)
        {
            var (left, right) = Figures(match, i);
            Row(i, Names[i], left, right, Unit(i));
        }

        // Whoever has more has the longer bar.
        void Row(int row, string name, int left, int right, string unit = "")
        {
            float top = y + 206 + row * 43, sum = Math.Max(1, left + right);
            paint.Text(Painter.Number(left) + unit, x + 40, top + 28, 29, Palette.Ice, 0, Painter.Bold);
            paint.Text(Painter.Number(right) + unit, x + w - 40, top + 28, 29, Palette.Ice, -1, Painter.Bold);
            paint.Text(name, x, top + 18, 17, Palette.Muted, w, Painter.Medium);
            float one = (reach - 3) * left / sum, other = (reach - 3) * right / sum;
            paint.Box(middle - reach, top + 27, reach - 3, 6, Palette.Track, 3);
            paint.Box(middle + 3, top + 27, reach - 3, 6, Palette.Track, 3);
            if (one > 6) paint.Box(middle - 3 - one, top + 27, one, 6, left >= right ? Palette.Accent : Palette.Muted, 3);
            if (other > 6) paint.Box(middle + 3, top + 27, other, 6, right >= left ? Palette.Accent : Palette.Muted, 3);
        }
    }
}
