using Godot;
using FootballSim;

// Stills for judging the picture (godot --path godot -- --survey=VIEW:TICK[,VIEW:TICK...] [--seed=N]). Each view is saved to
// the user data folder as survey-VIEW-TICK.png. The match is CPU play of the seed, stepped without waiting for real time.
public partial class KickOff
{
    private readonly System.Collections.Generic.List<(string View, int Tick)> stills = [];
    private int still, settle;

    private static string? SurveyArg()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--survey=")) return arg[9..];
        return null;
    }

    private void BeginSurvey(string views)
    {
        foreach (var part in views.Split(','))
        {
            var pair = part.Split(':');
            stills.Add((pair[0], pair.Length > 1 ? int.Parse(pair[1]) : 0));
        }
        audio.Stop();
    }

    private void Survey()
    {
        if (settle > 0)
        {
            Aim(stills[still].View);
            if (--settle > 0) return;
            var (view, tick) = stills[still];
            string path = System.IO.Path.Combine(OS.GetUserDataDir(), $"survey-{view}-{tick}.png");
            GetViewport().GetTexture().GetImage().SavePng(path);
            GD.Print($"{path}  tick {match.Tick}  {RenderingServer.GetVideoAdapterName()}");
            still++;
        }
        if (still >= stills.Count) { GetTree().Quit(); return; }
        var next = stills[still];
        if (next.View == "menu") { screen = Screen.Setup; settle = 6; return; }
        if (next.View == "settings") { screen = Screen.Pause; options = true; settle = 4; return; }
        options = false;
        screen = Screen.Live;
        while (match.Tick < next.Tick && match.State != Phase.Finished)
        {
            match.Step();
            Capture();
            replayTicks = 0;
            if (match.Tick > next.Tick - 40) DrawGame(1 / 120f);
        }
        settle = 5;
    }

    // wide: the match camera. cam: the same with the overlay hidden. Others stand close to the player on the ball or a keeper.
    private void Aim(string view)
    {
        overlay.Visible = view is "wide" or "menu" or "settings";
        overlay.QueueRedraw();
        if (screen != Screen.Live) return;
        DrawGame(0);
        if (view is "wide" or "cam") return;
        var who = players[view.StartsWith("keeper") ? 0 : match.Last];
        var side = who.Forward.Cross(Vector3.Up);
        (Vector3 at, float height, float fov) = view switch
        {
            "face" => (who.Forward * 1.15f + side * .25f, 1.68f, 26),
            "back" => (who.Forward * -3 + side * .9f, 1.7f, 36),
            "side" => (side * 3.6f, 1.05f, 38),
            _ => (who.Forward * 3.2f + side * 1.1f, 1.25f, 36)
        };
        camera.Position = who.Position + at + Vector3.Up * height;
        camera.LookAt(who.Position + Vector3.Up * (view == "face" ? 1.62f : .95f));
        camera.Fov = fov;
    }
}
