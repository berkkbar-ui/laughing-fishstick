using Godot;
using FootballSim;

internal sealed class Athlete
{
    private readonly Node3D body;
    private readonly Skeleton3D rig;
    private readonly MeshInstance3D marker;
    private readonly int[] joints = new int[9];
    private readonly Quaternion[] rest = new Quaternion[9];
    private float stride;
    public Athlete(Node3D parent, PackedScene scene, int team)
    {
        body = scene.Instantiate<Node3D>();
        parent.AddChild(body);
        rig = body.GetNode<Skeleton3D>("Athlete/Skeleton3D");
        string[] names = ["Spine", "ThighL", "ThighR", "ShinL", "ShinR", "ArmL", "ArmR", "ForearmL", "ForearmR"];
        for (int i = 0; i < joints.Length; i++)
        {
            joints[i] = rig.FindBone(names[i]);
            if (joints[i] < 0) throw new System.InvalidOperationException(names[i]);
            rest[i] = rig.GetBoneRest(joints[i]).Basis.GetRotationQuaternion();
        }
        marker = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = .24f, BottomRadius = 0, Height = .34f, RadialSegments = 4 },
            Position = Vector3.Up * 2.32f,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(team == 0 ? "dafa47" : "ff70bd"),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            }
        };
        body.AddChild(marker);
    }

    public void Kit(Color shirt, Color shorts)
    {
        var mesh = rig.GetNode<MeshInstance3D>("PlayerMesh");
        for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
        {
            string name = mesh.Mesh.SurfaceGetMaterial(i).ResourceName;
            if (name is "Shirt" or "Panel" or "Chalk")
                mesh.SetSurfaceOverrideMaterial(i, new StandardMaterial3D
                    { AlbedoColor = name == "Panel" ? shorts : shirt, Roughness = .82f });
        }
    }

    private void Pose(int index, float pitch, float roll = 0)
    {
        rig.SetBonePoseRotation(joints[index], rest[index] * Quaternion.FromEuler(new Vector3(pitch, 0, roll)));
    }

    public void Render(Player p, int tick, bool selected, float dt)
    {
        float speed = p.Velocity.Length();
        stride += dt * speed * 2.5f;
        float run = Mathf.Min(1, speed / 7);
        float swing = Mathf.Sin(stride) * run * .68f;
        float age = (tick - p.LastAction) / 120f;
        float hit = age < .36f ? Mathf.Sin(age * Mathf.Pi / .36f) : 0;
        float kick = p.Contact is Touch.Laces or Touch.Instep or Touch.Tackle ? hit : 0;
        float jump = p.Contact == Touch.Header ? hit : 0;
        float wide = p.Contact == Touch.Save ? hit * 1.45f : p.Rushing ? .96f : 0;
        float lean = p.Lean.X * p.Face.Y - p.Lean.Y * p.Face.X;
        body.Position = new Vector3(p.P.X, jump * .31f + .035f * Mathf.Abs(swing), -p.P.Y);
        body.Rotation = new Vector3(0, Mathf.Atan2(p.Face.X, -p.Face.Y), 0);
        marker.Visible = selected;
        Pose(0, run * .1f + jump * .32f, lean * .7f);
        Pose(1, swing); Pose(2, -swing - kick * 1.06f);
        Pose(3, Mathf.Max(0, -swing) * 1.25f); Pose(4, Mathf.Max(0, swing) * 1.25f);
        Pose(5, -swing * .8f, .14f + wide); Pose(6, swing * .8f, -.14f - wide);
        Pose(7, -.25f - run * .5f); Pose(8, -.25f - run * .5f);
    }
}
