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
