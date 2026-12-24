using Godot;
using System;
using System.Collections.Generic;

// All menus: a list of rows per page, each with a value to change or an action to run. Drawn by hand over the 3D picture.
internal sealed class Menu
{
    public enum Page { None, Setup, Settings, Pause, Result }

    private sealed record Row(Rect2 Area, string Name, Func<string>? Value, Action<int> Act, bool Main = false);

    private readonly Painter paint;
    private readonly Fixture fixture;
    private readonly Settings settings;
    private readonly List<Row> rows = [];
    private readonly Stack<Page> back = new();
    private int side;
    private Func<string> score = () => "";

    public Page Now { get; private set; } = Page.None;
    public int Cursor { get; private set; }
    // The row of the first button on the settings page.
    private int keys;
    // The key row waiting for a key, and why the last one was refused.
    public bool Listening { get; private set; }
    public string Notice { get; private set; } = "";
    // What the game does when a row asks for it.
    public Action Start = () => { }, Resume = () => { }, Quit = () => { }, Changed = () => { }, Applied = () => { };

    public Menu(CanvasLayer layer, Fixture fixture, Settings settings)
    {
        (this.fixture, this.settings) = (fixture, settings);
        paint = new Painter(layer, Draw);
        paint.Board.MouseFilter = Control.MouseFilterEnum.Stop;
        paint.Board.GuiInput += Click;
    }

    public string RowName => rows[Cursor].Name;

    public void Open(Page page, Func<string>? result = null)
    {
        back.Clear();
        if (result != null) score = result;
        Show(page);
    }

    public void Close() => Open(Page.None);

    private void Show(Page page)
    {
        Now = page;
        Listening = false;
        Notice = "";
        Build();
        Cursor = page == Page.Setup ? rows.Count - 1 : 0;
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
                    Add(x, 534, 400, 56, t == 0 ? "Home formation" : "Away formation", () => Fixture.Shapes[fixture.Shape[team]],
                        d => { fixture.Shape[team] = Turn(fixture.Shape[team], d, Fixture.Shapes.Length); Changed(); });
                }
                Add(70, 640, 400, 56, "Opponent", () => fixture.TwoPlayers ? "Player 2" : "Computer", _ => { fixture.TwoPlayers = !fixture.TwoPlayers; Changed(); });
                Add(70, 704, 400, 56, "Difficulty", () => Fixture.Levels[fixture.Level], d => { fixture.Level = Turn(fixture.Level, d, Fixture.Levels.Length); Changed(); });
                Add(1130, 640, 400, 56, "Half length", () => $"{Fixture.HalfMinutes[fixture.Half]} min", d => { fixture.Half = Turn(fixture.Half, d, Fixture.HalfMinutes.Length); Changed(); });
                Add(1130, 704, 400, 56, "Kick-off time", () => Stadium.HourNames[fixture.Hour], d => { fixture.Hour = Turn(fixture.Hour, d, Stadium.HourNames.Length); Changed(); });
                Add(620, 792, 360, 50, "Settings", null, _ => Enter(Page.Settings));
                Add(620, 706, 360, 72, "Kick off", null, _ => Start(), true);
                break;
            case Page.Settings:
                Add(70, 160, 480, 50, "Picture quality", () => Settings.Qualities[settings.Quality], d => Set(() => settings.Quality = Turn(settings.Quality, d, 3)));
                Add(70, 218, 480, 50, "Vertical sync", () => OnOff(settings.Sync), _ => Set(() => settings.Sync = !settings.Sync));
                Add(70, 276, 480, 50, "Show frame rate", () => OnOff(settings.Meter), _ => Set(() => settings.Meter = !settings.Meter));
                Add(70, 334, 480, 50, "Passing help", () => Settings.Assists[settings.Assist], d => Set(() => settings.Assist = Turn(settings.Assist, d, 3)));
                Add(70, 392, 480, 50, "Crowd", () => Percent(settings.Crowd), d => Set(() => settings.Crowd = Step(settings.Crowd, d)));
                Add(70, 450, 480, 50, "Effects", () => Percent(settings.Effects), d => Set(() => settings.Effects = Step(settings.Effects, d)));
                Add(70, 508, 480, 50, "Whistle", () => Percent(settings.Whistle), d => Set(() => settings.Whistle = Step(settings.Whistle, d)));
                Add(620, 160, 910, 50, "Keys of", () => $"Player {side + 1}", _ => side = 1 - side);
                keys = rows.Count;
                for (int i = 0; i < Settings.ButtonNames.Length; i++)
                {
                    int button = i;
                    Add(620 + i / 10 * 460, 218 + i % 10 * 51, 450, 46, Settings.ButtonNames[i], () => Listening && Cursor == keys + button ? "press a key" : KeyName(settings.Side(side).Bindings[button]),
                        _ => { Listening = true; Notice = ""; });
                }
                Add(70, 700, 480, 56, "Back", null, _ => Leave(), true);
                break;
            case Page.Pause:
                Add(560, 430, 480, 64, "Resume", null, _ => Resume(), true);
                Add(560, 504, 480, 56, "Settings", null, _ => Enter(Page.Settings));
                Add(560, 570, 480, 56, "Leave match", null, _ => Quit());
                break;
            case Page.Result:
                Add(430, 764, 360, 64, "Rematch", null, _ => Start(), true);
                Add(810, 764, 360, 64, "Main menu", null, _ => Quit());
                break;
        }

        void Add(float x, float y, float w, float h, string name, Func<string>? value, Action<int> act, bool main = false) =>
            rows.Add(new(new(x, y, w, h), name, value, act, main));
    }

    private static int Turn(int value, int by, int count) => (value + by + count) % count;
    private static float Step(float value, int by) => Mathf.Clamp(Mathf.Round(value * 10 + by) / 10, 0, 1);
    private static string Percent(float value) => $"{Mathf.RoundToInt(value * 100)} %";
    private static string OnOff(bool value) => value ? "On" : "Off";
    private static string KeyName(Key key) => OS.GetKeycodeString(key).Replace("Kp ", "Num ");

    private void ChangeClub(int team, int by)
    {
        do fixture.Clubs[team] = Turn(fixture.Clubs[team], by, Club.All.Length);
        while (fixture.Clubs[team] == fixture.Clubs[1 - team]);
    }

    // Change a setting, save it if it moved, and put it to work.
    private void Set(Action change)
    {
        var before = (settings.Quality, settings.Sync, settings.Meter, settings.Assist, settings.Crowd, settings.Effects, settings.Whistle);
        change();
        if (before == (settings.Quality, settings.Sync, settings.Meter, settings.Assist, settings.Crowd, settings.Effects, settings.Whistle)) return;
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
    }

    // Returns whether the menu used the event.
    public bool Input(Key key, JoyButton pad)
    {
        if (Now == Page.None) return false;
        paint.Board.QueueRedraw();
        if (Listening)
        {
            if (key == Key.Escape || pad == JoyButton.B) Listening = false;
            else if (key != Key.None) Rebind(key);
            return true;
        }
        if (key == Key.Up || pad == JoyButton.DpadUp) Move(0, -1);
        else if (key == Key.Down || pad == JoyButton.DpadDown) Move(0, 1);
        else if (key == Key.Left || pad == JoyButton.DpadLeft) Sideways(-1);
        else if (key == Key.Right || pad == JoyButton.DpadRight) Sideways(1);
        else if (key == Key.Enter || pad == JoyButton.A) rows[Cursor].Act(1);
        else if (key == Key.Escape || pad == JoyButton.B)
        {
            if (Now == Page.Pause) Resume();
            else if (Now == Page.Result) Quit();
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
        if (rows[Cursor].Value != null && !(Now == Page.Settings && Cursor >= keys)) rows[Cursor].Act(by);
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
                    paint.Box(x, 170, 400, 436, Painter.Panel, 10);
                    paint.Box(x, 170, 400, 7, club.Shirt, 3);
                    paint.Crest(club, x + 200, 296, 1.75f);
                    paint.Text(club.Name.ToUpperInvariant(), x, 448, 58, Painter.Ice, 400, Painter.Bold);
                    paint.Text(t == 0 ? "HOME" : "AWAY", x + 18, 206, 22, Painter.Muted);
                    paint.Text(t == 0 ? "PLAYER 1" : fixture.TwoPlayers ? "PLAYER 2" : "COMPUTER", x + 382, 206, 22, Painter.Accent, -1);
                    paint.Box(x, 622, 400, 154, Painter.Panel, 10);
                }
                paint.Box(620, 792, 360, 50, Painter.Panel, 10);
                Keys(868);
                break;
            case Page.Settings:
                paint.Box(0, 0, 1600, 900, new Color("070c1ce0"));
                paint.Text("SETTINGS", 70, 112, 60, Painter.Ice, 0, Painter.Bold);
                paint.Text(Listening ? Notice == "" ? "Press the new key, or Escape to keep the old one" : Notice : "", 620, 740, 27, Notice == "" ? Painter.Muted : Painter.Warning);
                paint.Text("On a gamepad: A pass, B shoot, X lob or cross, Y through ball, RT sprint, LT shield, LB run or switch,", 620, 800, 23, Painter.Muted);
                paint.Text("RB finesse or second presser, right stick for skill moves. D-pad: left and right the mentality, up and down quick tactics.", 620, 830, 23, Painter.Muted);
                break;
            case Page.Pause:
                paint.Box(0, 0, 1600, 900, new Color("070c1cb0"));
                paint.Box(500, 210, 600, 450, Painter.Panel, 12);
                paint.Text("PAUSED", 500, 282, 44, Painter.Accent, 600, Painter.Bold);
                paint.Crest(fixture.Club(0), 610, 350, .85f);
                paint.Crest(fixture.Club(1), 990, 350, .85f);
                paint.Text(score(), 500, 376, 74, Painter.Ice, 600, Painter.Bold);
                Keys(868);
                break;
        }
        for (int i = 0; i < rows.Count; i++) Draw(rows[i], i == Cursor);
    }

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
