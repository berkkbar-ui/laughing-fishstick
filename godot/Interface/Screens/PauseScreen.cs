using Godot;

// The match stands still behind what can be done now and its figures.
internal sealed class PauseScreen(Menu menu) : Screen(menu)
{
    private const float Wide = 420, High = 72;
    public override float Cover => .5f;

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
        for (int i = 0; i < all.Length; i++) Button(Left, Top + i * High, Wide, High, all[i].Name, all[i].Act);
    }

    public override void Behind()
    {
        if (Menu.Match != null) Facts.Draw(Paint, Menu.Playing!, Menu.Match, Left + Wide + 40, Top, Right - Left - Wide - 40, Hud.Clock(Menu.Match));
    }

    public override bool Back()
    {
        Menu.Resume();
        return true;
    }
}
