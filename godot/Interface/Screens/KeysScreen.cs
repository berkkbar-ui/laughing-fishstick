using Godot;

// The keys of both players beside the buttons of a gamepad. Only the keys can be changed.
internal sealed class KeysScreen(Menu menu) : Screen(menu)
{
    private const float Wide = 730, High = 48, From = 196;
    private static readonly string[] OnPad = ["A", "B", "X", "Y", "LB", "RB", "RT", "LT",
        "Left stick", "Left stick", "Left stick", "Left stick", "Right stick", "Right stick", "Right stick", "Right stick", "D-pad", "D-pad", "D-pad", "D-pad"];
    private int side;
    // Whether the row under the cursor waits for a key.
    public bool Listening { get; private set; }

    public override void Opened() => (side, Listening) = (0, false);

    public override void Build()
    {
        Choice(Left, Top + 14, Right - Left, 50, "Keys of", () => $"Player {side + 1}", _ => side = 1 - side);
        for (int i = 0; i < Settings.ButtonNames.Length; i++)
        {
            int button = i;
            Rows.Add(new(new(i < 10 ? Left : Right - Wide, From + i % 10 * (High + 6), Wide, High), Settings.ButtonNames[i], Look.Line, () => { Listening = true; Menu.Say(""); },
                Value: () => Listening && Menu.Cursor == button + 1 ? "press a key" : Prompts.Name(Menu.Settings.Side(side).Bindings[button])));
        }
    }

    public override bool Take(Key key, JoyButton pad)
    {
        if (!Listening) return false;
        if (key == Key.Escape || pad == JoyButton.B) Listening = false;
        else if (key != Key.None)
        {
            string? taken = Menu.Settings.Bind(side, Menu.Cursor - 1, key);
            Menu.Say(taken == null ? "" : $"{Prompts.Name(key)} is used by {taken}");
            if (taken != null) return true;
            Listening = false;
            Menu.Settings.Save();
        }
        return true;
    }

    public override void Over()
    {
        for (int i = 0; i < OnPad.Length; i++)
        {
            var area = Rows[i + 1].Area;
            Paint.Text(OnPad[i], area.Position.X + 340, area.GetCenter().Y + 7, 18, Menu.Cursor == i + 1 ? Paint.OnLead : Palette.Quiet, 130, Painter.Plain);
        }
        string say = Menu.Notice != "" ? Menu.Notice : Listening ? "Press the new key, or Escape to keep the old one" : "In the middle: the same button on a gamepad";
        if (Menu.Notice != "") Paint.Box(Left, 752, Right - Left, 50, Palette.Amber);
        Paint.Text(say, Left, 784, 20, Menu.Notice != "" || Listening ? Palette.Ink : Palette.Quiet, Right - Left);
    }
}
