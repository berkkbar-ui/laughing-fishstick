// The match stands still, and its figures stand beside what can be done now.
internal sealed class PauseScreen(Menu menu) : Screen(menu)
{
    public override float Cover => .72f;

    public override void Build()
    {
        (string Name, System.Action Act)[] all = [("Resume", () => Menu.Resume()), ("Settings", () => Menu.Enter(Menu.Page.Settings)), ("Keys and buttons", () => Menu.Enter(Menu.Page.Keys)),
            ("Leave match", () => Menu.Ask("Leave the match?", Menu.Online.Line != null ? "The other player goes on against the computer." : "It cannot be continued later.", "Leave", () => Menu.Quit()))];
        for (int i = 0; i < all.Length; i++) Button(Left, 160 + i * 84, 440, 74, all[i].Name, all[i].Act, i == 0);
    }

    public override void Behind()
    {
        if (Menu.Match != null) Facts.Draw(Paint, Menu.Playing!, Menu.Match, 528, 160, 1008, "SO FAR");
    }

    public override bool Back()
    {
        Menu.Resume();
        return true;
    }
}
