using Godot;
using FootballSim;
using System;
using System.Linq;

// The menus, driven by real input, and the colours of everything that is drawn over the picture.
internal sealed partial class Scenarios
{
    private const string Kept = "user://scenario.cfg";
    private Menu menu = null!;
    private Settings kept = null!;
    private Fixture chosen = null!;
    private Controls first = null!, second = null!;

    private static bool Saved() => FileAccess.FileExists(Kept);
    private static void Forget() { if (Saved()) DirAccess.RemoveAbsolute(Kept); }
    private void Pad(JoyButton b) => menu.Input(Key.None, b);
    private void Press(Key k) => menu.Input(k, JoyButton.Invalid);
    private void Point(string row) { for (int i = 0; i == 0 || menu.RowName != row; i++) menu.Hover(i); }

    private void Menus()
    {
        GD.Print("Menus");
        (first, second) = (new Controls(false), new Controls(true));
        kept = new Settings(first, second) { Path = Kept };
        chosen = new Fixture();
        var layer = new CanvasLayer();
        Game.AddChild(layer);
        menu = new Menu(layer, chosen, kept, new Online(chosen));
        Forget();
        Homes();
        ChangeSquads();
        Pauses();
        ChangeSettings();
        ChangeKeys();
        Remembers();
        Asks();
        Forget();
        layer.QueueFree();

        // The menu and the scenes before a match are drawn, with people in them who have not been seen before.
        Game.Enter(Game.Stage.Menu);
        Game.Picture(0, 0);
        Check(Game.cast.People[Game.fixture.Captain(0)].Shown && !Game.cast.People[20].Shown && !Game.cast.People[1].Shown, "the captain of the player's club has the first page to himself");
        Game.menu.Enter(Menu.Page.Setup);
        Game.Picture(0, 0);
        bool stands = Game.camera.Position.Y > 1 && Game.cast.People[Game.fixture.Captain(0)].Shown && !Game.cast.People[1].Shown;
        Game.Enter(Game.Stage.Intro);
        for (Game.StageTime = 0; Game.StageTime < Parade.Length - .1; Game.StageTime += .5)
        {
            Game.Picture(.5f, 0);
            stands &= Game.camera.Position.Y > 1;
        }
        Check(stands && Game.cast.People[24].Shown, "the menu and the opening scenes are drawn");

        // A match that fails ends in the menu with a word about it, and the next one can begin.
        Game.Enter(Game.Stage.Live);
        Game.Pause("The controller has lost its connection");
        Check(Game.stage == Game.Stage.Paused && Game.menu.Notice != "", "a lost controller pauses the match and says why");
        Game.Recover(new InvalidOperationException("a test of what happens when the game fails"));
        Check(Game.Errors!.Seen.TryDequeue(out string? logged) && logged.Contains("a test of what happens") && Game.Errors.Seen.IsEmpty, "a failure is written to the log");
        Check(Game.stage == Game.Stage.Menu && Game.menu.Notice.Contains("went wrong"), "a failure leads back to the menu");
    }

    private void Homes()
    {
        bool started = false;
        menu.Start = () => started = true;
        menu.Open(Menu.Page.Home);
        Pad(JoyButton.A);
        Check(menu.Now == Menu.Page.Setup && menu.RowName == "Kick off" && !started, "the first page leads to the match");
        Pad(JoyButton.A);
        Check(started, "which begins with the second press");
        Press(Key.Up);
        Check(menu.RowName is "Home team" or "Away team", $"up from kick off lead the teams: {menu.RowName}");
        // Each choice with either of the two, and back again.
        (string Row, Menu.Page Page, string Way)[] tiles = [("Kick off", Menu.Page.Setup, ""), ("My team", Menu.Page.Squad, "D"), ("Play online", Menu.Page.Online, "DL"), ("Settings", Menu.Page.Settings, "DR")];
        foreach (var (row, page, way) in tiles)
            foreach (bool pad in new[] { true, false })
            {
                menu.Open(Menu.Page.Home);
                // Down, left or right from the first tile, and no press more than that.
                foreach (char to in way) if (pad) Pad(to == 'D' ? JoyButton.DpadDown : to == 'L' ? JoyButton.DpadLeft : JoyButton.DpadRight); else Press(to == 'D' ? Key.Down : to == 'L' ? Key.Left : Key.Right);
                Check(menu.RowName == row, $"{way.Length} presses lead to {row}: {menu.RowName}");
                if (pad) Pad(JoyButton.A); else Press(Key.Enter);
                bool there = menu.Now == page;
                if (pad) Pad(JoyButton.B); else Press(Key.Escape);
                Check(there && menu.Now == Menu.Page.Home, $"{row} opens and closes with {(pad ? "a pad" : "the keyboard")}");
            }
        Check(menu.Rows == 4, "the first page offers a match, one online, the team and the settings");
        // The main pages lie side by side: once round with a pad, and back with the keyboard. A page further in is none of them.
        menu.Open(Menu.Page.Home);
        Menu.Page[] beside = [Menu.Page.Setup, Menu.Page.Online, Menu.Page.Squad, Menu.Page.Settings, Menu.Page.Home];
        bool round = true;
        foreach (var page in beside) { Pad(JoyButton.RightShoulder); round &= menu.Now == page; }
        Pad(JoyButton.LeftShoulder);
        round &= menu.Now == Menu.Page.Settings;
        Press(Key.Escape);
        foreach (var page in beside) { round &= menu.Now != page; Press(Key.Tab); round &= menu.Now == page; }
        Check(round, "one button leads from each main page to the next and round to the first");
        menu.Enter(Menu.Page.Settings);
        menu.Enter(Menu.Page.Keys);
        Press(Key.Tab);
        Check(menu.Now == Menu.Page.Keys, "but not away from a page further in");
        // Whatever can be reached with a mouse can be reached with the arrows.
        foreach (var page in new[] { Menu.Page.Home, Menu.Page.Setup, Menu.Page.Online, Menu.Page.Squad, Menu.Page.Settings, Menu.Page.Keys, Menu.Page.Pause, Menu.Page.Result })
        {
            menu.Open(page);
            int rows = menu.Rows, tried = 0;
            var seen = new System.Collections.Generic.HashSet<int> { menu.Cursor };
            while (tried < seen.Count)
            {
                int from = seen.ElementAt(tried++);
                foreach (var key in new[] { Key.Up, Key.Down, Key.Left, Key.Right })
                {
                    menu.Hover(from);
                    if (key is Key.Left or Key.Right && menu.Row!.Turn != null) continue;
                    Press(key);
                    seen.Add(menu.Cursor);
                }
            }
            Check(seen.Count == rows, $"{page}: the arrows reach {seen.Count} of {rows} rows");
        }
        Forget();
    }

    // Once with a pad and once with the keyboard: two players change places, and a role changes.
    private void ChangeSquads()
    {
        foreach (bool pad in new[] { true, false })
        {
            void Choose() { if (pad) Pad(JoyButton.A); else Press(Key.Enter); }
            menu.Open(Menu.Page.Setup);
            Point(pad ? "Home team" : "Away team");
            int side = pad ? 0 : 1;
            var (before, by) = (chosen.Teams[side], pad ? "a pad" : "the keyboard");
            Choose();
            Check(menu.Now == Menu.Page.Squad, $"the team opens with {by}");
            Point("Place 9");
            Choose();
            Point("Place 10");
            Choose();
            var after = chosen.Teams[side];
            Check(after.Players[8] == before.Players[9] && after.Players[9] == before.Players[8], $"two players change places with {by}");
            var role = after.Roles[9];
            if (pad) Pad(JoyButton.X); else Press(Key.R);
            Check(chosen.Teams[side].Roles[9] != role, $"a role changes with {by}");
            // Somebody of the bench for one of the eleven, and nobody but a goalkeeper for the goalkeeper.
            Point("Place 4");
            Choose();
            Point("Bench 2");
            Choose();
            Check(chosen.Teams[side].Players[3].Number == 13 && chosen.Teams[side].Official, $"a substitute takes a place with {by}");
            Point("Bench 3");
            Choose();
            Point("Place 1");
            Choose();
            Check(chosen.Teams[side].Players[0].Keeper && menu.Notice.Contains("goalkeeper"), "a field player is not put in goal");
            Point("Formation");
            if (pad) Pad(JoyButton.DpadRight); else Press(Key.Right);
            Check(chosen.Teams[side].Shape != after.Shape && chosen.Teams[side].Official, $"another formation with {by}, with the same men");
            Point("Plan");
            var plan = chosen.Teams[side].Plan;
            if (pad) Pad(JoyButton.DpadRight); else Press(Key.Right);
            Check(chosen.Teams[side].Plan != plan, $"another plan with {by}");
            int rating = chosen.Teams[side].Rating;
            Point("Best eleven");
            Choose();
            Check(chosen.Teams[side].Rating >= rating && chosen.Teams[side].Official, "the best eleven is at least as good as any other");
            Point("Usual line-up");
            Choose();
            Check(chosen.Teams[side].Equals(Lineup.Of(chosen.Teams[side].Club)), "and the usual one comes back");
            if (pad) Pad(JoyButton.B); else Press(Key.Escape);
            Check(menu.Now == Menu.Page.Setup, $"and back with {by}");
        }
    }

    private void Pauses()
    {
        bool resumed = false;
        menu.Resume = () => resumed = true;
        menu.Open(Menu.Page.Pause);
        Point("Settings");
        Pad(JoyButton.A);
        Check(menu.Now == Menu.Page.Settings, "settings open from pause");
        Pad(JoyButton.B);
        Check(menu.Now == Menu.Page.Pause && !resumed, "B goes back one page");
        Pad(JoyButton.B);
        Check(resumed && !Saved(), "B resumes from pause, and looking around saves nothing");
    }

    // During a match the page for the team gives orders, which the match obeys once it goes on, and shows at once what they will come to.
    private void Orders()
    {
        GD.Print("Orders");
        foreach (bool pad in new[] { true, false })
        {
            Game.fixture.Send(0, Lineup.Of(0));
            Game.Prepare(4);
            Game.Enter(Game.Stage.Live);
            var m = Game.match;
            var menu = Game.menu;
            void Go(string row) { for (int i = 0; i == 0 || menu.RowName != row; i++) menu.Hover(i); }
            void Choose(string row) { Go(row); if (pad) menu.Input(Key.None, JoyButton.A); else menu.Input(Key.Enter, JoyButton.Invalid); }
            void Right(string row) { Go(row); if (pad) menu.Input(Key.None, JoyButton.DpadRight); else menu.Input(Key.Right, JoyButton.Invalid); }
            while (m.State != Phase.Play || m.Tick < 700) Game.Step(new Command(), null);
            Game.Enter(Game.Stage.Paused);
            Choose("Team and tactics");
            Check(menu.Now == Menu.Page.Squad, "the team is one step away from the pause page");
            var (shape, bold) = (m.Formation(0), m.Mentality(0));
            Right("Formation");
            Right("Mentality");
            Right("Plan");
            var plan = m.Strategy(0);
            Choose("Place 10");
            Choose("Place 9");
            Choose("Place 8");
            Choose("Bench 4");
            int comes = m.Lineup(0).Bench[3].Number;
            Check(m.Formation(0) == shape && menu.Notice.Contains("comes on"), $"nothing changes while the match stands still: {menu.Notice}");
            menu.GoBack();
            menu.GoBack();
            Check(Game.stage == Game.Stage.Live, "and two steps lead back to it");
            for (int i = 0; i < 12; i++) Game.Step(new Command(), null);
            Check(m.Formation(0) != shape && m.Mentality(0) == bold + 1 && m.Strategy(0) != plan && m.Waiting(0).Length == 1, $"then the side plays {m.Formation(0)}, bolder and by another plan, and one waits to come on");
            for (int i = 0; i < 120 * 400 && m.ChangesMade(0) == 0; i++)
            {
                Game.Step(new Command(), null);
                if (i % 60 == 0) Game.Picture(1 / 60f, 0);
            }
            Game.Picture(1 / 60f, 0);
            int man = Array.FindIndex(m.Players, 0, 11, p => p.Who.Number == comes);
            Check(m.ChangesMade(0) == 1 && man >= 0 && Game.playing.Number(man) == comes, "he comes on when the ball is out of play, with his own number and name");
        }
        Game.fixture.Send(0, Lineup.Of(0));
        Game.Enter(Game.Stage.Menu);
    }

    private void ChangeSettings()
    {
        menu.Open(Menu.Page.Settings);
        Check(kept.Groups.SelectMany(g => g.Settings).All(s => s.Help != ""), "every setting is explained");
        Point("Camera shake");
        Pad(JoyButton.A);
        var fresh = new Settings(first, second) { Path = Kept };
        fresh.Load();
        Check(!kept.Shake.On && !fresh.Shake.On, "the shake of the camera can be turned off, and stays off");
        Forget();
        Point("Crowd");
        kept.Crowd.Value = 10;
        Pad(JoyButton.DpadRight);
        Check(menu.RowName == "Crowd" && !Saved(), "a level at its limit saves nothing");
        Pad(JoyButton.DpadLeft);
        Check(Mathf.IsEqualApprox(kept.Crowd.Share, .9f) && Saved(), "a changed level is saved");
        Point("Restore defaults");
        Pad(JoyButton.A);
        fresh.Load();
        Check(kept.Shake.On && kept.Crowd.Value == 8 && fresh.Shake.On && fresh.Crowd.Value == 8, "everything can be put back to its beginning");
        Point("Credits and licences");
        Pad(JoyButton.A);
        Check(menu.Now == Menu.Page.Credits, "the credits open from the settings");
        Pad(JoyButton.B);
        Check(menu.Now == Menu.Page.Settings, "and lead back to them");
        Forget();
    }

    private void ChangeKeys()
    {
        Point("Controls");
        Pad(JoyButton.A);
        Check(menu.Now == Menu.Page.Keys, "the keys have a page of their own");
        Point("Shoot / standing tackle");
        Pad(JoyButton.A);
        Press(Key.K);
        Check(menu.Listening && menu.Notice.Contains("player 1, pass") && !Saved(), $"a key in use is refused: {menu.Notice}");
        Press(Key.Kp6);
        Check(menu.Listening && menu.Notice.Contains("player 2, shoot"), $"also one of the other side: {menu.Notice}");
        Press(Key.Escape);
        Check(!menu.Listening && menu.Now == Menu.Page.Keys, "Escape only cancels the rebinding");
        Pad(JoyButton.A);
        Press(Key.V);
        Check(first.Bindings[(int)Button.Shoot] == Key.V && Saved(), "a free key is bound and saved");
        var (freshHome, freshAway) = (new Controls(false), new Controls(true));
        new Settings(freshHome, freshAway) { Path = Kept }.Load();
        Check(freshHome.Bindings.SequenceEqual(first.Bindings) && freshAway.Bindings.SequenceEqual(second.Bindings), "keys load again");
        Check(Prompts.Of("LB+B", first) == "U+V" && Prompts.Of("L", first) == "WASD" && Prompts.Of("L", second) == "Arrows", $"hints name the keys that are in use: {Prompts.Of("LB+B", first)}, {Prompts.Of("L", first)}, {Prompts.Of("LT / RT", second)}");
        Forget();
    }

    // The chosen match comes back the next time, and a damaged file does no harm.
    private void Remembers()
    {
        var match = new Fixture { TwoPlayers = true, Half = 3, Level = 0, Hour = 1 };
        // A club that does not play today was changed before.
        var before = Lineup.Of(1).Swap(2, 5);
        match.Send(0, before);
        kept.Remember(match);
        var team = Lineup.Of(2, Shape.ThreeFiveTwo).Swap(3, 9).Swap(1, 9);
        match.Send(0, team.With(9, Roles.Of(Positions.Line(team.Position(9)))[^1]));
        match.Send(1, Lineup.Of(3));
        Check(match.Known(1) == before, "another club, and the one before is still as it was changed");
        kept.Remember(match);
        var (recalled, fresh) = (new Fixture(), new Settings(first, second) { Path = Kept });
        fresh.Load();
        fresh.Recall(recalled);
        Check(recalled.Teams[0].Equals(match.Teams[0]) && recalled.Teams[1].Equals(match.Teams[1]) && recalled.Known(1).Equals(before) && (recalled.TwoPlayers, recalled.Half, recalled.Level, recalled.Hour) == (true, 3, 0, 1),
            "the kind of match and the line-up of every club are remembered");
        using (var damaged = FileAccess.Open(Kept, FileAccess.ModeFlags.Write))
            damaged.StoreString("[game]\nquality=77\nassist=-3\ncrowd=9.0\n[match]\nhalf=\"x\"\nlevel=99\nhome=12\n[HBR]\nshape=-1\nplayers=PackedInt32Array(40, 3, 3)\nroles=PackedInt32Array(-1, 500)\n");
        fresh = new Settings(first, second) { Path = Kept };
        fresh.Load();
        fresh.Recall(recalled = new Fixture());
        Check(fresh.Quality.Value is >= 0 and < 3 && fresh.Assist.Value == 0 && fresh.Crowd.Share == 1 && recalled.Teams[0].Club == 0 && recalled.Level == 2 && recalled.Half is >= 0 and < 4, "a damaged settings file does no harm");
        Forget();
    }

    private void Asks()
    {
        bool closed = false, left = false;
        (menu.Close, menu.Quit) = (() => closed = true, () => left = true);
        menu.Open(Menu.Page.Home);
        Pad(JoyButton.B);
        Check(!closed && menu.Now == Menu.Page.Ask && menu.RowName == "Stay", "the game asks before it closes, and the first answer is to stay");
        Pad(JoyButton.A);
        Check(!closed && menu.Now == Menu.Page.Home, "staying leads back");
        Press(Key.Escape);
        Point("Quit the game");
        Press(Key.Enter);
        Check(closed, "the game can be left from its menu");
        menu.Open(Menu.Page.Pause);
        Point("Leave match");
        Press(Key.Enter);
        Press(Key.Escape);
        Check(!left && menu.Now == Menu.Page.Pause, "a match is not left by accident");
        Point("Leave match");
        Press(Key.Enter);
        Point("Leave");
        Press(Key.Enter);
        Check(left, "but it can be left");
    }

    // Text can be read, and teams, marks and signs can be told apart, whatever colours somebody sees.
    private void Colours()
    {
        GD.Print("Colours");
        (string Name, Color Ink, Color On)[] texts =
        [
            ("text on a sheet", Palette.Ink, Palette.Paper), ("text on the page", Palette.Ink, Palette.Ground), ("quiet text on a sheet", Palette.Quiet, Palette.Paper), ("quiet text on the page", Palette.Quiet, Palette.Ground),
            ("text on ink", Palette.Paper, Palette.Ink), ("what is good", Palette.Good, Palette.Paper), ("what is bad", Palette.Bad, Palette.Paper), ("both on the page", Palette.Good, Palette.Ground),
            ("and on the page", Palette.Bad, Palette.Ground), ("a notice", Palette.Ink, Palette.Amber), ("a warning on ink", Palette.Amber, Palette.Ink),
            ("what is chosen", Palette.Lime, Palette.Navy), ("quiet text beside it", Palette.Pale, Palette.Navy), ("the main button", Palette.Ink, Palette.Lime), ("text on a panel", Palette.Paper, Palette.Slate),
            ("quiet text on a panel", Palette.Pale, Palette.Slate), ("lime on a panel", Palette.Lime, Palette.Slate), ("a warning on a panel", Palette.Amber, Palette.Slate), ("a heading", Palette.Paper, Palette.Head),
            ("text over the match", Palette.Paper, Palette.Night), ("quiet text over the match", Palette.Pale, Palette.Night), ("a position on a card", Palette.Paper, Palette.Rail)
        ];
        foreach (var (name, ink, on) in texts) Check(Palette.Contrast(ink, on) >= 4.5f, $"{name}: contrast {Palette.Contrast(ink, on):F1}");
        Check(Palette.Apart(Palette.Good, Palette.Bad) >= .2f, $"good and bad are {Palette.Apart(Palette.Good, Palette.Bad):F2} apart");
        Check(Palette.Apart(Palette.Lime, Palette.Amber) >= .2f, $"and on dark {Palette.Apart(Palette.Lime, Palette.Amber):F2}");
        Check(Palette.Apart(Palette.Yellow, Palette.Red) >= .2f, $"the two cards are {Palette.Apart(Palette.Yellow, Palette.Red):F2} apart");
        Check(Palette.Apart(Palette.Markers[0], Palette.Markers[1]) >= Club.Alike, $"the markers of two players are {Palette.Apart(Palette.Markers[0], Palette.Markers[1]):F2} apart");
        foreach (var club in Club.All) Check(Palette.Contrast(club.Print, club.Shirt) >= 4.5f, $"the name of {club.Name} on its shirt: contrast {Palette.Contrast(club.Print, club.Shirt):F1}");
        for (int home = 0; home < Club.All.Length; home++)
            for (int away = 0; away < Club.All.Length; away++)
            {
                var match = new Fixture();
                (match.Teams[0], match.Teams[1]) = (Lineup.Of(home), Lineup.Of(away));
                Color a = match.Club(0).Shirt, b = match.Club(1).Shirt;
                float teams = Palette.Apart(a, b), keepers = 1;
                for (int side = 0; side < 2; side++)
                    foreach (var other in new[] { a, b, Club.Official }) keepers = Mathf.Min(keepers, Palette.Apart(match.Keeper(side), other));
                Check(teams >= Club.Alike && keepers >= .1f, $"{match.Club(0).Name} against {match.Club(1).Name}: shirts {teams:F2} apart, goalkeepers {keepers:F2} from everybody else");
            }
    }
}
