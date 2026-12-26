using Godot;
using FootballSim;
using System;
using System.Linq;
using System.Collections.Generic;

// Runs that test the game instead of being played. They are chosen after "--" on Godot's command line.
internal abstract class Checks(Game game)
{
    protected readonly Game Game = game;
    // Whether the game steps the match and draws by itself.
    public virtual bool Stepping => true;
    public virtual bool Drawing => true;
    public virtual Command? Order(Match match) => null;
    public virtual void Stepped(Match match) { }
    public virtual void Frame() { }

    public static Checks? Create(Game game)
    {
        if (Game.Option("--smoke") != null) return new Smoke(game);
        if (Game.Option("--stills") is string views) return new Stills(game, views);
        if (Game.Option("--cost") is string when) return new Cost(game, when);
        if (Game.Option("--film") is string move) return new Film(game, move);
        if (Game.Option("--bones") is string span) return new Bones(game, span);
        if (Game.Option("--scenarios") != null) return new Scenarios(game);
        if (Game.Option("--meet") is string who) return new Meet(game, who);
        return null;
    }

    protected void Finish(bool passed)
    {
        foreach (string error in Game.Errors!.Seen) GD.Print($"FAIL {error}");
        // The game has to close while the workers still have plenty to do, as they do when shaders compile: see Closing in Game.cs. If it cannot, the run never ends.
        for (int i = 0; i < 64; i++) WorkerThreadPool.AddTask(Callable.From(() => System.Threading.Thread.Sleep(4)), false, "Busy");
        Game.Leave(passed && Game.Errors.Seen.IsEmpty ? 0 : 1);
    }

    // The buttons held down from now on, on a side of the keyboard or on a gamepad.
    private Button[] down = [];
    protected void Hold(Controls side, params Button[] held)
    {
        bool pad = Controls.Pretended != null;
        foreach (var b in down.Except(held)) Press(side, b, false, pad);
        foreach (var b in held.Except(down)) Press(side, b, true, pad);
        Input.FlushBufferedEvents();
        down = held;
    }

    private static void Press(Controls side, Button b, bool on, bool pad)
    {
        float full = on ? 1 : 0;
        Input.ParseInputEvent(!pad ? new InputEventKey { Keycode = side.Bindings[(int)b], Pressed = on } : b switch
        {
            Button.Sprint => Stick(JoyAxis.TriggerRight, full),
            Button.Shield => Stick(JoyAxis.TriggerLeft, full),
            Button.Up => Stick(JoyAxis.LeftY, -full),
            Button.Down => Stick(JoyAxis.LeftY, full),
            Button.Left => Stick(JoyAxis.LeftX, -full),
            Button.Right => Stick(JoyAxis.LeftX, full),
            Button.LookUp => Stick(JoyAxis.RightY, -full),
            Button.LookDown => Stick(JoyAxis.RightY, full),
            Button.LookLeft => Stick(JoyAxis.RightX, -full),
            Button.LookRight => Stick(JoyAxis.RightX, full),
            _ => new InputEventJoypadButton { ButtonIndex = Controls.OnPad(b), Pressed = on }
        });
        static InputEvent Stick(JoyAxis axis, float value) => new InputEventJoypadMotion { Axis = axis, AxisValue = value };
    }
}

// What the engine or the game reports as an error during a check. It fails the check even if the game went on as if nothing had happened.
internal sealed partial class Errors : Logger
{
    // The engine reports from any of its threads.
    public readonly System.Collections.Concurrent.ConcurrentQueue<string> Seen = [];

    public override void _LogError(string function, string file, int line, string code, string rationale, bool editorNotify, int errorType, Godot.Collections.Array<ScriptBacktrace> backtraces)
    {
        if ((ErrorType)errorType != ErrorType.Warning) Seen.Enqueue($"{(rationale == "" ? code : rationale)} ({function}, {file}:{line})");
    }
}

// --smoke: the menu, a pass from real key presses, then a goal, its celebration and both replays.
internal sealed class Smoke : Checks
{
    // Ticks at which the staged shot starts and the results are checked.
    private const int Shot = 430, End = Shot + Match.GoalBreak + 260;
    private readonly HashSet<Director.View> views = [];
    private Vector3? restLeft, restRight;
    private float stride, lowest = 9;
    private int score;
    // How long each picture took, in ms. Without a window and at a fixed rate nothing waits, so this is the processor's work alone.
    private readonly List<double> work = [];
    private ulong last;

    public Smoke(Game game) : base(game)
    {
        game.audio.Stop();
        // From the first page to a match in two presses.
        game.menu.Input(Key.Enter, JoyButton.Invalid);
        game.menu.Input(Key.Enter, JoyButton.Invalid);
        if (game.stage != Game.Stage.Intro) throw new InvalidOperationException("Kick off does not start the match");
        game.Enter(Game.Stage.Live);
    }

    public override Command? Order(Match match)
    {
        if (match.Tick is 360 or 366) Input.ParseInputEvent(new InputEventKey { Keycode = Game.home.Bindings[(int)Button.Pass], Pressed = match.Tick == 360 });
        Input.FlushBufferedEvents();
        var order = Game.home.Read(false, match);
        if (match.Tick is >= 239 and < Shot) (order.Move, order.Sprint) = (System.Numerics.Vector2.UnitX, true);
        return order;
    }

    public override void Stepped(Match match)
    {
        if (match.Tick == Shot)
        {
            match.Ball = new Ball { P = new(44, 0), H = .3f, Velocity = new(24, 0) };
            match.Players[11].P = new(46, 7);
        }
        score = Math.Max(score, match.Teams[0].Goals);
        if (match.Tick < End) return;
        bool ok = match.Teams[0].Attempts > 0 && score > 0 && Game.tape.NetHit && stride > .1f && lowest > .03f && match.State is Phase.Play or Phase.KickOff
            && views.IsSupersetOf([Director.View.Play, Director.View.Scorer, Director.View.HighReplay, Director.View.LowReplay]);
        GD.Print($"Smoke tick {match.Tick}, passes {match.Teams[0].Attempts}, goals {score}, net hit {Game.tape.NetHit}, boot travel {stride:F3} m, lowest ankle {lowest:F3} m, pictures {string.Join(", ", views)}, state {match.State}");
        work.Sort();
        GD.Print($"The processor needs {work.Average():F1} ms a picture, {work[work.Count * 99 / 100]:F1} ms for the slowest in a hundred");
        Finish(ok);
    }

    public override void Frame()
    {
        views.Add(Game.director.Now);
        ulong now = Time.GetTicksUsec();
        if (last > 0) work.Add((now - last) / 1000.0);
        last = now;
        if (Game.match.Tick is <= 12 or >= Shot) return;
        var runner = Game.cast.People[9];
        Vector3 left = runner.BodyLocal(0), right = runner.BodyLocal(1);
        restLeft ??= left;
        restRight ??= right;
        stride = Mathf.Max(stride, Mathf.Max(left.DistanceTo(restLeft.Value), right.DistanceTo(restRight.Value)));
        lowest = Mathf.Min(lowest, runner.LowestAnkle());
    }
}

// --meet=host:CODE on one machine and --meet=guest:CODE on another: the two find each other at Epic Online Services and play a whole match with
// random buttons. --leave=N lets this side leave after N ticks. The other one, started with --alone, then has to finish against the computer.
internal sealed class Meet : Checks
{
    private const double Patience = 600;
    private readonly bool host;
    private readonly string code;
    private readonly int leave = Game.Option("--leave") is string ticks ? int.Parse(ticks) : int.MaxValue;
    private readonly Monkey hands;
    private readonly ulong begun = Time.GetTicksMsec();
    private Netplay? line;
    private int waits, tries;
    private double frames, slowest, trip;

    public Meet(Game game, string who) : base(game)
    {
        (host, code) = (who.StartsWith("host"), who[(who.IndexOf(':') + 1)..]);
        hands = new(host ? 1 : 2);
        game.audio.Stop();
        game.Enter(Game.Stage.Menu, Menu.Page.Online);
    }

    private double Elapsed => (Time.GetTicksMsec() - begun) / 1000.0;

    public override Command? Order(Match match) => hands.Next();

    public override void Stepped(Match match)
    {
        // The first tick can come before the first picture.
        var line = Game.online.Line!;
        if (line.Waiting) waits++;
        trip = Math.Max(trip, line.Trip);
        if (match.Tick != leave) return;
        GD.Print($"PASS left on purpose at tick {match.Tick}");
        Game.online.Leave();
        Finish(true);
    }

    public override void Frame()
    {
        var online = Game.online;
        frames++;
        if (line == null)
        {
            if (online.Line?.World != null)
            {
                line = online.Line;
                GD.Print($"PASS the match begins after {Elapsed:F0} s: {Game.playing.Club(0).Name} against {Game.playing.Club(1).Name}, this side has team {line.Team + 1}");
                frames = 0;
            }
            else if (Elapsed > Patience) End(false, $"nobody came. {online.Status}");
            // The other one may not have opened the match yet.
            else if (!online.Busy && Elapsed > tries * 3)
            {
                if (online.Trouble.StartsWith("This build")) { End(false, online.Trouble); return; }
                if (online.Trouble != "") GD.Print($"     {online.Trouble}");
                tries = (int)(Elapsed / 3) + 1;
                if (host) online.Open(code); else online.Join(code);
                if (online.Busy) Game.menu.Open(Menu.Page.Room);
            }
            // As soon as the other one's team is there, ready by the button for it.
            else if (online.Room is { Theirs: not null, Ready: false }) Game.menu.Input(Key.None, JoyButton.Start);
            return;
        }
        slowest = Math.Max(slowest, Performance.GetMonitor(Performance.Monitor.TimeProcess) * 1000);
        if (Game.stage == Game.Stage.Menu) End(false, online.Status);
        else if (Game.stage == Game.Stage.Result && leave < int.MaxValue) End(false, $"the match was over before tick {leave}");
        else if (Game.stage == Game.Stage.Result)
        {
            var end = line.Settled!;
            End(line.Link == (Game.Option("--alone") == null ? Link.Playing : Link.Lost), $"{line.Link} at the last whistle, {end.Teams[0].Goals} - {end.Teams[1].Goals}, checksum {end.Checksum():x8} at tick {end.Tick}, "
                + $"{line.Rollbacks} corrections of {line.Replayed / Math.Max(1.0, line.Rollbacks):F1} ticks, at most {trip * 1000:F0} ms there and back, stood still for {waits / 120.0:F1} s, "
                + $"the slowest frame took {slowest:F1} ms");
        }
    }

    private void End(bool passed, string what)
    {
        GD.Print($"{(passed ? "PASS" : "FAIL")} {what}");
        Game.online.Leave();
        Finish(passed);
    }
}

// --cost=TICK or --cost=goal: how long this machine takes for one picture of the match at that tick, or of the scorer as he celebrates the first goal, at each
// quality, and what it drew. With --parts it also leaves out one thing after the other.
internal sealed class Cost : Checks
{
    private const int Warm = 4, Pictures = 9, Celebrating = 330;
    private readonly List<(int Quality, string Name, Action Without)> runs = [];
    private readonly List<double> graphics = [], ours = [];
    private readonly System.Diagnostics.Stopwatch clock = new();
    private int run, frame;

    public Cost(Game game, string when) : base(game)
    {
        Stills.Choose(game);
        game.Prepare(5);
        bool scored = false;
        game.match.Happened += e => scored |= e.Kind == Moment.Goal;
        if (!int.TryParse(when, out int until))
        {
            while (!scored) game.Step(null, null);
            until = game.match.Tick + Celebrating;
        }
        game.Enter(Game.Stage.Live);
        while (game.match.Tick < until)
        {
            game.Step(null, null);
            // The director follows the story of a goal from picture to picture.
            if (scored) game.Picture(1 / 120f, 0);
        }
        RenderingServer.ViewportSetMeasureRenderTime(game.GetViewport().GetViewportRid(), true);
        for (int quality = 0; quality <= (Game.Option("--upto") is string most ? int.Parse(most) : 2); quality++)
        {
            runs.Add((quality, "everything", () => { }));
            if (Game.Option("--parts") == null) continue;
            foreach (var (name, without) in game.Parts(quality)) runs.Add((quality, "without " + name, without));
        }
    }

    public override bool Stepping => false;
    public override bool Drawing => false;

    public override void Frame()
    {
        var view = Game.GetViewport().GetViewportRid();
        if (frame > Warm) graphics.Add(RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) + RenderingServer.ViewportGetMeasuredRenderTimeGpu(view));
        if (frame > Warm + Pictures)
        {
            GD.Print($"{Settings.Qualities[runs[run].Quality],-7} {runs[run].Name,-28} {Middle(graphics),7:F1} ms, of ours {Middle(ours):F2} ms, "
                + $"{RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} draws, {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame) / 1e6:F2} million triangles");
            Game.GetViewport().GetTexture().GetImage().SavePng($"user://cost-{run}.png");
            (frame, run) = (0, run + 1);
            graphics.Clear();
            ours.Clear();
        }
        if (run == runs.Count)
        {
            float Of(RenderingServer.RenderingInfo what) => RenderingServer.GetRenderingInfo(what) / 1e6f;
            GD.Print($"Memory: graphics {Of(RenderingServer.RenderingInfo.VideoMemUsed):F0} MB, of it textures {Of(RenderingServer.RenderingInfo.TextureMemUsed):F0} and buffers "
                + $"{Of(RenderingServer.RenderingInfo.BufferMemUsed):F0}; the engine {OS.GetStaticMemoryUsage() / 1e6:F0}, the code {GC.GetTotalMemory(true) / 1e6:F0}, the process {System.Environment.WorkingSet / 1e6:F0}");
            Finish(true);
            return;
        }
        if (frame++ == 0)
        {
            Game.settings.Quality.Value = runs[run].Quality;
            Game.Apply();
            runs[run].Without();
        }
        clock.Restart();
        Game.Picture(1 / 60f, 0);
        ours.Add(clock.Elapsed.TotalMilliseconds);
    }

    private static double Middle(List<double> values) => values.Order().ElementAt(values.Count / 2);
}

// --stills=VIEW:TICK[,VIEW:TICK...]: pictures of a CPU match, saved to the user data folder as still-VIEW-TICK.png.
// --flat leaves the stadium out, so that menus and graphics are there in a second. --studio leaves only the stands and the goals out. --pad names the buttons of a gamepad.
// --size=480x560 draws smaller pictures, which without a graphics card is much quicker.
// The views model, legs, hands, head, front, profile, eyes, joy (the head with a cheering face) and rear show one person alone, chosen by the tick: 0 to 24. --clubs=2,3 picks the clubs.
// --look=-30,20,0 turns their eyes and head so many degrees to the right and up, and a 1 at the end shuts the lids.
// --hour=0, 1 or 2 plays it in the afternoon, evening or at night. --camera=0 to 3 chooses the camera that follows play, --quality=0 to 2 how much is drawn.
//   home, menu, settings, keys, credits, online, pause, ask: the menus     room: the break before an online match, TICK is a step from 0 to 7
//      squad: the home squad with player TICK chosen     intro: TICK is hundredths of a second into the opening scenes
//   live: the television picture         cam: the same without graphics
//   goal, card, corner, freekick, half:  the first such incident of the match, plus TICK ticks
//   wall, cross, spot, shootout:         a staged free kick at goal, wide free kick, penalty or shootout, plus TICK ticks
//   body, face, back, side, keeper:      close to the player on the ball, or to the home keeper
//   someone:                             close to somebody by chance a while later in the same match, or 60 ticks later from TICK 100 on
internal sealed class Stills : Checks
{
    private readonly List<(string View, int Tick)> views = [];
    private int now, settle, chosen;
    private float angle, near;
    private Moment waiting;

    public Stills(Game game, string list) : base(game)
    {
        foreach (string part in list.Split(','))
        {
            var pair = part.Split(':');
            views.Add((pair[0], pair.Length > 1 ? int.Parse(pair[1]) : 0));
        }
        Choose(game);
        game.GetViewport().Disable3D = Game.Option("--flat") != null;
        if (Game.Option("--size")?.Split('x') is [var wide, var high]) game.GetWindow().Size = new(int.Parse(wide), int.Parse(high));
        if (Game.Option("--studio") != null) game.stadium.Empty();
        if (Game.Option("--pad") != null) Prompts.Pad = true;
        game.Prepare();
        RenderingServer.ViewportSetMeasureRenderTime(game.GetViewport().GetViewportRid(), true);
    }

    // The light and the clubs that the command line asks for.
    public static void Choose(Game game)
    {
        if (int.TryParse(Game.Option("--hour"), out int hour)) game.fixture.Hour = hour;
        if (Game.Option("--clubs") is string clubs) (game.fixture.Teams[0], game.fixture.Teams[1]) = (Lineup.Of(clubs[0] - '0'), Lineup.Of(clubs[2] - '0'));
        if (int.TryParse(Game.Option("--camera"), out int camera))
        {
            game.settings.Camera.Value = camera;
            game.Apply();
        }
        if (int.TryParse(Game.Option("--quality"), out int quality))
        {
            game.settings.Quality.Value = quality;
            game.Apply();
        }
        game.audio.Stop();
    }

    public override bool Stepping => false;
    public override bool Drawing => false;

    public override void Frame()
    {
        if (settle == 0)
        {
            if (now >= views.Count)
            {
                Finish(true);
                return;
            }
            Arrange(views[now].View, views[now].Tick);
            settle = 3;
        }
        else if (--settle == 0)
        {
            var (view, tick) = views[now++];
            string path = System.IO.Path.Combine(OS.GetUserDataDir(), $"still-{view}-{tick}.png");
            Game.GetViewport().GetTexture().GetImage().SavePng(path);
            ulong triangles = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame), draws = RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame);
            GD.Print($"{path}  tick {Game.match.Tick}  {Game.match.State}  {Game.director.Now}  {triangles / 1e6:0.00} million triangles in {draws} draws, {RenderingServer.ViewportGetMeasuredRenderTimeGpu(Game.GetViewport().GetViewportRid()):0} ms");
        }
        if (settle > 0) Show(views[now].View, views[now].Tick);
    }

    // The break before an online match, against a friend who sits in this process, one step after the other.
    private void Break(int step)
    {
        var (online, friend) = (Game.online, new Scenarios.Opponent { Team = Lineup.Of(1) });
        online.Close();
        online.Reach = () => new Lobby(friend.Service.Player("we", friend.Wan.End(0)));
        if (step == 7) Game.fixture.Half = 0;
        void Pass(int ticks) { for (int i = 0; i < ticks; i++) { friend.Tick(); online.Tick(); Game.menu.Refresh(); } }
        Game.Enter(Game.Stage.Menu);
        Game.menu.Enter(Menu.Page.Online);
        if (step == 0)
        {
            // Looking for a match, which takes a second.
            online.Join("KRT47");
            Game.menu.Enter(Menu.Page.Room);
            Pass(20);
            return;
        }
        online.Open("KRT47");
        Game.menu.Enter(Menu.Page.Room);
        Pass(200);
        if (step == 1) return;
        friend.Lobby.Join("KRT47");
        Pass(300);
        // 2: both are editing. 3: he is ready while we look at our squad. 4: he is ready. 5: we are, and he is not.
        friend.Ready = step is 3 or 4;
        if (step == 3) Game.menu.Squad(0);
        if (step == 5) online.Room!.Say(true);
        // 6: he has gone.
        if (step == 6) friend.Leave();
        Pass(120);
        if (step < 7) return;
        // 7: after the match, which he wants to play again.
        friend.Ready = true;
        online.Room!.Say(true);
        while (online.Line == null) Pass(1);
        Game.tape.Foresight.Blind = true;
        for (int i = 0; i < 200000 && Game.stage != Game.Stage.Result; i++)
        {
            friend.Tick();
            Game.Advance(online.Line, default);
            if (i % 60 == 0) Game.Picture(.5f, 0);
        }
        friend.Again(false);
        for (int i = 0; i < 60; i++) { friend.Tick(); Game.Advance(online.Line, default); }
    }

    private void Arrange(string view, int tick)
    {
        if (view is "model" or "head" or "front" or "profile" or "joy" or "eyes" or "rear" or "legs" or "hands" or "signs" or "party")
        {
            // tick is the number of the person here: 0 to 10 at home, 11 to 21 away, then the officials.
            Game.Enter(Game.Stage.Live);
            Game.cast.Dress(Game.fixture);
            return;
        }
        if (view == "room")
        {
            Break(tick);
            return;
        }
        if (view is "home" or "menu" or "settings" or "keys" or "credits" or "squad" or "online" or "ask")
        {
            Game.Enter(Game.Stage.Menu);
            if (view == "menu") Game.menu.Enter(Menu.Page.Setup);
            if (view == "settings") Game.menu.Open(Menu.Page.Settings);
            if (view == "keys") Game.menu.Open(Menu.Page.Keys);
            if (view == "credits") Game.menu.Open(Menu.Page.Credits);
            if (view == "online") Game.menu.Open(Menu.Page.Online);
            if (view == "ask") Game.menu.Leave();
            // The cursor on another row than the first.
            if (tick > 0 && view != "squad") Game.menu.Hover(tick);
            if (view == "squad")
            {
                Game.menu.Open(Menu.Page.Squad);
                Game.menu.Hover(tick);
            }
            return;
        }
        Game.Enter(view == "intro" ? Game.Stage.Intro : Game.Stage.Live);
        if (view == "intro") return;
        int until = tick;
        if (view == "someone")
        {
            var chance = new Random(tick);
            until = Game.match.Tick + (tick < 100 ? chance.Next(900, 2600) : 60);
            int team = chance.Next(2);
            chosen = (Game.match.State == Phase.Goal ? Game.match.ScoringTeam : team) * 11 + chance.Next(11);
            (angle, near) = (chance.NextSingle() * Mathf.Tau, 1.2f + 1.6f * chance.NextSingle());
            // Or else --who, as a replay sees him.
            if (Game.Option("--who") is string who) (chosen, angle, near, until) = (int.Parse(who.Split(',')[now]), .45f, 4.6f, tick);
        }
        waiting = view switch { "goal" => Moment.Goal, "card" => Moment.Yellow, "corner" => Moment.Corner, "freekick" => Moment.Foul, "half" => Moment.HalfTime, "full" => Moment.FullTime, _ => Moment.KickOff };
        if (waiting != Moment.KickOff) Game.Prepare();
        var match = Game.match;
        var staged = view switch { "wall" or "cross" => Phase.FreeKick, "spot" => Phase.Penalty, "shootout" => Phase.Shootout, _ => Phase.Play };
        if (staged != Phase.Play)
        {
            while (match.Tick < 1500 || match.State != Phase.Play) Step(false);
            match.Stage(staged, 0, new(match.Direction(0) * (view == "cross" ? 36 : 30), view == "cross" ? 24 : 5));
            until = match.Tick + tick;
        }
        if (waiting != Moment.KickOff)
        {
            bool found = false;
            match.Happened += e => found |= e.Kind == waiting || waiting == Moment.Yellow && e.Kind == Moment.Red;
            while (!found && match.State != Phase.Finished) Step(false);
            until = match.Tick + tick;
        }
        // The last moments are drawn as well, so that poses and cameras have settled.
        while (match.Tick < until && (match.State != Phase.Finished || waiting == Moment.FullTime && until-- > 0)) Step(match.Tick > until - 60);
        if (view == "pause") Game.Enter(Game.Stage.Paused);

        void Step(bool draw)
        {
            Game.Step(null, null);
            Game.director.Cue(0);
            if (draw) Game.Picture(1 / 120f, 0);
        }
    }

    // Side by side, after so many hundredths of a second: every sign that somebody gives with his arms, or the scorers who each celebrate in their own way.
    private void Row(bool party, int hundredths)
    {
        var signs = Enum.GetValues<Gesture>().Where(g => g is not (Gesture.None or Gesture.Sit or Gesture.Flag)).ToArray();
        int many = party ? 6 : signs.Length;
        Game.hud.Shown = false;
        for (float t = 0; t <= hundredths / 100f; t += 1 / 60f)
            Game.cast.Stage(i => i >= many ? BodyFrame.Standing(new(0, 0, 300), 0) with { Hidden = true }
                : BodyFrame.Standing(new((i - (many - 1) / 2f) * (party ? 1.7f : 1.05f), 0, 0), Mathf.Pi - .25f) with
                { Gesture = party ? Gesture.None : signs[i], Cheer = party ? t : -1, Party = party ? i : -1, Speed = party && t < 2.1f ? 6 : 0, Stride = party && t < 2.1f ? t * 9 % Mathf.Tau : 0 }, new(0, 0, 200), t);
        Game.director.SetFocus(0);
        Game.camera.Position = new(0, 1.5f, party ? 10.5f : 12.5f);
        Game.camera.LookAt(new Vector3(0, party ? 1.15f : 1, 0));
        Game.camera.Fov = 32;
    }

    private void Show(string view, int tick)
    {
        // In the menus everything has had time to move to its place, and elsewhere they are gone.
        Game.menu.Refresh(1);
        if (view is "model" or "head" or "front" or "profile" or "joy" or "eyes" or "rear" or "legs" or "hands")
        {
            Game.hud.Shown = false;
            bool face = view is "head" or "front" or "profile" or "joy" or "eyes";
            Game.director.SetFocus(face ? 2.4f : view == "legs" ? 2 : view == "hands" ? .9f : 4.2f);
            Game.stadium.Near(Game.director.Subject);
            var hidden = BodyFrame.Standing(new(0, 0, 300), 0) with { Hidden = true };
            // The scorer's face, while his arms stay out of the way.
            float cheer = view == "joy" ? 2 : -1;
            // Eyes and head to the right and up, and lids shut as when heading.
            float[] look = [.. (Game.Option("--look") ?? "0,0,0").Split(',').Select(a => Mathf.DegToRad(float.Parse(a)))];
            Game.cast.Stage(i => i == tick ? BodyFrame.Standing(Vector3.Zero, Mathf.Pi + view switch { "rear" => Mathf.Pi - .35f, "profile" => -1.40f, "front" or "eyes" => -Mathf.DegToRad(float.Parse(Game.Option("--turn") ?? "0")), _ => -.55f }) with { Cheer = cheer, Speed = cheer > 0 ? 1.6f : 0, Gaze = look[0], Nod = look[1], Contact = look[2] > 0 ? Touch.Header : Touch.None, Age = .02f } : hidden, new(-.5f, .11f, .1f), .5f);
            if (face)
            {
                // Level with his eyes, however tall he is, and in front of the middle of his head.
                var man = Game.cast.People[tick];
                var middle = man.Head + man.Forward * (view == "eyes" ? .08f : .03f) + Vector3.Up * .04f;
                Game.camera.Position = middle + Vector3.Back * 2.4f;
                Game.camera.LookAt(middle);
                Game.camera.Fov = view == "eyes" ? 1.8f : 9.6f;
                return;
            }
            Game.camera.Position = view switch { "legs" => new(0, .75f, 2), "hands" => new(.30f, .95f, 1.05f), _ => new(0, 1.15f, 4.2f) };
            Game.camera.LookAt(new Vector3(view == "hands" ? .24f : 0, view == "hands" ? .88f : view == "legs" ? .55f : .95f, 0));
            Game.camera.Fov = 29;
            return;
        }
        if (view is "signs" or "party")
        {
            Row(view == "party", tick);
            return;
        }
        if (view == "intro") Game.StageTime = tick / 100.0;
        bool menu = Game.stage == Game.Stage.Menu;
        // The coach has to come to rest first: the last two figures of the tick are twentieths of a second.
        for (int i = 0; view == "coach" && i < tick % 100; i++) Game.cast.Line.Show(.05f, Game.camera, Game.cast.Ball);
        if (view is not "pause") Game.Picture(menu ? 1 : view == "intro" ? 0 : 1e-5f, 0);
        if (view is not ("body" or "face" or "back" or "side" or "keeper" or "someone" or "coach"))
        {
            if (view == "cam") Game.hud.Shown = false;
            return;
        }
        Game.hud.Shown = false;
        Game.director.SetFocus(0);
        var who = view == "coach" ? Game.cast.Line.Coach(Game.match.State == Phase.Goal ? Game.match.ScoringTeam : 0) : Game.cast.People[view == "keeper" ? 0 : view == "someone" ? chosen : Game.match.Last];
        var side = who.Forward.Cross(Vector3.Up);
        (Vector3 at, float height, float fov) = view switch
        {
            "face" => (who.Forward * 1.15f + side * .25f, 1.68f, 26),
            "back" => (who.Forward * -3 + side * .9f, 1.7f, 36),
            "side" => (side * 3.6f, 1.05f, 38),
            "someone" => (who.Forward.Rotated(Vector3.Up, angle) * near, 1.55f, near > 3 ? 11 : 44),
            _ => (who.Forward * 3.2f + side * 1.1f, 1.25f, 36)
        };
        if (view == "someone" && near > 3)
        {
            // As a replay sees him: his face, from a little to the side.
            Game.camera.Position = who.Head + who.Facing.Rotated(Vector3.Up, angle) * near + Vector3.Up * .1f;
            Game.camera.LookAt(who.Head + Vector3.Down * .02f);
            Game.camera.Fov = 9;
            return;
        }
        Game.camera.Position = who.Position + at + Vector3.Up * height;
        Game.camera.LookAt(who.Position + Vector3.Up * (view == "face" ? 1.62f : view == "someone" ? near > 3 ? 1.52f : .75f + .7f / near : .95f));
        Game.camera.Fov = fov;
    }
}

// --bones=FROM:TO: writes where every joint of the 22 players and the ball are, sixty times a second from one tick of a match to another. tools/motion.py draws and
// measures them, which takes seconds instead of the hours of a film.
internal sealed class Bones(Game game, string span) : Checks(game)
{
    public override bool Stepping => false;
    public override bool Drawing => false;

    public override void Frame()
    {
        int from = int.Parse(span.Split(':')[0]), to = int.Parse(span.Split(':')[1]);
        Stills.Choose(Game);
        Game.Prepare();
        Game.Enter(Game.Stage.Live);
        while (Game.match.Tick < from - 60) Game.Step(null, null);
        using var file = FileAccess.Open("user://bones.bin", FileAccess.ModeFlags.Write);
        while (Game.match.Tick < to && Game.match.State != Phase.Finished)
        {
            Game.Step(null, null);
            if (Game.match.Tick % 2 == 1) continue;
            Game.Picture(1 / 60f, 0);
            if (Game.match.Tick < from) continue;
            for (int i = 0; i < 22; i++)
                for (int b = 0; b < Bone.Count; b++) Put(Game.cast.People[i].Place(b));
            Put(Game.cast.Ball);
            var bodies = Game.tape.Read(Game.tape.Now).A.Bodies;
            for (int i = 0; i < 22; i++)
            {
                file.StoreFloat(bodies[i].Speed);
                file.StoreFloat((int)bodies[i].Contact + (bodies[i].Contact != Touch.None ? 0 : bodies[i].Fall is >= 0 and < 2 ? 100 : 0));
            }
        }
        Finish(true);
        void Put(Vector3 v) { file.StoreFloat(v.X); file.StoreFloat(v.Y); file.StoreFloat(v.Z); }
    }
}

// --film=MOVE[:N],MOVE[:N]...: every picture of the Nth such move of a CPU match, saved to the user data folder as film-MOVE-N-0001.png and so on.
// MOVE is a kick (pass, through, loft, cross, shot, clear), power (a power shot), header, save, dive, catch (in a dive), chest, block, stab, slide, duel, fall, stumble, cheer, goal, touch, start, stop, turn, run or a tick.
// Or else one of the kicks that somebody at the keyboard takes, with everything on the screen: freekick, penalty or powershot.
// --fps=30, 60 or 120 (60)     --from=side, front, back or television (side)     --before=1.0 --after=1.2 seconds     --alone hides everybody else     --seed, --clubs, --hour as for --stills
internal sealed class Film : Checks
{
    private sealed record Take(string Name, int Number)
    {
        public int Found, Tick = int.MaxValue, Who;
        public Vector3 Spot, Ahead;
        public bool Played => Keys.ContainsKey(Name);
    }

    // Which keys are held from when to when, in ticks after the taker is ready.
    private static readonly Dictionary<string, (int From, int To, Button Key)[]> Keys = new()
    {
        ["freekick"] = [(20, 90, Button.Right), (100, 150, Button.Left), (170, 192, Button.Shoot)],
        ["penalty"] = [(60, 86, Button.Shoot), (70, 260, Button.Up), (70, 260, Button.Left)],
        ["powershot"] = [(0, 190, Button.Right), (0, 130, Button.Sprint), (142, 184, Button.Up), (138, 176, Button.Switch), (138, 176, Button.Press), (142, 170, Button.Shoot)]
    };
    private int ready;

    // What the person at the keyboard does at this tick of a take.
    private Command? Hands()
    {
        var take = takes[now];
        if (!take.Played) return null;
        if (take.Name != "freekick" || Game.match.Placed) ready++;
        Hold(Game.home, [.. Keys[take.Name].Where(k => ready >= k.From && ready < k.To).Select(k => k.Key)]);
        return Game.home.Read(false, Game.match, Game.director.Steer);
    }

    private readonly Take[] takes;
    private readonly string from = Game.Option("--from") ?? "side";
    private readonly int fps = int.Parse(Game.Option("--fps") ?? "60"),
        before = (int)(120 * float.Parse(Game.Option("--before") ?? "1.0")), after = (int)(120 * float.Parse(Game.Option("--after") ?? "1.2"));
    private readonly bool alone = Game.Option("--alone") != null;
    private int now, saved = -1;

    public Film(Game game, string moves) : base(game)
    {
        takes = [.. moves.ToLowerInvariant().Split(',').Select(m => m.Split(':')).Select(m => new Take(m[0], m.Length > 1 ? int.Parse(m[1]) : 1))];
        Stills.Choose(game);
        Restart();
        while (takes.Any(t => !t.Played && t.Found < t.Number) && game.match.State != Phase.Finished)
        {
            game.Step(null, null);
            foreach (var take in takes)
                for (int i = 0; i < 22 && !take.Played && take.Found < take.Number; i++)
                {
                    if (!(int.TryParse(take.Name, out int tick) ? game.match.Tick == tick && i == game.match.Last : Starts(take.Name, i)) || ++take.Found < take.Number) continue;
                    var body = game.tape.Read(game.tape.Now).A.Bodies[i];
                    (take.Who, take.Tick, take.Spot, take.Ahead) = (i, game.match.Tick, body.Position, new Vector3(-Mathf.Sin(body.Heading), 0, -Mathf.Cos(body.Heading)));
                    GD.Print($"{take.Name} {take.Number}: player {i}, tick {take.Tick}, {body.Speed:F1} m/s");
                }
        }
        takes = [.. takes.Where(t => t.Played || t.Tick < int.MaxValue).OrderBy(t => t.Tick)];
        if (from != "television")
        {
            game.stadium.Detail = 0;
            game.camera.CullMask &= ~Stadium.Bowl;
        }
        Restart();
        if (takes.Length > 0) Wind();
    }

    private void Restart()
    {
        Game.Prepare();
        Game.Enter(Game.Stage.Live);
        Game.tape.Foresight.Blind = true;
    }

    // Play on, or once more from the start, to where the next take begins. The poses settle over half a second before the first picture.
    private void Wind()
    {
        saved = -1;
        if (takes[now].Played)
        {
            Restart();
            var match = Game.match;
            while (match.State != Phase.Play) match.Step(null, null);
            ready = 0;
            if (takes[now].Name == "powershot") Break(match);
            else match.Stage(takes[now].Name == "penalty" ? Phase.Penalty : Phase.FreeKick, 0, new(31, 7));
            for (int i = 0; i < 60 || takes[now].Name == "freekick" && !match.Placed; i++)
            {
                Game.Step(default(Command), null);
                Game.Picture(1 / 120f, 0);
            }
            takes[now].Tick = match.Tick;
            return;
        }
        int first = takes[now].Tick - before;
        if (Game.match.Tick > first - 80) Restart();
        // The tape needs only the last seconds before it.
        while (Game.match.Tick < first - 400) Game.match.Step(null, null);
        while (Game.match.Tick < first)
        {
            Game.tape.Foresight.Blind = Game.match.Tick < first - 80;
            Game.Step(null, null);
            if (Game.match.Tick > first - 60) Game.Picture(1 / 120f, 0);
        }
    }

    // A forward away on his own, with everybody but the goalkeeper behind him.
    private static void Break(Match match)
    {
        foreach (var p in match.Players)
            if (!p.Keeper) (p.P, p.Velocity) = (new(Math.Min(p.P.X, 8), p.P.Y), default);
        match.Players[9].P = new(22, -3);
        match.Ball = new Ball { P = new(22.5f, -3), H = MathGame.R };
        match.GiveBall(9);
    }

    public override bool Stepping => false;
    public override bool Drawing => false;

    // Whether a move begins at the latest tick.
    private bool Starts(string name, int i)
    {
        var tape = Game.tape;
        BodyFrame b = tape.Read(tape.Now).A.Bodies[i], old = tape.Read(tape.Now - 48).A.Bodies[i], just = tape.Read(tape.Now - 1).A.Bodies[i];
        bool now = b.Age == 0;
        // Course and speed six tenths of a second ago, against now and a tick ago.
        var then = tape.Read(tape.Now - 72).A.Bodies[i];
        bool Turned(BodyFrame x) => x.Speed > 2.5f && then.Speed > 2.5f && Mathf.Abs(Mathf.AngleDifference(then.Course, x.Course)) > 1.6f;
        return name switch
        {
            "header" => now && b.Contact == Touch.Header,
            "save" => now && b.Contact == Touch.Save,
            "dive" => now && b.Contact == Touch.Save && b.Dive != 0,
            "catch" => b.Keeper && b.Holding && !just.Holding && b.Dive != 0,
            "chest" => now && b.Contact == Touch.Chest,
            "block" => now && b.Contact == Touch.Block,
            "stab" => now && b.Contact is Touch.Tackle or Touch.Block && !b.Slide,
            "slide" => now && b.Contact == Touch.Tackle && b.Slide,
            "duel" => b.Brace.Length() > .5f && old.Brace.Length() < .1f && just.Brace.Length() <= .5f && b.Speed > 2.5f,
            "fall" => b.Fall < .004f,
            "stumble" => b.Stumble < .004f,
            "cheer" => b.Cheer >= 0 && just.Cheer < 0,
            "goal" => i == 0 && Game.match.State == Phase.Goal && Game.match.Break == Match.GoalBreak,
            "touch" => b.Tap < .004f && b.TouchKind == 3,
            "start" => b.Speed > 3 && just.Speed <= 3 && old.Speed < .8f,
            "stop" => b.Speed < 1 && just.Speed >= 1 && old.Speed > 4,
            "turn" => Turned(b) && !Turned(just),
            "run" => b.Speed > 7 && just.Speed <= 7,
            "power" => now && b.Contact == Touch.Laces && b.Style == Style.Power,
            _ => now && b.Contact is Touch.Instep or Touch.Laces && b.Kick.ToString().Equals(name, StringComparison.OrdinalIgnoreCase)
        };
    }

    public override void Frame()
    {
        if (now == takes.Length)
        {
            Finish(true);
            return;
        }
        var take = takes[now];
        // A picture can be read once the frame after it has begun.
        if (saved >= 0) Game.GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(OS.GetUserDataDir(), $"film-{take.Name}-{take.Number}-{saved:D4}.png"));
        if (Game.match.Tick >= take.Tick + after)
        {
            if (++now < takes.Length) Wind();
            return;
        }
        for (int i = 0; i < 120 / fps; i++) Game.Step(Hands(), null);
        Game.Picture(1f / fps, 0);
        saved++;
        Game.hud.Shown = take.Played || from == "television";
        if (from == "television" || take.Played && take.Name != "powershot") return;
        if (take.Played) (take.Who, take.Spot, take.Ahead) = (9, Game.cast.People[9].Position, Vector3.Right);
        // A camera on the grass that follows the player only by turning, so that a sliding foot shows. It runs along with a staged shot.
        var side = take.Ahead.Cross(Vector3.Up);
        var place = take.Spot + (from switch { "front" => take.Ahead * 5, "back" => take.Ahead * -5, _ => side * 5.2f + take.Ahead }) + Vector3.Up * 1.1f;
        Game.director.SetFocus(5);
        Game.camera.Position = place;
        Game.camera.LookAt(Game.cast.People[take.Who].Position + Vector3.Up * .85f);
        Game.camera.Fov = 32;
        // Only what is near counts here. Without the rest a computer without a graphics card draws ten times as fast.
        foreach (var other in Game.cast.People)
            if (alone && other != Game.cast.People[take.Who] || other.Position.DistanceTo(Game.cast.People[take.Who].Position) > 6) other.Visible(false);
    }
}
