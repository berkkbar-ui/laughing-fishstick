using Godot;
using FootballSim;
using System;
using System.Collections.Generic;

// One footballer on the pitch: body, face, kit and the markers under his feet. AthleteFrame.cs samples a player from the
// simulation, AthletePose.cs turns that sample into a pose, and Rig.cs puts the pose on the skeleton.
internal sealed partial class Athlete
{
    // Outfield bodies, then goalkeepers' bodies with gloves. See FACES in tools/blender/footballer.py.
    private static readonly int[] Outfield = [0, 1, 2, 3, 5, 6, 7, 8], Keepers = [4, 9];
    // Skin tones each face can have, and its hair and eyebrow styles.
    private static readonly int[][] Tones = [[0, 1, 2], [4, 5], [0, 1], [0, 1], [0, 1], [3, 4], [1, 2], [3, 4, 5], [0, 1], [4, 5]];
    private static readonly string[] HairStyle = ["short02", "", "short04", "short01", "short04", "afro01", "", "short01", "short04", ""];
    private static readonly int[] Brow = [1, 5, 2, 3, 6, 4, 7, 8, 9, 10];
    private static readonly Color[] HairColors = [new("17110d"), new("2a1b11"), new("4b2f1a"), new("7a5630"), new("b08a52")];
    private readonly Node3D body;
    private readonly Rig rig;
    private readonly MeshInstance3D mesh;
    private readonly string[] slots;
    private readonly float[] reaching = new float[2];
    private readonly Dictionary<(MotionClip, bool), Vector3> strikes = new();
    private float sink;
    private readonly MeshInstance3D ring, nextRing, chevron;
    private readonly int id, face;

    public Athlete(Node3D parent, int team, int id)
    {
        this.id = id;
        int squad = id % 11;
        face = squad == 0 ? Keepers[team] : Outfield[(squad * 3 + team * 5) % Outfield.Length];
        body = new Node3D();
        parent.AddChild(body);
        var model = GD.Load<PackedScene>("res://models/Footballer" + (face == 0 ? "" : face.ToString()) + ".glb").Instantiate<Node3D>();
        body.AddChild(model);
        mesh = (MeshInstance3D)model.FindChildren("*", "MeshInstance3D", true, false)[0];
        // Dives and jumps leave the box of the rest pose.
        mesh.CustomAabb = new Aabb(new(-1.6f, -.2f, -1.6f), new(3.2f, 3, 3.2f));
        rig = new Rig(model);
        slots = new string[mesh.Mesh.GetSurfaceCount()];
        for (int s = 0; s < slots.Length; s++)
        {
            string name = mesh.Mesh.SurfaceGetMaterial(s).ResourceName;
            int dot = name.IndexOf('.');
            slots[s] = dot < 0 ? name : name[..dot];
        }
        // Height varies a little within each build. The rig measures itself, so contacts stay exact.
        body.Scale = Vector3.One * (.985f + id * 13 % 9 * .0045f);
        string color = team == 0 ? "e9ff6a" : "ff8fd0";
        ring = Ring(parent, color, .46f, .05f);
        nextRing = Ring(parent, color, .42f, .022f);
        chevron = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = .13f, BottomRadius = 0, Height = .17f, RadialSegments = 3, Rings = 1 },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color(color), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Visible = false
        };
        parent.AddChild(chevron);
    }

    public static MeshInstance3D Ring(Node3D parent, string color, float radius, float width = .085f)
    {
        var result = new MeshInstance3D
        {
            Mesh = new TorusMesh { OuterRadius = radius, InnerRadius = radius - width, Rings = 48, RingSegments = 6 },
            Scale = new Vector3(1, .25f, 1),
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

    private static readonly Dictionary<string, Shader> Shaders = new();
    private static readonly Dictionary<string, Texture2D> Textures = new();

    private static ShaderMaterial Shaded(string shader)
    {
        if (!Shaders.TryGetValue(shader, out var s)) Shaders[shader] = s = GD.Load<Shader>($"res://shaders/{shader}.gdshader");
        return new ShaderMaterial { Shader = s };
    }

    private static Texture2D Picture(string name)
    {
        if (!Textures.TryGetValue(name, out var t)) Textures[name] = t = GD.Load<Texture2D>("res://textures/" + name);
        return t;
    }

    // Dress the player. club chooses the shirt's design; -1 is the goalkeepers' design.
    public void Kit(Color shirt, Color shorts, bool keeper, int club = 0)
    {
        ResetAction();
        ResetPose();
        int tone = Tones[face][(id * 7 + id / 11) % Tones[face].Length];
        // Fair hair only grows on fair skin.
        var hair = HairColors[tone >= 3 ? id % 2 : (id * 3 + id / 5) % (tone == 0 ? 5 : 4)];
        bool light = shirt.Luminance > .42f;
        var second = club switch
        {
            0 => shirt.Lightened(.16f),
            1 => new Color("f4efe6"),
            2 => new Color("14171d"),
            3 => new Color("f1ecf7"),
            _ => shirt.Lerp(Colors.Black, .55f)
        };
        var trim = club switch { 0 => new Color("0d2149"), 1 => new Color("7c0f18"), 2 => new Color("14171d"), 3 => new Color("2b1147"), _ => shirt.Darkened(.45f) };
        var print = light ? new Color("10141c") : new Color("fbfbf6");
        for (int s = 0; s < slots.Length; s++) mesh.SetSurfaceOverrideMaterial(s, Dress(slots[s]));

        Material Dress(string slot)
        {
            switch (slot)
            {
                case "Shirt" or "Shorts" or "Socks":
                {
                    var m = Shaded("cloth");
                    int part = slot == "Shirt" ? 0 : slot == "Shorts" ? 1 : 2;
                    m.SetShaderParameter("part", part);
                    m.SetShaderParameter("primary", part == 1 ? shorts : part == 2 && !keeper ? shirt.Darkened(.06f) : part == 2 ? shorts : shirt);
                    m.SetShaderParameter("secondary", second);
                    m.SetShaderParameter("trim", part == 1 ? shirt : trim);
                    m.SetShaderParameter("print", part == 1 ? shorts.Luminance > .42f ? new Color("10141c") : new Color("fbfbf6") : print);
                    m.SetShaderParameter("folds", Picture("folds.png"));
                    m.SetShaderParameter("sheet", Picture($"kit{(keeper || club < 0 ? 4 : club)}.png"));
                    m.SetShaderParameter("letters", KickOff.Letters);
                    m.SetShaderParameter("cell", new Vector2(id % 6 / 6f, id / 6 / 4f));
                    m.SetShaderParameter("seed", id * .37f);
                    return m;
                }
                case "Hair":
                {
                    var m = Shaded("hair");
                    if (HairStyle[face] != "") m.SetShaderParameter("strands", Picture($"hair_{HairStyle[face]}.png"));
                    m.SetShaderParameter("tint", hair);
                    return m;
                }
                case "Brow":
                {
                    var m = Shaded("brow");
                    int style = Brow[face] - 1;
                    m.SetShaderParameter("sheet", Picture("brows.png"));
                    m.SetShaderParameter("cell", new Vector4(style % 5 * 205 / 1024f, style / 5 * .5f, 204 / 1024f, 204 / 512f));
                    m.SetShaderParameter("tint", hair.Darkened(.25f));
                    return m;
                }
                case "Eye":
                {
                    var m = Shaded("eye");
                    m.SetShaderParameter("iris", Picture("eyes.jpg"));
                    m.SetShaderParameter("shift", tone >= 2 ? 0 : (id * 5 + 1) % 4 * .25f);
                    return m;
                }
                case "Boots":
                {
                    var m = Shaded("boots");
                    Color[] uppers = [new("16181d"), new("f2f2ee"), new("ff5a1f"), new("d7f23a"), new("1fb7e8"), new("e8296b")];
                    int style = (id * 5 + 2) % uppers.Length;
                    m.SetShaderParameter("marks", Picture("boots.png"));
                    m.SetShaderParameter("upper", uppers[style]);
                    m.SetShaderParameter("accent", style is 0 or 5 ? new Color("f2f2ee") : new Color("16181d"));
                    m.SetShaderParameter("sole", style is 0 ? new Color("ff5a1f") : new Color("23262c"));
                    return m;
                }
                case "Glove":
                    return new StandardMaterial3D { AlbedoColor = new Color("eef3f0"), Roughness = .72f };
                default:
                {
                    var m = Shaded("skin");
                    m.SetShaderParameter("tone", Picture($"skin{tone}.jpg"));
                    m.SetShaderParameter("masks", Picture("skin_masks.png"));
                    m.SetShaderParameter("hair", hair);
                    m.SetShaderParameter("crop", HairStyle[face] == "" ? id % 3 == 0 ? .25f : .86f : .8f);
                    m.SetShaderParameter("beard", (id * 5 + 3) % 7 switch { 0 or 1 => .72f, 2 or 3 => .3f, 4 => .16f, _ => 0 });
                    return m;
                }
            }
        }
    }
}
