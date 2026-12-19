using Godot;
using System;
using System.Collections.Generic;

// Open training ground: wide lawn, low benches, waving corner flags and a distant tree line.
// Nothing taller than a bench stands inside the camera's reach.
public partial class KickOff
{
    private readonly List<Node3D> flags = new();

    private static StandardMaterial3D Paint(string color, float roughness = .85f) =>
        new() { AlbedoColor = new Color(color), Roughness = roughness };

    private MeshInstance3D Box(Vector3 center, Vector3 size, Material material)
    {
        var box = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = material, Position = center };
        AddChild(box);
        return box;
    }

    private void BuildVenue()
    {
        // Runoff lawn: a flat plane just under the pitch so there is never a void behind the lines.
        AddChild(new MeshInstance3D
        {
            Mesh = new PlaneMesh { Size = new(900, 900) },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("2c5420"), Roughness = 1 },
            Position = new(0, -.03f, 0), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        // Low technical-area benches on the far touchline (behind the pitch from the broadcast camera).
        foreach (int s in new[] { -1, 1 })
        {
            float x = s * 14;
            Box(new(x, .42f, -41.2f), new(7.2f, .1f, .55f), Paint("2d3646"));
            Box(new(x, .8f, -41.55f), new(7.2f, .8f, .08f), Paint(s < 0 ? "2c5fd0" : "d03a2c"));
        }
        // Corner flags wave gently; the GLB cloth is hidden in SetSurfaceColors.
        var cloth = new QuadMesh { Size = new(.44f, .28f) };
        var flagMaterial = new StandardMaterial3D { AlbedoColor = new Color("ffcb29"), CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        foreach (int sx in new[] { -1, 1 })
        foreach (int sz in new[] { -1, 1 })
        {
            var pivot = new Node3D { Position = new(sx * 52.5f, 1.4f, sz * 34f) };
            var mesh = new MeshInstance3D { Mesh = cloth, MaterialOverride = flagMaterial, Position = new(.22f * sx, 0, 0) };
            pivot.AddChild(mesh);
            AddChild(pivot);
            flags.Add(pivot);
        }
        BuildTreeLine();
    }

    // Two MultiMeshes (trunks, crowns) on an ellipse well outside anything the camera frames.
    private void BuildTreeLine()
    {
        var rng = new Random(7);
        var trunks = new List<Transform3D>(); var trunkCol = new List<Color>();
        var crowns = new List<Transform3D>(); var crownCol = new List<Color>();
        for (int i = 0; i < 140; i++)
        {
            float a = i / 140f * Mathf.Tau + (float)rng.NextDouble() * .04f;
            float rx = 118 + (float)rng.NextDouble() * 30, rz = 92 + (float)rng.NextDouble() * 26;
            var pos = new Vector3(Mathf.Cos(a) * rx, 0, Mathf.Sin(a) * rz);
            float h = 9 + (float)rng.NextDouble() * 7, w = 4.5f + (float)rng.NextDouble() * 3;
            trunks.Add(new Transform3D(Basis.FromScale(new(.7f, h * .45f, .7f)), pos + Vector3.Up * h * .22f));
            trunkCol.Add(new Color("5b4630"));
            crowns.Add(new Transform3D(Basis.FromScale(new(w, h * .6f, w)), pos + Vector3.Up * h * .68f));
            crownCol.Add(new Color(rng.Next(2) == 0 ? "3c6b34" : "4a7a3a"));
        }
        AddInstances(new CylinderMesh { TopRadius = .5f, BottomRadius = .5f, Height = 1, RadialSegments = 6 }, trunks, trunkCol);
        AddInstances(new SphereMesh { Radius = .5f, Height = 1, RadialSegments = 8, Rings = 5 }, crowns, crownCol);
    }

    private void AddInstances(Mesh mesh, List<Transform3D> transforms, List<Color> colors)
    {
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = transforms.Count };
        for (int i = 0; i < transforms.Count; i++)
        {
            multi.SetInstanceTransform(i, transforms[i]);
            multi.SetInstanceColor(i, colors[i]);
        }
        AddChild(new MultiMeshInstance3D
        {
            Multimesh = multi, MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = .9f },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    private void WaveFlags(float time)
    {
        for (int i = 0; i < flags.Count; i++)
            flags[i].Rotation = new(0, Mathf.Sin(time * 2.4f + i * 1.7f) * .35f + Mathf.Sin(time * 5.1f + i) * .08f, 0);
    }
}
