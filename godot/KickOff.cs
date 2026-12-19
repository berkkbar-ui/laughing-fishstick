using Godot;
using FootballSim;
using System;
using System.Linq;
using Shape = FootballSim.Shape;

public partial class KickOff : Node3D
{
    private enum Screen { Setup, Live, Pause, Result }
    private static readonly string[] Clubs = ["Harbour", "Atlas", "Union", "Rovers"];
    private static readonly Color[] Kits = [new("167bff"), new("ff4134"), new("ffcb29"), new("ab45fc")];
    private static readonly string[] Formations = ["4-3-3", "4-4-2", "3-5-2"];
    private static readonly string[] Cameras = ["Broadcast", "Tele", "Pro"];
    private readonly int[] teams = [0, 1], shapes = [0, 0];
    private readonly Athlete[] players = new Athlete[22];
    private readonly Controls home = new(false), away = new(true);
    private readonly Camera3D camera = new() { Near = .08f, Far = 240 };
    private Node3D ball = null!;
    private StadiumAudio audio = null!;
    private Match match = null!;
    private Screen screen;
    private bool local, regulation;
    private int view;
    private Vector3 focus;
    private bool smoke;
    private int smokeSteps;

    public override void _Ready()
    {
        AddChild(new WorldEnvironment { Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color,
            BackgroundColor = new Color("a3c9dc"),
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("d7e1f2"), AmbientLightEnergy = .48f
        }});
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new(-54, -32, 0), ShadowEnabled = true,
            DirectionalShadowMaxDistance = 90, LightColor = new Color("fff2da"), LightEnergy = 1.02f
        });
        AddChild(camera);
        camera.Current = true;
        foreach (var name in new[] { "Pitch", "Goals", "Stadium" })
        {
            var model = Model(name).Instantiate<Node3D>();
            AddChild(model);
            foreach (MeshInstance3D mesh in model.FindChildren("*", "MeshInstance3D", true, false))
                SetSurfaceColors(mesh);
        }
        FillStands();
        ball = Model("Ball").Instantiate<Node3D>();
        AddChild(ball);
        var avatar = Model("Player");
        for (int i = 0; i < players.Length; i++) players[i] = new Athlete(this, avatar, i / 11);
        audio = new StadiumAudio(this);
        BuildHud();
        Preview();
        smoke = OS.GetCmdlineUserArgs().Contains("--smoke");
        if (smoke) StartGame();
    }

    private static PackedScene Model(string name) =>
        GD.Load<PackedScene>($"res://models/{name}.glb") ?? throw new InvalidOperationException(name);

    private void Preview(int selection = 6)
    {
        match = new Match(318, (Shape)shapes[0], (Shape)shapes[1], regulation ? 2700 : 180,
            true, teams[0], teams[1]);
        for (int i = 0; i < 22; i++)
        {
            var p = match.Players[i];
            var shirt = p.Keeper ? new Color(i == 0 ? "0deaa6" : "ff79b8") : Kits[teams[p.Team]];
            players[i].Kit(shirt, p.Team == 0 ? new Color("101c3c") : Colors.White);
        }
        screen = Screen.Setup;
        focus = Vector3.Zero;
        cursor = selection;
        for (int i = 0; i < 2; i++)
        {
            clubBadges[i].Text = Clubs[teams[i]].ToUpperInvariant();
            clubBadges[i].AddThemeColorOverride("font_color", Kits[teams[i]].Lerp(Ice, .4f));
        }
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
        if (!e.IsPressed() || e.IsEcho()) return;
        var key = e is InputEventKey k ? k.Keycode : Key.None;
        var pad = e is InputEventJoypadButton b ? b.ButtonIndex : JoyButton.Invalid;
        if (key == Key.C || pad == JoyButton.Back)
        {
            view = (view + 1) % 3;
            return;
        }
        if (key == Key.Escape && screen == Screen.Setup) return;
        if (key == Key.Escape || pad == JoyButton.Start)
        {
            if (screen == Screen.Setup) StartGame();
            else if (screen == Screen.Result) Preview();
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
        home.Press(e, local);
        if (local) away.Press(e, true);
    }

    public override void _ExitTree() => audio?.Stop();

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && screen == Screen.Live && !smoke) Pause();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (screen != Screen.Live) return;
        Phase last = match.State;
        int pro = view == 2 && last != Phase.Shootout ? match.Direction(0) : 0;
        var input = home.Read(local, pro);
        if (smoke && smokeSteps is >= 239 and < 245) input.Action = Act.Pass;
        match.Step(input, local ? away.Read(true, pro) : null);
        var actor = match.Players[match.Last];
        if (actor.LastAction == match.Tick) (actor.Team == 0 ? home : away).Clear();
        if (!smoke || smokeSteps < 380) audio.Tick(match, last);
        else if (smokeSteps == 380) audio.Stop();
        if (match.State == Phase.Finished)
        {
            screen = Screen.Result;
            cursor = 0;
            RefreshMenu();
        }
        if (smoke)
        {
            smokeSteps++;
            view = (smokeSteps / 120) % 3;
            if (smokeSteps == 420)
            {
                bool ok = match.Tick == 420 && match.Teams[0].Attempts > 0 && match.State == Phase.Play;
                GD.Print($"Smoke tick {match.Tick}, home passes {match.Teams[0].Attempts}, phase {match.State}");
                GetTree().Quit(ok ? 0 : 1);
            }
        }
    }

    public override void _Process(double delta)
    {
        audio.Update(delta);
        if (screen == Screen.Live || screen == Screen.Result) DrawGame(screen == Screen.Live ? (float)delta : 0);
    }

    private void DrawGame(float dt)
    {
        foreach (var p in match.Players)
            players[p.Id].Render(p, match.Tick, screen != Screen.Setup && (local || p.Team == 0)
                && p.Id == match.Selected[p.Team], dt);
        var b = match.Ball;
        ball.Position = new Vector3(b.P.X, b.H, -b.P.Y);
        var velocity = new Vector3(b.Velocity.X, 0, -b.Velocity.Y);
        var spin = Vector3.Up.Cross(velocity) / MathGame.R + Vector3.Up * b.Spin;
        if (spin.LengthSquared() > .001f && dt > 0) ball.Rotate(spin.Normalized(), spin.Length() * dt);
        if (screen == Screen.Setup)
        {
            camera.Position = new(-13, 7, 17);
            camera.Fov = 44;
            camera.LookAt(new Vector3(-6, 0, -2));
            return;
        }
        var target = ball.Position * new Vector3(1, 0, 1) + velocity * .16f;
        bool reset = focus.DistanceSquaredTo(target) > 28 * 28 || dt == 0;
        focus = reset ? target : focus.Lerp(target, 1 - Mathf.Exp(-7 * dt));
        int rig = match.State == Phase.Shootout ? 1 : view;
        camera.Fov = rig == 2 ? 60 : 45;
        camera.Position = focus + (rig switch
        {
            0 => new Vector3(-focus.X * .19f, 24, 32),
            1 => new Vector3(-focus.X * .12f, 15, 21),
            _ => new Vector3(-match.Direction(0) * 14, 7, 0)
        });
        camera.LookAt(focus);
        UpdateScore(rig);
    }
}
