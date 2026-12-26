using System.Text.Json;

namespace FootballSim.Tests;

// What the game expects of the exported models: true size, one skeleton and the materials it dresses.
public class Assets
{
    [Theory]
    [InlineData("Pitch", 118)]
    [InlineData("Goals", 109.15)] // net stanchions at 54.55 m either way
    [InlineData("Stadium", 193.6)]
    [InlineData("Ball", .22)]
    public void ExportIsMeterScale(string name, double width)
    {
        using var json = Model(name, out _);
        var model = json.RootElement;
        var primitives = model.GetProperty("meshes")[0].GetProperty("primitives");
        var accessors = model.GetProperty("accessors");
        var bounds = primitives.EnumerateArray().Select(p => accessors[p.GetProperty("attributes").GetProperty("POSITION").GetInt32()]).ToArray();
        double span = bounds.Max(p => p.GetProperty("max")[0].GetDouble()) - bounds.Min(p => p.GetProperty("min")[0].GetDouble());
        Assert.InRange(span, width - .002, width + .002);
    }

    // A lost marker in a recording once flipped the passing foot over at the moment of the strike.
    [Fact]
    public void ClipsStayWithinWhatAJointCanDo()
    {
        using var reader = new BinaryReader(File.OpenRead(Path.Combine(FixtureRoot().FullName, "motion", "Motions.bin")));
        Assert.Equal("FKM1", new string(reader.ReadChars(4)));
        int count = reader.ReadInt32(), bones = reader.ReadInt32();
        reader.ReadBytes(8);
        var faults = new List<string>();
        for (int c = 0; c < count; c++)
        {
            string name = new(reader.ReadChars(reader.ReadByte()));
            int frames = reader.ReadInt32();
            float rate = reader.ReadSingle();
            reader.ReadBytes(13 + 12 * frames);
            var q = new System.Numerics.Quaternion[frames * bones];
            for (int i = 0; i < q.Length; i++)
                q[i] = System.Numerics.Quaternion.Normalize(new(reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16(), reader.ReadInt16()));
            for (int f = 0; f < frames; f++)
            {
                // Toes point along -z at rest. An ankle bends about 60 degrees up when loaded and 75 down.
                foreach (int foot in new[] { 12, 20 })
                {
                    var toes = System.Numerics.Vector3.Transform(-System.Numerics.Vector3.UnitZ, q[f * bones + foot]);
                    double up = Math.Asin(Math.Clamp(toes.Y, -1, 1)) * 180 / Math.PI;
                    if (up is > 60 or < -75 || toes.Z > 0) faults.Add($"{name} frame {f}: ankle {foot} at {up:F0} degrees");
                }
                // The fastest joint in football, the kicking knee, turns at about 2,200 degrees a second.
                for (int b = 0; b < bones && f > 0; b++)
                {
                    double turn = 2 * Math.Acos(Math.Min(1, Math.Abs(System.Numerics.Quaternion.Dot(q[f * bones + b], q[(f - 1) * bones + b])))) * 180 / Math.PI * rate;
                    if (turn > 3000) faults.Add($"{name} frame {f}: bone {b} turns at {turn:F0} degrees a second");
                }
            }
        }
        Assert.Equal(reader.BaseStream.Length, reader.BaseStream.Position);
        Assert.True(faults.Count == 0, string.Join('\n', faults));
    }

    // Ten bodies share the motion clips and twenty-eight heads. Whichever two meet make a man of a footballer's size.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4, "Glove")]
    [InlineData(5)]
    [InlineData(6)]
    [InlineData(7)]
    [InlineData(8)]
    [InlineData(9, "Glove")]
    public void EveryHeadMakesAFootballerOfABody(int number, string hands = "Hand")
    {
        var body = Man($"Body{number}");
        Assert.Equal(51, body.Joints.Length);
        Assert.InRange(body.Low, -.02, .04);
        foreach (string piece in new[] { "Skin", "Shirt", "Shorts", "Socks", "Boots", hands }) Assert.Contains(piece, body.Pieces);
        for (int i = 0; i < 28; i++)
        {
            var head = Man($"Head{i}");
            Assert.Equal(["Chest", "Neck", "Head"], head.Joints);
            Assert.Contains("Head", head.Pieces);
            Assert.Contains("Eye", head.Pieces);
            Assert.Equal(["Blink", "Strain", "Joy", "Grief"], head.Shapes);
            Assert.True(body.Pieces.Length + head.Pieces.Length >= 8);
            // The head moves as far as the two necks are apart, and its own neck reaches down into the collar.
            double move = body.Neck - head.Neck;
            Assert.InRange(head.High + move, 1.70, 1.95);
            Assert.True(head.Low + move < body.High - .02, $"Head{i} ends above the collar of Body{number}");
        }
    }

    private sealed record Parts(string[] Joints, string[] Pieces, string[] Shapes, double Low, double High, double Neck);

    private static Parts Man(string name)
    {
        using var json = Model(name, out var data);
        var model = json.RootElement;
        Assert.Equal(1, model.GetProperty("skins").GetArrayLength());
        var skin = model.GetProperty("skins")[0];
        string[] joints = [.. skin.GetProperty("joints").EnumerateArray().Select(j => model.GetProperty("nodes")[j.GetInt32()].GetProperty("name").GetString()!)];
        var accessors = model.GetProperty("accessors");
        var mesh = model.GetProperty("meshes")[0];
        double low = double.PositiveInfinity, high = double.NegativeInfinity;
        foreach (var primitive in mesh.GetProperty("primitives").EnumerateArray())
        {
            var attributes = primitive.GetProperty("attributes");
            Assert.True(attributes.TryGetProperty("JOINTS_0", out _));
            Assert.True(attributes.TryGetProperty("WEIGHTS_0", out _));
            var position = accessors[attributes.GetProperty("POSITION").GetInt32()];
            low = Math.Min(low, position.GetProperty("min")[1].GetDouble());
            high = Math.Max(high, position.GetProperty("max")[1].GetDouble());
        }
        // Where the neck bone is at rest, from the matrix that undoes it.
        var undo = accessors[skin.GetProperty("inverseBindMatrices").GetInt32()];
        int at = model.GetProperty("bufferViews")[undo.GetProperty("bufferView").GetInt32()].TryGetProperty("byteOffset", out var offset) ? offset.GetInt32() : 0;
        var matrix = System.Runtime.InteropServices.MemoryMarshal.Read<System.Numerics.Matrix4x4>(data.AsSpan(at + 64 * Array.IndexOf(joints, "Neck")));
        Assert.True(System.Numerics.Matrix4x4.Invert(matrix, out var neck));
        string[] shapes = mesh.TryGetProperty("extras", out var extras) ? [.. extras.GetProperty("targetNames").EnumerateArray().Select(n => n.GetString()!)] : [];
        return new(joints, [.. model.GetProperty("materials").EnumerateArray().Select(m => m.GetProperty("name").GetString()!)], shapes, low, high, neck.Translation.Y);
    }

    // The description and the data of a binary glTF file.
    private static JsonDocument Model(string name, out byte[] data)
    {
        using var file = File.OpenRead(Path.Combine(FixtureRoot().FullName, "models", name + ".glb"));
        using var reader = new BinaryReader(file);
        Assert.Equal(0x46546C67u, reader.ReadUInt32());
        Assert.Equal(2u, reader.ReadUInt32());
        Assert.Equal(file.Length, (long)reader.ReadUInt32());
        int count = reader.ReadInt32();
        Assert.Equal(0x4E4F534Au, reader.ReadUInt32());
        var json = JsonDocument.Parse(reader.ReadBytes(count));
        count = reader.ReadInt32();
        reader.ReadUInt32();
        data = reader.ReadBytes(count);
        return json;
    }

    private static DirectoryInfo FixtureRoot()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "FootballSim.sln")))
            root = root.Parent;
        Assert.NotNull(root);
        return root;
    }
}
