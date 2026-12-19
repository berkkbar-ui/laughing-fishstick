using System.Text.Json;

namespace FootballSim.Tests;
public class AssetContract
{
    [Theory]
    [InlineData("Pitch", 118)]
    [InlineData("Goals", 108.616)]
    [InlineData("Stadium", 153)]
    [InlineData("Ball", .22)]
    [InlineData("Player", .682)]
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
        if (name != "Player")
            return;
        var joints = model.GetProperty("skins")[0].GetProperty("joints").EnumerateArray().Select(j => model.GetProperty("nodes")[j.GetInt32()].GetProperty("name").GetString()).ToArray();
        foreach (string bone in new[]
        {
            "Spine",
            "ThighL",
            "ThighR",
            "ShinL",
            "ShinR",
            "ArmL",
            "ArmR",
            "ForearmL",
            "ForearmR"
        }

        )
            Assert.Contains(bone, joints);
        Assert.All(primitives.EnumerateArray(), p =>
        {
            var data = p.GetProperty("attributes");
            Assert.True(data.TryGetProperty("JOINTS_0", out _) && data.TryGetProperty("WEIGHTS_0", out _));
        });
    }
}
