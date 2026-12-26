namespace FootballSim.Tests;

// Seeded matches must be bit-identical on every processor and runtime: a match between two machines sends only commands. CI runs these
// on x64 with and without AVX2 and FMA, and on ARM64. Update the hashes only for a deliberate change of gameplay.
public class Determinism
{
    // FNV-1a over the bits of floats.
    struct Hash()
    {
        public ulong Sum = 14695981039346656037;
        public void Add(float value) => Sum = unchecked((Sum ^ (uint)BitConverter.SingleToInt32Bits(value)) * 1099511628211);
        public void Add(Match m)
        {
            Add(m.Ball.P.X); Add(m.Ball.P.Y); Add(m.Ball.H);
            foreach (var p in m.Players) { Add(p.P.X); Add(p.P.Y); }
        }
        public readonly void Check(ulong expected, string what) => Assert.True(expected == Sum, $"{what}: expected {expected:x16}, got {Sum:x16}");
    }

    [Theory]
    [InlineData(7u, 0x448b98d8b0b6f1b2ul)]
    [InlineData(99u, 0x095a0222f2740b7ful)]
    [InlineData(2024u, 0x578cdd1d66e76c7eul)]
    public void ComputersPlayTheSameMatch(uint seed, ulong expected)
    {
        var h = new Hash();
        var m = new Match(seed, Lineup.Of((int)seed % 4), Lineup.Of((int)(seed / 4) % 4), 180, false);
        while (m.State != Phase.Finished) { m.Step(); h.Add(m); }
        h.Check(expected, $"seed {seed}");
    }

    // Two people who press everything reach the code the computer never uses. These knockout matches see every phase, from throw-ins to
    // shootouts. Two kinds are rare, so one match begins with a corner and one with a penalty.
    [Fact]
    public void PeoplePlayTheSameMatch()
    {
        var h = new Hash();
        int seen = 0;
        for (uint seed = 1; seed <= 8; seed++)
        {
            var chance = new Random((int)seed);
            var m = new MatchSetup(seed, Lineup.Of((int)seed % 4), Lineup.Of((int)(seed + 1) % 4), 60, true, 2, 3).Kickoff();
            if (seed == 7) m.Stage(Phase.Corner, 0, new(MathGame.End - .45f, 33.55f));
            if (seed == 8) m.Stage(Phase.Penalty, 0, default);
            Command home = default, away = default;
            while (m.State != Phase.Finished && m.Tick < 120 * 900)
            {
                m.Step(Wire.Unpack(Wire.Pack(Scenes.Hands(chance, ref home))), Wire.Unpack(Wire.Pack(Scenes.Hands(chance, ref away))));
                h.Add(m);
                seen |= 1 << (int)m.State;
            }
        }
        Assert.DoesNotContain(Enum.GetValues<Phase>(), phase => (seen >> (int)phase & 1) == 0);
        h.Check(0x6d2e10211a44e419, "matches of people");
    }

    [Fact]
    public void FunctionsGiveTheSameBits()
    {
        var h = new Hash();
        var chance = new Random(1);
        for (int i = 0; i < 400_000; i++)
        {
            float x = (chance.NextSingle() - .5f) * MathF.ScaleB(1, chance.Next(-12, 12)), y = (chance.NextSingle() - .5f) * 200;
            h.Add(DetMath.Sin(x)); h.Add(DetMath.Cos(x)); h.Add(DetMath.Atan(x)); h.Add(DetMath.Atan2(x, y));
            h.Add(DetMath.Acos(x - MathF.Truncate(x))); h.Add(DetMath.Exp(x % 40)); h.Add(DetMath.Log(MathF.Abs(x))); h.Add(DetMath.Sqrt(MathF.Abs(x)));
        }
        h.Check(0x7a1c1e75a69813b6, "functions");
    }
}
