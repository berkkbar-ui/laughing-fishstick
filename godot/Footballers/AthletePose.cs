using Godot;
using FootballSim;
using System;

// Composes one footballer's pose from the motion library, then puts feet, hands and head where the match needs them.
// The order is: gait, standing stance, action clips, inertial smoothing of cuts, contacts, foot locks, gaze.
internal sealed partial class Athlete
{
    private static readonly MotionClip Stand = Motions.Get("Stand"), Ready = Motions.Get("Ready"), Hold = Motions.Get("Hold"),
        Walk = Motions.Get("Walk"), Jog = Motions.Get("Jog"), Run = Motions.Get("Run"), Fast = Motions.Get("Fast"), Sprint = Motions.Get("Sprint"),
        Upright = Motions.Get("Upright"), Driving = Motions.Get("Driving"),
        Launch = Motions.Get("Start"), Stop = Motions.Get("Stop"), Skid = Motions.Get("Skid"), Bend = Motions.Get("Bend"),
        WalkBack = Motions.Get("WalkBack"), JogBack = Motions.Get("JogBack"), StepRight = Motions.Get("StepRight"), Shuffle = Motions.Get("Shuffle"),
        Shot = Motions.Get("Shot"), Shot2 = Motions.Get("Shot2"), Shot3 = Motions.Get("Shot3"), Snap = Motions.Get("Snap"), Blast = Motions.Get("Blast"), Drive = Motions.Get("Drive"), Lob = Motions.Get("Lob"), Pass = Motions.Get("Pass"), Volley = Motions.Get("Volley"),
        Header = Motions.Get("Header"), Nod = Motions.Get("Nod"), Chest = Motions.Get("Chest"), Trap = Motions.Get("Trap"),
        Stab = Motions.Get("Stab"), Lunge = Motions.Get("Lunge"), Block = Motions.Get("Block"), Slide = Motions.Get("Slide"), Hook = Motions.Get("Hook"),
        Fall = Motions.Get("Fall"), Tumbling = Motions.Get("Tumble"), Topple = Motions.Get("Topple"), Stumble = Motions.Get("Stumble"),
        DiveLow = Motions.Get("DiveLow"), DiveMid = Motions.Get("DiveMid"), DiveHigh = Motions.Get("DiveHigh"),
        Catch = Motions.Get("Catch"), Gather = Motions.Get("Gather"), Punch = Motions.Get("Punch"), Roll = Motions.Get("Roll"), Throw = Motions.Get("Throw"),
        Stepover = Motions.Get("Stepover"), Feint = Motions.Get("Feint"), Drag = Motions.Get("Drag"), Spin = Motions.Get("Spin"),
        Joy = Motions.Get("Joy"), Wings = Motions.Get("Wings"), Knees = Motions.Get("Knees"), Despair = Motions.Get("Despair"), Clap = Motions.Get("Clap"),
        Flip = Motions.Get("Flip"), Whirl = Motions.Get("Whirl"), Leap = Motions.Get("Leap"), Happy = Motions.Get("Happy"),
        Loose = Motions.Get("Loose"), Easy = Motions.Get("Easy"), Stroll = Motions.Get("Stroll");
    // Forward gaits are recorded at these speeds; between them the two neighbours are blended.
    private static readonly MotionClip[] Gaits = [Walk, Jog, Run, Fast, Sprint];

    private readonly Pose pose = new(), layer = new(), other = new(), sideways = new(), last = new();
    // The pose before smoothing, one frame ago; and what is left of an older pose since the last cut.
    private readonly Pose raw = new();
    private readonly Vector3[] offset = new Vector3[Bone.Count], offsetRate = new Vector3[Bone.Count], pace = new Vector3[Bone.Count], rawPace = new Vector3[Bone.Count];
    private Vector3 cutHips, cutRate, hipsPace, rawMove;
    private float cutAge = 1;
    private float heading, lastTime = -1, sinkRate;
    private Vector3 lastPlace;
    private int footless;     // ticks for which the feet may not lock: airborne, sliding or lying
    // The body's own inertia: these follow the simulation without ever switching from one frame to the next.
    private float lean, leanRate, pitch, pitchRate, turnRate, ready;
    private Vector3 brace;
    private float gaze, gazeRate, nod, nodRate;
    private Vector2 travel;
    private float busy;       // weight of whole-body actions, which carry their own head movement
    private float stance;     // the same for the legs alone
    // How little he leans, pushes and looks around because of an action, and how far he follows the ball with his head. Both without a jump.
    private float given, givenRate, watch, watchRate;
    private Vector3 shift;    // displacement of the whole body towards a contact point

    private void ResetPose()
    {
        lastTime = -1;
        Array.Clear(locked);
        Array.Clear(drift);
        cutAge = 1;
    }

    private static float Ease(float start, float end, float t)
    {
        float x = Mathf.Clamp((t - start) / (end - start), 0, 1);
        return x * x * (3 - 2 * x);
    }

    // 0 to 1 between a and b, then back to 0 between c and d.
    private static float Window(float a, float b, float c, float d, float t) => Ease(a, b, t) * (1 - Ease(c, d, t));

    // mark: 0 none, 1 controlled player (ring and chevron), 2 next player a switch would select. all: everybody on the pitch.
    public void Render(BodyFrame p, float time, int mark, Athlete[] all)
    {
        Visible(!p.Hidden);
        if (p.Hidden) return;
        float dt = time - lastTime;
        bool jump = dt < 0 || dt > .1f || p.Position.DistanceSquaredTo(lastPlace) > 1;
        Trail(jump ? Vector3.Zero : (p.Position - lastPlace) / Mathf.Max(dt, 1e-4f), dt, jump);
        lastTime = time;
        lastPlace = p.Position;
        p = Settle(p, dt, jump);
        PlaceBody(p, time, jump ? 0 : dt, jump, mark);
        busy = stance = 0;
        shift = Vector3.Zero;
        footless = p.Position.Y > .02f ? 1 : 0;
        glad = p.Cheer >= 0;
        Meet(all);
        Gait(p, time);
        Emotion(p, jump ? 0 : dt);
        Actions(p);
        Smooth(jump ? 0 : dt, jump);
        float follow = p.Cheer >= 0 || p.Gloom >= 0 ? 0 : 1 - .85f * busy;
        if (jump) (given, givenRate, watch, watchRate) = (busy, 0, follow, 0);
        else
        {
            Spring(ref given, ref givenRate, busy, 24, dt);
            Spring(ref watch, ref watchRate, follow, 20, dt);
        }
        var promised = p.Due < Notice ? Promised(p) : Vector3.Zero;
        rig.Solve(pose);
        (plain[0], plain[1]) = (rig.Toe(0), rig.Toe(1));
        LeanBody(p);
        Shoulder(p);
        Reel(p);
        rig.Move(shift);
        Sit(p, dt, jump);
        ReachBall(p, promised, dt);
        Swing(dt, jump);
        Sign(p, dt, jump);
        Carried(p);
        Plant(p, dt, jump);
        Embrace(p, dt, jump);
        MakeRoom(dt, jump);
        Look(p);
        Face(p, time, dt, jump);
        bool gloves = p.Keeper && p.Grip > 0;
        rig.Write(raised > .5f && sign is Gesture.Fists or Gesture.Heart ? 1 : gloves ? .18f + .35f * p.Grip * (p.Holding ? 1 : 0) : Mathf.Lerp(.62f, .82f, Ease(3, 8, p.Speed)), gloves ? 1 : .08f,
            p.Cheer >= 0 ? .08f : p.Contact == Touch.Header ? .1f * Window(-.1f, 0, .1f, .3f, p.Age) : .02f + .05f * Ease(5, 8, p.Speed));
    }

    private BodyFrame Settle(BodyFrame p, float dt, bool jump)
    {
        ChangePace(p, dt, jump);
        var go = new Vector2(Mathf.Sin(p.Course), Mathf.Cos(p.Course)) * p.Speed;
        float set = p.Alert && !p.Holding ? 1 : 0;
        if (jump) (lean, leanRate, pitch, pitchRate, brace, ready, travel, gaze, gazeRate, nod, nodRate) = (p.Lean, 0, p.Pitch, 0, p.Brace, set, go, p.Gaze, 0, p.Nod, 0);
        else
        {
            Spring(ref lean, ref leanRate, p.Lean, 13, dt);
            Spring(ref pitch, ref pitchRate, p.Pitch, 13, dt);
            Spring(ref gaze, ref gazeRate, p.Gaze, 16, dt);
            Spring(ref nod, ref nodRate, p.Nod, 16, dt);
            brace = brace.Lerp(p.Brace, 1 - Mathf.Exp(-14 * dt));
            ready = Mathf.MoveToward(ready, set, 3.5f * dt);
            // A knock changes his way at once, and his legs follow a little later.
            travel = travel.Lerp(go, 1 - Mathf.Exp(-(p.Stumble < 0 ? 40 : Mathf.Lerp(14, 40, Ease(.05f, .4f, p.Stumble))) * dt));
        }
        float speed = travel.Length();
        // He goes over to steps no faster than a leg can, but stands as soon as his speed is gone.
        float step = Ease(.12f, .95f, speed);
        if (jump || step <= moving) (moving, movingRate) = (step, 0);
        else Spring(ref moving, ref movingRate, step, 20, dt);
        return p with { Lean = lean, Pitch = pitch, Gaze = gaze, Nod = nod, Brace = brace, Speed = speed, Course = speed > .05f ? Mathf.Atan2(travel.X, travel.Y) : p.Course };
    }

    // Follow a value the way a mass on a critically damped spring does, 2 / stiff seconds behind.
    private static void Spring(ref float at, ref float rate, float to, float stiff, float dt)
    {
        float off = at - to, push = (rate + off * stiff) * dt;
        float left = Mathf.Exp(-stiff * dt);
        at = to + (off + push) * left;
        rate = (rate - push * stiff) * left;
    }

    private static void Spring(ref Vector3 at, ref Vector3 rate, Vector3 to, float stiff, float dt)
    {
        Vector3 off = at - to, push = (rate + off * stiff) * dt;
        float left = Mathf.Exp(-stiff * dt);
        at = to + (off + push) * left;
        rate = (rate - push * stiff) * left;
    }

    // Loose cloth trails behind the body and swings past it when he stops or turns.
    private void Trail(Vector3 velocity, float dt, bool jump)
    {
        if (jump) (trail, trailRate) = (Vector3.Zero, Vector3.Zero);
        else if (dt > 0)
        {
            const float stiff = 15, damping = .4f;
            var pull = (velocity * -.0042f).LimitLength(.034f) - trail;
            trailRate += (stiff * stiff * pull - 2 * damping * stiff * trailRate) * Mathf.Min(dt, .02f);
            trail += trailRate * Mathf.Min(dt, .02f);
        }
        mesh.SetInstanceShaderParameter("sway", body.Basis.Inverse() * trail);
    }

    private void PlaceBody(BodyFrame p, float time, float dt, bool jump, int mark)
    {
        body.Position = p.Position;
        if (jump) (heading, turnRate) = (p.Heading, 0);
        else Spring(ref heading, ref turnRate, heading + Mathf.AngleDifference(heading, p.Heading), 24, dt);
        body.Rotation = new(0, heading, 0);
        ring.Visible = chevron.Visible = mark == 1;
        nextRing.Visible = mark == 2;
        if (mark == 1) ring.Place(body.Position, heading);
        else if (mark == 2) nextRing.Place(body.Position);
        chevron.Position = body.Position + Vector3.Up * 2.2f;
    }

    // When the pose leaps, because a clip starts, stops or gives way to another, go on from the old pose at the pace at which the joints were
    // turning, and let the difference from the new one die away: motion has no cuts.
    private void Smooth(float dt, bool jump)
    {
        const float settle = .4f, stiff = 16;
        if (dt <= 0 && !jump) { pose.Copy(last); return; }
        bool leaps = false;
        for (int i = 0; i < Bone.Count; i++)
        {
            var turn = jump ? Vector3.Zero : Angle(pose.Q[i] * Undo(raw.Q[i])) / dt;
            leaps |= !jump && (turn - rawPace[i]).Length() > 14;
            // One frame after a leap the pace of the new motion is known.
            if (cutAge == 0) offsetRate[i] = (pace[i] - turn).LimitLength(20);
            rawPace[i] = turn;
        }
        var move = jump ? Vector3.Zero : (pose.Hips - raw.Hips) / dt;
        if (cutAge == 0) cutRate = (hipsPace - move).LimitLength(3);
        leaps |= !jump && move.DistanceTo(rawMove) > 1.5f;
        rawMove = move;
        raw.Copy(pose);
        if (jump) cutAge = settle;
        else if (leaps && cutAge > 0)
        {
            for (int i = 0; i < Bone.Count; i++) (offset[i], offsetRate[i]) = (Angle(Turned(pace[i] * dt) * last.Q[i] * Undo(pose.Q[i])), Vector3.Zero);
            (cutHips, cutRate) = (last.Hips + hipsPace * dt - pose.Hips, Vector3.Zero);
            cutAge = -dt;
        }
        if (cutAge < settle)
        {
            for (int i = 0; i < Bone.Count; i++)
            {
                if (cutAge >= 0) Spring(ref offset[i], ref offsetRate[i], Vector3.Zero, stiff, dt);
                pose.Q[i] = (Turned(offset[i]) * pose.Q[i]).Normalized();
            }
            if (cutAge >= 0) Spring(ref cutHips, ref cutRate, Vector3.Zero, stiff, dt);
            pose.Hips += cutHips;
            cutAge += dt;
        }
        for (int i = 0; i < Bone.Count; i++) pace[i] = jump ? Vector3.Zero : Angle(pose.Q[i] * Undo(last.Q[i])) / dt;
        hipsPace = jump ? Vector3.Zero : (pose.Hips - last.Hips) / dt;
        last.Copy(pose);
    }

    private static Quaternion Undo(Quaternion q) => new(-q.X, -q.Y, -q.Z, q.W);

    // A rotation as its axis times its angle, the short way round, and back.
    private static Vector3 Angle(Quaternion q)
    {
        var axis = new Vector3(q.X, q.Y, q.Z) * (q.W < 0 ? -1 : 1);
        float sine = axis.Length();
        return sine < 1e-6f ? Vector3.Zero : axis * (2 * Mathf.Atan2(sine, Mathf.Abs(q.W)) / sine);
    }

    private static Quaternion Turned(Vector3 by) => by.LengthSquared() < 1e-10f ? Quaternion.Identity : new Quaternion(by.Normalized(), by.Length());
}
