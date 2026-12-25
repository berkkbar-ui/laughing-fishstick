using Godot;

// What the player can change, and where it is kept.
internal sealed class Settings(Controls home, Controls away)
{
    public static readonly string[] Qualities = ["Low", "Medium", "High"], Assists = ["Assisted", "Semi", "Manual"];
    public static readonly string[] ButtonNames = ["Pass / contain", "Shoot / tackle", "Lob, cross / slide", "Through / keeper", "Run, switch (LB)",
        "Finesse, press (RB)", "Sprint", "Shield / jockey", "Move up", "Move left", "Move down", "Move right", "Skill up", "Skill left", "Skill down", "Skill right",
        "Tactics up", "Calmer / left", "Tactics down", "Bolder / right"];
    public string Path = "user://match.cfg";
    public int Quality = 2, Assist;
    // Wait for the screen before each picture, and show how many pictures a second there are.
    public bool Sync = true, Meter;
    // The jolt of the camera at a power shot.
    public bool Shake = true;
    public float Crowd = .8f, Effects = .8f, Whistle = .7f;
    private readonly ConfigFile file = new();

    public Controls Side(int side) => side == 0 ? home : away;

    public void Load()
    {
        file.Clear();
        file.Load(Path);
        Quality = file.GetValue("game", "quality", 2).AsInt32();
        Assist = file.GetValue("game", "assist", 0).AsInt32();
        Sync = file.GetValue("game", "sync", true).AsBool();
        Meter = file.GetValue("game", "meter", false).AsBool();
        Shake = file.GetValue("game", "shake", true).AsBool();
        Crowd = file.GetValue("game", "crowd", .8f).AsSingle();
        Effects = file.GetValue("game", "effects", .8f).AsSingle();
        Whistle = file.GetValue("game", "whistle", .7f).AsSingle();
        for (int side = 0; side < 2; side++)
            for (int i = 0; i < ButtonNames.Length; i++)
                Side(side).Bindings[i] = (Key)file.GetValue(Section(side), ((Button)i).ToString(), (long)Side(side).Bindings[i]).AsInt64();
    }

    public void Save()
    {
        file.SetValue("game", "quality", Quality);
        file.SetValue("game", "assist", Assist);
        file.SetValue("game", "sync", Sync);
        file.SetValue("game", "meter", Meter);
        file.SetValue("game", "shake", Shake);
        file.SetValue("game", "crowd", Crowd);
        file.SetValue("game", "effects", Effects);
        file.SetValue("game", "whistle", Whistle);
        for (int side = 0; side < 2; side++)
            for (int i = 0; i < ButtonNames.Length; i++)
                file.SetValue(Section(side), ((Button)i).ToString(), (long)Side(side).Bindings[i]);
        file.Save(Path);
    }

    private static string Section(int side) => side == 0 ? "home buttons" : "away buttons";

    // Binds a key unless either side already uses it. Returns who does, or null when the key was free or already here.
    public string? Bind(int side, int button, Key key)
    {
        for (int s = 0; s < 2; s++)
        {
            int used = System.Array.IndexOf(Side(s).Bindings, key);
            if (used >= 0 && (s != side || used != button)) return $"player {s + 1}, {ButtonNames[used].ToLowerInvariant()}";
        }
        Side(side).Bindings[button] = key;
        return null;
    }

    public void Apply(Viewport view, Stadium stadium, Director director, Hud hud, StadiumAudio audio)
    {
        view.Msaa3D = Quality switch { 0 => Viewport.Msaa.Msaa2X, 1 => Viewport.Msaa.Msaa2X, _ => Viewport.Msaa.Msaa4X };
        view.Scaling3DMode = Quality == 0 ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear;
        view.Scaling3DScale = Quality == 0 ? .77f : 1;
        RenderingServer.DirectionalShadowAtlasSetSize(Quality == 0 ? 2048 : 4096, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(Quality switch
        {
            0 => RenderingServer.ShadowQuality.SoftVeryLow,
            1 => RenderingServer.ShadowQuality.SoftMedium,
            _ => RenderingServer.ShadowQuality.SoftHigh
        });
        DisplayServer.WindowSetVsyncMode(Sync ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        hud.Meter = Meter;
        stadium.Detail = Quality;
        director.Focus = Quality > 0;
        director.Shakes = Shake;
        home.Assist = away.Assist = (FootballSim.Assist)Assist;
        (audio.Crowd, audio.Effects, audio.Referee) = (Crowd, Effects, Whistle);
    }
}
