using Godot;

// Every setting in its group, with a word about the one under the cursor.
internal sealed class SettingsScreen(Menu menu) : Screen(menu)
{
    private const float Wide = 730, High = 48, Head = 40, Second = Top + Head + 4 * High + 16;

    public override void Build()
    {
        var settings = Menu.Settings;
        for (int g = 0; g < settings.Groups.Length; g++)
        {
            float x = Column(g), y = Line(g) + Head;
            foreach (var setting in settings.Groups[g].Settings)
            {
                Choice(x, y, Wide, High, setting.Name, () => setting.Text, by => Change(() => setting.Turn(by)), Look.Line, setting.Help, setting.Level ? () => setting.Share : null);
                y += High;
            }
            if (g < settings.Groups.Length - 1) continue;
            Add("Controls", "Which key does what, and which button on a gamepad.", () => Menu.Enter(Menu.Page.Keys));
            Add("Restore defaults", "Everything on this page as it was in the beginning. Your keys stay as they are.", () => Change(settings.Restore));
            Add("Credits and licences", "Whose work is in the game.", () => Menu.Enter(Menu.Page.Credits));
            Add("Show the log file", "What the game writes down as it runs. It helps if something went wrong.", () => OS.ShellOpen(ProjectSettings.GlobalizePath("user://logs")));

            void Add(string name, string help, System.Action act)
            {
                Rows.Add(new(new(x, y, Wide, High), name, Look.Button, act, Help: help));
                y += High;
            }
        }
    }

    private static float Column(int group) => group % 2 == 0 ? Left : Right - Wide;
    private static float Line(int group) => group < 2 ? Top : Second;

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
        for (int g = 0; g < Menu.Settings.Groups.Length; g++) Paint.Heading(Menu.Settings.Groups[g].Name, Column(g), Line(g), Wide, Head);
        if (Menu.Row is not { Help: not "" } row) return;
        Paint.Panel(Left, 734, Right - Left, 96);
        Paint.Text(row.Name, Left + 20, 773, 29, Palette.Lime, 0, Painter.Title);
        Paint.Text(row.Help, Left + 20, 807, 22, Palette.Paper);
    }
}
