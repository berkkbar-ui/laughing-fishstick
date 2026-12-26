using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using V = System.Numerics.Vector2;

// A match against somebody on another machine, played through the real menus and the real game. Only the service and the line are made up: the
// opponent sits in this process and presses buttons at random, 75 to 125 ms away, and one packet in twenty is lost. The service takes up to
// half a second over every answer.
internal sealed partial class Scenarios
{
    internal sealed class Opponent
    {
        public readonly Wan Wan = new(9, 6, .05, 5);
        public readonly SlowLobbies Service = new(12, 18, 7);
        public readonly Lobby Lobby;
        public Lineup Team = Lineup.Of(2);
        // Whether he is ready as soon as he sees us.
        public bool Ready;
        private readonly Monkey hands = new(4);
        private Netplay? line;

        public Room? Room { get; private set; }
        public Netplay? Match => line;

        public Opponent()
        {
            Lobby = new(Service.Player("opponent", Wan.End(1)));
            Lobby.SignIn();
        }

        // After a match he comes back to the room.
        public void Again(bool ready) => (line, Room, Ready) = (null, null, ready);

        // He goes without a word to the match.
        public void Leave()
        {
            (line, Room) = (null, null);
            Lobby.Leave();
        }

        // As the host he offers a match of two minutes.
        public void Tick()
        {
            (Wan.Now, Service.Now) = (Wan.Now + 1, Service.Now + 1);
            Lobby.Tick();
            Lobby.Await();
            if (Lobby.Channel == null) (line, Room) = (null, null);
            else if (line == null)
            {
                Room ??= new(Lobby.Channel, Lobby.Hosting, Team, 60, 8);
                Room.Choose(Team, 60);
                Room.Say(Ready);
                Room.Tick();
                line = Room.Match;
            }
            line?.Advance(hands.Next());
        }
    }

    private readonly Opponent foe = new();

    // Once a tick for both.
    private void Both()
    {
        foe.Tick();
        Game.online.Tick();
    }

    private void Networked()
    {
        GD.Print("Online");
        var online = Game.online;
        online.Reach = () => new Lobby(foe.Service.Player("we", foe.Wan.End(0)));
        void Press(Key k) => Game.menu.Input(k, JoyButton.Invalid);
        void Point(string row) { for (int i = 0; i == 0 || Game.menu.RowName != row; i++) Game.menu.Hover(i); }
        // Real time outside a match, until something has happened.
        bool Wait(Func<bool> done, int ticks = 600)
        {
            for (int i = 0; i < ticks && !done(); i++)
            {
                Both();
                Game.menu.Refresh();
            }
            return done();
        }

        // From the first page to a code in three presses.
        Game.fixture.Send(0, Lineup.Of(2));
        var before = Game.fixture.Teams[0];
        Game.Enter(Game.Stage.Menu);
        Press(Key.Down);
        Press(Key.Enter);
        Check(Game.menu.Now == Menu.Page.Online && Game.menu.RowName == "Open a match", "the first page leads to online play");
        Press(Key.Enter);
        Check(Wait(() => online.Waiting) && Game.menu.Now == Menu.Page.Room && online.Code.Length == Online.Length && Game.menu.RowName == "Copy the code", $"three presses open a match under a code: {online.Code}. {online.Status}");
        Press(Key.Escape);
        Check(!online.Busy && Game.menu.Now == Menu.Page.Online, "it can be called off");
        // Several times in haste, while the service has not even answered.
        foreach (int patience in new[] { 1, 20, 45, 70 })
        {
            Press(Key.Enter);
            Wait(() => false, patience);
            Press(Key.Escape);
        }
        Press(Key.Enter);
        Wait(() => online.Waiting);
        Wait(() => false, 200);
        Check(foe.Service.Codes.SequenceEqual([online.Code]) && online.Waiting, $"only the last match can be found: {string.Join(", ", foe.Service.Codes)}");

        // Our friend comes, goes while both edit their squads, and comes again by the same code.
        string code = online.Code;
        bool Has(string row) { for (int i = 0; i < Game.menu.Rows; i++) { Game.menu.Hover(i); if (Game.menu.RowName == row) return true; } return false; }
        // One of a team stands for all of it, its captain, whoever that is after the changes.
        int Standing(int side) => Enumerable.Range(side * 11, 11).Count(i => Game.cast.People[i].Shown);
        for (int visit = 0; visit < 2; visit++)
        {
            Check(!Has("Club") && !Has("Formation") && !Has("Team"), "before he is there nothing about the team can be changed");
            Game.Picture(0, 0);
            Check(Standing(0) == 1 && Standing(1) == 0, "his place is empty");
            foe.Lobby.Join(code);
            Check(Wait(() => online.Room?.Theirs != null && foe.Room?.Theirs != null) && Game.menu.Now == Menu.Page.Room && Game.menu.RowName == "Ready", "both see each other's team");
            Game.Picture(0, 0);
            Check(Standing(0) == 1 && Standing(1) == 1, "a player of each stands in the studio");
            Point("Team");
            Press(Key.Enter);
            Point("Place 9");
            Press(Key.Enter);
            Wait(() => false, 10);
            foe.Team = foe.Team.Swap(2 + visit, 6);
            Point("Place 10");
            Press(Key.Enter);
            Check(Wait(() => foe.Room!.Theirs!.Equals(Game.fixture.Teams[0]) && online.Room!.Theirs!.Equals(foe.Team)) && !Game.fixture.Teams[0].Equals(before), "both edit their squads at once, and each sees what the other does");
            before = Game.fixture.Teams[0];
            if (visit > 0) break;
            foe.Leave();
            Check(Wait(() => online.Waiting) && online.Code == code && online.Trouble.Contains("has left") && Game.menu.Now == Menu.Page.Room, $"when he goes, the match stays open: {online.Trouble}");
            Check(Game.fixture.Teams[0] == before, "and our squad stays as it is");
        }
        Press(Key.Escape);
        Press(Key.Escape);
        Check(Game.menu.Now == Menu.Page.Ask && Game.menu.RowName == "Stay", "nobody leaves his friend by accident");
        Press(Key.Enter);

        // Ready locks the squad. It can be taken back until the other one is ready too.
        Point("Ready");
        Press(Key.Enter);
        Check(Wait(() => foe.Room!.TheyAreReady && Game.menu.RowName == "Edit again") && !Has("Club") && !Has("Team"), "ready locks the squad, and the friend sees it");
        Point("Edit again");
        Press(Key.Enter);
        Check(Wait(() => !foe.Room!.TheyAreReady) && Has("Club"), "it can be taken back");
        Press(Key.Right);
        Check(Wait(() => foe.Room!.Theirs!.Club == 3), "and the friend sees another club at once");
        Point("Club");
        Press(Key.Left);
        Check(Game.fixture.Teams[0] == before, "the first club comes back as it was changed");
        foe.Ready = true;
        Check(Wait(() => online.Room!.TheyAreReady) && !Wait(() => Game.stage != Game.Stage.Menu, 300), "the match waits until both are ready");
        Point("Ready");
        Press(Key.Enter);
        Check(Wait(() => Game.stage == Game.Stage.Live) && Game.playing.Seat == 0, "and then it begins");
        // The first word of the match needs a moment to get there.
        for (int i = 0; i < 120 && foe.Match == null; i++) Drive(1, draw: false);
        Check(foe.Match!.Setup is { } setup && setup.Home.Equals(before) && setup.Away.Equals(foe.Team) && setup.Home.Equals(online.Line!.Setup.Home) && setup.Away.Equals(online.Line.Setup.Away),
            "with the same two squads on both machines, as each has left his");
        Check(!Game.playing.Club(0).Shirt.IsEqualApprox(Game.playing.Club(1).Shirt) && Game.playing.Club(0).Name == Game.playing.Club(1).Name, "visitors of the same club wear other colours");
        Correct(foe.Wan);

        // His line dies. The match waits, then the computer plays on for him.
        var line = online.Line!;
        foe.Wan.Cut = true;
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
        Check(Game.stage == Game.Stage.Menu && Game.menu.Now == Menu.Page.Home && online.Line == null, "and leaving leads back to the menu");
        foe.Wan.Cut = false;
        foe.Leave();
        Wait(() => false, 200);
        Check(!foe.Service.Codes.Any(), "no lobby is left behind");

        // We join our friend's match, by a code typed first wrong and then right, on the keyboard and on a gamepad.
        const string Known = "KRT47";
        (foe.Team, foe.Ready) = (Lineup.Of(0), false);
        void Open()
        {
            foe.Lobby.Open(Known);
            Wait(() => foe.Lobby.Stage == LobbyStage.Waiting);
        }
        void Type(string typed)
        {
            foreach (char c in typed) Press((Key)c);
            Check(Game.menu.RowName == "Join", "whoever types on this page types a code");
            Press(Key.Enter);
        }
        Open();
        Game.menu.Enter(Menu.Page.Online);
        Type("BBBBB");
        Check(Wait(() => !online.Busy) && Game.menu.Now == Menu.Page.Online && online.Trouble.StartsWith("No open match"), $"a wrong code: {online.Trouble}");
        Check(!Game.menu.Paste("no code") && Game.menu.Paste($" {Known.ToLowerInvariant()}\n") && Game.menu.RowName == "Join", "a code can be pasted, and nothing else");
        void Pad(JoyButton b) => Game.menu.Input(Key.None, b);
        Pad(JoyButton.DpadUp);
        Check(Game.menu.RowName == "Code", $"the code lies above: {Game.menu.RowName}");
        Pad(JoyButton.A);
        Pad(JoyButton.DpadUp);
        Pad(JoyButton.DpadDown);
        Pad(JoyButton.A);
        Pad(JoyButton.A);
        Check(Wait(() => online.Room?.Theirs != null) && online.Meeting is { Seat: 1, Teams: [{ Club: 0 }, { Club: 2 }] }, "the code leads to him, and he is at home");
        Check(!Game.menu.Paste(Known), "there is nothing to paste any more");

        // The line dies while the two get ready. Then he closes his match while we look at our squad.
        foe.Wan.Cut = true;
        Check(!Wait(() => !online.Busy, 20 * 120) && Wait(() => !online.Busy, 10 * 120) && Game.menu.Now == Menu.Page.Online && online.Trouble.Contains("cannot be reached"), $"a dead line: {online.Trouble}");
        foe.Wan.Cut = false;
        Type(Known);
        Wait(() => online.Room?.Theirs != null);
        Point("Team");
        Press(Key.Enter);
        Check(Game.menu.Now == Menu.Page.Squad, "the squad can be changed until the last moment");
        foe.Leave();
        Check(Wait(() => !online.Busy) && Game.menu.Now == Menu.Page.Online && online.Trouble.Contains("closed"), $"the friend closes his match: {online.Trouble}");
        Open();
        foe.Ready = true;
        Type(Known);
        Wait(() => online.Room?.Theirs != null);
        Check(Game.menu.RowName == "Ready", "the cursor waits on Ready");
        Pad(JoyButton.Start);
        Check(Wait(() => Game.stage == Game.Stage.Live) && Game.playing is { Seat: 1, Teams: [_, { Club: 2 }] }, "we are the visitors with our own team");
        // The first player's keys move the visitors.
        line = online.Line!;
        while (Game.match.State != Phase.Play || Game.match.Carrier >= 0 && Game.match.Carrier < 11) Drive(1, default(Command));
        int me = Game.match.Selected[1];
        Hold(Game.home, [Button.Left, Button.Sprint]);
        // One and a quarter seconds with the same man: he may have been running the other way, and has to stop first.
        for (int i = 0, held = 0; i < 1200 && held < 150; i++)
        {
            Drive(1, Game.home.Read(false, Game.match));
            held = Game.match.Selected[1] == me ? held + 1 : 0;
            me = Game.match.Selected[1];
        }
        Check(Game.match.Players[me].Velocity.X < -3, $"our keys steer them: {Game.match.Players[me].Velocity.X:F1} m/s");
        Hold(Game.home, []);

        // To the last whistle, and once more.
        Game.tape.Foresight.Blind = true;
        var witness = new Witness(Game);
        for (int i = 0; i < 60000 && Game.stage != Game.Stage.Result; i++)
        {
            Drive(1, Attack(Game.match, 1), i % 60 == 0);
            Game.director.Cue(0);
            witness.Look();
        }
        Check(witness is { Goals: > 0, Wrong: 0, Missing: "" }, $"the replays show the goals: {witness.Told}, after {Game.match.Teams[1].Shots} shots, {Game.match.Teams[1].ShotsOnTarget} on target, in {Game.match.Tick} ticks");
        Check(Game.stage == Game.Stage.Result && line.Link == Link.Playing && line.Settled!.State == Phase.Finished,
            $"both reach the end, {line.Settled!.Teams[0].Goals} - {line.Settled.Teams[1].Goals}, after {line.Rollbacks} corrections");
        Check(Game.menu.RowName == "Rematch" && !online.Invited, "the two can play again");
        foe.Again(false);
        Drive(900, draw: false);
        Check(online.Invited && !online.Gone, "whoever still looks at the result hears that the other one wants to");
        Press(Key.Enter);
        Check(Game.menu.Now == Menu.Page.Room && Wait(() => online.Room?.Theirs != null) && Game.menu.RowName == "Ready" && Has("Team"), "both are back in the room and can change their squads again");
        Point("Ready");
        Press(Key.Enter);
        Check(!Wait(() => !online.Busy, 300), "whoever is ready first waits for the other");
        foe.Ready = true;
        Check(Wait(() => Game.stage == Game.Stage.Live) && online.Line != line && Game.match.Tick == 0, "and then a new match begins");
        // He leaves the lobby but says nothing.
        foe.Leave();
        Drive(200);
        Check(online.Line!.Link == Link.Lost && online.Gone, "whoever has left the lobby is not waited for");
        Game.Enter(Game.Stage.Result);
        Check(Game.menu.RowName == "Main menu" && Game.menu.Rows == 1, "and there is no rematch without him");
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
            Both();
            Game.Advance(Game.online.Line!, order ?? thumbs.Next());
            if (draw && i % 2 == 0) Game.Picture(1 / 60f, 0);
        }
    }

    // Straight to the ball and straight to the goal, a through ball before he is caught, and a shot from 26 metres. That is good for two goals a match.
    private static Command Attack(Match m, int team)
    {
        var me = m.Players[m.Selected[team]];
        if (m.Carrier != me.Id) return new Command { Move = MathGame.Unit(m.Ball.P - me.P), Sprint = true };
        var goal = new V(m.Direction(team) * MathGame.End, m.Tick / 600 % 2 == 0 ? 2.5f : -2.5f);
        var order = new Command { Move = MathGame.Unit(goal - me.P), Sprint = true };
        if (m.Tick % 40 != 0) return order;
        if (MathGame.Dist(goal, me.P) < 26) return order with { Action = Act.Shoot, Power = .65f, Sprint = false };
        bool caught = m.Players.Any(p => p.Team != team && MathGame.Dist(p.P, me.P) < 5);
        return caught ? order with { Action = Act.Through, Power = .4f, Sprint = false } : order;
    }

    // However often the match corrects itself: what is on the tape in the end is what a match without corrections would have left there, and
    // nobody jumps on the screen while it happens.
    private void Correct(Wan wan)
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
            Both();
            var command = thumbs.Next();
            clock.Restart();
            Game.Advance(line, command);
            double ms = clock.Elapsed.TotalMilliseconds;
            spent += ms;
            longest = Math.Max(longest, Game.match.Tick > 60 ? ms : 0);
            if (wan.Now % 2 != 0) continue;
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
