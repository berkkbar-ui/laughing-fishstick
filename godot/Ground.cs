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
                "Lamp" => new StandardMaterial3D { EmissionEnabled = true, Emission = new Color("c5eaff"), EmissionEnergyMultiplier = 7 },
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

    private void Night()
    {
        grass = ShaderSurface("grass");
        net = ShaderSurface("net");
        boards = ShaderSurface("boards");
        AddChild(new WorldEnvironment { Environment = new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Sky, Sky = new Sky { SkyMaterial = new ProceduralSkyMaterial
            {
                SkyTopColor = new Color("0a1438"), SkyHorizonColor = new Color("7a4f83"),
                GroundHorizonColor = new Color("55406e"), GroundBottomColor = new Color("060a1c"), SkyCurve = .22f
            }},
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new Color("a1bce7"), AmbientLightEnergy = .45f,
            TonemapMode = Godot.Environment.ToneMapper.Aces, TonemapWhite = 5,
            GlowEnabled = true, GlowIntensity = .43f, GlowBloom = .09f, GlowHdrThreshold = .91f
        }});
        foreach (int side in new[]{-1,1})
        {
            AddChild(new DirectionalLight3D
            {
                RotationDegrees = new(-53, side < 0 ? -34 : 146, 0), ShadowEnabled = true,
                DirectionalShadowMaxDistance = 95, ShadowBlur = 1.8f, ShadowOpacity = .57f,
                LightColor = new Color(side < 0 ? "fff4de" : "d0e7ff"), LightEnergy = side < 0 ? .86f : .56f
            });
            foreach (int z in new[]{-37,37})
            {
                var light = new SpotLight3D { Position = new Vector3(56*side,26,z),
                    SpotRange = 87, SpotAngle = 48, LightEnergy = .64f, LightColor = new Color("d9edff") };
                AddChild(light);
                light.LookAt(new Vector3(29*side,0,0));
            }
        }
    }
}
