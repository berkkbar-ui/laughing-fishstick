// After a match, under its result: once more, at a level that fits better if it was one-sided, or back to the menu.
internal sealed class ResultScreen(Menu menu) : Screen(menu)
{
    // The goals by which the person at this machine has won.
    public int Margin;
    public override float Cover => 0;
    private bool Online => Menu.Online.Line != null;
    // Online: whether the friend has left, and whether he wants to play again.
    private (bool Gone, bool Invited) shown;
    private (bool, bool) Now => (Online && Menu.Online.Gone, Menu.Online.Invited);

    public override void Build()
    {
        shown = Now;
        if (shown.Gone)
        {
            Button(620, 756, 360, 68, "Main menu", () => Menu.Quit(), true, Icon.Home);
            return;
        }
        int? fit = Online ? null : Fixture.Fitting(Margin);
        float x = fit == null ? 430 : 240;
        Button(x, 756, 360, 68, "Rematch", () => Menu.Start(), true, Icon.Again);
        if (fit is int level) Button(620, 756, 360, 68, "Rematch, " + Fixture.Levels[level], () =>
        {
            Fixture.Level = level;
            Menu.Changed();
            Menu.Start();
        });
        Button(1240 - x, 756, 360, 68, "Main menu", () => Menu.Quit(), sign: Icon.Home);
    }

    public override bool Stale()
    {
        if (!Online || shown == Now) return false;
        Menu.Renew(Menu.RowName);
        return true;
    }

    public override void Over()
    {
        string say = shown.Gone ? "Your friend has left" : shown.Invited ? "Your friend wants a rematch" : "";
        if (say == "") return;
        float w = Painter.Width(say, 20) + 48;
        Paint.Glass(800 - w / 2, 838, w, 46);
        Paint.Text(say, 800 - w / 2, 868, 20, shown.Gone ? Palette.Ice : Palette.Accent, w);
    }

    public override bool Back()
    {
        Menu.Quit();
        return true;
    }
}
