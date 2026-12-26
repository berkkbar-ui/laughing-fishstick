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

    // Where the names of the buttons begin.
    private const float Foot = 846;

    public readonly Painter Paint;
    public readonly Fixture Fixture;
    public readonly Settings Settings;
    public readonly Online Online;
    private readonly Dictionary<Page, Screen> screens;
    private readonly Stack<Page> back = new();
    private static readonly string version = ProjectSettings.GetSetting("application/config/version").AsString();

    // What the game does when a row asks for it.
    public Action Start = () => { }, Resume = () => { }, Quit = () => { }, Close = () => { }, Changed = () => { }, Applied = () => { };
    // A sound for the cursor that moves (false) and for something chosen (true).
    public Action<bool> Sound = _ => { };
    // An order for a side of the match behind the pages, which it obeys once it goes on, and whether it has obeyed all of them.
    public Action<int, Command> Orders = (_, _) => { };
    public Func<int, bool> Quiet = _ => true;
    // What is being played, for the pages over a match.
    public Fixture? Playing { get; private set; }
    public Match? Match { get; private set; }

    public Page Now { get; private set; } = Page.None;
    public int Cursor { get; private set; }
    // Something the player should know at once.
    public string Notice { get; private set; } = "";
    // The light behind the row under the cursor, which glides from one to the next, and how far a page has come in, from 0 to 1.
    public Rect2 Light { get; private set; }
    private float open = 1;

    public Menu(CanvasLayer layer, Fixture fixture, Settings settings, Online online)
    {
        (Fixture, Settings, Online) = (fixture, settings, online);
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
    public bool Within => (back.Count == 0 ? Now : back.Last()) is Page.Pause or Page.Result;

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
        Light = Row!.Area;
        open = 0;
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
        Cursor = row;
        Paint.Board.QueueRedraw();
    }

    // Every picture. What happens elsewhere may change the page, and the light glides to the row under the cursor.
    public void Refresh(float dt = 0)
    {
        if (Now == Page.None) return;
        if (Now == Page.Room || back.Contains(Page.Room))
        {
            // Without the friend there is nothing to change and nobody to leave, only the room with its code, or not even that.
            while (Now != Page.Room && Online.Room?.Theirs == null) Show(back.Pop());
            if (!Online.Busy) Open(Page.Online);
        }
        var to = Row!.Area;
        if (Screen.Stale() || Light != to) Paint.Board.QueueRedraw();
        float way = Settings.Tested ? 1 : 1 - Mathf.Exp(-dt * 26);
        Light = new(Light.Position.Lerp(to.Position, way), Light.Size.Lerp(to.Size, way));
        if (Light.Position.DistanceTo(to.Position) + Light.Size.DistanceTo(to.Size) < .5f) Light = to;
        open = Settings.Tested ? 1 : Mathf.Min(open + dt * 6, 1);
        float there = 1 - Mathf.Pow(1 - open, 3);
        Paint.Board.Modulate = new(1, 1, 1, there);
        Paint.Board.Position = new(0, 14 * (1 - there));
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
        if (pressed && mouse.Position.Y > Foot && mouse.Position.X < 200)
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
        // What is chosen has the colour of the club that plays here.
        Paint.Follow(Within ? Playing!.Club(Playing.Seat) : Fixture.Club(0));
        if (Screen.Cover > 0) Paint.Box(-400, -200, 2400, 1300, new(Screen.Dark ? Palette.Ink : Palette.Ground, Screen.Cover));
        Screen.Behind();
        if (Now is not (Page.Home or Page.Pause or Page.Result or Page.Ask)) Heading();
        if (Notice != "" && Now is not (Page.Online or Page.Room or Page.Keys)) Tell();
        if (Now != Page.Result) Footer();
        foreach (var row in Screen.Rows) Base(row);
        var at = Light;
        if (Row!.Look == Look.Entry) Paint.Box(-400, at.Position.Y, at.End.X + 400, at.Size.Y, Paint.Lead);
        else if (Row.Look != Look.Bare) Paint.Box(at.Position.X, at.Position.Y, at.Size.X, at.Size.Y, Paint.Lead);
        for (int i = 0; i < Screen.Rows.Count; i++) Draw(Screen.Rows[i], i == Cursor);
        Screen.Over();
    }

    // The name of the page. Over the pitch it stands on a sheet of its own.
    private void Heading()
    {
        string name = Now switch
        {
            Page.Setup => "Match",
            Page.Online or Page.Room => "Play online",
            Page.Squad => "Team",
            Page.Keys => "Controls",
            _ => Now.ToString()
        };
        if (Screen.Cover == 0) Paint.Sheet(64, 34, Painter.Width(name, 38, Painter.Title) + 44, 62);
        Paint.Text(name, Screen.Cover == 0 ? 86 : 64, 79, 38, Palette.Ink, 0, Painter.Title);
    }

    // What the player should know, at the upper right.
    private void Tell()
    {
        float w = Painter.Width(Notice, 19) + 74, x = 1536 - w;
        Paint.Box(x, 40, w, 50, Palette.Amber);
        Paint.Icon(Icon.Warning, x + 30, 65, 26, Palette.Ink);
        Paint.Text(Notice, x + 54, 72, 19, Palette.Ink);
    }

    // What the buttons do here, from left to right.
    private void Footer()
    {
        bool panel = Now is Page.Home or Page.Pause;
        var ink = Now == Page.Ask ? Palette.Paper : Palette.Ink;
        if (Now is Page.Setup or Page.Room) Paint.Box(-400, Foot, 2400, 300, Palette.Paper);
        var row = Row!;
        const float y = 874;
        float x = Paint.Prompt(Prompts.Menu("B"), Now == Page.Home ? "Quit" : Now == Page.Pause ? "Resume" : "Back", 64, y, ink) + 30;
        if (row.Act != null) x = Paint.Prompt(Prompts.Menu("A"), "Select", x, y, ink) + 30;
        if (row.Turn != null)
        {
            Paint.Arrow(x + 7, y - 1, -1, 8, ink);
            Paint.Arrow(x + 25, y - 1, 1, 8, ink);
            Paint.Text("Change", x + 40, y + 6, 17, ink);
            x += 40 + Painter.Width("Change", 17) + 30;
        }
        foreach (var (button, what) in Screen.More) x = Paint.Prompt(Prompts.Menu(button), what, x, y, ink) + 30;
        if (Now == Page.Home) Paint.Text(version, HomeScreen.Panel - 24, y + 6, 16, Palette.Quiet, -1, Painter.Plain);
    }

    // What lies under a row where the cursor is not.
    private void Base(Row row)
    {
        var a = row.Area;
        if (row.Look == Look.Main) Paint.Box(a.Position.X, a.Position.Y, a.Size.X, a.Size.Y, Palette.Ink);
        else if (row.Look == Look.Flat) Paint.Box(a.Position.X, a.Position.Y, a.Size.X, a.Size.Y, Palette.Ground);
        else if (row.Look is Look.Bare or Look.Entry) return;
        else if (Screen.Cover == 1) Paint.Box(a.Position.X, a.Position.Y, a.Size.X, a.Size.Y, Palette.Paper);
        else Paint.Sheet(a.Position.X, a.Position.Y, a.Size.X, a.Size.Y);
    }

    private void Draw(Row row, bool on)
    {
        var a = row.Area;
        var (x, y, w, h) = (a.Position.X, a.Position.Y, a.Size.X, a.Size.Y);
        float middle = y + h / 2;
        var (ink, quiet) = on ? (Paint.OnLead, Paint.OnLead) : row.Look == Look.Main ? (Palette.Paper, Palette.Paper) : (Palette.Ink, Palette.Quiet);
        switch (row.Look)
        {
            case Look.Bare:
                break;
            case Look.Entry:
                bool two = row.Help != "";
                Paint.Text(row.Name, x, two ? middle + 5 : middle + 11, 32, ink, 0, Painter.Title);
                if (two) Paint.Text(row.Help, x + 1, middle + 30, 17, quiet, 0, Painter.Plain);
                if (on) Paint.Arrow(x + w - 34, middle, 1, 11, ink);
                break;
            case Look.Main:
                int size = h > 90 ? 40 : 28;
                Paint.Text(row.Name, x, middle + size * .36f, size, ink, w, Painter.Title);
                break;
            case Look.Button:
                Paint.Text(row.Name, x + 20, middle + 7, 20, ink);
                Paint.Arrow(x + w - 24, middle, 1, 7, quiet);
                break;
            case Look.Flat when row.Value == null:
                Paint.Text(row.Name, x + 18, middle + 7, 20, ink);
                Paint.Arrow(x + w - 24, middle, 1, 7, quiet);
                break;
            case Look.Tile:
                Paint.Text(row.Name, x + 20, y + 34, 17, quiet, 0, Painter.Plain);
                Paint.Text(row.Value!(), x + 20, y + h - 24, 32, ink, 0, Painter.Title);
                for (int way = -1; on && way < 2; way += 2) Paint.Arrow(x + w - (way < 0 ? 50 : 26), y + 28, way, 8, ink);
                break;
            default:
                Paint.Text(row.Name, x + 20, middle + 7, 18, quiet, 0, Painter.Plain);
                Value(row, x + w - 20, middle, on, ink);
                break;
        }
    }

    // The value at the end of a line, between arrows where the cursor is, and for a level how far it is up.
    private void Value(Row row, float right, float middle, bool on, Color ink)
    {
        string text = row.Value!();
        bool turns = on && row.Turn != null;
        if (turns) Paint.Arrow(right - 5, middle, 1, 8, ink);
        right -= 22;
        Paint.Text(text, right, middle + 7, 19, ink, -1);
        if (row.Share is Func<float> share)
        {
            Paint.Bar(right - 272, middle - 3, 200, 6, share(), on ? ink : Palette.Ink, on ? new(ink, .3f) : null);
            right -= 289;
        }
        else right -= Painter.Width(text, 19) + 17;
        if (turns) Paint.Arrow(right, middle, -1, 8, ink);
    }
}
