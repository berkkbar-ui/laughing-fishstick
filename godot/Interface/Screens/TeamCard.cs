using Godot;
using FootballSim;
using System;
using System.Collections.Generic;

// A team as it is chosen: the club behind its crest, how good its lines are, its formation and the way to its squad.
internal sealed class TeamCard(Menu menu, int team, float x, string prefix)
{
    public const float Width = 384, Y = 112, Height = 556;
    private Row club = null!;

    public void Build(List<Row> rows)
    {
        var fixture = menu.Fixture;
        string Name(string what) => prefix == "" ? char.ToUpperInvariant(what[0]) + what[1..] : $"{prefix} {what}";
        rows.Add(club = new(new(x + 12, Y + 46, Width - 24, 288), Name("club"), Look.Bare, null, d =>
        {
            int next = fixture.Teams[team].Club;
            do next = (next + d + Club.All.Length) % Club.All.Length;
            while (next == fixture.Teams[1 - team].Club);
            fixture.Teams[team] = Lineup.Of(next);
            menu.Changed();
        }, () => ""));
        rows.Add(new(new(x + 12, Y + 422, Width - 24, 56), Name("formation"), Look.Line, null, d =>
        {
            var now = fixture.Teams[team];
            fixture.Teams[team] = Lineup.Of(now.Club, (Shape)(((int)now.Shape + d + Fixture.Shapes.Length) % Fixture.Shapes.Length));
            menu.Changed();
        }, () => Fixture.Shapes[(int)fixture.Teams[team].Shape]));
        rows.Add(new(new(x + 12, Y + 486, Width - 24, 56), Name("squad"), Look.Button, () => menu.Squad(team)));
    }

    public void Behind(string player)
    {
        var paint = menu.Paint;
        paint.Box(x, Y, Width, Height, Palette.Panel, 6);
        paint.Box(x, Y, Width, 6, menu.Fixture.Club(team).Shirt);
        if (prefix != "") paint.Text(prefix.ToUpperInvariant(), x + 24, Y + 36, 22, Palette.Muted);
        paint.Text(player.ToUpperInvariant(), x + Width - 24, Y + 36, 22, Palette.Accent, -1);
    }

    public void Over()
    {
        float middle = x + Width / 2;
        bool on = menu.On(club);
        var paint = menu.Paint;
        if (on) paint.Box(club.Area.Position.X, club.Area.Position.Y, club.Area.Size.X, club.Area.Size.Y, Palette.Ice, 6);
        for (int way = -1; way < 2; way += 2) paint.Arrow(middle + way * 150, Y + 162, way, 13, on ? Palette.Ink : Palette.Muted);
        Still(menu, team, x, on);
    }

    // The team without anything to change about it.
    public static void Still(Menu menu, int team, float x, bool on = false)
    {
        var (paint, side, wears) = (menu.Paint, menu.Fixture.Teams[team], menu.Fixture.Club(team));
        paint.Crest(wears, x + Width / 2, Y + 162, 1.6f);
        paint.Text(wears.Name.ToUpperInvariant(), x, Y + 314, 58, on ? Palette.Ink : Palette.Ice, Width, Painter.Bold);
        var (attack, centre, defence) = Lines(side);
        ReadOnlySpan<(string Name, int Value)> parts = [("Overall", side.Rating), ("Attack", attack), ("Midfield", centre), ("Defence", defence)];
        for (int i = 0; i < parts.Length; i++)
        {
            float left = x + 12 + i * (Width - 24) / 4;
            paint.Text(Painter.Number(parts[i].Value), left, Y + 380, 38, i == 0 ? Palette.Accent : Palette.Ice, (Width - 24) / 4, Painter.Bold);
            paint.Text(parts[i].Name, left, Y + 406, 22, Palette.Muted, (Width - 24) / 4);
        }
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
