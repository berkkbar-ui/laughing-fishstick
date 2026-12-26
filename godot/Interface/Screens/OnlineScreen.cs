using Godot;
using System.Linq;

// The way to a match against a friend: open one, or enter the code of his. What comes after either is the page Room.
internal sealed class OnlineScreen(Menu menu) : Screen(menu)
{
    private const float Wide = 722, Second = Right - Wide, High = 420;
    // The code of a match to join, letter by letter, and the letter that is being typed.
    private string code = new(' ', Online.Length);
    private int place;
    public bool Typing { get; private set; }
    private Online Online => Menu.Online;
    private bool Complete => !code.Contains(' ');

    public override void Opened() => Typing = false;

    public override void Build()
    {
        Button(Left + 36, Top + 296, Wide - 72, 88, "Open a match", () => Go(() => Online.Open()), true, Icon.Open);
        Rows.Add(new(new(Second + 36, Top + 150, 460, 100), "Code", Look.Bare, () => Type(System.Math.Max(code.IndexOf(' '), 0))));
        Button(Second + 512, Top + 150, 174, 100, "Paste", () => { if (!Menu.Paste(DisplayServer.ClipboardGet())) Menu.Say("There is no code to paste. Copy it first, then come back here."); });
        Button(Second + 36, Top + 296, Wide - 72, 88, "Join", Join, true, Icon.Join);
    }

    private void Join()
    {
        if (Complete) Go(() => Online.Join(code));
        else Menu.Say($"A code has {Online.Length} letters and figures.");
    }

    // On to the page Room, unless there is something in the way.
    private void Go(System.Action begin)
    {
        begin();
        if (Online.Busy) Menu.Enter(Menu.Page.Room);
    }

    private void Type(int at)
    {
        (Typing, place) = (true, at);
        Menu.Say("");
        Menu.Point("Code");
    }

    // A code from the clipboard. Returns whether there was one.
    public bool Paste(string text)
    {
        text = text.Trim().ToUpperInvariant();
        if (text.Length != Online.Length || !text.All(Online.Letters.Contains)) return false;
        code = text;
        Finish();
        return true;
    }

    private void Finish()
    {
        Typing = false;
        Menu.Say("");
        Menu.Point("Join");
    }

    public override bool Take(Key key, JoyButton pad)
    {
        char typed = key is >= Key.Kp0 and <= Key.Kp9 ? (char)('0' + (key - Key.Kp0)) : key is >= Key.Key0 and <= Key.Z ? (char)key : ' ';
        // Whoever simply begins to type means the code.
        if (!Typing && Online.Letters.Contains(typed))
        {
            code = new(' ', Online.Length);
            Type(0);
        }
        if (!Typing) return false;
        int by = key == Key.Up || pad == JoyButton.DpadUp ? 1 : key == Key.Down || pad == JoyButton.DpadDown ? -1 : 0;
        if (Online.Letters.Contains(typed))
        {
            Put(typed);
            if (place == Online.Length - 1 && Complete) Finish(); else place = System.Math.Min(place + 1, Online.Length - 1);
        }
        else if (by != 0) Put(Online.Letters[code[place] == ' ' ? 0 : Turned(Online.Letters.IndexOf(code[place]), by, Online.Letters.Length)]);
        else if (key == Key.Left || pad == JoyButton.DpadLeft) place = System.Math.Max(place - 1, 0);
        else if (key == Key.Right || pad == JoyButton.DpadRight) place = System.Math.Min(place + 1, Online.Length - 1);
        else if (key == Key.Backspace)
        {
            if (code[place] == ' ') place = System.Math.Max(place - 1, 0);
            Put(' ');
        }
        else if (key == Key.Enter || pad == JoyButton.A) { if (Complete) Finish(); else Typing = false; }
        else if (key == Key.Escape || pad == JoyButton.B) Typing = false;
        return true;

        void Put(char c) => code = code[..place] + c + code[(place + 1)..];
    }

    public override void Behind()
    {
        Heading(Left, "OPEN A MATCH", "You get a code. Send it to your friend, who enters it on the same page.");
        Heading(Second, "JOIN YOUR FRIEND", "Enter the code you were sent.");
        string say = Menu.Notice != "" ? Menu.Notice : Online.Trouble;
        if (say != "")
        {
            Paint.Box(Left, Top + High + 24, Right - Left, 60, Palette.Warning, 10);
            Paint.Text(say, Left, Top + High + 61, 20, Palette.Ink, Right - Left);
        }
        Paint.Text("Then you see each other's teams, and the match begins when both are ready. It works between Windows, Mac and Linux.", Left, 700, 19, Palette.Ice);
        Paint.Text("Online play runs over Epic Online Services. Epic sees your internet address and a made-up number for this device. Your friend does not see your address.", Left, 732, 16, Palette.Muted, 0, Painter.Medium);
    }

    private void Heading(float x, string name, string help)
    {
        Paint.Glass(x, Top + 14, Wide, High - 14, 14);
        Paint.Text(name, x + 36, Top + 76, 50, Palette.Ice, 0, Painter.Head);
        Paint.Text(help, x + 36, Top + 110, 18, Palette.Muted, 0, Painter.Medium);
    }

    public override void Over()
    {
        // The five places of the code.
        var row = Rows[1];
        bool on = Menu.On(row);
        for (int i = 0; i < Online.Length; i++)
        {
            float x = row.Area.Position.X + i * 93, y = row.Area.Position.Y, h = row.Area.Size.Y;
            bool here = Typing ? i == place : on;
            Paint.Box(x, y, 86, h, here ? Palette.Ice : Palette.Tile, 10);
            Paint.Text(code[i].ToString(), x, y + 75, 66, here ? Palette.Ink : Palette.Ice, 86, Painter.Bold);
            if (code[i] == ' ') Paint.Box(x + 26, y + 72, 34, 3, here ? Palette.Ink : Palette.Muted);
        }
    }
}
