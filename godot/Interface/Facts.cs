using FootballSim;
using System;

// The figures of a match side by side: at half time, beside the pause menu and behind the result.
internal static class Facts
{
    public const float Height = 520;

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
        int held = Math.Max(1, a.Possession + b.Possession), share = (int)Math.Round(100.0 * a.Possession / held);
        Row(0, "Possession", share, 100 - share, "%");
        Row(1, "Shots", a.Shots, b.Shots);
        Row(2, "On target", a.ShotsOnTarget, b.ShotsOnTarget);
        Row(3, "Pass accuracy", a.Completed * 100 / Math.Max(1, a.Attempts), b.Completed * 100 / Math.Max(1, b.Attempts), "%");
        Row(4, "Tackles won", a.StandingWon + a.SlidesWon, b.StandingWon + b.SlidesWon);
        Row(5, "Saves", a.Saves, b.Saves);
        Row(6, "Fouls", a.Fouls, b.Fouls);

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
