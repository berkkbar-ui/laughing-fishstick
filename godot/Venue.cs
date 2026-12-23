using Godot;
using System;
using System.Collections.Generic;

// Static venue dressing built in code: empty seats as MultiMeshes, corner stands, tunnel,
// technical areas and waving corner flags. The Blender GLBs supply the bowl, roof, boards and goals.
public partial class KickOff
{
    private readonly List<MultiMeshInstance3D> fans = new();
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

    private MultiMeshInstance3D AddInstances(Mesh mesh, List<Transform3D> transforms, List<Color> colors, bool shadow = false)
    {
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = mesh, InstanceCount = transforms.Count };
        for (int i = 0; i < transforms.Count; i++)
        {
            multi.SetInstanceTransform(i, transforms[i]);
            multi.SetInstanceColor(i, colors[i]);
        }
        var batch = new MultiMeshInstance3D
        {
            Multimesh = multi,
            MaterialOverride = new StandardMaterial3D { VertexColorUseAsAlbedo = true, Roughness = .9f },
            CastShadow = shadow ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off
        };
        AddChild(batch); return batch;
    }

    // Empty seats on the four banks and the four corner stands (aisles every 25 seats).
    private void FillStands()
    {
        var rng = new Random(116);
        var seatXf = new List<Transform3D>(); var seatCol = new List<Color>();
        void Seat(Vector3 pos, float yaw, int row, int index)
        {
            var basis = new Basis(Vector3.Up, yaw);
            bool lower = row < 9;
            // Diagonal bands of club colours make the seat rows read at distance.
            bool band = (index / 6 + row) % 7 == 0;
            Color color = lower ? (band ? new Color("dfe6f2") : new Color("2c4a82")) : (band ? new Color("f2c230") : new Color("8a2f36"));
            seatXf.Add(new Transform3D(basis, pos + Vector3.Up * .22f));
            seatCol.Add(color);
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
        for (int cx = 0; cx < 2; cx++)
            for (int cz = 0; cz < 2; cz++)
            {
                int sx = cx == 0 ? -1 : 1, sz = cz == 0 ? -1 : 1;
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
            }
        AddInstances(new BoxMesh { Size = Vector3.One }, corner, cornerCol);
        // Concrete roof over the corners, matching the bowl canopy.
        for (int cx = 0; cx < 2; cx++)
            for (int cz = 0; cz < 2; cz++)
                Box(new Vector3((cx == 0 ? -1 : 1) * 68, 20, (cz == 0 ? -1 : 1) * 54), new Vector3(17, .54f, 12), Paint("9aa4b2", .6f));

        AddInstances(new BoxMesh { Size = new Vector3(.48f, .08f, .44f) }, seatXf, seatCol);
        var backs = new List<Transform3D>(); var backCol = new List<Color>();
        for (int i = 0; i < seatXf.Count; i++)
        {
            var at = seatXf[i];
            backs.Add(new Transform3D(at.Basis, at.Origin + at.Basis * new Vector3(0, .22f, .2f)));
            backCol.Add(seatCol[i]);
        }
        AddInstances(new BoxMesh { Size = new Vector3(.48f, .46f, .08f) }, backs, backCol);
        Color[] colours = [new("1f4ea8"), new("e8e4d2"), new("b4232a"), new("121a2c"), new("2d3a52"), new("e0b03a"), new("2f7d4a")];
        Color[] skin = [new("8a5234"), new("4a3128"), new("e0b089"), new("c9926c"), new("6b4030")];
        Color[] hair = [new("1a1410"), new("3d2a1c"), new("8a6238"), new("d8c48a")];
        for (int g = 0; g < 4; g++)
        {
            var arms = new List<Transform3D>(); var sleeves = new List<Color>(); var bodies = new List<Transform3D>(); var heads = new List<Transform3D>();
            var hairs = new List<Transform3D>(); var kit = new List<Color>(); var faces = new List<Color>(); var locks = new List<Color>();
            for (int i = g; i < seatXf.Count; i += 4)
            {
                if (rng.Next(9) == 0) continue;
                var at = seatXf[i]; at.Origin += Vector3.Up * (.42f + .16f * rng.NextSingle());
                bodies.Add(new Transform3D(at.Basis.Scaled(new Vector3(1.05f, 1.15f, .82f)), at.Origin));
                kit.Add(colours[rng.Next(colours.Length)]);
                if (i % 7 < 3)
                {
                    float angle = i % 3 == 0 ? 2.48f : .42f;
                    for (int s = 0; s < 2; s++)
                    {
                        int sign = s == 0 ? -1 : 1;
                        arms.Add(new Transform3D(at.Basis * new Basis(Vector3.Back, sign * angle), at.Origin + at.Basis * new Vector3(.24f * sign, angle > 1 ? .38f : .05f, 0)));
                        sleeves.Add(kit[^1]);
                    }
                }
                var headAt = at; headAt.Origin += Vector3.Up * .43f;
                heads.Add(headAt); faces.Add(skin[rng.Next(skin.Length)]);
                var hairAt = headAt; hairAt.Origin += Vector3.Up * .07f;
                hairs.Add(hairAt); locks.Add(hair[rng.Next(hair.Length)]);
            }
            fans.Add(AddInstances(new CapsuleMesh { Radius = .19f, Height = .62f, RadialSegments = 14, Rings = 4 }, bodies, kit));
            fans.Add(AddInstances(new CapsuleMesh { Radius = .055f, Height = .52f, RadialSegments = 10, Rings = 2 }, arms, sleeves));
            fans.Add(AddInstances(new SphereMesh { Radius = .125f, Height = .25f, RadialSegments = 16, Rings = 10 }, heads, faces));
            fans.Add(AddInstances(new SphereMesh { Radius = .128f, Height = .16f, RadialSegments = 12, Rings = 6 }, hairs, locks));
        }
        var steel = Paint("b8bfcc");
        for (int s = 0; s < 2; s++)
        {
            int sign = s == 0 ? -1 : 1;
            Box(new(0, 9.64f, sign * 49.25f), new(116, .12f, .1f), steel);
            for (int i = -9; i <= 9; i++)
            {
                Box(new(i * 6, 9.15f, sign * 49.25f), new(.08f, 1, .08f), steel);
                Box(new(i * 6, 17.7f, sign * 57.8f), new(.18f, 5, .18f), steel);
            }
            for (int i = -4; i <= 4; i++)
            {
                var ad = new Label3D { Text = i % 2 == 0 ? "FIELD   /   SPORT" : "KICK OFF    ✦    CLUB", FontSize = 84, PixelSize = .0078f, OutlineSize = 3, Position = new(i * 12, .68f, sign * 37.65f), Rotation = new(0, sign < 0 ? 0 : Mathf.Pi, 0) };
                AddChild(ad);
            }
        }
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
        for (int cx = 0; cx < 2; cx++)
            for (int cz = 0; cz < 2; cz++)
            {
                int sx = cx == 0 ? -1 : 1, sz = cz == 0 ? -1 : 1;
                var pivot = new Node3D { Position = new(sx * 52.5f, 1.4f, sz * 34f) };
                pivot.AddChild(new MeshInstance3D { Mesh = cloth, MaterialOverride = flagMaterial, Position = new(0, 0, 0) });
                AddChild(pivot);
                ((MeshInstance3D)pivot.GetChild(0)).Position = new(.22f * sx, 0, 0);
                flags.Add(pivot);
            }
    }

    private void WaveFlags(float time)
    {
        float jump = match.State == FootballSim.Phase.Goal || Replaying ? .46f : .045f;
        for (int i = 0; i < fans.Count; i++) fans[i].Position = Vector3.Up * (jump * Mathf.Abs(Mathf.Sin(time * 4 + i / 3 * 1.73f)));
        for (int i = 0; i < flags.Count; i++)
            flags[i].Rotation = new(0, Mathf.Sin(time * 2.4f + i * 1.7f) * .35f + Mathf.Sin(time * 5.1f + i) * .08f, 0);
    }
}
