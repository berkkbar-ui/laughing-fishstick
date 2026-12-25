using Godot;
using FootballSim;
using System;
using System.Linq;

// What the player can change, and where it is kept.
internal sealed class Settings(Controls home, Controls away)
{
    public static readonly string[] Qualities = ["Low", "Medium", "High"], Assists = ["Assisted", "Semi", "Manual"];
    public static readonly string[] ButtonNames = ["Pass / contain", "Shoot / tackle", "Lob, cross / slide", "Through / keeper", "Run, switch (LB)",
        "Finesse, press (RB)", "Sprint", "Shield / jockey", "Move up", "Move left", "Move down", "Move right", "Skill up", "Skill left", "Skill down", "Skill right",
        "Tactics up", "Calmer / left", "Tactics down", "Bolder / right"];
    public string Path = "user://match.cfg";
    public int Quality = 2, Assist;
    public bool Full = true;
    // Wait for the screen before each picture, and show how many pictures a second there are.
    public bool Sync = true, Meter;
    // The jolt of the camera at a power shot.
    public bool Shake = true;
    public float Commentary = .8f, Crowd = .8f, Effects = .8f, Whistle = .7f;
    // The camera that follows play, see BroadcastCamera.
    public int Camera, Height = 5, Zoom = 5;
    private readonly ConfigFile file = new();
    // Whether this is a test, which always begins with the same match and picture, in a window of its own.
    public static readonly bool Tested = OS.GetCmdlineUserArgs().Length > 0;

    public Controls Side(int side) => side == 0 ? home : away;

    public void Load()
    {
        file.Clear();
        file.Load(Path);
        Quality = Whole("game", "quality", Suited(), Qualities.Length);
        Assist = Whole("game", "assist", 0, Assists.Length);
        Full = file.GetValue("game", "full", true).AsBool();
        Sync = file.GetValue("game", "sync", true).AsBool();
        Meter = file.GetValue("game", "meter", false).AsBool();
        Shake = file.GetValue("game", "shake", true).AsBool();
        Camera = Whole("game", "camera", 0, BroadcastCamera.Names.Length);
        Height = Whole("game", "height", 5, 11);
        Zoom = Whole("game", "zoom", 5, 11);
        Commentary = Mathf.Clamp(file.GetValue("game", "commentary", .8f).AsSingle(), 0, 1);
        Crowd = Mathf.Clamp(file.GetValue("game", "crowd", .8f).AsSingle(), 0, 1);
        Effects = Mathf.Clamp(file.GetValue("game", "effects", .8f).AsSingle(), 0, 1);
        Whistle = Mathf.Clamp(file.GetValue("game", "whistle", .7f).AsSingle(), 0, 1);
        for (int side = 0; side < 2; side++)
            for (int i = 0; i < ButtonNames.Length; i++)
                Side(side).Bindings[i] = (Key)file.GetValue(Section(side), ((Button)i).ToString(), (long)Side(side).Bindings[i]).AsInt64();
    }

    // A whole number from the file, which anybody can edit, or the usual one.
    private int Whole(string section, string name, int usual, int count)
    {
        int value = file.GetValue(section, name, usual).AsInt32();
        return value >= 0 && value < count ? value : usual;
    }

    // The picture quality to begin with: high on a graphics card, medium on what comes with the processor, low without either.
    private static int Suited() => Tested ? 2 : RenderingServer.GetVideoAdapterType() switch
    {
        RenderingDevice.DeviceType.DiscreteGpu => 2,
        RenderingDevice.DeviceType.IntegratedGpu => 1,
        _ => 0
    };

    // The match that was chosen last. A line-up is kept as shirt numbers and roles, so that it takes on the stats of a newer version.
    public void Recall(Fixture fixture)
    {
        fixture.TwoPlayers = file.GetValue("match", "two", false).AsBool();
        fixture.Half = Whole("match", "half", fixture.Half, Fixture.HalfMinutes.Length);
        fixture.Level = Whole("match", "level", fixture.Level, Fixture.Levels.Length);
        fixture.Hour = Whole("match", "hour", fixture.Hour, Stadium.HourNames.Length);
        for (int t = 0; t < 2; t++)
        {
            string side = t == 0 ? "home" : "away";
            var team = Lineup.Of(Whole(side, "club", t, Club.All.Length));
            team = Lineup.Of(team.Club, (Shape)Whole(side, "shape", (int)team.Shape, Fixture.Shapes.Length));
            var numbers = file.GetValue(side, "players", Array.Empty<int>()).AsInt32Array();
            var roles = file.GetValue(side, "roles", Array.Empty<int>()).AsInt32Array();
            for (int place = 1; place < Math.Min(numbers.Length, 11); place++)
                for (int other = place + 1; other < 11; other++)
                    if (team.Players[other].Number == numbers[place]) team = team.Swap(place, other);
            for (int place = 0; place < Math.Min(roles.Length, 11); place++)
                if (Roles.Of(Positions.Line(team.Position(place))).Contains((Role)roles[place])) team = team.With(place, (Role)roles[place]);
            fixture.Teams[t] = team;
        }
        if (fixture.Teams[0].Club == fixture.Teams[1].Club) fixture.Teams[1] = Lineup.Of((fixture.Teams[0].Club + 1) % Club.All.Length);
    }

    public void Remember(Fixture fixture)
    {
        file.SetValue("match", "two", fixture.TwoPlayers);
        file.SetValue("match", "half", fixture.Half);
        file.SetValue("match", "level", fixture.Level);
        file.SetValue("match", "hour", fixture.Hour);
        for (int t = 0; t < 2; t++)
        {
            string side = t == 0 ? "home" : "away";
            var team = fixture.Teams[t];
            file.SetValue(side, "club", team.Club);
            file.SetValue(side, "shape", (int)team.Shape);
            file.SetValue(side, "players", team.Players.ToArray().Select(p => p.Number).ToArray());
            file.SetValue(side, "roles", team.Roles.ToArray().Select(r => (int)r).ToArray());
        }
        file.Save(Path);
    }

    public void Save()
    {
        file.SetValue("game", "quality", Quality);
        file.SetValue("game", "full", Full);
        file.SetValue("game", "assist", Assist);
        file.SetValue("game", "sync", Sync);
        file.SetValue("game", "meter", Meter);
        file.SetValue("game", "shake", Shake);
        file.SetValue("game", "camera", Camera);
        file.SetValue("game", "height", Height);
        file.SetValue("game", "zoom", Zoom);
        file.SetValue("game", "commentary", Commentary);
        file.SetValue("game", "crowd", Crowd);
        file.SetValue("game", "effects", Effects);
        file.SetValue("game", "whistle", Whistle);
        for (int side = 0; side < 2; side++)
            for (int i = 0; i < ButtonNames.Length; i++)
                file.SetValue(Section(side), ((Button)i).ToString(), (long)Side(side).Bindings[i]);
        file.Save(Path);
    }

    // Everything on the settings page, to see whether something moved.
    public (int, bool, bool, bool, bool, int, (int, int, int), (float, float, float, float)) All =>
        (Quality, Full, Sync, Meter, Shake, Assist, (Camera, Height, Zoom), (Commentary, Crowd, Effects, Whistle));

    private static string Section(int side) => side == 0 ? "home buttons" : "away buttons";

    // Binds a key unless either side already uses it. Returns who does, or null when the key was free or already here.
    public string? Bind(int side, int button, Key key)
    {
        for (int s = 0; s < 2; s++)
        {
            int used = Array.IndexOf(Side(s).Bindings, key);
            if (used >= 0 && (s != side || used != button)) return $"player {s + 1}, {ButtonNames[used].ToLowerInvariant()}";
        }
        Side(side).Bindings[button] = key;
        return null;
    }

    public void Apply(Viewport view, Stadium stadium, Director director, Hud hud, StadiumAudio audio, Commentary commentary)
    {
        if (!Tested)
        {
            var mode = Full ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed;
            if (Full != (DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen)) DisplayServer.WindowSetMode(mode);
        }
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
        (director.Broadcast.View, director.Broadcast.Height, director.Broadcast.Zoom) = (Camera, Height, Zoom);
        home.Assist = away.Assist = (FootballSim.Assist)Assist;
        (audio.Crowd, audio.Effects, audio.Referee, commentary.Level) = (Crowd, Effects, Whistle, Commentary);
    }
}
