using Godot;
using System.Linq;

// A match against somebody on another machine: open one and pass its code on, or enter the code of one.
internal sealed class OnlineScreen(Menu menu) : Screen(menu)
{
    private const float X = 480, Wide = Right - X;
    private readonly TeamCard team = new(menu, 0, Left, "");
    // The code of a match to join, letter by letter, and the letter that is being typed.
    private string code = new(' ', Online.Length);
    private int place;
    public bool Typing { get; private set; }
    private Online Online => Menu.Online;
    private bool Complete => !code.Contains(' ');
    public override int First => 0;
    private (bool Busy, bool Waiting, string Status) shown;

    public override void Opened() => Typing = false;

    public override void Build()
    {
        shown = (Online.Busy, Online.Waiting, Online.Status);
        if (Online.Busy)
        {
            if (Online.Waiting) Button(X + 330, 520, 396, 60, "Copy the code", () => { DisplayServer.ClipboardSet(Online.Code); Menu.Say("Copied"); }, true);
            Button(X + 330, 592, 396, 60, "Cancel", () => Online.Leave());
            return;
        }
        Button(X + 32, 258, 460, 72, "Open a match", () => Online.Open(), true);
        Choice(X + Wide - 492, 258, 460, 72, "Half length", () => $"{Fixture.HalfMinutes[Fixture.Half]} min", d => { Fixture.Half = Turned(Fixture.Half, d, Fixture.HalfMinutes.Length); Menu.Changed(); });
        Rows.Add(new(new(X + 32, 548, 460, 78), "Code", Look.Bare, () => (Typing, place) = (true, System.Math.Max(code.IndexOf(' '), 0))));
        Button(X + Wide - 492, 551, 460, 72, "Join", () => { if (Complete) Online.Join(code); else Menu.Say($"A code has {Online.Length} letters and figures"); }, true);
        team.Build(Rows);
    }

    // Follow what happens online while the page is open.
    public override bool Stale()
    {
        if (shown == (Online.Busy, Online.Waiting, Online.Status)) return false;
        bool turned = shown.Busy != Online.Busy || shown.Waiting != Online.Waiting;
        shown = (Online.Busy, Online.Waiting, Online.Status);
        Menu.Say("");
        if (turned)
        {
            Typing = false;
            Menu.Renew();
        }
        return true;
    }

    // Back from a match that is being looked for is only as far as this page.
    public override bool Back()
    {
        if (!Online.Busy) return false;
        Online.Leave();
        return true;
    }

    // A code from the clipboard. Returns whether there was one.
    public bool Paste(string text)
    {
        text = text.Trim().ToUpperInvariant();
        if (Online.Busy || text.Length != Online.Length || !text.All(Online.Letters.Contains)) return false;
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
        if (!Typing) return false;
        char typed = key is >= Key.Kp0 and <= Key.Kp9 ? (char)('0' + (key - Key.Kp0)) : key is >= Key.Key0 and <= Key.Z ? (char)key : ' ';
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
        team.Behind("Your team");
        string say = Menu.Notice != "" ? Menu.Notice : Online.Status;
        if (Online.Busy)
        {
            Paint.Box(X, Top, Wide, 556, Palette.Panel, 6);
            if (Online.Waiting) Paint.Text(string.Join(' ', Online.Code.ToCharArray()), X, 380, 150, Palette.Ice, Wide, Painter.Bold);
            Paint.Text(say, X, Online.Waiting ? 456 : 380, 32, Palette.Muted, Wide);
        }
        else
        {
            Heading(Top, "OPEN A MATCH", "You get a code to pass on. Whoever enters it plays against you, on Windows, Mac or Linux.");
            Heading(Top + 290, "JOIN A MATCH", "Enter the code you were given, or paste it with Ctrl+V.");
            Paint.Text(say, X, 720, 27, Palette.Warning, Wide);
        }
        Paint.Text("Online play runs over Epic Online Services. Epic sees your internet address and a made-up number for this device.", X, 768, 23, Palette.Muted);
        Paint.Text("The other player does not see your address.", X, 798, 23, Palette.Muted);
    }

    private void Heading(float y, string name, string help)
    {
        Paint.Box(X, y, Wide, 266, Palette.Panel, 6);
        Paint.Text(name, X + 32, y + 62, 44, Palette.Ice, 0, Painter.Bold);
        Paint.Text(help, X + 32, y + 106, 26, Palette.Muted);
    }

    public override void Over()
    {
        if (Online.Busy)
        {
            // It is no time to change the team, but it is good to see it.
            TeamCard.Still(Menu, 0, Left);
            return;
        }
        team.Over();
        // The five places of the code.
        var row = Rows.Find(r => r.Name == "Code")!;
        bool on = Menu.On(row);
        for (int i = 0; i < Online.Length; i++)
        {
            float x = row.Area.Position.X + i * 93, y = row.Area.Position.Y;
            bool here = Typing ? i == place : on;
            Paint.Box(x, y, 86, row.Area.Size.Y, here ? Palette.Ice : Palette.Tile, 6);
            Paint.Text(code[i].ToString(), x, y + 58, 52, here ? Palette.Ink : Palette.Ice, 86, Painter.Bold);
            if (code[i] == ' ') Paint.Box(x + 26, y + 56, 34, 3, here ? Palette.Ink : Palette.Muted);
        }
    }
}
