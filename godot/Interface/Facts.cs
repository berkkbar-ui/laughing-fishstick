using Godot;
using FootballSim;
using System;

// The figures of a match side by side: at half time, beside the pause menu and behind the result.
internal static class Facts
{
    public const float Height = 540;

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
        const float w = 341, h = 34;
        if (open < .05f) return;
        paint.Sheet(x, y, w * open, h);
        if (open < .9f) return;
        var (left, right) = Figures(match, row);
        for (int t = 0; t < 2; t++) paint.Box(t == 0 ? x : x + w - 6, y, 6, h, fixture.Club(t).Shirt);
        paint.Text(Painter.Number(left) + Unit(row), x + 18, y + 25, 21, Palette.Ink, 0, Painter.Figures);
        paint.Text(Painter.Number(right) + Unit(row), x + w - 18, y + 25, 21, Palette.Ink, -1, Painter.Figures);
        paint.Text(Names[row], x, y + 23, 16, Palette.Quiet, w, Painter.Plain);
    }

    public static void Draw(Painter paint, Fixture fixture, Match match, float x, float y, float w, string title)
    {
        var (a, b) = (match.Teams[0], match.Teams[1]);
        const float head = 136, score = 210;
        float middle = x + w / 2, side = (w - score) / 2;
        paint.Sheet(x, y, w, Height);
        for (int t = 0; t < 2; t++)
        {
            var club = fixture.Club(t);
            float left = t == 0 ? x : middle + score / 2;
            paint.Box(left, y, side, head, club.Shirt);
            paint.Crest(club, t == 0 ? x + 66 : x + w - 66, y + head / 2, .86f);
            paint.Text(club.Name, t == 0 ? x + 130 : x + w - 130, y + head / 2 + 12, 34, club.Print, t == 0 ? 0 : -1, Painter.Title);
        }
        paint.Box(middle - score / 2, y, score, head, Palette.Ink);
        paint.Text(title, middle - score / 2, y + 32, 18, Palette.Paper, score);
        paint.Text(Painter.Number(a.Goals), middle - score / 2, y + 100, 66, Palette.Paper, score / 2 - 8, Painter.Figures);
        paint.Box(middle - 9, y + 76, 18, 5, Palette.Paper);
        paint.Text(Painter.Number(b.Goals), middle + 8, y + 100, 66, Palette.Paper, score / 2 - 8, Painter.Figures);
        if (a.Kicks + b.Kicks > 0) paint.Text($"{a.Penalties} - {b.Penalties} on penalties", middle - score / 2, y + 125, 15, Palette.Paper, score);
        // Two bars in the colours of the clubs, which share a line as the two share the figure.
        for (int i = 0; i < Names.Length; i++)
        {
            var (left, right) = Figures(match, i);
            float top = y + head + 18 + i * 54, wide = w - 64, one = left + right == 0 ? .5f : (float)left / (left + right);
            paint.Text(Painter.Number(left) + Unit(i), x + 32, top + 27, 25, Palette.Ink, 0, Painter.Figures);
            paint.Text(Painter.Number(right) + Unit(i), x + w - 32, top + 27, 25, Palette.Ink, -1, Painter.Figures);
            paint.Text(Names[i], x, top + 25, 17, Palette.Quiet, w, Painter.Plain);
            paint.Box(x + 32, top + 36, wide, 6, Palette.Track);
            if (left + right == 0) continue;
            paint.Box(x + 32, top + 36, Mathf.Max(0, wide * one - 2), 6, fixture.Club(0).Shirt);
            paint.Box(x + 34 + wide * one, top + 36, Mathf.Max(0, wide * (1 - one) - 2), 6, fixture.Club(1).Shirt);
        }
    }
}
