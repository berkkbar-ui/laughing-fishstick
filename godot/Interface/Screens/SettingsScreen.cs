using Godot;

// Every setting in its group, with a word about the one under the cursor.
internal sealed class SettingsScreen(Menu menu) : Screen(menu)
{
    private const float Wide = 724, High = 50, Gap = 6, Second = 428;

    public override void Build()
    {
        var settings = Menu.Settings;
        for (int g = 0; g < settings.Groups.Length; g++)
        {
            float x = Column(g), y = Line(g) + 18;
            foreach (var setting in settings.Groups[g].Settings)
            {
                Choice(x, y, Wide, High, setting.Name, () => setting.Text, by => Change(() => setting.Turn(by)), Look.Line, setting.Help, setting.Level ? () => setting.Share : null);
                y += High + Gap;
            }
            if (g < settings.Groups.Length - 1) continue;
            Add("Controls", Icon.Keys, "Which key does what, and which button on a gamepad.", () => Menu.Enter(Menu.Page.Keys));
            Add("Restore defaults", Icon.Back, "Everything on this page as it was in the beginning. Your keys stay as they are.", () => Change(settings.Restore));
            Add("Credits and licences", Icon.Paper, "Whose work is in the game.", () => Menu.Enter(Menu.Page.Credits));
            Add("Show the log file", Icon.Info, "What the game writes down as it runs. It helps if something went wrong.", () => OS.ShellOpen(ProjectSettings.GlobalizePath("user://logs")));

            void Add(string name, string sign, string help, System.Action act)
            {
                Rows.Add(new(new(x, y, Wide, High), name, Look.Button, act, Help: help, Sign: sign));
                y += High + Gap;
            }
        }
    }

    private static float Column(int group) => group % 2 == 0 ? Left : Right - Wide;
    private static float Line(int group) => group < 2 ? Top + 24 : Second;

    // Save a setting if it moved, and put it to work.
    private void Change(System.Action change)
    {
        var before = Now();
        change();
        if (Now() == before) return;
        Menu.Settings.Save();
        Menu.Applied();

        int Now()
        {
            var hash = new System.HashCode();
            foreach (var (_, group) in Menu.Settings.Groups)
                foreach (var setting in group) hash.Add(setting.Value);
            return hash.ToHashCode();
        }
    }

    public override void Behind()
    {
        for (int g = 0; g < Menu.Settings.Groups.Length; g++) Paint.Text(Menu.Settings.Groups[g].Name, Column(g) + 2, Line(g) + 6, 25, Palette.Accent, 0, Painter.Head);
        if (Menu.Row is not { Help: not "" } row) return;
        Paint.Glass(Left, 750, Right - Left, 76);
        Paint.Icon(Icon.Info, Left + 36, 788, 30, Palette.Accent);
        Paint.Text(row.Name, Left + 70, 781, 19, Palette.Ice);
        Paint.Text(row.Help, Left + 70, 808, 17, Palette.Muted, 0, Painter.Medium);
    }
}
