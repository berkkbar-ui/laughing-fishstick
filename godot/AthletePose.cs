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
        Joy = Motions.Get("Joy"), Wings = Motions.Get("Wings"), Knees = Motions.Get("Knees"), Despair = Motions.Get("Despair"), Clap = Motions.Get("Clap");
    // Forward gaits are recorded at these speeds; between them the two neighbours are blended.
    private static readonly MotionClip[] Gaits = [Walk, Jog, Run, Fast, Sprint];
    // Ticks from a keeper's push to full stretch, from Keeper.DiveStep.
    private const float Stretch = 24 / 120f;
    // How many seconds before a touch the boot sets out for the ball.
    private const float Notice = .15f;
    // Seconds in which a keeper brings a caught ball in to his chest.
    private const float Hug = .28f;
    // In one-off moves a foot stays where it lands while its ankle is this close to standing height and slower than this.
    // A foothold further than LockReach from where the clip has the foot is given up for a new step.
    private const float LockHeight = .055f, LockSpeed = 1.6f, LockReach = .28f;

    private readonly Pose pose = new(), layer = new(), other = new(), sideways = new(), last = new();
    // The pose before smoothing, one frame ago; and what is left of an older pose since the last cut.
    private readonly Pose raw = new();
    private readonly Vector3[] offset = new Vector3[Bone.Count], offsetRate = new Vector3[Bone.Count], pace = new Vector3[Bone.Count], rawPace = new Vector3[Bone.Count];
    private Vector3 cutHips, cutRate, hipsPace, rawMove;
    private float cutAge = 1;
    private readonly Vector3[] foothold = new Vector3[2], drift = new Vector3[2], ballWas = new Vector3[2];
    private readonly bool[] locked = new bool[2], stepping = new bool[2];
    // How far each foot is held to the ground, 0 to 1, and how high it clears the grass otherwise.
    private readonly float[] hold = new float[2], holdRate = new float[2], clearance = new float[2], clearRate = new float[2];
    // Where each sole was drawn last, and how fast it moves over the pitch: one that goes somewhere is lifted, not dragged.
    private readonly Vector3[] trod = new Vector3[2];
    private readonly float[] skim = new float[2];
    private float heading, lastTime = -1, sinkRate;
    private Vector3 lastPlace;
    private int footless;     // ticks for which the feet may not lock: airborne, sliding or lying
    // The body's own inertia: these follow the simulation without ever switching from one frame to the next.
    private float lean, leanRate, pitch, pitchRate, turnRate, ready;
    private Vector3 brace;
    private float gaze, gazeRate, nod, nodRate;
    private Vector2 travel;
    private Vector3 carry, carryRate;     // how far the hips are carried after a boot that the leg alone would not bring to the ball
    private readonly Vector3[] pull = new Vector3[2], pullRate = new Vector3[2], driftRate = new Vector3[2];     // how far each boot is off its clip
    private readonly Vector3[] settling = new Vector3[2], settleRate = new Vector3[2];
    private readonly bool[] pulled = new bool[2];
    private readonly Vector3[] plain = new Vector3[2];    // the toes as the clip has them
    private float busy;       // weight of whole-body actions, which carry their own head movement
    private float stance;     // the same for the legs alone
    // How little he leans, pushes and looks around because of an action, and how far he follows the ball with his head. Both without a jump.
    private float given, givenRate, watch, watchRate;
    private Athlete? next;    // whoever is nearest to him, and how far away
    private float distance;
    private bool glad;
    private readonly float[] clasp = new float[2];      // how far each hand is on a team-mate's shoulder, and where that is
    private readonly Vector3[] hug = new Vector3[2];
    private readonly Vector3[] room = new Vector3[2], roomRate = new Vector3[2];    // how far each hand gives way to the man beside him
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
        Emotion(p, time);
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
        Rest(p, dt, jump);
        ReachBall(p, promised, dt);
        Swing(dt, jump);
        Signal(p, dt, jump);
        Plant(p, dt, jump);
        Embrace(p, dt, jump);
        MakeRoom(dt, jump);
        Look(p);
        Face(p, time, dt, jump);
        bool gloves = p.Keeper && p.Grip > 0;
        rig.Write(fists > .5f ? 1 : gloves ? .18f + .35f * p.Grip * (p.Holding ? 1 : 0) : Mathf.Lerp(.62f, .82f, Ease(3, 8, p.Speed)), gloves ? 1 : .08f,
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

    private void Emotion(BodyFrame p, float time)
    {
        // Nobody throws his arms about next to an opponent.
        float room = next is { glad: true } && p.Cheer >= 0 ? 1 : Ease(.65f, 1.3f, distance);
        if (p.Cheer >= 0)
        {
            float w = Ease(0, .3f, p.Cheer) * room;
            if (p.Speed > 1.5f)
            {
                Wings.Sample(p.Cheer / Wings.Duration + id * .31f, layer);
                // Nobody spreads his arms in a crowd.
                pose.BlendUpper(layer, w * .9f * Ease(1, 2, distance));
                return;
            }
            if (p.Carry || id < 22 && id % 3 == 0 && p.Cheer < 2.4f)
            {
                Knees.Sample(p.Cheer - .1f, layer);
                pose.Blend(layer, w);
                footless = 1;
                return;
            }
            var clip = id % 5 == 1 ? Clap : Joy;
            clip.Sample(p.Cheer / clip.Duration + id * .23f, layer);
            pose.Blend(layer, w);
            footless = 1;
            return;
        }
        if (p.Gloom >= 0)
        {
            float w = Ease(0, .5f, p.Gloom);
            Despair.Sample(p.Gloom - id * .11f, layer, id % 2 == 0);
            pose.BlendUpper(layer, w * room * (1 - Ease(1, 3, p.Speed) * .7f));
        }
    }

    // Whole-body clip on top of the gait.
    // run: how far the legs keep the steps they are in, because the ground moves on under a runner whatever his upper body does.
    private void Play(MotionClip clip, float t, bool mirror, float weight, float hold = 1, float run = 0)
    {
        if (weight <= 0) return;
        clip.Sample(t, layer, mirror);
        if (run <= 0) pose.Blend(layer, weight);
        else
        {
            pose.BlendUpper(layer, weight);
            pose.BlendLegs(layer, weight * (1 - run));
        }
        busy = Mathf.Max(busy, weight * hold);
        stance = Mathf.Max(stance, weight * hold * (1 - run));
    }

    private void Actions(BodyFrame p)
    {
        float t = p.Age;
        bool left = p.Foot == 0;
        if (p.Shield > .05f)
        {
            // Hold the opponent off with a low, wide base and a raised arm.
            Ready.Sample(0, layer);
            pose.BlendUpper(layer, .75f * p.Shield);
        }
        if (p.Holding)
        {
            Hold.Sample(0, layer);
            pose.BlendUpper(layer, Ease(.05f, .3f, p.Grip), true);
        }
        if (p.Skill != Trick.None) PlaySkill(p);
        else if (p.Contact != Touch.Chest)
        {
            // The first touch: the foot goes out to the ball and gives way with it.
            bool coming = p.DueKind == 3 && p.Due < .12f;
            float t0 = coming ? -p.Due : p.Tap;
            if ((coming ? p.Meet.Y : p.Dribble.Y) < .7f && (coming || p.TouchKind == 3))
                Play(Trap, t0, (coming ? p.DueFoot : p.TouchFoot) == 0, Window(-.12f, .0f, .16f, .38f, t0) * (1 - Ease(2, 4.5f, p.Speed)), .3f, Ease(1, 2.5f, p.Speed));
        }
        switch (p.Contact)
        {
            case Touch.Instep or Touch.Laces when p.Kick is not (Kick.Throw or Kick.Header):
                PlayKick(p);
                break;
            case Touch.Header:
                PlayHeader(p);
                break;
            case var _ when p.Kick == Kick.Throw && t < .7f:
                Play(p.Keeper ? Roll : Throw, t, false, Window(-.42f, -.25f, .4f, .6f, t));
                break;
            case Touch.Chest:
            case Touch.Block when p.Target.Y > .8f:
                Play(Chest, t, id % 2 == 0, Window(-.14f, -.02f, .25f, .5f, t), 1, Ease(1.2f, 3, p.Speed));
                break;
            case Touch.Tackle or Touch.Block when !p.Slide:
                Play(p.Contact == Touch.Block ? Block : p.Take % 2 == 0 ? Lunge : Stab, t + (p.Contact == Touch.Block ? .1f : -.075f), left, Window(p.Contact == Touch.Block ? -.12f : -.05f, .01f, .28f, .5f, t), .5f, Ease(1.2f, 3, p.Speed) * Ease(.06f, .24f, t));
                break;
            case Touch.Tackle:
                Play(p.Take % 2 == 0 ? Hook : Slide, t, left, Window(-.05f, .03f, .92f, 1.12f, t));
                if (t is > 0 and < .62f) footless = 1;
                break;
            case Touch.Save:
                PlaySave(p);
                break;
        }
        if (p.Stumble is >= 0 and < .6f)
        {
            // Staggered, he throws out his arms.
            Stumble.Sample(p.Stumble, layer, id % 2 == 0);
            pose.BlendUpper(layer, .85f * Window(0, .12f, .3f, .6f, p.Stumble), true);
        }
        if (p.Fall is >= -.04f and < 1.95f)
        {
            Play(p.Way switch { Tumble.Roll => Tumbling, Tumble.Back => Topple, _ => Fall }, p.Fall, id % 2 == 0, Window(-.04f, .06f, 1.72f, 1.92f, p.Fall));
            if (p.Fall < 1.4f) footless = 1;
        }
    }

    private void PlaySkill(BodyFrame p)
    {
        bool left = p.Foot == 0;
        float t = p.SkillAge;
        switch (p.Skill)
        {
            case Trick.Stepover: Play(Stepover, t - .24f, left, Window(0, .06f, .56f, .72f, t), .4f); break;
            case Trick.Feint: Play(Feint, t - .22f, left, Window(0, .06f, .46f, .62f, t), .4f); break;
            case Trick.Drag or Trick.Roll: Play(Drag, t - .2f, left, Window(0, .06f, .42f, .6f, t), .4f); break;
            case Trick.Spin: Play(Spin, t - .42f, left, Window(0, .1f, .72f, .95f, t)); break;
            case Trick.FakeShot: Play(Shot, Mathf.Min(t - .34f, -.10f - .3f * Mathf.Max(0, t - .24f)), left, Window(0, .1f, .24f, .42f, t)); break;
        }
    }

    // The clip whose ball contact looks like this strike.
    private static MotionClip KickClip(BodyFrame p) => p.Kick switch
    {
        Kick.Volley or Kick.Punt => p.Target.Y > .45f ? Volley : Shot,
        Kick.Shot => p.Style switch { Style.Finesse => Drive, Style.Power => Blast, Style.Chip => Lob, _ => p.Take % 4 == 0 ? Snap : p.Take % 4 == 1 ? Shot3 : p.Take % 4 == 2 ? Shot2 : Shot },
        Kick.Cross => Drive,
        Kick.Loft => Lob,
        _ => p.Power > .72f ? Drive : Pass
    };

    private void PlayKick(BodyFrame p)
    {
        var clip = KickClip(p);
        float t = p.Age, lead = Mathf.Clamp(p.Duration, .12f, clip == Blast ? .56f : .42f);
        // Running players flow back into their stride sooner.
        float finish = Mathf.Lerp(clip.End, .30f, Ease(2.5f, 6, p.Speed));
        float weight = Window(-lead - .02f, -lead * .45f, finish - .2f, finish, t);
        if (weight <= 0) return;
        bool left = p.Foot == 0;
        shift += Towards(p, StrikeOf(clip, left), .42f) * Window(-lead, -lead * .3f, .06f, .36f, t);
        // Once the ball is away the legs of a running man go on.
        Play(clip, t, left, weight, 1, Ease(1.2f, 3, p.Speed) * Ease(.06f, .26f, t));
    }

    // The horizontal move that brings a clip's contact point to the ball.
    private Vector3 Towards(BodyFrame p, Vector3 point, float limit)
    {
        var d = body.ToLocal(p.Target) - point;
        d.Y = 0;
        return d.LimitLength(limit);
    }

    // Where the ball sits in the body's frame when the clip strikes it.
    private Vector3 StrikeOf(MotionClip clip, bool mirror)
    {
        if (!strikes.TryGetValue((clip, mirror), out var at))
        {
            clip.Sample(0, other, mirror);
            rig.Solve(other);
            at = clip == Header || clip == Nod ? rig.At[Bone.Head] + rig.G[Bone.Head] * new Vector3(0, .12f, -.20f)
                : rig.Toe(mirror ? 0 : 1) + Vector3.Forward * MathGame.R;
            strikes[(clip, mirror)] = at;
        }
        return at;
    }

    private void PlayHeader(BodyFrame p)
    {
        float t = p.Age;
        // Standing reach: a ball below this is nodded with both feet on the ground.
        var clip = p.Target.Y / body.Scale.Y > StrikeOf(Nod, false).Y + .06f ? Header : Nod;
        float weight = Window(-.45f, -.28f, .42f, .62f, t);
        if (weight <= 0) return;
        var strike = StrikeOf(clip, false);
        // Somebody the ball surprises has only the last moment to get up to it.
        float lead = p.Kick == Kick.None ? .12f : .35f, rise = p.Kick == Kick.None ? .13f : .27f;
        shift += Towards(p, strike, .3f) * Window(-lead, -.02f, .05f, .4f, t);
        if (clip == Header)
        {
            // Free flight: the extra or missing height of the jump follows the same parabola as the clip's.
            float air = Mathf.Max(0, 1 - t * t / (t < 0 ? rise * rise : .27f * .27f));
            shift.Y += Mathf.Clamp(p.Target.Y / body.Scale.Y - strike.Y, -.24f, .22f) * air;
            if (t > -rise && t < .27f) footless = 1;
        }
        Play(clip, t, false, weight, 1, Ease(1.2f, 3, p.Speed) * (clip == Header ? 1 - Window(-.36f, -.24f, .22f, .36f, t) : 1));
    }

    private void PlaySave(BodyFrame p)
    {
        // Seconds from the moment his hands are at the ball. A dive or a jump begins earlier, with the push.
        float t = p.Dive != 0 || p.Slide ? p.Age - Stretch : p.Age;
        if (p.Dive == 0)
        {
            // Up with both hands and down again on both feet: free flight around the moment of the catch.
            float air = p.Slide ? Mathf.Max(0, 1 - t * t / (.28f * .28f)) : 0;
            shift.Y += Mathf.Clamp(p.Target.Y - 2.1f, 0, .6f) * air;
            // Two fists for a high ball in a crowd. Otherwise the arms stay out behind a ball he could not hold.
            bool caught = p.Caught || t < 0, fists = !p.Caught && !p.Slide && p.Target.Y > 1.7f;
            var clip = fists ? Punch : p.Slide || p.Target.Y > .75f ? Catch : Gather;
            if (air > 0 || fists && Mathf.Abs(t) < .2f) footless = 1;
            float end = caught ? clip.End : fists ? .5f : .42f;
            Play(clip, caught || fists ? t : Mathf.Min(t, .03f), false, Window(-.2f, -.06f, end - .28f, end, t) * (1 - Ease(2, 4, p.Speed)));
            return;
        }
        // The rise is a little faster than the keyed clip.
        if (t > .55f) t = .55f + (t - .55f) * 1.25f;
        float weight = Window(-Stretch - .04f, -Stretch * .5f, 1.16f, 1.34f, t);
        if (weight <= 0) return;
        bool left = p.Dive < 0;
        bool high = p.Altitude > .5f;
        Play(DiveMid, t, left, weight);
        (high ? DiveHigh : DiveLow).Sample(t, other, left);
        pose.Blend(other, weight * Mathf.Abs(p.Altitude - .5f) * 2);
        if (t is > -.1f and < .62f) footless = 1;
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

    // Lean into turns, out of the feet: the angle whose tangent is the sideways acceleration over gravity, softened.
    private void LeanBody(BodyFrame p)
    {
        float free = 1 - given;
        // The clips of a bend and of the first steps lean by themselves.
        float roll = Mathf.Clamp(p.Lean, -.42f, .42f) * free * (1 - .5f * bend), pitch = Mathf.Clamp(p.Pitch, -.30f, .22f) * free * (1 - off);
        if (Mathf.Abs(roll) + Mathf.Abs(pitch) < .002f) return;
        TiltHips(new Quaternion(Vector3.Back, -roll) * new Quaternion(Vector3.Right, -pitch));
        // The trunk returns half of the way upright and the head stays level.
        rig.Turn(Bone.Chest, new Quaternion(Vector3.Back, roll * .35f));
        rig.Turn(Bone.Neck, new Quaternion(Vector3.Back, roll * .5f));
    }

    // Tip the body over its feet. A boot on the grass keeps its height and its angle and goes half of the way, one in the air goes with the body.
    private void TiltHips(Quaternion tilt)
    {
        Span<Vector3> ankle = [rig.At[Bone.Foot(0)], rig.At[Bone.Foot(1)]];
        Span<Quaternion> foot = [rig.G[Bone.Foot(0)], rig.G[Bone.Foot(1)]];
        Span<float> air = [Ease(.02f, .45f, rig.Sole(0)), Ease(.02f, .45f, rig.Sole(1))];
        rig.Move(tilt * rig.At[0] - rig.At[0]);
        rig.Turn(Bone.Hips, tilt);
        for (int i = 0; i < 2; i++)
        {
            Vector3 with = rig.At[Bone.Foot(i)], stay = new((with.X + ankle[i].X) * .5f, ankle[i].Y, (with.Z + ankle[i].Z) * .5f);
            rig.Put(i, stay.Lerp(with, air[i]));
            var now = rig.G[Bone.Foot(i)];
            rig.Turn(Bone.Foot(i), Pose.Mix(foot[i], now, air[i]) * Undo(now));
        }
    }

    // Shoulder to shoulder: the weight goes into the opponent and the arm on his side comes up between the two.
    // Tip the upper body over towards a direction, hips first. The head stays with its horizon.
    private void TipOver(Vector3 way, float hips, float chest)
    {
        var axis = Vector3.Up.Cross(way.Normalized());
        TiltHips(new Quaternion(axis, hips));
        rig.Turn(Bone.Chest, new Quaternion(axis, chest));
        rig.Turn(Bone.Neck, new Quaternion(axis, -.6f * (hips + chest)));
    }

    // Shoulder to shoulder: his weight goes into the opponent, wherever he is, and the arms keep him off.
    private void Shoulder(BodyFrame p)
    {
        var press = p.Brace * (1 - given);
        float w = press.Length();
        if (w < .02f) return;
        TipOver(press, .13f * w, .11f * w);
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? -1 : 1, beside = Mathf.Max(0, press.X * side), ahead = Mathf.Max(0, -press.Z), behind = Mathf.Max(0, press.Z);
            // The elbow goes out against a man at his side or back. Against one in front the hands go up, on either side of him.
            rig.Turn(Bone.Arm(i), new Quaternion(Vector3.Back, side * (.5f * beside + .45f * behind + .4f * ahead)) * new Quaternion(Vector3.Right, .4f * ahead - .3f * behind));
            rig.Turn(Bone.Fore(i), new Quaternion(Vector3.Right, .5f * beside + .6f * ahead));
        }
    }

    // A knock sends the body the way it came, further when he runs, and he catches himself a little past upright. His steps carry on.
    private void Reel(BodyFrame p)
    {
        float t = p.Stumble;
        if (t is < 0 or > .85f) return;
        float far = (Window(0, .12f, .17f, .5f, t) - .22f * Window(.4f, .56f, .6f, .85f, t)) * (1 - .8f * given);
        var way = p.Knock + Vector3.Forward * .5f * Ease(1, 5, p.Speed);
        if (way.LengthSquared() < .01f) return;
        TipOver(way, .24f * far, .26f * far);
    }

    private void ReachBall(BodyFrame p, Vector3 promised, float dt)
    {
        // The boot meets the ball where the simulation plays it: in a dribble and at a first touch, in a kick and in a tackle.
        if (p.Due < Notice && p.DueKind != 9 && p.Meet.Y < .8f && busy < .6f)
            Boot(p.DueFoot, p.Meet, promised - plain[p.DueFoot], p.Due, dt);
        if (p.Contact is Touch.Instep or Touch.Laces && p.Kick is not (Kick.Throw or Kick.Header) && p.Age is > -Notice and <= .004f)
        {
            var clip = KickClip(p);
            var strike = StrikeOf(clip, p.Foot == 0) + Vector3.Back * MathGame.R;
            Boot(p.Foot, body.ToLocal(p.Target), strike + Towards(p, StrikeOf(clip, p.Foot == 0), .42f) - shift - plain[p.Foot], -p.Age, dt);
        }
        if (p.Contact == Touch.Tackle && !p.Slide && p.Age is > 0 and < .08f || p.Contact == Touch.Block && p.Age is > -.12f and <= .004f)
        {
            var to = body.ToLocal(p.Target);
            if (to.Z < -.2f && to.Y < .7f && to.LengthSquared() < 1.4f) Boot(p.Foot, to, Vector3.Zero, p.Contact == Touch.Block ? -p.Age : .08f - p.Age, dt);
        }
        // In a jump the hands go up before the ball is in them.
        float grip = p.Contact == Touch.Save && p.Dive == 0 && p.Slide ? Mathf.Max(p.Grip, Window(-.17f, -.03f, .06f, .3f, p.Age - Stretch)) : p.Grip;
        int hands = grip > p.Grip ? 3 : p.Hands;
        Held = null;
        if (grip <= 0 || hands == 0) return;
        var ball = body.ToLocal(p.Target);
        if (p.Keeper && p.Holding)
        {
            // The ball gives way into his arms and stays there, standing or lying, until he sets about releasing it.
            float mine = Ease(0, Hug, p.Held) * (p.Kick is Kick.Throw or Kick.Punt && p.Age < 0 ? Ease(.1f, .4f, -p.Age) : 1);
            ball = ball.Lerp((rig.PalmAt(0) + rig.PalmAt(1)) / 2, mine);
            Held = body.ToGlobal(ball);
        }
        int near = hands == 1 ? 0 : hands == 2 ? 1 : ball.X < rig.At[0].X ? 0 : 1;
        if (p.Kick != Kick.Throw && (!p.Holding || p.Keeper && p.Held < Hug))
        {
            // Carry the body the part of the way that the arms cannot stretch.
            var d = ball - rig.At[Bone.Arm(near)];
            float beyond = d.Length() - (rig.Upper + rig.Lower + .04f);
            if (beyond > 0) rig.Move(d.Normalized() * Mathf.Min(beyond, .7f) * grip);
        }
        // Palms sit on the ball's surface, one at each side.
        for (int j = 0; j < 2; j++)
        {
            if ((hands & (1 << j)) == 0) continue;
            var palm = rig.PalmAt(j);
            var from = (palm - ball).Normalized();
            var side = rig.G[Bone.Chest] * (j == 0 ? Vector3.Left : Vector3.Right);
            var surface = ball + (from * .5f + side + rig.G[Bone.Chest] * Vector3.Back * .4f).Normalized() * (MathGame.R + .015f);
            rig.ReachHand(j, rig.At[Bone.Hand(j)] + (surface - palm) * grip);
        }
    }

    // An official's arm: out towards the goal, or up with a card or the flag.
    private float signal;
    private bool pointing;
    // On the bench: the hips on the seat, the feet on the ground in front of it and the hands on the thighs.
    private void Sit(BodyFrame p, float dt, bool jump)
    {
        bool sits = p.Gesture == Gesture.Sit;
        seated = jump ? sits ? 1 : 0 : Mathf.MoveToward(seated, sits ? 1 : 0, dt * 2.5f);
        if (seated <= 0) return;
        float down = Ease(0, 1, seated), wide = .13f + id * 5 % 4 * .02f;
        rig.Turn(Bone.Spine, new Quaternion(Vector3.Right, -down * (.10f + id * 3 % 5 * .05f)));
        rig.Move(Vector3.Down * down * (rig.At[0].Y - .66f));
        for (int j = 0; j < 2; j++)
        {
            float side = j == 0 ? -1 : 1;
            rig.ReachFoot(j, rig.At[Bone.Foot(j)].Lerp(new(side * wide, rig.AnkleHeight, -.44f - (id + j) % 3 * .05f), down), 0);
            rig.ReachHand(j, rig.At[Bone.Hand(j)].Lerp(new(side * (wide + .04f), .74f, -.36f), down));
        }
        footless = 1;
    }
    private float seated;

    // The arms of somebody who only stands: folded over the chest, or the hands on the hips. The weight rests on one leg meanwhile.
    private void Rest(BodyFrame p, float dt, bool jump)
    {
        void Toward(ref float share, Gesture gesture) => share = jump ? p.Gesture == gesture ? 1 : 0 : Mathf.MoveToward(share, p.Gesture == gesture ? 1 : 0, dt * (p.Gesture == gesture ? 1.8f : 4));
        Toward(ref folded, Gesture.Fold);
        Toward(ref akimbo, Gesture.Akimbo);
        Toward(ref fists, Gesture.Fists);
        for (int j = 0; j < 2 && fists > 0; j++)
        {
            // Twice a second they come down from beside the head to the chest, hard at first and weaker each time.
            float side = j == 0 ? -1 : 1, beat = Mathf.PosMod(p.Cheer * 2, 1), up = 1 - Ease(0, .35f, beat) + Ease(.45f, 1, beat), force = Mathf.Exp(-Mathf.Max(0, p.Cheer) * .25f);
            rig.LayHand(j, rig.At[Bone.Arm(j)] + new Vector3(side * .03f, -.13f + .22f * up * force, -.25f), new(side, -.8f, .1f), new(-side * .25f, 1, -.25f), new(-side * .5f, 0, 1), Ease(0, 1, fists));
        }
        float ease = Ease(0, 1, Mathf.Max(folded, akimbo));
        if (ease <= 0) return;
        int free = id % 2;
        rig.Move(new Vector3(free == 0 ? .028f : -.028f, -.006f, 0) * ease);
        for (int j = 0; j < 2; j++)
        {
            float side = j == 0 ? -1 : 1;
            var (chest, hips) = (rig.At[Bone.Arm(0)].Lerp(rig.At[Bone.Arm(1)], .5f), rig.At[Bone.Hips]);
            if (folded > 0)
                // One forearm lies on the other, and its hand holds the upper arm.
                rig.LayHand(j, chest + new Vector3(-side * .055f, -.245f - .015f * j, j == free ? -.245f : -.195f), new(side * .8f, -1, .1f), new(-side, .30f, .42f), Vector3.Back,
                    Ease(0, 1, folded));
            if (akimbo > 0)
                rig.LayHand(j, hips + new Vector3(side * .215f, .115f, .035f), new(side, 0, .9f), new(-side * .35f, -.55f, -.8f), Vector3.Left * side, Ease(0, 1, akimbo));
        }
    }
    private float folded, akimbo, fists;

    private void Signal(BodyFrame p, float dt, bool jump)
    {
        if (id < 22) return;
        bool signals = p.Gesture is Gesture.Point or Gesture.YellowCard or Gesture.RedCard or Gesture.Flag;
        signal = jump ? 0 : Mathf.MoveToward(signal, signals ? 1 : 0, dt * 4);
        if (signals) pointing = p.Gesture == Gesture.Point;
        bool card = p.Gesture is Gesture.YellowCard or Gesture.RedCard;
        if (signal > 0)
        {
            // The open hand points along the arm. A card or a flag goes up.
            var (shoulder, share) = (rig.At[Bone.Arm(1)], Ease(0, 1, signal));
            if (pointing) rig.LayHand(1, shoulder + new Vector3(.34f, .06f, -.42f), new(1, -.6f, .2f), new(.55f, .05f, -.8f), new(-.8f, -.5f, -.3f), share);
            else rig.ReachHand(1, rig.At[Bone.Hand(1)].Lerp(shoulder + new Vector3(.10f, .52f, -.10f), share));
        }
        if (prop == null) return;
        if (id == 22)
        {
            prop.Visible = card && signal > .5f;
            if (card) ((StandardMaterial3D)prop.MaterialOverride).AlbedoColor = p.Gesture == Gesture.RedCard ? new Color("d81e2c") : new Color("f6d21c");
        }
        // The card stands above the fist, the flag at the end of its short stick.
        var up = rig.G[Bone.Hand(1)] * Vector3.Right;
        var turn = id == 22 ? Basis.Identity : new Basis(new Quaternion(Vector3.Up, up.Normalized()));
        prop.Basis = turn;
        prop.Position = rig.PalmAt(1) + (id == 22 ? up * .06f : turn * new Vector3(.15f, .27f, 0));
    }

    // Bring a boot's tip to the near side of the ball within the time left, as evenly as that allows. on: how far the clip will have
    // taken it by then.
    private void Boot(int side, Vector3 ball, Vector3 on, float left, float dt)
    {
        var toe = rig.Toe(side) + on;
        var from = toe - ball;
        from.Z = Mathf.Max(from.Z, .04f);
        from.Y = Mathf.Clamp(from.Y, -.03f, .05f);
        var to = (ball + from.Normalized() * MathGame.R / body.Scale.Y - toe).LimitLength(.45f);
        // Carry the hips the part of the way that the leg cannot stretch.
        Vector3 hip = rig.At[Bone.Thigh(side)], reach = rig.At[Bone.Foot(side)] + on + to - hip;
        float beyond = reach.Length() - (rig.Thigh + rig.Shin) * .97f;
        Arrive(ref pull[side], ref pullRate[side], to, left, dt);
        Arrive(ref carry, ref carryRate, beyond > 0 ? reach.Normalized() * Mathf.Min(beyond, .14f) : Vector3.Zero, left, dt);
        pulled[side] = true;
        reaching[side] = Mathf.Max(reaching[side], 1 - left / Notice);
    }

    // Move something so that it is there, and at rest, when the time is up.
    private static void Arrive(ref Vector3 at, ref Vector3 rate, Vector3 to, float left, float dt)
    {
        if (dt <= 0) return;
        // What turns out different at the last moment is not made up for in one jump.
        float all = Mathf.Max(left + dt, .035f);
        Vector3 push = (6 * (to - at) - 4 * all * rate) / (all * all), ease = (6 * all * rate - 12 * (to - at)) / (all * all * all);
        at += rate * dt + push * (dt * dt / 2) + ease * (dt * dt * dt / 6);
        rate += push * dt + ease * (dt * dt / 2);
    }

    // Where the clips will have the toe when the ball is touched.
    private Vector3 Promised(BodyFrame p)
    {
        SampleForward(p.Speed, p.Stride / Mathf.Tau + p.Due * p.Speed / (2 * MathGame.StepLength(p.Speed)), layer);
        if (p.DueKind == 3)
        {
            Trap.Sample(0, other, p.DueFoot == 0);
            layer.Blend(other, 1 - Ease(2, 4.5f, p.Speed));
        }
        rig.Solve(layer);
        return rig.Toe(p.DueFoot);
    }

    // Move the feet by what the ball asks of them. Once it is played the boot follows through and swings back into the clip.
    private void Swing(float dt, bool jump)
    {
        bool asked = pulled[0] || pulled[1];
        for (int i = 0; i < 2; i++)
        {
            if (jump) pull[i] = pullRate[i] = Vector3.Zero;
            else if (!pulled[i]) Spring(ref pull[i], ref pullRate[i], Vector3.Zero, 22, dt);
            pulled[i] = false;
            reaching[i] = Mathf.Max(reaching[i], Ease(.03f, .12f, pull[i].Length()));
        }
        if (jump) carry = carryRate = Vector3.Zero;
        else if (!asked) Spring(ref carry, ref carryRate, Vector3.Zero, 22, dt);
        Span<Vector3> ankle = [rig.At[Bone.Foot(0)], rig.At[Bone.Foot(1)]];
        if (carry.IsZeroApprox() && pull[0].IsZeroApprox() && pull[1].IsZeroApprox()) return;
        rig.Move(carry);
        for (int i = 0; i < 2; i++) rig.Put(i, ankle[i] + pull[i]);
    }

    // The larger of a height and nought, without a corner.
    private static float Floor(float height) => .015f * Mathf.Log(1 + Mathf.Exp(height / .015f));

    // Hold each standing foot at the spot where it landed. The lock sits at the ball of the foot, so the heel can lift.
    // Whether a foot that stays where it is would hang in the air, however low the hips can go.
    private bool OutOfReach(int side, Vector3 ball, Vector3 place)
    {
        var hip = rig.At[Bone.Thigh(side)];
        var ankle = rig.At[Bone.Foot(side)] + body.GlobalTransform.Basis.Inverse() * (place - ball);
        float flat = new Vector2(ankle.X - hip.X, ankle.Z - hip.Z).Length(), leg = rig.Thigh + rig.Shin, height = hip.Y - .09f - ankle.Y + rig.Sole(side);
        return flat * flat + height * height > leg * leg;
    }

    private void Plant(BodyFrame p, float dt, bool jump)
    {
        Span<Vector3> target = stackalloc Vector3[2];
        float drop = 0;
        // A man who walks can stand on a straight leg, one who runs lands on a bent knee.
        float give = Mathf.Lerp(.03f, .08f, Ease(1.5f, 6, p.Speed));
        for (int i = 0; i < 2; i++)
        {
            // The standing foot of a kick stays behind on the grass while the body goes on over it.
            var stay = i != p.Foot && p.Contact is Touch.Instep or Touch.Laces ? Standing(p) : Vector3.Zero;
            var ankle = rig.At[Bone.Foot(i)] + stay;
            var ground = body.ToGlobal(rig.Ball(i) + stay);
            var glide = jump || dt <= 0 ? Vector3.Zero : ((ground - ballWas[i]) with { Y = 0 }) / dt;
            float pace = jump || dt <= 0 ? 9 : glide.Length(), sole = rig.Sole(i);
            ballWas[i] = ground;
            // The gait knows which foot carries the weight. In a one-off move it is the low and slow one.
            bool loaded = stance < .3f ? pose.Weight[i] > (locked[i] ? .35f : .6f)
                : ankle.Y < rig.AnkleHeight + LockHeight && sole < .03f && pace < LockSpeed + (locked[i] ? 1.2f : 0) + p.Speed * .12f + 3 * braking;
            if (jump || footless > 0 || reaching[i] > 0) loaded = false;
            if (!loaded || drift[i].Length() < .05f) stepping[i] = false;
            if (loaded && !locked[i] && !stepping[i]) foothold[i] = ground + drift[i];
            var off = (foothold[i] - ground) with { Y = 0 };
            // Too far off, or behind him at the full stretch of his leg: time for a step.
            stepping[i] |= loaded && (off.Length() > LockReach || locked[i] && OutOfReach(i, ground, foothold[i]));
            bool lands = !locked[i];
            locked[i] = loaded && !stepping[i];
            // A standing foot touches the grass, a moving one clears it, and boots never cut into the pitch. All of this eases in and out:
            // a foot that is held or let go at once would jerk the knee.
            float clear = stepping[i] ? .06f : Mathf.Max(.02f * (1 - Ease(0, .3f, stance)), Mathf.Max(.045f * Ease(0, .25f, braking), footless > 0 ? 0 : .06f * Ease(.6f, 2.5f, skim[i])));
            if (jump) (drift[i], driftRate[i], hold[i], holdRate[i], clearance[i], clearRate[i]) = (Vector3.Zero, Vector3.Zero, 0, 0, clear, 0);
            else
            {
                if (!locked[i]) Spring(ref drift[i], ref driftRate[i], Vector3.Zero, 20, dt);
                else if (dt > 0)
                {
                    // It comes to rest within two hundredths of a second and then does not move at all.
                    if (lands) (settling[i], settleRate[i]) = (Vector3.Zero, glide + driftRate[i]);
                    else Spring(ref settling[i], ref settleRate[i], Vector3.Zero, 110, dt);
                    driftRate[i] = (off + settling[i] - drift[i]) / dt;
                    drift[i] = off + settling[i];
                }
                Spring(ref hold[i], ref holdRate[i], locked[i] ? 1 : 0, 60, dt);
                Spring(ref clearance[i], ref clearRate[i], clear, 30, dt);
            }
            float free = 1 - reaching[i];
            target[i] = ankle + body.GlobalTransform.Basis.Inverse() * drift[i] * free + Vector3.Up * Mathf.Lerp(Floor(clearance[i] * free - sole), sole < 0 ? -sole : -sole * Mathf.Exp(-150 * sole * sole), hold[i] * free);
            reaching[i] = jump ? 0 : Mathf.MoveToward(reaching[i], 0, 8 * dt);
            if (footless == 0)
            {
                // Sink the hips when a planted foot would be out of reach.
                var hip = rig.At[Bone.Thigh(i)];
                float flat = new Vector2(target[i].X - hip.X, target[i].Z - hip.Z).Length(), leg = (rig.Thigh + rig.Shin) * (1 - give / 2);
                if (locked[i] && flat < leg) drop = Mathf.Max(drop, hip.Y - target[i].Y - Mathf.Sqrt(leg * leg - flat * flat));
            }
        }
        if (jump) sink = sinkRate = 0;
        else Spring(ref sink, ref sinkRate, Mathf.Clamp(drop, 0, .09f), 30, dt);
        rig.Move(Vector3.Down * sink);
        for (int i = 0; i < 2; i++)
        {
            rig.ReachFoot(i, target[i], give);
            var at = body.ToGlobal(rig.Ball(i));
            skim[i] = jump || dt <= 0 ? 0 : new Vector2(at.X - trod[i].X, at.Z - trod[i].Z).Length() / dt;
            trod[i] = at;
        }
    }

    // How far a standing foot on the grass is from where the clip has it, which knows nothing of the player's speed.
    private Vector3 Standing(BodyFrame p)
    {
        float t = p.Age, lead = Mathf.Min(p.Duration, .24f), w = Window(-lead, -.4f * lead, .05f, .2f, t);
        if (w <= 0 || p.Speed < .1f) return Vector3.Zero;
        float course = Mathf.AngleDifference(heading, p.Course), reach = .4f / p.Speed;
        return new Vector3(-Mathf.Sin(course), 0, -Mathf.Cos(course)) * p.Speed * w * Mathf.Clamp(-.03f - t, -reach, reach);
    }

    // Eyes on the ball: turn the head from where the clip points it, as far as a neck goes.
    private void Look(BodyFrame p)
    {
        if (watch <= .01f) return;
        var forward = rig.Forward(Bone.Head);
        float yaw = Mathf.Atan2(-forward.X, -forward.Z), pitch = Mathf.Asin(Mathf.Clamp(forward.Y, -1, 1));
        float turn = Mathf.Clamp(Mathf.AngleDifference(yaw, p.Gaze), -1, 1), nod = Mathf.Clamp(p.Nod - pitch, -.6f, .7f);
        for (int k = 0; k < 2; k++)
        {
            float share = (k == 0 ? .4f : .6f) * watch;
            var axis = rig.G[Bone.Neck + k] * Vector3.Right;
            rig.Turn(Bone.Neck + k, new Quaternion(Vector3.Up, turn * share) * new Quaternion(axis.Normalized(), nod * share));
        }
    }

    private void Meet(Athlete[] all)
    {
        (next, distance) = (null, 9);
        foreach (var other in all)
        {
            float gap = other == this || !other.body.Visible ? 9 : other.body.Position.DistanceTo(body.Position);
            if (gap < distance) (next, distance) = (other, gap);
        }
    }

    // Around the scorer a hand goes to the shoulder of the man beside him.
    private void Embrace(BodyFrame p, float dt, bool jump)
    {
        for (int j = 0; j < 2; j++)
        {
            float want = 0;
            if (p.Cheer >= 0 && next is { glad: true } mate)
            {
                var there = body.ToLocal(mate.body.Position);
                float side = j == 0 ? -there.X : there.X;
                want = Ease(1.5f, 1.1f, distance) * Ease(-.1f, .25f, side / Mathf.Max(distance, .01f)) * Ease(4, 1.5f, p.Speed);
                int shoulder = mate.body.ToLocal(body.Position).X < 0 ? 0 : 1;
                var place = body.ToLocal(mate.body.ToGlobal(mate.rig.At[Bone.Arm(shoulder)])) + Vector3.Up * .1f;
                hug[j] = clasp[j] < .02f ? place : hug[j].Lerp(place, 1 - Mathf.Exp(-12 * dt));
            }
            clasp[j] = jump ? want : Mathf.MoveToward(clasp[j], want, 2.5f * dt);
            if (clasp[j] > 0) rig.ReachHand(j, rig.At[Bone.Hand(j)].Lerp(hug[j], Ease(0, 1, clasp[j])));
        }
    }

    // No arm goes through the man beside him: where it would, it gives way to the surface of his trunk, as softly as an arm that is pushed.
    private void MakeRoom(float dt, bool jump)
    {
        const float thick = .26f;
        bool close = next != null && distance < 1.4f;
        var trunk = close ? next!.Trunk : default;
        Vector3 low = body.ToLocal(trunk.Low), up = body.ToLocal(trunk.High) - low;
        for (int j = 0; j < 2; j++)
        {
            var push = Vector3.Zero;
            for (float part = .25f; part <= 1 && close; part += .25f)
            {
                var at = rig.At[Bone.Fore(j)].Lerp(rig.PalmAt(j), part);
                float along = (at - low).Dot(up) / up.LengthSquared();
                var off = at - low - up * along;
                float gap = off.Length(), inside = (thick - gap) * Ease(-.15f, .05f, along) * Ease(1.25f, 1.05f, along);
                // Halfway up the forearm the hand has to move further to make the same room.
                inside /= Mathf.Max(part, .5f);
                if (inside > push.Length()) push = (gap > .01f ? off / gap : -low.Normalized()) * inside;
            }
            if (jump) (room[j], roomRate[j]) = (push, Vector3.Zero);
            else Spring(ref room[j], ref roomRate[j], push, 22, dt);
            float deep = room[j].Length();
            if (deep > .0005f) rig.ReachHand(j, rig.At[Bone.Hand(j)] + room[j], Ease(0, .05f, deep));
        }
    }

    // Readings for the gameplay scenarios and the smoke test.
    public (Vector3 Low, Vector3 High) Trunk => (body.ToGlobal(rig.At[Bone.Hips]), body.ToGlobal(rig.At[Bone.Neck]));
    // A point of a forearm: 0 the elbow, 1 the palm.
    public Vector3 ForearmAt(int side, float along) => body.ToGlobal(rig.At[Bone.Fore(side)].Lerp(rig.PalmAt(side), along));
    public Quaternion Joint(int bone) => bone == 0 ? rig.G[0] : (rig.G[Bone.Parent[bone]].Inverse() * rig.G[bone]).Normalized();
    public Vector3 Position => body.Position;
    public Vector3 Place(int bone) => body.GlobalTransform * rig.At[bone];
    public Vector3 Forward => -body.GlobalTransform.Basis.Z;
    private Vector3 HipsUp => rig.G[Bone.Hips] * Vector3.Up;
    public float HipsY => rig.At[Bone.Hips].Y * body.Scale.Y;
    // Leaning back is positive; rolling to the player's left is positive.
    public float HipsPitch => Mathf.Atan2(HipsUp.Z, HipsUp.Y);
    public float HipsRoll => Mathf.Atan2(-HipsUp.X, new Vector2(HipsUp.Y, HipsUp.Z).Length() * Mathf.Sign(HipsUp.Y + .35f));
    public float ThighAngle(int leg)
    {
        var d = rig.At[Bone.Leg(leg)] - rig.At[Bone.Thigh(leg)];
        return Mathf.Atan2(-d.Z, -d.Y);
    }
    public Vector3 Head => body.ToGlobal(rig.At[Bone.Head]);
    // Which way his face points.
    public Vector3 Facing => body.GlobalBasis * rig.Forward(Bone.Head);
    public Vector3 ChestAt => body.ToGlobal(rig.At[Bone.Chest]);
    public Vector3 ToeAt(int leg) => body.ToGlobal(rig.Toe(leg));
    public Vector3 AnkleAt(int leg) => body.ToGlobal(rig.At[Bone.Foot(leg)]);
    public Vector3 SoleAt(int leg) => body.ToGlobal(rig.Ball(leg));
    public float SoleHeight(int leg) => rig.Sole(leg) * body.Scale.Y;
    // Where a keeper has the ball, if it is in his hands.
    public Vector3? Held { get; private set; }
    public bool Planted(int leg) => locked[leg];
    public float AnkleHeight => rig.AnkleHeight * body.Scale.Y;
    public float GloveGap(Vector3 target) => Mathf.Min(body.ToGlobal(rig.PalmAt(0)).DistanceTo(target), body.ToGlobal(rig.PalmAt(1)).DistanceTo(target));
    public float HandHeight() => Mathf.Max(body.ToGlobal(rig.PalmAt(0)).Y, body.ToGlobal(rig.PalmAt(1)).Y);
    public float LowestAnkle() => Mathf.Min(AnkleAt(0).Y, AnkleAt(1).Y);
    public Vector3 BodyLocal(int leg) => rig.At[Bone.Foot(leg)] * body.Scale.Y;
}
