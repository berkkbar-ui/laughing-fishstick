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
        Assert.Equal(41, model.GetProperty("skins")[0].GetProperty("joints").GetArrayLength());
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
