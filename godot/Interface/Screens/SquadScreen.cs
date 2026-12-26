using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using System.Text;

// A team on its pitch with its bench below, how it plays, and everything about the man under the cursor. Two men who are chosen one after the other
// change places, and one of the bench comes on for one of the eleven. During a match the same page gives the orders for what is left of it.
internal sealed class SquadScreen(Menu menu) : Screen(menu)
{
    private const float Side0 = 300, Card = 1148, Seats = 710, Line = 54;
    private static readonly Rect2 Pitch = new(376, Top, 760, 510);
    // Whose team it is.
    public int Side;
    // Who has been chosen and waits for the other one: a place of the eleven, or 11 and more for the bench. -1 for nobody.
    private int picked = -1;
    private bool figures;
    private Eleven team = null!;
    private Playing? Live => team as Playing;
    private int bench;
    private float looked;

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
            Rows.Add(new(new(at.X - 50, at.Y - 44, 100, 88), $"Place {place + 1}", Look.Bare, () => Pick(place)));
        }
        for (int i = 0; i < bench; i++)
        {
            int man = i;
            Rows.Add(new(new(Pitch.Position.X + i * (Pitch.Size.X + 4) / bench, Seats, (Pitch.Size.X + 4) / bench - 4, Bottom - Seats), $"Bench {man + 1}", Look.Bare, () => Pick(11 + man)));
        }
        float y = Top;
        void Next(string name, Func<string> value, Action<int> turn)
        {
            Choice(Left, y, Side0, Line, name, value, by => { picked = -1; turn(by); });
            y += Line;
        }
        // Before a match against a friend there is only the player's own team.
        if (Menu.Within ? Menu.Playing!.TwoPlayers : !Menu.Online.Busy) Next("Team", () => Kit.Club(Side).Name, _ => { Side = 1 - Side; Take(); Menu.Renew("Team"); });
        Next("Formation", () => Fixture.Shapes[(int)team.Shape], by => { team.Reform((Shape)Turned((int)team.Shape, by, Fixture.Shapes.Length)); Menu.Renew("Formation"); });
        Next("Plan", () => Hud.Name(team.Plan), by => team.Replan(Eleven.Plans[Turned(Array.IndexOf(Eleven.Plans, team.Plan), by, Eleven.Plans.Length)]));
        if (Live != null)
        {
            Next("Mentality", () => Hud.Mentalities[Live.Mentality + Match.Boldest], by => Live.Bolder(by));
            if (Live.Fresher is var (tired, fresh))
            {
                Button(Left, y, Side0, Line, "Bring on fresh legs", () =>
                {
                    team.Bring(fresh, tired);
                    Menu.Renew($"Place {tired + 1}");
                });
                y += Line;
            }
        }
        else
        {
            var chosen = (Chosen)team;
            Button(Left, y, Side0, Line, "Best eleven", () => { chosen.Strongest(); Menu.Renew("Best eleven"); });
            Button(Left, y + Line, Side0, Line, "Usual line-up", () => { chosen.Usual(); Menu.Renew("Usual line-up"); });
        }
    }

    // The men are drawn standing, so their feet are where the place is.
    private Vector2 Where(int place) => Painter.Spot(team.Shape, place) is var spot ? Painter.Onto(Pitch, .02f + .9f * spot.X, spot.Y) - new Vector2(0, 14) : default;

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
        Paint.Lying(Pitch);
        Paint.Heading("Bench", Pitch.Position.X, Seats - 36, Pitch.Size.X, 36);
        string say = Menu.Online.Room is Room room ? room.TheyAreReady ? "Your friend is ready" : "Your friend is editing" : Live != null ? $"{Live.Left} changes left" : "";
        if (say != "") Paint.Text(say, Pitch.End.X - 16, Seats - 11, 21, Palette.Lime, -1);
        Strength();
    }

    // How good the parts of the team are where they play now.
    private void Strength()
    {
        const float h = 244, y = Bottom - h;
        var club = Kit.Club(Side);
        Paint.Panel(Left, y, Side0, h);
        Paint.Crest(club, Left + 42, y + 46, .56f);
        Paint.Text(Painter.Caps(club.Name), Left + 82, y + 44, 31, Palette.Paper, 0, Painter.Title);
        Paint.Stars(team.Rating, Left + 91, y + 64, 9);
        Span<int> sum = stackalloc int[3], count = stackalloc int[3];
        for (int i = 0; i < 11; i++)
        {
            int part = Positions.Line(team.Place(i)) switch { FootballSim.Line.Striker or FootballSim.Line.Wide => 0, FootballSim.Line.Middle => 1, _ => 2 };
            sum[part] += team.Overall(i);
            count[part]++;
        }
        ReadOnlySpan<string> names = ["Overall", "Attack", "Midfield", "Defence"];
        for (int k = 0; k < 4; k++)
        {
            float line = y + 124 + k * 34;
            int value = k == 0 ? team.Rating : count[k - 1] == 0 ? 0 : (2 * sum[k - 1] + count[k - 1]) / (2 * count[k - 1]);
            Paint.Text(names[k], Left + 18, line, 22, Palette.Pale);
            Paint.Bar(Left + 108, line - 11, 130, 8, value / 99f, Palette.Blue, Palette.Rail);
            Paint.Text(Painter.Number(value), Left + Side0 - 18, line + 1, 26, Palette.Paper, -1, Painter.Figures);
        }
    }

    public override void Over()
    {
        for (int i = 0; i < 11; i++) Token(i);
        for (int i = 0; i < bench; i++) Reserved(i);
        Person(Math.Min(Menu.Cursor, 10 + bench) is var row && Menu.Cursor < 11 + bench ? row : Math.Max(picked, 9));
    }

    // One of the eleven in his place: his shirt, how good he is there, and his name.
    private void Token(int place)
    {
        var man = team.Man(place);
        var at = Where(place);
        var area = Rows[place].Area;
        bool on = Menu.Cursor == place, chosen = picked == place, off = Live?.Player(place).SentOff == true;
        if (on || chosen) Paint.Box(area.Position.X, area.Position.Y, area.Size.X, area.Size.Y - 22, on ? Palette.Navy : new(Palette.Paper, .4f));
        Paint.Jersey(Kit.Club(Side), place == 0 ? Kit.Keeper(Side) : null, at.X + 12, at.Y - 10, .54f, man.Number);
        bool strange = !man.Plays(team.Place(place));
        Paint.Box(at.X - 46, at.Y - 36, 30, 40, strange ? Palette.Amber : Palette.Night);
        Paint.Text(Painter.Number(team.Overall(place)), at.X - 46, at.Y - 15, 22, strange ? Palette.Ink : Palette.Paper, 30, Painter.Figures);
        Paint.Text(team.Place(place).ToString(), at.X - 46, at.Y - 1, 15, strange ? Palette.Ink : Palette.Lime, 30);
        Paint.Box(at.X - 50, at.Y + 22, 100, 23, on ? Palette.Navy : Palette.Paper);
        Paint.Text(Shortened(team.Name(man), 20, 94), at.X - 50, at.Y + 40, 20, on ? Palette.Lime : off ? Palette.Quiet : Palette.Ink, 100);
        if (Live is not { } live) return;
        var player = live.Player(place);
        if (off) { Paint.Box(at.X + 34, at.Y - 40, 13, 18, Palette.Red); return; }
        if (player.Bookings > 0) Paint.Box(at.X + 34, at.Y - 40, 13, 18, Palette.Yellow);
        Paint.Bar(at.X - 50, at.Y + 45, 100, 5, player.Stamina, player.Fresh > .72f ? Palette.Blue : Palette.Amber, Palette.Night);
        if (live.Coming(place) is >= 0 and var next)
        {
            Paint.Box(at.X - 50, at.Y + 50, 100, 22, Palette.Night);
            Paint.Icon(Icon.Up, at.X - 39, at.Y + 61, 17, Palette.Lime);
            Paint.Text(Shortened(team.Name(team.Bench[next]), 18, 74), at.X - 28, at.Y + 67, 18, Palette.Paper);
        }
    }

    private static string Shortened(string name, int size, float widest)
    {
        if (Painter.Width(name, size) <= widest) return name;
        int cut = name.Length - 1;
        while (cut > 1 && Painter.Width(name[..cut] + ".", size) > widest) cut--;
        return name[..cut] + ".";
    }

    private void Reserved(int i)
    {
        var man = team.Bench[i];
        var area = Rows[11 + i].Area;
        var (x, y, w, h) = (area.Position.X, area.Position.Y, area.Size.X, area.Size.Y);
        bool on = Menu.Cursor == 11 + i, coming = Live?.Coming(man) == true, free = team.Free(i);
        if (on) Paint.Box(x, y, w, h, Palette.Navy);
        else Paint.Strip(x, y, w, h, i);
        if (!on && picked == 11 + i) Paint.Frame(x + 2, y + 2, w - 4, h - 4, Palette.Navy, 4);
        var (ink, quiet) = on ? (Palette.Lime, Palette.Pale) : (free ? Palette.Ink : Palette.Quiet, Palette.Quiet);
        Paint.Jersey(Kit.Club(Side), man.Keeper ? Kit.Keeper(Side) : null, x + w / 2 + 14, y + 34, .54f, man.Number);
        Paint.Text(Painter.Number(man.Overall()), x + 10, y + 32, 27, on ? Palette.Paper : ink, 0, Painter.Figures);
        Paint.Text(man.Main.ToString(), x + 10, y + 51, 18, quiet);
        Paint.Text(Shortened(team.Name(man), 21, w - 8), x, y + 87, 21, ink, w);
        if (coming || !free) Paint.Text(coming ? "comes on" : "has played", x, y + 111, 19, quiet, w);
    }

    // The man under the cursor, and what would come of the change that has been begun.
    private void Person(int row)
    {
        const float x = Card, w = Right - Card, y = Top;
        var man = Who(row);
        Paint.Panel(x, y, w, Bottom - y);
        Paint.Text(Painter.Number(man.Number), x + 20, y + 50, 46, Palette.Pale, 0, Painter.Figures);
        Paint.Fit(team.Name(man), x + 72, y + 50, 46, Palette.Lime, w - 110, Painter.Title);
        // His overall in each of his positions, and in the place he has now when that is none of them.
        float at = x + 20;
        foreach (var position in Known(man))
            if (row < 11 && team.Place(row) == position) Tag(position, man.Overall(position), Palette.Paper, Palette.Ink);
            else Tag(position, man.Overall(position), Palette.Rail, Palette.Paper);
        if (row < 11 && !man.Plays(team.Place(row))) Tag(team.Place(row), team.Overall(row), Palette.Amber, Palette.Ink);
        float line = y + 140;
        if (figures) { Details(man, x + 20, line - 6); return; }
        if (row < 11) Line("Role", Spaced(team.Role(row).ToString()));
        Line("Foot", $"{(man.Foot == 0 ? "left" : "right")}, the other {man.Weak} of 5");
        if (man.First != Talent.None) Line(man.First.ToString(), Gift(man.First));
        if (man.Other != Talent.None) Line(man.Other.ToString(), Gift(man.Other));
        if (Live != null && row < 11)
        {
            var player = Live.Player(row);
            Line("Fitness", $"{(int)(player.Fresh * 100)} %");
        }
        line = Mathf.Max(line + 16, y + 318);
        int first = man.Keeper ? (int)FootballSim.Main.Diving : 0;
        for (int k = 0; k < 6; k++, line += 41)
        {
            int value = man.Of((Main)(first + k));
            Paint.Text(((Main)(first + k)).ToString(), x + 20, line, 24, Palette.Pale);
            Paint.Bar(x + 142, line - 13, 186, 10, value / 99f, value >= 80 ? Palette.Lime : value >= 60 ? Palette.Blue : Palette.Amber, Palette.Rail);
            Paint.Text(Painter.Number(value), x + w - 20, line + 2, 31, Palette.Paper, -1, Painter.Figures);
        }
        if (picked >= 0 && picked != row) Compare(picked, row, x, Bottom - 88, w);
        else Paint.Text(picked >= 0 ? "Now choose who changes with him" : "Choose two men to change them", x + 20, Bottom - 28, 22, picked >= 0 ? Palette.Lime : Palette.Pale);

        void Line(string name, string value)
        {
            Paint.Text(name, x + 20, line, 22, Palette.Pale);
            Paint.Text(value, x + w - 20, line, 22, Palette.Paper, -1);
            line += 31;
        }

        void Tag(Position position, int value, Color color, Color ink)
        {
            string text = $"{position} {value}";
            float wide = Painter.Width(text, 23, Painter.Figures) + 20;
            Paint.Box(at, y + 68, wide, 32, color);
            Paint.Text(text, at, y + 92, 23, ink, wide, Painter.Figures);
            at += wide + 6;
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
        Paint.Box(x, y, w, 88, Palette.Navy);
        int place = Math.Min(one, other), man = Math.Max(one, other);
        if (place >= 11) return;
        Say(Who(man), place, y + 36);
        if (man < 11) Say(Who(place), man, y + 70);

        void Say(Profile who, int at, float line)
        {
            int now = team.Overall(at), then = who.Overall(team.Place(at));
            Paint.Text($"{team.Name(who)} as {team.Place(at)}", x + 20, line, 23, Palette.Paper);
            Paint.Text(Painter.Number(then), x + w - 72, line + 1, 27, Palette.Paper, -1, Painter.Figures);
            Paint.Text($"{(then >= now ? "+" : "")}{then - now}", x + w - 20, line + 1, 24, then >= now ? Palette.Lime : Palette.Amber, -1, Painter.Figures);
        }
    }

    // Everything he can do, in two columns under the main figures it belongs to.
    private void Details(Profile man, float x, float y)
    {
        int first = man.Keeper ? (int)FootballSim.Main.Diving : 0;
        float column = 0, line = y;
        for (int k = 0; k < 6; k++)
        {
            if (k == 3) (column, line) = ((Right - Card - 20) / 2, y);
            Paint.Text(((Main)(first + k)).ToString(), x + column, line, 23, Palette.Lime, 0, Painter.Title);
            line += 24;
            for (int s = 0; s < Profile.All; s++)
            {
                if (Squads.Mains[first + k][s] == 0) continue;
                Paint.Text(Spaced(((Stat)s).ToString()), x + column, line, 19, Palette.Pale);
                Paint.Text(Painter.Number(man[(Stat)s]), x + column + 164, line, 21, Palette.Paper, -1, Painter.Figures);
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
