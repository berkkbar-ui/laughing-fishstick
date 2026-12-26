using Godot;
using FootballSim;
using System;
using System.Collections.Generic;

// A team as it is chosen: the club behind its crest, how good its lines are, its formation and the way to its players. shown: the match and the side in
// it that the card is about. mine: which of the player's own two teams its rows change.
internal sealed class TeamCard(Menu menu, Func<(Fixture Match, int Side)> shown, float x, string prefix, int mine)
{
    public const float Width = 384, Y = 116, Height = 566;
    // The block in the colours of the club.
    private const float Block = 262;
    private Row club = null!;

    public void Build(List<Row> rows)
    {
        var fixture = menu.Fixture;
        string Name(string what) => prefix == "" ? char.ToUpperInvariant(what[0]) + what[1..] : $"{prefix} {what}";
        rows.Add(club = new(new(x, Y, Width, Block), Name("club"), Look.Bare, null, d =>
        {
            int next = fixture.Teams[mine].Club;
            // Two teams at one machine are two clubs. Friends online may both play for the same one.
            do next = (next + d + Club.All.Length) % Club.All.Length;
            while (prefix != "" && next == fixture.Teams[1 - mine].Club);
            fixture.Send(mine, fixture.Known(next));
            menu.Changed();
        }, () => ""));
        rows.Add(new(new(x + 14, Y + 390, Width - 28, 76), Name("formation"), Look.Flat, null, d =>
        {
            var now = fixture.Teams[mine];
            fixture.Send(mine, now.In((Shape)(((int)now.Shape + d + Fixture.Shapes.Length) % Fixture.Shapes.Length)));
            menu.Changed();
        }, () => Fixture.Shapes[(int)fixture.Teams[mine].Shape]));
        rows.Add(new(new(x + 14, Y + 476, Width - 28, 76), Name("team"), Look.Flat, () => menu.Squad(mine)));
    }

    // player: who has this team. decided: whether he is ready or still changing it, where that matters.
    public void Behind(string player, bool? decided = null)
    {
        var (paint, (match, side)) = (menu.Paint, shown());
        paint.Sheet(x, Y, Width, Height);
        var wears = match.Club(side);
        paint.Box(x, Y, Width, Block, wears.Shirt);
        string first = prefix != "" ? prefix : player, second = prefix != "" ? player : decided switch { true => "Ready", false => "Editing", _ => "" };
        paint.Text(first, x + 20, Y + 34, 18, wears.Print);
        paint.Text(second, x + Width - 20, Y + 34, 18, wears.Print, -1);
        if (decided == true) paint.Tick(x + Width - 20 - Painter.Width("Ready", 18) - 20, Y + 28, 8, wears.Print);
    }

    // The crest and the figures. free: whether the team can be changed here.
    public void Over(bool free = true)
    {
        var (paint, (match, team)) = (menu.Paint, shown());
        var (side, wears) = (match.Teams[team], match.Club(team));
        float middle = x + Width / 2;
        bool on = free && menu.On(club);
        for (int way = -1; free && way < 2; way += 2)
        {
            if (on) paint.Box(middle + way * 158 - 22, Y + 100, 44, 44, wears.Print);
            paint.Arrow(middle + way * 158, Y + 122, way, 12, on ? wears.Shirt : wears.Print);
        }
        if (on) paint.Frame(x - 3, Y - 3, Width + 6, Block + 6, Palette.Ink, 6);
        paint.Crest(wears, middle, Y + 112, 1.16f);
        paint.Text(wears.Name, x, Y + 238, 44, wears.Print, Width, Painter.Title);
        var (attack, centre, defence) = Lines(side);
        ReadOnlySpan<(string Name, int Value)> parts = [("Overall", side.Rating), ("Attack", attack), ("Midfield", centre), ("Defence", defence)];
        const float wide = Width / 4;
        for (int i = 0; i < parts.Length; i++)
        {
            float left = x + i * wide;
            if (i > 0) paint.Box(left, Y + Block + 24, 1, 62, Palette.Track);
            paint.Text(Painter.Number(parts[i].Value), left, Y + Block + 58, 36, Palette.Ink, wide, Painter.Figures);
            paint.Text(parts[i].Name, left, Y + Block + 84, 15, Palette.Quiet, wide, Painter.Plain);
        }
        if (!free) paint.Text(Fixture.Shapes[(int)side.Shape], x, Y + 474, 34, Palette.Ink, Width, Painter.Title);
    }

    // How good the parts of a team are on average.
    private static (int Attack, int Centre, int Defence) Lines(Lineup side)
    {
        Span<int> sum = stackalloc int[3], count = stackalloc int[3];
        for (int i = 0; i < 11; i++)
        {
            int part = Positions.Line(side.Position(i)) switch { Line.Striker or Line.Wide => 0, Line.Middle => 1, _ => 2 };
            sum[part] += side.Overall(i);
            count[part]++;
        }
        return (Mean(sum[0], count[0]), Mean(sum[1], count[1]), Mean(sum[2], count[2]));

        static int Mean(int sum, int count) => count == 0 ? 0 : (2 * sum + count) / (2 * count);
    }
}
