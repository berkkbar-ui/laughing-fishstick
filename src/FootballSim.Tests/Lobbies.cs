namespace FootballSim.Tests;

// Two players meet at a service that takes its time, and think better of it at any moment.
public class LobbyTests
{
    private readonly SlowLobbies service = new(20, 30, 4);
    private readonly Lobby us, them;

    public LobbyTests()
    {
        var wan = new Wan(1, 0, 0, 1);
        (us, them) = (new(service.Player("us", wan.End(0))), new(service.Player("them", wan.End(1))));
        us.SignIn();
        them.SignIn();
        Pass(() => us.Stage == LobbyStage.Ready && them.Stage == LobbyStage.Ready);
    }

    // Time passes until something has happened, or for so long that every answer has come.
    private bool Pass(Func<bool>? done = null)
    {
        for (int i = 0; i < 500 && done?.Invoke() != true; i++)
        {
            service.Now++;
            us.Tick();
            them.Tick();
        }
        return done?.Invoke() != false;
    }

    [Fact]
    public void TwoMeetByACode()
    {
        us.Open("BCDFG");
        Assert.True(Pass(() => us.Stage == LobbyStage.Waiting));
        them.Join("WRONG");
        Assert.True(Pass(() => them.Stage == LobbyStage.Ready));
        Assert.Equal("no such match", them.Trouble);
        them.Join("BCDFG");
        Assert.True(Pass(() => us.Stage == LobbyStage.Together && them.Stage == LobbyStage.Together));
        Assert.True(us.Hosting && !them.Hosting && us.Channel != null && them.Channel != null);
        them.Leave();
        Assert.True(Pass(() => us.Alone));
        us.Leave();
        Pass();
        Assert.Empty(service.Codes);
    }

    // A guest who goes can come back by the same code, and so can somebody else.
    [Fact]
    public void TheHostWaitsOnWhenHisGuestHasGone()
    {
        us.Open("BCDFG");
        Pass(() => us.Stage == LobbyStage.Waiting);
        for (int visit = 0; visit < 3; visit++)
        {
            them.Join("BCDFG");
            Assert.True(Pass(() => us.Stage == LobbyStage.Together && them.Stage == LobbyStage.Together));
            us.Await();
            Assert.Equal(LobbyStage.Together, us.Stage);
            them.Leave();
            Assert.True(Pass(() => us.Alone));
            us.Await();
            Assert.Equal((LobbyStage.Waiting, null, false), (us.Stage, us.Channel, us.Alone));
        }
    }

    // However far the opening has come when it is called off.
    [Fact]
    public void AMatchCalledOffWhileItOpensLeavesNoLobbyBehind()
    {
        for (int after = 0; after < 220; after++)
        {
            us.Open("BCDFG");
            for (int i = 0; i < after; i++) { service.Now++; us.Tick(); }
            us.Leave();
            Pass();
            Assert.Empty(service.Codes);
            Assert.Equal((LobbyStage.Ready, null), (us.Stage, us.Channel));
        }
    }

    [Fact]
    public void OnlyTheLastOfTwoMatchesOpenedInHasteCanBeFound()
    {
        us.Open("FIRST");
        us.Leave();
        us.Open("SECND");
        Assert.True(Pass(() => us.Stage == LobbyStage.Waiting));
        Pass();
        Assert.Equal(["SECND"], service.Codes);
        Assert.Equal(LobbyStage.Waiting, us.Stage);
        them.Join("SECND");
        Assert.True(Pass(() => us.Stage == LobbyStage.Together && them.Stage == LobbyStage.Together));
    }

    // However far the search has come when it is called off. A place in the lobby that came too late must be given back.
    [Fact]
    public void ASearchCalledOffNeverLeadsIntoAMatch()
    {
        for (int after = 0; after < 220; after++)
        {
            us.Open("BCDFG");
            Assert.True(Pass(() => us.Stage == LobbyStage.Waiting));
            them.Join("BCDFG");
            for (int i = 0; i < after; i++) { service.Now++; them.Tick(); }
            them.Leave();
            Pass(() => { Assert.Equal((LobbyStage.Ready, null), (them.Stage, them.Channel)); return false; });
            them.Join("BCDFG");
            Assert.True(Pass(() => them.Stage == LobbyStage.Together && us is { Stage: LobbyStage.Together, Alone: false }), $"there is room again after {after} ticks");
            us.Leave();
            Pass();
            Assert.Equal(LobbyStage.Together, them.Stage);
            Assert.True(them.Alone);
            them.Leave();
            Pass();
            Assert.Empty(service.Codes);
        }
    }

    [Fact]
    public void WhateverTwoPeoplePressNothingIsLeftBehind()
    {
        var dice = new Random(6);
        for (int round = 0; round < 300; round++)
        {
            for (int press = 0; press < 12; press++)
            {
                var one = dice.Next(2) == 0 ? us : them;
                string code = dice.Next(2) == 0 ? "FIRST" : "SECND";
                switch (dice.Next(3))
                {
                    case 0: one.Open(code); break;
                    case 1: one.Join(code); break;
                    default: one.Leave(); break;
                }
                for (int i = dice.Next(120); i > 0; i--) { service.Now++; us.Tick(); them.Tick(); }
                foreach (var l in new[] { us, them }) Assert.Equal(l.Stage == LobbyStage.Together, l.Channel != null);
            }
            us.Leave();
            them.Leave();
            Pass();
            Assert.Empty(service.Codes);
            Assert.Equal((LobbyStage.Ready, LobbyStage.Ready), (us.Stage, them.Stage));
        }
    }
}
