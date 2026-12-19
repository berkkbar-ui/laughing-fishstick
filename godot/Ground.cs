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
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("020716"),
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

    // Instance the stands in one draw batch, with aisles between seating sections.
    private void FillStands()
    {
        var rng = new Random(116);
        var crowd = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseColors = true,
            Mesh = new CapsuleMesh
            {
                Radius = .218f, Height = .82f, RadialSegments = 5, Rings = 1,
                Material = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = 1 }
            },
            InstanceCount = 18 * 2 * (190 + 130)
        };
        Color[] palette = [new("d0d9db"), new("29394d"), new("2473a1"), new("b84037"),
            new("203358"), new("224969"), new("d5934d"), new("344255")];
        int n = 0;
        for (int bank = 0; bank < 4; bank++)
        {
            int seats = bank < 2 ? 190 : 130;
            int side = bank % 2 == 0 ? 1 : -1;
            for (int row = 0; row < 18; row++)
            for (int i = 0; i < seats; i++)
            {
                if (i % 25 < 2 || rng.NextDouble() < .09) continue;
                float offset = (i - seats * .5f) * .6f;
                float height = row * .795f + (row >= 9 ? 2.2f : 0) + .7f + rng.NextSingle() * .2f;
                var pos = bank < 2 ? new Vector3(offset, height, side * (40 + row))
                    : new Vector3(side * (59 + row), height, offset);
                crowd.SetInstanceTransform(n, new Transform3D(Basis.Identity, pos));
                crowd.SetInstanceColor(n++, palette[rng.Next(palette.Length)]);
            }
        }
        crowd.VisibleInstanceCount = n;
        AddChild(new MultiMeshInstance3D
            { Multimesh = crowd, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }
}
