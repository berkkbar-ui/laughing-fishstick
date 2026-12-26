using Godot;
using FootballSim;
using System;

// Beside the pitch: the colour of jacket and trousers and that of the shoulders, whose crest is on the chest, and whether he is the coach.
internal sealed record Tracksuit(Color Cloth, Color Yoke, int Side, bool Coach);

// What a man looks like: his head, his build, his kit. Heads and bodies are separate models, and every head fits every body (tools/blender/heads.py).
internal sealed partial class Athlete
{
    // Whose head it is, by club and shirt number: numbers of MEN in tools/blender/sources.py. The first elevens of two clubs share as few as possible.
    private static readonly int[][] Heads =
    [
        [21, 13, 11, 20, 24, 14, 22, 12, 0, 17, 25, 3, 26, 19, 18, 2, 23, 7],
        [15, 10, 7, 16, 2, 3, 1, 9, 4, 8, 27, 12, 19, 5, 24, 17, 20, 26],
        [19, 6, 17, 23, 26, 18, 9, 5, 21, 16, 8, 15, 7, 11, 24, 20, 4, 13],
        [23, 6, 26, 15, 4, 13, 3, 10, 5, 11, 12, 19, 2, 17, 1, 18, 27, 0]
    ];
    private const int Men = 28;
    private const string Fair = "0 1 3 4 7 15 19 21 23 24", Dark = "5 6 10 13 14 16 18 25";
    // The third and the fourth club see most heads for a second time: with hair of another colour, cut shorter, and skin that has seen more or less of the sun.
    private static readonly (Vector3 Fair, Vector3 Brown, float Tan)[] Twins =
    [
        (Vector3.One, Vector3.One, 1), (Vector3.One, Vector3.One, 1), (new(.55f, .50f, .48f), new(1.35f, 1.15f, 1), .93f), (new(1.75f, 1.5f, 1.2f), new(.7f, .7f, .75f), 1.05f)
    ];
    private static readonly Color[] EyeColours = [new("2b180d"), new("3d2614"), new("4b4227"), new("3a4e5c"), new("434f49"), new("4c331b"), new("5d7a8c")];
    // The outfield bodies of BODIES in footballer.py: how tall in metres and how strong, 0 to 1. Goalkeepers have two of their own, with gloves.
    private static readonly (int Body, float Tall, float Strong)[] Builds = [(0, 1.80f, .5f), (1, 1.84f, .6f), (2, 1.73f, .3f), (3, 1.86f, .9f), (5, 1.78f, .35f), (6, 1.76f, .6f), (7, 1.83f, .95f), (8, 1.86f, .3f)];
    private static readonly int[] Keepers = [4, 9];

    private Node3D? model;
    private MeshInstance3D mesh = null!, head = null!;
    private string[] slots = [], headSlots = [];
    // Which body and head he has, which twin of that head he is, and a number of his own for everything that makes him differ from others.
    private int build = -1, face = -1, twin, self;

    // Turn into a man of a club, by his shirt number, or without a club into somebody else. A club's men look the same in every match, wherever they play.
    public void Become(int club, int number, int? stranger = null)
    {
        self = club < 0 ? 200 + number : club * 20 + number;
        body.Scale = Vector3.One * (.985f + self * 13 % 9 * .0045f);
        twin = Math.Max(club, 0);
        var man = club < 0 ? null : Squads.Clubs[club].Players[number - 1];
        Assemble(man == null ? Builds[number % 2].Body : man.Keeper ? Keepers[(club + number / 11) % 2] : Built(man), stranger ?? (club < 0 ? number % Men : Heads[club][number - 1]));
    }

    // A head that nobody on the pitch has, for the officials and the coaches.
    public static int Stranger(Fixture fixture, int which)
    {
        for (int i = 0; ; i++)
        {
            bool taken = false;
            for (int side = 0; side < 2; side++)
                foreach (var man in fixture.Teams[side].Players) taken |= Heads[fixture.Teams[side].Club][man.Number - 1] == i % Men;
            if ((!taken || i >= Men) && which-- == 0) return i % Men;
        }
    }

    // Those who win headers are tall and those who win duels are strong.
    private static int Built(Profile man)
    {
        float tall = 1.80f + ((man[Stat.Heading] + man[Stat.Jumping]) / 2f - 70) * .0035f, strong = Mathf.Clamp((man[Stat.Strength] - 55) / 35f, 0, 1);
        int best = 0;
        float miss = 99;
        foreach (var (build, t, s) in Builds)
        {
            float off = Mathf.Abs(t - tall) * 9 + Mathf.Abs(s - strong);
            if (off < miss) (best, miss) = (build, off);
        }
        return best;
    }

    private void Assemble(int newBuild, int newFace)
    {
        if (build == newBuild && face == newFace) return;
        (build, face) = (newBuild, newFace);
        if (model != null)
        {
            body.RemoveChild(model);
            model.QueueFree();
        }
        model = GD.Load<PackedScene>($"res://models/Body{build}.glb").Instantiate<Node3D>();
        body.AddChild(model);
        mesh = (MeshInstance3D)model.FindChildren("*", "MeshInstance3D", true, false)[0];
        // The rig measures itself, so contacts stay exact whatever his size.
        rig = new Rig(model);
        head = Attach(GD.Load<PackedScene>($"res://models/Head{face}.glb").Instantiate<Node3D>(), rig.Skeleton);
        // Dives and jumps leave the box of the rest pose.
        mesh.CustomAabb = head.CustomAabb = new Aabb(new(-1.6f, -.2f, -1.6f), new(3.2f, 3, 3.2f));
        (slots, headSlots) = (Slots(mesh), Slots(head));
        strikes.Clear();
        dirt = -1;
        FindFace();
        foreach (var gait in Gaits) rig.FindSteps(gait, Vector3.Forward);
        foreach (var gait in new[] { Upright, Driving, Loose, Easy, Stroll, Bend, Launch }) rig.FindSteps(gait, Vector3.Forward);
        rig.FindSteps(WalkBack, Vector3.Back);
        rig.FindSteps(JogBack, Vector3.Back);
        rig.FindSteps(StepRight, Vector3.Right);
        rig.FindSteps(Shuffle, Vector3.Right);
    }

    // Puts a head on the neck of a body. It was made on that of the first body, so it moves as far as the necks are apart.
    private static MeshInstance3D Attach(Node3D from, Skeleton3D onto)
    {
        var part = (MeshInstance3D)from.FindChildren("*", "MeshInstance3D", true, false)[0];
        var own = (Skeleton3D)from.FindChildren("*", "Skeleton3D", true, false)[0];
        var shift = onto.GetBoneGlobalRest(onto.FindBone("Neck")).Origin - own.GetBoneGlobalRest(own.FindBone("Neck")).Origin;
        var skin = new Skin();
        for (int i = 0; i < part.Skin.GetBindCount(); i++)
        {
            string bone = part.Skin.GetBindName(i);
            skin.AddNamedBind(bone, onto.GetBoneGlobalRest(onto.FindBone(bone)).AffineInverse().TranslatedLocal(shift));
        }
        part.GetParent().RemoveChild(part);
        part.Owner = null;
        from.QueueFree();
        onto.AddChild(part);
        part.Transform = Transform3D.Identity;
        part.Skin = skin;
        part.Skeleton = new("..");
        return part;
    }

    private static string[] Slots(MeshInstance3D of)
    {
        var names = new string[of.Mesh.GetSurfaceCount()];
        for (int s = 0; s < names.Length; s++) names[s] = of.Mesh.SurfaceGetMaterial(s).ResourceName.Split('.')[0];
        return names;
    }

    // Sweat and grass stains, 0 to 1. Some fall more often than others.
    public void Soil(float share)
    {
        share *= id >= 22 ? .25f : .55f + self * 7 % 11 * .045f;
        if (Mathf.Abs(share - dirt) < .01f) return;
        dirt = share;
        mesh.SetInstanceShaderParameter("dirt", share);
        head.SetInstanceShaderParameter("dirt", share);
    }

    // Dress a player of a club, or an official when there is no club. glaring: the colour of a goalkeeper, or null for the others. captain: whether he wears the
    // armband. beside: what somebody beside the pitch wears.
    public void Kit(Club? club, Color? glaring, Texture2D letters, bool captain = false, Tracksuit? beside = null)
    {
        ResetAction();
        ResetPose();
        bool keeper = glaring != null, plain = keeper || club == null;
        var suit = beside?.Cloth;
        var shirt = glaring ?? club?.Shirt ?? suit ?? Club.Official;
        var shorts = club == null ? suit ?? new Color("15171b") : keeper ? shirt.Darkened(.55f) : club.Shorts;
        for (int s = 0; s < slots.Length; s++)
            mesh.SetSurfaceOverrideMaterial(s, slots[s] switch
            {
                "Shirt" => Cloth(0),
                "Shorts" => Cloth(1),
                "Socks" => Cloth(2),
                "Boots" => Boots(suit != null),
                "Glove" => Made("glove", ("colour", shirt)),
                _ => Made("skin", ("limbs", Shaders.Picture("limbs.jpg")), ("colours", Shaders.Picture($"head{face}.webp")), ("tan_", Twins[twin].Tan), ("suited", suit != null), ("suit", shorts))
            });
        // A coach is twenty years older than his players, and his hair shows it.
        float grey = beside is { Coach: true } ? .6f : 0;
        var own = $" {face} ";
        bool fair = $" {Fair} ".Contains(own), dark = $" {Dark} ".Contains(own);
        var dye = dark ? Vector3.One : fair ? Twins[twin].Fair : Twins[twin].Brown;
        int[] eyes = fair ? [3, 4, 6, 2] : dark ? [0, 1] : [1, 5, 2];
        for (int s = 0; s < headSlots.Length; s++)
            head.SetSurfaceOverrideMaterial(s, headSlots[s] switch
            {
                "Eye" => Made("eye", ("colour", EyeColours[eyes[(face * 5 + twin) % eyes.Length]]), ("seed", self * 1.7f)),
                "Strands" => Made("strands", ("strands", Shaders.Picture("strands.webp")), ("colours", Shaders.Picture($"head{face}.webp")), ("dye", dye), ("grey", grey)),
                _ => Made("head", ("colours", Shaders.Picture($"head{face}.webp")), ("relief", Shaders.Picture($"head{face}_relief.webp")), ("pores", Shaders.Picture("pores.webp")), ("dye", dye), ("grey", grey), ("tan_", Twins[twin].Tan))
            });

        Material Cloth(int part)
        {
            var second = beside?.Yoke ?? (plain ? shirt.Lerp(Colors.Black, .45f) : club!.Second);
            var trim = plain ? shirt.Darkened(.72f) : club!.Trim;
            var print = !plain ? club!.Print : Readable(shirt);
            return Made("cloth",
                ("part", part), ("primary", part == 1 ? shorts : part == 2 ? plain ? shorts : shirt.Darkened(.06f) : shirt), ("secondary", second), ("trim", part == 1 ? shirt : trim),
                ("print", part == 1 ? Readable(shorts) : print), ("folds", Shaders.Picture("folds.png")), ("sheet", Shaders.Picture($"kit{(plain ? Club.KeeperSheet : club!.Index)}.png")),
                ("letters", letters), ("grain", Shaders.Picture("concrete.jpg")), ("outline", print.Luminance > .5f ? trim.Darkened(.2f) : second.Luminance > .5f ? second : shirt),
                ("cell", Shirts.Place(id)), ("badge", Shirts.Place(Shirts.Badge + (beside?.Side ?? id / 11 % 2))), ("suited", suit != null), ("lettered", club != null),
                ("captain", captain), ("seed", id * .37f));
        }
    }

    private static Color Readable(Color on) => on.Luminance > .42f ? new("10141c") : new("fbfbf6");

    private Material Boots(bool trainers)
    {
        Color[] uppers = [new("16181d"), new("f2f2ee"), new("ff5a1f"), new("d7f23a"), new("1fb7e8"), new("e8296b")];
        int style = trainers ? 0 : (self * 5 + 2) % uppers.Length;
        return Made("boots", ("marks", Shaders.Picture("boots.png")), ("upper", uppers[style]), ("accent", style is 0 or 5 ? new Color("f2f2ee") : new Color("16181d")),
            ("sole", trainers ? new Color("f2f2ee") : style is 0 ? new Color("ff5a1f") : new Color("23262c")));
    }

    private static ShaderMaterial Made(string shader, params ReadOnlySpan<(string Name, Variant Value)> settings)
    {
        var made = Shaders.Material(shader);
        foreach (var (name, value) in settings) made.SetShaderParameter(name, value);
        return made;
    }
}
