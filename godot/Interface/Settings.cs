using Godot;
using FootballSim;
using System;
using System.Linq;

// One thing the player can change. It is a whole number from 0 to below Count, and Text is how the menu shows it.
internal sealed class Setting(string name, string help, string key, int usual, int count, Func<int, string> text)
{
    public string Name => name;
    public string Help => help;
    public int Count => count;
    public string Text => text(Value);
    public int Value = usual;
    // What it is before anybody has changed it. The picture's depends on the machine.
    public int Usual = usual;
    // Whether it has a lowest and a highest value. The others begin again after the last.
    public bool Level { get; private init; }
    // What one step is in the file.
    private float Unit { get; init; } = 1;

    public bool On { get => Value > 0; set => Value = value ? 1 : 0; }
    public float Share => Value / (count - 1f);

    public static Setting Choice(string name, string help, string key, int usual, string[] choices) => new(name, help, key, usual, choices.Length, i => choices[i]);
    public static Setting Switch(string name, string help, string key, bool usual) => new(name, help, key, usual ? 1 : 0, 2, i => i > 0 ? "On" : "Off");
    public static Setting Steps(string name, string help, string key) => new(name, help, key, 5, 11, i => i.ToString()) { Level = true };
    public static Setting Volume(string name, string help, string key, int usual) => new(name, help, key, usual, 11, i => $"{i * 10} %") { Level = true, Unit = .1f };

    public void Turn(int by) => Value = Level ? Math.Clamp(Value + by, 0, count - 1) : (Value + by + count) % count;

    // From the file, which anybody can edit.
    public void Read(ConfigFile file)
    {
        var saved = file.GetValue("game", key, Usual * Unit);
        int value = Unit < 1 ? Math.Clamp(Mathf.RoundToInt(saved.AsSingle() / Unit), 0, count - 1) : saved.AsInt32();
        Value = value >= 0 && value < count ? value : Usual;
    }

    public void Write(ConfigFile file) => file.SetValue("game", key, Unit < 1 ? Value * Unit : Value);
}

// What the player can change, and where it is kept.
internal sealed class Settings
{
    public static readonly string[] Qualities = ["Low", "Medium", "High"];
    public readonly Setting
        Quality = Setting.Choice("Picture quality", "Shadows, edges and resolution. Choose a lower one if the picture is not smooth.", "quality", 2, Qualities),
        Full = Setting.Switch("Full screen", "Fill the whole screen, or play in a window. F11 changes it at any time.", "full", true),
        Sync = Setting.Switch("Vertical sync", "Wait for the screen before each picture. Without it buttons react a little sooner, but the picture can tear.", "sync", true),
        Meter = Setting.Switch("Show frame rate", "Pictures per second, in the top right corner during a match.", "meter", false),
        Camera = Setting.Choice("Camera", "Where the match is seen from.", "camera", 0, BroadcastCamera.Names),
        Height = Setting.Steps("Camera height", "Higher shows more of the pitch between the players.", "height"),
        Zoom = Setting.Steps("Camera zoom", "Closer shows more of the players and less of the pitch.", "zoom"),
        Shake = Setting.Switch("Camera shake", "A jolt of the camera at a power shot. Turn it off if it makes you feel unwell.", "shake", true),
        Rumble = Setting.Switch("Vibration", "The gamepad shakes at shots, tackles, the post and goals.", "rumble", true),
        Commentary = Setting.Volume("Commentary", "How loud the commentator is.", "commentary", 8),
        Crowd = Setting.Volume("Crowd", "How loud the supporters are.", "crowd", 8),
        Effects = Setting.Volume("Effects", "How loud the ball, the players and the menus are.", "effects", 8),
        Whistle = Setting.Volume("Whistle", "How loud the referee's whistle is.", "whistle", 7),
        Assist = Setting.Choice("Help with passes and shots", "Assisted finds the team-mate, the strength and the corner for you. Semi only bends the ball towards them. Manual goes exactly where you aim.", "assist", 0, ["Assisted", "Semi", "Manual"]);
    // As the page of settings groups them.
    public readonly (string Name, Setting[] Settings)[] Groups;
    private readonly Setting[] all;
    private readonly Controls home, away;
    public static readonly string[] ButtonNames = ["Pass / contain", "Shoot / standing tackle", "Lob, cross / slide tackle", "Through / keeper", "Run / switch",
        "Finesse / press", "Sprint", "Shield / jockey", "Move up", "Move left", "Move down", "Move right", "Skill up", "Skill left", "Skill down", "Skill right",
        "Tactics up", "Calmer / left", "Tactics down", "Bolder / right"];
    public string Path = "user://match.cfg";
    private readonly ConfigFile file = new();
    // Whether this is a test, which always begins with the same match and picture, in a window of its own.
    public static readonly bool Tested = OS.GetCmdlineUserArgs().Length > 0;

    public Settings(Controls home, Controls away)
    {
        (this.home, this.away) = (home, away);
        Quality.Usual = Suited();
        Groups = [("PICTURE", [Quality, Full, Sync, Meter]), ("SOUND", [Commentary, Crowd, Effects, Whistle]), ("CAMERA AND GAMEPAD", [Camera, Height, Zoom, Shake, Rumble]), ("GAME", [Assist])];
        all = [.. Groups.SelectMany(g => g.Settings)];
    }

    public Controls Side(int side) => side == 0 ? home : away;

    // The picture quality to begin with: high on a graphics card, medium on what comes with the processor, low without either.
    private static int Suited() => Tested ? 2 : RenderingServer.GetVideoAdapterType() switch
    {
        RenderingDevice.DeviceType.DiscreteGpu => 2,
        RenderingDevice.DeviceType.IntegratedGpu => 1,
        _ => 0
    };

    public void Load()
    {
        file.Clear();
        // At the first start there is none.
        var read = file.Load(Path);
        if (read is not (Error.Ok or Error.FileNotFound)) GD.PushWarning($"The settings in {Path} could not be read and begin anew: {read}");
        foreach (var setting in all) setting.Read(file);
        for (int side = 0; side < 2; side++)
            for (int i = 0; i < ButtonNames.Length; i++)
                Side(side).Bindings[i] = (Key)file.GetValue(Section(side), ((Button)i).ToString(), (long)Side(side).Bindings[i]).AsInt64();
    }

    public void Save()
    {
        foreach (var setting in all) setting.Write(file);
        for (int side = 0; side < 2; side++)
            for (int i = 0; i < ButtonNames.Length; i++)
                file.SetValue(Section(side), ((Button)i).ToString(), (long)Side(side).Bindings[i]);
        Keep();
    }

    private void Keep()
    {
        var written = file.Save(Path);
        if (written != Error.Ok) GD.PushError($"The settings could not be saved in {Path}: {written}");
    }

    // Everything but the keys as it was in the beginning.
    public void Restore()
    {
        foreach (var setting in all) setting.Value = setting.Usual;
    }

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

    // The match that was chosen last, and every club as it was last sent out. A line-up is kept as shirt numbers and roles, so that it takes on the
    // stats of a newer version.
    public void Recall(Fixture fixture)
    {
        fixture.TwoPlayers = file.GetValue("match", "two", false).AsBool();
        fixture.Half = Whole("match", "half", fixture.Half, Fixture.HalfMinutes.Length);
        fixture.Level = Whole("match", "level", fixture.Level, Fixture.Levels.Length);
        fixture.Hour = Whole("match", "hour", fixture.Hour, Stadium.HourNames.Length);
        for (int club = 0; club < Club.All.Length; club++)
        {
            string section = Club.All[club].Short;
            if (!file.HasSection(section)) continue;
            var team = Lineup.Of(club);
            var squad = Squads.Clubs[club].Players;
            team = Lineup.Of(club, (Shape)Whole(section, "shape", (int)team.Shape, Fixture.Shapes.Length)).With(Eleven.Plans[Whole(section, "plan", Array.IndexOf(Eleven.Plans, team.Plan), Eleven.Plans.Length)]);
            var numbers = file.GetValue(section, "players", Array.Empty<int>()).AsInt32Array();
            var roles = file.GetValue(section, "roles", Array.Empty<int>()).AsInt32Array();
            // Eleven different men of this club with a goalkeeper in goal, or else its usual ones.
            if (numbers.Distinct().Count() == 11 && numbers.All(n => n >= 1 && n <= squad.Length) && Enumerable.Range(0, 11).All(i => squad[numbers[i] - 1].Keeper == (i == 0)))
                for (int place = 0; place < 11; place++) team = team.With(place, squad[numbers[place] - 1]);
            for (int place = 0; place < Math.Min(roles.Length, 11); place++)
                if (Roles.Of(Positions.Line(team.Position(place))).Contains((Role)roles[place])) team = team.With(place, (Role)roles[place]);
            fixture.Keep(team);
        }
        for (int t = 0; t < 2; t++) fixture.Send(t, fixture.Known(Whole("match", t == 0 ? "home" : "away", t, Club.All.Length)));
        if (fixture.Teams[0].Club == fixture.Teams[1].Club) fixture.Send(1, fixture.Known(Club.Unlike(fixture.Teams[0].Club)));
    }

    // A whole number from the file, or the usual one.
    private int Whole(string section, string name, int usual, int count)
    {
        int value = file.GetValue(section, name, usual).AsInt32();
        return value >= 0 && value < count ? value : usual;
    }

    public void Remember(Fixture fixture)
    {
        file.SetValue("match", "two", fixture.TwoPlayers);
        file.SetValue("match", "half", fixture.Half);
        file.SetValue("match", "level", fixture.Level);
        file.SetValue("match", "hour", fixture.Hour);
        for (int t = 0; t < 2; t++)
        {
            // As it was last sent out: the side that waits for a local match may still have the same club as it was before.
            var team = fixture.Known(fixture.Teams[t].Club);
            string section = Club.All[team.Club].Short;
            file.SetValue("match", t == 0 ? "home" : "away", team.Club);
            // What nobody has changed is not written down, so that a newer version can send out another eleven.
            if (team.Equals(Lineup.Of(team.Club)))
            {
                if (file.HasSection(section)) file.EraseSection(section);
                continue;
            }
            file.SetValue(section, "shape", (int)team.Shape);
            file.SetValue(section, "plan", Array.IndexOf(Eleven.Plans, team.Plan));
            file.SetValue(section, "players", team.Players.ToArray().Select(p => p.Number).ToArray());
            file.SetValue(section, "roles", team.Roles.ToArray().Select(r => (int)r).ToArray());
        }
        Keep();
    }

    public void Apply(Viewport view, Stadium stadium, Touchline line, Director director, Hud hud, StadiumAudio audio, Commentary commentary)
    {
        if (!Tested)
        {
            var mode = Full.On ? DisplayServer.WindowMode.Fullscreen : DisplayServer.WindowMode.Windowed;
            if (Full.On != (DisplayServer.WindowGetMode() == DisplayServer.WindowMode.Fullscreen)) DisplayServer.WindowSetMode(mode);
        }
        int quality = Quality.Value;
        view.Msaa3D = quality < 2 ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Msaa4X;
        view.ScreenSpaceAA = quality == 0 ? Viewport.ScreenSpaceAAEnum.Fxaa : Viewport.ScreenSpaceAAEnum.Smaa;
        view.Scaling3DMode = quality == 0 ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear;
        view.Scaling3DScale = quality == 0 ? .77f : 1;
        // Coarser bodies may be off by this many pixels before a finer one is drawn.
        view.MeshLodThreshold = quality == 0 ? 2 : 1;
        RenderingServer.DirectionalShadowAtlasSetSize(quality == 0 ? 2048 : 4096, true);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(quality switch
        {
            0 => RenderingServer.ShadowQuality.SoftVeryLow,
            1 => RenderingServer.ShadowQuality.SoftMedium,
            _ => RenderingServer.ShadowQuality.SoftHigh
        });
        DisplayServer.WindowSetVsyncMode(Sync.On ? DisplayServer.VSyncMode.Enabled : DisplayServer.VSyncMode.Disabled);
        hud.Meter = Meter.On;
        stadium.Detail = quality;
        line.Full = quality > 0;
        director.Focus = quality > 0;
        director.Shakes = Shake.On;
        audio.Rumble.On = Rumble.On;
        (director.Broadcast.View, director.Broadcast.Height, director.Broadcast.Zoom) = (Camera.Value, Height.Value, Zoom.Value);
        home.Assist = away.Assist = (FootballSim.Assist)Assist.Value;
        (audio.Crowd, audio.Effects, audio.Referee, commentary.Level) = (Crowd.Share, Effects.Share, Whistle.Share, Commentary.Share);
    }
}
