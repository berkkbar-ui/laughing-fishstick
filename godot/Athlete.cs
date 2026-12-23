using Godot;
using FootballSim;
using System;
using System.Collections.Generic;

// One skinned footballer: its joints, bones, kit and markers. AthleteFrame.cs samples a player from the simulation
// and AthletePose.cs poses the rig from that sample.
internal sealed partial class Athlete
{
    private const float Thigh = .43f, Shin = .42f, HipY = -.04f, HipX = .095f, Ankle = .07f;
    private static readonly Color[] Skin = [new("f1c9a5"), new("d9a47c"), new("a86f4c"), new("6f4430")];
    private static readonly Color[] Hair = [new("1c1612"), new("4a3220"), new("a8794a"), new("d9c08a")];
    private static readonly Dictionary<(string, Color), StandardMaterial3D> Materials = new();
    private readonly Skeleton3D skeleton;
    private readonly List<(int index, Node3D joint, Basis rest)> boneList = new();
    private (int index, Node3D joint, Basis rest)[] bones = [];
    private string[][] slots = [];
    private readonly Node3D body, hips, spine, neck, head;
    private readonly Node3D[] shoulder = new Node3D[2], elbow = new Node3D[2];
    private readonly Node3D[] hip = new Node3D[2], knee = new Node3D[2], ankle = new Node3D[2];
    private readonly List<MeshInstance3D> parts = new();
    private readonly MeshInstance3D ring, nextRing, chevron;
    private readonly Label3D number;
    private readonly int id;
    private readonly Node3D[,] fingers = new Node3D[2, 5];
    private readonly Node3D[] wrist = new Node3D[2], toe = new Node3D[2];
    private readonly Node3D ribs, ribcage, jaw;
    private readonly Node3D[] clav = new Node3D[2], biceps = new Node3D[2], twist = new Node3D[2], quad = new Node3D[2], calf = new Node3D[2];

    public Athlete(Node3D parent, int team, int id)
    {
        this.id = id;

        body = new Node3D();
        parent.AddChild(body);
        hips = Pivot(body, 0, .95f, 0);
        spine = Pivot(hips, 0, 0, 0);
        ribs = Pivot(spine, 0, .19f, 0);
        ribcage = Pivot(ribs, 0, .13f, 0);
        neck = Pivot(ribcage, 0, .16f, 0);
        head = Pivot(neck, 0, .10f, 0);
        jaw = Pivot(head, 0, .05f, .02f);
        var style = id % 11 == 0 ? 4 : (id * 3 + id / 4) % 4;
        var model = GD.Load<PackedScene>("res://models/Footballer" + (style == 0 ? "" : style.ToString()) + ".glb").Instantiate<Node3D>();
        body.AddChild(model);
        skeleton = (Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0];
        foreach (MeshInstance3D part in model.FindChildren("*", "MeshInstance3D", true, false)) parts.Add(part);
        number = new Label3D
        {
            Text = (id % 11 + 1).ToString(),
            FontSize = 96,
            PixelSize = .0026f,
            OutlineSize = 10,
            Shaded = false,
            Position = new(0, .21f, .118f),
            AlphaCut = Label3D.AlphaCutMode.Discard,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        spine.AddChild(number);
        for (int i = 0; i < 2; i++)
        {
            int side = i == 0 ? -1 : 1;
            clav[i] = Pivot(ribcage, side * .075f, .09f, 0);
            shoulder[i] = Pivot(clav[i], side * .133f, -.005f, 0);
            biceps[i] = Pivot(shoulder[i], side * .016f, -.175f, 0);
            elbow[i] = Pivot(shoulder[i], 0, -.30f, 0);
            twist[i] = Pivot(elbow[i], side * .022f, -.155f, 0);
            hip[i] = Pivot(hips, side * HipX, HipY, 0);
            quad[i] = Pivot(hip[i], 0, -.19f, 0);
            knee[i] = Pivot(hip[i], 0, -Thigh, 0);
            calf[i] = Pivot(knee[i], 0, -.20f, 0);
            ankle[i] = Pivot(knee[i], 0, -Shin, 0);
        }
        void Bind(string name, Node3D joint)
        {
            int index = skeleton.FindBone(name);
            if (index < 0) throw new InvalidOperationException(name);
            boneList.Add((index, joint, skeleton.GetBoneGlobalRest(index).Basis.Orthonormalized()));
        }
        Bind("Hips", hips); Bind("Spine", spine); Bind("Ribs", ribs); Bind("Chest", ribcage);
        Bind("Neck", neck); Bind("Head", head); Bind("Jaw", jaw);
        for (int j = 0; j < 2; j++)
        {
            wrist[j] = Pivot(elbow[j], (2 * j - 1) * .027f, -.272f, -.018f);
            toe[j] = Pivot(ankle[j], 0, -.034f, -.116f);
            for (int f = 0; f < 5; f++)
            {
                fingers[j, f] = Pivot(wrist[j], 0, 0, 0);
                Bind("Finger" + j + f, fingers[j, f]);
            }
            Bind("Hand" + j, wrist[j]); Bind("Toe" + j, toe[j]);
            Bind("Clav" + j, clav[j]); Bind("Arm" + j, shoulder[j]); Bind("Biceps" + j, biceps[j]);
            Bind("Fore" + j, elbow[j]); Bind("Twist" + j, twist[j]);
            Bind("Thigh" + j, hip[j]); Bind("Quad" + j, quad[j]); Bind("Leg" + j, knee[j]); Bind("Calf" + j, calf[j]); Bind("Foot" + j, ankle[j]);
        }
        spine.AddChild(new Label3D { Text = KickOff.Names[id].ToUpperInvariant(), Position = new(0, .337f, .12f), FontSize = 48, PixelSize = .00093f, OutlineSize = 8, AlphaCut = Label3D.AlphaCutMode.Discard });
        string color = team == 0 ? "dcff46" : "ff68c4";
        ring = Ring(parent, color, .54f);
        nextRing = Ring(parent, color, .5f, .035f);
        chevron = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = .22f, BottomRadius = 0, Height = .38f, RadialSegments = 4, Rings = 1 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(color), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        parent.AddChild(chevron);
        bones = boneList.ToArray();
        slots = new string[parts.Count][];
        for (int p = 0; p < parts.Count; p++)
        {
            var mesh = parts[p].Mesh;
            slots[p] = new string[mesh.GetSurfaceCount()];
            for (int s = 0; s < slots[p].Length; s++)
            {
                string name = mesh.SurfaceGetMaterial(s).ResourceName;
                int dot = name.IndexOf('.');
                slots[p][s] = dot < 0 ? name : name[..dot];
            }
        }
    }

    private static Node3D Pivot(Node3D parent, float x, float y, float z)
    {
        var node = new Node3D { Position = new(x, y, z) };
        parent.AddChild(node);
        return node;
    }

    public static MeshInstance3D Ring(Node3D parent, string color, float radius, float width = .085f)
    {
        var result = new MeshInstance3D
        {
            Mesh = new TorusMesh { OuterRadius = radius, InnerRadius = radius - width, Rings = 48, RingSegments = 6 },
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new Color(color),
                ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded
            },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        parent.AddChild(result);
        return result;
    }

    private static readonly Shader ClothShader = GD.Load<Shader>("res://shaders/cloth.gdshader");
    private static readonly Dictionary<(Color, Color, int), ShaderMaterial> Cloths = new();

    private static ShaderMaterial Cloth(Color baseColor, Color accent, int pattern)
    {
        if (!Cloths.TryGetValue((baseColor, accent, pattern), out var m))
        {
            m = new ShaderMaterial { Shader = ClothShader };
            m.SetShaderParameter("base_color", baseColor);
            m.SetShaderParameter("accent_color", accent);
            m.SetShaderParameter("pattern", pattern);
            Cloths[(baseColor, accent, pattern)] = m;
        }
        return m;
    }

    private static StandardMaterial3D Material(string slot, Color color)
    {
        if (!Materials.TryGetValue((slot, color), out var m))
            Materials[(slot, color)] = m = new StandardMaterial3D
            {
                AlbedoColor = color,
                Roughness = slot is "Boots" ? .28f : slot == "Glove" ? .36f : slot == "Skin" ? .48f : slot == "Hair" ? .52f : .74f,
                SubsurfScatterEnabled = slot == "Skin",
                SubsurfScatterStrength = .42f,
                RimEnabled = slot is "Skin" or "Hair",
                Rim = .32f,
                RimTint = .68f,
                Metallic = slot is "Boots" ? .12f : 0,
                ClearcoatEnabled = slot == "Boots",
                Clearcoat = .35f,
                ClearcoatRoughness = .22f
            };
        return m;
    }

    public void Kit(Color shirt, Color shorts, bool keeper, int pattern = 0)
    {
        ResetAction();
        ResetPose();
        var skin = Skin[(id * 7 + 3) % Skin.Length];
        var hairColor = Hair[(id * 3 + id / 5) % Hair.Length];
        // Reusable body presets: height and build vary per player.
        float tall = .96f + (id * 13 % 9) * .0125f, build = .94f + (id * 7 % 8) * .02f;
        body.Scale = new Vector3(build, tall, build);
        var sock = keeper ? shorts : shirt.Darkened(.12f);
        bool lightShirt = shirt.Luminance > .5f;
        number.Modulate = lightShirt ? new Color("0b1220") : Colors.White;
        number.OutlineModulate = lightShirt ? Colors.White : new Color("0b1220");
        for (int p = 0; p < parts.Count; p++)
            for (int s = 0; s < slots[p].Length; s++)
            {
                string slot = slots[p][s];
                parts[p].SetSurfaceOverrideMaterial(s, slot switch
                {
                    "Shirt" => keeper ? Cloth(shirt, shirt.Darkened(.2f), 0) : Cloth(shirt, shirt.Luminance > .6f ? shirt.Darkened(.14f) : shirt.Lightened(.12f), pattern),
                    "Shorts" => Material(slot, shorts),
                    "Socks" => Material(slot, sock),
                    "Glove" => Material(slot, new Color("edf0dd")),
                    "Gold" => Material(slot, new Color("ffba45")),
                    "Lip" => Material(slot, skin.Lerp(new Color("762d2d"), .55f)),
                    "Hair" => Material(slot, hairColor),
                    "Collar" => Material(slot, shorts),
                    "White" => Material(slot, Colors.White),
                    "Eye" => Material(slot, new Color("120c0a")),
                    "Boots" => Material(slot, new Color(keeper ? "e8f23c" : "15181d")),
                    "Hand" => keeper ? Material("Glove", Colors.White.Darkened(.05f)) : Material("Skin", skin),
                    _ => Material("Skin", skin)
                });
            }
    }

    // Positions used by the smoke test: world ankle heights and boot travel in the body's frame.
    public Vector3 Position => body.Position;
    // Joint readings for the gameplay scenarios.
    public float HipsY => hips.Position.Y;
    public float HipsPitch => hips.Rotation.X;
    public float HipsRoll => hips.Rotation.Z;
    public float ThighAngle(int leg) => hip[leg].Rotation.X;
    public Vector3 ToeAt(int leg) => ankle[leg].ToGlobal(new Vector3(0, .023f, -.196f));
    public Vector3 AnkleAt(int leg) => ankle[leg].GlobalPosition;
    public float GloveGap(Vector3 target) => Mathf.Min(
        elbow[0].ToGlobal(Vector3.Down * .355f).DistanceTo(target),
        elbow[1].ToGlobal(Vector3.Down * .355f).DistanceTo(target));
    public float HandHeight() => Mathf.Max(elbow[0].ToGlobal(new Vector3(0, -.38f, 0)).Y, elbow[1].ToGlobal(new Vector3(0, -.38f, 0)).Y);
    public Vector3 Forward => -body.GlobalTransform.Basis.Z;
    public float LowestAnkle() => Mathf.Min(ankle[0].GlobalPosition.Y, ankle[1].GlobalPosition.Y);
    public Vector3 BodyLocal(int leg) => body.ToLocal(ankle[leg].GlobalPosition);
}
