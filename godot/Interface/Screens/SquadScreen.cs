using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using System.Text;

// A team on its pitch with its bench below, how it plays, and everything about the man under the cursor. Two men who are chosen one after the other
// change places, and one of the bench comes on for one of the eleven. During a match the same page gives the orders for what is left of it.
internal sealed class SquadScreen(Menu menu) : Screen(menu)
{
    private const float Side0 = 316, Pitch = 400, Wide = 716, Tall = 500, Card = 1136, Reserve = 676;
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
            Rows.Add(new(new(at.X - 46, at.Y - 40, 92, 88), $"Place {place + 1}", Look.Bare, () => Pick(place)));
        }
        for (int i = 0; i < bench; i++)
        {
            int man = i;
            Rows.Add(new(new(Pitch + i * (Wide + 8) / bench, Reserve, (Wide + 8) / bench - 8, 148), $"Bench {man + 1}", Look.Bare, () => Pick(11 + man)));
        }
        float y = Top;
        void Next(string name, Func<string> value, Action<int> turn)
        {
            Choice(Left, y, Side0, 54, name, value, by => { picked = -1; turn(by); });
            y += 62;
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
                Button(Left, y, Side0, 54, "Bring on fresh legs", () =>
                {
                    team.Bring(fresh, tired);
                    Menu.Renew($"Place {tired + 1}");
                });
                y += 62;
            }
        }
        else
        {
            var chosen = (Chosen)team;
            Button(Left, y, Side0, 54, "Best eleven", () => { chosen.Strongest(); Menu.Renew("Best eleven"); });
            Button(Left, y + 62, Side0, 54, "Usual line-up", () => { chosen.Usual(); Menu.Renew("Usual line-up"); });
        }
    }

    private Vector2 Where(int place) => new Vector2(Pitch, Top) + Painter.Spot(team.Shape, place) * new Vector2(Wide, Tall);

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
        Paint.Grass(Pitch, Top, Wide, Tall);
        Paint.Text("Bench", Pitch, Reserve - 14, 21, Palette.Ink, 0, Painter.Title);
        string say = Menu.Online.Room is Room room ? room.TheyAreReady ? "Your friend is ready" : "Your friend is editing" : Live != null ? $"{Live.Left} changes left" : "";
        if (say != "") Paint.Text(say, Pitch + Wide, Reserve - 14, 17, Palette.Quiet, -1);
        Strength();
    }

    // How good the parts of the team are where they play now.
    private void Strength()
    {
        const float y = 632, h = 192, head = 72;
        var club = Kit.Club(Side);
        Paint.Box(Left, y, Side0, h, Palette.Paper);
        Paint.Box(Left, y, Side0, head, club.Shirt);
        Paint.Crest(club, Left + 40, y + head / 2, .5f);
        Paint.Text(club.Name, Left + 76, y + 46, 26, club.Print, 0, Painter.Title);
        Paint.Text(Painter.Number(team.Rating), Left + Side0 - 20, y + 49, 38, club.Print, -1, Painter.Figures);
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
            float line = y + head + 36 + k * 32;
            int value = count[k] == 0 ? 0 : (2 * sum[k] + count[k]) / (2 * count[k]);
            Paint.Text(names[k], Left + 20, line, 17, Palette.Quiet, 0, Painter.Plain);
            Paint.Bar(Left + 112, line - 9, 140, 6, value / 99f, Palette.Ink);
            Paint.Text(Painter.Number(value), Left + Side0 - 20, line + 1, 20, Palette.Ink, -1, Painter.Figures);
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
        bool on = Menu.Cursor == place, chosen = picked == place, off = Live?.Player(place).SentOff == true;
        if (on || chosen) Paint.Box(area.Position.X, area.Position.Y, area.Size.X, area.Size.Y, on ? Palette.Paper : new(Palette.Paper, .55f));
        Paint.Jersey(Kit.Club(Side), place == 0 ? Kit.Keeper(Side) : null, at.X, at.Y - 10, .48f, man.Number);
        string name = team.Name(man);
        float w = Painter.Width(name, 15) + 14;
        Paint.Box(at.X - w / 2, at.Y + 20, w, 21, on ? Palette.Ink : Palette.Paper);
        Paint.Text(name, at.X - 60, at.Y + 36, 15, on ? Palette.Paper : off ? Palette.Quiet : Palette.Ink, 120);
        bool strange = !man.Plays(team.Place(place));
        Paint.Box(at.X + 16, at.Y - 40, 28, 20, strange ? Palette.Amber : Palette.Ink);
        Paint.Text(Painter.Number(team.Overall(place)), at.X + 16, at.Y - 25, 15, strange ? Palette.Ink : Palette.Paper, 28, Painter.Figures);
        if (Live is not { } live) return;
        var player = live.Player(place);
        if (off) { Paint.Box(at.X - 44, at.Y - 38, 13, 18, Palette.Red); return; }
        if (player.Bookings > 0) Paint.Box(at.X - 44, at.Y - 38, 13, 18, Palette.Yellow);
        Paint.Bar(at.X - 26, at.Y + 43, 52, 5, player.Stamina, player.Fresh > .72f ? Palette.Paper : Palette.Amber, new(Palette.Ink, .6f));
        if (live.Coming(place) is >= 0 and var next)
        {
            Paint.Box(at.X - 44, at.Y - 16, 22, 22, Palette.Ink);
            Paint.Icon(Icon.Down, at.X - 33, at.Y - 5, 18, Palette.Amber);
            string who = team.Name(team.Bench[next]);
            float wide = Painter.Width(who, 14) + 12;
            Paint.Box(at.X - wide / 2, at.Y + 50, wide, 19, Palette.Ink);
            Paint.Text(who, at.X - 60, at.Y + 64, 14, Palette.Paper, 120);
        }
    }

    private void Reserved(int i)
    {
        var man = team.Bench[i];
        var area = Rows[11 + i].Area;
        var (x, y, w, h) = (area.Position.X, area.Position.Y, area.Size.X, area.Size.Y);
        bool on = Menu.Cursor == 11 + i, coming = Live?.Coming(man) == true, free = team.Free(i);
        Paint.Box(x, y, w, h, Palette.Paper);
        if (on) Paint.Box(x, y, w, h, Paint.Lead);
        else if (picked == 11 + i) Paint.Frame(x + 2, y + 2, w - 4, h - 4, Palette.Ink, 4);
        var (ink, quiet) = on ? (Paint.OnLead, Paint.OnLead) : (free ? Palette.Ink : Palette.Quiet, Palette.Quiet);
        float middle = x + w / 2;
        Paint.Jersey(Kit.Club(Side), man.Keeper ? Kit.Keeper(Side) : null, middle, y + 38, .48f, man.Number);
        Paint.Text(team.Name(man), x, y + 86, 15, ink, w);
        Paint.Text(man.Main.ToString(), x, y + 106, 14, quiet, w, Painter.Plain);
        if (coming || !free) Paint.Text(coming ? "comes on" : "played", x, y + 132, 15, quiet, w);
        else Paint.Text(Painter.Number(man.Overall()), x, y + 136, 24, ink, w, Painter.Figures);
    }

    // The man under the cursor, and what would come of the change that has been begun.
    private void Person(int row)
    {
        const float x = Card, w = Right - Card, y = Top;
        var man = Who(row);
        Paint.Box(x, y, w, 824 - y, Palette.Paper);
        Paint.Text(Painter.Number(man.Number), x + 22, y + 54, 40, Palette.Quiet, 0, Painter.Figures);
        Paint.Fit(team.Name(man), x + 80, y + 54, 38, Palette.Ink, w - 100, Painter.Title);
        // His overall in each of his positions, and in the place he has now when that is none of them.
        float at = x + 22;
        foreach (var position in Known(man)) Tag(position, man.Overall(position), row < 11 && team.Place(row) == position ? Palette.Ink : Palette.Ground);
        if (row < 11 && !man.Plays(team.Place(row))) Tag(team.Place(row), team.Overall(row), Palette.Amber);
        float line = y + 142;
        if (figures) { Details(man, x + 22, line); return; }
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
            Paint.Text(((Main)(first + k)).ToString(), x + 22, line, 18, Palette.Quiet, 0, Painter.Plain);
            Paint.Bar(x + 150, line - 10, 176, 7, value / 99f, value >= 80 ? Palette.Good : value >= 60 ? Palette.Ink : Palette.Bad);
            Paint.Text(Painter.Number(value), x + w - 22, line + 2, 24, Palette.Ink, -1, Painter.Figures);
        }
        if (picked >= 0 && picked != row) Compare(picked, row, x, 748, w);
        else Paint.Text(picked >= 0 ? "Now choose who changes with him" : "Choose two men to change them", x + 22, 798, 17, picked >= 0 ? Palette.Ink : Palette.Quiet, 0, Painter.Plain);

        void Line(string name, string value)
        {
            Paint.Text(name, x + 22, line, 17, Palette.Quiet, 0, Painter.Plain);
            Paint.Text(value, x + w - 22, line, 17, Palette.Ink, -1);
            line += 32;
        }

        void Tag(Position position, int value, Color color)
        {
            string text = $"{position} {value}";
            float wide = Painter.Width(text, 18, Painter.Figures) + 18;
            Paint.Box(at, y + 76, wide, 30, color);
            Paint.Text(text, at, y + 97, 18, color == Palette.Ink ? Palette.Paper : Palette.Ink, wide, Painter.Figures);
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
        Paint.Box(x, y, w, 76, Palette.Ground);
        int place = Math.Min(one, other), man = Math.Max(one, other);
        if (place >= 11) return;
        Say(Who(man), place, y + 30);
        if (man < 11) Say(Who(place), man, y + 60);

        void Say(Profile who, int at, float line)
        {
            int now = team.Overall(at), then = who.Overall(team.Place(at));
            Paint.Text($"{team.Name(who)} as {team.Place(at)}", x + 22, line, 18, Palette.Ink);
            Paint.Text(Painter.Number(then), x + w - 78, line + 1, 21, Palette.Ink, -1, Painter.Figures);
            Paint.Text($"{(then >= now ? "+" : "")}{then - now}", x + w - 22, line + 1, 19, then >= now ? Palette.Good : Palette.Bad, -1, Painter.Figures);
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
            Paint.Text(((Main)(first + k)).ToString(), x + column, line, 17, Palette.Ink, 0, Painter.Title);
            line += 24;
            for (int s = 0; s < Profile.All; s++)
            {
                if (Squads.Mains[first + k][s] == 0) continue;
                Paint.Text(Spaced(((Stat)s).ToString()), x + column, line, 14, Palette.Quiet, 0, Painter.Plain);
                Paint.Text(Painter.Number(man[(Stat)s]), x + column + 166, line, 16, Palette.Ink, -1, Painter.Figures);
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
