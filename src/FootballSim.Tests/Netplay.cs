using System.Reflection;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// Two machines over a bad connection must play one and the same match.
public class NetplayTests
{
    // A connection with a delay of its own for every packet, so that they also overtake each other, and with losses.
    private sealed class Wan(int least, int spread, double loss, int seed)
    {
        private readonly Random dice = new(seed);
        private readonly double loss = loss;
        private int Way => least + dice.Next(spread + 1);
        private readonly List<(int Due, int To, byte[] Data)> way = [];
        public int Now, Bytes, Packets;
        public bool Cut;

        public IChannel End(int side) => new Side(this, side);

        private sealed class Side(Wan wan, int side) : IChannel
        {
            public void Send(ReadOnlySpan<byte> packet)
            {
                Assert.InRange(packet.Length, 1, 1170);
                wan.Bytes += packet.Length;
                wan.Packets++;
                if (wan.Cut || wan.dice.NextDouble() < wan.loss) return;
                wan.way.Add((wan.Now + wan.Way, 1 - side, packet.ToArray()));
            }

            public int Receive(Span<byte> buffer)
            {
                int i = wan.way.FindIndex(p => p.To == side && p.Due <= wan.Now);
                if (i < 0) return 0;
                var data = wan.way[i].Data;
                wan.way.RemoveAt(i);
                data.CopyTo(buffer);
                return data.Length;
            }
        }
    }

    private static readonly MatchSetup Setup = new(77, Shape.FourThreeThree, Shape.FourFourTwo, 60, false, 2, 2);

    // Somebody who runs about, passes, shoots, tackles and tries things.
    private static Command Hands(Random dice, ref Command held)
    {
        if (dice.Next(20) == 0) held.Move = MathGame.Limit(new V(dice.NextSingle() * 2 - 1, dice.NextSingle() * 2 - 1), 1);
        if (dice.Next(40) == 0) held.Sprint = !held.Sprint;
        if (dice.Next(90) == 0) held.Contain = !held.Contain;
        var c = held;
        if (dice.Next(45) == 0) (c.Action, c.Power) = ((Act)dice.Next(1, 9), dice.NextSingle());
        if (dice.Next(200) == 0) (c.Trick, c.Look) = ((Trick)dice.Next(1, 7), new V(0, 1));
        c.Skip = dice.Next(60) == 0;
        return c;
    }

    [Theory]
    [InlineData(0, 0, 0)]
    [InlineData(4, 2, .02)]
    [InlineData(9, 6, .10)]
    [InlineData(18, 8, .25)]
    public void BothSidesPlayTheSameMatch(int least, int spread, double loss)
    {
        var wan = new Wan(least, spread, loss, 5);
        var host = new Netplay(wan.End(0), Setup);
        var guest = new Netplay(wan.End(1));
        Random a = new(1), b = new(2);
        Command left = default, right = default;
        int stalls = 0, compared = 0;
        // The guest's program started later and its clock runs one part in two hundred fast.
        for (; wan.Now < 60000 && !(host.Settled!.State == Phase.Finished && guest.Settled?.State == Phase.Finished); wan.Now++)
        {
            if (!host.Advance(Hands(a, ref left)) && host.Link == Link.Playing) stalls++;
            if (wan.Now < 50) continue;
            guest.Advance(Hands(b, ref right));
            if (wan.Now % 200 == 0) guest.Advance(Hands(b, ref right));
            if (host.Settled.Tick != guest.Settled!.Tick) continue;
            Assert.Equal(host.Settled.Checksum(), guest.Settled.Checksum());
            compared++;
        }
        Assert.Equal((Link.Playing, Link.Playing), (host.Link, guest.Link));
        Assert.Equal(Phase.Finished, host.Settled!.State);
        Assert.Equal(host.Settled.Checksum(), guest.Settled!.Checksum());
        Assert.Equal(host.Settled.Checksum(), host.World!.Checksum());
        Assert.True(compared > 100);
        // Whoever starts first waits for the other, then hardly ever.
        Assert.True(stalls < 60 + wan.Now / 50, $"{stalls} waits in {wan.Now} ticks");
        Assert.InRange(wan.Bytes / wan.Packets, 20, 700);
    }

    [Fact]
    public void APerfectLineNeverGoesBack()
    {
        var wan = new Wan(1, 0, 0, 1);
        var host = new Netplay(wan.End(0), Setup);
        var guest = new Netplay(wan.End(1));
        Random a = new(1), b = new(2);
        Command left = default, right = default;
        for (; wan.Now < 3000; wan.Now++) { host.Advance(Hands(a, ref left)); guest.Advance(Hands(b, ref right)); }
        Assert.Equal((0, 0), (host.Rollbacks, guest.Rollbacks));
        Assert.InRange(host.Ahead, 0, 4);
    }

    [Fact]
    public void ACommandSurvivesTheWireAndIsStableAfterIt()
    {
        var c = new Command
        {
            Move = new V(.6f, -.8f), Look = new V(-1, 0), Action = Act.Slide, Power = .4f, Trick = Trick.Knock, Style = Style.LowFinesse,
            Assist = Assist.Manual, Call = Call.Join, Sprint = true, Contain = true, Rush = true, Pull = true, Skip = true
        };
        var d = Wire.Unpack(Wire.Pack(c));
        Assert.True((d.Move - c.Move).Length() < .01f && d.Look == c.Look && Math.Abs(d.Power - c.Power) < .003f);
        Assert.Equal((c.Action, c.Trick, c.Style, c.Assist, c.Call, c.Sprint, c.Jockey, c.Contain, c.Press, c.Rush, c.GiveGo, c.Pull, c.Skip),
            (d.Action, d.Trick, d.Style, d.Assist, d.Call, d.Sprint, d.Jockey, d.Contain, d.Press, d.Rush, d.GiveGo, d.Pull, d.Skip));
        Assert.Equal(Wire.Pack(d), Wire.Pack(Wire.Unpack(Wire.Pack(d))));
        var held = Wire.Unpack(Wire.Held(Wire.Pack(c)));
        Assert.Equal((Act.None, Trick.None, Call.None, false, true), (held.Action, held.Trick, held.Call, held.Skip, held.Sprint));
        // No values that a stranger could send are out of range, whichever bits are set.
        var wild = Wire.Unpack(ulong.MaxValue);
        Assert.True(Enum.IsDefined(wild.Action) && Enum.IsDefined(wild.Trick) && Enum.IsDefined(wild.Style) && Enum.IsDefined(wild.Assist) && Enum.IsDefined(wild.Call));
    }

    [Fact]
    public void RubbishIsIgnored()
    {
        var dice = new Random(3);
        var wan = new Wan(1, 0, 0, 1);
        var host = new Netplay(wan.End(0), Setup);
        var guest = new Netplay(wan.End(1));
        for (; wan.Now < 2000; wan.Now++)
        {
            var junk = new byte[dice.Next(1, 200)];
            dice.NextBytes(junk);
            // Leaving and refusing need no contents: everything else does.
            junk[0] = (byte)(dice.Next(2) == 0 ? 3 : dice.Next(6, 256));
            wan.End(dice.Next(2)).Send(junk);
            host.Advance(default);
            guest.Advance(default);
        }
        Assert.Equal((Link.Playing, Link.Playing), (host.Link, guest.Link));
        Assert.Equal(host.Settled!.Tick, host.World!.Tick - host.Ahead);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheComputerTakesOverForWhoeverGoes(bool politely)
    {
        var wan = new Wan(3, 2, 0, 1);
        var host = new Netplay(wan.End(0), Setup);
        var guest = new Netplay(wan.End(1));
        for (; wan.Now < 600; wan.Now++) { host.Advance(default); guest.Advance(default); }
        if (politely) guest.Leave(); else wan.Cut = true;
        for (int i = 0; i < 900; i++, wan.Now++) host.Advance(default);
        Assert.Equal(Link.Lost, host.Link);
        int tick = host.World!.Tick;
        for (int i = 0; i < 100; i++) Assert.True(host.Advance(default));
        Assert.Equal(tick + 100, host.World.Tick);
    }

    // A field added to the match and forgotten in Restore or Snapshot would split the two sides.
    [Fact]
    public void ARestoredMatchIsCompleteAndPlaysOnAlike()
    {
        var from = Setup.Kickoff();
        for (int i = 0; i < 5000; i++) from.Step(new Command { Move = V.UnitX, Sprint = true });
        var to = Setup.Kickoff();
        int heard = 0;
        to.Contacted += _ => heard++;
        to.Restore(from);
        Same(from, to, "Match");
        var copy = from.Snapshot();
        Same(from, copy, "Match");
        for (int i = 0; i < 2000; i++) { from.Step(); to.Step(); copy.Step(); }
        Assert.Equal((from.Checksum(), from.Checksum()), (to.Checksum(), copy.Checksum()));
        Assert.True(heard > 0, "a restored match keeps its listeners");
    }

    private static void Same(object a, object b, string path)
    {
        foreach (var field in a.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            object? x = field.GetValue(a), y = field.GetValue(b);
            string at = $"{path}.{field.Name}";
            if (x is Delegate || y is Delegate) continue;
            if (x is Array xs && y is Array ys)
            {
                Assert.NotSame(xs, ys);
                for (int i = 0; i < xs.Length; i++)
                    if (xs.GetType().GetElementType()!.IsClass) { Assert.NotSame(xs.GetValue(i), ys.GetValue(i)); Same(xs.GetValue(i)!, ys.GetValue(i)!, $"{at}[{i}]"); }
                    else Assert.True(Equals(xs.GetValue(i), ys.GetValue(i)), $"{at}[{i}]");
            }
            else Assert.True(Equals(x, y), at);
        }
    }
}
