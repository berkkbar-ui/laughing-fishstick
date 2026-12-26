// The match stands still, and its figures stand beside what can be done now.
internal sealed class PauseScreen(Menu menu) : Screen(menu)
{
    public override float Cover => .6f;

    public override void Build()
    {
        (string Name, string Sign, System.Action Act)[] all =
        [
            ("Resume", Icon.Play, () => Menu.Resume()),
            ("Team and tactics", Icon.Team, () => Menu.Squad(Menu.Playing!.Seat)),
            ("Controls", Icon.Keys, () => Menu.Enter(Menu.Page.Keys)),
            ("Settings", Icon.Gear, () => Menu.Enter(Menu.Page.Settings)),
            ("Leave match", Icon.Leave, () => Menu.Ask("Leave the match?", Menu.Online.Line != null ? "The other player goes on against the computer." : "It cannot be continued later.", "Leave", () => Menu.Quit()))
        ];
        for (int i = 0; i < all.Length; i++) Button(Left, Top + 14 + i * 82, 440, 70, all[i].Name, all[i].Act, i == 0, all[i].Sign);
    }

    public override void Behind()
    {
        if (Menu.Match != null) Facts.Draw(Paint, Menu.Playing!, Menu.Match, 528, Top + 14, 1008, Hud.Clock(Menu.Match));
    }

    public override bool Back()
    {
        Menu.Resume();
        return true;
    }
}
