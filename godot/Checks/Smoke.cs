using Godot;
using FootballSim;
using System;
using System.Linq;
using System.Collections.Generic;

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
