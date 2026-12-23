using Godot;
using System;
using System.Collections.Generic;

// The ground: lighting, turf, stands, crowd, advertising and video screens. tools/blender/venue.py builds the models and
// the seat list, crowd.py and grass.py the pictures. Everything here is set up once; per frame only shader values change.
internal sealed class Stadium
{
    private readonly Node3D root;
    private readonly ShaderMaterial net, crowd, boards, ribbon;
    private readonly Godot.Environment environment;
    private readonly DirectionalLight3D sun;
    private readonly Label score;
    private readonly SubViewport screen;
    private float mood;

    public Stadium(Node3D root)
    {
        this.root = root;
        net = Shaders.Material("net");
        crowd = Shaders.Material("crowd");
        crowd.SetShaderParameter("people", Shaders.Picture("crowd.png"));
        crowd.SetShaderParameter("masks", Shaders.Picture("crowd_masks.png"));
        var adverts = Adverts();
        boards = Led(adverts, .92f, 16, 9);
        ribbon = Led(adverts, 1, 22, 0);
        (screen, score) = Screen();
        (sun, environment) = Light();
        foreach (string name in new[] { "Pitch", "Goals", "Stadium" }) Build(name);
        Seat();
    }

    // 0 low to 2 high.
    public int Detail
    {
        set
        {
            environment.SsaoEnabled = value > 0;
            environment.GlowEnabled = value > 0;
            sun.DirectionalShadowMaxDistance = value == 0 ? 110 : 170;
        }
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

    // excitement: 0 quiet, 1 a goal. impact and age: where and how long ago the ball met the net.
    public void Update(float dt, float excitement, Vector3 impact, float age)
    {
        // Supporters rise faster than they settle.
        mood = Mathf.Lerp(mood, excitement, 1 - Mathf.Exp(-dt * (excitement > mood ? 5 : .7f)));
        crowd.SetShaderParameter("mood", mood);
        net.SetShaderParameter("impact", impact);
        net.SetShaderParameter("age", age);
    }

    // Late afternoon sun over the main stand: its roof shades the near side of the pitch.
    private (DirectionalLight3D, Godot.Environment) Light()
    {
        var sun = new DirectionalLight3D
        {
            RotationDegrees = new(-58, -34, 0),
            LightColor = new Color("fff4e4"),
            LightEnergy = 2.05f,
            LightAngularDistance = .5f,
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
            DirectionalShadowMaxDistance = 170,
            DirectionalShadowSplit1 = .16f,
            DirectionalShadowSplit2 = .30f,
            DirectionalShadowSplit3 = .52f,
            DirectionalShadowBlendSplits = true,
            ShadowBias = .03f,
            ShadowNormalBias = 1.1f,
            ShadowBlur = .8f
        };
        root.AddChild(sun);
        var result = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky,
            Sky = new Sky { SkyMaterial = Shaders.Material("sky"), RadianceSize = Sky.RadianceSizeEnum.Size128, ProcessMode = Sky.ProcessModeEnum.Quality },
            AmbientLightSource = Godot.Environment.AmbientSource.Sky,
            AmbientLightEnergy = 1,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
            TonemapMode = Godot.Environment.ToneMapper.Agx,
            TonemapExposure = 1.05f,
            SsaoEnabled = true,
            SsaoRadius = .7f,
            SsaoIntensity = 1.8f,
            SsaoPower = 1.4f,
            GlowEnabled = true,
            GlowIntensity = .35f,
            GlowBloom = .02f,
            GlowHdrThreshold = 1.4f,
            FogEnabled = true,
            FogLightColor = new Color("c3d2e4"),
            FogDensity = .0009f,
            FogSkyAffect = 0,
            AdjustmentEnabled = true,
            AdjustmentContrast = 1.1f,
            AdjustmentSaturation = 1.06f
        };
        root.AddChild(new WorldEnvironment { Environment = result });
        return (sun, result);
    }

    private void Build(string name)
    {
        var model = GD.Load<PackedScene>($"res://models/{name}.glb").Instantiate<Node3D>();
        root.AddChild(model);
        foreach (MeshInstance3D mesh in model.FindChildren("*", "MeshInstance3D", true, false))
            for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
                mesh.SetSurfaceOverrideMaterial(i, Surface(mesh.Mesh.SurfaceGetMaterial(i).ResourceName));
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
        "Lamp" => new StandardMaterial3D { AlbedoColor = new Color("f4f7ff"), EmissionEnabled = true, Emission = new Color("eaf1ff"), EmissionEnergyMultiplier = 2.2f, Roughness = .3f },
        "Post" => new StandardMaterial3D { AlbedoColor = new Color("f3f5f6"), Roughness = .28f, ClearcoatEnabled = true },
        "Pole" => new StandardMaterial3D { AlbedoColor = new Color("f0c21b"), Roughness = .5f },
        "Skylight" => new StandardMaterial3D { AlbedoColor = new Color(.80f, .88f, .93f, .42f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = .3f, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
        "Shelter" => new StandardMaterial3D { AlbedoColor = new Color(.62f, .74f, .80f, .28f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, Roughness = .08f, CullMode = BaseMaterial3D.CullModeEnum.Disabled },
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
        var font = GD.Load<Font>("res://fonts/BarlowCondensed-Bold.ttf");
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
        var label = Print(page, "", GD.Load<Font>("res://fonts/BarlowCondensed-Bold.ttf"), 132, Vector2.Zero, new(832, 396), Colors.White, true);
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
            // The away supporters fill one corner of the upper tier.
            bool visitors = row >= 32 && angle is > .60f and < .70f;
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
        var result = new MultiMeshInstance3D { Multimesh = many, MaterialOverride = material, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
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
