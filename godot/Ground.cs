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
                "Seats" => new StandardMaterial3D { AlbedoColor = new Color("182135") },
                "Lamp" => new StandardMaterial3D { AlbedoColor = new Color("d8e2ee") },
                "Gold" => new StandardMaterial3D { Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(1,1,1,0) },
                "Chalk" => new StandardMaterial3D { AlbedoColor = Colors.White, EmissionEnabled = true, Emission = new Color("6c7c85") },
                _ => null
            };
            if (surface != null) mesh.SetSurfaceOverrideMaterial(i, surface);
        }
    }

    private static ShaderMaterial ShaderSurface(string name) =>
        new() { Shader = GD.Load<Shader>($"res://shaders/{name}.gdshader") };

    private ShaderMaterial grass = null!, net = null!, boards = null!;
    private readonly Vector3[] shadows = new Vector3[23];

    // Late-afternoon match light (Forward+): physical sky, soft PCSS-style sun shadows, SSAO, bloom, filmic grade.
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
                Sky = new Sky { SkyMaterial = new PhysicalSkyMaterial
                {
                    RayleighCoefficient = 2.3f, RayleighColor = new Color("4a86d8"), MieCoefficient = .006f,
                    MieColor = new Color("ffe6c2"), Turbidity = 9, SunDiskScale = 1.2f, GroundColor = new Color("5b6672"),
                    EnergyMultiplier = 1.1f
                }},
                AmbientLightSource = Godot.Environment.AmbientSource.Sky, AmbientLightSkyContribution = 1f, AmbientLightEnergy = .96f,
                ReflectedLightSource = Godot.Environment.ReflectionSource.Sky,
                TonemapMode = Godot.Environment.ToneMapper.Aces, TonemapExposure = .81f, TonemapWhite = 6,
                SsaoEnabled = true, SsaoRadius = 1.4f, SsaoIntensity = 2.2f, SsaoPower = 1.6f, SsaoDetail = .6f,
                GlowEnabled = true, GlowIntensity = .5f, GlowBloom = .06f, GlowHdrThreshold = 1.1f, GlowNormalized = false,
                AdjustmentEnabled = true, AdjustmentContrast = 1.07f, AdjustmentSaturation = 1.03f,
                FogEnabled = true, FogLightColor = new Color("cfe0f2"), FogDensity = .0009f, FogAerialPerspective = .5f, FogSkyAffect = .4f
            },
            CameraAttributes = new CameraAttributesPractical
            {
                DofBlurFarEnabled = true, DofBlurFarDistance = 70, DofBlurFarTransition = 45, DofBlurAmount = .05f
            }
        });
        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new(900, 900) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("56606c"), Roughness = 1 },
            Position = new(0, -.05f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        AddChild(new DirectionalLight3D { RotationDegrees=new(-28,138,0),LightEnergy=.48f,LightSpecular=.15f,LightColor=new Color("e2eeff") });
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new(-38, -32, 0), ShadowEnabled = true, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Parallel4Splits,
            DirectionalShadowMaxDistance = 130, DirectionalShadowBlendSplits = true, LightAngularDistance = 1.42f,
            ShadowBias = .04f, ShadowNormalBias = .68f, ShadowBlur = 1.2f,
            LightColor = new Color("fff0d6"), LightEnergy = 1.89f, LightSpecular = .6f
        });
    }
}
