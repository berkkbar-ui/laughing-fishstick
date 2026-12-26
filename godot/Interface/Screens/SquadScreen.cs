using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using System.Text;

// A team on its pitch with its bench below, how it plays, and everything about the man under the cursor. Two men who are chosen one after the other
// change places, and one of the bench comes on for one of the eleven. During a match the same page gives the orders for what is left of it.
internal sealed class SquadScreen(Menu menu) : Screen(menu)
{
    private const float Side0 = 316, Pitch = 400, Wide = 716, Tall = 486, Card = 1136, Reserve = 676;
    // Whose team it is.
    public int Side;
    // Who has been chosen and waits for the other one: a place of the eleven, or 11 and more for the bench. -1 for nobody.
    private int picked = -1;
    private bool figures;
    private Eleven team = null!;
    private Playing? Live => team as Playing;
    private int bench;
    private float looked;

    public override float Cover => .7f;

    public override void Opened()
    {
        picked = -1;
        Take();
    }

    private void Take() => team = Menu.Within ? new Playing(Menu.Match!, Side, order => Menu.Orders(Side, order)) : new Chosen(Fixture, Side, Menu.Changed);

    // The kit it wears: in a match, or as the first or second team of the next one.
    private Fixture Kit => Menu.Within ? Menu.Playing! : Fixture;

    public override int First => 9;

    public override void Build()
    {
        bench = team.Bench.Length;
        for (int i = 0; i < 11; i++)
        {
            int place = i;
            var at = Where(place);
            Rows.Add(new(new(at.X - 44, at.Y - 36, 88, 84), $"Place {place + 1}", Look.Bare, () => Pick(place)));
        }
        for (int i = 0; i < bench; i++)
        {
            int man = i;
            Rows.Add(new(new(Pitch + i * (Wide + 8) / bench, Reserve, (Wide + 8) / bench - 8, 148), $"Bench {man + 1}", Look.Bare, () => Pick(11 + man)));
        }
        float y = Top + 14;
        void Next(string name, string sign, Func<string> value, Action<int> turn)
        {
            Choice(Left, y, Side0, 54, name, value, by => { picked = -1; turn(by); }, sign: sign);
            y += 62;
        }
        // Before a match against a friend there is only the player's own team.
        if (Menu.Within ? Menu.Playing!.TwoPlayers : !Menu.Online.Busy) Next("Team", Icon.Shield, () => Kit.Club(Side).Name, _ => { Side = 1 - Side; Take(); Menu.Renew("Team"); });
        Next("Formation", Icon.Team, () => Fixture.Shapes[(int)team.Shape], by => { team.Reform((Shape)Turned((int)team.Shape, by, Fixture.Shapes.Length)); Menu.Renew("Formation"); });
        Next("Plan", Icon.Mind, () => Hud.Name(team.Plan), by => team.Replan(Eleven.Plans[Turned(Array.IndexOf(Eleven.Plans, team.Plan), by, Eleven.Plans.Length)]));
        if (Live != null)
        {
            Next("Mentality", Icon.Level, () => Hud.Mentalities[Live.Mentality + Match.Boldest], by => Live.Bolder(by));
            if (Live.Fresher is var (tired, fresh))
            {
                Button(Left, y, Side0, 54, "Bring on fresh legs", () =>
                {
                    team.Bring(fresh, tired);
                    Menu.Renew($"Place {tired + 1}");
                }, sign: Icon.Bolt);
                y += 62;
            }
        }
        else
        {
            var chosen = (Chosen)team;
            Button(Left, y, Side0, 54, "Best eleven", () => { chosen.Strongest(); Menu.Renew("Best eleven"); }, sign: Icon.Star);
            Button(Left, y + 62, Side0, 54, "Usual line-up", () => { chosen.Usual(); Menu.Renew("Usual line-up"); }, sign: Icon.Back);
        }
    }

    private Vector2 Where(int place) => new Vector2(Pitch, Top + 14) + Painter.Spot(team.Shape, place) * new Vector2(Wide, Tall);

    public override IEnumerable<(string, string)> More
    {
        get
        {
            if (Menu.Cursor < 11) yield return ("X", "Role");
            yield return ("Y", figures ? "Less" : "All figures");
        }
    }

    public override bool Take(Key key, JoyButton pad)
    {
        if (key == Key.R || pad == JoyButton.X)
        {
            int place = Menu.Cursor;
            if (place >= 11) return true;
            var roles = team.Duties(place);
            team.Assign(place, Turned(roles.IndexOf(team.Role(place)), 1, roles.Length));
        }
        else if (key == Key.F || pad == JoyButton.Y) figures = !figures;
        else return false;
        return true;
    }

    private Profile Who(int row) => row < 11 ? team.Man(row) : team.Bench[row - 11];

    private void Pick(int row)
    {
        if (row >= 11 && !team.Free(row - 11) && Live?.Coming(Who(row)) != true)
        {
            Menu.Say($"{team.Name(Who(row))} has already played");
            return;
        }
        if (Live != null && row < 11 && Live.Player(row).SentOff) { Menu.Say("He has been sent off"); return; }
        int other = picked;
        picked = -1;
        if (other == row) return;
        // Chosen anew: the first one, or another one of the bench.
        if (other < 0 || other >= 11 && row >= 11) { picked = row; return; }
        int place = Math.Min(other, row), man = Math.Max(other, row);
        if ((place == 0) != Who(man).Keeper) { Menu.Say("Only a goalkeeper can play in goal, and he only there"); return; }
        if (man < 11) team.Trade(place, man);
        else if (Live is { Left: <= 0 } && Live.Coming(place) < 0) { Menu.Say("All five changes have been made"); return; }
        else team.Bring(man - 11, place);
        Menu.Renew($"Place {(row < 11 ? row : place) + 1}");
        if (Live != null && man >= 11) Menu.Say(Live.Coming(place) >= 0 ? $"{team.Name(Who(man))} comes on when the ball is next out of play" : "Called off");
    }

    private bool friend;
    public override bool Stale()
    {
        // Online the match goes on behind the page.
        if (Live != null && Menu.Online.Line != null && Time.GetTicksMsec() / 500f is var now && now - looked > 1)
        {
            looked = now;
            if (Menu.Quiet(Side)) Live.Look();
            return true;
        }
        return friend != (friend = Menu.Online.Room?.TheyAreReady == true);
    }

    public override bool Back()
    {
        if (picked < 0) return false;
        picked = -1;
        return true;
    }

    public override void Behind()
    {
        Paint.Glass(Pitch, Top + 14, Wide, Tall, 14);
        // Mown grass, lighter and darker in turn.
        for (int i = 0; i < 8; i++) Paint.Box(Pitch + 14 + i * (Wide - 28) / 8, Top + 28, (Wide - 28) / 8, Tall - 28, new(.16f, .36f, .22f, i % 2 == 0 ? .5f : .36f));
        Paint.Pitch(Pitch + 14, Top + 28, Wide - 28, Tall - 28, new(Palette.Ice, .3f), 1.6f);
        Paint.Text("BENCH", Pitch + 2, Reserve - 12, 22, Palette.Muted, 0, Painter.Head);
        string say = Menu.Online.Room is Room room ? room.TheyAreReady ? "Your friend is ready" : "Your friend is editing" : Live != null ? $"{Live.Left} changes left" : "";
        if (say != "") Paint.Text(say, Pitch + Wide, Reserve - 12, 17, Palette.Accent, -1);
        Strength();
    }

    // How good the parts of the team are where they play now.
    private void Strength()
    {
        const float y = 640, h = 184;
        Paint.Glass(Left, y, Side0, h);
        Paint.Text(Painter.Number(team.Rating), Left + 22, y + 58, 58, Palette.Accent, 0, Painter.Bold);
        Paint.Text("Overall", Left + 92, y + 38, 17, Palette.Muted, 0, Painter.Medium);
        Paint.Text(Kit.Club(Side).Name, Left + 92, y + 58, 19, Palette.Ice);
        Span<int> sum = stackalloc int[3], count = stackalloc int[3];
        for (int i = 0; i < 11; i++)
        {
            int part = Positions.Line(team.Place(i)) switch { Line.Striker or Line.Wide => 0, Line.Middle => 1, _ => 2 };
            sum[part] += team.Overall(i);
            count[part]++;
        }
        ReadOnlySpan<string> names = ["Attack", "Midfield", "Defence"];
        for (int k = 0; k < 3; k++)
        {
            float line = y + 98 + k * 30;
            int value = count[k] == 0 ? 0 : (2 * sum[k] + count[k]) / (2 * count[k]);
            Paint.Text(names[k], Left + 22, line, 17, Palette.Muted, 0, Painter.Medium);
            Paint.Bar(Left + 112, line - 9, 140, 6, value / 99f, Palette.Accent);
            Paint.Text(Painter.Number(value), Left + Side0 - 20, line + 1, 22, Palette.Ice, -1, Painter.Bold);
        }
    }

    public override void Over()
    {
        for (int i = 0; i < 11; i++) Token(i);
        for (int i = 0; i < bench; i++) Reserved(i);
        Person(Math.Min(Menu.Cursor, 10 + bench) is var row && Menu.Cursor < 11 + bench ? row : Math.Max(picked, 9));
    }

    // One of the eleven in his place.
    private void Token(int place)
    {
        var man = team.Man(place);
        var at = Where(place);
        var area = Rows[place].Area;
        bool on = Menu.Cursor == place;
        if (on) Paint.Lit(area.Position.X, area.Position.Y, area.Size.X, area.Size.Y, 12);
        else if (picked == place) Paint.Glow(area.Position.X + 6, area.Position.Y + 6, area.Size.X - 12, area.Size.Y - 12, 12, new(Palette.Accent, .8f));
        bool off = Live?.Player(place).SentOff == true;
        Paint.Jersey(Kit.Club(Side), place == 0 ? Kit.Keeper(Side) : null, at.X, at.Y - 8, .46f, man.Number);
        string name = team.Name(man);
        float w = Painter.Width(name, 15) + 14;
        if (!on) Paint.Box(at.X - w / 2, at.Y + 21, w, 21, new(Palette.Ink, .72f), 6);
        Paint.Text(name, at.X - 60, at.Y + 37, 15, off ? Palette.Muted : on ? Palette.Ink : Palette.Ice, 120);
        int value = team.Overall(place);
        bool strange = !man.Plays(team.Place(place));
        Paint.Box(at.X + 17, at.Y - 40, 28, 20, strange ? Palette.Warning : Palette.Ink, 6);
        Paint.Text(Painter.Number(value), at.X + 17, at.Y - 24, 17, strange ? Palette.Ink : Palette.Ice, 28, Painter.Bold);
        if (Live is not { } live) return;
        var player = live.Player(place);
        if (off) { Paint.Box(at.X - 44, at.Y - 38, 13, 18, Palette.Red, 2); return; }
        if (player.Bookings > 0) Paint.Box(at.X - 44, at.Y - 38, 13, 18, Palette.Yellow, 2);
        Paint.Bar(at.X - 26, at.Y + 45, 52, 5, player.Stamina, player.Fresh > .72f ? Palette.Accent : Palette.Warning);
        if (live.Coming(place) is >= 0 and var next)
        {
            Paint.Icon(Icon.Down, at.X - 36, at.Y - 6, 22, Palette.Warning);
            Paint.Text(team.Name(team.Bench[next]), at.X - 60, at.Y + 66, 14, Palette.Accent, 120);
        }
    }

    private void Reserved(int i)
    {
        var man = team.Bench[i];
        var area = Rows[11 + i].Area;
        var (x, y, w, h) = (area.Position.X, area.Position.Y, area.Size.X, area.Size.Y);
        bool on = Menu.Cursor == 11 + i, coming = Live?.Coming(man) == true, free = team.Free(i);
        if (on) Paint.Lit(x, y, w, h, 12);
        else
        {
            if (picked == 11 + i) Paint.Glow(x, y, w, h, 12, new(Palette.Accent, .8f));
            Paint.Glass(x, y, w, h);
        }
        float middle = x + w / 2;
        Paint.Jersey(Kit.Club(Side), man.Keeper ? Kit.Keeper(Side) : null, middle, y + 40, .5f, man.Number);
        Paint.Text(team.Name(man), x, y + 88, 16, on ? Palette.Ink : free ? Palette.Ice : Palette.Muted, w);
        Paint.Text(man.Main.ToString(), x, y + 108, 15, on ? Palette.Shade : Palette.Muted, w, Painter.Medium);
        if (coming) Paint.Text("comes on", x, y + 134, 15, on ? Palette.Shade : Palette.Accent, w);
        else if (!free) Paint.Text("played", x, y + 134, 15, on ? Palette.Shade : Palette.Muted, w);
        else Paint.Text(Painter.Number(man.Overall()), x, y + 138, 28, on ? Palette.Ink : Palette.Ice, w, Painter.Bold);
    }

    // The man under the cursor, and what would come of the change that has been begun.
    private void Person(int row)
    {
        const float x = Card, w = Right - Card, y = Top + 14;
        var man = Who(row);
        Paint.Glass(x, y, w, Bottom - y - 12, 14);
        Paint.Text(Painter.Number(man.Number), x + 24, y + 62, 56, Palette.Accent, 0, Painter.Bold);
        Paint.Text(team.Name(man).ToUpperInvariant(), x + 86, y + 62, 50, Palette.Ice, 0, Painter.Head);
        // His overall in each of his positions, and in the place he has now when that is none of them.
        float at = x + 24;
        foreach (var position in Known(man))
        {
            bool here = row < 11 && team.Place(row) == position;
            string text = $"{position} {man.Overall(position)}";
            float wide = Painter.Width(text, 21, Painter.Bold) + 20;
            Paint.Box(at, y + 82, wide, 30, here ? Palette.Accent : Palette.Tile, 8);
            Paint.Text(text, at, y + 105, 21, here ? Palette.Ink : Palette.Ice, wide, Painter.Bold);
            at += wide + 8;
        }
        if (row < 11 && !man.Plays(team.Place(row)))
        {
            string text = $"{team.Place(row)} {team.Overall(row)}";
            float wide = Painter.Width(text, 21, Painter.Bold) + 20;
            Paint.Box(at, y + 82, wide, 30, Palette.Warning, 8);
            Paint.Text(text, at, y + 105, 21, Palette.Ink, wide, Painter.Bold);
        }
        float line = y + 146;
        if (figures) { Details(man, x + 24, line); return; }
        if (row < 11) Line("Role", Spaced(team.Role(row).ToString()));
        Line("Foot", $"{(man.Foot == 0 ? "left" : "right")}, the other {man.Weak} of 5");
        if (man.First != Talent.None) Line(man.First.ToString(), Gift(man.First));
        if (man.Other != Talent.None) Line(man.Other.ToString(), Gift(man.Other));
        if (Live != null && row < 11)
        {
            var player = Live.Player(row);
            Line("Fitness", $"{(int)(player.Fresh * 100)} %");
        }
        line = Mathf.Max(line + 14, y + 312);
        int first = man.Keeper ? (int)FootballSim.Main.Diving : 0;
        for (int k = 0; k < 6; k++, line += 38)
        {
            int value = man.Of((Main)(first + k));
            Paint.Text(((Main)(first + k)).ToString(), x + 24, line, 18, Palette.Muted, 0, Painter.Medium);
            Paint.Bar(x + 150, line - 10, 176, 7, value / 99f, value >= 80 ? Palette.Accent : value >= 60 ? Palette.Ice : Palette.Warning);
            Paint.Text(Painter.Number(value), x + w - 24, line + 2, 27, Palette.Ice, -1, Painter.Bold);
        }
        if (picked >= 0 && picked != row) Compare(picked, row, x + 24, Bottom - 88, w - 48);
        else Paint.Text(picked >= 0 ? "Now choose who changes with him" : "Choose two men to change them", x + 24, Bottom - 40, 17, picked >= 0 ? Palette.Accent : Palette.Muted, 0, Painter.Medium);

        void Line(string name, string value)
        {
            Paint.Text(name, x + 24, line, 17, Palette.Muted, 0, Painter.Medium);
            Paint.Text(value, x + w - 24, line, 17, Palette.Ice, -1);
            line += 32;
        }
    }

    private static IEnumerable<Position> Known(Profile man)
    {
        yield return man.Main;
        if (man.Second != man.Main) yield return man.Second;
        if (man.Third != man.Main && man.Third != man.Second) yield return man.Third;
    }

    // What the two are worth where they are, and where they would be.
    private void Compare(int one, int other, float x, float y, float w)
    {
        Paint.Box(x - 8, y - 22, w + 16, 72, new(Palette.Tile, .9f), 10);
        int place = Math.Min(one, other), man = Math.Max(one, other);
        if (place >= 11) return;
        Say(Who(man), place, y);
        if (man < 11) Say(Who(place), man, y + 32);

        void Say(Profile who, int at, float line)
        {
            int now = team.Overall(at), then = who.Overall(team.Place(at));
            Paint.Text($"{team.Name(who)} as {team.Place(at)}", x + 4, line + 6, 18, Palette.Ice);
            Paint.Text(Painter.Number(then), x + w - 60, line + 8, 25, Palette.Ice, -1, Painter.Bold);
            Paint.Text($"{(then >= now ? "+" : "")}{then - now}", x + w - 4, line + 7, 20, then >= now ? Palette.Accent : Palette.Warning, -1);
        }
    }

    // Everything he can do, in two columns under the main figures it belongs to.
    private void Details(Profile man, float x, float y)
    {
        int first = man.Keeper ? (int)FootballSim.Main.Diving : 0;
        float column = 0, line = y;
        for (int k = 0; k < 6; k++)
        {
            if (k == 3) (column, line) = ((Right - Card - 24) / 2, y);
            Paint.Text(((Main)(first + k)).ToString().ToUpperInvariant(), x + column, line, 20, Palette.Accent, 0, Painter.Head);
            line += 24;
            for (int s = 0; s < Profile.All; s++)
            {
                if (Squads.Mains[first + k][s] == 0) continue;
                Paint.Text(Spaced(((Stat)s).ToString()), x + column, line, 15, Palette.Muted, 0, Painter.Medium);
                Paint.Text(Painter.Number(man[(Stat)s]), x + column + 168, line, 19, Palette.Ice, -1, Painter.Bold);
                line += 23;
            }
            line += 14;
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

    private static string Gift(Talent talent) => talent switch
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
