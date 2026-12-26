using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using System.Linq;

// The menus: the club at the top, below it the main pages side by side as tabs or the way to the page that is open, the page itself, and at the bottom
// what the buttons do. Pages are in Screens. Here the cursor moves between their rows, and one page leads to another and back.
internal sealed class Menu
{
    public enum Page { None, Home, Setup, Online, Room, Squad, Settings, Keys, Credits, Pause, Result, Ask }

    // Where the names of the buttons begin.
    private const float Foot = 846;
    // The pages that lie side by side, and where their tabs are.
    private static readonly (Page Page, string Name)[] Tabs = [(Page.Home, "HOME"), (Page.Setup, "KICK OFF"), (Page.Online, "ONLINE"), (Page.Squad, "TEAM"), (Page.Settings, "SETTINGS")];
    private const float TabY = 104, TabH = 34;
    private readonly float[] tabs = [.. Tabs.Select(t => Painter.Width(t.Name, 23) + 64)];

    public readonly Painter Paint;
    public readonly Fixture Fixture;
    public readonly Settings Settings;
    public readonly Online Online;
    private readonly Dictionary<Page, Screen> screens;
    private readonly Stack<Page> back = new();
    public static readonly string Version = ProjectSettings.GetSetting("application/config/version").AsString();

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
    private bool Beside => !Online.Busy && back.All(p => p == Page.Home) && Tabs.Any(t => t.Page == Now);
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

    // The next page beside this one, or the one before.
    private void Slide(int by) => Slide(Tabs[(Array.FindIndex(Tabs, t => t.Page == Now) + by + Tabs.Length) % Tabs.Length].Page);
    private void Slide(Page page)
    {
        Sound(true);
        back.Clear();
        if (page != Page.Home) back.Push(Page.Home);
        if (page == Page.Squad) Of<SquadScreen>(page).Side = 0;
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
        if (Beside && (key == Key.Tab || pad is JoyButton.LeftShoulder or JoyButton.RightShoulder)) Slide(pad == JoyButton.LeftShoulder ? -1 : 1);
        else if (key == Key.Up || pad == JoyButton.DpadUp) Move(0, -1);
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
        if (pressed && Now == Page.Home)
        {
            int tab = Array.FindIndex(Heads(), h => h.HasPoint(mouse.Position));
            if (tab >= 0) { Slide(Tabs[tab].Page); return; }
        }
        else if (pressed && Beside && mouse.Position.Y is > TabY and < TabY + TabH)
        {
            float from = 64;
            for (int i = 0; i < Tabs.Length; from += tabs[i++])
                if (mouse.Position.X >= from && mouse.Position.X < from + tabs[i]) { Slide(Tabs[i].Page); return; }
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
        if (Screen.Cover >= 1) Paint.Backdrop();
        else if (Screen.Cover > 0) Paint.Box(-400, -200, 2400, 1300, new(Palette.Night, Screen.Cover));
        Screen.Behind();
        if (!Screen.Whole && Now is not (Page.Result or Page.Ask)) Top();
        if (Notice != "" && Now is not (Page.Online or Page.Room or Page.Keys)) Tell();
        if (!Screen.Whole && Now != Page.Result) Footer();
        for (int i = 0; i < Screen.Rows.Count; i++) Base(Screen.Rows[i], i);
        if (Row!.Look != Look.Bare) Paint.Box(Light.Position.X, Light.Position.Y, Light.Size.X, Light.Size.Y, Row.Look == Look.Main ? Palette.Lime : Palette.Navy);
        for (int i = 0; i < Screen.Rows.Count; i++) Draw(Screen.Rows[i], i == Cursor);
        Screen.Over();
    }

    private void Top()
    {
        if (!Within) Mine();
        float x = 64;
        if (Beside)
        {
            for (int i = 0; i < Tabs.Length; x += tabs[i++])
            {
                bool open = Tabs[i].Page == Now;
                if (open) Paint.Box(x, TabY, tabs[i], TabH, Palette.Paper);
                else if (i < Tabs.Length - 1) Paint.Box(x, TabY, tabs[i], TabH, new(Palette.Ground, .86f));
                else Paint.Plate(x, TabY, tabs[i] + 18, TabH, new(Palette.Ground, .86f), 0, 18);
                if (open) Paint.Box(x, TabY + TabH - 3, tabs[i], 3, Palette.Magenta);
                Paint.Text(Tabs[i].Name, x, TabY + 25, 23, open ? Palette.Ink : Palette.Quiet, tabs[i]);
            }
            x += 34;
            foreach (string part in Prompts.Pad ? (ReadOnlySpan<string>)["LB", "RB"] : ["Tab"]) x += Paint.Cap(part, x, TabY + TabH / 2, Palette.Paper) + 5;
            return;
        }
        // How one has come here.
        Span<Page> way = stackalloc Page[back.Count + 1];
        int steps = 0;
        foreach (var page in back) if (page != Page.Home) way[steps++] = page;
        way[..steps].Reverse();
        way[steps++] = Now;
        float w = 44 + (steps - 1) * 34;
        foreach (var page in way[..steps]) w += Painter.Width(Name(page), 23);
        Paint.Plate(x, TabY, w, TabH, Palette.Paper, 0, -20);
        x += 22;
        for (int i = 0; i < steps; i++)
        {
            Paint.Text(Name(way[i]), x, TabY + 25, 23, i == steps - 1 ? Palette.Ink : Palette.Quiet);
            x += Painter.Width(Name(way[i]), 23) + 34;
            if (i < steps - 1) Paint.Arrow(x - 18, TabY + TabH / 2, 1, 6, Palette.Quiet);
        }
    }

    // The same tabs as the first page has them: plain words, the open one with a bar under it.
    private static readonly string[] words = [.. Tabs.Select(t => t.Name[..1] + t.Name[1..].ToLowerInvariant())];
    private static readonly Rect2[] heads = [.. words.Select((w, i) => new Rect2(64 + words[..i].Sum(b => Painter.Width(b, 25, Painter.Name) + 38), 40, Painter.Width(w, 25, Painter.Name), 48))];
    private static Rect2[] Heads() => heads;
    public void Words()
    {
        for (int i = 0; i < words.Length; i++)
        {
            bool open = Tabs[i].Page == Now;
            Paint.Text(words[i], heads[i].Position.X, 72, 25, open ? Palette.Chalk : Palette.Ash, 0, Painter.Name);
            if (open) Paint.Box(heads[i].Position.X, 84, heads[i].Size.X, 4, Palette.Ember, 2);
        }
        float x = heads[^1].End.X + 34;
        foreach (string part in Prompts.Pad ? (ReadOnlySpan<string>)["LB", "RB"] : ["Tab"]) x += Paint.Key(part, x, 64) + 8;
    }

    private static string Name(Page page) => page switch
    {
        Page.Setup => "KICK OFF",
        Page.Room => "MATCH",
        Page.Squad => "TEAM",
        Page.Keys => "CONTROLS",
        Page.Pause => "PAUSED",
        _ => Painter.Caps(page.ToString())
    };

    // The club of whoever plays here.
    private void Mine()
    {
        var (club, team) = (Club.All[Fixture.Teams[0].Club], Fixture.Teams[0]);
        const float x = 64, y = 28, h = 60;
        string say = $"{Fixture.Shapes[(int)team.Shape]}   Overall {team.Rating}";
        Paint.Box(x, y, h, h, Palette.Slate);
        Paint.Crest(club, x + h / 2, y + h / 2, .42f);
        Paint.Plate(x + h, y, Mathf.Max(Painter.Width(club.Name, 30, Painter.Title), Painter.Width(say, 20)) + 84, h, new(Palette.Paper, .96f), 0, 44);
        Paint.Text(club.Name, x + h + 16, y + 29, 30, Palette.Ink, 0, Painter.Title);
        Paint.Text(say, x + h + 16, y + 51, 20, Palette.Quiet);
    }

    // What the player should know, at the upper right.
    private void Tell()
    {
        float w = Painter.Width(Notice, 23) + 96, x = 1536 - w;
        Paint.Plate(x, 34, w, 48, Palette.Amber, 20, 0);
        Paint.Icon(Icon.Warning, x + 44, 58, 26, Palette.Ink);
        Paint.Text(Notice, x + 70, 66, 23, Palette.Ink);
    }

    // What the buttons do here, from left to right.
    private void Footer()
    {
        var row = Row!;
        const float y = 872;
        float x = Paint.Prompt(Prompts.Menu("B"), Now == Page.Home ? "Quit" : Now == Page.Pause ? "Resume" : "Back", 64, y) + 30;
        if (row.Act != null) x = Paint.Prompt(Prompts.Menu("A"), "Select", x, y) + 30;
        if (row.Turn != null)
        {
            Paint.Arrow(x + 7, y - 1, -1, 9, Palette.Paper);
            Paint.Arrow(x + 27, y - 1, 1, 9, Palette.Paper);
            Paint.Over("Change", x + 42, y + 7, 21, Palette.Paper);
            x += 42 + Painter.Width("Change", 21) + 30;
        }
        foreach (var (button, what) in Screen.More) x = Paint.Prompt(Prompts.Menu(button), what, x, y) + 30;
    }

    // What lies under a row where the cursor is not.
    private void Base(Row row, int number)
    {
        var a = row.Area;
        if (row.Look != Look.Bare) Paint.Strip(a.Position.X, a.Position.Y, a.Size.X, a.Size.Y, row.Look is Look.Line or Look.Button ? number : 0);
    }

    private void Draw(Row row, bool on)
    {
        var a = row.Area;
        var (x, y, w, h) = (a.Position.X, a.Position.Y, a.Size.X, a.Size.Y);
        float middle = y + h / 2;
        var (ink, quiet) = on ? (Palette.Lime, Palette.Pale) : (Palette.Ink, Palette.Quiet);
        int size = h >= 60 ? 29 : 24;
        switch (row.Look)
        {
            case Look.Bare:
                break;
            case Look.Main:
                size = h > 90 ? 50 : 34;
                Paint.Text(Painter.Caps(row.Name), x, middle + size * .35f, size, Palette.Ink, w, Painter.Title);
                break;
            case Look.Button:
                Paint.Text(row.Name, x + 18, middle + size * .35f, size, ink);
                Paint.Arrow(x + w - 22, middle, 1, 7, quiet);
                break;
            case Look.Tile:
                Paint.Text(row.Name, x + 18, y + 34, 21, quiet);
                Paint.Fit(row.Value!(), x + 18, y + h - 22, 38, ink, w - 30, Painter.Title);
                for (int way = -1; on && way < 2; way += 2) Paint.Arrow(x + w - (way < 0 ? 48 : 24), y + 27, way, 9, Palette.Lime);
                break;
            default:
                Paint.Text(row.Name, x + 18, middle + size * .35f, size, on ? ink : quiet);
                Value(row, x + w - 16, middle, size, on);
                break;
        }
    }

    // The value at the end of a line, between arrows where the cursor is, and for a level how far it is up.
    private void Value(Row row, float right, float middle, int size, bool on)
    {
        string text = row.Value!();
        bool turns = on && row.Turn != null;
        var ink = on ? Palette.Paper : Palette.Ink;
        if (turns) Paint.Arrow(right - 5, middle, 1, 9, Palette.Lime);
        right -= 22;
        Paint.Text(text, right, middle + size * .35f, size, ink, -1);
        if (row.Share is Func<float> share)
        {
            Paint.Bar(right - 262, middle - 4, 200, 8, share(), Palette.Blue, on ? Palette.Rail : null);
            right -= 279;
        }
        else right -= Painter.Width(text, size) + 17;
        if (turns) Paint.Arrow(right, middle, -1, 9, Palette.Lime);
    }
}
