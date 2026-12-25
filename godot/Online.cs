using Godot;
using FootballSim;
using System;
using System.Linq;
#if EPIC
using FootballSim.Online;
#endif

// A match against somebody on another machine, from signing in to the last whistle. The two meet by a code, which one of them gets and passes on.
internal sealed class Online(Fixture fixture)
{
    public const int Length = 5;
    // Without vowels no words come out, and nothing here looks like something else.
    public const string Letters = "BCDFGHJKLMNPQRSTVWXYZ2346789";
    // Ticks in which two who have found each other must have exchanged their line-ups.
    private const int Patience = 25 * 120;

    private enum Wish { None, Open, Join }

    private Lobby? lobby;
    private Wish wish;
    private bool hosting, again;
    private int waited;

    // Where to meet. Null when this build has no online play.
    public Func<Lobby?> Reach = Epic;
    // The two have agreed on a match.
    public Action<Netplay> Agreed = _ => { };
    public Netplay? Line { get; private set; }
    public string Code { get; private set; } = "";
    // Why there is no match.
    public string Trouble { get; private set; } = "";
    // Whether something is under way that can be cancelled.
    public bool Busy { get; private set; }
    // Whether the code is there to be passed on.
    public bool Waiting => Busy && lobby?.Stage == LobbyStage.Waiting;

    public string Status => !Busy ? Trouble : again ? "Waiting for the other player" : wish != Wish.None ? "Signing in" : lobby?.Stage switch
    {
        LobbyStage.Opening => "Opening the match",
        LobbyStage.Waiting => "Waiting for the other player to enter this code",
        LobbyStage.Searching or LobbyStage.Joining => "Looking for the match",
        _ => "Connecting to the other player"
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
        if (lobby.Stage != LobbyStage.Ready) lobby.SignIn();
    }

    // The same two once more. Whoever asks first waits for the other.
    public void Again()
    {
        (Line, again, Busy, waited) = (null, true, true, 0);
    }

    public void Leave(string why = "")
    {
        if (Line is { World: not null, Link: Link.Greeting or Link.Playing }) Line.Leave();
        Line = null;
        lobby?.Leave();
        (Busy, again, wish, waited, Trouble) = (false, false, Wish.None, 0, why);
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
                Leave(again ? "The other player has left." : "No open match has this code, or it was opened with another version of the game.");
                return;
            case LobbyStage.Together:
                Greet();
                return;
        }
    }

    private void Greet()
    {
        if (lobby!.Alone)
        {
            Leave("The other player has left.");
            return;
        }
        Line ??= hosting ? new Netplay(lobby.Channel!, fixture.Offer((uint)Random.Shared.Next(1, int.MaxValue))) : new Netplay(lobby.Channel!, guest: fixture.Teams[0]);
        Line.Advance(default);
        if (Line.Link == Link.Refused) Leave("The other player has another version of the game.");
        else if (Line.World != null)
        {
            (Busy, again) = (false, false);
            Agreed(Line);
        }
        else if (++waited > Patience && !again) Leave("The other player cannot be reached.");
    }
}
