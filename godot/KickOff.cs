using Godot;
using FootballSim;
using System;
using Shape = FootballSim.Shape;

public partial class KickOff : Node3D
{
    private enum Screen { Setup, Live, Pause, Result }
    private static readonly string[] Clubs = ["Harbour", "Atlas", "Union", "Rovers"];
    private static readonly Color[] Kits = [new("167bff"), new("ff4134"), new("ffcb29"), new("ab45fc")];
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
    private Vector3 focus;
    private bool smoke, survey;
    private int smokeSteps, replayDuration;
    private MeshInstance3D targetRing = null!;
    private Vector3? restBoot, restRight;
    private float displacement, lowestAnkle = 9;

    public override void _Ready()
    {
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
        targetRing = Athlete.Ring(this,"e0ffec",.39f);
        targetRing.Scale = new Vector3(.8f,.42f,.8f);
        audio = new StadiumAudio(this);
        BuildHud();LoadPrefs();
        Preview();
        smoke = HasArg("--smoke");
        survey = HasArg("--survey");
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
        match = new Match(MatchSeed(), (Shape)shapes[0], (Shape)shapes[1], regulation ? 2700 : 180,
            true, teams[0], teams[1]);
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
        focus = Vector3.Zero;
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
            home.Press(e,local);
            if (local) away.Press(e,true);
        }
        if (!e.IsPressed()) return;
        var key = e is InputEventKey k ? k.Keycode : Key.None;
        var pad = e is InputEventJoypadButton b ? b.ButtonIndex : JoyButton.Invalid;
        if(Preferences(key))return;
        if(screen==Screen.Result && key==Key.R){Preview();StartGame();return;}
        if(screen==Screen.Live && Replaying && (key==Key.Enter || pad==JoyButton.A)){replayTicks=0;return;}
        if (key == Key.Escape && screen == Screen.Setup) return;
        if (pad == JoyButton.Start && screen == Screen.Setup) { StartGame(); return; }
        if (key == Key.Escape || pad == JoyButton.Start)
        {
            if (screen == Screen.Result) Preview();
            else Pause();
            return;
        }
        if (screen != Screen.Live)
        {
            if (key == Key.Up || pad == JoyButton.DpadUp) SelectRow(-1);
            if (key == Key.Down || pad == JoyButton.DpadDown) SelectRow(1);
            if (key == Key.Left || pad == JoyButton.DpadLeft) Activate(-1);
            if (key is Key.Enter or Key.Right || pad is JoyButton.A or JoyButton.DpadRight) Activate(1);
            if (pad == JoyButton.B && screen == Screen.Pause) Pause();
            return;
        }

    }

    public override void _ExitTree() => audio?.Stop();

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && screen == Screen.Live && !smoke && !survey) Pause();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (screen != Screen.Live) return;
        if (Replaying)
        {
            if (smoke) replayDuration++;
            replayTicks--;
            return;
        }
        Phase last = match.State;
        if (smoke && smokeSteps is 361 or 367)
            home.Press(new InputEventKey { Keycode = home.Bindings[0], Pressed = smokeSteps == 361 }, local);
        var input = home.Read(local, match);
        if (smoke && smokeSteps is >= 239 and < 430)
        {
            input.Move = System.Numerics.Vector2.UnitX;
            input.Sprint = true;

        }
        int h=match.Selected[0],a=match.Selected[1];
        if(survey && frames>=312)input=match.Tick==250 ? new Command{Action=Act.Shoot,Power=1,Move=System.Numerics.Vector2.UnitX}:new Command();
        match.Step(survey&&frames<312?null:input, local ? away.Read(true, match) : null);
        var actor = match.Players[match.Last];
        if (actor.LastAction == match.Tick && (actor.Id==h||actor.Id==a)) (actor.Team == 0 ? home : away).Contact(actor.Contact);
        Capture();
        if (!smoke || smokeSteps < 430) audio.Tick(match, last);
        else if (smokeSteps == 430) audio.Stop();
        if (match.State == Phase.Finished)
        {
            screen = Screen.Result;
            cursor = 0;
            RefreshMenu();
        }
        if (smoke)
        {
            smokeSteps++;
            if (smokeSteps == 430)
            {
                // Exercise the normal goal, net and replay paths after a live pass.
                match.Ball = new Ball { P = new(44,0), H = .3f, Velocity = new(24,0) };
                match.Players[11].P = new(46,7);
            }
            if (smokeSteps == 530)
            {
                bool ok = match.Tick == 530 && match.Teams[0].Attempts > 0 && replayed &&
                    impactTick > 0 && replayDuration == (int)((goalTick + 36)/Match.ReplayRate) && match.State == Phase.Goal && displacement > .1f && lowestAnkle > .03f;
                GD.Print($"Smoke tick {match.Tick}, passes {match.Teams[0].Attempts}, boot travel {displacement:F3} m, lowest ankle {lowestAnkle:F3} m, replay {replayDuration} ticks, impact {impactTick}");
                GetTree().Quit(ok ? 0 : 1);
            }
        }
    }

    public override void _Process(double delta)
    {
        if(survey)Survey();audio.Update(delta);
        WaveFlags((float)Time.GetTicksMsec() / 1000);
        if (screen != Screen.Pause) DrawGame(screen == Screen.Live ? (float)delta : 0);
        if (smoke && smokeSteps > 12 && smokeSteps < 430)
        {
            var left = players[9].BodyLocal(0);
            var right = players[9].BodyLocal(1);
            restBoot ??= left;
            restRight ??= right;
            displacement = Mathf.Max(displacement, Mathf.Max(left.DistanceTo(restBoot.Value), right.DistanceTo(restRight.Value)));
            lowestAnkle = Mathf.Min(lowestAnkle,players[9].LowestAnkle());
        }
        if(survey && frames>313)RigView();
        if (screen == Screen.Live) overlay.QueueRedraw();
    }
}
