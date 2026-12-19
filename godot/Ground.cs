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
                "Gold" => new StandardMaterial3D { Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = new Color(1,1,1,0) },
                "Chalk" => new StandardMaterial3D { AlbedoColor = Colors.White, Roughness = .6f },
                _ => null
            };
            if (surface != null) mesh.SetSurfaceOverrideMaterial(i, surface);
        }
    }

    private static ShaderMaterial ShaderSurface(string name) =>
        new() { Shader = GD.Load<Shader>($"res://shaders/{name}.gdshader") };

    private ShaderMaterial grass = null!, net = null!;
    private readonly Vector3[] shadows = new Vector3[23];

    // Daylight training ground: soft sun, blue sky, light haze. Nothing tall near the pitch.
    private void Day()
    {
        grass = ShaderSurface("grass");
        net = ShaderSurface("net");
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
        AddChild(new DirectionalLight3D
        {
            RotationDegrees = new(-52, -28, 0), ShadowEnabled = true, DirectionalShadowMaxDistance = 110,
            ShadowBlur = 1.6f, ShadowOpacity = .5f, LightColor = new Color("fff3dc"), LightEnergy = .95f
        });
    }
}
