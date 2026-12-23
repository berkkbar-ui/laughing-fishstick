using Godot;
using FootballSim;
public partial class KickOff
{
    int frames;
    ulong begin;
    // CPU play for the benchmark, then a scripted shot in front of the rig camera.
    private Command? SurveyInput() => frames < 312 ? null : match.Tick == 250 ? new Command { Action = Act.Shoot, Power = 1, Move = System.Numerics.Vector2.UnitX } : new Command();

    private void Survey()
    {
        if (++frames == 1) { StartGame(); GD.Print("SURVEY START"); }
        if (frames % 50 == 0) GD.Print("frame ", frames); if (frames == 30) begin = Time.GetTicksUsec();
        if (frames == 120 || frames == 300)
        {
            GD.Print("CAPTURE ", frames, " tick ", match.Tick, " GPU ", RenderingServer.GetVideoAdapterName(), " fps ", (frames - 30) * 1000000.0 / (Time.GetTicksUsec() - begin));
            GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(OS.GetUserDataDir(), "benchmark-" + frames + ".png"));
        }
        if (frames == 301) { Pause(); Preferences(Key.F1); }
        if (frames == 306) { SaveProof("settings"); Preferences(Key.Escape); Preview(); }
        if (frames == 312) { SaveProof("menu"); StartGame(); }
        if (frames == 325) { SaveProof("rig"); audio.Stop(); }
        if (frames == 346) SaveProof("keeper");
        if (frames > 420 && (frames % 4 == 0 || match.Tick is >= 286 and <= 294) && match.Tick is >= 250 and <= 328) SaveProof("swing-" + match.Tick);
        if (frames == 490) GetTree().Quit();
    }
    private void SaveProof(string name)
    {
        GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(OS.GetUserDataDir(), "benchmark-" + name + ".png"));
    }
    private void RigView()
    {
        var player = players[frames is >= 334 and <= 355 ? 11 : 9];
        camera.Position = player.Position + player.Forward.Normalized() * 3.65f + new Vector3(.24f, 1.1f, 0);
        if (frames > 380) camera.Position = player.Position + new Vector3(.9f, 1.02f, 3.4f);
        camera.LookAt(player.Position + Vector3.Up * .95f);
        camera.Fov = frames > 380 ? 38 : 34;
        overlay.Visible = false;
    }
}