using Godot;
using FootballSim;

// How a footballer runs: gaits by speed and direction, and the steps in between, setting off, braking and going through a bend.
internal sealed partial class Athlete
{
    // Turns of the stride since he set off, with which foot, and how hard he pushes, in g. bend and off: how much shows of the clips of a bend
    // and of the first steps.
    private float launch = 9, strideWas, push, pushRate, sway, swayRate, bend, off;
    private bool launchLeft;
    // Time in a braking clip, how much of it shows, which clip it is and on which side.
    private float brakeTime, braking;
    private MotionClip brake = Stop;
    private bool brakeLeft, brakes;
    // How far he has gone over from standing to steps.
    private float moving, movingRate;

    // What he does with his speed at the moment, from the match and not from the smoothed pose.
    private void ChangePace(BodyFrame p, float dt, bool jump)
    {
        // The lean of the simulation is its acceleration, seen from where he faces.
        float along = Mathf.Tan(p.Pitch / .4f), across = Mathf.Tan(p.Lean / .66f), angle = Mathf.AngleDifference(p.Heading, p.Course);
        float phase = p.Stride / Mathf.Tau, turned = Mathf.PosMod(phase - strideWas + .5f, 1) - .5f;
        strideWas = phase;
        if (jump) (push, pushRate, sway, swayRate, launch, braking, brakes) = (along, 0, across, 0, 9, 0, false);
        else
        {
            Spring(ref push, ref pushRate, along, 26, dt);
            Spring(ref sway, ref swayRate, across, 14, dt);
        }
        if (p.Speed < .25f)
        {
            // He stands on both feet, close to one end of the stride or the other: the leg behind steps first.
            launchLeft = phase is > .25f and < .75f;
            launch = Mathf.PosMod(phase + (launchLeft ? 0 : .5f), 1) - .5f;
        }
        else if (launch < 9) launch += Mathf.Max(turned, 0);
        Brake(p, dt, angle, phase, -(along * Mathf.Cos(angle) - across * Mathf.Sin(angle)));
    }

    // Braking to a standstill: a clip whose time is what is left of the way. hard: how hard he brakes, in g.
    private void Brake(BodyFrame p, float dt, float angle, float phase, float hard)
    {
        const float studs = MathGame.Studs;
        float left = -p.Speed / studs;
        bool free = p.Contact == Touch.None && p.Skill == Trick.None && !p.Holding && p.Fall is < -.1f or > 2 && p.Stumble is < 0 or > .5f;
        if (!brakes && braking <= 0 && free && hard > .45f && p.Soon < p.Speed - .6f && p.Speed is > 1.8f and < 4.6f && Mathf.Abs(angle) < .8f)
        {
            // Side on and low out of a run, unless the ball or the keeper's box needs him square.
            brake = p.Speed > 2.8f && !p.Carry && !p.Keeper && p.Due > 1 && (id + (int)(p.Position.X * 3)) % 3 != 0 ? Skid : Stop;
            // The stride phase that the clip's feet show at this time: he goes over to it when his own are close to that, or to its mirror image.
            float shown = brake == Skid ? (left < -.28f ? 1.5f + (left + .28f) / .18f : 1.5f + (left + .28f) / .11f) : (left < -.31f ? 1 + (left + .31f) / .3f : 1 + (left + .31f) / .2f);
            float apart = Mathf.Abs(Mathf.PosMod(phase - shown + .5f, 1) - .5f);
            brakes = apart is < .1f or > .4f;
            brakeLeft = apart > .25f;
            brakeTime = left;
        }
        else if (brakes)
        {
            brakeTime += dt * (p.Speed > .8f ? Mathf.Clamp(1 + 8 * (left - brakeTime), .4f, 2) : 1);
            // Off again, or something else to do.
            if (!free || p.Speed > .5f && hard < .1f || brakeTime > brake.End) brakes = false;
        }
        braking = Mathf.MoveToward(braking, brakes ? 1 - Ease(brake.End - .35f, brake.End, brakeTime) : 0, dt * 7);
    }

    private void SampleForward(float speed, float phase, Pose into)
    {
        int i = 0;
        while (i < Gaits.Length - 2 && speed > Gaits[i + 1].Speed) i++;
        Gaits[i].Sample(phase, into);
        float w = Mathf.Clamp((speed - Gaits[i].Speed) / (Gaits[i + 1].Speed - Gaits[i].Speed), 0, 1);
        if (w > 0)
        {
            Gaits[i + 1].Sample(phase, other);
            into.Blend(other, w);
        }
        // His own way of walking and running, which shows in how he carries his trunk and his arms.
        float own = (.35f + .13f * (self * 7 % 6)) * Ease(1.8f, 3, speed) * (1 - .6f * Ease(5, 7.5f, speed)), easy = self % 3 == 0 ? .8f * (1 - Ease(1.4f, 2.4f, speed)) : 0;
        if (easy > 0)
        {
            Stroll.Sample(phase, other);
            var held = into.Weight;
            into.Blend(other, easy);
            into.Weight = held;
        }
        if (own > 0)
        {
            ((self * 5 % 11 % 4) switch { 0 => Upright, 1 => Driving, 2 => Easy, _ => Loose }).Sample(phase, other);
            var held = into.Weight;
            into.Blend(other, own * .45f);
            into.Weight = held;
            into.BlendUpper(other, own);
        }
        // Through a bend the outer leg lands wide.
        if (bend <= 0) return;
        Bend.Sample(sway > 0 ? phase + .5f : phase, other, sway > 0);
        var steps = into.Weight;
        into.Blend(other, bend * .4f);
        into.BlendUpper(other, bend);
        into.Weight = steps;
    }

    // Legs follow the direction of travel: forward, backward and sideways cycles share the simulation's stride phase.
    private void Gait(BodyFrame p, float time)
    {
        float beat = time + id * 1.37f, set = Ease(0, 1, ready);
        Stand.Sample(beat / Stand.Duration, pose, id % 2 == 0);
        if (set > 0)
        {
            Ready.Sample(beat / Ready.Duration, other, id % 2 == 0);
            pose.Blend(other, set);
        }
        bend = off = 0;
        if (moving > 0)
        {
            float phase = p.Stride / Mathf.Tau, angle = Mathf.AngleDifference(heading, p.Course);
            float along = Mathf.Cos(angle), across = Mathf.Sin(angle);
            bend = Ease(.2f, .7f, Mathf.Abs(sway)) * Ease(1.5f, 3, p.Speed) * (1 - .75f * Ease(3.8f, 6.5f, p.Speed)) * Ease(.1f, .7f, along);
            // Runners at speed cross their legs over instead of stepping sideways.
            float side = Ease(.08f, .8f, across * across) * (1 - Ease(3.6f, 5.2f, p.Speed) * Ease(0, .5f, along));
            if (along >= 0) SampleForward(p.Speed, phase, layer);
            else
            {
                WalkBack.Sample(phase, layer);
                JogBack.Sample(phase, other);
                layer.Blend(other, Ease(1.3f, 2.9f, p.Speed));
            }
            // Around exactly sideways the forward and backward legs would cancel out, so sideways steps take over completely.
            if (side > 0)
            {
                StepRight.Sample(phase, sideways, across > 0);
                Shuffle.Sample(phase, other, across > 0);
                // The quick shuffle is recorded very low, 20 cm under standing height. Only a set defender or keeper goes most of the way down.
                sideways.Blend(other, Ease(1.3f, 2.6f, p.Speed) * Mathf.Lerp(.4f, .75f, set));
                layer.Blend(sideways, side);
            }
            // The first two steps from a standstill: low, on the balls of the feet, with the trunk well ahead of them.
            off = Ease(.15f, .5f, push) * (1 - Ease(.62f, 1.1f, launch)) * Ease(.3f, .8f, along);
            if (off > 0)
            {
                Launch.Sample(launch, other, launchLeft);
                layer.Blend(other, off);
                off *= moving;
            }
            // A set defender or keeper keeps the low stance of the trunk and arms while the legs move.
            if (set > 0) layer.BlendUpper(pose, .6f * set * (1 - Ease(2.5f, 5, p.Speed)));
            pose.Blend(layer, moving);
        }
        // The skid was recorded from a full sprint, and few men brake so hard in a match.
        if (braking > 0) Play(brake, brakeTime, brakeLeft, Ease(0, 1, braking) * (brake == Skid ? .62f : 1), .8f);
    }
}
