using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;

// A match against somebody on another machine, played through the real menus and the real game. Only the lobby and the line are made up: the
// opponent sits in this process and presses buttons at random, 75 to 125 ms away, and one packet in twenty is lost.
internal sealed partial class Scenarios
{
    private sealed class Room : ILobby
    {
        public const string Known = "KRT47";
        public readonly Wan Wan = new(9, 6, .05, 5);
        public Netplay? Foe;
        public bool Open, Gone;
        private readonly Monkey hands = new(4);
        private Lineup? team;

        public LobbyStage Stage { get; private set; }
        public string Trouble { get; private set; } = "";
        public bool Alone => Gone;
        public IChannel? Channel { get; private set; }

        public void SignIn() => Stage = LobbyStage.SigningIn;
        void ILobby.Open(string code) => (Stage, Open) = (LobbyStage.Waiting, true);
        public void Join(string code) => (Stage, Trouble) = (code == Known ? LobbyStage.Searching : LobbyStage.Ready, "no such match");
        public void Leave() => (Stage, Channel, Foe, Gone) = (LobbyStage.Ready, null, null, false);
        public void Dispose() { }

        // Somebody comes in: as a guest with his team, or as the host of a match of two minutes.
        public void Enter(Lineup side, bool host)
        {
            (Stage, Channel, team) = (LobbyStage.Together, Wan.End(0), side);
            Start(host);
        }

        public void Start(bool host) => Foe = host ? new Netplay(Wan.End(1), new MatchSetup(8, team!, Lineup.Of(1), 60, false, 2, 2)) : new Netplay(Wan.End(1), guest: team);

        public void Tick()
        {
            if (Stage == LobbyStage.SigningIn) Stage = LobbyStage.Ready;
            Wan.Now++;
            Foe?.Advance(hands.Next());
        }
    }

    private void Networked()
    {
        GD.Print("Online");
        var room = new Room();
        var online = Game.online;
        online.Reach = () => room;
        void Press(Key k) => Game.menu.Input(k, JoyButton.Invalid);
        void Point(string row) { for (int i = 0; i == 0 || Game.menu.RowName != row; i++) Game.menu.Hover(i); }
        // Real time outside a match, until something has happened.
        bool Wait(Func<bool> done, int ticks = 600)
        {
            for (int i = 0; i < ticks && !done(); i++)
            {
                online.Tick();
                Game.menu.Refresh();
            }
            return done();
        }

        // We open a match and somebody comes in.
        Game.fixture.Teams[0] = Lineup.Of(2);
        Game.Enter(Game.Stage.Menu);
        Press(Key.E);
        Check(Game.menu.Now == Menu.Page.Online && Game.menu.RowName == "Open a match", "the menu leads to online play");
        Press(Key.Enter);
        Check(Wait(() => online.Waiting) && online.Code.Length == Online.Length, $"a match is open under a code: {online.Code}. {online.Status}");
        Press(Key.Escape);
        Check(!online.Busy && Game.menu.Now == Menu.Page.Online, "it can be called off");
        Press(Key.Enter);
        Wait(() => online.Waiting);
        room.Enter(Lineup.Of(2), host: false);
        Check(Wait(() => Game.stage == Game.Stage.Live) && Game.playing.Seat == 0, "the match begins when the other one is there");
        Check(!Game.playing.Club(0).Shirt.IsEqualApprox(Game.playing.Club(1).Shirt) && Game.playing.Club(0).Name == Game.playing.Club(1).Name, "visitors of the same club wear other colours");
        Correct(room);

        // His line dies. The match waits, then the computer plays on for him.
        var line = online.Line!;
        room.Wan.Cut = true;
        Drive(100);
        Check(line.Waiting && Game.hud.Notice.StartsWith("Waiting"), $"a dead line stops the match: {Game.hud.Notice}");
        Drive(800);
        int tick = Game.match.Tick;
        Drive(200);
        Check(line.Link == Link.Lost && Game.match.Tick == tick + 200 && Game.hud.Notice.Contains("left"), $"then the computer takes over: {Game.hud.Notice}");
        Game.Enter(Game.Stage.Paused);
        Drive(10);
        Check(Game.match.Tick == tick + 210, "the menu does not stop an online match");
        Point("Leave match");
        Press(Key.Enter);
        Check(online.Line != null && Game.menu.Now == Menu.Page.Ask, "leaving is asked about first");
        Point("Leave");
        Press(Key.Enter);
        Check(Game.stage == Game.Stage.Menu && Game.menu.Now == Menu.Page.Online && online.Line == null, "and leaving leads back to the menu");
        room.Wan.Cut = false;

        // We join somebody else's match, by a code typed first wrong and then right.
        foreach (string code in new[] { "BBBBB", Room.Known })
        {
            Point("Open a match");
            Press(Key.Down);
            Check(Game.menu.RowName == "Code", $"the code lies below: {Game.menu.RowName}");
            Press(Key.Enter);
            Check(Game.menu.Typing, "the code is typed into its row");
            foreach (char c in code) Press((Key)c);
            Press(Key.Enter);
            Wait(() => !online.Busy || room.Stage == LobbyStage.Searching);
            if (code != Room.Known) Check(!online.Busy && online.Status.StartsWith("No open match"), $"a wrong code: {online.Status}");
        }
        Check(!Game.menu.Paste("no code") && online.Busy, "nothing else than a code can be pasted");
        room.Enter(Lineup.Of(0), host: true);
        Check(Wait(() => Game.stage == Game.Stage.Live) && Game.playing is { Seat: 1, Teams: [_, { Club: 2 }] }, "we are the visitors with our own team");
        // The first player's keys move the visitors.
        line = online.Line!;
        while (Game.match.State != Phase.Play || Game.match.Carrier >= 0 && Game.match.Carrier < 11) Drive(1, default(Command));
        int me = Game.match.Selected[1];
        Hold(Game.home, [Button.Left, Button.Sprint]);
        for (int i = 0; i < 90 && Game.match.Selected[1] == me; i++) Drive(1, Game.home.Read(false, Game.match));
        Check(Game.match.Players[Game.match.Selected[1]].Velocity.X < -3, $"our keys steer them: {Game.match.Players[Game.match.Selected[1]].Velocity.X:F1} m/s");
        Hold(Game.home, []);

        // To the last whistle, and once more.
        Game.tape.Foresight.Blind = true;
        for (int i = 0; i < 60000 && Game.stage != Game.Stage.Result; i++) Drive(1, null, i % 60 == 0);
        Check(Game.stage == Game.Stage.Result && line.Link == Link.Playing && line.Settled!.State == Phase.Finished,
            $"both reach the end, {line.Settled!.Teams[0].Goals} - {line.Settled.Teams[1].Goals}, after {line.Rollbacks} corrections");
        Check(Game.menu.RowName == "Play again", "the two can play again");
        Press(Key.Enter);
        Check(online.Busy && !Wait(() => !online.Busy, 300), $"whoever asks first waits: {online.Status}");
        room.Start(host: true);
        Check(Wait(() => Game.stage == Game.Stage.Live) && online.Line != line && Game.match.Tick == 0, "and then a new match begins");
        // He leaves the lobby but says nothing.
        room.Foe = null;
        room.Gone = true;
        Drive(200);
        Check(online.Line!.Link == Link.Lost, "whoever has left the lobby is not waited for");
        online.Leave();
        Game.Prepare();
        Game.Enter(Game.Stage.Menu);
        online.Close();
    }

    private readonly Monkey thumbs = new(9);

    // Real time in a match, with random buttons unless given others.
    private void Drive(int ticks, Command? order = null, bool draw = true)
    {
        for (int i = 0; i < ticks; i++)
        {
            Game.online.Tick();
            Game.Advance(Game.online.Line!, order ?? thumbs.Next());
            if (draw && i % 2 == 0) Game.Picture(1 / 60f, 0);
        }
    }

    // However often the match corrects itself: what is on the tape in the end is what a match without corrections would have left there, and
    // nobody jumps on the screen while it happens.
    private void Correct(Room room)
    {
        var line = Game.online.Line!;
        var orders = new List<(Command?, Command?)> { default };
        var follow = line.Played!;
        line.Played = (h, a) =>
        {
            if (orders.Count > Game.match.Tick) orders.RemoveRange(Game.match.Tick, orders.Count - Game.match.Tick);
            orders.Add((h, a));
            follow(h, a);
        };
        const int Ticks = 1300;
        var before = new Vector3[Tape.People + 1];
        double worst = 0, spent = 0, longest = 0;
        int leaps = 0, live = 0, ballLeaps = 0;
        var clock = new Stopwatch();
        while (Game.match.Tick < Ticks)
        {
            Game.online.Tick();
            var command = thumbs.Next();
            clock.Restart();
            Game.Advance(line, command);
            double ms = clock.Elapsed.TotalMilliseconds;
            spent += ms;
            longest = Math.Max(longest, Game.match.Tick > 60 ? ms : 0);
            if (room.Wan.Now % 2 != 0) continue;
            Game.Picture(1 / 60f, 0);
            live = Game.match.State == Phase.Play && Game.director.Now == Director.View.Play ? live + 1 : 0;
            for (int i = 0; i <= Tape.People; i++)
            {
                var at = i < Tape.People ? People[i].Position : Game.cast.Ball;
                double way = at.DistanceTo(before[i]);
                before[i] = at;
                if (live < 30) continue;
                // 9.5 m/s is the fastest a man runs, 38 m/s the hardest shot.
                if (i < Tape.People) { worst = Math.Max(worst, way); if (way > .24) leaps++; }
                else if (way > .75) ballLeaps++;
            }
        }
        GD.Print($"  {line.Rollbacks} corrections of {line.Replayed / (double)line.Rollbacks:F1} ticks, {line.Trip * 1000:F0} ms there and back, a tick takes {spent / Ticks:F2} ms and at most {longest:F1}");
        Check(line.Rollbacks > 50 && line.Link == Link.Playing, "the match corrects itself often");
        Check(leaps == 0 && ballLeaps < 6, $"nobody jumps in the picture ({worst * 100:F0} cm at most between two), and the ball {ballLeaps} times");
        // The same match in one go.
        var shown = Game.tape;
        int known = line.Settled!.Tick;
        var again = line.Setup.Kickoff();
        var clean = new Tape();
        Game.cast.Dress(Game.playing);
        clean.Load(again, People);
        int wrong = 0, first = 0;
        for (int t = 1; t <= known; t++)
        {
            again.Step(orders[t].Item1, orders[t].Item2);
            clean.Record(orders[t].Item1, orders[t].Item2);
        }
        for (int t = 1; t <= known - Tape.Lag; t++)
        {
            var (a, b) = (shown.Read(t + Tape.Lag + 1).A, clean.Read(t + Tape.Lag + 1).A);
            if (a.Ball.P == b.Ball.P && a.Ball.H == b.Ball.H && a.Bodies.AsSpan().SequenceEqual(b.Bodies)) continue;
            if (wrong++ == 0) first = t;
        }
        Check(again.Checksum() == line.Settled.Checksum(), "the orders on record give the same match");
        Check(wrong == 0, $"the tape holds what really happened ({wrong} of {known - Tape.Lag} pictures differ, the first at {first})");
    }
}
