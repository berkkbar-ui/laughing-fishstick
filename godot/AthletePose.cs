using Godot;
using FootballSim;
using System;

// Blender action sampler and contact solver for the skinned Blender rig.
// Axes: forward is -Z, right is +X. A positive X rotation swings a hanging limb forward.
// Render() is the only writer of every joint. It builds a Pose from the run cycle, layers the current action on top,
// writes the joints, plants the feet and hands with IK, then copies the joints to the skeleton.
internal sealed partial class Athlete
{
    // Joint angles in radians before IK. Index 0 is the left limb and 1 the right.
    private sealed class Pose
    {
        public readonly float[] Thigh = new float[2], Shin = new float[2], Foot = new float[2];
        public readonly float[] Arm = new float[2], ArmOut = new float[2], Fore = new float[2];
        public float HipsPitch, HipsRoll, HipsYaw, SpinePitch, SpineYaw, Lift;
        // Set by actions that take the pelvis off its running height.
        public float? Pelvis;
    }

    // How strongly each action shows in this frame, from 0 to 1.
    private struct Weights
    {
        public float Kick, Progress, Stab, Slide, Jump, Chest, Save, Cheer, Dive, Side;
        // A foot stays planted only while the body is upright and running or standing.
        public readonly bool Grounded(float fall) => Slide + Save + Jump + Stab + fall + Cheer < .015f;
    }

    private readonly Pose pose = new();
    private readonly Vector3[] support = new Vector3[2];
    private readonly bool[] planting = new bool[2];
    private float heading, lastTime = -1;

    private void ResetPose()
    {
        lastTime = -1;
        Array.Clear(planting);
    }

    private static float Ease(float start, float end, float t)
    {
        float x = Mathf.Clamp((t - start) / (end - start), 0, 1);
        return x * x * (3 - 2 * x);
    }

    private static float Envelope(float age, float peak, float end) =>
        age < 0 ? 0 : Ease(0, peak, age) * (1 - Ease(peak, end, age));

    // Blender tracks are sampled in degrees, with the active side mirrored at playback.
    private static float Key(float[] clip, float phase, int channel)
    {
        int end = clip.Length / 7 - 1;
        float t = Mathf.Clamp(phase, 0, 1) * end;
        int i = Math.Min(end - 1, (int)t);
        float u = t - i; u = u * u * (3 - 2 * u);
        return Mathf.DegToRad(Mathf.Lerp(clip[i * 7 + channel], clip[i * 7 + channel + 7], u));
    }

    // Solve in parent space to remove the player's non-uniform height and width scaling.
    private static void ReachIK(Node3D upper, Node3D lower, Vector3 target, float a, float b, Vector3 pole, float weight)
    {
        var v = upper.GetParent<Node3D>().ToLocal(target) - upper.Position;
        float d = Mathf.Clamp(v.Length(), Mathf.Abs(a - b) + .001f, a + b - .0001f);
        var dir = v.Normalized();
        var plane = (pole - dir * dir.Dot(pole)).Normalized();
        if (dir.IsZeroApprox() || plane.IsZeroApprox()) return;
        float x = (a * a - b * b + d * d) / (2 * d);
        var bend = dir * x + plane * Mathf.Sqrt(Mathf.Max(0, a * a - x * x));
        var q = new Quaternion(Vector3.Down, bend.Normalized());
        upper.Quaternion = upper.Quaternion.Slerp(q, weight);
        lower.Quaternion = lower.Quaternion.Slerp(q.Inverse() * new Quaternion(Vector3.Down, (dir * d - bend).Normalized()), weight);
    }

    private static int SideOf(int limb) => limb == 0 ? -1 : 1;

    // mark: 0 none, 1 controlled player (ring and chevron), 2 next player a switch would select.
    public void Render(BodyFrame p, float time, int mark)
    {
        float dt = time - lastTime;
        lastTime = time;
        PlaceBody(p, time, dt, mark);
        float run = Mathf.Clamp(p.Speed / 7.5f, 0, 1), breathe = Mathf.Sin(2.6f * time + id * 1.7f);
        var w = Weigh(p);
        Locomotion(p, run, breathe);
        if (w.Kick > 0) PoseKick(p, w);
        if (w.Stab > 0) PoseStab(p, w.Stab);
        if (w.Jump > 0) PoseHeader(p, w.Jump);
        if (w.Chest > 0) PoseChest(w.Chest);
        if (w.Slide > 0) PoseSlide(p, w.Slide);
        if (w.Dive > 0) PoseDive(p, w);
        if (w.Cheer > 0) PoseCheer(p, w.Cheer);
        if (p.Sad) PoseSlump();
        WriteJoints(p, w, run, breathe);
        if (p.Grip > 0) LeanToSave(p);
        for (int i = 0; i < 2; i++)
        {
            float phase = PlantFoot(i, p, w, dt);
            PoseExtremities(i, p, run, phase);
        }
        WriteSkeleton();
    }

    private void PlaceBody(BodyFrame p, float time, float dt, int mark)
    {
        body.Position = p.Position;
        // The simulation pivots its facing almost instantly; the rig turns at an athletic 10 rad/s.
        heading = dt <= 0 || dt > .1f ? p.Heading
            : heading + Mathf.Clamp(Mathf.AngleDifference(heading, p.Heading), -10 * dt, 10 * dt);
        body.Rotation = new(0, heading, 0);
        ring.Visible = chevron.Visible = mark == 1;
        nextRing.Visible = mark == 2;
        ring.Position = nextRing.Position = body.Position + Vector3.Up * .058f;
        chevron.Position = body.Position + Vector3.Up * (2.45f + .08f * Mathf.Sin(time * 5));
    }

    private static Weights Weigh(BodyFrame p)
    {
        // The visible lead-in (negative Age) is back-filled from the simulation's event a few ticks ahead.
        float age = p.Age, pre = age < 0 ? Ease(-.045f, 0, age) : 1;
        float progress = age < 0 ? .6f * (1 + age / Mathf.Max(.008f, p.Duration)) : .6f + .4f * age / .29f;
        bool lunge = p.Contact is Touch.Tackle or Touch.Block && !p.Slide;
        float save = p.Contact == Touch.Save ? pre * (1 - Ease(.4f, .95f, age)) : 0;
        return new Weights
        {
            Progress = progress,
            Kick = p.Contact is Touch.Instep or Touch.Laces ? Ease(0, .17f, progress) * (1 - Ease(.81f, 1, progress)) : 0,
            Stab = lunge ? pre * (1 - Ease(.2f, .42f, age)) : 0,
            Slide = p.Slide && p.Contact == Touch.Tackle ? pre * (1 - Ease(.25f, .46f, age)) : 0,
            Jump = p.Contact == Touch.Header ? pre * (age < 0 ? .3f : (.3f + .7f * Ease(0, .12f, age)) * (1 - Ease(.12f, .45f, age))) : 0,
            Chest = p.Contact == Touch.Chest ? pre * (1 - Ease(.1f, .4f, age)) : 0,
            Save = save,
            Cheer = p.Cheer >= 0 ? Ease(0, .25f, p.Cheer) : 0,
            Side = save > 0 ? p.Dive * save + p.Reach * (1 - save) : p.Reach,
            Dive = Mathf.Max(save, Mathf.Abs(p.Reach) * .85f)
        };
    }

    // One channel of the walk, jog and sprint clips blended by speed, at a point u of the stride.
    private static float Cycle(BodyFrame p, float u, int channel)
    {
        float jog = Key(p.Carry ? Moves.Carry : Moves.Jog, u, channel);
        float walk = Mathf.Lerp(Key(Moves.Walk, u, channel), jog, Ease(1, 4, p.Speed));
        return Mathf.Lerp(walk, Key(Moves.Sprint, u, channel), Ease(4.5f, 8, p.Speed));
    }

    // Left leg at phase, right leg opposite; arms counter-swing their opposite leg.
    private void Locomotion(BodyFrame p, float run, float breathe)
    {
        float speed = p.Speed, lean = Mathf.Clamp(p.Lean, -.5f, .5f), forward = Mathf.Clamp(p.Pitch, -.5f, .5f);
        float stance = .06f + .04f * run + .1f * p.Shield + (p.Keeper ? .3f : 0);
        float baseKnee = .12f + (p.Keeper ? .4f : 0) + .12f * p.Shield;
        float gait = Ease(.1f, 1.4f, speed), braking = Ease(.08f, .45f, -forward);
        for (int i = 0; i < 2; i++)
        {
            float u = Mathf.PosMod((p.Stride + (i == 0 ? 0 : Mathf.Pi)) / Mathf.Tau, 1);
            pose.Thigh[i] = Mathf.Lerp(stance + baseKnee * .45f, Cycle(p, u, 0), gait);
            pose.Shin[i] = Mathf.Lerp(baseKnee, Cycle(p, u, 1), gait);
            pose.Foot[i] = Cycle(p, u, 2) * gait;
            pose.Arm[i] = Mathf.Lerp(-.1f, Cycle(p, u, 3), gait);
            pose.ArmOut[i] = SideOf(i) * (.1f + .12f * run + .5f * p.Shield + (p.Rushing ? .2f : 0) + (p.Keeper ? .55f : 0) + .03f * breathe);
            pose.Fore[i] = Mathf.Lerp(.34f, Cycle(p, u, 4), gait) + (p.Keeper ? .48f : 0);
            pose.Shin[i] = Mathf.Lerp(pose.Shin[i], Key(Moves.Brake, .48f, 1), braking * .55f);
            if (i == p.TouchFoot && p.Tap < .22f)
            {
                float tap = Ease(-.042f, 0, p.Tap) * (1 - Ease(.045f, .22f, p.Tap));
                pose.Thigh[i] = Mathf.Lerp(pose.Thigh[i], Key(Moves.Receive, .42f + p.Tap * 2, 0), tap * (p.TouchKind == 3 ? .9f : .58f));
            }
        }
        float amp = Mathf.Clamp(.3f + speed * .1f, 0, .82f) * Ease(.25f, 1.3f, speed);
        float swing = .87f * amp * (p.Carry ? .85f : 1);
        pose.SpinePitch = -(.06f + .2f * run + (p.Carry ? .1f : 0) + (p.Keeper ? .25f : 0)) - forward * .5f;
        pose.SpineYaw = .12f * swing * Mathf.Sin(p.Stride);
        pose.HipsPitch = 0;
        pose.HipsRoll = -lean * .6f;
        pose.HipsYaw = -pose.SpineYaw * .8f;
        pose.Lift = 0;
        pose.Pelvis = null;
    }

    private static float[] KickClip(BodyFrame p) => p.Contact == Touch.Laces ? Moves.Drive : Moves.Pass;

    private static void Blend(float[] limb, int i, float target, float weight) => limb[i] = Mathf.Lerp(limb[i], target, weight);

    private void PoseKick(BodyFrame p, in Weights w)
    {
        int lead = p.Foot, other = 1 - lead, sign = SideOf(lead);
        var clip = KickClip(p);
        float kick = w.Kick, at = w.Progress;
        Blend(pose.Thigh, lead, Key(clip, at, 0), kick);
        Blend(pose.Shin, lead, Key(clip, at, 1), kick);
        Blend(pose.Foot, lead, Key(clip, at, 2), kick);
        Blend(pose.Arm, lead, Key(clip, at, 3), kick);
        Blend(pose.Fore, lead, Key(clip, at, 4), kick);
        Blend(pose.ArmOut, other, -sign * .86f, kick);
        Blend(pose.Arm, other, .73f, kick);
        pose.HipsRoll += sign * kick * Key(clip, at, 6);
        pose.HipsYaw += sign * kick * Mathf.Lerp(-.23f, .34f, Ease(.24f, .78f, at));
        pose.SpineYaw -= pose.HipsYaw * .82f;
        pose.SpinePitch = Mathf.Lerp(pose.SpinePitch, Key(clip, at, 5), kick);
    }

    // Standing tackle or block.
    private void PoseStab(BodyFrame p, float stab)
    {
        int lead = p.Foot, other = 1 - lead;
        float t = .18f + p.Age * 1.9f;
        Blend(pose.Thigh, lead, Key(Moves.Tackle, t, 0), stab);
        Blend(pose.Shin, lead, Key(Moves.Tackle, t, 1), stab);
        pose.SpinePitch -= stab * .36f;
        pose.ArmOut[other] -= SideOf(lead) * stab * .62f;
    }

    private void PoseHeader(BodyFrame p, float jump)
    {
        pose.Lift += .38f * jump;
        pose.SpinePitch += Mathf.Lerp(.3f, -.4f, Ease(0, .15f, p.Age)) * jump;
        for (int i = 0; i < 2; i++)
        {
            Blend(pose.Thigh, i, .5f, jump);
            Blend(pose.Shin, i, .9f, jump);
            Blend(pose.Arm, i, 1.2f, jump);
            pose.ArmOut[i] += SideOf(i) * .5f * jump;
        }
    }

    private void PoseChest(float chest)
    {
        pose.SpinePitch += .3f * chest;
        for (int i = 0; i < 2; i++) pose.ArmOut[i] += SideOf(i) * .55f * chest;
    }

    private void PoseSlide(BodyFrame p, float slide)
    {
        int lead = p.Foot, other = 1 - lead;
        pose.HipsPitch = 1.3f * slide;
        pose.Pelvis = Mathf.Lerp(.93f, .34f, slide);
        Blend(pose.Thigh, lead, Key(Moves.Slide, p.Age * 2, 0), slide);
        Blend(pose.Shin, lead, .05f, slide);
        Blend(pose.Thigh, other, .5f, slide);
        Blend(pose.Shin, other, 1.5f, slide);
        pose.SpinePitch += -.85f * slide;
        Blend(pose.Arm, 0, -.3f, slide);
        Blend(pose.ArmOut, 0, -1.1f, slide);
        Blend(pose.Arm, 1, 2.2f, slide);
        Blend(pose.ArmOut, 1, .3f, slide);
    }

    // Directional dive: lateral roll toward the ball, arms fully extended overhead, legs trailing.
    private void PoseDive(BodyFrame p, in Weights w)
    {
        float dive = w.Dive;
        float roll = -Mathf.Sign(w.Side) * (1.4f - .55f * p.Altitude) * dive * Mathf.Min(1, .35f + Mathf.Abs(w.Side));
        pose.HipsRoll += roll;
        if (w.Save > 0) pose.Pelvis = Mathf.Lerp(.93f, .5f + .35f * p.Altitude, w.Save);
        pose.Lift += .25f * p.Altitude * w.Save;
        for (int i = 0; i < 2; i++)
        {
            Blend(pose.Arm, i, Key(Moves.Dive, .26f + p.Age * .74f, 3) + .15f * p.Altitude, dive);
            Blend(pose.Fore, i, .12f, dive);
            Blend(pose.ArmOut, i, SideOf(i) * .12f, dive);
            Blend(pose.Thigh, i, -.25f - .2f * i, dive);
            Blend(pose.Shin, i, .5f + .5f * i, dive);
        }
        pose.SpinePitch = Mathf.Lerp(pose.SpinePitch, -.1f, dive);
    }

    private void PoseCheer(BodyFrame p, float cheer)
    {
        float hop = Mathf.Abs(Mathf.Sin(p.Cheer * 9));
        pose.Lift += .13f * hop * cheer;
        pose.SpinePitch += .15f * cheer;
        for (int i = 0; i < 2; i++)
        {
            Blend(pose.Arm, i, Key(Moves.Celebrate, .4f + .32f * hop, 3), cheer);
            Blend(pose.ArmOut, i, SideOf(i) * .45f, cheer);
            Blend(pose.Fore, i, .35f, cheer);
        }
    }

    // Head down, hands toward the hips after conceding.
    private void PoseSlump()
    {
        pose.SpinePitch -= .2f;
        for (int i = 0; i < 2; i++)
        {
            pose.Arm[i] = .1f;
            pose.Fore[i] = 1.2f;
            pose.ArmOut[i] += SideOf(i) * .35f;
        }
    }

    private void WriteJoints(BodyFrame p, in Weights w, float run, float breathe)
    {
        float y = .945f - .096f * Ease(.15f, 3, p.Speed) + .014f * run * Mathf.Cos(2 * p.Stride + 1.4f)
            - (p.Keeper ? .056f : 0) + .019f * w.Kick;
        y = (pose.Pelvis ?? y) + pose.Lift + .005f * breathe;
        hips.Position = new(-SideOf(p.Foot) * .05f * w.Kick, Mathf.Lerp(y, .26f, p.Fall), 0);
        hips.Rotation = new(Mathf.Lerp(pose.HipsPitch, -1.22f, p.Fall), pose.HipsYaw, pose.HipsRoll);
        float pitch = pose.SpinePitch, yaw = pose.SpineYaw;
        spine.Rotation = new(pitch, yaw, .02f * breathe);
        ribs.Rotation = new(pitch * .18f + .012f * breathe, yaw * .35f, 0);
        ribcage.Rotation = new(pitch * .12f + .02f * breathe, yaw * .2f, 0);
        neck.Rotation = new(-pitch * .4f, p.Gaze * .35f, 0);
        head.Rotation = new(-pitch * .35f - (p.Sad ? .3f : 0), p.Gaze * .65f, 0);
        jaw.Rotation = new(.08f * w.Cheer + .12f * w.Jump + .04f * Mathf.Max(0, breathe), 0, 0);
        for (int i = 0; i < 2; i++)
        {
            int side = SideOf(i);
            float thigh = pose.Thigh[i], shin = pose.Shin[i], arm = pose.Arm[i], fore = pose.Fore[i];
            clav[i].Rotation = new(arm * .08f, 0, side * (.05f + .1f * run) + pose.HipsRoll * .15f);
            shoulder[i].Rotation = new(Mathf.Lerp(arm, Key(Moves.Fall, .5f, 3), p.Fall), 0, pose.ArmOut[i]);
            biceps[i].Rotation = new(shoulder[i].Rotation.X * .18f, 0, 0);
            elbow[i].Rotation = new(fore, 0, 0);
            twist[i].Rotation = new(0, side * fore * .22f, 0);
            hip[i].Rotation = new(thigh, 0, side * .05f);
            quad[i].Rotation = new(thigh * .12f, 0, 0);
            knee[i].Rotation = new(-shin, 0, 0);
            calf[i].Rotation = new(-shin * .16f, 0, 0);
            ankle[i].Rotation = new(pose.Foot[i], 0, 0);
        }
    }

    // Lean from the pelvis when a low or wide save lies beyond shoulder reach.
    private void LeanToSave(BodyFrame p)
    {
        int near = p.Hands == 1 ? 0 : p.Hands == 2 ? 1
            : shoulder[0].GlobalPosition.DistanceSquaredTo(p.Target) < shoulder[1].GlobalPosition.DistanceSquaredTo(p.Target) ? 0 : 1;
        Vector3 d = p.Target - shoulder[near].GlobalPosition;
        if (d.Length() > .63f) hips.GlobalPosition += d.Normalized() * Mathf.Min(.62f, d.Length() - .63f) * p.Grip;
    }

    // Moves one ankle with IK: planted while it bears weight, clear of the turf in recovery, and through the ball
    // on a kick or dribble touch. Returns the foot's stride phase relative to its landing.
    private float PlantFoot(int i, BodyFrame p, in Weights w, float dt)
    {
        float step = MathGame.StepLength(p.Speed), stance = Mathf.Min(.47f, .278f / step);
        float u = Mathf.PosMod(p.Stride / Mathf.Tau + .5f * i, 1), phase = u > .88f ? u - 1 : u;
        float kick = w.Kick;
        bool lead = i == p.Foot, brace = kick > .01f && !lead, mobile = w.Grounded(p.Fall), walking = p.Speed > .15f;
        float load = walking ? Ease(-.105f, 0, phase) * (1 - Ease(stance, stance + .11f, phase)) : 1;
        if (brace) load = Mathf.Max(load, kick);
        if (!mobile) load = 0;
        if (lead) load *= 1 - kick;
        Vector3 desired = body.ToGlobal(new Vector3(SideOf(i) * HipX, Ankle, brace ? -.13f : walking ? step * (2 * phase - stance) : 0));
        if (load > 0)
        {
            if (!planting[i] || dt < 0 || dt > .1f || desired.DistanceTo(support[i]) > .32f) support[i] = desired;
            desired = support[i];
        }
        planting[i] = load > 0;
        if (mobile && walking && kick == 0)
        {
            // Interpolate the end effector, with toe-off clearance before recovery.
            var swing = ankle[i].GlobalPosition;
            swing.Y = Mathf.Max(.133f, swing.Y);
            desired = swing.Lerp(desired, load);
            float edge = Mathf.Max(-phase, phase - stance);
            desired.Y = Mathf.Max(desired.Y, Ankle * body.Scale.Y + .058f * Ease(0, .053f, edge));
            load = 1;
        }
        float hit = kick * (1 - Ease(0, p.Age < 0 ? .07f : .055f, Mathf.Abs(p.Age)));
        if (lead && hit > 0)
        {
            // Continue the swing through contact. The ball accelerates away independently.
            float arc = Mathf.Clamp(p.Age, -.045f, .055f);
            var boot = p.Target + Forward.Normalized() * (arc * (KickClip(p) == Moves.Drive ? 6.6f : 4.8f) - .11f - .196f * body.Scale.Z);
            boot.Y += Mathf.Max(0, arc) * 1.65f - .025f;
            desired = desired.Lerp(boot, hit);
            load = Mathf.Max(load, hit);
        }
        else if (i == p.TouchFoot && mobile && kick == 0 && p.Tap < .105f)
        {
            float tap = Ease(-.042f, 0, p.Tap) * (1 - Ease(.005f, .105f, p.Tap));
            var point = p.Dribble - Forward.Normalized() * .293f - Vector3.Up * .024f;
            point.Y = Mathf.Max(point.Y, .098f);
            desired = desired.Lerp(point, tap);
            load = Mathf.Max(load, tap);
        }
        if (mobile && ankle[i].GlobalPosition.Y < Ankle && load < 1)
        {
            var raised = ankle[i].GlobalPosition;
            raised.Y = Ankle;
            desired = raised.Lerp(desired, load);
            load = 1;
        }
        if (load > 0)
        {
            ReachIK(hip[i], knee[i], desired, Thigh, Shin, Vector3.Forward, load);
            ankle[i].Quaternion = ankle[i].Quaternion.Slerp(FlatFoot(i).GetRotationQuaternion(), load);
        }
        if (mobile && ankle[i].GlobalPosition.Y < Ankle - .001f)
        {
            var ground = ankle[i].GlobalPosition;
            ground.Y = Ankle;
            ReachIK(hip[i], knee[i], ground, Thigh, Shin, Vector3.Forward, 1);
            ankle[i].Basis = FlatFoot(i);
        }
        return phase - stance;
    }

    // The ankle rotation that keeps the sole level under the posed leg.
    private Basis FlatFoot(int i) => (hips.Basis * hip[i].Basis * knee[i].Basis).Inverse();

    private void PoseExtremities(int i, BodyFrame p, float run, float pushOff)
    {
        int side = SideOf(i);
        toe[i].Rotation = new(.24f * run * Envelope(pushOff, .055f, .15f), 0, 0);
        for (int f = 0; f < 5; f++)
            fingers[i, f].Rotation = new(0, 0, -side * (f == 4 ? .19f : p.Keeper ? .12f + p.Grip * .44f : .38f + .095f * f + .2f * run));
        wrist[i].Rotation = new(.17f * (1 - p.Grip), side * .35f, -side * .13f);
        if ((p.Hands & (1 << i)) != 0 && p.Grip > 0)
            ReachIK(shoulder[i], elbow[i], p.Target + body.Basis.X * side * .08f, .30f, .355f, new Vector3(side, -1, .35f), p.Grip);
    }

    private void WriteSkeleton()
    {
        for (int b = 0; b < bones.Length; b++)
        {
            var (index, joint, rest) = bones[b];
            Basis local = skeleton.GetBoneRest(index).Basis.Orthonormalized() * rest.Inverse() * joint.Basis * rest;
            skeleton.SetBonePoseRotation(index, local.GetRotationQuaternion());
        }
        skeleton.SetBonePosePosition(bones[0].index, hips.Position);
    }
}
