using Godot;
using System;
using System.Collections.Generic;

// Indices of the motion bones. Clips store one rotation per bone, relative to its parent, measured from the T-pose.
internal static class Bone
{
    public const int Hips = 0, Spine = 1, Ribs = 2, Chest = 3, Neck = 4, Head = 5, Count = 22;
    public static int Arm(int side) => 7 + 8 * side;
    public static int Fore(int side) => 8 + 8 * side;
    public static int Hand(int side) => 9 + 8 * side;
    public static int Thigh(int side) => 10 + 8 * side;
    public static int Leg(int side) => 11 + 8 * side;
    public static int Foot(int side) => 12 + 8 * side;
    public static int Toe(int side) => 13 + 8 * side;
    public static readonly int[] Parent = [-1, 0, 1, 2, 3, 4, 3, 6, 7, 8, 0, 10, 11, 12, 3, 14, 15, 16, 0, 18, 19, 20];
    public static readonly string[] Names = ["Hips", "Spine", "Ribs", "Chest", "Neck", "Head",
        "Clav0", "Arm0", "Fore0", "Hand0", "Thigh0", "Leg0", "Foot0", "Toe0", "Clav1", "Arm1", "Fore1", "Hand1", "Thigh1", "Leg1", "Foot1", "Toe1"];
    public static int Swap(int bone) => bone < 6 ? bone : bone < 14 ? bone + 8 : bone - 8;
    public static bool Upper(int bone) => bone is > 0 and < 10 or >= 14 and < 18;
    public static bool Arms(int bone) => bone is >= 6 and < 10 or >= 14 and < 18;
}

// Joint rotations and the hips' position of one body, in the body's frame: x right, y up, forward -z.
internal sealed class Pose
{
    public readonly Quaternion[] Q = new Quaternion[Bone.Count];
    public Vector3 Hips;
    // How far each foot carries weight, 0 to 1: the left in X, the right in Y.
    public Vector2 Weight;

    public static Quaternion Mix(Quaternion a, Quaternion b, float w)
    {
        if (a.Dot(b) < 0) b = -b;
        return new Quaternion(a.X + (b.X - a.X) * w, a.Y + (b.Y - a.Y) * w, a.Z + (b.Z - a.Z) * w, a.W + (b.W - a.W) * w).Normalized();
    }

    public void Copy(Pose from)
    {
        from.Q.CopyTo(Q, 0);
        Hips = from.Hips;
        Weight = from.Weight;
    }

    public void Blend(Pose to, float weight)
    {
        if (weight <= 0) return;
        if (weight >= 1) { Copy(to); return; }
        for (int i = 0; i < Bone.Count; i++) Q[i] = Mix(Q[i], to.Q[i], weight);
        Hips = Hips.Lerp(to.Hips, weight);
        Weight = Weight.Lerp(to.Weight, weight);
    }

    // Blend all but the trunk and arms.
    public void BlendLegs(Pose to, float weight)
    {
        if (weight <= 0) return;
        for (int i = 0; i < Bone.Count; i++)
            if (!Bone.Upper(i)) Q[i] = Mix(Q[i], to.Q[i], weight);
        Hips = Hips.Lerp(to.Hips, weight);
        Weight = Weight.Lerp(to.Weight, weight);
    }

    // Blend the trunk and arms only, or the arms only.
    public void BlendUpper(Pose to, float weight, bool arms = false)
    {
        if (weight <= 0) return;
        for (int i = 0; i < Bone.Count; i++)
            if (arms ? Bone.Arms(i) : Bone.Upper(i)) Q[i] = Mix(Q[i], to.Q[i], weight);
    }
}

// One recorded or keyed move. Times are seconds; one-off moves put ball contact, or landing, at 0.
internal sealed class MotionClip
{
    public required string Name;
    public int Frames;
    public float Rate, Start, Speed, Duration;
    public bool Loop;
    public Quaternion[] Rotations = [];
    public Vector3[] Hips = [];
    // Per frame, for gaits: which feet are on the ground. Found by Rig.FindSteps.
    public Vector2[] Weight = [];
    public float End => Start + (Frames - 1) / Rate;

    // Put more poses between the recorded ones, on a Catmull-Rom curve through them. Straight lines from pose to pose would kick
    // every joint at every recorded frame. A gait's last pose leads back to its first.
    public void Refine(int times)
    {
        bool round = Loop && Speed > 0;
        int count = round ? Frames * times : (Frames - 1) * times + 1;
        var rotations = new Quaternion[count * Bone.Count];
        var hips = new Vector3[count];
        int At(int f) => round ? (f + Frames) % Frames : Loop ? (f + Frames - 1) % (Frames - 1) : Math.Clamp(f, 0, Frames - 1);
        for (int k = 0; k < count; k++)
        {
            int f = k / times;
            float u = k % times / (float)times, uu = u * u, uuu = uu * u;
            var w = new Vector4(-uuu + 2 * uu - u, 3 * uuu - 5 * uu + 2, -3 * uuu + 4 * uu + u, uuu - uu) / 2;
            int a = At(f - 1), b = At(f), c = At(f + 1), d = At(f + 2);
            hips[k] = Hips[a] * w.X + Hips[b] * w.Y + Hips[c] * w.Z + Hips[d] * w.W;
            for (int i = 0; i < Bone.Count; i++)
            {
                Quaternion q = Rotations[b * Bone.Count + i];
                Quaternion Near(int frame) => Rotations[frame * Bone.Count + i] is var r && r.Dot(q) < 0 ? -r : r;
                rotations[k * Bone.Count + i] = (Near(a) * w.X + q * w.Y + Near(c) * w.Z + Near(d) * w.W).Normalized();
            }
        }
        (Rotations, Hips, Frames, Rate) = (rotations, hips, count, Rate * times);
    }

    // time is in seconds for a one-off move and in turns of the loop for a loop.
    public void Sample(float time, Pose pose, bool mirror = false)
    {
        int a, b;
        float u;
        if (Loop)
        {
            // Gaits hold one whole stride; standing loops repeat their first frame at the end.
            int count = Speed > 0 ? Frames : Frames - 1;
            float at = Mathf.PosMod(time, 1) * count;
            a = Math.Min((int)at, count - 1);
            b = Speed > 0 ? (a + 1) % count : a + 1;
            u = at - a;
        }
        else
        {
            float at = Mathf.Clamp((time - Start) * Rate, 0, Frames - 1.001f);
            a = (int)at;
            b = a + 1;
            u = at - a;
        }
        int ra = a * Bone.Count, rb = b * Bone.Count;
        for (int i = 0; i < Bone.Count; i++)
        {
            var q = Pose.Mix(Rotations[ra + i], Rotations[rb + i], u);
            if (mirror) pose.Q[Bone.Swap(i)] = new Quaternion(q.X, -q.Y, -q.Z, q.W);
            else pose.Q[i] = q;
        }
        var h = Hips[a].Lerp(Hips[b], u);
        pose.Hips = mirror ? new Vector3(-h.X, h.Y, h.Z) : h;
        var weight = Weight.Length > 0 ? Weight[a].Lerp(Weight[b], u) : Vector2.One;
        pose.Weight = mirror ? new Vector2(weight.Y, weight.X) : weight;
    }
}

// The library that tools/blender/motions.py exports from Motions.blend.
internal static class Motions
{
    private static readonly Dictionary<string, MotionClip> Clips = Load();
    // Leg length and ankle height of the body on which the clips were made.
    public static float LegLength { get; private set; }
    public static float Ankle { get; private set; }

    public static MotionClip Get(string name) => Clips[name];

    private static Dictionary<string, MotionClip> Load()
    {
        const string path = "res://motion/Motions.bin";
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read) ?? throw new InvalidOperationException(path);
        if (file.GetBuffer(4).GetStringFromAscii() != "FKM1") throw new InvalidOperationException("Not a motion library: " + path);
        int count = (int)file.Get32();
        if (file.Get32() != Bone.Count) throw new InvalidOperationException("Motion library made for another skeleton");
        LegLength = file.GetFloat();
        Ankle = file.GetFloat();
        var clips = new Dictionary<string, MotionClip>(count);
        for (int c = 0; c < count; c++)
        {
            string name = file.GetBuffer(file.Get8()).GetStringFromAscii();
            var clip = new MotionClip
            {
                Name = name,
                Frames = (int)file.Get32(),
                Rate = file.GetFloat(),
                Start = file.GetFloat(),
                Speed = file.GetFloat(),
                Duration = file.GetFloat(),
                Loop = file.Get8() != 0
            };
            clip.Hips = new Vector3[clip.Frames];
            for (int i = 0; i < clip.Frames; i++) clip.Hips[i] = new(file.GetFloat(), file.GetFloat(), file.GetFloat());
            var raw = file.GetBuffer(clip.Frames * Bone.Count * 8);
            clip.Rotations = new Quaternion[clip.Frames * Bone.Count];
            for (int i = 0; i < clip.Rotations.Length; i++)
            {
                float At(int k) => BitConverter.ToInt16(raw, i * 8 + k * 2) / 32767f;
                clip.Rotations[i] = new Quaternion(At(0), At(1), At(2), At(3)).Normalized();
            }
            clip.Refine(4);
            clips.Add(name, clip);
        }
        return clips;
    }
}
