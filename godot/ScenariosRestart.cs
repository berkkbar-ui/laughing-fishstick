using Godot;
using FootballSim;
using System;
using System.Linq;

// What a player has changed about a club is there again when the game has been closed and started anew. So this scenario really starts the game, three
// times, headless and one after the other, each time with the same file of settings, and every sitting goes through the menus with the keys.
internal sealed partial class Scenarios
{
    private const string Profile = "sittings";

    private void Restarts()
    {
        if (Game.Option("--sitting") is string sitting)
        {
            GD.Print($"Sitting {sitting}");
            Action[] sittings = [EditOnline, EditOffline, FindBoth];
            sittings[int.Parse(sitting) - 1]();
            return;
        }
        GD.Print("Restarts");
        string file = $"user://{Profile}.cfg";
        if (FileAccess.FileExists(file)) DirAccess.RemoveAbsolute(file);
        string[] whose = OS.HasFeature("editor") ? ["--headless", "--path", ProjectSettings.GlobalizePath("res://")] : ["--headless"];
        for (int n = 1; n <= 3; n++)
        {
            var output = new Godot.Collections.Array();
            int code = OS.Execute(OS.GetExecutablePath(), [.. whose, "--", $"--scenarios={nameof(Restarts)}", $"--sitting={n}", $"--profile={Profile}"], output, readStderr: true);
            string said = string.Concat(output.Select(o => o.AsString()));
            foreach (string line in said.Split('\n').Where(l => l.StartsWith("  ok") || l.Contains("FAIL") || l.Contains("ERROR"))) GD.Print("  " + line);
            Check(code == 0 && said.Contains("SCENARIOS PASSED"), $"sitting {n} ends with code {code}");
        }
        DirAccess.RemoveAbsolute(file);
    }

    // Two men change places and one of them gets another role.
    private static Lineup Edited(int club, int first, int second)
    {
        var team = Lineup.Of(club).Swap(first, second);
        var roles = Roles.Of(Positions.Line(team.Position(second)));
        return team.With(second, roles[(roles.IndexOf(team.Roles[second]) + 1) % roles.Length]);
    }

    private void Hit(Key key, int times = 1) { for (int i = 0; i < times; i++) Game.menu.Input(key, JoyButton.Invalid); }
    private void Go(string row) { for (int i = 0; i == 0 || Game.menu.RowName != row; i++) Game.menu.Hover(i); }

    // The same with the keys, on the squad page, and back from it.
    private void Edit(string row, int first, int second)
    {
        Go(row);
        Hit(Key.Enter);
        Hit(Key.Down, first);
        Hit(Key.Enter);
        Hit(Key.Down, second - first);
        Hit(Key.Enter);
        Hit(Key.Right);
        Hit(Key.Escape);
    }

    private void Choose(string row, int club, int side = 0)
    {
        Go(row);
        for (int i = 0; i < Club.All.Length && Game.fixture.Teams[side].Club != club; i++) Hit(Key.Right);
    }

    // Opens a match, waits for the friend and leaves both in the room.
    private void Meet()
    {
        Game.online.Reach = () => new Lobby(foe.Service.Player("we", foe.Wan.End(0)));
        Game.menu.Open(Menu.Page.Home);
        Go("Play online");
        Hit(Key.Enter, 2);
        Pass(() => Game.online.Waiting);
        foe.Lobby.Join(Game.online.Code);
        Pass(() => foe.Room?.Theirs != null && Game.online.Room?.Theirs != null);
    }

    private bool Pass(Func<bool> done)
    {
        for (int i = 0; i < 1200 && !done(); i++)
        {
            Both();
            Game.menu.Refresh();
        }
        return done();
    }

    // Out of the match by the pause page, as a player goes.
    private void GoHome()
    {
        Game.Enter(Game.Stage.Paused);
        Go("Leave match");
        Hit(Key.Enter);
        Go("Leave");
        Hit(Key.Enter);
        Check(Game.stage == Game.Stage.Menu && Game.menu.Now == Menu.Page.Home, "the match is left, and the game closed");
    }

    // The first time: a club is changed in the break before an online match, which is played.
    private void EditOnline()
    {
        Check(Game.fixture.Teams[0].Equals(Lineup.Of(0)), "a new player begins with a club as it comes");
        Meet();
        Choose("Club", 3);
        Edit("Squad", 8, 9);
        Check(Game.fixture.Teams[0].Equals(Edited(3, 8, 9)) && Pass(() => foe.Room!.Theirs!.Equals(Edited(3, 8, 9))), "Rovers are changed in the break");
        foe.Ready = true;
        Go("Ready");
        Hit(Key.Enter);
        Check(Pass(() => Game.stage == Game.Stage.Live), "and the match begins");
        Drive(600, draw: false);
        Check(Game.match.Tick > 400 && Game.online.Line!.Setup.Home.Equals(Edited(3, 8, 9)), "with them");
        GoHome();
        Game.online.Close();
    }

    // The second time: they are there at Kick Off. Another club takes their place and is changed too, and that match is played.
    private void EditOffline()
    {
        Hit(Key.Enter);
        Check(Game.menu.Now == Menu.Page.Setup && Game.fixture.Teams[0].Equals(Edited(3, 8, 9)), "at Kick Off Rovers are as they were left online");
        Hit(Key.Enter);
        Check(Game.stage == Game.Stage.Intro && Game.playing.Teams[0].Equals(Edited(3, 8, 9)), "and play like that");
        Game.Enter(Game.Stage.Live);
        GoHome();
        Hit(Key.Enter);
        Choose("Home club", 2);
        Edit("Home squad", 2, 5);
        Check(Game.fixture.Teams[0].Equals(Edited(2, 2, 5)), "Union are changed at Kick Off");
        Go("Kick off");
        Hit(Key.Enter);
        Check(Game.stage == Game.Stage.Intro && Game.playing.Teams[0].Equals(Edited(2, 2, 5)), "and play like that");
        Game.Enter(Game.Stage.Live);
        for (int i = 0; i < 600; i++) Game.Step(default(Command), null);
        GoHome();
    }

    // The third time: online the friend sees both clubs as they were left.
    private void FindBoth()
    {
        Meet();
        Check(foe.Room!.Theirs!.Equals(Edited(2, 2, 5)), "online Union are as they were left at Kick Off");
        Choose("Club", 3);
        Check(Pass(() => foe.Room!.Theirs!.Equals(Edited(3, 8, 9))), "and Rovers as they were left two starts ago");
        foe.Ready = true;
        Go("Ready");
        Hit(Key.Enter);
        Check(Pass(() => Game.stage == Game.Stage.Live) && Game.online.Line!.Setup.Home.Equals(Edited(3, 8, 9)), "and play like that");
        Game.online.Close();
    }
}
