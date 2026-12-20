using System.Text.Json;

namespace FootballSim.Tests;
public class AssetContract
{
    [Theory]
    [InlineData("Pitch", 118)]
    [InlineData("Goals", 109.15)] // net stanchions at ±54.55 m (tools/blender/generate_all.py)
    [InlineData("Stadium", 153)]
    [InlineData("Ball", .22)]
    public void ExportIsMeterScale(string name, double width)
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !File.Exists(Path.Combine(root.FullName, "FootballSim.sln")))
            root = root.Parent;
        Assert.NotNull(root);
        using var file = File.OpenRead(Path.Combine(root.FullName, "unity", "Assets", "Models", name + ".glb"));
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
}
