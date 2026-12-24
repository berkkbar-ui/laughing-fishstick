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
    // Skin tones each face can have, how tightly its hair curls (below 0: shaved), which way its locks lie and its eyebrows.
    private static readonly int[][] Tones = [[0, 1, 2], [4, 5], [0, 1], [0, 1], [0, 1], [3, 4], [1, 2], [3, 4, 5], [0, 1], [4, 5]];
    private static readonly float[] Curl = [0, .8f, 0, .1f, 0, 1, .2f, 1, 0, -1];
    private static readonly Vector2[] Flow = [new(.3f, -1), new(0, 1), new(.15f, 1), new(0, 1), new(1, -.3f), new(0, 1), new(0, 1), new(0, 1), new(1, -.3f), new(0, 1)];
    private static readonly int[] Brow = [1, 4, 3, 3, 8, 1, 4, 2, 9, 10];
    private static readonly Color[] HairColors = [new("17110d"), new("241710"), new("3a2618"), new("523a25"), new("86704f")];
    private static readonly Color[] EyeColors = [new("2b180d"), new("3d2614"), new("4b4227"), new("3d5668"), new("46564f")];
    private readonly Node3D body;
    private readonly Rig rig;
    private readonly MeshInstance3D mesh;
    private readonly string[] slots;
    private readonly float[] reaching = new float[2];
    private readonly Dictionary<(MotionClip, bool), Vector3> strikes = new();
    private float sink, dirt = -1;
    private Vector3 trail, trailRate;
    private readonly MeshInstance3D ring, nextRing, chevron;
    private readonly MeshInstance3D? prop;
    private readonly int id, face;

    // id: 0 to 21 are the players, then the referee and his assistants.
    public Athlete(Node3D parent, int id)
    {
        this.id = id;
        bool official = id >= 22;
        int team = id / 11, squad = id % 11;
        face = squad == 0 && !official ? Keepers[team] : Outfield[(squad * 3 + team) % Outfield.Length];
        body = new Node3D();
        parent.AddChild(body);
        var model = GD.Load<PackedScene>("res://models/Footballer" + (face == 0 ? "" : face.ToString()) + ".glb").Instantiate<Node3D>();
        body.AddChild(model);
        mesh = (MeshInstance3D)model.FindChildren("*", "MeshInstance3D", true, false)[0];
        // Dives and jumps leave the box of the rest pose.
        mesh.CustomAabb = new Aabb(new(-1.6f, -.2f, -1.6f), new(3.2f, 3, 3.2f));
        FindFace();
        rig = new Rig(model);
        foreach (var gait in Gaits) rig.FindSteps(gait, Vector3.Forward);
        foreach (var gait in new[] { Upright, Driving, Bend, Launch }) rig.FindSteps(gait, Vector3.Forward);
        rig.FindSteps(WalkBack, Vector3.Back);
        rig.FindSteps(JogBack, Vector3.Back);
        rig.FindSteps(StepRight, Vector3.Right);
        rig.FindSteps(Shuffle, Vector3.Right);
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
        if (!official) return;
        // A card for the referee, a flag for the assistants.
        prop = new MeshInstance3D
        {
            Mesh = new BoxMesh { Size = id == 22 ? new(.075f, .105f, .002f) : new(.30f, .26f, .004f) },
            MaterialOverride = new StandardMaterial3D { Roughness = .5f, AlbedoColor = new Color("f4631e") },
            Visible = id > 22
        };
        body.AddChild(prop);
        if (id == 22) return;
        prop.AddChild(new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = .008f, BottomRadius = .009f, Height = .52f, RadialSegments = 8, Rings = 1 },
            MaterialOverride = new StandardMaterial3D { Roughness = .5f, AlbedoColor = new Color("23262c") },
            Position = new(-.15f, -.13f, 0)
        });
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

    // Sweat and grass stains, 0 to 1. Some fall more often than others.
    public void Soil(float share)
    {
        share *= id >= 22 ? .25f : .55f + id * 7 % 11 * .045f;
        if (Mathf.Abs(share - dirt) < .01f) return;
        dirt = share;
        mesh.SetInstanceShaderParameter("dirt", share);
    }

    public void Visible(bool on)
    {
        body.Visible = on;
        if (!on) ring.Visible = nextRing.Visible = chevron.Visible = false;
    }

    // Dress a player of a club, or an official when there is no club.
    public void Kit(Club? club, Texture2D letters)
    {
        ResetAction();
        ResetPose();
        bool keeper = id % 11 == 0 && id < 22;
        int team = id / 11 % 2;
        int tone = Tones[face][(id * 7 + id / 11) % Tones[face].Length];
        // Most hair is dark, and fair hair only grows on the fairest skin.
        var hair = HairColors[tone >= 3 ? id % 2 : tone == 0 && id % 4 == 1 ? 4 : (id * 5 + id / 7) % 4];
        var shirt = club == null ? new Color("1c1f25") : keeper ? Club.KeeperShirt(id / 11) : club.Shirt;
        bool plain = keeper || club == null;
        var shorts = club == null ? new Color("15171b") : keeper ? shirt.Darkened(.55f) : club.Shorts;
        var second = plain ? shirt.Lerp(Colors.Black, .45f) : club!.Second;
        var trim = plain ? shirt.Darkened(.72f) : club!.Trim;
        var print = plain ? new Color("fbfbf6") : club!.Print;
        int sheet = plain ? Club.KeeperSheet : System.Array.IndexOf(Club.All, club);
        for (int s = 0; s < slots.Length; s++) mesh.SetSurfaceOverrideMaterial(s, Dress(slots[s]));

        Material Dress(string slot)
        {
            switch (slot)
            {
                case "Shirt" or "Shorts" or "Socks":
                {
                    var m = Shaders.Material("cloth");
                    int part = slot == "Shirt" ? 0 : slot == "Shorts" ? 1 : 2;
                    m.SetShaderParameter("part", part);
                    m.SetShaderParameter("primary", part == 1 ? shorts : part == 2 ? plain ? shorts : shirt.Darkened(.06f) : shirt);
                    m.SetShaderParameter("secondary", second);
                    m.SetShaderParameter("trim", part == 1 ? shirt : trim);
                    m.SetShaderParameter("print", part == 1 ? shorts.Luminance > .42f ? new Color("10141c") : new Color("fbfbf6") : print);
                    m.SetShaderParameter("folds", Shaders.Picture("folds.png"));
                    m.SetShaderParameter("sheet", Shaders.Picture($"kit{sheet}.png"));
                    m.SetShaderParameter("letters", letters);
                    m.SetShaderParameter("grain", Shaders.Picture("concrete.jpg"));
                    m.SetShaderParameter("outline", print.Luminance > .5f ? trim.Darkened(.2f) : second.Luminance > .5f ? second : shirt);
                    m.SetShaderParameter("cell", Shirts.Place(id));
                    m.SetShaderParameter("badge", Shirts.Place(Shirts.Badge + team));
                    m.SetShaderParameter("lettered", club != null);
                    m.SetShaderParameter("captain", club != null && id % 11 == 9);
                    m.SetShaderParameter("seed", id * .37f);
                    return m;
                }
                case "Hair":
                {
                    var m = Shaders.Material("hair");
                    m.SetShaderParameter("masks", Shaders.Picture("skin_masks.png"));
                    m.SetShaderParameter("curl", Mathf.Max(Curl[face], 0));
                    m.SetShaderParameter("flow", Flow[face]);
                    m.SetShaderParameter("tint", hair);
                    return m;
                }
                case "Brow":
                {
                    var m = Shaders.Material("brow");
                    int style = Brow[face] - 1;
                    m.SetShaderParameter("sheet", Shaders.Picture("brows.png"));
                    m.SetShaderParameter("cell", new Vector4(style % 5 * 205 / 1024f, style / 5 / 3f, 204 / 1024f, 204 / 768f));
                    m.SetShaderParameter("tint", hair.Darkened(.25f));
                    return m;
                }
                case "Eye":
                {
                    var m = Shaders.Material("eye");
                    m.SetShaderParameter("colour", EyeColors[tone >= 2 ? id % 2 : (id * 5 + 1) % EyeColors.Length]);
                    m.SetShaderParameter("seed", id * 1.7f);
                    return m;
                }
                case "Boots":
                {
                    var m = Shaders.Material("boots");
                    Color[] uppers = [new("16181d"), new("f2f2ee"), new("ff5a1f"), new("d7f23a"), new("1fb7e8"), new("e8296b")];
                    int style = (id * 5 + 2) % uppers.Length;
                    m.SetShaderParameter("marks", Shaders.Picture("boots.png"));
                    m.SetShaderParameter("upper", uppers[style]);
                    m.SetShaderParameter("accent", style is 0 or 5 ? new Color("f2f2ee") : new Color("16181d"));
                    m.SetShaderParameter("sole", style is 0 ? new Color("ff5a1f") : new Color("23262c"));
                    return m;
                }
                case "Glove":
                {
                    var m = Shaders.Material("glove");
                    m.SetShaderParameter("colour", shirt);
                    return m;
                }
                default:
                {
                    var m = Shaders.Material("skin");
                    m.SetShaderParameter("tone", Shaders.Picture($"skin{tone}.jpg"));
                    m.SetShaderParameter("relief", Shaders.Picture("skin_normal.jpg"));
                    m.SetShaderParameter("masks", Shaders.Picture("skin_masks.png"));
                    m.SetShaderParameter("hair", hair);
                    m.SetShaderParameter("crop", Curl[face] < 0 ? .30f : .72f);
                    m.SetShaderParameter("beard", (id * 5 + 3) % 7 switch { 0 or 1 => .72f, 2 or 3 => .3f, 4 => .16f, _ => 0 });
                    return m;
                }
            }
        }
    }
}
