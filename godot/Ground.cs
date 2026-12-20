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

    // Late-afternoon match light: low warm sun, blue sky. Floodlight lamps stay as dark fixtures.
    private void Day()
    {
        grass = ShaderSurface("grass");
        net = ShaderSurface("net");
        boards = ShaderSurface("boards");
        AddChild(new WorldEnvironment { Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial
            {
                SkyTopColor = new Color("4f86c6"), SkyHorizonColor = new Color("a9c6e2"),
                GroundHorizonColor = new Color("b9cbb0"), GroundBottomColor = new Color("6f8f5d"), SkyCurve = .3f,
                SunAngleMax = 25
            }},
            AmbientLightSource = Godot.Environment.AmbientSource.Sky, AmbientLightEnergy = .6f,
            TonemapMode = Godot.Environment.ToneMapper.Filmic, TonemapWhite = 6,
            FogEnabled = false, FogLightColor = new Color("cfe0ee"), FogDensity = .0007f, FogAerialPerspective = .25f
        }});
        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new(900, 900) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("56606c"), Roughness = 1 },
            Position = new(0, -.05f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new(-44, -32, 0), ShadowEnabled = true, DirectionalShadowMaxDistance = 110,
            ShadowBlur = 1.6f, ShadowOpacity = .5f, LightColor = new Color("fff3dc"), LightEnergy = .95f
        });
    }
}
