using Godot;
using FootballSim;
using System;
using System.Collections.Generic;

// A team as it is chosen: the club behind its crest, how good its lines are, its formation and the way to its squad. shown: the match and the side in
// it that the card is about. mine: which of the player's own two teams its rows change.
internal sealed class TeamCard(Menu menu, Func<(Fixture Match, int Side)> shown, float x, string prefix, int mine)
{
    public const float Width = 384, Y = 112, Height = 556;
    private Row club = null!;

    public void Build(List<Row> rows)
    {
        var fixture = menu.Fixture;
        string Name(string what) => prefix == "" ? char.ToUpperInvariant(what[0]) + what[1..] : $"{prefix} {what}";
        rows.Add(club = new(new(x + 12, Y + 46, Width - 24, 288), Name("club"), Look.Bare, null, d =>
        {
            int next = fixture.Teams[mine].Club;
            // Two teams at one machine are two clubs. Friends online may both play for the same one.
            do next = (next + d + Club.All.Length) % Club.All.Length;
            while (prefix != "" && next == fixture.Teams[1 - mine].Club);
            fixture.Send(mine, fixture.Known(next));
            menu.Changed();
        }, () => ""));
        rows.Add(new(new(x + 12, Y + 422, Width - 24, 56), Name("formation"), Look.Line, null, d =>
        {
            var now = fixture.Teams[mine];
            fixture.Send(mine, Lineup.Of(now.Club, (Shape)(((int)now.Shape + d + Fixture.Shapes.Length) % Fixture.Shapes.Length)));
            menu.Changed();
        }, () => Fixture.Shapes[(int)fixture.Teams[mine].Shape]));
        rows.Add(new(new(x + 12, Y + 486, Width - 24, 56), Name("squad"), Look.Button, () => menu.Squad(mine)));
    }

    // player: who has this team. decided: whether he is ready or still changing it, where that matters. A frame and a tick show it as well as the word.
    public void Behind(string player, bool? decided = null)
    {
        var (paint, (match, side)) = (menu.Paint, shown());
        bool ready = decided == true;
        if (ready) paint.Box(x - 5, Y - 5, Width + 10, Height + 10, Palette.Accent, 10);
        paint.Box(x, Y, Width, Height, ready ? new(Palette.Panel, 1) : Palette.Panel, 6);
        if (!ready) paint.Box(x, Y, Width, 6, match.Club(side).Shirt);
        var (first, second) = prefix != "" ? (prefix, player) : (player, decided switch { true => "Ready", false => "Editing", _ => "" });
        paint.Text(first.ToUpperInvariant(), x + 24, Y + 36, 22, prefix != "" ? Palette.Muted : Palette.Ice);
        paint.Text(second.ToUpperInvariant(), x + Width - 24, Y + 36, 22, decided == false ? Palette.Muted : Palette.Accent, -1);
        if (ready) paint.Tick(x + Width - 24 - Painter.Width("READY", 22) - 22, Y + 28, 9, Palette.Accent);
    }

    // The crest and the figures. free: whether the team can be changed here.
    public void Over(bool free = true)
    {
        var (paint, (match, team)) = (menu.Paint, shown());
        var (side, wears) = (match.Teams[team], match.Club(team));
        float middle = x + Width / 2;
        bool on = free && menu.On(club);
        if (on) paint.Box(club.Area.Position.X, club.Area.Position.Y, club.Area.Size.X, club.Area.Size.Y, Palette.Ice, 6);
        for (int way = -1; free && way < 2; way += 2) paint.Arrow(middle + way * 150, Y + 162, way, 13, on ? Palette.Ink : Palette.Muted);
        paint.Crest(wears, middle, Y + 162, 1.6f);
        paint.Text(wears.Name.ToUpperInvariant(), x, Y + 314, 58, on ? Palette.Ink : Palette.Ice, Width, Painter.Bold);
        var (attack, centre, defence) = Lines(side);
        ReadOnlySpan<(string Name, int Value)> parts = [("Overall", side.Rating), ("Attack", attack), ("Midfield", centre), ("Defence", defence)];
        for (int i = 0; i < parts.Length; i++)
        {
            float left = x + 12 + i * (Width - 24) / 4;
            paint.Text(Painter.Number(parts[i].Value), left, Y + 380, 38, i == 0 ? Palette.Accent : Palette.Ice, (Width - 24) / 4, Painter.Bold);
            paint.Text(parts[i].Name, left, Y + 406, 22, Palette.Muted, (Width - 24) / 4);
        }
        if (!free) paint.Text(Fixture.Shapes[(int)side.Shape], x, Y + 486, 40, Palette.Ice, Width, Painter.Bold);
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
