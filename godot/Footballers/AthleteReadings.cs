using Godot;
using FootballSim;
using System;

// Where his parts are, for the cameras, the scenarios and the smoke test.
internal sealed partial class Athlete
{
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
    // How far his arms and hands are inside each other or in his chest, in metres, and which parts these are. Upper arm, forearm and hand are taken as
    // rounded sticks as thick as those of the models.
    public (float Deep, string Where) Tangled()
    {
        var worst = (Deep: -1f, Where: "");
        Span<(Vector3 From, Vector3 To, float Thick, float Thin)> parts = stackalloc (Vector3, Vector3, float, float)[6];
        for (int j = 0; j < 2; j++)
        {
            Vector3 arm = rig.At[Bone.Arm(j)], elbow = rig.At[Bone.Fore(j)], wrist = rig.At[Bone.Hand(j)], palm = rig.PalmAt(j);
            parts[j * 3] = (arm.Lerp(elbow, .45f), elbow, .058f, .049f);
            parts[j * 3 + 1] = (elbow, wrist, .047f, .026f);
            parts[j * 3 + 2] = (wrist.Lerp(palm, .2f), wrist.Lerp(palm, 1.7f), .024f, .012f);
        }
        for (int a = 0; a < 3; a++)
            for (int b = 3; b < 6; b++)
            {
                var near = Geometry3D.GetClosestPointsBetweenSegments(parts[a].From, parts[a].To, parts[b].From, parts[b].To);
                Worse(Round(parts[a], near[0]) + Round(parts[b], near[1]) - near[0].DistanceTo(near[1]), $"{Names[a]} in {Names[b - 3]}");
            }
        // The front of the chest in its own frame, seen from between the shoulders.
        var (middle, upright) = ((rig.At[Bone.Arm(0)] + rig.At[Bone.Arm(1)]) / 2, rig.G[Bone.Chest].Inverse());
        for (int a = 0; a < 6; a++)
            for (float along = 0; along <= 1 && a % 3 > 0; along += .2f)
            {
                var at = parts[a].From.Lerp(parts[a].To, along);
                var to = upright * (at - middle);
                float wide = Mathf.Abs(to.X);
                if (wide > .17f || to.Y is > 0 or < -.32f || to.Z > 0) continue;
                Worse(Mathf.Lerp(.147f, .10f, Mathf.Max(0, wide - .05f) / .10f) + to.Z + Round(parts[a], at), $"{Names[a % 3]} in the chest");
            }
        return worst;

        void Worse(float deep, string where)
        {
            if (deep > worst.Deep) worst = (deep, where);
        }
        static float Round((Vector3 From, Vector3 To, float Thick, float Thin) part, Vector3 at) =>
            Mathf.Lerp(part.Thick, part.Thin, at.DistanceTo(part.From) / part.From.DistanceTo(part.To));
    }
    private static readonly string[] Names = ["upper arm", "forearm", "hand"];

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
