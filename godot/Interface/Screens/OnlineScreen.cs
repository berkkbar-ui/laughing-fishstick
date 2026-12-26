using Godot;
using System.Linq;

// The way to a match against a friend: open one, or enter the code of his. What comes after either is the page Room.
internal sealed class OnlineScreen(Menu menu) : Screen(menu)
{
    private const float Wide = 730, Second = Right - Wide, High = 400;
    // The code of a match to join, letter by letter, and the letter that is being typed.
    private string code = new(' ', Online.Length);
    private int place;
    public bool Typing { get; private set; }
    private Online Online => Menu.Online;
    private bool Complete => !code.Contains(' ');

    public override void Opened() => Typing = false;

    public override void Build()
    {
        Button(Left, Top + 304, Wide, 96, "Open a match", () => Go(() => Online.Open()), true);
        Rows.Add(new(new(Second + 32, Top + 144, 462, 116), "Code", Look.Bare, () => Type(System.Math.Max(code.IndexOf(' '), 0))));
        Rows.Add(new(new(Second + 518, Top + 144, 180, 116), "Paste", Look.Button, () => { if (!Menu.Paste(DisplayServer.ClipboardGet())) Menu.Say("There is no code to paste. Copy it first, then come back here."); }));
        Button(Second, Top + 304, Wide, 96, "Join", Join, true);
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
        Heading(Left, "Open a match", "You get a code. Send it to your friend, who enters it here.");
        Heading(Second, "Join your friend", "Enter the code you were sent.");
        string say = Menu.Notice != "" ? Menu.Notice : Online.Trouble;
        if (say != "") Tell(say, Top + High + 20);
        Paint.Over("Then you see each other's teams, and the match begins when both are ready. It works between Windows, Mac and Linux.", Left, 684, 25, Palette.Paper);
        Paint.Over("Online play runs over Epic Online Services. Epic sees your internet address and a made-up number for this device.", Left, 726, 21, Palette.Paper);
        Paint.Over("Your friend does not see your address.", Left, 753, 21, Palette.Paper);
    }

    private void Heading(float x, string name, string help)
    {
        Paint.Panel(x, Top, Wide, High);
        Paint.Text(name, x + 32, Top + 64, 48, Palette.Paper, 0, Painter.Title);
        Paint.Text(help, x + 32, Top + 104, 25, Palette.Pale);
    }

    public override void Over()
    {
        // The five places of the code.
        var row = Rows[1];
        bool on = Menu.On(row);
        for (int i = 0; i < Online.Length; i++)
        {
            float x = row.Area.Position.X + i * 94, y = row.Area.Position.Y, h = row.Area.Size.Y;
            bool here = Typing ? i == place : on;
            var ink = here ? Palette.Lime : Palette.Ink;
            Paint.Box(x, y, 86, h, here ? Palette.Navy : Palette.Paper);
            Paint.Text(code[i].ToString(), x, y + 84, 74, ink, 86, Painter.Figures);
            if (code[i] == ' ') Paint.Box(x + 26, y + 86, 34, 4, here ? ink : Palette.Quiet);
        }
    }
}
