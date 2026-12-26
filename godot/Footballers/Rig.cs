using Godot;
using System;

// Forward and inverse kinematics of one footballer's skeleton in the body's frame, in metres.
internal sealed class Rig
{
    public Skeleton3D Skeleton => skeleton;
    private readonly Skeleton3D skeleton;
    // Per motion bone: joint offset from its parent in the T-pose.
    private readonly Vector3[] offset = new Vector3[Bone.Count];
    // Per skeleton bone: its global T-pose rotation and the inverse of its parent's.
    private readonly Quaternion[] tpose, inverseParent;
    private readonly int[] parent, driver;
    // S swing of an upper limb, T forearm twist, C calf twist, F finger, B its middle joint, J jaw, R turns with its motion bone.
    private readonly char[] kinds;
    private readonly string[] names;
    private readonly Quaternion[] world;
    private readonly int hipsBone;
    public readonly Quaternion[] G = new Quaternion[Bone.Count];
    public readonly Vector3[] At = new Vector3[Bone.Count];
    public readonly float Thigh, Shin, Upper, Lower, AnkleHeight;
    // Scale of the hips' path from the body on which the clips were made to this one.
    public readonly float Fit;
    // Boot tip ahead of the toe joint, and palm beyond the wrist.
    private static readonly Vector3 ToeTip = new(0, -.004f, -.075f);
    private const float Palm = .095f;

    public Rig(Node model)
    {
        skeleton = (Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0];
        int n = skeleton.GetBoneCount();
        tpose = new Quaternion[n];
        inverseParent = new Quaternion[n];
        parent = new int[n];
        driver = new int[n];
        kinds = new char[n];
        names = new string[n];
        world = new Quaternion[n];
        var place = new Vector3[n];
        var player = (AnimationPlayer)model.FindChildren("*", "AnimationPlayer", true, false)[0];
        var clip = player.GetAnimation("TPose");
        var local = new Quaternion[n];
        for (int b = 0; b < n; b++) local[b] = skeleton.GetBoneRest(b).Basis.GetRotationQuaternion();
        for (int t = 0; t < clip.GetTrackCount(); t++)
            if (clip.TrackGetType(t) == Animation.TrackType.Rotation3D)
                local[skeleton.FindBone(clip.TrackGetPath(t).GetConcatenatedSubNames())] = (Quaternion)clip.TrackGetKeyValue(t, 0);
        player.QueueFree();
        for (int b = 0; b < n; b++)
        {
            int up = parent[b] = skeleton.GetBoneParent(b);
            if (up >= b) throw new InvalidOperationException("Bones must follow their parents");
            var before = up < 0 ? Quaternion.Identity : tpose[up];
            tpose[b] = (before * local[b]).Normalized();
            place[b] = (up < 0 ? Vector3.Zero : place[up]) + before * skeleton.GetBoneRest(b).Origin;
            inverseParent[b] = before.Inverse();
            string name = names[b] = skeleton.GetBoneName(b);
            driver[b] = Driver(name);
            kinds[b] = name[..^1] is "Arm" or "Thigh" ? 'S' : name.StartsWith("Twist") ? 'T' : name.StartsWith("Calf") ? 'C'
                : name.StartsWith("Finger") ? 'F' : name.StartsWith("Bend") ? 'B' : name == "Jaw" ? 'J' : 'R';
        }
        var index = new int[Bone.Count];
        for (int i = 0; i < Bone.Count; i++)
        {
            index[i] = skeleton.FindBone(Bone.Names[i]);
            if (index[i] < 0) throw new InvalidOperationException(Bone.Names[i]);
        }
        for (int i = 1; i < Bone.Count; i++) offset[i] = place[index[i]] - place[index[Bone.Parent[i]]];
        Thigh = offset[Bone.Leg(0)].Length();
        Shin = offset[Bone.Foot(0)].Length();
        Upper = offset[Bone.Fore(0)].Length();
        Lower = offset[Bone.Hand(0)].Length();
        hipsBone = index[Bone.Hips];
        AnkleHeight = skeleton.GetBoneGlobalRest(index[Bone.Foot(0)]).Origin.Y;
        Fit = (Thigh + Shin) / Motions.LegLength;
    }

    // Which motion bone turns a skeleton bone. The twist bones between them are solved in Write.
    private static int Driver(string name)
    {
        int side = name[^1] == '1' ? 1 : 0;
        if (name.StartsWith("Finger") || name.StartsWith("Bend")) return Bone.Hand(name[^2] - '0');
        return name[..^1] switch
        {
            "Biceps" => Bone.Arm(side),
            "Twist" => Bone.Fore(side),
            "Quad" => Bone.Thigh(side),
            "Calf" => Bone.Leg(side),
            _ => name == "Jaw" ? Bone.Head : Array.IndexOf(Bone.Names, name)
        };
    }

    // In a gait a foot carries weight while it is low and moves back under the body as fast as the body moves on.
    // In the first steps from a standstill it does while it is low.
    public void FindSteps(MotionClip clip, Vector3 way)
    {
        if (clip.Weight.Length > 0) return;
        var pose = new Pose();
        var at = new Vector3[clip.Frames, 2];
        var height = new float[clip.Frames, 2];
        Span<float> lowest = [9, 9];
        for (int f = 0; f < clip.Frames; f++)
        {
            clip.Sample(clip.Loop ? f / (float)clip.Frames : clip.Start + f / clip.Rate, pose);
            Solve(pose);
            for (int i = 0; i < 2; i++)
            {
                at[f, i] = Ball(i);
                height[f, i] = Sole(i);
                lowest[i] = Math.Min(lowest[i], height[f, i]);
            }
        }
        float second = clip.Frames * clip.Speed / (2 * FootballSim.MathGame.StepLength(clip.Speed));
        var weight = new Vector2[clip.Frames];
        for (int f = 0; f < clip.Frames; f++)
            for (int i = 0; i < 2; i++)
            {
                var pace = (at[(f + 1) % clip.Frames, i] - at[(f + clip.Frames - 1) % clip.Frames, i]) * (second / 2) + way * clip.Speed;
                if (height[f, i] < lowest[i] + .03f && new Vector2(pace.X, pace.Z).Length() < .4f + .3f * clip.Speed) weight[f][i] = 1;
            }
        clip.Weight = weight;
    }

    // Global rotations and joint positions from a pose. The hips' height follows this body's legs.
    public void Solve(Pose pose)
    {
        G[0] = pose.Q[0];
        At[0] = new Vector3(pose.Hips.X, AnkleHeight + (pose.Hips.Y - Motions.Ankle) * Fit, pose.Hips.Z);
        for (int i = 1; i < Bone.Count; i++)
        {
            int up = Bone.Parent[i];
            G[i] = (G[up] * pose.Q[i]).Normalized();
            At[i] = At[up] + G[up] * offset[i];
        }
    }

    public void Move(Vector3 by)
    {
        for (int i = 0; i < Bone.Count; i++) At[i] += by;
    }

    // Turn a bone and everything that hangs from it.
    public void Turn(int bone, Quaternion by)
    {
        for (int i = bone; i < Bone.Count; i++)
        {
            if (!Below(i, bone)) continue;
            G[i] = (by * G[i]).Normalized();
            if (i != bone) At[i] = At[Bone.Parent[i]] + G[Bone.Parent[i]] * offset[i];
        }
    }

    private static bool Below(int bone, int root)
    {
        while (bone > root) bone = Bone.Parent[bone];
        return bone == root;
    }

    private static Quaternion Between(Vector3 from, Vector3 to)
    {
        from = from.Normalized();
        to = to.Normalized();
        return from.Dot(to) < -.9999f ? new Quaternion(Vector3.Up, Mathf.Pi) : new Quaternion(from, to);
    }

    // Bring the end of a limb to a target: swing the whole limb towards it, then bend or stretch the hinge in its middle. The end bone keeps
    // its own global rotation. A nearly straight limb shows no plane of bending: there the joint points the way that anatomy lets it, given
    // in the frame of the upper bone.
    private void Reach(int upper, int lower, int end, Vector3 target, float a, float b, Vector3 hinge, float ease = .03f, Vector3 bend = default)
    {
        var root = At[upper];
        var d = target - root;
        if (d.IsZeroApprox()) return;
        // A limb eases into full stretch. If it hit the end of its reach at speed, the knee or elbow would snap straight.
        float r = Mathf.Max(d.Length(), Mathf.Abs(a - b) + .002f), whole = a + b, soft = whole * ease;
        if (r > whole - soft) r = whole - soft * Mathf.Exp(-(r - whole + soft) / soft);
        d = d.Normalized();
        var tip = At[lower] + G[lower] * offset[end] - root;
        var swing = Between(tip, d);
        var before = swing * (At[lower] - root);
        // The joint goes on bending the way it does, unless it is told which way.
        var pole = bend == default ? before + swing * (G[upper] * hinge) * .08f : bend;
        pole = (pole - d * d.Dot(pole)).Normalized();
        float x = (a * a - b * b + r * r) / (2 * r);
        var middle = d * x + pole * Mathf.Sqrt(Mathf.Max(0, a * a - x * x));
        G[upper] = (Between(before, middle) * swing * G[upper]).Normalized();
        G[lower] = (Between(swing * tip - before, d * r - middle) * swing * G[lower]).Normalized();
        At[lower] = root + middle;
        At[end] = root + d * r;
    }

    // Say where a foot is to be. The leg follows once, in ReachFoot, when everything has had its say: a leg that is solved again and
    // again near full stretch bends a little more each time.
    public void Put(int side, Vector3 ankle)
    {
        int foot = Bone.Foot(side);
        At[foot] = ankle;
        At[foot + 1] = ankle + G[foot] * offset[foot + 1];
    }

    public void ReachFoot(int side, Vector3 ankle, float ease)
    {
        int foot = Bone.Foot(side);
        Reach(Bone.Thigh(side), Bone.Leg(side), foot, ankle, Thigh, Shin, Vector3.Forward, ease);
        At[foot + 1] = At[foot] + G[foot] * offset[foot + 1];
    }

    public void ReachHand(int side, Vector3 wrist) =>
        Reach(Bone.Arm(side), Bone.Fore(side), Bone.Hand(side), wrist, Upper, Lower, Vector3.Back);

    // The same by a share of the way, 0 to 1. An arm that hangs straight would otherwise take a bend at the first touch.
    public void ReachHand(int side, Vector3 wrist, float share)
    {
        int upper = Bone.Arm(side), lower = Bone.Fore(side), hand = Bone.Hand(side);
        var (a, b) = (G[upper], G[lower]);
        ReachHand(side, wrist);
        (G[upper], G[lower]) = (a.Slerp(G[upper], share), b.Slerp(G[lower], share));
        At[lower] = At[upper] + G[upper] * offset[lower];
        At[hand] = At[lower] + G[lower] * offset[hand];
    }

    // Lay a hand somewhere by a share of the way: where the wrist and the elbow go, where the fingers point and where the palm looks.
    // raise: the arm goes up past the front of the chest. The straight way from a hanging arm to one held high could just as well lead round the back.
    public void LayHand(int side, Vector3 wrist, Vector3 elbow, Vector3 fingers, Vector3 palm, float share, bool raise = false)
    {
        int upper = Bone.Arm(side), lower = Bone.Fore(side), hand = Bone.Hand(side);
        var (a, b) = (G[upper], G[lower]);
        // Always from the spread arm of the model: from one that swings beside the body there are two ways up, and it would jump from one to the other.
        (Quaternion Upper, Quaternion Lower) To(Vector3 place, Vector3 pole)
        {
            G[upper] = G[lower] = G[Bone.Chest];
            At[lower] = At[upper] + G[upper] * offset[lower];
            At[hand] = At[lower] + G[lower] * offset[hand];
            Reach(upper, lower, hand, place, Upper, Lower, Vector3.Back, .03f, pole);
            return (G[upper], G[lower]);
        }
        var goal = To(wrist, elbow);
        if (raise && share < 1)
        {
            float beside = side == 0 ? -1 : 1;
            var front = To(At[upper] + new Vector3(beside * .06f, -.10f, -.33f), new(beside, -.8f, .1f));
            a = a.Slerp(front.Upper, share);
            b = b.Slerp(front.Lower, share);
            goal = (front.Upper.Slerp(goal.Upper, share), front.Lower.Slerp(goal.Lower, share));
        }
        (G[upper], G[lower]) = (a.Slerp(goal.Upper, share), b.Slerp(goal.Lower, share));
        At[lower] = At[upper] + G[upper] * offset[lower];
        At[hand] = At[lower] + G[lower] * offset[hand];
        // In the pose of the model the arms are spread and the palms look down.
        var x = fingers.Normalized();
        var y = -(palm - x * x.Dot(palm)).Normalized();
        if (side == 0) x = -x;
        G[hand] = G[hand].Slerp(new Basis(x, y, x.Cross(y)).GetRotationQuaternion(), share);
    }

    public Vector3 Toe(int side) => At[Bone.Toe(side)] + G[Bone.Toe(side)] * ToeTip;
    public Vector3 Ball(int side) => At[Bone.Toe(side)];
    public Vector3 PalmAt(int side) => At[Bone.Hand(side)] + G[Bone.Hand(side)] * new Vector3(side == 0 ? -Palm : Palm, -.02f, 0);
    public Vector3 Forward(int bone) => G[bone] * Vector3.Forward;

    // Lowest point of a boot: heel or tip.
    public float Sole(int side)
    {
        int foot = Bone.Foot(side);
        float heel = (At[foot] + G[foot] * new Vector3(0, -AnkleHeight, .045f)).Y;
        float tip = (At[foot + 1] + G[foot + 1] * new Vector3(0, -(AnkleHeight + offset[foot + 1].Y), -.075f)).Y;
        return Mathf.Min(heel, tip);
    }

    private static Quaternion Twist(Quaternion q, Vector3 axis)
    {
        float d = q.X * axis.X + q.Y * axis.Y + q.Z * axis.Z;
        var t = new Quaternion(axis.X * d, axis.Y * d, axis.Z * d, q.W);
        return t.LengthSquared() < 1e-6f ? Quaternion.Identity : t.Normalized();
    }

    // The opposite rotation. Unlike Inverse, it accepts the rounding error of a chain of products.
    private static Quaternion Back(Quaternion q) => new(-q.X, -q.Y, -q.Z, q.W);

    // Copy the solved pose to the skeleton. Limb twist is spread over the twist bones so that skin does not wring.
    public void Write(float curl, float spread, float jaw)
    {
        for (int b = 0; b < tpose.Length; b++)
        {
            string name = names[b];
            int bone = driver[b];
            var turn = G[bone];
            int side = name[^1] - '0';
            switch (kinds[b])
            {
                case 'S':  // swing of the upper arm or thigh without its twist
                {
                    var before = G[Bone.Parent[bone]];
                    var local = Back(before) * turn;
                    var axis = bone == Bone.Thigh(side) ? Vector3.Down : side == 0 ? Vector3.Left : Vector3.Right;
                    turn = before * (local * Back(Twist(local, axis)));
                    break;
                }
                case 'T':  // forearm: half of the hand's pronation
                {
                    var hand = Back(turn) * G[Bone.Hand(side)];
                    turn *= Pose.Mix(Quaternion.Identity, Twist(hand, side == 0 ? Vector3.Left : Vector3.Right), .5f);
                    break;
                }
                case 'C':  // calf: a third of the foot's yaw
                {
                    var foot = Back(turn) * G[Bone.Foot(side)];
                    turn *= Pose.Mix(Quaternion.Identity, Twist(foot, Vector3.Down), .33f);
                    break;
                }
                case 'F' or 'B':
                {
                    int finger = name[^1] - '0', hand = name[^2] - '0';
                    float sign = hand == 0 ? 1 : -1, bend = kinds[b] == 'B' ? 1.9f : 1;
                    // The little finger curls more than the index, and the middle joint nearly as much again as the knuckle.
                    turn *= finger == 0 ? new Quaternion(Vector3.Up, sign * (.70f - spread * 1.4f)) * new Quaternion(Vector3.Back, sign * curl * .4f * bend)
                        : new Quaternion(Vector3.Back, sign * curl * (.6f + .12f * finger) * bend) * new Quaternion(Vector3.Up, sign * (2.5f - finger) * spread * .22f);
                    break;
                }
                case 'J':
                    turn *= new Quaternion(Vector3.Right, -jaw);
                    break;
            }
            world[b] = turn * tpose[b];
            var up = parent[b] < 0 ? Quaternion.Identity : Back(world[parent[b]]);
            skeleton.SetBonePoseRotation(b, (up * world[b]).Normalized());
        }
        skeleton.SetBonePosePosition(hipsBone, At[0]);
    }
}
