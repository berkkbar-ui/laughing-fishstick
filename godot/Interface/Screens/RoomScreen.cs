using Godot;
using FootballSim;

// Two friends before a match, or between two: each changes his own team until he is ready, and sees how far the other is. Until the friend has come
// there is nothing to change, and his side shows the code that brings him here.
internal sealed class RoomScreen : Screen
{
    private const float Band = 706, High = 112;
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
            if (Online.Hosting && !ready) Choice(Left, Band, 384, High, "Half length", () => $"{Fixture.HalfMinutes[Fixture.Half]} min", Longer, Look.Tile);
            Button(560, Band, 480, High, ready ? "Edit again" : "Ready", () => Room?.Say(!ready), true);
            Button(Right - 384, Band, 384, High, "Leave", Menu.GoBack);
        }
        else
        {
            if (Online.Waiting) Button(Empty + 44, 482, 688, 80, "Copy the code", Copy, true);
            Button(Empty + 44, 576, 688, 72, "Cancel", Menu.GoBack);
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
            Paint.Sheet(Left, Band, 384, High);
            Paint.Text("Half length", Left + 20, Band + 34, 17, Palette.Quiet, 0, Painter.Plain);
            Paint.Text($"{Fixture.HalfMinutes[Online.Meeting.Half]} min", Left + 20, Band + High - 24, 32, Palette.Ink, 0, Painter.Title);
        }
        string say = Quiet ? "Nothing is heard from your friend. Waiting for the line to come back."
            : (Room.Ready, Room.TheyAreReady) switch
            {
                (true, true) => "Here we go",
                (true, false) => "Your team is locked. Your friend is still editing.",
                (false, true) => "Your friend is ready and waits for you",
                _ => "Change what you like. The match begins when both are ready."
            };
        float w = Painter.Width(say, 19) + 44;
        Paint.Box(800 - w / 2, 640, w, 46, Quiet ? Palette.Amber : Palette.Ink);
        Paint.Text(say, 800 - w / 2, 670, 19, Quiet ? Palette.Ink : Palette.Paper, w);
    }

    // The code to pass on, or how far the search has come.
    private void Alone()
    {
        Paint.Sheet(Empty, TeamCard.Y, 776, TeamCard.Height);
        if (Online.Waiting)
        {
            Paint.Text("Send this code to your friend", Empty + 44, 184, 34, Palette.Ink, 0, Painter.Title);
            for (int i = 0; i < Online.Code.Length; i++)
            {
                float x = Empty + 44 + i * 140;
                Paint.Box(x, 216, 128, 156, Palette.Ink);
                Paint.Text(Online.Code[i..(i + 1)], x, 332, 108, Palette.Paper, 128, Painter.Figures);
            }
            Paint.Prose("Your friend enters it under Play online. Then you both choose your teams here.", Empty + 44, 416, 18, Palette.Quiet, 688);
        }
        else
        {
            Paint.Prose(Online.Status, Empty + 44, 330, 30, Palette.Ink, 688);
            if (!Online.Hosting) Paint.Text($"Code {Online.Code}", Empty + 44, 184, 34, Palette.Ink, 0, Painter.Title);
        }
        string say = Menu.Notice != "" ? Menu.Notice : Online.Trouble;
        if (say == "") return;
        Paint.Box(Left, Band + 24, Right - Left, 60, Palette.Amber);
        Paint.Text(say, Left, Band + 61, 20, Palette.Ink, Right - Left);
    }

    public override void Over()
    {
        cards[Seat].Over(Met && !Room!.Ready);
        if (Met) cards[1 - Seat].Over(false);
    }
}
