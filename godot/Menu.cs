using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using System.Linq;

// All menus: a list of rows per page, each with a value to change or an action to run. Drawn by hand over the 3D picture.
internal sealed class Menu
{
    public enum Page { None, Setup, Online, Squad, Settings, Keys, Credits, Pause, Result }

    private sealed record Row(Rect2 Area, string Name, Func<string>? Value, Action<int> Act, bool Main = false, Action<int>? Turn = null);

    private readonly Painter paint;
    private readonly Fixture fixture;
    private readonly Settings settings;
    private readonly Online online;
    private readonly List<Row> rows = [];
    private readonly Stack<Page> back = new();
    // Whose keys or squad is on the page.
    private int side;
    // The player waiting to change places with another, or -1.
    private int moving = -1;
    private Func<string> score = () => "";
    // The goals by which the person at this machine has won, for the page after a match.
    private int margin;

    public Page Now { get; private set; } = Page.None;
    public int Cursor { get; private set; }
    // The row of the first button on the page of keys.
    private int keys;
    // The key row waiting for a key, and why the last one was refused.
    public bool Listening { get; private set; }
    public string Notice { get; private set; } = "";
    // What the game does when a row asks for it.
    public Action Start = () => { }, Resume = () => { }, Quit = () => { }, Close = () => { }, Changed = () => { }, Applied = () => { };

    public Menu(CanvasLayer layer, Fixture fixture, Settings settings, Online online)
    {
        (this.fixture, this.settings, this.online) = (fixture, settings, online);
        paint = new Painter(layer, Draw);
        paint.Board.MouseFilter = Control.MouseFilterEnum.Stop;
        paint.Board.GuiInput += Click;
    }

    public string RowName => rows[Cursor].Name;

    // After a match, with a level that fits better if it was one-sided.
    public void Finish(int margin)
    {
        this.margin = margin;
        Open(Page.Result);
    }

    // notice: something the player should know at once.
    public void Open(Page page, Func<string>? result = null, string notice = "")
    {
        back.Clear();
        if (result != null) score = result;
        Show(page);
        Notice = notice;
    }

    private void Show(Page page)
    {
        Now = page;
        Listening = false;
        Notice = "";
        Typing = false;
        moving = -1;
        if (page == Page.Keys) side = 0;
        Build();
        Cursor = page == Page.Setup ? rows.Count - 1 : page == Page.Online ? FirstOnline : 0;
        paint.Board.Visible = page != Page.None;
        paint.Board.QueueRedraw();
    }

    private void Build()
    {
        rows.Clear();
        switch (Now)
        {
            case Page.Setup:
                for (int t = 0; t < 2; t++)
                {
                    int team = t;
                    float x = t == 0 ? 70 : 1130;
                    Add(x, 470, 400, 56, t == 0 ? "Home club" : "Away club", () => fixture.Club(team).Name, d => { ChangeClub(team, d); Changed(); });
                    Add(x, 534, 400, 56, t == 0 ? "Home formation" : "Away formation", () => Fixture.Shapes[(int)fixture.Teams[team].Shape],
                        d => { fixture.Teams[team] = Lineup.Of(fixture.Teams[team].Club, (Shape)Turn((int)fixture.Teams[team].Shape, d, Fixture.Shapes.Length)); Changed(); });
                    Add(x, 598, 400, 56, t == 0 ? "Home squad" : "Away squad", null, _ => { side = team; Enter(Page.Squad); });
                }
                Add(70, 698, 400, 56, "Opponent", () => fixture.TwoPlayers ? "Player 2" : "Computer", _ => { fixture.TwoPlayers = !fixture.TwoPlayers; Changed(); });
                Add(70, 762, 400, 56, "Difficulty", () => Fixture.Levels[fixture.Level], d => { fixture.Level = Turn(fixture.Level, d, Fixture.Levels.Length); Changed(); });
                Add(1130, 698, 400, 56, "Half length", () => $"{Fixture.HalfMinutes[fixture.Half]} min", d => { fixture.Half = Turn(fixture.Half, d, Fixture.HalfMinutes.Length); Changed(); });
                Add(1130, 762, 400, 56, "Kick-off time", () => Stadium.HourNames[fixture.Hour], d => { fixture.Hour = Turn(fixture.Hour, d, Stadium.HourNames.Length); Changed(); });
                Add(620, 796, 175, 46, "Settings", null, _ => Enter(Page.Settings));
                Add(805, 796, 175, 46, "Quit", null, _ => Close());
                Add(620, 740, 360, 46, "Play online", null, _ => Enter(Page.Online));
                Add(620, 656, 360, 72, "Kick off", null, _ => Start(), true);
                break;
            case Page.Online when online.Busy:
                if (online.Waiting) Add(845, 520, 400, 56, "Copy the code", null, _ => { DisplayServer.ClipboardSet(online.Code); Notice = "Copied"; });
                Add(845, 590, 400, 56, "Cancel", null, _ => online.Leave());
                break;
            case Page.Online:
                Add(70, 470, 400, 56, "Your club", () => Club.All[fixture.Teams[0].Club].Name, d => { ChangeClub(0, d); Changed(); });
                Add(70, 534, 400, 56, "Formation", () => Fixture.Shapes[(int)fixture.Teams[0].Shape],
                    d => { fixture.Teams[0] = Lineup.Of(fixture.Teams[0].Club, (Shape)Turn((int)fixture.Teams[0].Shape, d, Fixture.Shapes.Length)); Changed(); });
                Add(70, 598, 400, 56, "Squad", null, _ => { side = 0; Enter(Page.Squad); });
                Add(1090, 318, 400, 56, "Half length", () => $"{Fixture.HalfMinutes[fixture.Half]} min", d => { fixture.Half = Turn(fixture.Half, d, Fixture.HalfMinutes.Length); Changed(); });
                Add(600, 312, 440, 68, "Open a match", null, _ => online.Open(), true);
                Add(600, 556, 440, 74, "", null, _ => { Typing = true; place = Math.Max(code.IndexOf(' '), 0); });
                Add(1090, 562, 400, 62, "Join", null, _ => { if (Complete) online.Join(code); else Notice = $"A code has {Online.Length} letters and figures"; }, true);
                Add(70, 762, 400, 56, "Back", null, _ => Leave());
                break;
            case Page.Squad:
                for (int i = 0; i < 11; i++)
                {
                    int place = i;
                    Add(70, 150 + i * 53, 560, 48, "", null, _ => Pick(place), turn: d => Reassign(place, d));
                }
                Add(70, 760, 560, 56, "Back", null, _ => Leave(), true);
                break;
            case Page.Settings:
                Add(70, 190, 700, 50, "Picture quality", () => Settings.Qualities[settings.Quality], d => Set(() => settings.Quality = Turn(settings.Quality, d, 3)));
                Add(70, 246, 700, 50, "Full screen", () => OnOff(settings.Full), _ => Set(() => settings.Full = !settings.Full));
                Add(70, 302, 700, 50, "Vertical sync", () => OnOff(settings.Sync), _ => Set(() => settings.Sync = !settings.Sync));
                Add(70, 358, 700, 50, "Show frame rate", () => OnOff(settings.Meter), _ => Set(() => settings.Meter = !settings.Meter));
                Add(70, 470, 700, 50, "Camera", () => BroadcastCamera.Names[settings.Camera], d => Set(() => settings.Camera = Turn(settings.Camera, d, BroadcastCamera.Names.Length)));
                Add(70, 526, 700, 50, "Camera height", () => settings.Height.ToString(), d => Set(() => settings.Height = Math.Clamp(settings.Height + d, 0, 10)));
                Add(70, 582, 700, 50, "Camera zoom", () => settings.Zoom.ToString(), d => Set(() => settings.Zoom = Math.Clamp(settings.Zoom + d, 0, 10)));
                Add(70, 638, 700, 50, "Camera shake", () => OnOff(settings.Shake), _ => Set(() => settings.Shake = !settings.Shake));
                Add(830, 190, 700, 50, "Commentary", () => Percent(settings.Commentary), d => Set(() => settings.Commentary = Step(settings.Commentary, d)));
                Add(830, 246, 700, 50, "Crowd", () => Percent(settings.Crowd), d => Set(() => settings.Crowd = Step(settings.Crowd, d)));
                Add(830, 302, 700, 50, "Effects", () => Percent(settings.Effects), d => Set(() => settings.Effects = Step(settings.Effects, d)));
                Add(830, 358, 700, 50, "Whistle", () => Percent(settings.Whistle), d => Set(() => settings.Whistle = Step(settings.Whistle, d)));
                Add(830, 470, 700, 50, "Passing help", () => Settings.Assists[settings.Assist], d => Set(() => settings.Assist = Turn(settings.Assist, d, 3)));
                Add(830, 526, 700, 50, "Keys and buttons", null, _ => Enter(Page.Keys));
                Add(830, 582, 700, 50, "Credits and licences", null, _ => Enter(Page.Credits));
                Add(830, 638, 700, 50, "Show the log file", null, _ => OS.ShellOpen(ProjectSettings.GlobalizePath("user://logs")));
                Add(70, 760, 480, 56, "Back", null, _ => Leave(), true);
                break;
            case Page.Keys:
                Add(70, 160, 1460, 50, "Keys of", () => $"Player {side + 1}", _ => side = 1 - side);
                keys = rows.Count;
                for (int i = 0; i < Settings.ButtonNames.Length; i++)
                {
                    int button = i;
                    Add(70 + i / 10 * 735, 222 + i % 10 * 48, 725, 43, Settings.ButtonNames[i], () => Listening && Cursor == keys + button ? "press a key" : KeyName(settings.Side(side).Bindings[button]),
                        _ => { Listening = true; Notice = ""; });
                }
                Add(70, 790, 360, 56, "Back", null, _ => Leave(), true);
                break;
            case Page.Credits:
                Add(70, 800, 360, 56, "Back", null, _ => Leave(), true);
                break;
            case Page.Pause:
                Add(560, 430, 480, 64, "Resume", null, _ => Resume(), true);
                Add(560, 504, 480, 56, "Settings", null, _ => Enter(Page.Settings));
                Add(560, 570, 480, 56, "Leave match", null, _ => Quit());
                break;
            case Page.Result:
                int? fit = online.Line == null ? fixture.Fitting(margin) : null;
                float left = fit == null ? 430 : 240;
                Add(left, 764, 360, 64, online.Line == null ? "Rematch" : "Play again", null, _ => Start(), true);
                if (fit is int level) Add(620, 764, 360, 64, "Rematch, " + Fixture.Levels[level], null, _ =>
                {
                    fixture.Level = level;
                    Changed();
                    Start();
                });
                Add(1170 - (left - 430) - 360, 764, 360, 64, "Main menu", null, _ => Quit());
                break;
        }

        void Add(float x, float y, float w, float h, string name, Func<string>? value, Action<int> act, bool main = false, Action<int>? turn = null) =>
            rows.Add(new(new(x, y, w, h), name, value, act, main, turn));
    }

    // The code of a match to join, letter by letter, and the letter that is being typed.
    private string code = new(' ', Online.Length);
    private int place;
    public bool Typing { get; private set; }
    private bool Complete => !code.Contains(' ');
    // "Open a match", or the one thing to do while waiting.
    private int FirstOnline => online.Busy ? 0 : 4;
    private (bool, bool, string) shown;

    // Follow what happens online while its page is open.
    public void Refresh()
    {
        if (Now != Page.Online || shown == (online.Busy, online.Waiting, online.Status)) return;
        bool turned = shown.Item1 != online.Busy || shown.Item2 != online.Waiting;
        shown = (online.Busy, online.Waiting, online.Status);
        Notice = "";
        if (turned)
        {
            Typing = false;
            Build();
            Cursor = FirstOnline;
        }
        paint.Board.QueueRedraw();
    }

    // A code from the clipboard. Returns whether there was one.
    public bool Paste(string text)
    {
        text = text.Trim().ToUpperInvariant();
        if (Now != Page.Online || online.Busy || text.Length != Online.Length || !text.All(Online.Letters.Contains)) return false;
        code = text;
        Finish();
        return true;
    }

    private void Finish()
    {
        Typing = false;
        Notice = "";
        Cursor = rows.FindIndex(r => r.Name == "Join");
        paint.Board.QueueRedraw();
    }

    private void Type(Key key, JoyButton pad)
    {
        void Put(char c) => code = code[..place] + c + code[(place + 1)..];
        char typed = key is >= Key.Kp0 and <= Key.Kp9 ? (char)('0' + (key - Key.Kp0)) : key is >= Key.Key0 and <= Key.Z ? (char)key : ' ';
        int by = key == Key.Up || pad == JoyButton.DpadUp ? 1 : key == Key.Down || pad == JoyButton.DpadDown ? -1 : 0;
        if (Online.Letters.Contains(typed))
        {
            Put(typed);
            if (place == Online.Length - 1 && Complete) Finish(); else place = Math.Min(place + 1, Online.Length - 1);
        }
        else if (by != 0) Put(Online.Letters[code[place] == ' ' ? 0 : Turn(Online.Letters.IndexOf(code[place]), by, Online.Letters.Length)]);
        else if (key == Key.Left || pad == JoyButton.DpadLeft) place = Math.Max(place - 1, 0);
        else if (key == Key.Right || pad == JoyButton.DpadRight) place = Math.Min(place + 1, Online.Length - 1);
        else if (key == Key.Backspace)
        {
            if (code[place] == ' ') place = Math.Max(place - 1, 0);
            Put(' ');
        }
        else if (key == Key.Enter || pad == JoyButton.A) { if (Complete) Finish(); else Typing = false; }
        else if (key == Key.Escape || pad == JoyButton.B) Typing = false;
    }

    private static int Turn(int value, int by, int count) => (value + by + count) % count;
    private static float Step(float value, int by) => Mathf.Clamp(Mathf.Round(value * 10 + by) / 10, 0, 1);
    private static string Percent(float value) => $"{Mathf.RoundToInt(value * 100)} %";
    private static string OnOff(bool value) => value ? "On" : "Off";
    private static string KeyName(Key key) => OS.GetKeycodeString(key).Replace("Kp ", "Num ");

    private void ChangeClub(int team, int by)
    {
        int club = fixture.Teams[team].Club;
        do club = Turn(club, by, Club.All.Length);
        while (club == fixture.Teams[1 - team].Club);
        fixture.Teams[team] = Lineup.Of(club);
    }

    // The first player picked waits for the second, and the two change places. The goalkeeper stays where he is.
    private void Pick(int place)
    {
        if (place == 0 || moving == place) moving = -1;
        else if (moving < 0) moving = place;
        else
        {
            fixture.Teams[side] = fixture.Teams[side].Swap(moving, place);
            moving = -1;
            Changed();
        }
    }

    private void Reassign(int place, int by)
    {
        var team = fixture.Teams[side];
        var roles = Roles.Of(Positions.Line(team.Position(place)));
        fixture.Teams[side] = team.With(place, roles[Turn(roles.IndexOf(team.Roles[place]), by, roles.Length)]);
        Changed();
    }

    // Change a setting, save it if it moved, and put it to work.
    private void Set(Action change)
    {
        var before = settings.All;
        change();
        if (before == settings.All) return;
        settings.Save();
        Applied();
    }

    private void Enter(Page page)
    {
        back.Push(Now);
        Show(page);
    }

    private void Leave()
    {
        if (back.Count > 0) Show(back.Pop());
        else if (Now == Page.Online) Show(Page.Setup);
    }

    // Returns whether the menu used the event.
    public bool Input(Key key, JoyButton pad)
    {
        if (Now == Page.None) return false;
        Refresh();
        paint.Board.QueueRedraw();
        if (Listening)
        {
            if (key == Key.Escape || pad == JoyButton.B) Listening = false;
            else if (key != Key.None) Rebind(key);
            return true;
        }
        if (Typing)
        {
            Type(key, pad);
            return true;
        }
        if (key == Key.Up || pad == JoyButton.DpadUp) Move(0, -1);
        else if (key == Key.Down || pad == JoyButton.DpadDown) Move(0, 1);
        else if (key == Key.Left || pad == JoyButton.DpadLeft) Sideways(-1);
        else if (key == Key.Right || pad == JoyButton.DpadRight) Sideways(1);
        else if (key == Key.Enter || pad == JoyButton.A) rows[Cursor].Act(1);
        else if (key == Key.Escape || pad == JoyButton.B)
        {
            if (moving >= 0) moving = -1;
            else if (Now == Page.Pause) Resume();
            else if (Now == Page.Result) Quit();
            else if (Now == Page.Online && online.Busy) online.Leave();
            else Leave();
        }
        else if (pad == JoyButton.Start)
        {
            if (Now == Page.Pause) Resume();
            else if (Now is Page.Setup or Page.Result) Start();
        }
        else return false;
        return true;
    }

    private void Rebind(Key key)
    {
        string? taken = settings.Bind(side, Cursor - keys, key);
        Notice = taken == null ? "" : $"{KeyName(key)} is used by {taken}";
        if (taken != null) return;
        Listening = false;
        settings.Save();
    }

    // A row with a value turns it. Otherwise the cursor moves across.
    private void Sideways(int by)
    {
        if (rows[Cursor].Turn is Action<int> turn) turn(by);
        else if (rows[Cursor].Value != null && !(Now == Page.Keys && Cursor >= keys)) rows[Cursor].Act(by);
        else Move(by, 0);
    }

    // To the nearest row in that direction.
    private void Move(int dx, int dy)
    {
        var from = rows[Cursor].Area.GetCenter();
        int best = -1;
        float score = float.MaxValue;
        for (int i = 0; i < rows.Count; i++)
        {
            var gap = rows[i].Area.GetCenter() - from;
            float along = gap.X * dx + gap.Y * dy, across = Mathf.Abs(gap.X * dy) + Mathf.Abs(gap.Y * dx);
            if (along < 5 || along + across * 2 >= score) continue;
            (best, score) = (i, along + across * 2);
        }
        if (best >= 0) Cursor = best;
    }

    public void Hover(int row)
    {
        if (Cursor != row) paint.Board.QueueRedraw();
        Cursor = row;
    }

    private void Click(InputEvent e)
    {
        if (Listening || e is not InputEventMouse mouse) return;
        for (int i = 0; i < rows.Count; i++)
        {
            if (!rows[i].Area.HasPoint(mouse.Position)) continue;
            Hover(i);
            if (e is not InputEventMouseButton { Pressed: true } button) return;
            if (button.ButtonIndex == MouseButton.Right && rows[i].Turn is Action<int> turn)
            {
                turn(1);
                paint.Board.QueueRedraw();
                return;
            }
            bool left = button.ButtonIndex == MouseButton.Right || rows[i].Value != null && button.Position.X < rows[i].Area.GetCenter().X;
            if (button.ButtonIndex is MouseButton.Left or MouseButton.Right) rows[i].Act(left ? -1 : 1);
            paint.Board.QueueRedraw();
            return;
        }
    }

    private void Draw()
    {
        switch (Now)
        {
            case Page.Setup:
                paint.Slant(70, 52, 14, 62, Painter.Accent);
                paint.Text("KICK OFF", 104, 108, 76, Painter.Ice, 0, Painter.Bold);
                paint.Text(ProjectSettings.GetSetting("application/config/version").AsString(), 1530, 96, 24, Painter.Muted, -1);
                for (int t = 0; t < 2; t++)
                {
                    float x = t == 0 ? 70 : 1130;
                    var club = fixture.Club(t);
                    paint.Box(x, 170, 400, 494, Painter.Panel, 10);
                    paint.Box(x, 170, 400, 7, club.Shirt, 3);
                    paint.Crest(club, x + 200, 296, 1.75f);
                    paint.Text(club.Name.ToUpperInvariant(), x, 442, 58, Painter.Ice, 400, Painter.Bold);
                    paint.Text($"rated {fixture.Teams[t].Rating}", x, 472, 24, Painter.Accent, 400, Painter.Bold);
                    paint.Text(t == 0 ? "HOME" : "AWAY", x + 18, 206, 22, Painter.Muted);
                    paint.Text(t == 0 ? "PLAYER 1" : fixture.TwoPlayers ? "PLAYER 2" : "COMPUTER", x + 382, 206, 22, Painter.Accent, -1);
                    paint.Box(x, 680, 400, 154, Painter.Panel, 10);
                }
                paint.Box(620, 740, 360, 102, Painter.Panel, 10);
                paint.Text(Notice, 480, 160, 26, Painter.Warning, 640);
                Keys(868);
                break;
            case Page.Online:
                Together();
                Keys(868);
                break;
            case Page.Squad:
                Squad();
                Keys(868);
                break;
            case Page.Settings:
                paint.Box(0, 0, 1600, 900, new Color("070c1ce0"));
                paint.Text("SETTINGS", 70, 112, 60, Painter.Ice, 0, Painter.Bold);
                paint.Text("PICTURE", 70, 176, 26, Painter.Accent, 0, Painter.Bold);
                paint.Text("CAMERA", 70, 456, 26, Painter.Accent, 0, Painter.Bold);
                paint.Text("SOUND", 830, 176, 26, Painter.Accent, 0, Painter.Bold);
                paint.Text("GAME", 830, 456, 26, Painter.Accent, 0, Painter.Bold);
                Keys(868);
                break;
            case Page.Keys:
                paint.Box(0, 0, 1600, 900, new Color("070c1ce0"));
                paint.Text("KEYS AND BUTTONS", 70, 112, 60, Painter.Ice, 0, Painter.Bold);
                paint.Text(Listening ? Notice == "" ? "Press the new key, or Escape to keep the old one" : Notice : "", 70, 740, 27, Notice == "" ? Painter.Muted : Painter.Warning, 1460);
                paint.Text("On a gamepad: A pass, B shoot, X lob or cross, Y through ball, RT sprint, LT shield, LB run or switch,", 470, 802, 23, Painter.Muted);
                paint.Text("RB finesse or second presser, right stick for skill moves. On the D-pad left and right set the mentality,", 470, 830, 23, Painter.Muted);
                paint.Text("up and down the quick tactics.", 470, 858, 23, Painter.Muted);
                break;
            case Page.Credits:
                paint.Box(0, 0, 1600, 900, new Color("070c1cf4"));
                paint.Text("CREDITS", 70, 112, 60, Painter.Ice, 0, Painter.Bold);
                Credits();
                break;
            case Page.Pause:
                paint.Box(0, 0, 1600, 900, new Color("070c1cb0"));
                paint.Text(Notice, 0, 180, 30, Painter.Warning, 1600);
                paint.Box(500, 210, 600, 450, Painter.Panel, 12);
                paint.Text("PAUSED", 500, 282, 44, Painter.Accent, 600, Painter.Bold);
                paint.Crest(fixture.Club(0), 610, 350, .85f);
                paint.Crest(fixture.Club(1), 990, 350, .85f);
                paint.Text(score(), 500, 376, 74, Painter.Ice, 600, Painter.Bold);
                Keys(868);
                break;
        }
        for (int i = 0; i < rows.Count; i++)
        {
            Draw(rows[i], i == Cursor);
            if (Now == Page.Online && rows[i].Name == "") Places(rows[i].Area, i == Cursor);
        }
        if (Now == Page.Squad) for (int i = 0; i < 11; i++) Man(i);
    }

    // CREDITS.txt in two columns: each work with its first line as a heading.
    private static readonly string[][] Works = ReadCredits();

    private static string[][] ReadCredits()
    {
        using var reader = new System.IO.StreamReader(typeof(Menu).Assembly.GetManifestResourceStream("credits")!);
        return [.. reader.ReadToEnd().ReplaceLineEndings("\n").Trim().Split("\n\n").Select(work => work.Split('\n'))];
    }

    private void Credits()
    {
        float x = 70, y = 170;
        foreach (var work in Works)
        {
            if (y + 25 * work.Length > 790) (x, y) = (820, 170);
            for (int i = 0; i < work.Length; i++, y += 25) paint.Text(work[i], x, y, i == 0 ? 27 : 22, i == 0 ? Painter.Ice : Painter.Muted, 0, i == 0 ? Painter.Bold : null);
            y += 16;
        }
    }

    // The page of a match against somebody on another machine.
    private void Together()
    {
        paint.Box(0, 0, 1600, 900, new Color("070c1ce0"));
        paint.Slant(70, 52, 14, 62, Painter.Accent);
        paint.Text("PLAY ONLINE", 104, 108, 76, Painter.Ice, 0, Painter.Bold);
        var club = Club.All[fixture.Teams[0].Club];
        paint.Box(70, 170, 400, 494, Painter.Panel, 10);
        paint.Box(70, 170, 400, 7, club.Shirt, 3);
        paint.Crest(club, 270, 280, 1.5f);
        paint.Text(club.Name.ToUpperInvariant(), 70, 432, 58, Painter.Ice, 400, Painter.Bold);
        paint.Text($"rated {fixture.Teams[0].Rating}", 70, 460, 24, Painter.Accent, 400, Painter.Bold);
        string say = Notice != "" ? Notice : online.Status;
        if (online.Busy)
        {
            paint.Box(560, 170, 970, 494, Painter.Panel, 10);
            if (online.Waiting) paint.Text(string.Join(' ', online.Code.ToCharArray()), 560, 380, 150, Painter.Accent, 970, Painter.Bold);
            paint.Text(say, 560, online.Waiting ? 470 : 380, 34, Painter.Ice, 970);
        }
        else
        {
            paint.Box(560, 170, 970, 236, Painter.Panel, 10);
            paint.Text("OPEN A MATCH", 600, 230, 40, Painter.Ice, 0, Painter.Bold);
            paint.Text("You get a code to pass on. Whoever enters it plays against you, on Windows, Mac or Linux.", 600, 276, 26, Painter.Muted);
            paint.Box(560, 428, 970, 236, Painter.Panel, 10);
            paint.Text("JOIN A MATCH", 600, 488, 40, Painter.Ice, 0, Painter.Bold);
            paint.Text("Enter the code you were given, or paste it with Ctrl+V.", 600, 530, 26, Painter.Muted);
            paint.Text(say, 560, 716, 28, Painter.Warning, 970);
        }
        paint.Text("Online play runs over Epic Online Services. Epic sees your internet address and a made-up number for this device.", 560, 782, 22, Painter.Muted, 970);
        paint.Text("The other player does not see your address.", 560, 810, 22, Painter.Muted, 970);
    }

    // The five places of the code, over its row.
    private void Places(Rect2 area, bool on)
    {
        for (int i = 0; i < Online.Length; i++)
        {
            float x = area.Position.X + 10 + i * 86;
            bool here = Typing && i == place;
            paint.Box(x, area.Position.Y + 8, 76, 58, here ? Painter.Ice : on ? Painter.Ink : Painter.Panel, 6);
            paint.Text(code[i].ToString(), x, area.Position.Y + 55, 48, here ? Painter.Ink : Painter.Ice, 76, Painter.Bold);
            if (code[i] == ' ') paint.Box(x + 22, area.Position.Y + 52, 32, 3, here ? Painter.Ink : Painter.Muted);
        }
    }

    // The team's formation, and everything about the player under the cursor.
    private void Squad()
    {
        var team = fixture.Teams[side];
        var club = fixture.Club(side);
        paint.Box(0, 0, 1600, 900, new Color("070c1ce0"));
        paint.Crest(club, 104, 84, .75f);
        paint.Text($"{club.Name.ToUpperInvariant()} SQUAD", 160, 104, 56, Painter.Ice, 0, Painter.Bold);
        paint.Text($"rated {team.Rating}", 630, 102, 30, Painter.Accent, -1, Painter.Bold);
        paint.Text(moving >= 0 ? $"Choose who changes places with {fixture.Player(side * 11 + moving)}" : "A or Enter changes places, left and right the role", 660, 844, 24, moving >= 0 ? Painter.Accent : Painter.Muted);
        int place = Math.Min(Cursor, 10);
        paint.Formation(club, team, side, 1196, 150, 334, 215, place);
        var man = team.Players[place];
        paint.Box(660, 150, 516, 215, Painter.Panel, 10);
        paint.Text(Painter.Number(man.Number), 680, 212, 52, Painter.Accent, 0, Painter.Bold);
        paint.Text(fixture.Player(side * 11 + place).ToUpperInvariant(), 744, 212, 52, Painter.Ice, 0, Painter.Bold);
        // His overall in each of his positions, and in the place he has now when that is none of them.
        var at = team.Position(place);
        string known = $"{man.Main} {man.Overall()}";
        if (man.Second != man.Main) known += $"     {man.Second} {man.Overall(man.Second)}";
        if (man.Third != man.Main) known += $"     {man.Third} {man.Overall(man.Third)}";
        paint.Text(known, 680, 254, 28, Painter.Ice, 0, Painter.Bold);
        if (!man.Plays(at)) paint.Text($"out of position as {at}: {man.Overall(at)}", 1156, 254, 24, Painter.Warning, -1);
        paint.Text($"{(man.Foot == 0 ? "Left" : "Right")}-footed, other foot {man.Weak} of 5", 680, 294, 24, Painter.Muted);
        string gifts = man.First == Talent.None ? "No special strength" : man.Other == Talent.None ? $"{man.First}: {Meaning(man.First)}" : $"{man.First}: {Meaning(man.First)}.  {man.Other}: {Meaning(man.Other)}";
        paint.Text(gifts, 680, 334, 22, Painter.Ice);
        // The six main stats, each over the ones it is made of.
        int first = man.Keeper ? (int)Main.Diving : 0;
        for (int k = 0; k < 6; k++)
        {
            var main = (Main)(first + k);
            float x = 660 + k % 3 * 294, y = 383 + k / 3 * 216;
            paint.Box(x, y, 282, 204, Painter.Panel, 8);
            paint.Text(main.ToString().ToUpperInvariant(), x + 14, y + 30, 25, Painter.Ice, 0, Painter.Bold);
            paint.Text(Painter.Number(man.Of(main)), x + 268, y + 31, 29, Painter.Accent, -1, Painter.Bold);
            float line = y + 58;
            for (int s = 0; s < Profile.All; s++)
            {
                if (Squads.Mains[(int)main][s] == 0) continue;
                int value = man[(Stat)s];
                paint.Text(Spaced(((Stat)s).ToString()), x + 14, line, 21, Painter.Muted);
                paint.Box(x + 160, line - 9, 70, 5, new Color("26345e"));
                paint.Box(x + 160, line - 9, 70 * value / 99f, 5, value >= 80 ? Painter.Accent : value >= 60 ? Painter.Yellow : Painter.Warning);
                paint.Text(Painter.Number(value), x + 268, line, 22, Painter.Ice, -1, Painter.Bold);
                line += 27;
            }
        }
    }

    // A player's row: his place, number, name, role and what he is worth there.
    private void Man(int place)
    {
        var team = fixture.Teams[side];
        bool on = place == Cursor;
        float y = 150 + place * 53 + 33;
        var ink = on ? Painter.Ink : Painter.Ice;
        if (place == moving) paint.Box(62, y - 33, 5, 48, Painter.Accent);
        paint.Text(team.Position(place).ToString(), 88, y, 24, on ? Painter.Ink : Painter.Muted, 0, Painter.Bold);
        paint.Text(Painter.Number(team.Players[place].Number), 146, y, 26, on ? Painter.Ink : Painter.Accent, 32, Painter.Bold);
        paint.Text(fixture.Player(side * 11 + place), 194, y, 28, ink);
        string role = Spaced(team.Roles[place].ToString());
        paint.Text(on ? $"‹  {role}  ›" : role, 560, y, 24, on ? Painter.Ink : Painter.Muted, -1);
        paint.Text(Painter.Number(team.Overall(place)), 616, y, 30, team.Players[place].Plays(team.Position(place)) ? ink : on ? Painter.Red : Painter.Warning, -1, Painter.Bold);
    }

    // "HugsTheLine" as "Hugs the line".
    private static string Spaced(string name)
    {
        var text = new System.Text.StringBuilder();
        foreach (char c in name)
            if (char.IsUpper(c) && text.Length > 0) text.Append(' ').Append(char.ToLowerInvariant(c));
            else text.Append(c);
        return text.ToString();
    }

    private static string Meaning(Talent talent) => talent switch
    {
        Talent.Curler => "bends his shots",
        Talent.Hammer => "accurate power shots",
        Talent.Switcher => "straight long passes",
        Talent.Server => "exact crosses",
        Talent.Specialist => "free kicks, penalties",
        Talent.Showman => "skill moves",
        Talent.Starter => "quick first steps",
        Talent.Engine => "tires slowly",
        Talent.Sweeper => "long slide tackles",
        Talent.Reader => "cuts out passes",
        Talent.Tower => "wins headers",
        Talent.Oak => "shields the ball",
        Talent.Mindreader => "reads penalties",
        Talent.Cat => "quick to low shots",
        _ => ""
    };

    private void Draw(Row row, bool on)
    {
        var a = row.Area;
        float line = a.Position.Y + a.Size.Y * .5f + 10;
        if (row.Main)
        {
            paint.Slant(a.Position.X, a.Position.Y, a.Size.X, a.Size.Y, on ? Painter.Accent : Painter.Soft);
            paint.Text(row.Name.ToUpperInvariant(), a.Position.X, line + 4, 38, on ? Painter.Ink : Painter.Ice, a.Size.X + 10, Painter.Bold);
            return;
        }
        if (on) paint.Box(a.Position.X, a.Position.Y, a.Size.X, a.Size.Y, Painter.Accent, 6);
        else if (Now != Page.Setup) paint.Box(a.Position.X, a.Position.Y, a.Size.X, a.Size.Y, Painter.Soft, 6);
        paint.Text(row.Name, a.Position.X + 18, line, 27, on ? Painter.Ink : Painter.Muted, row.Value == null ? a.Size.X - 36 : 0);
        if (row.Value == null) return;
        paint.Text(on && !Listening ? "‹  " + row.Value() + "  ›" : row.Value(), a.End.X - 18, line, 28, on ? Painter.Ink : Painter.Ice, -1, Painter.Bold);
    }

    private void Keys(float y)
    {
        paint.Text("Arrows or D-pad to move      Enter or A to choose      Escape or B to go back", 0, y + 12, 22, Painter.Muted, 1600);
    }
}
