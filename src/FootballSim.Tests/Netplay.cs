using System.Reflection;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// Two machines over a bad connection must play one and the same match.
public class NetplayTests
{
    private static readonly MatchSetup Setup = new(77, Lineup.Of(0), Lineup.Of(1), 60, false, 2, 2);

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
        for (; wan.Now < 60000 && !(host.Settled?.State == Phase.Finished && guest.Settled?.State == Phase.Finished); wan.Now++)
        {
            if (!host.Advance(Scenes.Hands(a, ref left)) && host.Link == Link.Playing) stalls++;
            if (wan.Now < 50) continue;
            guest.Advance(Scenes.Hands(b, ref right));
            if (wan.Now % 200 == 0) guest.Advance(Scenes.Hands(b, ref right));
            if (host.Settled == null || host.Settled.Tick != guest.Settled?.Tick) continue;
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
        for (; wan.Now < 3000; wan.Now++) { host.Advance(Scenes.Hands(a, ref left)); guest.Advance(Scenes.Hands(b, ref right)); }
        Assert.Equal((0, 0), (host.Rollbacks, guest.Rollbacks));
        Assert.InRange(host.Ahead, 0, 4);
    }

    // On a line that holds everything up, several orders are given in a row. None may be lost, and each means a man and not the place he had when it was given.
    [Fact]
    public void OrdersOfTheBenchArriveOverABadLineAndMeanTheMan()
    {
        var wan = new Wan(18, 8, .25, 5);
        Netplay host = new(wan.End(0), Setup), guest = new(wan.End(1));
        for (; wan.Now < 1500; wan.Now++) { host.Advance(default); guest.Advance(default); }
        var seen = guest.World!;
        Player wing = seen.InPlace(1, 9), striker = seen.InPlace(1, 10), back = seen.InPlace(1, 3);
        // The two in front change places first. Whoever then comes on for the one must not take the other's shirt.
        Command[] orders = [Match.Trade(wing, striker), Match.Bring(5, wing), Match.Bring(6, striker), Match.Bring(2, back)];
        foreach (var order in orders)
        {
            host.Advance(default);
            guest.Advance(order);
            wan.Now++;
        }
        Assert.False(guest.Obeyed);
        for (int i = 0; i < 600; i++, wan.Now++) { host.Advance(default); guest.Advance(default); }
        Assert.True(guest.Obeyed);
        foreach (var match in new[] { host.Settled!, guest.Settled! })
        {
            Assert.Equal((10, 9), (match.Players[wing.Id].Spot, match.Players[striker.Id].Spot));
            // They wait at the line, or the ball has been out of play and they are on.
            for (int k = 1; k < orders.Length; k++)
            {
                var (bench, man) = k == 1 ? (5, wing) : k == 2 ? (6, striker) : (2, back);
                bool waits = match.Waiting(1).Contains((man.Id, bench)), on = match.Players[man.Id].Who.Number == Setup.Away.Bench[bench].Number;
                Assert.True(waits || on, $"{man.Who.Number} is not the man who goes off");
            }
        }
    }

    // Pictures and sound follow the World through these two calls alone.
    [Fact]
    public void WhoeverKeepsARecordIsToldOfEveryTickThatChanges()
    {
        var wan = new Wan(9, 6, .1, 5);
        Netplay host = new(wan.End(0), Setup), guest = new(wan.End(1));
        Random a = new(1), b = new(2);
        Command left = default, right = default;
        var record = new List<(Command? Home, Command? Away, uint Sum)> { default };
        host.Returned = tick =>
        {
            Assert.InRange(record.Count - 1 - tick, 1, Netplay.Horizon);
            Assert.Equal(tick, host.World!.Tick);
            record.RemoveRange(tick + 1, record.Count - tick - 1);
        };
        host.Played = (home, away) =>
        {
            Assert.Equal(record.Count, host.World!.Tick);
            record.Add((home, away, host.World.Checksum()));
        };
        for (; wan.Now < 6000; wan.Now++) { host.Advance(Scenes.Hands(a, ref left)); guest.Advance(Scenes.Hands(b, ref right)); }
        Assert.True(host.Rollbacks > 100);
        var match = Setup.Kickoff();
        for (int tick = 1; tick <= host.Settled!.Tick; tick++)
        {
            match.Step(record[tick].Home, record[tick].Away);
            Assert.Equal(match.Checksum(), record[tick].Sum);
        }
        // 9 to 15 ticks each way, and up to 2 until the next packet leaves.
        Assert.InRange(host.Trip * 120, 18, 34);
    }

    [Fact]
    public void ACommandSurvivesTheWireAndIsStableAfterIt()
    {
        var c = new Command
        {
            Move = new V(.6f, -.8f), Look = new V(-1, 0), Action = Act.Slide, Power = .4f, Trick = Trick.Knock, Style = Style.Ground,
            Assist = Assist.Manual, Call = Call.Duty, Sprint = true, Contain = true, Rush = true, Pull = true, Skip = true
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
            junk[0] = (byte)(dice.Next(2) == 0 ? 3 : dice.Next(7, 256));
            wan.End(dice.Next(2)).Send(junk);
            host.Advance(default);
            guest.Advance(default);
        }
        Assert.Equal((Link.Playing, Link.Playing), (host.Link, guest.Link));
        Assert.Equal(host.Settled!.Tick, host.World!.Tick - host.Ahead);
    }

    // Somebody sends well-formed packets that lie about where he is, to stop or slow the other's match.
    [Fact]
    public void FalseClocksDoNotUpsetTheMatch()
    {
        var wan = new Wan(3, 2, 0, 1);
        var host = new Netplay(wan.End(0), Setup);
        var guest = new Netplay(wan.End(1));
        int[] lies = [int.MaxValue, int.MinValue, -1, 0, 1, 1 << 20];
        for (; wan.Now < 3000; wan.Now++)
        {
            host.Advance(default);
            guest.Advance(default);
            var lie = new byte[23];
            lie[0] = 3;
            BitConverter.TryWriteBytes(lie.AsSpan(1), wan.Now % 2 == 0 ? 1 : lies[wan.Now % 6]);
            BitConverter.TryWriteBytes(lie.AsSpan(5), lies[wan.Now / 6 % 6]);
            BitConverter.TryWriteBytes(lie.AsSpan(9), wan.Now % 3 == 0 ? host.World!.Tick / 2 + 1 : lies[wan.Now / 36 % 6]);
            lie[21] = (byte)(wan.Now % 2 == 0 ? 156 : 100);
            wan.End(1).Send(lie);
        }
        Assert.Equal(Link.Playing, host.Link);
        Assert.True(host.World!.Tick > 2950 && host.Ahead < 20, $"{host.World.Tick} ticks, {host.Ahead} ahead");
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
        // Nothing is left to be agreed on: the score is that of the match he sees.
        Assert.Equal((host.World.Tick, host.World.Checksum()), (host.Settled!.Tick, host.Settled.Checksum()));
    }

    // One of the two machines miscalculates. Both must notice, and what each writes down must show from which second on and which of them it was.
    [Fact]
    public void AMatchThatCameApartCanBeReplayedAndShowsWhoWentWrong()
    {
        var wan = new Wan(9, 6, .1, 5);
        Netplay host = new(wan.End(0), Setup), guest = new(wan.End(1));
        Random a = new(1), b = new(2);
        Command left = default, right = default;
        for (; wan.Now < 6000 && (host.Link != Link.Desynced || guest.Link != Link.Desynced); wan.Now++)
        {
            if (guest.Settled?.Tick is > 1500 and < 1600) guest.Settled.Players[14].P += new V(.001f, 0);
            host.Advance(Scenes.Hands(a, ref left));
            guest.Advance(Scenes.Hands(b, ref right));
        }
        Assert.Equal((Link.Desynced, Link.Desynced), (host.Link, guest.Link));
        foreach (var side in new[] { host, guest })
        {
            string path = Path.GetTempFileName();
            side.Evidence!.Save(path);
            var seen = Recording.Load(path);
            File.Delete(path);
            Assert.Equal((Setup.Seed, Setup.HalfSeconds, side.Team, 1560), (seen.Setup.Seed, seen.Setup.HalfSeconds, seen.Team, seen.Tick));
            Assert.True(seen.Setup.Home.Equals(Setup.Home) && seen.Setup.Away.Equals(Setup.Away));
            var sums = seen.Replay().Where(m => m.Tick % Netplay.Audit == 0).Select(m => m.Checksum()).ToArray();
            int own = Enumerable.Range(0, sums.Length).TakeWhile(i => sums[i] == seen.Checksums[i]).Count();
            // The home side was right all the way, and the visitors only up to tick 1440.
            if (side == host) Assert.Equal(sums.Length, own); else Assert.Equal(12, own);
            Assert.Equal(side == guest, sums[seen.Tick / Netplay.Audit - 1] == seen.Theirs);
        }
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
