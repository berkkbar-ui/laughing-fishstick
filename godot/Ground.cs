using System;
using Godot;

public partial class KickOff
{
    private static void SetSurfaceColors(MeshInstance3D mesh)
    {
        for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
        {
            var color = mesh.Mesh.SurfaceGetMaterial(i).ResourceName switch
            {
                "Turf" => "247138", "Stripe" => "2e7f40", "Seats" => "1b3448", _ => null
            };
            if (color != null)
                mesh.SetSurfaceOverrideMaterial(i, new StandardMaterial3D
                    { AlbedoColor = new Color(color), Roughness = 1, MetallicSpecular = .05f });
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
                Radius = .23f, Height = .93f, RadialSegments = 5, Rings = 1,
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
                float height = row * .795f + .7f + rng.NextSingle() * .2f;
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
