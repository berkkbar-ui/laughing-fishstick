using Godot;
using FootballSim;

// The --smoke run: a live pass from real key presses, then a goal with its net and replay. Exits 0 when all of it happened.
public partial class KickOff
{
    // Steps at which the staged shot starts and the results are checked.
    private const int SmokeGoal = 430, SmokeEnd = 530;
    private int smokeSteps, replayDuration;
    private Vector3? restBoot, restRight;
    private float displacement, lowestAnkle = 9;

    private Command SmokeInput()
    {
        if (smokeSteps is 361 or 367)
            home.Press(new InputEventKey { Keycode = home.Bindings[0], Pressed = smokeSteps == 361 }, local);
        var input = home.Read(local, match);
        if (smokeSteps is >= 239 and < SmokeGoal)
        {
            input.Move = System.Numerics.Vector2.UnitX;
            input.Sprint = true;
        }
        return input;
    }

    private void SmokeStep()
    {
        smokeSteps++;
        if (smokeSteps == SmokeGoal)
        {
            // Exercise the normal goal, net and replay paths after a live pass.
            audio.Stop();
            match.Ball = new Ball { P = new(44, 0), H = .3f, Velocity = new(24, 0) };
            match.Players[11].P = new(46, 7);
        }
        if (smokeSteps != SmokeEnd) return;
        bool ok = match.Tick == SmokeEnd && match.Teams[0].Attempts > 0 && replayed && impactTick > 0
            && replayDuration == (int)((goalTick + 36) / Match.ReplayRate) && match.State == Phase.Goal
            && displacement > .1f && lowestAnkle > .03f;
        GD.Print($"Smoke tick {match.Tick}, passes {match.Teams[0].Attempts}, boot travel {displacement:F3} m, lowest ankle {lowestAnkle:F3} m, replay {replayDuration} ticks, impact {impactTick}");
        GetTree().Quit(ok ? 0 : 1);
    }

    private void SmokeMeasure()
    {
        if (smokeSteps is <= 12 or >= SmokeGoal) return;
        var left = players[9].BodyLocal(0);
        var right = players[9].BodyLocal(1);
        restBoot ??= left;
        restRight ??= right;
        displacement = Mathf.Max(displacement, Mathf.Max(left.DistanceTo(restBoot.Value), right.DistanceTo(restRight.Value)));
        lowestAnkle = Mathf.Min(lowestAnkle, players[9].LowestAnkle());
    }
}
