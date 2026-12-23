using Godot;
public partial class KickOff
{
    bool options, listening, second;
    Key[] EditKeys => second ? away.Bindings : home.Bindings;
    int opt, quality = 1;
    WorldEnvironment? world;
    readonly ConfigFile prefs = new();
    string settingsPath = "user://match.cfg", notice = "";
    static readonly string[] Rows = ["Graphics","Stadium","Ball & tackles","Whistle","Pass","Through ball","Loft","Shoot","Tackle","Switch",
        "Move up","Move left","Move down","Move right","Sprint","Jockey","Pass assistance"];
    const int Keys = 4, Assistance = 16;
    void LoadPrefs()
    {
        prefs.Load(settingsPath);
        quality = prefs.GetValue("mix", "quality", 1).AsInt32();
        audio.Crowd = prefs.GetValue("mix", "crowd", .8f).AsSingle();
        audio.Effects = prefs.GetValue("mix", "effects", .8f).AsSingle();
        audio.Referee = prefs.GetValue("mix", "ref", .7f).AsSingle();
        for (int i = 0; i < home.Bindings.Length; i++) home.Bindings[i] = (Key)prefs.GetValue("keys", Rows[i + Keys], (long)home.Bindings[i]).AsInt64();
        for (int i = 0; i < away.Bindings.Length; i++) away.Bindings[i] = (Key)prefs.GetValue("away", Rows[i + Keys], (long)away.Bindings[i]).AsInt64();
        home.Assist = away.Assist = (FootballSim.Assist)prefs.GetValue("play", "assist", 0).AsInt32();
        ApplyQuality();
    }
    void ApplyQuality()
    {
        var v = GetViewport();
        v.Msaa3D = quality == 0 ? Viewport.Msaa.Disabled : quality == 1 ? Viewport.Msaa.Msaa2X : Viewport.Msaa.Msaa4X;
        v.Scaling3DScale = quality == 0 ? .76f : 1f;
        world ??= FindChildren("*", "WorldEnvironment", true, false)[0] as WorldEnvironment;
        if (world != null) world.Environment.SsaoEnabled = quality > 0;
    }
    void SavePrefs()
    {
        prefs.SetValue("mix", "quality", quality); prefs.SetValue("mix", "crowd", audio.Crowd);
        prefs.SetValue("mix", "effects", audio.Effects); prefs.SetValue("mix", "ref", audio.Referee);
        prefs.SetValue("play", "assist", (int)home.Assist);
        for (int i = 0; i < home.Bindings.Length; i++) prefs.SetValue("keys", Rows[i + Keys], (long)home.Bindings[i]);
        for (int i = 0; i < away.Bindings.Length; i++) prefs.SetValue("away", Rows[i + Keys], (long)away.Bindings[i]);
        prefs.Save(settingsPath);
    }
    // Binds the selected action unless either player already uses the key. Returns whether the binding changed.
    bool Bind(Key key)
    {
        int slot = opt - Keys;
        for (int side = 0; side < 2; side++)
        {
            int used = System.Array.IndexOf(side == 0 ? home.Bindings : away.Bindings, key);
            if (used < 0 || side == (second ? 1 : 0) && used == slot) continue;
            notice = $"{key} is already used for P{side + 1} {Rows[used + Keys]}. Press another key.";
            return false;
        }
        listening = false;
        if (EditKeys[slot] == key) return false;
        EditKeys[slot] = key; return true;
    }
    bool Preferences(Key key, JoyButton pad = JoyButton.Invalid)
    {
        if (screen != Screen.Setup && screen != Screen.Pause) return false;
        bool changed = false;
        if (listening)
        {
            // Waiting for a key: Escape, F1, B or Back cancels and other gamepad buttons do nothing.
            notice = "";
            if (key is Key.Escape or Key.F1 || pad is JoyButton.B or JoyButton.Back) listening = false;
            else if (key != Key.None) changed = Bind(key);
            if (changed) SavePrefs();
            overlay.QueueRedraw(); return true;
        }
        key = pad switch
        {
            JoyButton.Back => Key.F1,
            JoyButton.B => Key.Escape,
            JoyButton.A => Key.Enter,
            JoyButton.LeftShoulder or JoyButton.RightShoulder => Key.Tab,
            JoyButton.DpadUp => Key.Up,
            JoyButton.DpadDown => Key.Down,
            JoyButton.DpadLeft => Key.Left,
            JoyButton.DpadRight => Key.Right,
            _ => key
        };
        if (key == Key.F1 || options && key == Key.Escape)
        {
            options = !options; notice = ""; overlay.QueueRedraw(); return true;
        }
        if (!options) return false;
        if (key == Key.Tab) second = !second;
        else if (key == Key.Up) opt = (opt + Rows.Length - 1) % Rows.Length;
        else if (key == Key.Down) opt = (opt + 1) % Rows.Length;
        else if (key == Key.Enter && opt >= Keys && opt < Assistance) listening = true;
        else if (key is Key.Left or Key.Right)
        {
            int d = key == Key.Left ? -1 : 1;
            float Move(float v)
            {
                float next = Mathf.Clamp(Mathf.Round(v * 10 + d) / 10, 0, 1);
                changed = next != v; return next;
            }
            if (opt == 0) { quality = (quality + 3 + d) % 3; ApplyQuality(); changed = true; }
            if (opt == 1) audio.Crowd = Move(audio.Crowd);
            if (opt == 2) audio.Effects = Move(audio.Effects);
            if (opt == 3) audio.Referee = Move(audio.Referee);
            if (opt == Assistance) { home.Assist = away.Assist = (FootballSim.Assist)(((int)home.Assist + 3 + d) % 3); changed = true; }
        }
        if (changed) SavePrefs();
        overlay.QueueRedraw(); return true;
    }
    void SettingsPanel()
    {
        Rect(0, 0, 1600, 900, new Color("061328dd")); Card(406, 65, 788, 770, Glass, 22);
        Txt("MATCH SETTINGS", 460, 133, 38, Ice, 680, title);
        for (int i = 0; i < Rows.Length; i++)
        {
            int y = 182 + i * 35;
            string value = i switch { 0 => quality == 0 ? "LOW" : quality == 1 ? "MEDIUM" : "HIGH", 1 => $"{audio.Crowd:P0}", 2 => $"{audio.Effects:P0}", 3 => $"{audio.Referee:P0}", Assistance => home.Assist switch { FootballSim.Assist.Assisted => "ASSISTED", FootballSim.Assist.Semi => "SEMI", _ => "MANUAL" }, _ => listening && i == opt ? "PRESS KEY" : EditKeys[i - Keys].ToString() };
            if (i == opt) Card(450, y - 25, 700, 35, new Color("264572"), 7);
            Txt(Rows[i], 495, y, 20, i == opt ? Lime : Ice);
            Txt(value, 890, y, 20, i == opt ? Lime : Ice, 200);
        }
        if (notice != "") Txt(notice, 450, 778, 19, Lime, 700);
        Txt(listening ? "Press a key    •    Esc / B cancels" : $"Tab / LB changes side    •    Enter / A rebinds P{(second ? 2 : 1)}    •    Esc / B returns", 450, 812, 18, Muted, 700);
    }
}