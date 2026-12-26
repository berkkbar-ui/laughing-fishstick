using Godot;
using FootballSim;

// Two friends before a match, or between two: each changes his own team until he is ready, and sees how far the other is. Until the friend has come
// there is nothing to change, and his side shows the code that brings him here.
internal sealed class RoomScreen : Screen
{
    private const float Band = 676;
    private readonly TeamCard[] cards;

    public RoomScreen(Menu menu) : base(menu) =>
        cards = [new(menu, () => (Online.Meeting, 0), Left, "", 0), new(menu, () => (Online.Meeting, 1), Right - TeamCard.Width, "", 0)];

    public override float Cover => 0;
    private Online Online => Menu.Online;
    private Room? Room => Online.Room;
    private int Seat => Online.Meeting.Seat;
    // Whether the friend's team is there to be seen.
    private bool Met => Room?.Theirs != null;
    private bool Quiet => Room?.Silence > 3;
    private (bool, string, Lineup?, bool, bool, bool, int, string) shown;
    private (bool, string, Lineup?, bool, bool, bool, int, string) Now => (Online.Waiting, Online.Status, Room?.Theirs, Room?.Ready == true, Room?.TheyAreReady == true, Quiet, Online.Meeting.Half, Online.Trouble);
    public override int First => Rows.FindIndex(r => r.Name is "Ready" or "Edit again" or "Copy the code" or "Cancel");

    public override void Build()
    {
        shown = Now;
        bool ready = Room?.Ready == true;
        if (Met)
        {
            // How long it takes is for the host to say, before he is ready.
            if (Online.Hosting && !ready) Choice(Left, Band + 18, 384, 108, "Half length", () => $"{Fixture.HalfMinutes[Fixture.Half]} min", Longer, Look.Tile);
            Button(560, Band + 18, 480, 108, ready ? "Edit again" : "Ready", () => Room?.Say(!ready), true);
            Button(Right - 384, Band + 18, 384, 108, "Leave", Menu.GoBack);
        }
        else
        {
            if (Online.Waiting) Button(Empty + 48, 470, 680, 80, "Copy the code", Copy, true, Icon.Copy);
            Button(Empty + 48, 566, 680, 72, "Cancel", Menu.GoBack);
        }
        if (Met && !ready) cards[Seat].Build(Rows);
    }

    private void Longer(int by)
    {
        Fixture.Half = Turned(Fixture.Half, by, Fixture.HalfMinutes.Length);
        Menu.Changed();
    }

    private void Copy()
    {
        DisplayServer.ClipboardSet(Online.Code);
        Menu.Say("Copied. Now send it to your friend.");
    }

    // The left edge of the panel on the side of whoever has not come yet.
    private float Empty => Seat == 0 ? Right - 776 : Left;

    public override bool Stale()
    {
        if (shown == Now) return false;
        // Whoever is just choosing his team is not interrupted.
        Menu.Renew(Menu.RowName is "Club" or "Formation" or "Team" or "Half length" or "Leave" ? Menu.RowName : "");
        return true;
    }

    // Nobody is left alone without a question.
    public override bool Back()
    {
        if (Met) Menu.Ask("Leave your friend?", "The match does not begin, and your friend is told.", "Leave", Off);
        else Off();
        return true;
    }

    private void Off()
    {
        Online.Leave();
        Menu.Open(Menu.Page.Online);
    }

    public override void Behind()
    {
        cards[Seat].Behind("You", Met ? Room!.Ready : null);
        if (!Met) { Alone(); return; }
        cards[1 - Seat].Behind("Your friend", Room!.TheyAreReady);
        if (!Online.Hosting || Room.Ready)
        {
            Paint.Glass(Left, Band + 18, 384, 108);
            Paint.Text("Half length", Left, Band + 52, 17, Palette.Muted, 384, Painter.Medium);
            Paint.Text($"{Fixture.HalfMinutes[Online.Meeting.Half]} min", Left, Band + 96, 38, Palette.Ice, 384, Painter.Bold);
        }
        string say = Quiet ? "Nothing is heard from your friend. Waiting for the line to come back."
            : (Room.Ready, Room.TheyAreReady) switch
            {
                (true, true) => "Here we go",
                (true, false) => "Your team is locked. Your friend is still editing.",
                (false, true) => "Your friend is ready and waits for you",
                _ => "Change what you like. The match begins when both are ready."
            };
        float w = Painter.Width(say, 20) + 48;
        Paint.Box(800 - w / 2, 618, w, 48, Quiet ? Palette.Warning : new(Palette.Ink, .86f), 12);
        Paint.Text(say, 800 - w / 2, 649, 20, Quiet ? Palette.Ink : Palette.Ice, w);
    }

    // The code to pass on, or how far the search has come.
    private void Alone()
    {
        Paint.Glass(Empty, Top, 776, 546, 14);
        if (Online.Waiting)
        {
            Paint.Text("SEND THIS CODE TO YOUR FRIEND", Empty, Top + 64, 34, Palette.Ice, 776, Painter.Head);
            for (int i = 0; i < Online.Code.Length; i++)
            {
                float x = Empty + 48 + i * 138;
                Paint.Box(x, Top + 92, 128, 156, Palette.Ink, 12);
                Paint.Text(Online.Code[i..(i + 1)], x, Top + 212, 126, Palette.Ice, 128, Painter.Bold);
            }
            Paint.Text("Your friend enters it under Play online. Then you both choose your teams here.", Empty, Top + 298, 18, Palette.Muted, 776, Painter.Medium);
        }
        else
        {
            Paint.Text(Online.Status.ToUpperInvariant(), Empty, Top + 230, 48, Palette.Ice, 776, Painter.Head);
            if (!Online.Hosting) Paint.Text($"Code {Online.Code}", Empty, Top + 278, 22, Palette.Muted, 776);
        }
        string say = Menu.Notice != "" ? Menu.Notice : Online.Trouble;
        if (say == "") return;
        Paint.Box(64, Band + 24, 1472, 60, Palette.Warning, 10);
        Paint.Text(say, 64, Band + 61, 20, Palette.Ink, 1472);
    }

    public override void Over()
    {
        cards[Seat].Over(Met && !Room!.Ready);
        if (Met) cards[1 - Seat].Over(false);
    }
}
