using Godot;
using FootballSim;
using System;
using System.Collections.Generic;

// A team as it is chosen: the club behind its crest, how good its lines are, its formation and the way to its players. shown: the match and the side in
// it that the card is about. mine: which of the player's own two teams its rows change.
internal sealed class TeamCard(Menu menu, Func<(Fixture Match, int Side)> shown, float x, string prefix, int mine)
{
    public const float Width = 384, Y = 120, Height = 546;
    private Row club = null!;

    public void Build(List<Row> rows)
    {
        var fixture = menu.Fixture;
        string Name(string what) => prefix == "" ? char.ToUpperInvariant(what[0]) + what[1..] : $"{prefix} {what}";
        rows.Add(club = new(new(x + 12, Y + 50, Width - 24, 274), Name("club"), Look.Bare, null, d =>
        {
            int next = fixture.Teams[mine].Club;
            // Two teams at one machine are two clubs. Friends online may both play for the same one.
            do next = (next + d + Club.All.Length) % Club.All.Length;
            while (prefix != "" && next == fixture.Teams[1 - mine].Club);
            fixture.Send(mine, fixture.Known(next));
            menu.Changed();
        }, () => ""));
        rows.Add(new(new(x + 12, Y + 416, Width - 24, 54), Name("formation"), Look.Line, null, d =>
        {
            var now = fixture.Teams[mine];
            fixture.Send(mine, now.In((Shape)(((int)now.Shape + d + Fixture.Shapes.Length) % Fixture.Shapes.Length)));
            menu.Changed();
        }, () => Fixture.Shapes[(int)fixture.Teams[mine].Shape]));
        rows.Add(new(new(x + 12, Y + 478, Width - 24, 54), Name("team"), Look.Button, () => menu.Squad(mine), Sign: Icon.Team));
    }

    // player: who has this team. decided: whether he is ready or still changing it, where that matters. A frame and a tick show it as well as the word.
    public void Behind(string player, bool? decided = null)
    {
        var (paint, (match, side)) = (menu.Paint, shown());
        bool ready = decided == true;
        if (ready) paint.Glow(x, Y, Width, Height, 14, Palette.Accent, 8);
        paint.Glass(x, Y, Width, Height, 14);
        var wears = match.Club(side);
        // The colour of the club shines down from the top of the card.
        paint.Fade(x + 1, Y + 1, Width - 2, 330, 13, new(wears.Shirt, .42f), new(wears.Shirt, 0));
        paint.Fade(x + 1, Y + 1, Width - 2, 330, 13, new(Palette.Ink, .25f), new(Palette.Ink, 0));
        string first = prefix != "" ? prefix : player, second = prefix != "" ? player : decided switch { true => "Ready", false => "Editing", _ => "" };
        paint.Text(first.ToUpperInvariant(), x + 22, Y + 34, 17, Palette.Ice);
        paint.Text(second, x + Width - 22, Y + 34, 17, decided == false ? Palette.Muted : Palette.Ice, -1);
        if (ready) paint.Tick(x + Width - 22 - Painter.Width("Ready", 17) - 20, Y + 28, 8, Palette.Accent);
    }

    // The crest and the figures. free: whether the team can be changed here.
    public void Over(bool free = true)
    {
        var (paint, (match, team)) = (menu.Paint, shown());
        var (side, wears) = (match.Teams[team], match.Club(team));
        float middle = x + Width / 2;
        bool on = free && menu.On(club);
        if (on) paint.Lit(club.Area.Position.X, club.Area.Position.Y, club.Area.Size.X, club.Area.Size.Y, 12);
        for (int way = -1; free && way < 2; way += 2) paint.Arrow(middle + way * 152, Y + 162, way, 13, on ? Palette.Ink : Palette.Ice);
        paint.Crest(wears, middle, Y + 156, 1.5f);
        paint.Text(wears.Name.ToUpperInvariant(), x, Y + 306, 62, on ? Palette.Ink : Palette.Ice, Width, Painter.Head);
        var (attack, centre, defence) = Lines(side);
        ReadOnlySpan<(string Name, int Value)> parts = [("Overall", side.Rating), ("Attack", attack), ("Midfield", centre), ("Defence", defence)];
        for (int i = 0; i < parts.Length; i++)
        {
            float left = x + 12 + i * (Width - 24) / 4;
            paint.Text(Painter.Number(parts[i].Value), left, Y + 370, 40, i == 0 ? Palette.Accent : Palette.Ice, (Width - 24) / 4, Painter.Bold);
            paint.Text(parts[i].Name, left, Y + 394, 15, Palette.Muted, (Width - 24) / 4, Painter.Medium);
        }
        if (!free) paint.Text(Fixture.Shapes[(int)side.Shape], x, Y + 486, 44, Palette.Ice, Width, Painter.Bold);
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
