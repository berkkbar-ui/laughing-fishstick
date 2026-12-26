using Godot;

// The match stands still behind what can be done now and its figures.
internal sealed class PauseScreen(Menu menu) : Screen(menu)
{
    private const float Panel = 500, From = 196, High = 92;
    public override float Cover => .55f;
    public override bool Dark => true;

    public override void Build()
    {
        (string Name, System.Action Act)[] all =
        [
            ("Resume", () => Menu.Resume()),
            ("Team and tactics", () => Menu.Squad(Menu.Playing!.Seat)),
            ("Controls", () => Menu.Enter(Menu.Page.Keys)),
            ("Settings", () => Menu.Enter(Menu.Page.Settings)),
            ("Leave match", () => Menu.Ask("Leave the match?", Menu.Online.Line != null ? "The other player goes on against the computer." : "It cannot be continued later.", "Leave", () => Menu.Quit()))
        ];
        for (int i = 0; i < all.Length; i++) Entry(From + i * High, Panel + 20, High, all[i].Name, all[i].Act);
    }

    public override void Behind()
    {
        Paint.Box(-400, -200, 400 + Panel, 1300, Palette.Paper);
        Paint.Text("Paused", Left, 124, 38, Palette.Ink, 0, Painter.Title);
        for (int i = 1; i < Rows.Count; i++) Paint.Box(Left, Rows[i].Area.Position.Y, Panel - Left - 40, 1, Palette.Track);
        if (Menu.Match != null) Facts.Draw(Paint, Menu.Playing!, Menu.Match, Panel + 76, 160, Right - Panel - 76, Hud.Clock(Menu.Match));
    }

    public override bool Back()
    {
        Menu.Resume();
        return true;
    }
}
