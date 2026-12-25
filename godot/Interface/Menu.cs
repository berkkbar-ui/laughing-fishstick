using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using System.Linq;

// The menus: a first page with everything there is to do, the pages behind it, and at the bottom what the buttons do. Pages are in Screens. Here the
// cursor moves between their rows, and one page leads to another and back.
internal sealed class Menu
{
    public enum Page { None, Home, Setup, Online, Room, Squad, Settings, Keys, Credits, Pause, Result, Ask }

    // The bands at the top and at the bottom.
    private const float Head = 84, Foot = 848;

    public readonly Painter Paint;
    public readonly Fixture Fixture;
    public readonly Settings Settings;
    public readonly Online Online;
    private readonly Backdrop backdrop;
    private readonly Dictionary<Page, Screen> screens;
    private readonly Stack<Page> back = new();
    private static readonly string version = ProjectSettings.GetSetting("application/config/version").AsString();

    // What the game does when a row asks for it.
    public Action Start = () => { }, Resume = () => { }, Quit = () => { }, Close = () => { }, Changed = () => { }, Applied = () => { };
    // A sound for the cursor that moves (false) and for something chosen (true).
    public Action<bool> Sound = _ => { };
    // What is being played, for the pages over a match.
    public Fixture? Playing { get; private set; }
    public Match? Match { get; private set; }

    public Page Now { get; private set; } = Page.None;
    public int Cursor { get; private set; }
    // Something the player should know at once.
    public string Notice { get; private set; } = "";
    // Seconds since the cursor came to its row, which grows into its place.
    private float still = 1;
    public float Grown => Mathf.SmoothStep(0, 1, still);

    public Menu(CanvasLayer layer, Fixture fixture, Settings settings, Online online)
    {
        (Fixture, Settings, Online) = (fixture, settings, online);
        backdrop = new Backdrop(layer);
        Paint = new Painter(layer, Draw);
        Paint.Board.MouseFilter = Control.MouseFilterEnum.Stop;
        Paint.Board.GuiInput += Click;
        screens = new()
        {
            [Page.Home] = new HomeScreen(this),
            [Page.Setup] = new MatchScreen(this),
            [Page.Online] = new OnlineScreen(this),
            [Page.Room] = new RoomScreen(this),
            [Page.Squad] = new SquadScreen(this),
            [Page.Settings] = new SettingsScreen(this),
            [Page.Keys] = new KeysScreen(this),
            [Page.Credits] = new CreditsScreen(this),
            [Page.Pause] = new PauseScreen(this),
            [Page.Result] = new ResultScreen(this),
            [Page.Ask] = new AskScreen(this)
        };
    }

    private T Of<T>(Page page) where T : Screen => (T)screens[page];
    private Screen Screen => screens[Now];
    public Row? Row => Now == Page.None ? null : Screen.Rows[Cursor];
    public string RowName => Row?.Name ?? "";
    public int Rows => Screen.Rows.Count;
    public bool On(Row row) => Row == row;
    public bool Listening => Now == Page.Keys && Of<KeysScreen>(Page.Keys).Listening;
    public bool Typing => Now == Page.Online && Of<OnlineScreen>(Page.Online).Typing;
    // The page that is looked at, also while a question stands in front of it.
    public Page Seen => Now == Page.Ask && back.Count > 0 ? back.Peek() : Now;
    // Whether two teams stand behind the page, and whether a match does.
    public bool Staged => Seen is Page.Setup or Page.Room;
    private bool Within => (back.Count == 0 ? Now : back.Last()) is Page.Pause or Page.Result;

    public void Load(Fixture playing, Match match) => (Playing, Match) = (playing, match);

    // From outside: nothing leads back from here.
    public void Open(Page page, string notice = "")
    {
        back.Clear();
        Show(page);
        Notice = notice;
    }

    // After a match that was won by so many goals.
    public void Finish(int margin)
    {
        Of<ResultScreen>(Page.Result).Margin = margin;
        Open(Page.Result);
    }

    public void Enter(Page page)
    {
        back.Push(Now);
        Show(page);
    }

    public void Squad(int side)
    {
        Of<SquadScreen>(Page.Squad).Side = side;
        Enter(Page.Squad);
    }

    public void Ask(string question, string detail, string yes, Action act)
    {
        Of<AskScreen>(Page.Ask).Put(question, detail, yes, act);
        Enter(Page.Ask);
    }

    public void Leave()
    {
        if (back.Count > 0) Show(back.Pop());
        else if (Now != Page.Home) Show(Page.Home);
        else Ask("Quit the game?", "Your teams and settings are saved.", "Quit the game", () => Close());
    }

    private void Show(Page page)
    {
        Now = page;
        Notice = "";
        Paint.Board.Visible = page != Page.None;
        if (page == Page.None) return;
        Screen.Opened();
        Renew();
    }

    // The rows of the page anew, with the cursor on its first one, or on the one of this name if there still is one.
    public void Renew(string name = "")
    {
        Screen.Rows.Clear();
        Screen.Build();
        int same = Screen.Rows.FindIndex(r => r.Name == name);
        Cursor = same < 0 ? Screen.First : same;
        Paint.Board.QueueRedraw();
    }

    public void Say(string notice) => Notice = notice;
    public void Point(string row) => Hover(Screen.Rows.FindIndex(r => r.Name == row));

    public void Hover(int row)
    {
        if (Cursor == row) return;
        (Cursor, still) = (row, 0);
        Paint.Board.QueueRedraw();
    }

    // Every picture. What happens elsewhere may change the page, and the cursor grows into its row.
    public void Refresh(float dt = 0)
    {
        backdrop.Update(dt, Club.All[Fixture.Teams[0].Club], Now != Page.None && !Staged && !Within, Seen == Page.Home);
        if (Now == Page.None) return;
        if (Now == Page.Room || back.Contains(Page.Room))
        {
            // Without the friend there is nothing to change and nobody to leave, only the room with its code, or not even that.
            while (Now != Page.Room && Online.Room?.Theirs == null) Show(back.Pop());
            if (!Online.Busy) Open(Page.Online);
        }
        if (Screen.Stale() || still < 1) Paint.Board.QueueRedraw();
        still = Settings.Tested ? 1 : Mathf.Min(still + dt * 11, 1);
    }

    // A code from the clipboard. Returns whether there was one.
    public bool Paste(string text) => Now == Page.Online && Of<OnlineScreen>(Page.Online).Paste(text);

    // Returns whether the menu used the event.
    public bool Input(Key key, JoyButton pad)
    {
        if (Now == Page.None) return false;
        if (key != Key.None || pad != JoyButton.Invalid) Prompts.Pad = pad != JoyButton.Invalid;
        Refresh();
        Paint.Board.QueueRedraw();
        if (Screen.Take(key, pad)) return true;
        if (key == Key.Up || pad == JoyButton.DpadUp) Move(0, -1);
        else if (key == Key.Down || pad == JoyButton.DpadDown) Move(0, 1);
        else if (key == Key.Left || pad == JoyButton.DpadLeft) Sideways(-1);
        else if (key == Key.Right || pad == JoyButton.DpadRight) Sideways(1);
        else if (key == Key.Enter || pad == JoyButton.A) Choose();
        else if (key == Key.Escape || pad == JoyButton.B) GoBack();
        // What most people want here: go on, kick off, ready, once more.
        else if (pad == JoyButton.Start && Now is Page.Pause or Page.Setup or Page.Room or Page.Result) Screen.Rows[Screen.First].Act!();
        else return false;
        return true;
    }

    private void Choose()
    {
        var row = Row!;
        Sound(true);
        if (row.Act != null) row.Act();
        else row.Turn!(1);
    }

    public void GoBack()
    {
        Sound(true);
        if (!Screen.Back()) Leave();
    }

    // A row with a value turns it. Otherwise the cursor moves across.
    private void Sideways(int by)
    {
        if (Row!.Turn is not Action<int> turn)
        {
            Move(by, 0);
            return;
        }
        Sound(false);
        turn(by);
    }

    // To the nearest row in that direction.
    private void Move(int dx, int dy)
    {
        var rows = Screen.Rows;
        var from = rows[Cursor].Area;
        int best = -1;
        float score = float.MaxValue;
        for (int i = 0; i < rows.Count; i++)
        {
            var to = rows[i].Area;
            var gap = to.GetCenter() - from.GetCenter();
            float along = gap.X * dx + gap.Y * dy;
            // What lies beside this row is not in that direction, even if its middle is a little further on.
            var (size, other) = dx == 0 ? (from.Size.Y, to.Size.Y) : (from.Size.X, to.Size.X);
            if (along < Mathf.Max(size, other) / 2) continue;
            // Across the way only what separates the two counts, and a little of how far their middles are from one line.
            float apart = dx == 0 ? Apart(from.Position.X, from.End.X, to.Position.X, to.End.X) : Apart(from.Position.Y, from.End.Y, to.Position.Y, to.End.Y);
            float across = apart * 2.5f + .15f * (Mathf.Abs(gap.X * dy) + Mathf.Abs(gap.Y * dx));
            if (along + across >= score) continue;
            (best, score) = (i, along + across);
        }
        // Left and right change such a row instead of leaving it, so from the end of its column up and down lead on into the next one.
        if (best < 0 && dy != 0 && Row!.Turn != null)
        {
            var columns = Enumerable.Range(0, rows.Count).OrderBy(i => (rows[i].Area.Position.X, rows[i].Area.Position.Y)).ToList();
            int next = columns.IndexOf(Cursor) + dy;
            if (next >= 0 && next < columns.Count) best = columns[next];
        }
        if (best < 0) return;
        Sound(false);
        Hover(best);

        static float Apart(float a, float b, float c, float d) => Mathf.Max(0, Mathf.Max(c - b, a - d));
    }

    private void Click(InputEvent e)
    {
        if (Listening || e is not InputEventMouse mouse) return;
        Prompts.Pad = false;
        var button = e as InputEventMouseButton;
        bool pressed = button is { Pressed: true, ButtonIndex: MouseButton.Left or MouseButton.Right };
        if (pressed && mouse.Position.Y > Foot && mouse.Position.X < 230)
        {
            GoBack();
            return;
        }
        int at = Screen.Rows.FindIndex(r => r.Area.HasPoint(mouse.Position));
        if (at < 0) return;
        Hover(at);
        if (!pressed) return;
        var row = Row!;
        Sound(true);
        // A choice turns to the side that was clicked. The right button turns what the left one would choose.
        if (row.Act != null && button!.ButtonIndex == MouseButton.Left) row.Act();
        else row.Turn?.Invoke(row.Act == null && mouse.Position.X < row.Area.GetCenter().X ? -1 : 1);
        Paint.Board.QueueRedraw();
    }

    private void Draw()
    {
        if (Now == Page.None) return;
        if (Screen.Cover > 0 && (Within || Now == Page.Ask)) Paint.Box(0, 0, 1600, 900, new Color(Palette.Ink, Screen.Cover));
        Screen.Behind();
        if (Now is not (Page.Result or Page.Ask)) Header(Now != Page.Home);
        for (int i = 0; i < Screen.Rows.Count; i++) Draw(Screen.Rows[i], i == Cursor);
        Screen.Over();
        if (Now != Page.Result) Footer();
    }

    // The name of the page, and what the player should know. The first page has no name.
    private void Header(bool named)
    {
        if (named)
        {
            Paint.Box(0, 0, 1600, Head, Palette.Ink);
            Paint.Box(64, 26, 7, 34, Palette.Accent);
            Paint.Text(Now switch
            {
                Page.Setup => "KICK OFF",
                Page.Online or Page.Room => "PLAY ONLINE",
                Page.Squad => "SQUADS",
                Page.Keys => "KEYS AND BUTTONS",
                Page.Pause => "PAUSED",
                _ => Now.ToString().ToUpperInvariant()
            }, 86, 60, 46, Palette.Ice, 0, Painter.Bold);
        }
        if (Notice == "" || Now is Page.Online or Page.Room or Page.Keys) return;
        float w = Mathf.Min(Painter.Width(Notice, 26) + 48, 1472);
        Paint.Box(800 - w / 2, Head + 6, w, 46, Palette.Warning, 6);
        Paint.Text(Notice, 800 - w / 2, Head + 38, 26, Palette.Ink, w);
    }

    // What the buttons do here, from left to right.
    private void Footer()
    {
        if (Now != Page.Home) Paint.Box(0, Foot, 1600, 900 - Foot, Palette.Ink);
        var row = Row!;
        float x = Paint.Prompt(Prompts.Menu("B"), Now == Page.Home ? "Quit" : Now == Page.Pause ? "Resume" : "Back", 64, 874, Palette.Ice) + 36;
        if (row.Act != null) x = Paint.Prompt(Prompts.Menu("A"), "Select", x, 874, Palette.Ice) + 36;
        if (row.Turn != null)
        {
            Paint.Arrow(x + 7, 874, -1, 9, Palette.Ice);
            Paint.Arrow(x + 27, 874, 1, 9, Palette.Ice);
            Paint.Text("Change", x + 46, 882, 24, Palette.Ice);
            x += 46 + Painter.Width("Change", 24) + 36;
        }
        if (Now == Page.Home) Paint.Text($"version {version}", 1536, 882, 22, Palette.Muted, -1);
    }

    private void Draw(Row row, bool on)
    {
        var a = row.Area;
        var (x, y, w, h) = (a.Position.X, a.Position.Y, a.Size.X, a.Size.Y);
        if (row.Look == Look.Bare) return;
        // The row under the cursor is white and grows a little beyond its place.
        float grow = on ? 3 * Grown : 0;
        Paint.Box(x - grow, y - grow, w + 2 * grow, h + 2 * grow, on ? Palette.Ice : row.Look == Look.Main ? Palette.Accent : Palette.Tile, 6);
        if (on) Paint.Box(x - grow, y + h * .2f, 5, h * .6f, Palette.Accent);
        float line = y + h / 2 + 10;
        var (ink, quiet) = on ? (Palette.Ink, Palette.Shade) : (Palette.Ice, Palette.Muted);
        switch (row.Look)
        {
            case Look.Main:
                Paint.Text(row.Name.ToUpperInvariant(), x, line + 5, h > 90 ? 50 : 36, Palette.Ink, w, Painter.Bold);
                break;
            case Look.Button:
                Paint.Text(row.Name, x + 22, line, 28, ink);
                Paint.Arrow(x + w - 26, y + h / 2, 1, 8, quiet);
                break;
            case Look.Tile:
                Paint.Text(row.Name, x, y + 38, 23, quiet, w);
                Paint.Text(row.Value!(), x, y + 80, 36, ink, w, Painter.Bold);
                for (int way = -1; on && way < 2; way += 2) Paint.Arrow(x + w / 2 + way * (w / 2 - 20), y + 68, way, 10, ink);
                break;
            default:
                Paint.Text(row.Name, x + 22, line, 27, quiet);
                Value(row, x + w - 22, y + h / 2, on, ink);
                break;
        }
    }

    // The value at the end of a line, between arrows where the cursor is, and for a level how far it is up.
    private void Value(Row row, float right, float middle, bool on, Color ink)
    {
        string text = row.Value!();
        bool turns = on && row.Turn != null;
        if (turns) Paint.Arrow(right - 6, middle, 1, 9, ink);
        right -= 24;
        Paint.Text(text, right, middle + 10, 28, ink, -1, Painter.Bold);
        if (row.Share is Func<float> share)
        {
            right -= 80;
            Paint.Box(right - 200, middle - 3, 200, 6, on ? new Color("c5cedd") : Palette.Track);
            Paint.Box(right - 200, middle - 3, 200 * share(), 6, on ? Palette.Shade : Palette.Accent);
            right -= 200;
        }
        else right -= Painter.Width(text, 28, Painter.Bold);
        if (turns) Paint.Arrow(right - 18, middle, -1, 9, ink);
    }
}
