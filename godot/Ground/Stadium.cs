using Godot;
using System;
using System.Collections.Generic;

// The ground: lighting, turf, stands, crowd, advertising and video screens. tools/blender/venue.py builds the models and
// the seat list, crowd.py and grass.py the pictures. Everything here is set up once; per frame only shader values change.
internal sealed class Stadium
{
    private readonly Node3D root = new();
    private readonly ShaderMaterial net, crowd, boards, ribbon;
    private readonly Godot.Environment environment;
    private readonly DirectionalLight3D sun, house;
    private readonly DirectionalLight3D[] floods;
    private readonly ShaderMaterial sky;
    // The stands, the boards and the lamps as the ball, boots and eyes mirror them: one picture of all sides from the middle of the pitch, taken when the light changes.
    private readonly ReflectionProbe mirror = new()
    {
        Position = new(0, 3, 0), Size = new(150, 60, 116), BoxProjection = true, Interior = false, MaxDistance = 260, UpdateMode = ReflectionProbe.UpdateModeEnum.Once,
        AmbientMode = ReflectionProbe.AmbientModeEnum.Disabled, CullMask = Bowl | Ground, EnableShadows = false
    };
    private readonly StandardMaterial3D lamps = new() { AlbedoColor = new Color("f4f7ff"), EmissionEnabled = true, Emission = new Color("eaf1ff"), Roughness = .3f };
    private readonly Label score;
    private readonly SubViewport screen;
    private readonly float[] mood = new float[2];
    private float near;

    public Stadium(Node3D parent)
    {
        parent.AddChild(root);
        net = Shaders.Material("net");
        crowd = Shaders.Material("crowd");
        crowd.SetShaderParameter("people", Shaders.Picture("crowd.png"));
        crowd.SetShaderParameter("masks", Shaders.Picture("crowd_masks.png"));
        var adverts = Adverts();
        boards = Led(adverts, .92f, 16, 9);
        ribbon = Led(adverts, 1, 22, 0);
        (screen, score) = Screen();
        (sun, floods, house, sky, environment) = Light();
        foreach (string name in new[] { "Pitch", "Goals", "Stadium" }) Build(name);
        Seat();
        root.AddChild(mirror);
    }

    // Everything here, the light and the air included.
    public bool Shown { set => root.Visible = value; }

    // Only the light and the grass stay, for pictures of single people.
    public void Empty()
    {
        foreach (var child in root.GetChildren())
            if (child is Node3D node and not Light3D && node.Name != "Pitch") node.Visible = false;
    }

    // 0 low to 2 high.
    public int Detail
    {
        set
        {
            detail = value;
            environment.SsaoEnabled = value > 0;
            environment.GlowEnabled = value > 0;
            mirror.Visible = value > 0;
            sun.DirectionalShadowMaxDistance = value == 0 ? 110 : 170;
            // Two maps draw everybody twice instead of four times. The main camera stands 50 to 90 m from play: the second one, from 55 m on, is sharp enough for that.
            sun.DirectionalShadowMode = value == 0 ? DirectionalLight3D.ShadowMode.Parallel2Splits : DirectionalLight3D.ShadowMode.Parallel4Splits;
            sun.DirectionalShadowBlendSplits = value > 0;
            near = -1;
            Near(0);
            // In the evening the sun's shadow is the one that counts.
            for (int i = 0; i < 4; i++) floods[i].ShadowEnabled = !sun.Visible && (value > 0 || i % 2 == 0);
        }
    }

    // What a quality adds to the light, each with the way to leave it out.
    public IEnumerable<(string Name, Action Without)> Parts(int quality)
    {
        if (quality == 0) yield break;
        yield return ("ambient occlusion", () => environment.SsaoEnabled = false);
        yield return ("glow", () => environment.GlowEnabled = false);
        yield return ("the stadium in reflections", () => mirror.Visible = false);
    }

    // Club colours for the supporters, the light ribbon and the screens.
    public void Dress(Color home, Color away)
    {
        crowd.SetShaderParameter("home", home);
        crowd.SetShaderParameter("away", away);
        ribbon.SetShaderParameter("wash", home);
    }

    public void Show(string text)
    {
        if (score.Text == text) return;
        score.Text = text;
        screen.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    // Spend the first quarter of the shadow map on a close subject. subject: metres to it, 0 for a wide picture.
    public void Near(float subject)
    {
        float reach = subject <= 0 || subject > 9 ? 0 : subject < 2.5f ? 4 : 12;
        if (reach == near) return;
        near = reach;
        sun.DirectionalShadowSplit1 = reach == 0 ? detail == 0 ? .5f : .16f : reach / sun.DirectionalShadowMaxDistance;
        foreach (var flood in floods) flood.DirectionalShadowSplit1 = reach == 0 ? .4f : reach / flood.DirectionalShadowMaxDistance;
    }

    // Where a scorer celebrates, and how much the people near him surge towards him, from 0 to 1.
    public void Surge(float dt, Vector3 scorer, bool now)
    {
        surge = Mathf.MoveToward(surge, now ? 1 : 0, dt * .8f);
        crowd.SetShaderParameter("scorer", new Vector3(scorer.X, scorer.Z, surge));
    }
    private float surge;

    // home and away: how excited the supporters of each side are, from 0, quiet, to 1, a goal. impact and age: where and how long ago the ball met the net.
    public void Update(float dt, float home, float away, Vector3 impact, float age)
    {
        // Supporters rise faster than they settle.
        for (int t = 0; t < 2; t++)
        {
            float to = t == 0 ? home : away;
            mood[t] = Mathf.Lerp(mood[t], to, 1 - Mathf.Exp(-dt * (to > mood[t] ? 5 : 1.1f)));
        }
        crowd.SetShaderParameter("mood", new Vector2(mood[0], mood[1]));
        net.SetShaderParameter("impact", impact);
        net.SetShaderParameter("age", age);
    }

    // The light at one hour: the sun, the four floodlights, the sky and the air. Air of density d hides 1 - exp(-d x) of what lies x metres away behind its own light: at
    // night, when the floodlights fill it, a seventh of the far stand.
    private sealed record Hour(Vector3 Sun, string SunColor, float SunEnergy, float Floods, float House, string Top, string Horizon, string Glow, string Cloud, float Spread,
        float Ambient, string Haze, float Density, float Exposure, float Lamps, float Boards);

    private static readonly Hour[] Hours =
    [
        // Afternoon: the sun stands over the main stand, whose roof shades the near side of the pitch.
        new(new(-52, -34, 0), "ffefd6", 2.4f, 0, 0, "5a74b0", "bcd0ea", "ffe9c8", "fffefb", 1, 1.8f, "b4c8e0", .00035f, 1.0f, 2.2f, .6f),
        // Evening: low and warm from behind one corner, long shadows, the floodlights just switched on.
        new(new(-34, 58, 0), "ffc48a", 2.7f, .16f, .12f, "4c639c", "d9b9a6", "ffb878", "ffd9bc", 1.2f, .66f, "d6b8a8", .0006f, 1.05f, 4, .52f),
        // Night: four floodlit corners, and stands lit by little more than what spills over.
        new(new(-58, -34, 0), "ffffff", 0, .74f, .5f, "0d1424", "26324a", "000000", "1d2536", 0, .7f, "4a5870", .0014f, 1.12f, 7, .42f)
    ];

    public static readonly string[] HourNames = ["Afternoon", "Evening", "Night"];

    // Shadows of the bowl itself fall in the sun only: the floodlights hang above everything that could be in their way.
    internal const uint Bowl = 2;
    // The grass, which is mirrored as well, while the people on it are not.
    private const uint Ground = 4;
    private int hour = -1, detail = 2;

    public int Time
    {
        set
        {
            if (hour == value) return;
            hour = value;
            var h = Hours[value];
            sun.Visible = h.SunEnergy > 0;
            (sun.RotationDegrees, sun.LightColor, sun.LightEnergy) = (h.Sun, new Color(h.SunColor), h.SunEnergy);
            house.Visible = h.House > 0;
            house.LightEnergy = h.House;
            foreach (var lamp in floods) (lamp.Visible, lamp.LightEnergy) = (h.Floods > 0, h.Floods);
            sky.SetShaderParameter("top", Linear(h.Top));
            sky.SetShaderParameter("horizon", Linear(h.Horizon));
            sky.SetShaderParameter("glow", Linear(h.Glow));
            sky.SetShaderParameter("cloud", Linear(h.Cloud));
            sky.SetShaderParameter("ground", Bounced(h));
            sky.SetShaderParameter("spread", h.Spread);
            (environment.AmbientLightColor, environment.AmbientLightEnergy) = (new Color(h.Haze), h.Ambient);
            environment.FogLightColor = new Color(h.Haze);
            environment.FogDensity = h.Density;
            environment.TonemapExposure = h.Exposure;
            lamps.EmissionEnergyMultiplier = h.Lamps;
            boards.SetShaderParameter("glare", h.Boards);
            ribbon.SetShaderParameter("glare", h.Boards);
            // A probe takes its picture again whenever it has moved.
            mirror.Position = new(0, 3 + .01f * value, 0);
            Detail = detail;
        }
    }

    // The light that comes from below and fills the shade under chins and brows: what falls on level ground, from the sun, the four floodlights and the sky, times the
    // share that the ground returns. A matt surface sends it evenly to all sides (Lambert). Below him a man sees grass (the mean of grass.jpg as turf.gdshader tints
    // it), and towards the edges boards, concrete and people. Half and half of both is by eye: the engine has one such light for the pitch and the stands.
    private static readonly Vector3 Grass = new(.038f, .122f, .024f), Around = new(.085f, .085f, .085f);
    private static Vector3 Bounced(Hour h)
    {
        var light = Linear(h.SunColor) * h.SunEnergy * Mathf.Sin(Mathf.DegToRad(-h.Sun.X)) + Linear(FloodColor) * h.Floods * 4 * Mathf.Sin(Mathf.DegToRad(FloodDrop)) + (Linear(h.Top) + Linear(h.Horizon)) / 2;
        return light * (Grass + Around) / 2;
    }

    private static Vector3 Linear(string color)
    {
        var c = new Color(color).SrgbToLinear();
        return new(c.R, c.G, c.B);
    }

    // How steeply the floodlights shine down, in degrees. Real ones have 4200 to 6200 K (UEFA Stadium Lighting Guide 2023), and the cameras are balanced to
    // them, so that on television they are white.
    private const float FloodDrop = 44;
    private const string FloodColor = "ffffff";

    private (DirectionalLight3D, DirectionalLight3D[], DirectionalLight3D, ShaderMaterial, Godot.Environment) Light()
    {
        var sun = new DirectionalLight3D
        {
            LightAngularDistance = .5f,
            ShadowEnabled = true,
            DirectionalShadowSplit2 = .30f,
            DirectionalShadowSplit3 = .52f,
            ShadowBias = .03f,
            ShadowNormalBias = 1.1f,
            ShadowBlur = .8f
        };
        root.AddChild(sun);
        // Four banks of lamps under the roof, one over each corner. Each throws a pale shadow of its own.
        var floods = new DirectionalLight3D[4];
        for (int i = 0; i < 4; i++)
        {
            floods[i] = new DirectionalLight3D
            {
                RotationDegrees = new(-FloodDrop, 52 + (i / 2 * 180) + (i % 2 * 76), 0),
                LightColor = new Color(FloodColor),
                LightCullMask = ~Bowl,
                SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly,
                ShadowEnabled = true,
                ShadowCasterMask = ~Bowl,
                DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel2Splits,
                DirectionalShadowSplit1 = .4f,
                DirectionalShadowMaxDistance = 130,
                ShadowBias = .04f,
                ShadowNormalBias = 1.2f,
                // Soft by a fixed amount. Worked out from the size of the lamps, as the engine can do, it left bright dots in the shadow under every chin.
                ShadowBlur = 1.8f,
                Visible = false
            };
            root.AddChild(floods[i]);
        }
        // What the lamps spill into the stands.
        var house = new DirectionalLight3D
        {
            RotationDegrees = new(-62, 20, 0),
            LightColor = new Color("dfe8ff"),
            LightCullMask = Bowl,
            SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly,
            Visible = false
        };
        root.AddChild(house);
        // The lamps in the ceiling of the players' tunnel.
        root.AddChild(new OmniLight3D { Position = new(0, 1.5f, -45), OmniRange = 9, LightEnergy = 1.4f, LightSpecular = 0, LightColor = new Color("fff1dc") });
        var sky = Shaders.Material("sky");
        var result = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = sky, RadianceSize = Sky.RadianceSizeEnum.Size128, ProcessMode = Sky.ProcessModeEnum.Quality },
            // Three parts of the light in the shade come from the sky, one from the stands and the pitch around. Only that one has an energy of its own.
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightSkyContribution = .75f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            TonemapAgxContrast = 1.4f,
            SsaoEnabled = true,
            SsaoRadius = .7f,
            SsaoIntensity = 1.8f,
            SsaoPower = 1.4f,
            GlowEnabled = true,
            GlowIntensity = .35f,
            GlowBloom = .02f,
            GlowHdrThreshold = 1.4f,
            FogEnabled = true,
            FogSkyAffect = 0
        };
        root.AddChild(new WorldEnvironment { Environment = result });
        return (sun, floods, house, sky, result);
    }

    private void Build(string name)
    {
        var model = GD.Load<PackedScene>($"res://models/{name}.glb").Instantiate<Node3D>();
        root.AddChild(model);
        foreach (MeshInstance3D mesh in model.FindChildren("*", "MeshInstance3D", true, false))
            for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
                mesh.SetSurfaceOverrideMaterial(i, Surface(mesh.Mesh.SurfaceGetMaterial(i).ResourceName));
        if (name == "Stadium")
            foreach (MeshInstance3D mesh in model.FindChildren("*", "MeshInstance3D", true, false)) mesh.Layers = Bowl;
        if (name == "Pitch")
            foreach (MeshInstance3D mesh in model.FindChildren("*", "MeshInstance3D", true, false)) mesh.Layers |= Ground;
    }

    private Material Surface(string name) => name switch
    {
        "Turf" => Turf(),
        "Net" => net,
        "Boards" => boards,
        "Ribbon" => ribbon,
        "Flag" => Shaders.Material("flag"),
        "Glass" => Shaders.Material("glass"),
        "Screen" => new StandardMaterial3D { AlbedoColor = Colors.Black, EmissionEnabled = true, EmissionTexture = screen.GetTexture(), EmissionEnergyMultiplier = 1.3f, Roughness = .4f },
        "Lamp" => lamps,
        "Post" => new StandardMaterial3D { AlbedoColor = new Color("f3f5f6"), Roughness = .28f, ClearcoatEnabled = true },
        "Pole" => new StandardMaterial3D { AlbedoColor = new Color("f0c21b"), Roughness = .5f },
        "Skylight" => new StandardMaterial3D { AlbedoColor = new Color(.80f, .88f, .93f, .42f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = .3f, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
        "Shelter" => new StandardMaterial3D { AlbedoColor = new Color(.62f, .74f, .80f, .28f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = .08f, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
        // What can be seen of the lit concourse through a stair mouth or a door.
        "Mouth" => new StandardMaterial3D { AlbedoColor = new Color("2b2723"), Roughness = .9f, EmissionEnabled = true, Emission = new Color("ffdcae"), EmissionEnergyMultiplier = .22f },
        "Dark" => new StandardMaterial3D { AlbedoColor = new Color("0c0e11"), Roughness = .8f },
        "Bench" => new StandardMaterial3D { AlbedoColor = new Color("16191f"), Roughness = .42f },
        "Concrete" => Structure("a7a59f", .92f, .55f),
        "Stair" => Structure("c4bfa9", .9f, .4f),
        "Wall" => Structure("b9bcc0", .8f, .35f),
        "Cladding" => Structure("59616c", .55f, .25f),
        "Roof" => Structure("d3d7dc", .6f, .18f),
        "Track" => Structure("6e7378", .95f, .5f),
        "Truss" => Structure("dfe3e7", .45f, .08f),
        "Steel" => Structure("8f969e", .4f, .08f, .6f),
        _ => throw new InvalidOperationException("No surface for " + name)
    };

    private static ShaderMaterial Structure(string color, float roughness, float grime, float metallic = 0)
    {
        var m = Shaders.Material("structure");
        m.SetShaderParameter("tint", new Color(color));
        m.SetShaderParameter("roughness", roughness);
        m.SetShaderParameter("grime", grime);
        m.SetShaderParameter("metallic", metallic);
        m.SetShaderParameter("detail", Shaders.Picture("concrete.jpg"));
        return m;
    }

    private static ShaderMaterial Turf()
    {
        var m = Shaders.Material("turf");
        m.SetShaderParameter("blades", Shaders.Picture("grass.jpg"));
        m.SetShaderParameter("bumps", Shaders.Picture("grass_normal.jpg"));
        m.SetShaderParameter("noise", Shaders.Picture("concrete.jpg"));
        return m;
    }

    private static ShaderMaterial Led(Texture2D adverts, float height, float span, float hold)
    {
        var m = Shaders.Material("boards");
        m.SetShaderParameter("adverts", adverts);
        m.SetShaderParameter("height", height);
        m.SetShaderParameter("span", span);
        m.SetShaderParameter("hold", hold);
        return m;
    }

    private SubViewport Page(int width, int height)
    {
        var page = new SubViewport { Size = new(width, height), Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        root.AddChild(page);
        return page;
    }

    // Eight invented sponsors, one strip each.
    private ViewportTexture Adverts()
    {
        const int width = 2048, strip = 128;
        (string Text, string Back, string Ink)[] sponsors =
        [
            ("NORTHGATE BANK", "0b2a5b", "ffffff"), ("VOLTRA ENERGY", "f4c20d", "14171d"), ("MERIDIAN AIR", "b3122a", "ffffff"), ("KICK OFF", "0c1016", "d6ff4a"),
            ("ARDEN TYRES", "e8e9ea", "15181d"), ("LUMEN MOBILE", "0f7a5f", "ffffff"), ("CASTELL COFFEE", "3b2115", "f2dcc0"), ("POLAR SPRING", "0a6fb5", "ffffff")
        ];
        var page = Page(width, strip * sponsors.Length);
        var font = GD.Load<Font>("res://fonts/Print.ttf");
        for (int i = 0; i < sponsors.Length; i++)
        {
            var (text, back, ink) = sponsors[i];
            page.AddChild(new ColorRect { Color = new Color(back), Position = new(0, i * strip), Size = new(width, strip) });
            for (int k = 0; k < 2; k++)
            {
                page.AddChild(new ColorRect { Color = new Color(ink), Position = new(k * width / 2 + 34, i * strip + 40), Size = new(48, 48), Rotation = i % 3 * .26f });
                Print(page, text, font, 104, new(k * width / 2 + 110, i * strip), new(width / 2 - 130, strip), new Color(ink));
            }
        }
        return page.GetTexture();
    }

    private (SubViewport, Label) Screen()
    {
        var page = Page(832, 396);
        page.AddChild(new ColorRect { Color = new Color("0a1424"), Size = new(832, 396) });
        page.AddChild(new ColorRect { Color = new Color("d6ff4a"), Size = new(832, 12) });
        var label = Print(page, "", GD.Load<Font>("res://fonts/Print.ttf"), 132, Vector2.Zero, new(832, 396), Colors.White, true);
        return (page, label);
    }

    private static Label Print(Node page, string text, Font font, int size, Vector2 at, Vector2 box, Color ink, bool centre = false)
    {
        var label = new Label { Text = text, Position = at, Size = box, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = centre ? HorizontalAlignment.Center : HorizontalAlignment.Left };
        label.AddThemeFontOverride("font", font);
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", ink);
        page.AddChild(label);
        return label;
    }

    // One seat and one spectator card per place, in sectors around the bowl so that those behind the camera are skipped.
    private void Seat()
    {
        const string path = "res://models/Seats.bin";
        const int sectors = 14, stride = 16;
        using var file = FileAccess.Open(path, FileAccess.ModeFlags.Read) ?? throw new InvalidOperationException(path);
        if (file.GetBuffer(4).GetStringFromAscii() != "SEAT") throw new InvalidOperationException("Not a seat list: " + path);
        int count = (int)file.Get32();
        var raw = file.GetBuffer(count * 10L);
        var places = new List<float>[sectors];
        for (int s = 0; s < sectors; s++) places[s] = new List<float>(count / sectors * stride * 2);
        var rng = new Random(116);
        for (int i = 0; i < count; i++)
        {
            float Metres(int k) => BitConverter.ToInt16(raw, i * 10 + k * 2) / 100f;
            float x = Metres(0), y = Metres(1), z = Metres(2), turn = Metres(3) / 100 * Mathf.Tau, sky = raw[i * 10 + 8] / 255f;
            int row = raw[i * 10 + 9];
            float cos = Mathf.Cos(turn), sin = Mathf.Sin(turn), angle = Mathf.Atan2(z, x) / Mathf.Tau + .5f;
            // The away supporters have the corner beside their bench, across from the camera.
            bool visitors = angle is > .30f and < .385f;
            places[Math.Min((int)(angle * sectors), sectors - 1)].AddRange([cos, 0, sin, x, 0, 1, 0, y, -sin, 0, cos, z,
                rng.NextSingle(), sky, visitors ? 1 : 0, rng.NextSingle()]);
        }
        var chair = Chair();
        var card = new QuadMesh { Size = new(1.05f, 2.1f), CenterOffset = new(0, 1.05f, 0) };
        var seat = Shaders.Material("seat");
        foreach (var sector in places)
        {
            var buffer = sector.ToArray();
            Spread(chair, seat, buffer);
            // Cards turn to the camera, so their box is a little wider than their places.
            Spread(card, crowd, buffer).ExtraCullMargin = 1;
        }
    }

    private MultiMeshInstance3D Spread(Mesh mesh, Material material, float[] buffer)
    {
        var many = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, Mesh = mesh, InstanceCount = buffer.Length / 16 };
        many.Buffer = buffer;
        var result = new MultiMeshInstance3D { Multimesh = many, MaterialOverride = material, Layers = Bowl, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        root.AddChild(result);
        return result;
    }

    // A tip-up seat: a pan and a back, facing +z.
    private static ArrayMesh Chair()
    {
        Vector3[] outline = [new(-.22f, .46f, .24f), new(-.22f, .43f, -.12f), new(-.22f, .50f, -.18f), new(-.22f, .84f, -.25f)];
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i + 1 < outline.Length; i++)
        {
            Vector3 a = outline[i], b = outline[i + 1], c = b * new Vector3(-1, 1, 1), d = a * new Vector3(-1, 1, 1);
            foreach (var corner in new[] { a, b, c, a, c, d })
            {
                tool.SetNormal((c - a).Cross(b - a).Normalized());
                tool.AddVertex(corner);
            }
        }
        return tool.Commit();
    }
}
