using Godot;
using FootballSim;
using System;
using System.Collections.Generic;

// A team as it is chosen: its crest and name, how good it and its lines are, its formation and the way to its players. shown: the match and the side in
// it that the card is about. mine: which of the player's own two teams its rows change.
internal sealed class TeamCard(Menu menu, Func<(Fixture Match, int Side)> shown, float x, string prefix, int mine)
{
    public const float Width = 384, Y = 152, Height = 536;
    // The part with the crest and the name, on which another club is chosen, and the rows below it.
    private const float Block = 292, Line = 60;
    private Row club = null!;

    public void Build(List<Row> rows)
    {
        var fixture = menu.Fixture;
        string Name(string what) => prefix == "" ? char.ToUpperInvariant(what[0]) + what[1..] : $"{prefix} {what}";
        rows.Add(club = new(new(x, Y + 40, Width, Block), Name("club"), Look.Bare, null, d =>
        {
            int next = fixture.Teams[mine].Club;
            // Two teams at one machine are two clubs. Friends online may both play for the same one.
            do next = (next + d + Club.All.Length) % Club.All.Length;
            while (prefix != "" && next == fixture.Teams[1 - mine].Club);
            fixture.Send(mine, fixture.Known(next));
            menu.Changed();
        }, () => ""));
        rows.Add(new(new(x, Y + Height - 2 * Line, Width, Line), Name("formation"), Look.Line, null, d =>
        {
            var now = fixture.Teams[mine];
            fixture.Send(mine, now.In((Shape)(((int)now.Shape + d + Fixture.Shapes.Length) % Fixture.Shapes.Length)));
            menu.Changed();
        }, () => Fixture.Shapes[(int)fixture.Teams[mine].Shape]));
        rows.Add(new(new(x, Y + Height - Line, Width, Line), Name("team"), Look.Button, () => menu.Squad(mine)));
    }

    // player: who has this team. decided: whether he is ready or still changing it, where that matters.
    public void Behind(string player, bool? decided = null)
    {
        var paint = menu.Paint;
        paint.Panel(x, Y, Width, Height);
        string first = prefix != "" ? prefix : player, second = prefix != "" ? player : decided switch { true => "Ready", false => "Editing", _ => "" };
        paint.Text(Painter.Caps(first), x + 18, Y + 30, 24, Palette.Paper, 0, Painter.Title);
        paint.Text(second, x + Width - Painter.Bevel - 10, Y + 29, 22, decided == true ? Palette.Lime : Palette.Pale, -1);
        if (decided == true) paint.Tick(x + Width - Painter.Bevel - 10 - Painter.Width("Ready", 22) - 20, Y + 22, 8, Palette.Lime);
    }

    // The crest and the figures. free: whether the team can be changed here.
    public void Over(bool free = true)
    {
        var (paint, (match, team)) = (menu.Paint, shown());
        var (side, wears) = (match.Teams[team], match.Club(team));
        float middle = x + Width / 2;
        bool on = free && menu.On(club);
        if (on) paint.Box(x, Y + 40, Width, Block, Palette.Navy);
        for (int way = -1; free && way < 2; way += 2) paint.Arrow(middle + way * 156, Y + 132, way, on ? 17 : 13, on ? Palette.Lime : Palette.Pale);
        paint.Crest(wears, middle, Y + 128, 1.24f);
        paint.Text(Painter.Caps(wears.Name), x, Y + 254, 52, on ? Palette.Lime : Palette.Paper, Width, Painter.Title);
        const float star = 14;
        paint.Stars(side.Rating, middle - 2 * star * 2.35f, Y + 286, star);
        var (attack, centre, defence) = Lines(side);
        ReadOnlySpan<(string Name, int Value)> parts = [("OVR", side.Rating), ("ATT", attack), ("MID", centre), ("DEF", defence)];
        const float wide = Width / 4;
        for (int i = 0; i < parts.Length; i++)
        {
            float left = x + i * wide, line = Y + 40 + Block;
            paint.Text(parts[i].Name, left, line + 27, 20, Palette.Pale, wide);
            paint.Text(Painter.Number(parts[i].Value), left, line + 67, 42, Palette.Paper, wide, Painter.Figures);
        }
        if (free) return;
        paint.Strip(x, Y + Height - Line, Width, Line);
        paint.Text("Formation", x + 18, Y + Height - Line / 2 + 10, 29, Palette.Quiet);
        paint.Text(Fixture.Shapes[(int)side.Shape], x + Width - 38, Y + Height - Line / 2 + 10, 29, Palette.Ink, -1);
    }

    // How good the parts of a team are on average.
    private static (int Attack, int Centre, int Defence) Lines(Lineup side)
    {
        Span<int> sum = stackalloc int[3], count = stackalloc int[3];
        for (int i = 0; i < 11; i++)
        {
            int part = Positions.Line(side.Position(i)) switch { FootballSim.Line.Striker or FootballSim.Line.Wide => 0, FootballSim.Line.Middle => 1, _ => 2 };
            sum[part] += side.Overall(i);
            count[part]++;
        }
        return (Mean(sum[0], count[0]), Mean(sum[1], count[1]), Mean(sum[2], count[2]));

        static int Mean(int sum, int count) => count == 0 ? 0 : (2 * sum + count) / (2 * count);
    }
}
