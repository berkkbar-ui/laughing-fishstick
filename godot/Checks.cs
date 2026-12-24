using Godot;
using FootballSim;
using System;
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
        if (Game.Option("--scenarios") != null) return new Scenarios(game);
        return null;
    }

    protected void Finish(bool passed) => Game.GetTree().Quit(passed ? 0 : 1);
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

    public Smoke(Game game) : base(game)
    {
        game.audio.Stop();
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
        Finish(ok);
    }

    public override void Frame()
    {
        views.Add(Game.director.Now);
        if (Game.match.Tick is <= 12 or >= Shot) return;
        var runner = Game.cast.People[9];
        Vector3 left = runner.BodyLocal(0), right = runner.BodyLocal(1);
        restLeft ??= left;
        restRight ??= right;
        stride = Mathf.Max(stride, Mathf.Max(left.DistanceTo(restLeft.Value), right.DistanceTo(restRight.Value)));
        lowest = Mathf.Min(lowest, runner.LowestAnkle());
    }
}

// --stills=VIEW:TICK[,VIEW:TICK...]: pictures of a CPU match, saved to the user data folder as still-VIEW-TICK.png.
// The views model, head and rear show one person alone, chosen by the tick: 0 to 24. --clubs=2,3 picks the clubs.
// --hour=0, 1 or 2 plays it in the afternoon, evening or at night.
//   menu, settings, pause: the menus     squad: the home squad with player TICK chosen     intro: TICK is hundredths of a second into the opening scenes
//   live: the television picture         cam: the same without graphics
//   goal, card, corner, freekick, half:  the first such incident of the match, plus TICK ticks
//   wall, cross, spot, shootout:         a staged free kick at goal, wide free kick, penalty or shootout, plus TICK ticks
//   body, face, back, side, keeper:      close to the player on the ball, or to the home keeper
internal sealed class Stills : Checks
{
    private readonly List<(string View, int Tick)> views = [];
    private int now, settle;
    private Moment waiting;

    public Stills(Game game, string list) : base(game)
    {
        foreach (string part in list.Split(','))
        {
            var pair = part.Split(':');
            views.Add((pair[0], pair.Length > 1 ? int.Parse(pair[1]) : 0));
        }
        if (int.TryParse(Game.Option("--hour"), out int hour)) game.fixture.Hour = hour;
        if (Game.Option("--clubs") is string clubs) (game.fixture.Teams[0], game.fixture.Teams[1]) = (Lineup.Of(clubs[0] - '0'), Lineup.Of(clubs[2] - '0'));
        game.Prepare();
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
            GD.Print($"{path}  tick {Game.match.Tick}  {Game.match.State}  {Game.director.Now}  {triangles / 1e6:0.00} million triangles in {draws} draws");
        }
        if (settle > 0) Show(views[now].View, views[now].Tick);
    }

    private void Arrange(string view, int tick)
    {
        if (view is "model" or "head" or "rear" or "legs")
        {
            // tick is the number of the person here: 0 to 10 at home, 11 to 21 away, then the officials.
            Game.Enter(Game.Stage.Live);
            return;
        }
        if (view is "menu" or "settings" or "squad")
        {
            Game.Enter(Game.Stage.Menu);
            if (view == "settings") Game.menu.Open(Menu.Page.Settings);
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

    private void Show(string view, int tick)
    {
        if (view is "model" or "head" or "rear" or "legs")
        {
            Game.hud.Shown = false;
            Game.director.SetFocus(view == "head" ? 1.1f : view == "legs" ? 2 : 4.2f);
            Game.stadium.Near(Game.director.Subject);
            var hidden = BodyFrame.Standing(new(0, 0, 300), 0) with { Hidden = true };
            Game.cast.Stage(i => i == tick ? BodyFrame.Standing(Vector3.Zero, Mathf.Pi - .35f + (view == "rear" ? Mathf.Pi : 0)) : hidden, new(-.5f, .11f, .1f), .5f);
            Game.camera.Position = view switch { "head" => new(0, 1.70f, 1.05f), "legs" => new(0, .75f, 2), _ => new(0, 1.15f, 4.2f) };
            Game.camera.LookAt(new Vector3(0, view == "head" ? 1.665f : view == "legs" ? .55f : .95f, 0));
            Game.camera.Fov = view == "head" ? 24 : 29;
            return;
        }
        if (view == "intro") Game.StageTime = tick / 100.0;
        if (view is not "pause") Game.Picture(view is "menu" or "squad" or "intro" ? 0 : 1e-5f, 0);
        if (view is not ("body" or "face" or "back" or "side" or "keeper"))
        {
            if (view == "cam") Game.hud.Shown = false;
            return;
        }
        Game.hud.Shown = false;
        Game.director.SetFocus(0);
        var who = Game.cast.People[view == "keeper" ? 0 : Game.match.Last];
        var side = who.Forward.Cross(Vector3.Up);
        (Vector3 at, float height, float fov) = view switch
        {
            "face" => (who.Forward * 1.15f + side * .25f, 1.68f, 26),
            "back" => (who.Forward * -3 + side * .9f, 1.7f, 36),
            "side" => (side * 3.6f, 1.05f, 38),
            _ => (who.Forward * 3.2f + side * 1.1f, 1.25f, 36)
        };
        Game.camera.Position = who.Position + at + Vector3.Up * height;
        Game.camera.LookAt(who.Position + Vector3.Up * (view == "face" ? 1.62f : .95f));
        Game.camera.Fov = fov;
    }
}
