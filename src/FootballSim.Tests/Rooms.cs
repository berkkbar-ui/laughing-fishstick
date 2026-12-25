namespace FootballSim.Tests;

// Two who have met agree on a match, over a line that loses, delays and reorders.
public class RoomTests
{
    private static (Room Host, Room Guest) Meet(Wan wan, uint seed = 9) => (new(wan.End(0), true, Lineup.Of(0), 180, seed), new(wan.End(1), false, Lineup.Of(1), 360));

    // Whoever is in the match already plays on while the other follows.
    private static bool Pass(Wan wan, Room host, Room guest, Func<bool> done, int ticks = 1200)
    {
        for (int i = 0; i < ticks && !done(); i++, wan.Now++)
            foreach (var room in new[] { host, guest })
                if (room.Match != null) room.Match.Advance(default); else room.Tick();
        return done();
    }

    private static bool Playing(Room host, Room guest) => host.Match?.Link == Link.Playing && guest.Match?.Link == Link.Playing;

    [Fact]
    public void EachSeesTheOthersTeamAndTheMatchBeginsWhenBothAreReady()
    {
        var wan = new Wan(9, 6, .25, 5);
        var (host, guest) = Meet(wan);
        Assert.True(Pass(wan, host, guest, () => host.Theirs != null && guest.Theirs != null));
        Assert.Equal((1, 0, 180), (host.Theirs!.Club, guest.Theirs!.Club, guest.Half));
        // Both may still change their minds, and only the host decides how long it takes.
        host.Choose(Lineup.Of(2), 240);
        guest.Choose(Lineup.Of(3, Shape.ThreeFiveTwo), 300);
        Assert.True(Pass(wan, host, guest, () => host.Theirs.Club == 3 && guest.Theirs.Club == 2 && guest.Half == 240));
        guest.Say(true);
        Assert.True(Pass(wan, host, guest, () => host.TheyAreReady));
        guest.Choose(Lineup.Of(1), 300);
        Assert.Equal(3, guest.Mine.Club);
        guest.Say(false);
        Assert.True(Pass(wan, host, guest, () => !host.TheyAreReady));
        Assert.False(Pass(wan, host, guest, () => host.Match != null || guest.Match != null));
        guest.Say(true);
        host.Say(true);
        Assert.True(Pass(wan, host, guest, () => Playing(host, guest)));
        foreach (var setup in new[] { host.Match!.Setup, guest.Match!.Setup })
        {
            Assert.Equal((9u, 240), (setup.Seed, setup.HalfSeconds));
            Assert.True(setup.Home.Equals(Lineup.Of(2)) && setup.Away.Equals(Lineup.Of(3, Shape.ThreeFiveTwo)));
        }
    }

    // Both edit their squads at once, get ready, take it back, change something and get ready again, while their packets cross and get lost.
    // Nobody ends up in a match without the other, and both machines begin with the very squads that each has locked.
    [Fact]
    public void BothBeginWithExactlyTheSquadsThatWereLocked()
    {
        var dice = new Random(4);
        int back = 0, edited = 0;
        for (int round = 0; round < 400; round++)
        {
            var wan = new Wan(dice.Next(1, 20), dice.Next(12), dice.NextDouble() * .3, round);
            var (host, guest) = Meet(wan, (uint)round + 1);
            for (int press = 0; press < 40 && host.Match == null && guest.Match == null; press++)
            {
                var one = dice.Next(2) == 0 ? host : guest;
                var before = one.Mine;
                switch (dice.Next(6))
                {
                    case 0: one.Choose(Lineup.Of(dice.Next(4), (Shape)dice.Next(3)), 180); break;
                    case 1: one.Choose(one.Mine.Swap(dice.Next(1, 11), dice.Next(1, 11)), 180); break;
                    case 2:
                        int place = dice.Next(11);
                        var roles = Roles.Of(Positions.Line(one.Mine.Position(place)));
                        one.Choose(one.Mine.With(place, roles[dice.Next(roles.Length)]), 240);
                        break;
                    default:
                        if (one.Ready && !one.TheyAreReady) back++;
                        one.Say(!one.Ready);
                        break;
                }
                if (one.Ready && before != one.Mine) Assert.Fail("a locked squad was changed");
                if (!before.Equals(one.Mine)) edited++;
                Pass(wan, host, guest, () => host.Match != null || guest.Match != null, dice.Next(1, 60));
            }
            host.Say(true);
            guest.Say(true);
            Assert.True(Pass(wan, host, guest, () => Playing(host, guest)), $"round {round}");
            foreach (var setup in new[] { host.Match!.Setup, guest.Match!.Setup })
                Assert.True(setup.Seed == round + 1 && setup.HalfSeconds == host.Half && setup.Home.Equals(host.Mine) && setup.Away.Equals(guest.Mine), $"round {round}");
            Assert.Equal(host.Match.Setup.Kickoff().Checksum(), guest.Match.Setup.Kickoff().Checksum());
        }
        Assert.True(back > 400 && edited > 1000, $"{back} times taken back, {edited} changes");
    }

    // One goes during the break. Nothing begins, whether he was still editing or ready, and the next one finds the squad as it is.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void NothingBeginsWhenOneLeavesDuringTheBreak(bool ready)
    {
        var wan = new Wan(5, 4, .1, 3);
        var (host, guest) = Meet(wan);
        host.Choose(host.Mine.Swap(4, 7), 180);
        guest.Say(ready);
        Assert.True(Pass(wan, host, guest, () => host.TheyAreReady == ready && host.Theirs != null));
        if (!ready) host.Say(true);
        wan.Cut = true;
        Assert.False(Pass(wan, host, guest, () => host.Match != null || guest.Match != null));
        Assert.True(host.Silence > 5 && host.Mine.Equals(Lineup.Of(0).Swap(4, 7)));
    }

    // The host sends another match than the one they agreed on: a changed team, better help for his own side, or a longer half.
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void TheGuestPlaysOnlyWhatWasAgreed(int lie)
    {
        var wan = new Wan(2, 0, 0, 1);
        var (host, guest) = Meet(wan);
        guest.Say(true);
        host.Say(true);
        // The guest hears that the host is ready, and then only the false match.
        Assert.True(Pass(wan, host, guest, () => guest.TheyAreReady && guest.Ready));
        var (home, away) = (host.Mine, guest.Mine);
        var other = new Netplay(wan.End(0), lie switch
        {
            0 => new MatchSetup(9, home, away, guest.Half, true, 2, 2),
            1 => new MatchSetup(9, home.Swap(3, 8), away, guest.Half, true, 2, 2),
            2 => new MatchSetup(9, home, away, guest.Half, true, 3, 0),
            _ => new MatchSetup(9, home, away, guest.Half * 2, true, 2, 2)
        });
        for (int i = 0; i < 200; i++, wan.Now++)
        {
            other.Advance(default);
            if (guest.Match == null) guest.Tick(); else guest.Match.Advance(default);
        }
        Assert.Equal(lie == 0, guest.Match != null);
    }

    // What is still on its way from the room before does not count in the next one.
    [Fact]
    public void AnOldRoomDoesNotSpeakInANewOne()
    {
        var wan = new Wan(5, 2, 0, 1);
        var (host, guest) = Meet(wan);
        for (int i = 1; i < 6; i++) guest.Choose(Lineup.Of(i % 4), 180);
        guest.Say(true);
        Pass(wan, host, guest, () => false, 100);
        var (next, back) = Meet(wan);
        Assert.True(Pass(wan, next, back, () => next.Theirs?.Club == 1 && !next.TheyAreReady));
        back.Choose(Lineup.Of(3), 180);
        Assert.True(Pass(wan, next, back, () => next.Theirs!.Club == 3));
    }

    [Fact]
    public void ALineThatDiesIsNoticed()
    {
        var wan = new Wan(5, 2, 0, 1);
        var (host, guest) = Meet(wan);
        Pass(wan, host, guest, () => false, 300);
        Assert.InRange(host.Silence, 0, .3f);
        wan.Cut = true;
        Pass(wan, host, guest, () => false, 600);
        Assert.InRange(host.Silence, 4.5f, 5.2f);
    }

    // Another version of the game, players that this one does not know, and rubbish.
    [Fact]
    public void StrangersAreTurnedAway()
    {
        byte[] Heard(Action<byte[]> change)
        {
            var wan = new Wan(1, 0, 0, 1);
            var (host, _) = Meet(wan);
            host.Tick();
            wan.Now += 5;
            var packet = new byte[1170];
            Assert.True(wan.End(1).Receive(packet) > 0);
            change(packet);
            return packet[..(18 + Lineup.Size)];
        }
        foreach (var (what, refused) in new (byte[], bool)[]
        {
            (Heard(p => p[1]++), true),
            // The striker a little better than he is.
            (Heard(p => p[18 + 3 + 10 * (Profile.Size + 1) + 8]++), true),
            (Heard(p => p[18] = 200), false),
            (Heard(p => p[0] = 77), false),
            (Heard(_ => { })[..40], false)
        })
        {
            var wan = new Wan(1, 0, 0, 1);
            var (_, guest) = Meet(wan);
            wan.End(0).Send(what);
            wan.Now += 5;
            guest.Tick();
            Assert.Equal((refused, null, null), (guest.Refused, guest.Theirs, guest.Match));
        }
    }

    // After the last whistle one of them asks for another match, and the other hears of it while he still looks at the result.
    [Fact]
    public void TheSameTwoPlayAgain()
    {
        var wan = new Wan(5, 2, .1, 1);
        var (host, guest) = (new Netplay(wan.End(0), new(5, Lineup.Of(0), Lineup.Of(1), 60, false, 2, 2)), new Netplay(wan.End(1)));
        Monkey a = new(1), b = new(2);
        for (; wan.Now < 40000 && !(host.Settled?.State == Phase.Finished && guest.Settled?.State == Phase.Finished); wan.Now++) { host.Advance(a.Next()); guest.Advance(b.Next()); }
        Assert.Equal((Phase.Finished, false), (guest.Settled!.State, guest.Invited));
        var asks = new Room(wan.End(0), true, Lineup.Of(0), 60, 6);
        for (int i = 0; i < 300 && !guest.Invited; i++, wan.Now++) { asks.Tick(); guest.Advance(default); }
        Assert.True(guest.Invited);
        var agrees = new Room(wan.End(1), false, Lineup.Of(2), 60);
        asks.Say(true);
        agrees.Say(true);
        Assert.True(Pass(wan, asks, agrees, () => Playing(asks, agrees)));
        Assert.Equal(2, asks.Match!.Setup.Away.Club);
    }
}
