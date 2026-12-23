namespace FootballSim.Tests;

// Seeded matches must be bit-identical on every CPU and runtime. CI runs these once normally and once with
// DOTNET_EnableAVX2=0, which also disables FMA. Update the hashes only for a deliberate gameplay change.
public class Determinism
{
    [Theory]
    [InlineData(7u, 0x8ceeefacdb965986ul)]
    [InlineData(99u, 0x90dd0ef44ef53cd1ul)]
    [InlineData(2024u, 0x146df56dce8c1aaaul)]
    public void GoldenHash(uint seed, ulong expected)
    {
        ulong h = 14695981039346656037;
        void Add(float value)
        {
            h ^= (uint)BitConverter.SingleToInt32Bits(value);
            h = unchecked(h * 1099511628211);
        }
        var m = new Match(seed, halfSeconds: 180, knockout: false);
        while (m.State != Phase.Finished)
        {
            m.Step();
            Add(m.Ball.P.X); Add(m.Ball.P.Y); Add(m.Ball.H);
            foreach (var p in m.Players) { Add(p.P.X); Add(p.P.Y); }
        }
        Assert.True(expected == h, $"seed {seed}: expected {expected:x16}, got {h:x16}");
    }
}
