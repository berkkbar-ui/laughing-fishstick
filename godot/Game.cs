using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using System.Linq;

// The game itself: owns the match and passes it between input, simulation, tape, cameras and graphics.
//   Controls -> Match (120 Hz) -> Tape -> Director -> Cast, Stadium, Hud
public partial class Game : Node3D
{
    internal enum Stage { Menu, Intro, Live, Paused, Result }

    internal readonly Controls home = new(false), away = new(true);
    internal readonly Camera3D camera = new() { Near = .15f, Far = 420 };
    // What the menus have chosen, and what is being played.
    internal readonly Fixture fixture = new();
    internal Fixture playing = null!;
    internal readonly Online online;
    internal readonly Settings settings;
    internal Tape tape = null!;
    internal Cast cast = null!;
    internal Director director = null!;
    internal readonly Reel reel = new();
    internal Stadium stadium = null!;
    private Studio studio = null!;
    internal StadiumAudio audio = null!;
    internal Commentary commentary = null!;
    internal Hud hud = null!;
    internal Menu menu = null!;
    // What each side has decided on the page Team, one order for each tick to come.
    private readonly Queue<Command>[] orders = [new(), new()];
    // The match on show and, online, the same match as far as both sides know it.
    internal Match match = null!;
    private Match known = null!;
    // Who plays each side.
    private Controls[] pads = [];
    internal Stage stage;
    internal double StageTime;
    private readonly int[] marks = new int[22];
    // The score on the big screen.
    private (int, int) shown;
    private Checks? checks;
    // What has gone wrong, while the game is tested.
    internal Errors? Errors;

    public Game()
    {
        settings = new(home, away);
        online = new(fixture) { Agreed = Meet };
    }

    public override void _Ready()
    {
        if (Settings.Tested) OS.AddLogger(Errors = new());
        GetTree().AutoAcceptQuit = false;
        AddChild(camera);
        camera.Current = true;
        stadium = new Stadium(this);
        studio = new Studio(this);
        cast = new Cast(this);
        director = new Director(camera, reel);
        audio = new StadiumAudio(this);
        commentary = new Commentary(this);
        var layer = new CanvasLayer();
        AddChild(layer);
        hud = new Hud(layer);
        menu = new Menu(layer, fixture, settings, online)
        {
            Start = Start,
            Resume = () => Enter(Stage.Live),
            Quit = () => Quit(),
            Close = () => Leave(0),
            Changed = () =>
            {
                settings.Remember(fixture);
                Prepare();
            },
            Applied = Apply,
            Orders = (side, order) => orders[side].Enqueue(order),
            Quiet = side => orders[side].Count == 0,
            Sound = audio.Click
        };
        // A check that starts the game several times has a file of its own, and takes up what is in it like any player.
        string? profile = Option("--profile");
        if (profile != null) settings.Path = $"user://{profile}.cfg";
        settings.Load();
        if (!Settings.Tested || profile != null) settings.Recall(fixture);
        Apply();
        Prepare();
        Enter(Stage.Menu);
        checks = Checks.Create(this);
        Input.JoyConnectionChanged += Plugged;
    }

    internal void Apply() => settings.Apply(GetViewport(), stadium, cast.Line, director, hud, audio, commentary);

    // What can be left out of a picture at a quality, for whoever wants to know what it costs. Apply puts it back.
    internal IEnumerable<(string Name, Action Without)> Parts(int quality)
    {
        if (quality > 0) yield return ("the substitutes", () => cast.Line.Full = false);
        foreach (var part in stadium.Parts(quality)) yield return part;
    }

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
        var next = fixture.Kickoff(seed ?? Seed());
        Load(fixture, next, next);
    }

    private void Load(Fixture fixture, Match next, Match certain)
    {
        (playing, match, known) = (fixture, next, certain);
        fixture.Match = certain;
        foreach (var waiting in orders) waiting.Clear();
        home.Team = fixture.Seat;
        pads = fixture.Seat == 0 ? [home, away] : [away, home];
        tape = new Tape();
        Dress(fixture);
        stadium.Dress(fixture.Club(0).Shirt, fixture.Club(1).Shirt);
        stadium.Time = fixture.Hour;
        tape.Load(match, cast.People, match != known);
        reel.Load(match, known, tape);
        director.Load(match, known, tape);
        director.Seat = fixture.Seat;
        commentary.Load(known, fixture);
        hud.Load(match, known, fixture, director, tape, pads);
        menu.Load(fixture, known);
        audio.Load(match, known, fixture);
        audio.Rumble.Load(match, fixture.TwoPlayers ? [home, away] : [home]);
        cast.Line.Load(known, fixture, cast.Letters);
        known.Happened += Gasp;
        known.Happened += e => { if (e.Kind == Moment.Change) cast.Change(playing, e.Player); };
        (shown, chance) = ((-1, -1), (0, -1000));
    }

    // The two teams in the kits of this match. dressed: those that are in them.
    private (Lineup?, Lineup?) dressed;
    private void Dress(Fixture fixture)
    {
        dressed = (fixture.Teams[0], fixture.Teams[1]);
        cast.Dress(fixture);
        studio.Dress(fixture.Club(0), fixture.Club(1));
    }

    // Kick off from the menu, or once more after a match.
    private void Start()
    {
        bool again = online.Line != null;
        if (again) online.Again();
        Prepare();
        if (!again) Enter(Stage.Intro);
        else Enter(Stage.Menu, Menu.Page.Room);
    }

    private void Quit(string why = "")
    {
        online.Leave(why);
        Prepare();
        Enter(Stage.Menu, why != "" ? Menu.Page.Online : Menu.Page.Home);
    }

    // An opponent on another machine is there. Both kick off at once.
    private void Meet(Netplay line)
    {
        Load(Fixture.Agreed(line.Setup, line.Team, fixture.Hour), line.World!, line.Settled!);
        line.Returned = tick =>
        {
            tape.Rewind(tick);
            audio.Rewind();
        };
        line.Played = Follow;
        hud.Line = line;
        (stalled, gone, kicked) = (0, 0, -1000);
        Enter(Stage.Live);
    }

    internal void Enter(Stage next, Menu.Page page = Menu.Page.Home)
    {
        stage = next;
        StageTime = 0;
        home.Clear();
        away.Clear();
        hud.Shown = next is Stage.Intro or Stage.Live or Stage.Result;
        hud.IntroTime = next == Stage.Intro ? 0 : -1;
        if (next == Stage.Intro) commentary.Welcome();
        if (next == Stage.Menu) menu.Open(page);
        else if (next == Stage.Paused) menu.Open(Menu.Page.Pause);
        else if (next == Stage.Result) menu.Finish(known.Teams[playing.Seat].Goals - known.Teams[1 - playing.Seat].Goals);
        else menu.Open(Menu.Page.None);
    }

    public override void _Input(InputEvent e)
    {
        if (e.IsEcho() || !e.IsPressed()) return;
        var key = e is InputEventKey k ? k.Keycode : Key.None;
        var pad = e is InputEventJoypadButton b ? b.ButtonIndex : JoyButton.Invalid;
        if (key == Key.F11 || key == Key.Enter && e is InputEventKey { AltPressed: true })
        {
            settings.Full.Turn(1);
            settings.Save();
            Apply();
            return;
        }
        if (key == Key.V && e is InputEventKey { CtrlPressed: true } or InputEventKey { MetaPressed: true } && menu.Paste(DisplayServer.ClipboardGet())) return;
        if (menu.Input(key, pad)) return;
        bool skip = key is Key.Enter or Key.Space || pad == JoyButton.A;
        if (stage == Stage.Intro && (skip || key == Key.Escape || pad == JoyButton.Start)) Enter(Stage.Live);
        else if (stage == Stage.Live && (key == Key.Escape || pad == JoyButton.Start)) Enter(Stage.Paused);
        else if (stage == Stage.Live && skip && director.SkipReel()) return;
        else if (stage == Stage.Live && key == Key.Enter) cut = true;
    }
    // Enter was pressed: cut the stoppage at the next tick.
    private bool cut;

    public override void _ExitTree()
    {
        Input.JoyConnectionChanged -= Plugged;
        audio?.Stop();
        online.Close();
    }

    // A controller that loses its line in the middle of a match must not cost a goal. An online match goes on, whoever plays it.
    private void Plugged(long pad, bool here)
    {
        if (!here && stage == Stage.Live && online.Line == null) Pause("The controller has lost its connection");
    }

    internal void Pause(string notice = "")
    {
        Enter(Stage.Paused);
        menu.Open(Menu.Page.Pause, notice);
    }

    // Something in the game went wrong. Its log has the details, and the player gets back to the menu instead of a picture that stands still.
    internal void Recover(Exception error)
    {
        GD.PushError(error.ToString());
        try
        {
            if (++failures > 3) throw new InvalidOperationException("It keeps failing", error);
            Quit();
            menu.Open(Menu.Page.Home, "Something went wrong and the match had to end. The log file, in the settings, has the details.");
        }
        catch (Exception worse)
        {
            GD.PushError(worse.ToString());
            OS.Alert($"The game cannot go on. Its log is in\n{ProjectSettings.GlobalizePath("user://logs")}", "Football Kick Off");
            Leave(1);
        }
    }
    private int failures;

    // Close the game. Checks tell by the code whether they passed. Everything falls silent first, because the engine lets go of a sound only a
    // few hundredths of a second after it was stopped, and complains about those that it still holds when it closes.
    internal void Leave(int code)
    {
        if (closing > 0) return;
        audio.Stop();
        foreach (var voice in GetChildren().OfType<AudioStreamPlayer>()) voice.Stop();
        (closing, leaving) = (Time.GetTicksMsec() + Silence, code);
    }
    private const ulong Silence = 100;
    private ulong closing;
    private int leaving;

    // The last task that the workers of the engine get, or -1.
    private long last = -1;

    // Whether the game is on its way out. The engine waits for its workers when it ends. Those that find it waiting while tasks are still queued go back to sleep,
    // nobody wakes them again, and it waits for ever (WorkerThreadPool::exit_languages_threads in Godot 4.8). Pictures queue such tasks whenever a new shader is
    // needed. So no more pictures are drawn, and one last task goes to the end of the queue: when it is done, nothing is left.
    private bool Closing()
    {
        if (closing == 0 || Time.GetTicksMsec() < closing) return closing > 0;
        if (last < 0)
        {
            RenderingServer.RenderLoopEnabled = false;
            last = WorkerThreadPool.AddTask(Callable.From(() => { }), false, "The last one");
        }
        else if (!drained && WorkerThreadPool.IsTaskCompleted(last))
        {
            drained = true;
            WorkerThreadPool.WaitForTaskCompletion(last);
            // Pictures and materials that nobody uses any more go back to the engine now. .NET would free them whenever it likes, and once the
            // renderer is gone that can crash.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GetTree().Quit(leaving);
        }
        return true;
    }
    private bool drained;

    public override void _Notification(int what)
    {
        if (what == NotificationWMCloseRequest) Leave(0);
        if (what == NotificationApplicationFocusOut && stage == Stage.Live && checks == null && online.Line == null) Pause();
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Closing()) return;
        try { Tick(); }
        catch (Exception error) when (checks == null) { Recover(error); }
    }

    public override void _Process(double delta)
    {
        if (Closing()) return;
        try { Draw(delta); }
        catch (Exception error) when (checks == null) { Recover(error); }
    }

    private void Tick()
    {
        if (checks is not { Stepping: false }) online.Tick();
        if (stage is not (Stage.Menu or Stage.Paused) && checks is not { Stepping: false }) commentary.Tick();
        if (online.Line is { World: not null } line && checks is not { Stepping: false })
        {
            Advance(line, stage == Stage.Live ? home.Read(false, match, director.Steer) : default);
            return;
        }
        if (stage != Stage.Live && stage != Stage.Result || checks is { Stepping: false }) return;
        if (stage == Stage.Result && match.State == Phase.Finished)
        {
            // The players carry on celebrating behind the result.
            match.Step();
            tape.Record();
            return;
        }
        var h = home.Read(playing.TwoPlayers, match, director.Steer);
        h.Skip |= cut;
        cut = false;
        Step(checks?.Order(match) ?? h, playing.TwoPlayers ? away.Read(true, match, director.Steer) : null);
        checks?.Stepped(match);
        if (Over) Enter(Stage.Result);
    }

    private bool Over => match.State == Phase.Finished && director.Now == Director.View.Ground && director.Shown > 80;

    // What a side does with its buttons, and with it the next order of its bench.
    private Command? Ordered(int side, Command? c)
    {
        if (c is not Command own || own.Call != default || own.Action != Act.None || !orders[side].TryDequeue(out var order)) return c;
        (own.Call, own.Power) = (order.Call, order.Power);
        return own;
    }

    // One tick of the match and everything that listens to it.
    internal void Step(Command? h, Command? a)
    {
        (h, a) = (Ordered(0, h), Ordered(1, a));
        match.Step(h, a);
        Follow(h, a);
    }

    // After every tick that the match has played. Online it may have been played before.
    private void Follow(Command? h, Command? a)
    {
        var actor = match.Players[match.Last];
        if (actor.LastAction == match.Tick && actor.Id == match.Selected[actor.Team])
        {
            // A correction may move the kick by a few ticks. What has been pressed since is not for this ball.
            if (match == known || Math.Abs(match.Tick - kicked) > 12) pads[actor.Team].Played(actor.Contact);
            kicked = match.Tick;
        }
        tape.Record(h, a);
        reel.Tick();
        audio.Tick();
    }
    private int kicked;

    // Ticks for which an online match has stood still, and since the opponent has gone.
    private int stalled, gone;

    // One tick of real time in a match against somebody on another machine.
    internal void Advance(Netplay line, Command command)
    {
        command.Skip |= cut && stage == Stage.Live;
        cut = false;
        line.Advance(Ordered(playing.Seat, checks?.Order(match) ?? command)!.Value);
        if (line.Link == Link.Desynced)
        {
            string file = System.IO.Path.Combine(OS.GetUserDataDir(), $"desync-{System.DateTime.Now:yyyyMMdd-HHmmss}.match");
            line.Evidence!.Save(file);
            GD.PushError($"The two machines came apart by tick {line.Evidence.Tick}. Lab -- replay \"{file}\" plays the match again.");
            Quit("The two machines no longer agreed on the match. It does not count.");
            return;
        }
        checks?.Stepped(match);
        bool over = known.State == Phase.Finished;
        stalled = line.Waiting ? stalled + 1 : 0;
        gone = line.Link == Link.Lost && !over ? gone + 1 : 0;
        hud.Notice = stalled > 30 ? "Waiting for the other player" : gone is > 0 and < 960 ? "The other player has left. The computer plays on for them."
            : line.Link == Link.Greeting ? "Connecting to the other player" : "";
        if (over && Over && stage is Stage.Live or Stage.Paused) Enter(Stage.Result);
    }

    private void Draw(double delta)
    {
        float dt = (float)delta;
        menu.Refresh(dt);
        if (checks is { Drawing: false })
        {
            checks.Frame();
            return;
        }
        audio.Update(delta, commentary.Speaking, stage is Stage.Live or Stage.Intro && match.State is not (Phase.Goal or Phase.Interval));
        commentary.Update(stage == Stage.Paused);
        if (stage != Stage.Paused || match != known)
        {
            StageTime += delta;
            Picture(dt, (float)Engine.GetPhysicsInterpolationFraction());
        }
        checks?.Frame();
    }

    // The moment of the match in the last picture.
    private double drawn;
    private readonly Vector3[] inPlace = new Vector3[Tape.People + 1];

    // Draw one frame. ahead: the fraction of a tick since the last one.
    internal void Picture(float dt, float ahead)
    {
        studio.Open(stage == Stage.Menu);
        if (stage == Stage.Menu)
        {
            Behind(dt);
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
        int receiver = live && match.State == Phase.Play && playing.Ours(match.Last / 11) && match.Carrier == match.Selected[match.Last / 11] ? Target(match.Last / 11) : -1;
        // Bodies move in steps of a sixtieth of a second or less, however few pictures are drawn, so that a boot meets the ball at any rate.
        double gone = director.Moment - drawn;
        int steps = gone is > 0 and < 12 ? (int)Math.Ceiling(gone / 2.2) : 1;
        Picture a = director.Read(director.Moment).A;
        for (int i = 1; i <= steps; i++)
        {
            double moment = director.Moment - gone * (steps - i) / steps;
            (a, var b, float t) = director.Read(moment);
            cast.Show(a, b, t, moment, dt / steps, director.Rate, marks, receiver, live ? tape.Slips : inPlace);
        }
        drawn = director.Moment;
        cast.Mark(match.Crossing && director.Now == Director.View.Box && playing.Ours(match.Last / 11) ? match.Routine.Mark : null);
        Aim(live);
        cast.Line.Show(dt, camera, cast.Ball);
        director.Film(dt, cast, a.Ball, a.Impact);
        cast.Soil(Mathf.Min(match.Minute / 90, 1));
        cast.StepAside(camera.Position);
        var score = (known.Teams[0].Goals, known.Teams[1].Goals);
        if (score != shown) stadium.Show($"{playing.Club(0).Short}  {score.Item1} - {score.Item2}  {playing.Club(1).Short}");
        shown = score;
        stadium.Near(director.Subject);
        stadium.Update(dt, Tension(0), Tension(1), a.Impact, a.Ripple);
        // Behind a scene from earlier they are as they are now.
        stadium.Surge(dt, cast.People[match.Last].Position, match.State == Phase.Goal && !match.OwnGoal && !director.Replaying && director.Age > 200);
        hud.Update(ahead);
    }

    // The captains and the stadium behind the menus.
    private void Behind(float dt)
    {
        bool room = menu.Seen == Menu.Page.Room;
        var shown = room ? online.Meeting : fixture;
        if (dressed != (shown.Teams[0], shown.Teams[1])) Dress(shown);
        stadium.Time = shown.Hour;
        bool met = !room || online.Room?.Theirs != null;
        float subject = studio.Film(cast, camera, (shown.Captain(0), shown.Captain(1)), met || shown.Seat == 0, met || shown.Seat == 1, !menu.Staged, (float)StageTime, dt);
        director.SetFocus(subject);
        stadium.Near(subject);
        stadium.Update(dt, .3f, .3f, default, 9);
    }

    // The marker of a free kick at goal or a penalty, for the person who takes it. With two people at one screen the keeper would see where a penalty
    // is going, so then neither does.
    private void Aim(bool live)
    {
        int team = match.Last / 11;
        bool shown = live && match.Lining && playing.Ours(team) && director.Now == Director.View.Taker && (match.Shooting || !playing.TwoPlayers);
        if (!shown)
        {
            cast.Sight.Hide();
            return;
        }
        var order = match.Routine.Running ? match.Routine.Order : pads[team].Shot;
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
        stadium.Update(dt, .55f, .55f, default, 9);
        hud.IntroTime = t;
        hud.Update(0);
    }

    // 1: under control. 2: next to be controlled.
    private int Mark(int id)
    {
        int team = id / 11;
        if (!playing.Ours(team) || match.State is Phase.Goal or Phase.Interval or Phase.Finished) return 0;
        if (match.Selected[team] == id) return 1;
        bool defending = match.Carrier >= 0 && match.Carrier / 11 != team;
        return defending && match.NextSwitch(team) == id ? 2 : 0;
    }

    private int Target(int team)
    {
        var pad = pads[team];
        return match.PreviewTarget(match.Carrier, pad.Aim, pad.Power, pad.Assist, pad.Meant);
    }

    // How excited the supporters of a side are: their goal or victory, a chance just missed, their own attack. The others hold their breath.
    private float Tension(int team)
    {
        if (match.State == Phase.Goal) return match.ScoringTeam == team ? tape.Vain ? .6f : 1 : 0;
        if (match.State == Phase.Finished) return match.Winner == team ? .9f : match.Winner < 0 ? .3f : .05f;
        if (chance.Team == team && tape.Now - chance.At < 100) return .85f;
        float near = Mathf.Clamp((Mathf.Abs(match.Ball.P.X) - 22) / 26, 0, 1);
        return .12f + (match.Last / 11 == team && match.Ball.P.X * match.Direction(team) > 0 ? .5f : .15f) * near;
    }

    // The latest shot that a goalkeeper saved or that went past, and whose it was.
    private (int Team, int At) chance;
    private void Gasp(Incident e)
    {
        if (e.Kind is Moment.Miss or Moment.Save) chance = (e.Kind == Moment.Miss ? e.Player / 11 : 1 - e.Player / 11, tape.Now);
    }
}
