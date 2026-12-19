using Godot;
using FootballSim;
using System;

internal readonly record struct BodyFrame(Vector3 Position, float Heading, float Speed,
    float Stride, float Lean, float Pitch, float Shield, bool Carry, bool Rushing,
    Touch Contact, float Age, float Windup, float Dive);

internal sealed class Athlete
{
    private readonly Node3D body;
    private readonly Skeleton3D rig;
    private readonly MeshInstance3D mesh, ring;
    private readonly int[] joints = new int[9];
    private readonly int[] ankles = new int[2];
    private readonly Quaternion[] rest = new Quaternion[9];
    private readonly Vector3 hip;
    private Touch action;
    private int actionTick = -1000;
    private float dive;

    public Athlete(Node3D parent, PackedScene scene, int team)
    {
        body = scene.Instantiate<Node3D>();
        parent.AddChild(body);
        rig = body.GetNode<Skeleton3D>("Athlete/Skeleton3D");
        mesh = rig.GetNode<MeshInstance3D>("PlayerMesh");
        string[] names = ["Spine", "ThighL", "ThighR", "ShinL", "ShinR", "ArmL", "ArmR", "ForearmL", "ForearmR"];
        for (int i = 0; i < joints.Length; i++)
        {
            int bone = joints[i] = rig.FindBone(names[i]);
            if (bone < 0) throw new InvalidOperationException(names[i]);
            rest[i] = rig.GetBoneRest(bone).Basis.GetRotationQuaternion();
        }
        hip = rig.GetBoneRest(joints[0]).Origin;
        ankles[0] = mesh.FindBlendShapeByName("AnkleL");
        ankles[1] = mesh.FindBlendShapeByName("AnkleR");
        if (ankles[0] < 0 || ankles[1] < 0 || mesh.Skin == null)
            throw new InvalidOperationException("Player skin or ankle deformation missing");
        ring = Ring(parent, team == 0 ? "dcff46" : "ff68c4", .54f);
    }

    public static MeshInstance3D Ring(Node3D parent, string color, float radius)
    {
        var result = new MeshInstance3D
        {
            Mesh = new TorusMesh { OuterRadius = radius, InnerRadius = radius - .085f, Rings = 48, RingSegments = 6 },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(color), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false
        };
        parent.AddChild(result);
        return result;
    }

    public void Kit(Color shirt, Color shorts)
    {
        actionTick = -1000;
        for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
        {
            string name = mesh.Mesh.SurfaceGetMaterial(i).ResourceName;
            if (name is "Shirt" or "Sleeve" or "Socks" or "Shorts" or "Collar")
                mesh.SetSurfaceOverrideMaterial(i, new StandardMaterial3D
                {
                    AlbedoColor = name switch
                    {
                        "Shorts" => shorts, "Sleeve" => shirt.Darkened(.2f),
                        "Collar" => shorts.Lerp(Colors.White,.32f), _ => shirt
                    },
                    Roughness = .83f
                });
        }
    }

    public BodyFrame Capture(Player p, Match match, float windup, bool slide)
    {
        if (slide && match.Last/11 != p.Team && match.Tick-actionTick > 54)
        {
            action = Touch.Tackle;
            actionTick = match.Tick;
        }
        if (p.LastAction == match.Tick && p.Contact is not Touch.Control)
        {
            action = p.Contact;
            actionTick = match.Tick;
            if (action == Touch.Save)
            {
                float side = (match.Ball.P.Y - p.P.Y) * p.Face.X - (match.Ball.P.X - p.P.X) * p.Face.Y;
                dive = side < 0 ? -1 : 1;
            }
        }
        float lean = p.Lean.X*p.Face.Y - p.Lean.Y*p.Face.X;
        float pitch = p.Lean.X*p.Face.X + p.Lean.Y*p.Face.Y;
        return new BodyFrame(new(p.P.X,0,-p.P.Y), Mathf.Atan2(p.Face.X,-p.Face.Y),
            match.State == Phase.Play ? p.Velocity.Length() : 0, p.Stride, lean, pitch,
            p.Shield, p.Id == match.Carrier, p.Rushing, action, (match.Tick-actionTick)/120f, windup, dive);
    }

    private void Pose(int index, float pitch, float roll = 0, float yaw = 0) =>
        rig.SetBonePoseRotation(joints[index], rest[index] * Quaternion.FromEuler(new(pitch,yaw,roll)));

    public void Render(BodyFrame p, float time, bool selected)
    {
        body.Position = p.Position;
        body.Rotation = new(0,p.Heading,0);
        ring.Visible = selected;
        ring.Position = body.Position + Vector3.Up*.058f;
        float breathe = Mathf.Sin(2.9f*time + p.Position.X*.19f);
        float run = Mathf.Clamp(p.Speed / 7.7f,0,1);
        float wave = Mathf.Sin(p.Stride), bend = Mathf.Cos(p.Stride);
        float swing = wave*run*(.62f+.24f*run);
        float tap = p.Carry ? Mathf.Pow(Mathf.Abs(wave),6)*run : 0;
        float tackle = p.Contact == Touch.Tackle ? Envelope(p.Age,.105f,.46f) : 0;
        float save = p.Contact == Touch.Save ? Envelope(p.Age,.18f,.65f) : 0;
        float jump = p.Contact == Touch.Header ? Envelope(p.Age,.105f,.37f) : 0;
        float shot = p.Contact is Touch.Instep or Touch.Laces ?
            (p.Contact == Touch.Laces ? 1 : .72f) * (1 - Ease(.08f,.36f,p.Age)) : 0;
        float twist = shot*.38f - p.Windup*.36f;
        float spread = save*1.95f + (p.Rushing ? .73f : 0) + p.Shield*.62f;
        float bob = run*(.047f*Mathf.Abs(wave)-.019f) + breathe*.009f;
        float tilt = .05f + .24f*run + p.Pitch*.5f + jump*.49f;
        float drop = .68f*tackle + save*(.61f-.39f*Mathf.Cos((p.Age-.18f)*6));
        rig.SetBonePosePosition(joints[0], hip + new Vector3(.029f*wave*run + shot*.08f,
            bob - .024f + jump*.42f - drop, .055f*run));
        Pose(0,tilt - 1.08f*tackle, p.Lean*.81f - p.Dive*save*1.48f, twist + .09f*swing);
        for (int i=0; i<2; i++)
        {
            int side = i==0 ? 1 : -1;
            float knee = .34f + run * (1.26f * Mathf.Max(0,side*bend) - .14f);
            float thigh = -.17f + side*swing - knee*.24f - tilt;
            float strike = i==1 ? shot : 0;
            thigh = Mathf.Lerp(thigh,-.14f-tilt,shot);
            thigh += (i==1 ? .8f*p.Windup : 0) - strike*(.58f+.35f*Mathf.Sin(p.Age*15));
            knee = Mathf.Lerp(knee,.16f,shot) + (i==1 ? p.Windup*.95f : 0);
            thigh = Mathf.Lerp(thigh,i==1 ? -.54f : -1.42f,tackle);
            knee = Mathf.Lerp(knee,i==1 ? .05f : 1.54f,tackle);
            float inside = side*wave < 0 ? tap : 0;
            Pose(1+i, thigh - .21f*inside, .075f*side + p.Lean*.42f, side*inside*.38f - twist*.6f);
            Pose(3+i,knee - .12f*inside);
            mesh.SetBlendShapeValue(ankles[i],Mathf.Clamp(knee*.48f + .32f*side*bend*run + strike*.35f,0,1));
            Pose(5+i, -.86f*side*swing - .14f - .4f*tackle,
                side*(.17f+spread+shot*.58f+.09f*run) + .035f*breathe);
            Pose(7+i, -.39f - .85f*run + .14f*side*swing + .36f*save);
        }
    }

    private static float Ease(float start, float end, float t)
    {
        float x = Mathf.Clamp((t-start)/(end-start),0,1);
        return x*x*(3-2*x);
    }

    private static float Envelope(float age, float peak, float end) =>
        Ease(0,peak,age)*(1-Ease(peak,end,age));

    // Sample the actual skinned vertices, so an unbound rig fails the presentation check.
    public Vector3[] BootVertices()
    {
        // The dummy headless rendering server has no GPU skeleton RID. Evaluate
        // the imported bind matrices and vertex weights on the CPU there.
        if (mesh.GetNode<Skeleton3D>(mesh.Skeleton) != rig) throw new InvalidOperationException("Unbound skin");
        bool headless = DisplayServer.GetName() == "headless";
        using var baked = headless ? null : mesh.BakeMeshFromCurrentSkeletonPose();
        for (int i=0;i<mesh.Mesh.GetSurfaceCount();i++)
            if (mesh.Mesh.SurfaceGetMaterial(i).ResourceName == "Cleats")
            {
                if (!headless) return baked!.SurfaceGetArrays(i)[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var data = mesh.Mesh.SurfaceGetArrays(i);
                var bind = data[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var indices = data[(int)Mesh.ArrayType.Bones].AsInt32Array();
                var weights = data[(int)Mesh.ArrayType.Weights].AsFloat32Array();
                var posed = new Vector3[bind.Length];
                var matrices = new Transform3D[mesh.Skin.GetBindCount()];
                for (int j=0;j<matrices.Length;j++)
                {
                    int bone = rig.FindBone(mesh.Skin.GetBindName(j));
                    matrices[j] = rig.GetBoneGlobalPose(bone) * mesh.Skin.GetBindPose(j);
                }
                int influences = indices.Length/bind.Length;
                for (int j=0;j<indices.Length;j++)
                    posed[j/influences] += weights[j]*(matrices[indices[j]]*bind[j/influences]);
                return posed;
            }
        throw new InvalidOperationException("Cleat surface missing");
    }
}
