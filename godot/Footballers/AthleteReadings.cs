using Godot;
using FootballSim;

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
