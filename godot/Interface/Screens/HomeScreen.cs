using Godot;
using System;

// The first page: what there is to do, the most wanted first and largest, in front of the player's club.
internal sealed class HomeScreen : Screen
{
    private const float Lean = .2f, From = 190, To = 772, Gap = 14, Most = 196;
    // Another kind of match is another line here. The heights share out the space.
    private readonly (string Name, string What, bool Big, Action Act)[] choices;

    public HomeScreen(Menu menu) : base(menu) => choices =
    [
        ("Kick off", "Against the computer, or two at this machine", true, () => Menu.Enter(Menu.Page.Setup)),
        ("Play online", "Against a friend: one opens a match, the other enters its code", true, () => Menu.Enter(Menu.Page.Online)),
        ("Settings", "", false, () => Menu.Enter(Menu.Page.Settings))
    ];

    public override void Build()
    {
        float parts = 0;
        foreach (var choice in choices) parts += choice.Big ? 1.8f : 1;
        float part = Mathf.Min((To - From - Gap * (choices.Length - 1)) / parts, Most / 1.8f), y = From;
        foreach (var (name, _, big, act) in choices)
        {
            float high = big ? part * 1.8f : part;
            // Each stands on the slant of the one above.
            Rows.Add(new(new(Left + 10 + (To - y - high) * Lean * .55f, y, big ? 690 : 490, high), name, Look.Bare, act));
            y += high + Gap;
        }
    }

    public override void Behind()
    {
        Paint.Box(Left, 58, 7, 36, Palette.Accent);
        Paint.Text("FOOTBALL KICK OFF", Left + 22, 92, 42, Palette.Ice, 0, Painter.Bold);
        for (int i = 0; i < choices.Length; i++)
        {
            var (name, what, big, _) = choices[i];
            var row = Rows[i];
            var a = row.Area;
            var (x, y, w, h) = (a.Position.X, a.Position.Y, a.Size.X - a.Size.Y * Lean, a.Size.Y);
            bool on = Menu.On(row);
            float out_ = on ? 14 * Menu.Grown : 0, line = big ? h * .61f : h * .68f;
            Paint.Slant(x + out_, y, w, h, on ? Palette.Ice : new(Palette.Tile, .86f), Lean);
            if (on) Paint.Slant(x + out_, y, 12, h, Palette.Accent, Lean);
            Paint.Text(name.ToUpperInvariant(), x + out_ + 42 + (h - line) * Lean, y + line, big ? 94 : 50, on ? Palette.Ink : Palette.Ice, 0, Painter.Bold);
            if (what != "") Paint.Text(what, x + out_ + 42 + h * .16f * Lean, y + h * .84f, 25, on ? Palette.Shade : Palette.Muted);
        }
    }
}
