using Godot;
using FootballSim;
using System;
using System.Collections.Generic;

// One footballer on the pitch: body, face, kit and the markers under his feet. AthleteFrame.cs samples a player from the
// simulation, AthletePose.cs turns that sample into a pose, and Rig.cs puts the pose on the skeleton.
// Beside the pitch: the colour of jacket and trousers and that of the shoulders, whose crest is on the chest, and whether he is the coach.
internal sealed record Tracksuit(Color Cloth, Color Yoke, int Side, bool Coach);

internal sealed partial class Athlete
{
    // Outfield bodies, then goalkeepers' bodies with gloves. See FACES in tools/blender/footballer.py.
    private static readonly int[] Outfield = [0, 1, 2, 3, 5, 6, 7, 8, 10, 11], Keepers = [4, 9];
    // What sets a face apart besides its shape: its skin tone and the colour of its hair and eyes, one for each team, how tightly the hair curls (below 0:
    // shaved), how much beard and how many freckles show, 0 to 1, and its moles: where on the head's sheet and
    // how wide in millimetres. Melanin is its share of the epidermis: 1.3 to 6 % in light skin, 11 to 16 % in brown and 18 to 43 % in dark skin, and a little more in anybody who trains
    // outdoors.
    private sealed record Features(float[] Melanin, int[] Hair, int[] Eyes, float Curl = 0, float Beard = 0, bool Goatee = false, float Freckles = 0, params Vector3[] Moles);
    private static readonly Features[] Looks =
    [
        new([.095f, .070f], [1, 0], [1, 2], Beard: .46f, Moles: [new(.62f, .43f, 1.1f)]),
        new([.340f, .400f], [0, 0], [0, 1], .8f, .52f),
        new([.068f, .080f], [0, 0], [0, 1], Beard: .20f, Moles: [new(.40f, .47f, .9f)]),
        new([.055f, .070f], [2, 3], [4, 2], Beard: .58f),
        new([.062f, .075f], [0, 1], [0, 5], Beard: .20f, Moles: [new(.61f, .50f, 1.2f), new(.37f, .35f, .8f), new(.57f, .18f, .7f)]),
        new([.150f, .200f], [1, 0], [5, 0], 1, .30f, Moles: [new(.62f, .40f, 1), new(.39f, .33f, .8f), new(.46f, .56f, .9f)]),
        new([.040f, .048f], [5, 3], [3, 4], Beard: .34f, Freckles: .6f),
        new([.240f, .320f], [0, 0], [1, 0], 1, .55f),
        new([.046f, .058f], [6, 4], [6, 3], Beard: .42f, Freckles: .2f),
        new([.280f, .220f], [0, 0], [5, 2], -1, .50f),
        new([.115f, .140f], [0, 1], [2, 0], Beard: .50f, Moles: [new(.60f, .39f, .9f)]),
        new([.080f, .100f], [1, 0], [0, 1], Beard: .62f, Goatee: true)
    ];
    // Blood takes about a fiftieth of the dermis at rest and more of it in a man who runs (tools/blender/optics.py).
    private const float Blood = .055f;
    // From black over brown to blond, then red and straw.
    private static readonly Color[] HairColors = [new("17110d"), new("241710"), new("3a2618"), new("523a25"), new("5f4a30"), new("5c3521"), new("6a5940")];
    private static readonly Color[] EyeColors = [new("2b180d"), new("3d2614"), new("4b4227"), new("3a4e5c"), new("434f49"), new("4c331b"), new("5d7a8c")];
    private readonly Node3D body;
    private Rig rig = null!;
    private MeshInstance3D mesh = null!;
    private Node3D? model;
    private string[] slots = [];
    private readonly float[] reaching = new float[2];
    private readonly Dictionary<(MotionClip, bool), Vector3> strikes = new();
    private float sink, dirt = -1;
    private Vector3 trail, trailRate;
    private readonly Marker ring, nextRing;
    private readonly MeshInstance3D chevron;
    private readonly MeshInstance3D? prop;
    private readonly int id;
    // Who he is, whatever he does on the pitch: his face, which of its colourings he has, and a number of his own for everything that makes him differ from others.
    private int face = -1, tone, self;

    // id: 0 to 21 are the players, then the referee and his assistants, then the coaches and substitutes.
    public Athlete(Node3D parent, int id)
    {
        this.id = id;
        body = new Node3D();
        parent.AddChild(body);
        Become(-1, id);
        var color = Palette.Markers[id / 11 % 2];
        ring = new(parent, color, .5f, .045f, .3f, 1, true);
        nextRing = new(parent, color, .44f, .028f, .06f, .62f, false, 8);
        var tint = Shaders.Material("pointer");
        tint.SetShaderParameter("tint", color);
        chevron = new MeshInstance3D { Mesh = new QuadMesh { Size = Vector2.One * 2 }, MaterialOverride = tint, ExtraCullMargin = 2, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false };
        parent.AddChild(chevron);
        if (id is < 22 or >= Tape.People) return;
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

    // Turn into a man of a club, by his shirt number, or without a club into somebody else. A club's men look the same in every match, wherever they play. Its first eleven all have
    // faces of their own, and those on the bench other hair, skin and beards.
    public void Become(int club, int number)
    {
        self = club < 0 ? 200 + number : club * 20 + number;
        bool keeper = club >= 0 && Squads.Clubs[club].Players[number - 1].Keeper;
        tone = club < 0 ? number / 11 % 2 : (club + (number > 11 ? 2 : 0)) % 4;
        body.Scale = Vector3.One * (.985f + self * 13 % 9 * .0045f);
        int next = keeper ? Keepers[(club + number / 11) % 2] : Outfield[(number * 3 + Math.Max(club, 0)) % Outfield.Length];
        if (face == next) return;
        face = next;
        if (model != null)
        {
            body.RemoveChild(model);
            model.QueueFree();
        }
        model = GD.Load<PackedScene>("res://models/Footballer" + (face == 0 ? "" : face.ToString()) + ".glb").Instantiate<Node3D>();
        body.AddChild(model);
        mesh = (MeshInstance3D)model.FindChildren("*", "MeshInstance3D", true, false)[0];
        // Dives and jumps leave the box of the rest pose.
        mesh.CustomAabb = new Aabb(new(-1.6f, -.2f, -1.6f), new(3.2f, 3, 3.2f));
        strikes.Clear();
        dirt = -1;
        FindFace();
        // The rig measures itself, so contacts stay exact whatever his size.
        rig = new Rig(model);
        foreach (var gait in Gaits) rig.FindSteps(gait, Vector3.Forward);
        foreach (var gait in new[] { Upright, Driving, Loose, Easy, Stroll, Bend, Launch }) rig.FindSteps(gait, Vector3.Forward);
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
    }

    // Four colourings of a face: the two that were made for it, and two between them with the hair of one and the eyes of the other.
    private static float Skin(Features look, int tone) => tone < 2 ? look.Melanin[tone] : Mathf.Lerp(look.Melanin[0], look.Melanin[1], tone == 2 ? .4f : 1.25f);
    private static int Hairs(Features look, int tone) => look.Hair[tone < 2 ? tone : 3 - tone];
    // Even a man who has just shaved shows where his beard would grow. On the bench those with a beard have shaved and some of the others have not.
    private float Bearded(Features look) => Mathf.Max(.16f, tone < 2 && self < 200 || self >= 200 ? look.Beard : look.Beard > .3f ? .08f : look.Beard + (self % 3 == 0 ? .4f : .12f));

    // Sweat and grass stains, 0 to 1. Some fall more often than others.
    public void Soil(float share)
    {
        share *= id >= 22 ? .25f : .55f + self * 7 % 11 * .045f;
        if (Mathf.Abs(share - dirt) < .01f) return;
        dirt = share;
        mesh.SetInstanceShaderParameter("dirt", share);
    }

    public bool Shown => body.Visible;

    public void Visible(bool on)
    {
        body.Visible = on;
        if (!on) ring.Visible = nextRing.Visible = chevron.Visible = false;
    }

    // Dress a player of a club, or an official when there is no club. glaring: the colour of a goalkeeper, or null for the others. beside: what somebody
    // beside the pitch wears.
    public void Kit(Club? club, Color? glaring, Texture2D letters, Tracksuit? beside = null)
    {
        ResetAction();
        ResetPose();
        bool keeper = glaring != null;
        int team = id / 11 % 2;
        var look = Looks[face];
        // A coach is twenty years older than his players, and his hair shows it.
        var hair = HairColors[Hairs(look, tone)];
        if (beside is { Coach: true }) hair = hair.Lerp(new("8c8a88"), .55f);
        var suit = beside?.Cloth;
        var shirt = glaring ?? club?.Shirt ?? suit ?? Club.Official;
        bool plain = keeper || club == null;
        var shorts = club == null ? suit ?? new Color("15171b") : keeper ? shirt.Darkened(.55f) : club.Shorts;
        var second = beside?.Yoke ?? (plain ? shirt.Lerp(Colors.Black, .45f) : club!.Second);
        var trim = plain ? shirt.Darkened(.72f) : club!.Trim;
        var print = !plain ? club!.Print : shirt.Luminance > .42f ? new Color("10141c") : new Color("fbfbf6");
        int sheet = plain ? Club.KeeperSheet : club!.Index;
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
                    m.SetShaderParameter("badge", Shirts.Place(Shirts.Badge + (beside?.Side ?? team)));
                    m.SetShaderParameter("suited", suit != null);
                    m.SetShaderParameter("lettered", club != null);
                    m.SetShaderParameter("captain", club != null && self % 20 == 10);
                    m.SetShaderParameter("seed", id * .37f);
                    return m;
                }
                case "Hair":
                {
                    var m = Shaders.Material("hair");
                    m.SetShaderParameter("curl", Mathf.Max(look.Curl, 0));
                    m.SetShaderParameter("tint", hair);
                    return m;
                }
                case "Locks":
                {
                    var m = Shaders.Material("locks");
                    m.SetShaderParameter("tint", hair);
                    return m;
                }
                case "Brow":
                {
                    var m = Shaders.Material("brow");
                    m.SetShaderParameter("sheet", Shaders.Picture("brows.png"));
                    m.SetShaderParameter("tint", hair.Darkened(.5f));
                    return m;
                }
                case "Eye":
                {
                    var m = Shaders.Material("eye");
                    m.SetShaderParameter("colour", EyeColors[look.Eyes[tone % 2]]);
                    m.SetShaderParameter("seed", self * 1.7f);
                    return m;
                }
                case "Boots":
                {
                    var m = Shaders.Material("boots");
                    Color[] uppers = [new("16181d"), new("f2f2ee"), new("ff5a1f"), new("d7f23a"), new("1fb7e8"), new("e8296b")];
                    int style = suit != null ? 0 : (self * 5 + 2) % uppers.Length;
                    m.SetShaderParameter("marks", Shaders.Picture("boots.png"));
                    m.SetShaderParameter("upper", uppers[style]);
                    m.SetShaderParameter("accent", style is 0 or 5 ? new Color("f2f2ee") : new Color("16181d"));
                    m.SetShaderParameter("sole", suit != null ? new Color("f2f2ee") : style is 0 ? new Color("ff5a1f") : new Color("23262c"));
                    return m;
                }
                case "Glove":
                {
                    var m = Shaders.Material("glove");
                    m.SetShaderParameter("colour", shirt);
                    return m;
                }
                case "Head":
                {
                    var m = Shaders.Material("head");
                    m.SetShaderParameter("maps", Shaders.Picture("head_maps.png"));
                    m.SetShaderParameter("masks", Shaders.Picture("head_masks.png"));
                    m.SetShaderParameter("relief", Shaders.Picture("head_relief.png"));
                    m.SetShaderParameter("detail", Shaders.Picture("hairs.png"));
                    m.SetShaderParameter("melanin", Skin(look, tone));
                    m.SetShaderParameter("blood", Blood);
                    m.SetShaderParameter("hair", hair);
                    m.SetShaderParameter("crop", look.Curl < 0 ? .45f : 1);
                    m.SetShaderParameter("beard", Bearded(look));
                    m.SetShaderParameter("brow", .10f + .12f * (self * 5 % 6));
                    m.SetShaderParameter("goatee", look.Goatee);
                    m.SetShaderParameter("freckles", look.Freckles);
                    m.SetShaderParameter("moles", look.Moles);
                    return m;
                }
                default:
                {
                    var m = Shaders.Material("skin");
                    m.SetShaderParameter("limbs", Shaders.Picture("limbs.jpg"));
                    m.SetShaderParameter("melanin", Skin(look, tone));
                    m.SetShaderParameter("blood", Blood);
                    m.SetShaderParameter("suited", suit != null);
                    m.SetShaderParameter("suit", shorts);
                    return m;
                }
            }
        }
    }
}
