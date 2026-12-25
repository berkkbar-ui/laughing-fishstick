using Godot;
using FootballSim;
using System;

// The game itself: owns the match and passes it between input, simulation, tape, cameras and graphics.
//   Controls -> Match (120 Hz) -> Tape -> Director -> Cast, Stadium, Hud
public partial class Game : Node3D
{
    internal enum Stage { Menu, Intro, Live, Paused, Result }

    internal readonly Controls home = new(false), away = new(true);
    internal readonly Camera3D camera = new() { Near = .15f, Far = 420 };
    internal readonly Fixture fixture = new();
    internal readonly Settings settings;
    internal Tape tape = null!;
    internal Cast cast = null!;
    internal Director director = null!;
    internal Stadium stadium = null!;
    internal StadiumAudio audio = null!;
    internal Hud hud = null!;
    internal Menu menu = null!;
    internal Match match = null!;
    internal Stage stage;
    private Phase before;
    internal double StageTime;
    private readonly int[] marks = new int[22];
    // The score on the big screen.
    private (int, int) shown;
    private Checks? checks;

    public Game() => settings = new(home, away);

    public override void _Ready()
    {
        AddChild(camera);
        camera.Current = true;
        stadium = new Stadium(this);
        cast = new Cast(this);
        director = new Director(camera);
        audio = new StadiumAudio(this);
        var layer = new CanvasLayer();
        AddChild(layer);
        hud = new Hud(layer, home, away);
        menu = new Menu(layer, fixture, settings)
        {
            Start = () => { Prepare(); Enter(Stage.Intro); },
            Resume = () => Enter(Stage.Live),
            Quit = () => { Prepare(); Enter(Stage.Menu); },
            Changed = () => Prepare(),
            Applied = Apply
        };
        settings.Load();
        Apply();
        Prepare();
        Enter(Stage.Menu);
        checks = Checks.Create(this);
    }

    private void Apply() => settings.Apply(GetViewport(), stadium, director, hud, audio);

    // The value of a command-line option after "--", or null.
    internal static string? Option(string name)
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg == name) return "";
            if (arg.StartsWith(name + "=")) return arg[(name.Length + 1)..];
        }
        return null;
    }

    // Matches get a fresh seed unless --seed=N asks for one.
    private static uint Seed() => uint.TryParse(Option("--seed"), out uint seed) ? seed : (uint)(Time.GetUnixTimeFromSystem() * 1000) | 1;

    // A new match with the chosen clubs, ready for kick-off.
    internal void Prepare(uint? seed = null)
    {
        match = fixture.Kickoff(seed ?? Seed());
        tape = new Tape();
        cast.Dress(fixture);
        stadium.Dress(fixture.Club(0).Shirt, fixture.Club(1).Shirt);
        stadium.Time = fixture.Hour;
        tape.Load(match, cast.People);
        director.Load(match, tape);
        hud.Load(match, fixture, director, tape);
        audio.Load(match);
        before = match.State;
        shown = (-1, -1);
    }

    internal void Enter(Stage next)
    {
        stage = next;
        StageTime = 0;
        home.Clear();
        away.Clear();
        hud.Shown = next is Stage.Intro or Stage.Live or Stage.Result;
        hud.IntroTime = next == Stage.Intro ? 0 : -1;
        if (next == Stage.Menu) menu.Open(Menu.Page.Setup);
        else if (next == Stage.Paused) menu.Open(Menu.Page.Pause, () => $"{match.Teams[0].Goals} - {match.Teams[1].Goals}");
        else if (next == Stage.Result) menu.Open(Menu.Page.Result);
        else menu.Close();
    }

    public override void _Input(InputEvent e)
    {
        if (e.IsEcho() || !e.IsPressed()) return;
        var key = e is InputEventKey k ? k.Keycode : Key.None;
        var pad = e is InputEventJoypadButton b ? b.ButtonIndex : JoyButton.Invalid;
        if (menu.Input(key, pad)) return;
        bool skip = key is Key.Enter or Key.Space || pad == JoyButton.A;
        if (stage == Stage.Intro && (skip || key == Key.Escape || pad == JoyButton.Start)) Enter(Stage.Live);
        else if (stage == Stage.Live && (key == Key.Escape || pad == JoyButton.Start)) Enter(Stage.Paused);
        else if (stage == Stage.Live && key == Key.Enter) cut = true;
    }
    // Enter was pressed: cut the stoppage at the next tick.
    private bool cut;

    public override void _ExitTree() => audio?.Stop();

    public override void _Notification(int what)
    {
        if (what == NotificationApplicationFocusOut && stage == Stage.Live && checks == null) Enter(Stage.Paused);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (stage != Stage.Live && stage != Stage.Result || checks is { Stepping: false }) return;
        if (stage == Stage.Result && match.State == Phase.Finished)
        {
            // The players carry on celebrating behind the result.
            match.Step();
            tape.Record();
            return;
        }
        var h = home.Read(fixture.TwoPlayers, match, director.Steer);
        h.Skip |= cut;
        cut = false;
        Step(checks?.Order(match) ?? h, fixture.TwoPlayers ? away.Read(true, match, director.Steer) : null);
        checks?.Stepped(match);
        if (match.State == Phase.Finished && director.Now == Director.View.Ground && director.Age > 700) Enter(Stage.Result);
    }

    // One tick of the match and everything that listens to it.
    internal void Step(Command? h, Command? a)
    {
        match.Step(h, a);
        var actor = match.Players[match.Last];
        if (actor.LastAction == match.Tick && actor.Id == match.Selected[actor.Team]) (actor.Team == 0 ? home : away).Played(actor.Contact);
        tape.Record(h, a);
        audio.Tick(match, before);
        before = match.State;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (checks is { Drawing: false })
        {
            checks.Frame();
            return;
        }
        audio.Update(delta);
        if (stage != Stage.Paused)
        {
            StageTime += delta;
            Picture(dt, (float)Engine.GetPhysicsInterpolationFraction());
        }
        checks?.Frame();
    }

    // The moment of the match in the last picture.
    private double drawn;

    // Draw one frame. ahead: the fraction of a tick since the last one.
    internal void Picture(float dt, float ahead)
    {
        if (stage == Stage.Menu)
        {
            cast.Stage(Parade.Captains, new(0, MathGame.R, .75f), (float)StageTime);
            Parade.FilmMenu(camera, (float)StageTime);
            director.SetFocus(4.9f);
            stadium.Near(director.Subject);
            stadium.Update(dt, .25f, default, 9);
            return;
        }
        if (stage == Stage.Intro)
        {
            Intro(dt);
            return;
        }
        director.Cue(ahead);
        bool live = !director.Replaying;
        // Behind the taker of a free kick or penalty the marker would hang in the middle of the picture.
        bool marked = live && director.Now != Director.View.Taker;
        for (int i = 0; i < 22; i++) marks[i] = marked ? Mark(i) : 0;
        int receiver = live && match.State == Phase.Play && Ours(match.Last / 11) && match.Carrier == match.Selected[match.Last / 11] ? Target(match.Last / 11) : -1;
        // Bodies move in steps of a sixtieth of a second or less, however few pictures are drawn, so that a boot meets the ball at any rate.
        double gone = director.Moment - drawn;
        int steps = gone is > 0 and < 12 ? (int)Math.Ceiling(gone / 2.2) : 1;
        Picture a = tape.Read(director.Moment).A;
        for (int i = 1; i <= steps; i++)
        {
            double moment = director.Moment - gone * (steps - i) / steps;
            (a, var b, float t) = tape.Read(moment);
            cast.Show(a, b, t, moment, dt / steps, director.Rate, marks, receiver);
        }
        drawn = director.Moment;
        cast.Mark(match.Crossing && director.Now == Director.View.Box && Ours(match.Last / 11) ? match.Routine.Mark : null);
        Aim(live);
        director.Film(dt, cast, a.Ball, a.Impact);
        cast.Soil(Mathf.Min(match.Minute / 90, 1));
        cast.StepAside(camera.Position);
        var score = (match.Teams[0].Goals, match.Teams[1].Goals);
        if (score != shown) stadium.Show($"{fixture.Club(0).Short}  {score.Item1} - {score.Item2}  {fixture.Club(1).Short}");
        shown = score;
        stadium.Near(director.Subject);
        stadium.Update(dt, Tension(), a.Impact, a.Ripple);
        hud.Update(ahead);
    }

    // The marker of a free kick at goal or a penalty, for the person who takes it. With two people at one screen the keeper would see where a penalty
    // is going, so then neither does.
    private void Aim(bool live)
    {
        int team = match.Last / 11;
        bool shown = live && match.Lining && Ours(team) && director.Now == Director.View.Taker && (match.Shooting || !fixture.TwoPlayers);
        if (!shown)
        {
            cast.Sight.Hide();
            return;
        }
        var order = match.Routine.Running ? match.Routine.Order : (team == 0 ? home : away).Shot;
        cast.Sight.Show(match, order.Power, order.Style);
    }

    private void Intro(float dt)
    {
        float t = (float)StageTime;
        if (t >= Parade.Length)
        {
            Enter(Stage.Live);
            return;
        }
        float walk = t - Parade.Flyover;
        cast.Stage(walk < 0 ? i => Parade.Walk(i, 0) : walk < Parade.Walkout ? i => Parade.Walk(i, walk) : i => Parade.LineUp(i, t), new(0, MathGame.R, 0), t);
        director.SetFocus(Parade.Film(camera, t));
        stadium.Near(director.Subject);
        stadium.Update(dt, .55f, default, 9);
        hud.IntroTime = t;
        hud.Update(0);
    }

    // Whether somebody at this machine plays this side.
    private bool Ours(int team) => team == 0 || fixture.TwoPlayers;

    // 1: under control. 2: next to be controlled.
    private int Mark(int id)
    {
        int team = id / 11;
        if (!Ours(team) || match.State is Phase.Goal or Phase.Interval or Phase.Finished) return 0;
        if (match.Selected[team] == id) return 1;
        bool defending = match.Carrier >= 0 && match.Carrier / 11 != team;
        return defending && match.NextSwitch(team) == id ? 2 : 0;
    }

    private int Target(int team)
    {
        var pad = team == 0 ? home : away;
        return match.PreviewTarget(match.Carrier, pad.Aim, pad.Power, pad.Assist);
    }

    // How excited the crowd is: a goal, a shot near the goal or an attack.
    private float Tension()
    {
        if (match.State == Phase.Goal) return 1;
        if (match.State == Phase.Finished) return .8f;
        float near = Mathf.Clamp((Mathf.Abs(match.Ball.P.X) - 22) / 26, 0, 1);
        return .18f + .45f * near;
    }
}
