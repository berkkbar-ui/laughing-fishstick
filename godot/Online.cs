using Godot;
using FootballSim;
using System;
using System.Linq;
#if EPIC
using FootballSim.Online;
#endif

// A match against a friend on another machine, from signing in to the last whistle. One of the two opens a match and passes on its code. Both meet
// in a room, where each sees the other's team, and play when both are ready. After the match they meet there again, if they want.
internal sealed class Online(Fixture fixture)
{
    public const int Length = 5;
    // Without vowels no words come out, and nothing here looks like something else.
    public const string Letters = "BCDFGHJKLMNPQRSTVWXYZ2346789";
    // Seconds without a word after which a friend is given up in the room.
    private const float Patience = 25;

    private enum Wish { None, Open, Join }

    private Lobby? lobby;
    private Wish wish;
    private bool hosting, again;

    // Where to meet. Null when this build has no online play.
    public Func<Lobby?> Reach = Epic;
    // The match begins.
    public Action<Netplay> Agreed = _ => { };
    // The match that is being played, or was played last.
    public Netplay? Line { get; private set; }
    // Where the two are while they are getting ready, once both are there.
    public Room? Room { get; private set; }
    public string Code { get; private set; } = "";
    // Why there is no match, or what has become of the friend.
    public string Trouble { get; private set; } = "";
    // Whether something is under way that can be called off: everything up to the kick-off.
    public bool Busy { get; private set; }
    // Whether the code is there to be passed on.
    public bool Waiting => Busy && lobby?.Stage == LobbyStage.Waiting;
    // Whether we have opened the match. Whoever does is the home side.
    public bool Hosting => hosting;
    // After a match: whether the friend is still there, and whether he wants to play again.
    public bool Gone => lobby == null || lobby.Alone || lobby.Stage != LobbyStage.Together || Line?.Link == Link.Lost;
    public bool Invited => Line is { Invited: true } && !Gone;
    // Both teams as they stand, ours on our side. The other side has nobody until the friend has come.
    public readonly Fixture Meeting = new();

    // What is being done while nobody is there.
    public string Status => wish != Wish.None ? "Signing in" : lobby?.Stage switch
    {
        LobbyStage.Opening => "Opening the match",
        LobbyStage.Waiting => "Waiting for your friend",
        LobbyStage.Searching or LobbyStage.Joining => "Looking for the match",
        // He may still be looking at the result.
        _ when again => "Waiting for your friend",
        _ => "Connecting to your friend"
    };

    private static Lobby? Epic()
    {
#if EPIC
        var keys = Keys.Shipped;
        return keys.Complete ? new Lobby(new EpicPlayer(keys, "Player", System.IO.Path.Combine(OS.GetUserDataDir(), "epic"), line => GD.PushWarning($"Epic: {line}"))) : null;
#else
        return null;
#endif
    }

    public void Open(string? code = null)
    {
        Code = code ?? string.Concat(Enumerable.Range(0, Length).Select(_ => Letters[Random.Shared.Next(Letters.Length)]));
        Begin(Wish.Open);
    }

    public void Join(string code)
    {
        Code = code;
        Begin(Wish.Join);
    }

    private void Begin(Wish what)
    {
        Trouble = "";
        try
        {
            lobby ??= Reach();
        }
        catch (Exception e)
        {
            GD.PushError(e.ToString());
            Trouble = "Online play could not be started on this machine.";
            return;
        }
        if (lobby == null)
        {
            Trouble = "This build of the game has no online play.";
            return;
        }
        (wish, Busy, again, hosting) = (what, true, false, what == Wish.Open);
        Seat();
        if (lobby.Stage != LobbyStage.Ready) lobby.SignIn();
    }

    // Back to the room with the same friend.
    public void Again()
    {
        (Line, Room, again, Busy, Trouble) = (null, null, true, true, "");
        Seat();
    }

    public void Leave(string why = "")
    {
        if (Line is { World: not null, Link: Link.Greeting or Link.Playing }) Line.Leave();
        (Line, Room) = (null, null);
        lobby?.Leave();
        (Busy, again, wish, Trouble) = (false, false, Wish.None, why);
    }

    public void Close()
    {
        Leave();
        lobby?.Dispose();
        lobby = null;
    }

    // Once a tick, whatever else is going on.
    public void Tick()
    {
        if (lobby == null) return;
        lobby.Tick();
        // Whoever has left the lobby may still be playing if only the lobby has lost touch with him.
        if (Line is { World: not null, Link: Link.Greeting or Link.Playing, Silence: > .5f } && lobby.Alone) Line.Leave();
        if (!Busy) return;
        if (Room == null) Seat();
        switch (lobby.Stage)
        {
            case LobbyStage.Failed:
                GD.PushWarning($"Online play: {lobby.Trouble}");
                Leave(lobby.Trouble.Contains("NoConnection") ? "No connection to the internet." : $"Epic Online Services cannot help right now ({lobby.Trouble}).");
                return;
            case LobbyStage.Ready when wish != Wish.None:
                if (wish == Wish.Open) lobby.Open(Code); else lobby.Join(Code);
                wish = Wish.None;
                return;
            case LobbyStage.Ready:
                Leave($"No open match has the code {Code}, or it was opened with another version of the game.");
                return;
            case LobbyStage.Together when lobby.Alone && hosting:
                // The code is still good.
                (Room, again) = (null, false);
                lobby.Await();
                Trouble = "Your friend has left. The code still works.";
                return;
            case LobbyStage.Together when lobby.Alone:
                Leave("Your friend has closed the match.");
                return;
            case LobbyStage.Together:
                Prepare();
                return;
        }
    }

    // Both are there, change what they want and get ready.
    private void Prepare()
    {
        if (Room == null)
        {
            Trouble = "";
            Room = new(lobby!.Channel!, hosting, fixture.Teams[0], Fixture.HalfMinutes[fixture.Half] * 60, (uint)Random.Shared.Next(1, int.MaxValue));
        }
        Room.Choose(fixture.Teams[0], Fixture.HalfMinutes[fixture.Half] * 60);
        Room.Tick();
        Seat();
        if (Room.Match != null)
        {
            (Line, Room, Busy, again) = (Room.Match, null, false, false);
            Agreed(Line);
        }
        else if (Room.Refused) Leave("Your friend has another version of the game.");
        // After a match he takes his time to come back.
        else if (Room.Silence > Patience && !(again && Room.Theirs == null)) Leave("Your friend cannot be reached.");
    }

    private static readonly Lineup[] Strangers = [.. Enumerable.Range(0, Club.All.Length).Select(mine => Lineup.Of(Club.Unlike(mine)))];

    // The two teams of the meeting, each on its side.
    private void Seat()
    {
        int seat = hosting ? 0 : 1;
        Meeting.Seat = seat;
        Meeting.Teams[seat] = fixture.Teams[0];
        // Beside a stranger who could be taken for us we would have to wear other shirts.
        Meeting.Teams[1 - seat] = Room?.Theirs ?? Strangers[fixture.Teams[0].Club];
        Meeting.Half = hosting || Room == null ? fixture.Half : Math.Max(0, Array.IndexOf(Fixture.HalfMinutes, Room.Half / 60));
    }
}
