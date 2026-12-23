using Godot;
using FootballSim;
using System;
using Shape = FootballSim.Shape;

public partial class KickOff : Node3D
{
    private enum Screen { Setup, Live, Pause, Result }
    private static readonly string[] Clubs = ["Harbour", "Atlas", "Union", "Rovers"];
    private static readonly Color[] Kits = [new("1f5fc4"), new("c8232e"), new("f2c01d"), new("5b2a8c")];
    private static readonly string[] Formations = ["4-3-3", "4-4-2", "3-5-2"];
    private readonly int[] teams = [0, 1], shapes = [0, 0];
    private readonly Athlete[] players = new Athlete[22];
    private readonly Controls home = new(false), away = new(true);
    private readonly Camera3D camera = new() { Near = .08f, Far = 240 };
    private Node3D ball = null!;
    private StadiumAudio audio = null!;
    private Match match = null!;
    private Screen screen;
    private bool local, regulation;
    private readonly BroadcastCamera broadcast;
    private bool smoke, survey;
    private MeshInstance3D targetRing = null!;

    public KickOff() => broadcast = new(camera);

    public override void _Ready()
    {
        PrintLetters();
        Day();
        AddChild(camera);
        camera.Current = true;
        foreach (var name in Models)
        {
            var model = Model(name).Instantiate<Node3D>();
            AddChild(model);
            foreach (MeshInstance3D mesh in model.FindChildren("*", "MeshInstance3D", true, false))
                SetSurfaceColors(mesh);
        }
        FillStands();
        BuildVenue();
        ball = Model("Ball").Instantiate<Node3D>();
        AddChild(ball);
        for (int i = 0; i < players.Length; i++) players[i] = new Athlete(this, i / 11, i);
        targetRing = Athlete.Ring(this, "e0ffec", .39f);
        targetRing.Scale = new Vector3(.8f, .42f, .8f);
        audio = new StadiumAudio(this);
        BuildHud(); LoadPrefs();
        Preview();
        smoke = HasArg("--smoke");
        if (SurveyArg() is string views) { survey = true; BeginSurvey(views); }
        if (smoke) StartGame();
        if (HasArg("--scenarios")) { audio.Stop(); GetTree().Quit(RunScenarios() ? 0 : 1); }
    }

    private static readonly string[] Models = ["Pitch", "Goals", "Stadium"];

    private static bool HasArg(string name)
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg == name) return true;
        return false;
    }

    private static PackedScene Model(string name) =>
        GD.Load<PackedScene>($"res://models/{name}.glb") ?? throw new InvalidOperationException(name);

    // Normal matches get a fresh seed; --smoke and --seed=N stay reproducible.
    private static uint MatchSeed()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--seed=") && uint.TryParse(arg.AsSpan(7), out var fixedSeed)) return fixedSeed;
        if (HasArg("--smoke")) return 318;
        return (uint)(Time.GetUnixTimeFromSystem() * 1000) | 1;
    }

    private void Preview(int selection = 7)
    {
        match = new Match(MatchSeed(), (Shape)shapes[0], (Shape)shapes[1], regulation ? 2700 : 180);
        Observe(match);
        // Difficulty is the opponent's. Against the CPU the human's own team-mates stay at the baseline.
        match.Level[0] = local ? difficulty : 2;
        match.Level[1] = difficulty;
        for (int i = 0; i < 22; i++)
        {
            var p = match.Players[i];
            var shirt = p.Keeper ? KeeperColor(p.Team) : Kits[teams[p.Team]];
            players[i].Kit(shirt, Trim[teams[p.Team]], p.Keeper, teams[p.Team] % 4);
        }
        screen = Screen.Setup;
        broadcast.Reset();
        cursor = selection;
        impactTick = goalTick = -1;
        replayTicks = write = 0;
        for (int i = 0; i <= Lag; i++) Capture();
        RefreshMenu();
        DrawGame(0);
    }

    private void StartGame()
    {
        screen = Screen.Live;
        home.Clear();
        away.Clear();
        RefreshMenu();
        DrawGame(0);
    }

    private void Pause()
    {
        if (screen == Screen.Live)
        {
            screen = Screen.Pause;
            cursor = 0;
            home.Clear();
            away.Clear();
            RefreshMenu();
        }
        else if (screen == Screen.Pause) StartGame();
    }

    public override void _Input(InputEvent e)
    {
        if (e.IsEcho()) return;
        if (screen == Screen.Live && !Replaying)
        {
            home.Press(e, local);
            if (local) away.Press(e, true);
        }
        if (!e.IsPressed()) return;
        var key = e is InputEventKey k ? k.Keycode : Key.None;
        var pad = e is InputEventJoypadButton b ? b.ButtonIndex : JoyButton.Invalid;
        if (Preferences(key, pad)) return;
        if (screen == Screen.Result && key == Key.R) { Preview(); StartGame(); return; }
        if (screen == Screen.Live && Replaying && (key == Key.Enter || pad == JoyButton.A)) { replayTicks = 0; return; }
        if (key == Key.Escape && screen == Screen.Setup) return;
        if (pad == JoyButton.Start && screen == Screen.Setup) { StartGame(); return; }
        if (key == Key.Escape || pad == JoyButton.Start)
        {
            if (screen == Screen.Result) Preview();
            else Pause();
            return;
        }
        if (screen != Screen.Live) Navigate(key, pad);
    }

    private void Navigate(Key key, JoyButton pad)
    {
        if (key == Key.Up || pad == JoyButton.DpadUp) SelectRow(-1);
        if (key == Key.Down || pad == JoyButton.DpadDown) SelectRow(1);
        if (key == Key.Left || pad == JoyButton.DpadLeft) Activate(-1);
        if (key is Key.Enter or Key.Right || pad is JoyButton.A or JoyButton.DpadRight) Activate(1);
        if (pad == JoyButton.B && screen == Screen.Pause) Pause();
    }

    public override void _ExitTree() => audio?.Stop();

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && screen == Screen.Live && !smoke && !survey) Pause();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (screen != Screen.Live || survey) return;
        if (Replaying)
        {
            if (smoke) replayDuration++;
            replayTicks--;
            return;
        }
        Phase last = match.State;
        int h = match.Selected[0], a = match.Selected[1];
        Command? input = smoke ? SmokeInput() : home.Read(local, match);
        match.Step(input, local ? away.Read(true, match) : null);
        var actor = match.Players[match.Last];
        if (actor.LastAction == match.Tick && (actor.Id == h || actor.Id == a)) (actor.Team == 0 ? home : away).Contact(actor.Contact);
        Capture();
        if (!smoke || smokeSteps < SmokeGoal) audio.Tick(match, last);
        if (match.State == Phase.Finished)
        {
            screen = Screen.Result;
            cursor = 0;
            RefreshMenu();
        }
        if (smoke) SmokeStep();
    }

    public override void _Process(double delta)
    {
        if (survey) { Survey(); return; }
        audio.Update(delta);
        WaveFlags((float)Time.GetTicksMsec() / 1000);
        if (screen != Screen.Pause) DrawGame(screen == Screen.Live ? (float)delta : 0);
        if (smoke) SmokeMeasure();
        if (screen == Screen.Live) overlay.QueueRedraw();
    }
}
