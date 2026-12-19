using Godot;
using System;
using System.Collections.Generic;

// Static venue dressing built in code: seats and crowd as MultiMeshes, corner stands, tunnel,
// technical areas and waving corner flags. The Blender GLBs supply the bowl, roof, boards and goals.
public partial class KickOff
{
    private readonly List<Node3D> flags = new();

    private static StandardMaterial3D Paint(string color, float roughness = .85f) =>
        new() { AlbedoColor = new Color(color), Roughness = roughness };

    private static float RowTop(int row) => .4f + row * .795f + (row >= 9 ? 2.2f : 0);

    private MeshInstance3D Box(Vector3 center, Vector3 size, Material material)
    {
        var box = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, MaterialOverride = material, Position = center };
        AddChild(box);
        return box;
    }

    private void AddInstances(Mesh mesh, List<Transform3D> transforms, List<Color> colors, bool shadow = false)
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
            CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
        });
    }

    // Seats with spectators on the four banks and the four corner stands (aisles every 25 seats).
    private void FillStands()
    {
        var rng = new Random(116);
        var seatXf = new List<Transform3D>(); var seatCol = new List<Color>();
        var bodyXf = new List<Transform3D>(); var bodyCol = new List<Color>();
        var headXf = new List<Transform3D>(); var headCol = new List<Color>();
        Color[] shirts = [new("d0d9db"), new("29394d"), new("2473a1"), new("b84037"), new("203358"), new("224969"), new("d5934d"), new("344255")];
        Color[] skin = [new("f1c9a5"), new("d9a47c"), new("a86f4c"), new("6f4430")];
        void Seat(Vector3 pos, float yaw, int row, int index)
        {
            var basis = new Basis(Vector3.Up, yaw);
            bool lower = row < 9;
            // Diagonal bands of club colours make the seat rows read at distance.
            bool band = (index / 6 + row) % 7 == 0;
            Color color = lower ? (band ? new Color("dfe6f2") : new Color("2c4a82")) : (band ? new Color("f2c230") : new Color("8a2f36"));
            seatXf.Add(new Transform3D(basis, pos + Vector3.Up * .22f));
            seatCol.Add(color);
            if (rng.NextDouble() < .09) return;
            var at = pos + new Vector3(0, .0f, 0);
            bodyXf.Add(new Transform3D(basis, at + Vector3.Up * (.62f + rng.NextSingle() * .05f)));
            bodyCol.Add(shirts[rng.Next(shirts.Length)]);
            headXf.Add(new Transform3D(basis, at + Vector3.Up * 1.08f));
            headCol.Add(skin[rng.Next(skin.Length)]);
        }
        for (int bank = 0; bank < 4; bank++)
        {
            int seats = bank < 2 ? 190 : 130;
            int side = bank % 2 == 0 ? 1 : -1;
            for (int row = 0; row < 18; row++)
            for (int i = 0; i < seats; i++)
            {
                if (i % 25 < 2) continue;
                float offset = (i - seats * .5f) * .6f;
                var pos = bank < 2 ? new Vector3(offset, RowTop(row), side * (40.5f + row))
                    : new Vector3(side * (59.5f + row), RowTop(row), offset);
                // Face the pitch.
                float yaw = bank < 2 ? (side > 0 ? 0 : Mathf.Pi) : (side > 0 ? Mathf.Pi / 2 : -Mathf.Pi / 2);
                Seat(pos, yaw, row, i);
            }
        }
        // Corner stands: nested stepped blocks, seated along the exposed strip of each step.
        var corner = new List<Transform3D>(); var cornerCol = new List<Color>();
        foreach (int sx in new[] { -1, 1 })
        foreach (int sz in new[] { -1, 1 })
            for (int row = 0; row < 18; row++)
            {
                float top = RowTop(row);
                float x0 = 59 + row, z0 = 40 + row, x1 = 76.5f, z1 = 58.5f;
                var size = new Vector3(x1 - x0, top, z1 - z0);
                corner.Add(new Transform3D(Basis.FromScale(size), new Vector3(sx * (x0 + x1) / 2, top / 2, sz * (z0 + z1) / 2)));
                cornerCol.Add(row % 5 == 0 ? new Color("4b5566") : new Color("182135"));
                int index = 0;
                // Strip running along Z (faces the pitch along X) and strip running along X (faces along Z).
                for (float z = z0 + .6f; z < z1 - .3f; z += .6f)
                    Seat(new Vector3(sx * (x0 + .5f), top, sz * z), sx > 0 ? Mathf.Pi / 2 : -Mathf.Pi / 2, row, index++);
                for (float x = x0 + 1.4f; x < x1 - .3f; x += .6f)
                    Seat(new Vector3(sx * x, top, sz * (z0 + .5f)), sz > 0 ? 0 : Mathf.Pi, row, index++);
            }
        AddInstances(new BoxMesh { Size = Vector3.One }, corner, cornerCol);
        // Concrete roof over the corners, matching the bowl canopy.
        foreach (int sx in new[] { -1, 1 })
        foreach (int sz in new[] { -1, 1 })
            Box(new Vector3(sx * 68, 20, sz * 54), new Vector3(17, .54f, 12), Paint("9aa4b2", .6f));

        AddInstances(new BoxMesh { Size = new Vector3(.5f, .42f, .46f) }, seatXf, seatCol);
        AddInstances(new CapsuleMesh { Radius = .2f, Height = .62f, RadialSegments = 6, Rings = 1 }, bodyXf, bodyCol);
        AddInstances(new SphereMesh { Radius = .115f, Height = .23f, RadialSegments = 6, Rings = 3 }, headXf, headCol);
    }

    // Tunnel, technical areas and moving corner flags.
    private void BuildVenue()
    {
        var concrete = Paint("5a6475", .7f);
        var dark = Paint("06080d", 1);
        // Player tunnel in the centre of the far stand.
        Box(new(0, 1.55f, -39.9f), new(7.2f, 3.1f, 1.4f), concrete);
        Box(new(0, 1.2f, -39.15f), new(3.6f, 2.4f, .12f), dark);
        Box(new(0, 3.2f, -39.3f), new(8f, .3f, 2.2f), Paint("d8dde6", .5f));
        for (int s = -1; s <= 1; s += 2)
        {
            Box(new(s * 4.3f, 1.55f, -39.3f), new(.35f, 3.1f, 1.6f), concrete);
            // Technical area: back wall, roof and bench with substitutes' seats.
            float x = s * 13;
            Box(new(x, 1.1f, -39.2f), new(8.4f, 2.2f, .1f), Paint("2a3140"));
            Box(new(x, 2.3f, -38.5f), new(8.6f, .1f, 1.9f), Paint("9fc2d8", .2f));
            Box(new(x, .38f, -38.7f), new(7.4f, .12f, .6f), Paint("202733"));
            Box(new(x, .8f, -39.05f), new(7.4f, .7f, .1f), Paint(s < 0 ? "2c5fd0" : "d03a2c"));
            for (int i = 0; i < 6; i++) Box(new(x + (i - 2.5f) * 1.2f, .55f, -38.7f), new(.55f, .25f, .5f), Paint("0e1118"));
        }
        // Corner flags wave gently; the GLB cloth is hidden in SetSurfaceColors.
        var cloth = new QuadMesh { Size = new(.44f, .28f) };
        var flagMaterial = new StandardMaterial3D { AlbedoColor = new Color("ffcb29"), CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        foreach (int sx in new[] { -1, 1 })
        foreach (int sz in new[] { -1, 1 })
        {
            var pivot = new Node3D { Position = new(sx * 52.5f, 1.4f, sz * 34f) };
            pivot.AddChild(new MeshInstance3D { Mesh = cloth, MaterialOverride = flagMaterial, Position = new(0, 0, 0) });
            AddChild(pivot);
            ((MeshInstance3D)pivot.GetChild(0)).Position = new(.22f * sx, 0, 0);
            flags.Add(pivot);
        }
    }

    private void WaveFlags(float time)
    {
        for (int i = 0; i < flags.Count; i++)
            flags[i].Rotation = new(0, Mathf.Sin(time * 2.4f + i * 1.7f) * .35f + Mathf.Sin(time * 5.1f + i) * .08f, 0);
    }
}
