using Godot;
using FootballSim;
using System;

// Composes one footballer's pose from the motion library, then puts feet, hands and head where the match needs them.
// The order is: gait, standing stance, action clips, inertial smoothing of cuts, contacts, foot locks, gaze.
internal sealed partial class Athlete
{
    private static readonly MotionClip Stand = Motions.Get("Stand"), Ready = Motions.Get("Ready"), Hold = Motions.Get("Hold"),
        Walk = Motions.Get("Walk"), Jog = Motions.Get("Jog"), Run = Motions.Get("Run"), Fast = Motions.Get("Fast"), Sprint = Motions.Get("Sprint"),
        WalkBack = Motions.Get("WalkBack"), JogBack = Motions.Get("JogBack"), StepRight = Motions.Get("StepRight"), Shuffle = Motions.Get("Shuffle"),
        Shot = Motions.Get("Shot"), Drive = Motions.Get("Drive"), Lob = Motions.Get("Lob"), Pass = Motions.Get("Pass"), Volley = Motions.Get("Volley"),
        Header = Motions.Get("Header"), Nod = Motions.Get("Nod"), Chest = Motions.Get("Chest"), Trap = Motions.Get("Trap"),
        Stab = Motions.Get("Stab"), Slide = Motions.Get("Slide"), Fall = Motions.Get("Fall"), Stumble = Motions.Get("Stumble"),
        DiveLow = Motions.Get("DiveLow"), DiveMid = Motions.Get("DiveMid"), DiveHigh = Motions.Get("DiveHigh"),
        Catch = Motions.Get("Catch"), Gather = Motions.Get("Gather"), Roll = Motions.Get("Roll"), Throw = Motions.Get("Throw"),
        Stepover = Motions.Get("Stepover"), Feint = Motions.Get("Feint"), Drag = Motions.Get("Drag"), Spin = Motions.Get("Spin"),
        Joy = Motions.Get("Joy"), Wings = Motions.Get("Wings"), Knees = Motions.Get("Knees"), Despair = Motions.Get("Despair"), Clap = Motions.Get("Clap");
    // Ticks from a keeper's push to full stretch, from Keeper.DiveStep.
    private const float Stretch = 24 / 120f;
    // In one-off moves a foot stays where it lands while its ankle is this close to standing height and slower than this.
    // A foothold further than LockReach from where the clip has the foot is given up for a new step.
    private const float LockHeight = .055f, LockSpeed = 1.6f, LockReach = .28f;

    private readonly Pose pose = new(), layer = new(), other = new(), sideways = new(), last = new();
    private readonly Quaternion[] cut = new Quaternion[Bone.Count];
    private Vector3 cutHips;
    private float cutAge = 1;
    private int signature;
    private readonly Vector3[] foothold = new Vector3[2], drift = new Vector3[2], ballWas = new Vector3[2];
    private readonly bool[] locked = new bool[2], stepping = new bool[2];
    private readonly float[] rise = new float[2];
    private float heading, lastTime = -1;
    private Vector3 lastPlace;
    private int footless;     // ticks for which the feet may not lock: airborne, sliding or lying
    // The body's own inertia: these follow the simulation without ever switching from one frame to the next.
    private float lean, leanRate, pitch, pitchRate, turnRate, brace, ready;
    private Vector2 travel;
    private Vector3 carry, stretch;     // how far the hips are carried after a boot that the leg alone would not bring to the ball
    private float busy;       // weight of whole-body actions, which carry their own head movement
    private Vector3 shift;    // displacement of the whole body towards a contact point

    private void ResetPose()
    {
        lastTime = -1;
        Array.Clear(locked);
        Array.Clear(drift);
        cutAge = 1;
        signature = 0;
    }

    private static float Ease(float start, float end, float t)
    {
        float x = Mathf.Clamp((t - start) / (end - start), 0, 1);
        return x * x * (3 - 2 * x);
    }

    // 0 to 1 between a and b, then back to 0 between c and d.
    private static float Window(float a, float b, float c, float d, float t) => Ease(a, b, t) * (1 - Ease(c, d, t));

    // mark: 0 none, 1 controlled player (ring and chevron), 2 next player a switch would select.
    public void Render(BodyFrame p, float time, int mark)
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
        busy = 0;
        shift = Vector3.Zero;
        footless = p.Position.Y > .02f ? 1 : 0;
        int now = 1;
        Gait(p, time);
        now = Emotion(p, time, now);
        now = Actions(p, now);
        Smooth(now, dt, jump);
        rig.Solve(pose);
        LeanBody(p);
        Shoulder(p);
        carry = jump ? Vector3.Zero : carry.MoveToward(stretch, 3.5f * dt);
        stretch = Vector3.Zero;
        rig.Move(shift);
        ReachBall(p);
        Signal(p, dt, jump);
        Plant(p, dt, jump);
        Look(p);
        Face(p, time, dt, jump);
        bool gloves = p.Keeper && p.Grip > 0;
        rig.Write(gloves ? .18f + .35f * p.Grip * (p.Holding ? 1 : 0) : Mathf.Lerp(.62f, .82f, Ease(3, 8, p.Speed)), gloves ? 1 : .08f,
            p.Cheer >= 0 ? .22f : p.Contact == Touch.Header ? .1f * Window(-.1f, 0, .1f, .3f, p.Age) : .02f + .05f * Ease(5, 8, p.Speed));
    }

    private BodyFrame Settle(BodyFrame p, float dt, bool jump)
    {
        var go = new Vector2(Mathf.Sin(p.Course), Mathf.Cos(p.Course)) * p.Speed;
        float set = p.Alert && !p.Holding ? 1 : 0;
        if (jump) (lean, leanRate, pitch, pitchRate, brace, ready, travel) = (p.Lean, 0, p.Pitch, 0, p.Brace, set, go);
        else
        {
            Spring(ref lean, ref leanRate, p.Lean, 13, dt);
            Spring(ref pitch, ref pitchRate, p.Pitch, 13, dt);
            brace = Mathf.Lerp(brace, p.Brace, 1 - Mathf.Exp(-14 * dt));
            ready = Mathf.MoveToward(ready, set, 3.5f * dt);
            travel = travel.Lerp(go, 1 - Mathf.Exp(-40 * dt));
        }
        float speed = travel.Length();
        return p with { Lean = lean, Pitch = pitch, Brace = brace, Speed = speed, Course = speed > .05f ? Mathf.Atan2(travel.X, travel.Y) : p.Course };
    }

    // Follow a value the way a mass on a critically damped spring does, 2 / stiff seconds behind.
    private static void Spring(ref float at, ref float rate, float to, float stiff, float dt)
    {
        rate += (stiff * stiff * (to - at) - 2 * stiff * rate) * dt;
        at += rate * dt;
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
        ring.Position = nextRing.Position = body.Position with { Y = .03f };
        chevron.Position = body.Position + Vector3.Up * (2.25f + .04f * Mathf.Sin(time * 5));
    }

    // Forward gaits are recorded at these speeds; between them the two neighbours are blended.
    private static readonly MotionClip[] Gaits = [Walk, Jog, Run, Fast, Sprint];

    private void SampleForward(float speed, float phase, Pose into)
    {
        int i = 0;
        while (i < Gaits.Length - 2 && speed > Gaits[i + 1].Speed) i++;
        Gaits[i].Sample(phase, into);
        float w = Mathf.Clamp((speed - Gaits[i].Speed) / (Gaits[i + 1].Speed - Gaits[i].Speed), 0, 1);
        if (w <= 0) return;
        Gaits[i + 1].Sample(phase, other);
        into.Blend(other, w);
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
        float moving = Ease(.12f, .95f, p.Speed);
        if (moving <= 0) return;
        float phase = p.Stride / Mathf.Tau, angle = Mathf.AngleDifference(heading, p.Course);
        float along = Mathf.Cos(angle), across = Mathf.Sin(angle);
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
            sideways.Blend(other, Ease(1.3f, 2.6f, p.Speed));
            layer.Blend(sideways, side);
        }
        // A set defender or keeper keeps the low stance of the trunk and arms while the legs move.
        if (set > 0) layer.BlendUpper(pose, .6f * set * (1 - Ease(2.5f, 5, p.Speed)));
        pose.Blend(layer, moving);
    }

    private int Emotion(BodyFrame p, float time, int now)
    {
        if (p.Cheer >= 0)
        {
            float w = Ease(0, .3f, p.Cheer);
            if (p.Speed > 1.5f)
            {
                Wings.Sample(p.Cheer / Wings.Duration + id * .31f, layer);
                pose.BlendUpper(layer, w * .9f);
                return 2;
            }
            if (p.Carry || id % 3 == 0 && p.Cheer < 2.4f)
            {
                Knees.Sample(p.Cheer - .1f, layer);
                pose.Blend(layer, w);
                footless = 1;
                return 3;
            }
            var clip = id % 5 == 1 ? Clap : Joy;
            clip.Sample(p.Cheer / clip.Duration + id * .23f, layer);
            pose.Blend(layer, w);
            footless = 1;
            return 4;
        }
        if (p.Gloom >= 0)
        {
            float w = Ease(0, .5f, p.Gloom);
            Despair.Sample(p.Gloom - id * .11f, layer, id % 2 == 0);
            pose.BlendUpper(layer, w * (1 - Ease(1, 3, p.Speed) * .7f));
            return 5;
        }
        return now;
    }

    // Whole-body clip on top of the gait. Returns the clip's signature, so that a change of clip is smoothed.
    private int Play(MotionClip clip, float t, bool mirror, float weight, int now, float hold = 1)
    {
        if (weight <= 0) return now;
        clip.Sample(t, layer, mirror);
        pose.Blend(layer, weight);
        busy = Mathf.Max(busy, weight * hold);
        return Math.Abs(HashCode.Combine(clip.Name.Length, clip.Frames, clip.Start, mirror)) | 8;
    }

    private int Actions(BodyFrame p, int now)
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
        if (p.Skill != Trick.None) now = PlaySkill(p, now);
        else if (p.TouchKind == 3 && p.Tap is > -.05f and < .4f && p.Contact != Touch.Chest && p.Dribble.Y < .7f)
            now = Play(Trap, p.Tap, p.TouchFoot == 0, Window(-.05f, .0f, .16f, .38f, p.Tap) * (1 - Ease(2, 4.5f, p.Speed)), now, .3f);
        switch (p.Contact)
        {
            case Touch.Instep or Touch.Laces when p.Kick is not (Kick.Throw or Kick.Header):
                now = PlayKick(p, now);
                break;
            case Touch.Header:
                now = PlayHeader(p, now);
                break;
            case var _ when p.Kick == Kick.Throw && t < .7f:
                now = Play(p.Keeper ? Roll : Throw, t, false, Window(-.42f, -.25f, .4f, .6f, t), now);
                break;
            case Touch.Chest:
                now = Play(Chest, t, id % 2 == 0, Window(-.05f, .02f, .25f, .5f, t), now);
                break;
            case Touch.Tackle or Touch.Block when !p.Slide:
                now = Play(Stab, t - .075f, left, Window(-.05f, .01f, .28f, .5f, t), now, .5f);
                break;
            case Touch.Tackle:
                now = Play(Slide, t, left, Window(-.05f, .03f, .92f, 1.12f, t), now);
                if (t is > 0 and < .62f) footless = 1;
                break;
            case Touch.Save:
                now = PlaySave(p, now);
                break;
        }
        if (p.Stumble is >= 0 and < .5f)
            now = Play(Stumble, p.Stumble, id % 2 == 0, .85f * Window(-.01f, .06f, .3f, .5f, p.Stumble), now, .5f);
        if (p.Fall is >= -.04f and < 1.95f)
        {
            now = Play(Fall, p.Fall, id % 2 == 0, Window(-.04f, .06f, 1.72f, 1.92f, p.Fall), now);
            if (p.Fall < 1.4f) footless = 1;
        }
        return now;
    }

    private int PlaySkill(BodyFrame p, int now)
    {
        bool left = p.Foot == 0;
        float t = p.SkillAge;
        return p.Skill switch
        {
            Trick.Stepover => Play(Stepover, t - .24f, left, Window(0, .06f, .56f, .72f, t), now, .4f),
            Trick.Feint => Play(Feint, t - .22f, left, Window(0, .06f, .46f, .62f, t), now, .4f),
            Trick.Drag or Trick.Roll => Play(Drag, t - .2f, left, Window(0, .06f, .42f, .6f, t), now, .4f),
            Trick.Spin => Play(Spin, t - .42f, left, Window(0, .1f, .72f, .95f, t), now),
            Trick.FakeShot => Play(Shot, Mathf.Min(t - .34f, -.10f - .3f * Mathf.Max(0, t - .24f)), left, Window(0, .1f, .24f, .42f, t), now),
            _ => now
        };
    }

    // The clip whose ball contact looks like this strike.
    private static MotionClip KickClip(BodyFrame p) => p.Kick switch
    {
        Kick.Volley or Kick.Punt => p.Target.Y > .45f ? Volley : Shot,
        Kick.Shot => p.Style switch { Style.Finesse or Style.LowFinesse => Drive, Style.Chip => Lob, _ => Shot },
        Kick.Cross => Drive,
        Kick.Loft => Lob,
        _ => p.Power > .72f ? Drive : Pass
    };

    private int PlayKick(BodyFrame p, int now)
    {
        var clip = KickClip(p);
        float t = p.Age, lead = Mathf.Clamp(p.Duration, .12f, .42f);
        // Running players flow back into their stride sooner.
        float finish = Mathf.Lerp(clip.End, .30f, Ease(2.5f, 6, p.Speed));
        float weight = Window(-lead - .02f, -lead * .45f, finish - .2f, finish, t);
        if (weight <= 0) return now;
        bool left = p.Foot == 0;
        shift += Towards(p, StrikeOf(clip, left), .42f) * Window(-lead, -lead * .3f, .06f, .36f, t);
        return Play(clip, t, left, weight, now);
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

    private int PlayHeader(BodyFrame p, int now)
    {
        float t = p.Age;
        // Standing reach: a ball below this is nodded with both feet on the ground.
        var clip = p.Target.Y / body.Scale.Y > StrikeOf(Nod, false).Y + .06f ? Header : Nod;
        float weight = Window(-.45f, -.28f, .42f, .62f, t);
        if (weight <= 0) return now;
        var strike = StrikeOf(clip, false);
        shift += Towards(p, strike, .3f) * Window(-.35f, -.05f, .05f, .4f, t);
        if (clip == Header)
        {
            // Free flight: the extra or missing height of the jump follows the same parabola as the clip's.
            float air = Mathf.Max(0, 1 - t * t / (.27f * .27f));
            shift.Y += Mathf.Clamp(p.Target.Y / body.Scale.Y - strike.Y, -.24f, .22f) * air;
            if (Mathf.Abs(t) < .27f) footless = 1;
        }
        return Play(clip, t, false, weight, now);
    }

    private int PlaySave(BodyFrame p, int now)
    {
        float t = p.Age;
        if (p.Dive == 0 && p.Slide)
        {
            // Up with both hands and down again on both feet: free flight around the moment of the catch.
            float up = t - Stretch, air = Mathf.Max(0, 1 - up * up / (.28f * .28f));
            shift.Y += Mathf.Clamp(p.Target.Y - 2.1f, 0, .6f) * air;
            if (air > 0) footless = 1;
            return Play(Catch, up, false, Window(-.2f, -.08f, .55f, .8f, up), now);
        }
        if (p.Dive == 0)
        {
            var clip = p.Target.Y > .75f ? Catch : Gather;
            return Play(clip, t, false, Window(-.045f, .01f, clip.End - .25f, clip.End, t) * (1 - Ease(2, 4, p.Speed)), now);
        }
        // The rise is a little faster than the keyed clip.
        float at = t - Stretch;
        if (at > .3f) at = .3f + (at - .3f) * 1.2f;
        float weight = Window(-.045f, .02f, 1.16f, 1.34f, at);
        if (weight <= 0) return now;
        bool left = p.Dive < 0;
        bool high = p.Altitude > .5f;
        now = Play(DiveMid, at, left, weight, now);
        (high ? DiveHigh : DiveLow).Sample(at, other, left);
        pose.Blend(other, weight * Mathf.Abs(p.Altitude - .5f) * 2);
        if (at is > -.1f and < .62f) footless = 1;
        return now | (left ? 16 : 32);
    }

    // When the clip changes, keep the old pose's offset from the new one and let it decay: motion has no cuts.
    private void Smooth(int now, float dt, bool jump)
    {
        const float settle = .2f;
        if (jump) cutAge = settle;
        else if (now != signature)
        {
            for (int i = 0; i < Bone.Count; i++) cut[i] = (last.Q[i] * pose.Q[i].Normalized().Inverse()).Normalized();
            cutHips = last.Hips - pose.Hips;
            cutAge = 0;
        }
        signature = now;
        if (cutAge < settle)
        {
            float w = 1 - Ease(0, settle, cutAge);
            for (int i = 0; i < Bone.Count; i++) pose.Q[i] = (Pose.Mix(Quaternion.Identity, cut[i], w) * pose.Q[i]).Normalized();
            pose.Hips += cutHips * w;
            cutAge += dt;
        }
        last.Copy(pose);
    }

    // Lean into turns, out of the feet: the angle whose tangent is the sideways acceleration over gravity, softened.
    private void LeanBody(BodyFrame p)
    {
        float free = 1 - busy;
        float roll = Mathf.Clamp(p.Lean, -.42f, .42f) * free, pitch = Mathf.Clamp(p.Pitch, -.30f, .22f) * free;
        if (Mathf.Abs(roll) + Mathf.Abs(pitch) < .002f) return;
        TiltHips(new Quaternion(Vector3.Back, -roll) * new Quaternion(Vector3.Right, -pitch));
        // The trunk returns half of the way upright and the head stays level.
        rig.Turn(Bone.Chest, new Quaternion(Vector3.Back, roll * .35f));
        rig.Turn(Bone.Neck, new Quaternion(Vector3.Back, roll * .5f));
    }

    // Tip the body over its feet. The boots keep their height and their angle to the grass and go half of the way with it.
    private void TiltHips(Quaternion tilt)
    {
        Span<Vector3> ankle = [rig.At[Bone.Foot(0)], rig.At[Bone.Foot(1)]];
        Span<Quaternion> foot = [rig.G[Bone.Foot(0)], rig.G[Bone.Foot(1)]];
        rig.Move(tilt * rig.At[0] - rig.At[0]);
        rig.Turn(Bone.Hips, tilt);
        for (int i = 0; i < 2; i++)
        {
            var with = rig.At[Bone.Foot(i)];
            rig.ReachFoot(i, new((with.X + ankle[i].X) * .5f, ankle[i].Y, (with.Z + ankle[i].Z) * .5f));
            rig.Turn(Bone.Foot(i), foot[i] * rig.G[Bone.Foot(i)].Inverse());
        }
    }

    // Shoulder to shoulder: the weight goes into the opponent and the arm on his side comes up between the two.
    private void Shoulder(BodyFrame p)
    {
        float push = p.Brace * (1 - busy), w = Mathf.Abs(push);
        if (w < .02f) return;
        TiltHips(new Quaternion(Vector3.Back, push * .15f));
        rig.Turn(Bone.Neck, new Quaternion(Vector3.Back, push * -.1f));
        int side = push > 0 ? 0 : 1;
        rig.Turn(Bone.Arm(side), new Quaternion(Vector3.Back, -.55f * push));
        rig.Turn(Bone.Fore(side), new Quaternion(Vector3.Right, .5f * w));
    }

    private void ReachBall(BodyFrame p)
    {
        // Dribbling touches and first touches: the boot meets the ball where the simulation played it.
        if (p.Tap is > -.05f and < .14f && p.TouchKind != 9 && p.Dribble.Y < .8f && busy < .6f)
            Boot(p.TouchFoot, body.ToLocal(p.Dribble), Window(-.05f, -.004f, .012f, .13f, p.Tap));
        bool kicked = p.Contact is Touch.Instep or Touch.Laces && p.Kick is not (Kick.Throw or Kick.Header);
        if (kicked && p.Age is > -.08f and < .1f)
            Boot(p.Foot, body.ToLocal(p.Target), Window(-.08f, -.002f, .004f, .09f, p.Age));
        if (p.Contact is Touch.Tackle or Touch.Block && !p.Slide && p.Age is > 0 and < .3f)
        {
            var to = body.ToLocal(p.Target);
            if (to.Z < -.2f && to.LengthSquared() < 1.4f) Boot(p.Foot, to, Window(.02f, .07f, .1f, .26f, p.Age));
        }
        // In a jump the hands go up before the ball is in them.
        float grip = p.Contact == Touch.Save && p.Dive == 0 && p.Slide ? Mathf.Max(p.Grip, Window(-.17f, -.03f, .06f, .3f, p.Age - Stretch)) : p.Grip;
        int hands = grip > p.Grip ? 3 : p.Hands;
        if (grip <= 0 || hands == 0) return;
        var ball = body.ToLocal(p.Target);
        int near = hands == 1 ? 0 : hands == 2 ? 1 : ball.X < rig.At[0].X ? 0 : 1;
        if (!p.Holding || p.Contact == Touch.Save && p.Age < .5f)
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
    private void Signal(BodyFrame p, float dt, bool jump)
    {
        if (prop == null) return;
        signal = jump ? 0 : Mathf.MoveToward(signal, p.Gesture == Gesture.None ? 0 : 1, dt * 4);
        bool card = p.Gesture is Gesture.YellowCard or Gesture.RedCard;
        if (signal > 0)
        {
            var shoulder = rig.At[Bone.Arm(1)];
            var to = p.Gesture == Gesture.Point ? new Vector3(.34f, .06f, -.42f) : new Vector3(.10f, .52f, -.10f);
            rig.ReachHand(1, rig.At[Bone.Hand(1)].Lerp(shoulder + to, Ease(0, 1, signal)));
        }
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

    // Bring a boot's tip to the near side of the ball.
    private void Boot(int side, Vector3 ball, float weight)
    {
        if (weight <= 0) return;
        var toe = rig.Toe(side);
        var from = toe - ball;
        if (from.Z < .02f) from.Z = .06f;
        from.Y = Mathf.Clamp(from.Y, -.03f, .05f);
        var surface = ball + from.Normalized() * MathGame.R / body.Scale.Y;
        // Carry the hips the part of the way that the leg cannot stretch.
        Vector3 hip = rig.At[Bone.Thigh(side)], reach = rig.At[Bone.Foot(side)] + (surface - toe) * weight - hip;
        float beyond = reach.Length() - (rig.Thigh + rig.Shin) * .995f;
        if (beyond > 0) stretch = reach.Normalized() * Mathf.Min(beyond, .14f);
        rig.Move(carry);
        rig.ReachFoot(side, rig.At[Bone.Foot(side)] + surface - rig.Toe(side) + (toe - surface) * (1 - weight));
        locked[side] = false;
        reaching[side] = weight;
    }

    // Hold each standing foot at the spot where it landed. The lock sits at the ball of the foot, so the heel can lift.
    private void Plant(BodyFrame p, float dt, bool jump)
    {
        Span<Vector3> target = stackalloc Vector3[2];
        float drop = 0;
        for (int i = 0; i < 2; i++)
        {
            var ankle = rig.At[Bone.Foot(i)];
            var ground = body.ToGlobal(rig.Ball(i));
            float pace = jump || dt <= 0 ? 9 : new Vector2(ground.X - ballWas[i].X, ground.Z - ballWas[i].Z).Length() / dt, sole = rig.Sole(i);
            ballWas[i] = ground;
            // The gait knows which foot carries the weight. In a one-off move it is the low and slow one.
            bool loaded = busy < .3f ? pose.Weight[i] > (locked[i] ? .35f : .6f)
                : ankle.Y < rig.AnkleHeight + LockHeight && sole < .03f && pace < LockSpeed + (locked[i] ? 1.2f : 0) + p.Speed * .12f;
            if (jump || footless > 0 || reaching[i] > 0) loaded = false;
            if (jump) drift[i] = Vector3.Zero;
            if (!loaded || drift[i].Length() < .05f) stepping[i] = false;
            if (loaded && !locked[i] && !stepping[i]) foothold[i] = ground + drift[i];
            locked[i] = loaded && !stepping[i];
            if (locked[i])
            {
                drift[i] = foothold[i] - ground;
                drift[i].Y = 0;
                if (drift[i].Length() > LockReach) (locked[i], stepping[i]) = (false, true);
            }
            if (!locked[i] && dt > 0) drift[i] *= Mathf.Exp(-dt * 13);
            // A standing foot touches the grass, a moving one clears it, and boots never cut into the pitch.
            float up = footless > 0 || busy >= .3f ? 0 : locked[i] ? -sole : stepping[i] ? .05f : Mathf.Max(0, .03f - sole);
            rise[i] = jump ? 0 : Mathf.Lerp(rise[i], up, 1 - Mathf.Exp(-Mathf.Max(dt, 0) * (locked[i] ? 60 : 25)));
            target[i] = ankle + (body.GlobalTransform.Basis.Inverse() * drift[i] + Vector3.Up * rise[i]) * (1 - reaching[i]);
            if (sole + rise[i] < 0) target[i].Y -= sole + rise[i];
            reaching[i] = 0;
            if (footless == 0)
            {
                // Sink the hips when a planted foot would be out of reach.
                var hip = rig.At[Bone.Thigh(i)];
                float flat = new Vector2(target[i].X - hip.X, target[i].Z - hip.Z).Length(), leg = (rig.Thigh + rig.Shin) * .985f;
                if (locked[i] && flat < leg) drop = Mathf.Max(drop, hip.Y - target[i].Y - Mathf.Sqrt(leg * leg - flat * flat));
            }
        }
        sink = jump ? 0 : Mathf.Lerp(sink, Mathf.Clamp(drop, 0, .09f), 1 - Mathf.Exp(-Mathf.Max(dt, 0) * 25));
        if (sink > .0005f) rig.Move(Vector3.Down * sink);
        for (int i = 0; i < 2; i++) rig.ReachFoot(i, target[i]);
    }

    // Eyes on the ball: turn the head from where the clip points it, as far as a neck goes.
    private void Look(BodyFrame p)
    {
        float free = (1 - busy * .85f) * (p.Cheer >= 0 || p.Gloom >= 0 ? 0 : 1);
        if (free <= .01f) return;
        var forward = rig.Forward(Bone.Head);
        float yaw = Mathf.Atan2(-forward.X, -forward.Z), pitch = Mathf.Asin(Mathf.Clamp(forward.Y, -1, 1));
        float turn = Mathf.Clamp(Mathf.AngleDifference(yaw, p.Gaze), -1, 1), nod = Mathf.Clamp(p.Nod - pitch, -.6f, .7f);
        for (int k = 0; k < 2; k++)
        {
            float share = (k == 0 ? .4f : .6f) * free;
            var axis = rig.G[Bone.Neck + k] * Vector3.Right;
            rig.Turn(Bone.Neck + k, new Quaternion(Vector3.Up, turn * share) * new Quaternion(axis.Normalized(), nod * share));
        }
    }

    // Readings for the gameplay scenarios and the smoke test.
    public Vector3 Position => body.Position;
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
    public Vector3 ChestAt => body.ToGlobal(rig.At[Bone.Chest]);
    public Vector3 ToeAt(int leg) => body.ToGlobal(rig.Toe(leg));
    public Vector3 AnkleAt(int leg) => body.ToGlobal(rig.At[Bone.Foot(leg)]);
    public Vector3 SoleAt(int leg) => body.ToGlobal(rig.Ball(leg));
    public float SoleHeight(int leg) => rig.Sole(leg) * body.Scale.Y;
    public bool Planted(int leg) => locked[leg];
    public float AnkleHeight => rig.AnkleHeight * body.Scale.Y;
    public float GloveGap(Vector3 target) => Mathf.Min(body.ToGlobal(rig.PalmAt(0)).DistanceTo(target), body.ToGlobal(rig.PalmAt(1)).DistanceTo(target));
    public float HandHeight() => Mathf.Max(body.ToGlobal(rig.PalmAt(0)).Y, body.ToGlobal(rig.PalmAt(1)).Y);
    public float LowestAnkle() => Mathf.Min(AnkleAt(0).Y, AnkleAt(1).Y);
    public Vector3 BodyLocal(int leg) => rig.At[Bone.Foot(leg)] * body.Scale.Y;
}
