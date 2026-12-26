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
        const float w = 336, h = 36;
        if (open < .05f) return;
        paint.Box(x, y, w * open, h, new(Palette.Night, .88f));
        if (open < .9f) return;
        var (left, right) = Figures(match, row);
        for (int t = 0; t < 2; t++) paint.Box(t == 0 ? x : x + w - 6, y, 6, h, fixture.Club(t).Shirt);
        paint.Text(Painter.Number(left) + Unit(row), x + 18, y + 27, 26, Palette.Paper, 0, Painter.Figures);
        paint.Text(Painter.Number(right) + Unit(row), x + w - 18, y + 27, 26, Palette.Paper, -1, Painter.Figures);
        paint.Text(Names[row], x, y + 26, 21, Palette.Pale, w);
    }

    public static void Draw(Painter paint, Fixture fixture, Match match, float x, float y, float w, string title)
    {
        var (a, b) = (match.Teams[0], match.Teams[1]);
        const float head = 162, score = 210, high = (Height - head) / 7;
        float middle = x + w / 2;
        paint.Panel(x, y, w, head);
        for (int t = 0; t < 2; t++)
        {
            var club = fixture.Club(t);
            paint.Crest(club, t == 0 ? x + 74 : x + w - 74, y + head / 2 + 6, 1);
            paint.Text(Painter.Caps(club.Name), t == 0 ? x + 142 : x + w - 142, y + head / 2 + 22, 46, Palette.Paper, t == 0 ? 0 : -1, Painter.Title);
        }
        paint.Text(Painter.Caps(title), middle - score / 2, y + 38, 26, Palette.Lime, score);
        paint.Text(Painter.Number(a.Goals), middle - score / 2, y + 120, 88, Palette.Paper, score / 2 - 8, Painter.Figures);
        paint.Box(middle - 10, y + 87, 20, 6, Palette.Paper);
        paint.Text(Painter.Number(b.Goals), middle + 8, y + 120, 88, Palette.Paper, score / 2 - 8, Painter.Figures);
        if (a.Kicks + b.Kicks > 0) paint.Text($"{a.Penalties} - {b.Penalties} on penalties", middle - score / 2, y + 149, 22, Palette.Pale, score);
        // Two bars in the colours of the clubs, which share a line as the two share the figure.
        for (int i = 0; i < Names.Length; i++)
        {
            var (left, right) = Figures(match, i);
            float top = y + head + i * high, wide = w - 48, one = left + right == 0 ? .5f : (float)left / (left + right);
            paint.Strip(x, top, w, high, i);
            paint.Text(Painter.Number(left) + Unit(i), x + 24, top + 35, 33, Palette.Ink, 0, Painter.Figures);
            paint.Text(Painter.Number(right) + Unit(i), x + w - 24, top + 35, 33, Palette.Ink, -1, Painter.Figures);
            paint.Text(Names[i], x, top + 33, 24, Palette.Quiet, w);
            paint.Box(x + 24, top + high - 11, wide, 6, Palette.Track);
            if (left + right == 0) continue;
            paint.Box(x + 24, top + high - 11, Mathf.Max(0, wide * one - 2), 6, fixture.Club(0).Shirt);
            paint.Box(x + 26 + wide * one, top + high - 11, Mathf.Max(0, wide * (1 - one) - 2), 6, fixture.Club(1).Shirt);
        }
    }
}
