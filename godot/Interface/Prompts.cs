using Godot;
using System.Collections.Generic;
using System.Text.RegularExpressions;

// What to call a button on whatever the player holds. The game names buttons as a gamepad has them: "A", "LB+B", "LT / RT", "L" and "R" for the sticks.
internal static partial class Prompts
{
    // Whether the menus were last moved with a gamepad.
    public static bool Pad = Input.GetConnectedJoypads().Count > 0;
    private static readonly Dictionary<string, string[]> known = [];

    [GeneratedRegex("L up|LB|RB|LT|RT|[ABXYLR]")]
    private static partial Regex Buttons();

    // The same button on the keyboard of whoever plays this side, unless a gamepad is in his hands.
    public static string Of(string button, Controls who) => who.Gamepad ? button : Buttons().Replace(button, m => Keys(m.Value, who));

    // A button of the menus.
    public static string Menu(string button) => Pad ? button : button switch { "A" => "Enter", "B" => "Esc", "X" => "R", "Y" => "F", _ => button };

    // The faces of a gamepad are round, and so are its buttons here.
    public static bool Round(string part) => part is "A" or "B" or "X" or "Y";

    // And their letters have the colours that players know them by.
    public static Color Face(string part) => part switch { "A" => new("7ed957"), "B" => new("ff7a70"), "X" => new("6fc0ff"), _ => new("ffd84d") };

    public static string Name(Key key) => OS.GetKeycodeString(key).Replace("Kp ", "Num ");

    // The caps of a combination, and the signs between them.
    public static string[] Parts(string button)
    {
        if (!known.TryGetValue(button, out var parts)) known[button] = parts = Regex.Split(button, @"\s*([+/])\s*");
        return parts;
    }

    private static string Keys(string button, Controls who)
    {
        return button switch
        {
            "A" => One(Button.Pass),
            "B" => One(Button.Shoot),
            "X" => One(Button.Cross),
            "Y" => One(Button.Through),
            "LB" => One(Button.Switch),
            "RB" => One(Button.Press),
            "LT" => One(Button.Shield),
            "RT" => One(Button.Sprint),
            "L up" => One(Button.Up),
            "L" => Four(Button.Up),
            _ => Four(Button.LookUp)
        };

        string One(Button b) => Name(who.Bindings[(int)b]);
        // Four letters make one word. The arrows and other long names are known by their first.
        string Four(Button first)
        {
            string all = One(first) + One(first + 1) + One(first + 2) + One(first + 3);
            return all.Length == 4 ? all : One(first) == "Up" ? "Arrows" : $"{One(first)}...";
        }
    }
}
