// After a match, under its result: once more, at a level that fits better if it was one-sided, or back to the menu.
internal sealed class ResultScreen(Menu menu) : Screen(menu)
{
    // The goals by which the person at this machine has won.
    public int Margin;
    public override float Cover => 0;

    public override void Build()
    {
        bool online = Menu.Online.Line != null;
        int? fit = online ? null : Fixture.Fitting(Margin);
        float x = fit == null ? 430 : 240;
        Button(x, 756, 360, 68, online ? "Play again" : "Rematch", () => Menu.Start(), true);
        if (fit is int level) Button(620, 756, 360, 68, "Rematch, " + Fixture.Levels[level], () =>
        {
            Fixture.Level = level;
            Menu.Changed();
            Menu.Start();
        });
        Button(1240 - x, 756, 360, 68, "Main menu", () => Menu.Quit());
    }

    public override bool Back()
    {
        Menu.Quit();
        return true;
    }
}
