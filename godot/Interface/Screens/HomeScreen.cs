using Godot;
using System;

// The first page: what there is to do, the most wanted first and largest, beside the captain of the player's club.
internal sealed class HomeScreen : Screen
{
    private const float From = 262, Wide = 600, Tall = 152, High = 96, Gap = 14;
    // Another kind of match is another line here.
    private readonly (string Name, string What, string Sign, Action Act)[] choices;

    public HomeScreen(Menu menu) : base(menu) => choices =
    [
        ("Kick off", "Against the computer, or two at this machine", Icon.Ball, () => Menu.Enter(Menu.Page.Setup)),
        ("Play online", "Against a friend, with a code", Icon.World, () => Menu.Enter(Menu.Page.Online)),
        ("My team", "Line-up, bench, formation and roles", Icon.Team, () => Menu.Squad(0)),
        ("Settings", "Picture, sound, camera, help and controls", Icon.Gear, () => Menu.Enter(Menu.Page.Settings))
    ];

    public override float Cover => 0;

    public override void Build()
    {
        float y = From;
        for (int i = 0; i < choices.Length; i++)
        {
            float high = i == 0 ? Tall : High;
            Rows.Add(new(new(Left, y, Wide, high), choices[i].Name, Look.Bare, choices[i].Act));
            y += high + Gap;
        }
    }

    public override void Behind()
    {
        // The left side lies in the shade, so that everything on it can be read.
        Paint.Fade(-40, -40, 1040, 980, 0, new(Palette.Ink, .94f), new(Palette.Ink, 0), true);
        Paint.Text("FOOTBALL", Left + 4, 104, 40, Palette.Accent, 0, Painter.Head);
        Paint.Text("KICK OFF", Left - 2, 204, 124, Palette.Ice, 0, Painter.Head);
        var light = Menu.Light;
        for (int i = 0; i < choices.Length; i++)
        {
            var area = Rows[i].Area;
            if (i == 0) Paint.Main(area.Position.X, area.Position.Y, area.Size.X, area.Size.Y, 14);
            else Paint.Glass(area.Position.X, area.Position.Y, area.Size.X, area.Size.Y, 14);
        }
        Paint.Lit(light.Position.X - 4, light.Position.Y - 4, light.Size.X + 8, light.Size.Y + 8, 16);
        for (int i = 0; i < choices.Length; i++)
        {
            var (name, what, sign, _) = choices[i];
            var row = Rows[i];
            var (x, y, h) = (row.Area.Position.X, row.Area.Position.Y, row.Area.Size.Y);
            bool on = Menu.On(row), first = i == 0;
            var (ink, quiet) = on ? (Palette.Ink, Palette.Shade) : first ? (Palette.Ink, Palette.Ink) : (Palette.Ice, Palette.Muted);
            float middle = y + h / 2, text = x + (first ? 150 : 108);
            Paint.Icon(sign, x + (first ? 78 : 56), middle, first ? 76 : 44, on ? Palette.Deep : first ? Palette.Ink : Palette.Accent);
            Paint.Text(name.ToUpperInvariant(), text, middle + (first ? 14 : 8), first ? 74 : 44, ink, 0, Painter.Head);
            Paint.Text(what, text + 2, middle + (first ? 46 : 32), first ? 20 : 17, quiet, 0, Painter.Medium);
        }
        Plate();
    }

    // Whose captain that is.
    private void Plate()
    {
        var team = Fixture.Teams[0];
        var club = Fixture.Club(0);
        const float w = 380, h = 100, x = Right - w, y = 734;
        Paint.Glass(x, y, w, h, 14);
        Paint.Crest(club, x + 54, y + h / 2, .72f);
        Paint.Text(club.Name.ToUpperInvariant(), x + 104, y + 50, 42, Palette.Ice, 0, Painter.Head);
        Paint.Text($"{Fixture.Shapes[(int)team.Shape]}    captain {Fixture.Player(9)}", x + 106, y + 78, 17, Palette.Muted, 0, Painter.Medium);
        Paint.Text(Painter.Number(team.Rating), x + w - 24, y + 66, 50, Palette.Accent, -1, Painter.Bold);
    }
}
