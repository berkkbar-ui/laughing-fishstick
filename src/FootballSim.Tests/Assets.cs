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
        var root = FixtureRoot();
        using var file = File.OpenRead(Path.Combine(root.FullName, "models", name + ".glb"));
        using var reader = new BinaryReader(file);
        Assert.Equal(0x46546C67u, reader.ReadUInt32());
        Assert.Equal(2u, reader.ReadUInt32());
        Assert.Equal(file.Length, (long)reader.ReadUInt32());
        int count = reader.ReadInt32();
        Assert.Equal(0x4E4F534Au, reader.ReadUInt32());
        using var json = JsonDocument.Parse(reader.ReadBytes(count));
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

    [Theory]
    [InlineData("Footballer")]
    [InlineData("Footballer1")]
    [InlineData("Footballer2")]
    [InlineData("Footballer3")]
    [InlineData("Footballer4")]
    [InlineData("Footballer5")]
    [InlineData("Footballer6")]
    [InlineData("Footballer7")]
    [InlineData("Footballer8")]
    [InlineData("Footballer9")]
    [InlineData("Footballer10")]
    [InlineData("Footballer11")]
    public void FootballerIsSkinnedMeterRig(string name)
    {
        var root = FixtureRoot();
        using var file = File.OpenRead(Path.Combine(root.FullName, "models", name + ".glb"));
        using var reader = new BinaryReader(file);
        Assert.Equal(0x46546C67u, reader.ReadUInt32());
        Assert.Equal(2u, reader.ReadUInt32());
        Assert.Equal(file.Length, (long)reader.ReadUInt32());
        int count = reader.ReadInt32();
        Assert.Equal(0x4E4F534Au, reader.ReadUInt32());
        using var json = JsonDocument.Parse(reader.ReadBytes(count));
        var model = json.RootElement;
        Assert.Equal(1, model.GetProperty("skins").GetArrayLength());
        Assert.Equal(51, model.GetProperty("skins")[0].GetProperty("joints").GetArrayLength());
        var accessors = model.GetProperty("accessors");
        var primitives = model.GetProperty("meshes")[0].GetProperty("primitives");
        Assert.True(primitives.GetArrayLength() >= 8);
        double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
        foreach (var primitive in primitives.EnumerateArray())
        {
            var attributes = primitive.GetProperty("attributes");
            Assert.True(attributes.TryGetProperty("JOINTS_0", out _));
            Assert.True(attributes.TryGetProperty("WEIGHTS_0", out _));
            var position = accessors[attributes.GetProperty("POSITION").GetInt32()];
            minY = Math.Min(minY, position.GetProperty("min")[1].GetDouble());
            maxY = Math.Max(maxY, position.GetProperty("max")[1].GetDouble());
        }
        Assert.InRange(minY, -.02, .04);
        Assert.InRange(maxY, 1.70, 1.95);
        var materials = model.GetProperty("materials").EnumerateArray().Select(m => m.GetProperty("name").GetString()).ToArray();
        Assert.Contains("Shirt", materials);
        Assert.Contains("Skin", materials);
        Assert.Contains("Boots", materials);
        if (name == "Footballer4") Assert.Contains("Glove", materials);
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
