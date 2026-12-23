using System;
using Godot;

public partial class KickOff
{
    private void SetSurfaceColors(MeshInstance3D mesh)
    {
        for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
        {
            var name = mesh.Mesh.SurfaceGetMaterial(i).ResourceName;
            Material? surface = name switch
            {
                "Turf" or "Stripe" => grass,
                "Net" => net,
                "LED" => boards,
                "Seats" => new StandardMaterial3D { AlbedoColor = new Color("1a2740"), Roughness = .62f, Metallic = .04f },
                "Lamp" => new StandardMaterial3D { AlbedoColor = new Color("f4f7ff"), EmissionEnabled = true, Emission = new Color("dce8ff"), EmissionEnergyMultiplier = 4.6f, Roughness = .12f },
                "Post" => new StandardMaterial3D { AlbedoColor = new Color("eef2f6"), Roughness = .18f, Metallic = .22f },
                "Roof" => new StandardMaterial3D { AlbedoColor = new Color("1c2433"), Roughness = .42f, Metallic = .28f },
                "Steel" => new StandardMaterial3D { AlbedoColor = new Color("2a3344"), Roughness = .28f, Metallic = .55f },
                "Gold" => new StandardMaterial3D { Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(1, 1, 1, 0) },
                "Chalk" => new StandardMaterial3D { AlbedoColor = Colors.White, EmissionEnabled = true, Emission = new Color("8aa0aa"), Roughness = .42f },
                "Panel" => new StandardMaterial3D { AlbedoColor = new Color("12151c"), Roughness = .26f, Metallic = .18f },
                _ => null
            };
            if (surface != null) mesh.SetSurfaceOverrideMaterial(i, surface);
        }
    }

    private static ShaderMaterial ShaderSurface(string name) =>
        new() { Shader = GD.Load<Shader>($"res://shaders/{name}.gdshader") };

    private ShaderMaterial grass = null!, net = null!, boards = null!;
    private readonly Vector3[] shadows = new Vector3[23];

    // Evening floodlit match: cool sky fill, warm key, stadium practicals, SSAO and a filmic grade.
    private void Day()
    {
        grass = ShaderSurface("grass");
        net = ShaderSurface("net");
        boards = ShaderSurface("boards");
        AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Sky,
                Sky = new Sky
                {
                    SkyMaterial = new PhysicalSkyMaterial
                    {
                        RayleighCoefficient = 2.8f,
                        RayleighColor = new Color("2a4f8a"),
                        MieCoefficient = .012f,
                        MieColor = new Color("ffd2a0"),
                        Turbidity = 6.4f,
                        SunDiskScale = .7f,
                        GroundColor = new Color("1c2430"),
                        EnergyMultiplier = .72f
                    }
                },
                AmbientLightSource = Godot.Environment.AmbientSource.Sky,
                AmbientLightSkyContribution = .85f,
                AmbientLightEnergy = .78f,
                ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
                TonemapMode = Godot.Environment.ToneMapper.Aces,
                TonemapExposure = .9f,
                TonemapWhite = 6.2f,
                SsaoEnabled = true,
                SsaoRadius = 1.35f,
                SsaoIntensity = 2.8f,
                SsaoPower = 1.55f,
                SsaoDetail = .85f,
                SsilEnabled = true,
                SsilRadius = 2.4f,
                SsilIntensity = 1.15f,
                SsilSharpness = .92f,
                GlowEnabled = true,
                GlowIntensity = .84f,
                GlowBloom = .16f,
                GlowHdrThreshold = .88f,
                GlowNormalized = false,
                AdjustmentEnabled = true,
                AdjustmentContrast = 1.12f,
                AdjustmentSaturation = 1.1f,
                FogEnabled = true,
                FogLightColor = new Color("9bb4d4"),
                FogDensity = .00135f,
                FogAerialPerspective = .62f,
                FogSkyAffect = .4f
            },
            CameraAttributes = new CameraAttributesPractical
            {
                DofBlurFarEnabled = true,
                DofBlurFarDistance = 78,
                DofBlurFarTransition = 42,
                DofBlurAmount = .04f
            }
        });
        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new(900, 900) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("1a222c"), Roughness = 1 },
            Position = new(0, -.05f, 0),
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        AddChild(new DirectionalLight3D { RotationDegrees = new(-18, 150, 0), LightEnergy = .32f, LightSpecular = .12f, LightColor = new Color("9eb6e0") });
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new(-52, -28, 0),
            ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
            DirectionalShadowMaxDistance = 140,
            DirectionalShadowBlendSplits = true,
            LightAngularDistance = 1.35f,
            ShadowBias = .028f,
            ShadowNormalBias = .55f,
            ShadowBlur = 1.2f,
            LightColor = new Color("fff4dc"),
            LightEnergy = 2.35f,
            LightSpecular = .82f
        });
        Vector3[] lamps = [new(-56, 26, 37), new(56, 26, 37), new(-56, 26, -37), new(56, 26, -37)];
        float[] yaws = [40, -40, 140, -140];
        for (int i = 0; i < 4; i++)
        {
            AddChild(new SpotLight3D
            {
                Position = lamps[i],
                RotationDegrees = new(-58, yaws[i], 0),
                SpotRange = 92,
                SpotAngle = 48,
                LightEnergy = 7.2f,
                LightColor = new Color("eef4ff"),
                ShadowEnabled = true,
                ShadowBlur = 1.4f,
                LightSpecular = .55f
            });
        }
    }
}
