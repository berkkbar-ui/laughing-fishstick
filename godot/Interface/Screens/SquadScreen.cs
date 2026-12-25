using Godot;
using FootballSim;
using System;
using System.Text;

// The team's eleven in their places, and everything about the one under the cursor.
internal sealed class SquadScreen(Menu menu) : Screen(menu)
{
    private const float High = 52, From = 188, List = 560, Card = 648, Pitch = 1192;
    // Whose squad it is, and the player waiting to change places with another, or -1.
    public int Side;
    private int moving = -1;
    private Lineup Team => Fixture.Teams[Side];

    public override void Opened() => moving = -1;

    public override void Build()
    {
        for (int i = 0; i < 11; i++)
        {
            int place = i;
            Rows.Add(new(new(Left, From + i * (High + 4), List, High), "", Look.Bare, () => Pick(place), d => Reassign(place, d)));
        }
        // Before a match against a friend there is only the player's own team, and it is good to know how far the friend is.
        if (Menu.Online.Busy) return;
        Choice(Left, Top + 10, List, 56, "Team", () => $"{Fixture.Club(Side).Name}, {(Side == 0 ? "home" : "away")}", _ => { Side = 1 - Side; moving = -1; });
    }

    // The first player picked waits for the second, and the two change places. The goalkeeper stays where he is.
    private void Pick(int place)
    {
        if (place == 0 || moving == place) moving = -1;
        else if (moving < 0) moving = place;
        else
        {
            Fixture.Send(Side, Team.Swap(moving, place));
            moving = -1;
            Menu.Changed();
        }
    }

    private void Reassign(int place, int by)
    {
        var roles = Roles.Of(Positions.Line(Team.Position(place)));
        Fixture.Send(Side, Team.With(place, roles[Turned(roles.IndexOf(Team.Roles[place]), by, roles.Length)]));
        Menu.Changed();
    }

    private bool friend;
    public override bool Stale() => friend != (friend = Menu.Online.Room?.TheyAreReady == true);

    public override bool Back()
    {
        if (moving < 0) return false;
        moving = -1;
        return true;
    }

    public override void Over()
    {
        for (int i = 0; i < 11; i++) Man(i);
        if (Menu.Online.Room is Room room)
        {
            Paint.Text(Club.All[Team.Club].Name.ToUpperInvariant(), Left, Top + 54, 44, Palette.Ice, 0, Painter.Bold);
            Paint.Text(room.TheyAreReady ? "Your friend is ready" : "Your friend is editing", Left + List, Top + 50, 26, room.TheyAreReady ? Palette.Accent : Palette.Muted, -1);
        }
        int place = Math.Min(Menu.Cursor, 10);
        Paint.Box(Pitch, Top + 10, Right - Pitch, 232, Palette.Panel, 6);
        Paint.Formation(Fixture, Side, Pitch + 12, Top + 22, Right - Pitch - 24, 208, place);
        Person(place);
        var man = Team.Players[place];
        int first = man.Keeper ? (int)Main.Diving : 0;
        for (int k = 0; k < 6; k++) Figures(man, (Main)(first + k), Card + k % 3 * 300, 366 + k / 3 * 230);
    }

    // A player's row: his place, number, name, role and what he is worth there.
    private void Man(int place)
    {
        var man = Team.Players[place];
        bool on = place == Menu.Cursor;
        var area = Rows[place].Area;
        float y = area.Position.Y + 35;
        Paint.Box(area.Position.X, area.Position.Y, area.Size.X, area.Size.Y, on ? Palette.Ice : Palette.Tile, 6);
        if (place == moving) Paint.Box(area.Position.X, area.Position.Y, 8, area.Size.Y, Palette.Accent, 3);
        var (ink, quiet) = on ? (Palette.Ink, Palette.Shade) : (Palette.Ice, Palette.Muted);
        Paint.Text(Team.Position(place).ToString(), Left + 20, y, 24, quiet, 0, Painter.Bold);
        Paint.Text(Painter.Number(man.Number), Left + 80, y, 26, quiet, 32, Painter.Bold);
        Paint.Text(Fixture.Player(Side * 11 + place), Left + 128, y, 28, ink);
        string role = Spaced(Team.Roles[place].ToString());
        Paint.Text(role, Left + List - 92, y, 24, quiet, -1);
        if (on)
        {
            Paint.Arrow(Left + List - 78, y - 9, 1, 8, ink);
            Paint.Arrow(Left + List - 106 - Painter.Width(role, 24), y - 9, -1, 8, ink);
        }
        // An arrow down for who is out of position, beside the lower number.
        if (!man.Plays(Team.Position(place))) Paint.Arrow(Left + List - 60, y - 8, 0, 7, on ? Palette.Shade : Palette.Warning);
        Paint.Text(Painter.Number(Team.Overall(place)), Left + List - 16, y + 1, 30, ink, -1, Painter.Bold);
    }

    private void Person(int place)
    {
        var man = Team.Players[place];
        Paint.Box(Card, Top + 10, Pitch - Card - 12, 232, Palette.Panel, 6);
        Paint.Text(Painter.Number(man.Number), Card + 24, Top + 74, 54, Palette.Accent, 0, Painter.Bold);
        Paint.Text(Fixture.Player(Side * 11 + place).ToUpperInvariant(), Card + 92, Top + 74, 54, Palette.Ice, 0, Painter.Bold);
        // His overall in each of his positions, and in the place he has now when that is none of them.
        string known = $"{man.Main} {man.Overall()}";
        if (man.Second != man.Main) known += $"     {man.Second} {man.Overall(man.Second)}";
        if (man.Third != man.Main) known += $"     {man.Third} {man.Overall(man.Third)}";
        Paint.Text(known, Card + 24, Top + 118, 28, Palette.Ice, 0, Painter.Bold);
        var at = Team.Position(place);
        if (!man.Plays(at)) Paint.Text($"out of position: {at} {man.Overall(at)}", Pitch - 36, Top + 118, 24, Palette.Warning, -1);
        Paint.Text($"{(man.Foot == 0 ? "Left" : "Right")}-footed, other foot {man.Weak} of 5", Card + 24, Top + 156, 24, Palette.Muted);
        string gifts = man.First == Talent.None ? "No special strength" : man.Other == Talent.None ? Gift(man.First) : $"{Gift(man.First)}     {Gift(man.Other)}";
        Paint.Text(gifts, Card + 24, Top + 192, 24, Palette.Ice);
        Paint.Text(moving >= 0 ? $"Choose who changes places with {Fixture.Player(Side * 11 + moving)}" : "Choose a player to change places", Card + 24, Top + 226, 23, moving >= 0 ? Palette.Accent : Palette.Muted);
    }

    // One main stat over the ones it is made of.
    private void Figures(in Profile man, Main main, float x, float y)
    {
        Paint.Box(x, y, 288, 218, Palette.Panel, 6);
        Paint.Text(main.ToString().ToUpperInvariant(), x + 16, y + 34, 25, Palette.Ice, 0, Painter.Bold);
        Paint.Text(Painter.Number(man.Of(main)), x + 272, y + 35, 30, Palette.Accent, -1, Painter.Bold);
        float line = y + 64;
        for (int s = 0; s < Profile.All; s++)
        {
            if (Squads.Mains[(int)main][s] == 0) continue;
            int value = man[(Stat)s];
            Paint.Text(Spaced(((Stat)s).ToString()), x + 16, line, 22, Palette.Muted);
            Paint.Bar(x + 164, line - 10, 70, 6, value / 99f, value >= 80 ? Palette.Accent : value >= 60 ? Palette.Ice : Palette.Warning);
            Paint.Text(Painter.Number(value), x + 272, line, 23, Palette.Ice, -1, Painter.Bold);
            line += 28;
        }
    }

    // "HugsTheLine" as "Hugs the line".
    private static string Spaced(string name)
    {
        var text = new StringBuilder();
        foreach (char c in name)
            if (char.IsUpper(c) && text.Length > 0) text.Append(' ').Append(char.ToLowerInvariant(c));
            else text.Append(c);
        return text.ToString();
    }

    private static string Gift(Talent talent) => $"{talent}: " + talent switch
    {
        Talent.Curler => "bends his shots",
        Talent.Hammer => "accurate power shots",
        Talent.Switcher => "straight long passes",
        Talent.Server => "exact crosses",
        Talent.Specialist => "free kicks, penalties",
        Talent.Showman => "skill moves",
        Talent.Starter => "quick first steps",
        Talent.Engine => "tires slowly",
        Talent.Sweeper => "long slide tackles",
        Talent.Reader => "cuts out passes",
        Talent.Tower => "wins headers",
        Talent.Oak => "shields the ball",
        Talent.Mindreader => "reads penalties",
        Talent.Cat => "quick to low shots",
        _ => ""
    };
}
