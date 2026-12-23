using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using System.Linq;
using V = System.Numerics.Vector2;

// Deterministic gameplay scenarios (godot --headless --path godot -- --scenarios). Each one drives the real
// Match with real Commands, then reads the posed rig back, so animation regressions fail CI.
public partial class KickOff
{
    private readonly List<string> failures = new();

    private void Check(bool ok, string what)
    {
        GD.Print((ok ? "  ok   " : "  FAIL ") + what);
        if (!ok) failures.Add(what);
    }

    private static V Park(int id) => new(id * 2 - 22, id < 11 ? 31 : -31);

    // One simulation tick with only `active` players free to move, followed by capture and pose of all 22 rigs.
    private BodyFrame Frame(Match m, int[] active, Command? home = null, Command? away = null, int watch = 9)
    {
        foreach (var p in m.Players)
            if (!active.Contains(p.Id)) { p.P = Park(p.Id); p.Velocity = default; }
        match = m;
        m.Step(home, away);
        Capture();
        var frame = tape[(write + History - 1 - Lag) % History];
        for (int i = 0; i < 22; i++) players[i].Render(frame.Bodies[i], m.Tick / 120f, 0);
        return frame.Bodies[watch];
    }

    private Match Arena(uint seed = 7)
    {
        for (int i = 0; i < 22; i++) players[i].Kit(Colors.RoyalBlue, Colors.DarkBlue, i % 11 == 0);
        var m = new Match(seed);
        for (int i = 0; i < 240; i++) m.Step(default(Command));
        Observe(m);
        m.GiveBall(9);
        return m;
    }

    private static bool Finite(Match m) =>
        m.Players.All(p => float.IsFinite(p.P.X) && float.IsFinite(p.P.Y) && p.Stamina is >= 0 and <= 1) &&
        float.IsFinite(m.Ball.P.X) && float.IsFinite(m.Ball.P.Y) && m.Ball.H >= 0;

    private bool RunScenarios()
    {
        Difficulty(); SettingsMenu(); Sprint(); Dribble(); Pass(); Shot(); Tackles(); HeaderScenario(); Saves(); AimedSaves();
        GD.Print(failures.Count == 0 ? "SCENARIOS PASSED" : $"SCENARIOS FAILED ({failures.Count})");
        return failures.Count == 0;
    }

    // The difficulty row sets the CPU opponent. The human's own team-mates stay at the Professional baseline.
    private void Difficulty()
    {
        GD.Print("Difficulty");
        for (int i = 0; i < Levels.Length; i++)
        {
            difficulty = i;
            local = false; Preview();
            Check(match.Level[0] == 2 && match.Level[1] == i, $"{Levels[i]} against the CPU changes only the opponent");
            local = true; Preview();
            Check(match.Level[0] == i && match.Level[1] == i, $"{Levels[i]} with two players applies to both teams");
        }
        difficulty = 2; local = false; Preview();
    }

    // Settings driven by real input events, saving to a file of its own so that the player's settings stay untouched.
    private void SettingsMenu()
    {
        GD.Print("Settings");
        const string path = "user://scenario.cfg";
        string saved = settingsPath;
        Key[] homeKeys = [.. home.Bindings], awayKeys = [.. away.Bindings];
        var (assist, level, crowd) = (home.Assist, quality, audio.Crowd);
        new Controls(false).Bindings.CopyTo(home.Bindings, 0);
        new Controls(true).Bindings.CopyTo(away.Bindings, 0);
        settingsPath = path;
        void Pad(JoyButton b) => _Input(new InputEventJoypadButton { ButtonIndex = b, Pressed = true });
        void Press(Key k) => _Input(new InputEventKey { Keycode = k, Pressed = true });
        void Select(int row) { while (opt != row) Pad(JoyButton.DpadDown); }
        void Forget() { if (FileAccess.FileExists(path)) DirAccess.RemoveAbsolute(path); }
        Forget();

        screen = Screen.Setup; second = false; opt = 0;
        Pad(JoyButton.Back);
        Check(options, "gamepad Back opens settings");
        Pad(JoyButton.DpadDown); Pad(JoyButton.DpadDown); Pad(JoyButton.DpadUp);
        Check(opt == 1, "gamepad D-pad moves through the rows");
        Pad(JoyButton.LeftShoulder); Check(second, "gamepad LB changes side"); Pad(JoyButton.RightShoulder);
        Pad(JoyButton.B);
        Check(!options && screen == Screen.Setup, "gamepad B closes settings");
        screen = Screen.Pause;
        Pad(JoyButton.Back); Pad(JoyButton.Start);
        Check(options && screen == Screen.Pause, "settings open from pause and Start does not leave them");
        Pad(JoyButton.Back);
        Check(!options && screen == Screen.Pause, "gamepad Back closes settings and stays paused");
        screen = Screen.Setup;
        Check(!FileAccess.FileExists(path), "opening, moving and closing saves nothing");

        Pad(JoyButton.Back); Select(1); audio.Crowd = 1;
        Pad(JoyButton.DpadRight);
        Check(!FileAccess.FileExists(path), "a level already at its limit saves nothing");
        Pad(JoyButton.DpadLeft);
        Check(Mathf.IsEqualApprox(audio.Crowd, .9f) && FileAccess.FileExists(path), "gamepad changes a value and saves it");
        Forget();

        foreach (var (key, owner) in new[] { (Key.J, "P1 Pass"), (Key.Shift, "P1 Sprint"), (Key.Up, "P2 Move up"), (Key.Kp5, "P2 Tackle") })
        {
            Select(Keys + Controls.Left); Pad(JoyButton.A); Press(key);
            Check(home.Bindings[Controls.Left] == Key.A && notice.Contains(owner), $"{key} is refused: {notice}");
            Press(Key.Escape);
            Check(options && !listening && notice == "", "Escape cancels the rebinding only");
        }
        Pad(JoyButton.A); Press(Key.A);
        Check(!listening && !FileAccess.FileExists(path), "choosing the same key again saves nothing");
        foreach (var (side, slot, key) in new[] { (0, Controls.Left, Key.F), (0, Controls.Sprint, Key.Space), (1, Controls.Jockey, Key.End) })
        {
            if (second != (side == 1)) Press(Key.Tab);
            Select(Keys + slot); Press(Key.Enter); Press(key);
            Check((side == 0 ? home : away).Bindings[slot] == key && FileAccess.FileExists(path), $"P{side + 1} {Rows[Keys + slot]} rebinds to {key}");
            Forget();
        }
        SavePrefs();
        new Controls(false).Bindings.CopyTo(home.Bindings, 0);
        LoadPrefs();
        Check(home.Bindings[Controls.Left] == Key.F && away.Bindings[Controls.Jockey] == Key.End, "rebound keys load again");
        Press(Key.Escape);
        Check(!options, "Escape closes settings");

        void Hold(Key k, bool down) { Input.ParseInputEvent(new InputEventKey { Keycode = k, Pressed = down }); Input.FlushBufferedEvents(); }
        Hold(Key.F, true); Hold(Key.Space, true);
        var c = home.Read(false, match);
        Check(c.Move == -V.UnitX && c.Sprint && !c.Jockey, "rebound movement and sprint keys drive the player");
        Hold(Key.F, false); Hold(Key.Space, false); Hold(Key.A, true);
        Check(home.Read(false, match).Move == default, "the old movement key no longer does");
        Hold(Key.A, false);

        Forget();
        settingsPath = saved;
        homeKeys.CopyTo(home.Bindings, 0); awayKeys.CopyTo(away.Bindings, 0);
        home.Assist = away.Assist = assist; quality = level; audio.Crowd = crowd; second = false; opt = 0;
        ApplyQuality();
        Preview();
    }

    // Planted-foot slip and ground contact over a locomotion run.
    private void Locomotion(string name, Match m, int ticks, Func<int, Command> drive, int from, float facing = .02f)
    {
        var last = new Vector3[2];
        float low = 9, high = 0, slip = 0, travel = 0, maxTurn = 0, headingErr = 0;
        int planted = 0, samples = 0, lastLow = -1;
        float lastHeading = float.NaN;
        for (int t = 0; t < ticks; t++)
        {
            var f = Frame(m, [9], drive(t));
            if (!Finite(m)) { Check(false, $"{name}: state finite"); return; }
            float lowest = players[9].LowestAnkle();
            if (t > from)
            {
                low = Mathf.Min(low, lowest);
                high = Mathf.Max(high, lowest);
                // The lower boot carries the body's weight: it should stay put on the pitch.
                int low1 = players[9].AnkleAt(0).Y < players[9].AnkleAt(1).Y ? 0 : 1;
                var a = players[9].AnkleAt(low1);
                if (lastLow == low1 && a.Y < .078f && last[low1].Y < .078f)
                {
                    slip += new Vector2(a.X - last[low1].X, a.Z - last[low1].Z).Length() * 120;
                    planted++;
                }
                lastLow = low1;
                travel += f.Speed;
                samples++;
                float yaw = Mathf.Atan2(-players[9].Forward.X, -players[9].Forward.Z);
                if (!float.IsNaN(lastHeading)) maxTurn = Mathf.Max(maxTurn, Mathf.Abs(Mathf.AngleDifference(lastHeading, yaw)));
                var v = m.Players[9].Velocity;
                if (v.Length() > 3) headingErr = Mathf.Max(headingErr, 1 - players[9].Forward.Dot(new Vector3(v.X, 0, -v.Y).Normalized()));
            }
            for (int i = 0; i < 2; i++) last[i] = players[9].AnkleAt(i);
            lastHeading = Mathf.Atan2(-players[9].Forward.X, -players[9].Forward.Z);
        }
        float meanSpeed = travel / samples, meanSlip = planted > 0 ? slip / planted : 0;
        GD.Print($"[{name}] speed {meanSpeed:F2} m/s, ankle {low:F3}..{high:F3} m, planted slip {meanSlip:F2} m/s, max yaw/tick {maxTurn:F3}, facing error {headingErr:F3}");
        Check(low > .035f, $"{name}: boots never sink into the pitch");
        Check(high < .30f, $"{name}: feet stay near the pitch");
        GD.Print($"loaded samples {planted}/{samples}");
        Check(planted > samples * .16f && meanSlip < .25f, $"{name}: planted foot barely slides");
        Check(maxTurn < .12f, $"{name}: no heading snaps");
        Check(headingErr < facing, $"{name}: faces the way it runs");
    }

    private void Sprint()
    {
        GD.Print("Sprint");
        var m = Arena();
        Locomotion("sprint", m, 260, t => new Command { Move = V.UnitX, Sprint = true }, 120);
        Check(m.Players[9].Velocity.Length() > 6, "sprint reaches sprint speed");
    }

    private void Dribble()
    {
        GD.Print("Dribble");
        var m = Arena();
        bool carried = true;
        Locomotion("dribble", m, 360, t =>
        {
            carried &= m.Carrier == 9 || t < 3;
            return new Command { Move = t < 180 ? V.UnitX : new V(.7f, .7f) };
        }, 60, .35f);
        Check(carried, "dribbler keeps the ball through a turn");
        Check(m.Players[9].Velocity.Length() > 4, "dribble keeps pace");
    }

    // Press an action once and wait for the simulation to register the touch.
    private int Strike(Match m, int[] active, Command press, Touch expect, out Touch got, int actor = 9)
    {
        for (int t = 0; t < 80; t++)
        {
            Frame(m, active, press);
            var p = m.Players[actor];
            if (p.LastAction == m.Tick && p.Contact != Touch.Control) { got = p.Contact; return t; }
        }
        got = Touch.None;
        return -1;
    }

    private void Pass()
    {
        GD.Print("Short pass");
        var m = Arena();
        var active = new[] { 9, 8, 7, 6, 5 };
        m.Players[8].P = m.Players[9].P + new V(-.3f, 7);
        int at = Strike(m, active, new Command { Action = Act.Pass, Move = V.UnitY }, Touch.Instep, out var got);
        Check(got == Touch.Instep && at >= 0, "pass registers an instep touch");
        if (at < 0) return;
        Check(m.Ball.Velocity.Length() > 6, "pass launches the ball");
        float peak = 0;
        for (int t = 0; t < 40; t++)
        {
            var sample = Frame(m, active, new Command());
            if (sample.Age == 0)
            {
                float gap = players[9].ToeAt(sample.Foot).DistanceTo(sample.Target);
                GD.Print($"Boot centre-to-toe distance {gap:F3} m, foot {sample.Foot}");
                Check(Mathf.Abs(gap - MathGame.R) < .045f, "toe reaches ball surface at strike");
            }
            peak = Mathf.Max(peak, players[9].ThighAngle(m.Players[9].KickFoot));
        }
        GD.Print($"[pass] kicking thigh peak {peak:F2} rad");
        Check(peak > .8f, "kicking leg swings through the ball");
        for (int t = 0; t < 120; t++) Frame(m, active, new Command());
        Check(Mathf.Abs(players[9].HipsPitch) < .05f && Mathf.Abs(players[9].HipsRoll) < .05f, "body upright after the pass");
        Check(Finite(m), "state valid after the pass");
    }

    private void Shot()
    {
        GD.Print("Powerful shot");
        var m = Arena();
        m.Players[9].P = new V(38, 2);
        m.Players[9].Face = V.UnitX;
        m.Ball = new Ball { P = new V(38.5f, 2), H = MathGame.R };
        var active = new[] { 9 };
        for (int t = 0; t < 30; t++) Frame(m, active, new Command());
        int at = Strike(m, active, new Command { Action = Act.Shoot, Power = 1 }, Touch.Laces, out var got);
        Check(got == Touch.Laces && at >= 0, "shoot registers a laces touch");
        if (at < 0) return;
        float speed = m.Ball.Velocity.Length(), peak = 0;
        Check(speed > 18, $"shot is powerful ({speed:F1} m/s)");
        for (int t = 0; t < 40; t++)
        {
            var sample = Frame(m, active, new Command());
            if (sample.Age == 0)
            {
                float gap = players[9].ToeAt(sample.Foot).DistanceTo(sample.Target);
                GD.Print($"Boot centre-to-toe distance {gap:F3} m, foot {sample.Foot}");
                Check(Mathf.Abs(gap - MathGame.R) < .045f, "toe reaches ball surface at strike");
            }
            peak = Mathf.Max(peak, players[9].ThighAngle(m.Players[9].KickFoot));
        }
        GD.Print($"[shot] kicking thigh peak {peak:F2} rad");
        Check(peak > 1.2f, "shot has a full follow-through");
        for (int t = 0; t < 100; t++) Frame(m, active, new Command());
        Check(Mathf.Abs(players[9].HipsPitch) < .05f, "body upright after the shot");
    }

    // Carrier 12 (away) stands with the ball; player 9 meets him head-on, from rest (stab) or at pace (slide).
    private (Match, int[]) TackleSetup(bool sprinting)
    {
        var m = Arena();
        var a = m.Players[9];
        var o = m.Players[12];
        o.P = new V(0, 0); o.Face = V.UnitX; o.Velocity = default;
        a.P = sprinting ? new V(8, 0) : new V(1.35f, 0); a.Face = -V.UnitX; a.Velocity = sprinting ? new V(-7, 0) : default;
        m.GiveBall(12);
        m.Ball = new Ball { P = new V(.45f, 0), H = MathGame.R };
        return (m, [9, 12]);
    }

    private void Tackles()
    {
        foreach (bool slide in new[] { false, true })
        {
            string name = slide ? "sliding tackle" : "standing tackle";
            GD.Print(name);
            var (m, active) = TackleSetup(slide);
            // Let the carrier take the ball first.
            for (int t = 0; t < (slide ? 0 : 20); t++) Frame(m, active, new Command(), new Command());
            float minY = 9, maxPitch = 0, maxThigh = 0;
            int started = -1, contact = -1, end = 240;
            bool dislodged = false;
            bool slid = false;
            for (int t = 0; t < end; t++)
            {
                bool go = (started < 0 || (contact < 0 && t < started + 30)) && (slide ? V.Distance(m.Players[9].P, m.Ball.P) < 3.1f : t >= 0);
                var f = Frame(m, active, new Command { Move = slide ? -V.UnitX : default, Sprint = slide, Action = go ? Act.Tackle : Act.None },
                    new Command { Move = V.UnitX * .001f });
                if (go && started < 0) started = t;
                if (m.Players[9].TackleTick == m.Tick && started == t) Check(true, $"{name}: simulation registers the attempt");
                if (started >= 0)
                {
                    slid |= f.Slide;
                    minY = Mathf.Min(minY, players[9].HipsY);
                    maxPitch = Mathf.Max(maxPitch, players[9].HipsPitch);
                    maxThigh = Mathf.Max(maxThigh, Mathf.Max(players[9].ThighAngle(0), players[9].ThighAngle(1)));
                    if (m.Players[9].LastAction == m.Tick && m.Players[9].Contact == Touch.Tackle && contact < 0) { contact = t; dislodged = m.Carrier != 12; }
                }
                if (!Finite(m)) { Check(false, $"{name}: state finite"); return; }
            }
            GD.Print($"[{name}] started {started}, contact {contact}, slide flag {slid}, pelvis min {minY:F2} m, pitch max {maxPitch:F2}, thigh max {maxThigh:F2}");
            Check(started >= 0 && m.Players[9].TackleTick >= 0, $"{name}: tackle starts");
            Check(contact >= 0 && dislodged, $"{name}: simulation resolves a tackle touch and the carrier loses the ball");
            Check(slid == slide, $"{name}: {(slide ? "slides" : "stays on feet")}");
            if (slide) { Check(minY < .5f && maxPitch > 1f, $"{name}: body drops into a slide"); }
            else Check(maxPitch < .1f && maxThigh > 1f, $"{name}: leg lunges, body stays up");
            GD.Print($"[{name}] final pitch {players[9].HipsPitch:F2} y {players[9].HipsY:F2} speed {m.Players[9].Velocity.Length():F1}");
            Check(Mathf.Abs(players[9].HipsPitch) < .05f && players[9].HipsY > .7f, $"{name}: recovers to a standing pose");
        }
        // Repeated tackles must not corrupt state.
        {
            var (m, active) = TackleSetup(true);
            int tackles = 0;
            for (int t = 0; t < 1200; t++)
            {
                bool go = t % 150 == 20;
                tackles += go ? 1 : 0;
                Frame(m, active, new Command { Move = new V(DetMath.Cos(t * .01f), DetMath.Sin(t * .01f)), Sprint = true, Action = go ? Act.Tackle : Act.None }, new Command { Move = V.UnitY });
                if (!Finite(m)) { Check(false, "repeated tackles: state finite"); return; }
            }
            Check(tackles == 8 && Mathf.Abs(players[9].HipsPitch) < .1f, "repeated tackles: player ends upright and valid");
        }
    }

    // Player 9 passes the ball away so it is loose, then the scenario places it where it needs to be.
    private void Loose(Match m, int[] active)
    {
        m.Players[8].P = m.Players[9].P + new V(-.3f, 8);
        Strike(m, active, new Command { Action = Act.Pass, Move = V.UnitY }, Touch.Instep, out _);
        // The receiver hoofs it away, leaving a loose ball for the scenario.
        m.Selected[0] = 8;
        m.Players[8].Face = V.UnitX;
        Strike(m, active, new Command { Action = Act.Shoot, Power = 1 }, Touch.Laces, out _, 8);
        m.Selected[0] = 9;
        for (int t = 0; t < 70; t++) Frame(m, active, new Command());
    }

    private void HeaderScenario()
    {
        GD.Print("Header");
        var m = Arena();
        var active = new[] { 9, 8 };
        Loose(m, active);
        m.Players[9].P = new V(10, 0); m.Players[9].Face = V.UnitX; m.Players[9].Velocity = default; m.Players[9].Cooldown = 0;
        m.Players[8].P = Park(8);
        m.Ball = new Ball { P = new V(8.2f, 0), H = 2f, Velocity = new V(8, 0) };
        float peakY = 0;
        Touch touch = Touch.None;
        for (int t = 0; t < 200; t++)
        {
            Frame(m, [9], new Command());
            var p = m.Players[9];
            if (p.LastAction == m.Tick && p.Contact != Touch.Control && touch == Touch.None) { touch = p.Contact; GD.Print($"   contact at t{t} ball h {m.Ball.H:F2} {m.Ball.P}"); }
            if (touch == Touch.Header) peakY = Mathf.Max(peakY, players[9].HipsY);
        }
        GD.Print($"[header] touch {touch}, pelvis peak {peakY:F2} m");
        Check(touch == Touch.Header, "aerial ball produces a header");
        Check(peakY > 1.1f, "header leaves the ground");
        Check(Mathf.Abs(players[9].HipsPitch) < .05f && players[9].HipsY < 1.0f, "header recovers to standing");
    }

    // Real shots from several spots and aims at the keeper (id 11 defends +X in period 0). Every save the
    // simulation produces must dive toward the ball's side; across the sample both sides, low and high must occur.
    private void Saves()
    {
        GD.Print("Goalkeeper saves");
        int saves = 0, rights = 0, lefts = 0, lowSaves = 0, highSaves = 0, wrongSide = 0, unrecovered = 0;
        foreach (float y in new[] { -9f, -3f, 0f, 4f, 10f })
            foreach (float aim in new[] { -1f, -.4f, .4f, 1f })
                foreach (float x in new[] { 30f, 38f })
                {
                    var m = Arena(11);
                    var active = new[] { 9, 11 };
                    m.Players[9].P = new V(x, y); m.Players[9].Face = V.UnitX; m.Players[9].Velocity = default;
                    m.Ball = new Ball { P = new V(x + .5f, y), H = MathGame.R };
                    for (int t = 0; t < 20; t++) Frame(m, active, new Command());
                    if (m.Carrier != 9) continue;
                    float roll = 0, hands = 0, side = 0;
                    bool saved = false, recovered = true;
                    int since = 0;
                    for (int t = 0; t < 400; t++)
                    {
                        Frame(m, active, t < 80 ? new Command { Action = Act.Shoot, Move = new V(0, aim), Power = 1 } : new Command(), null, 11);
                        var k = m.Players[11];
                        if (k.LastAction == m.Tick && k.Contact == Touch.Save && !saved)
                        {
                            saved = true;
                            side = (m.Ball.P.X - k.P.X) * k.Face.Y - (m.Ball.P.Y - k.P.Y) * k.Face.X;
                        }
                        if (saved && Mathf.Abs(players[11].HipsRoll) > Mathf.Abs(roll)) { roll = players[11].HipsRoll; hands = players[11].HandHeight(); }
                        // Judge recovery 1.25 s after the save, unless the keeper has moved on to another action.
                        if (saved && ++since == 150 && k.Contact == Touch.Save)
                            recovered = Mathf.Abs(players[11].HipsRoll) < .05f && players[11].HipsY > .7f;
                        if (!Finite(m)) { Check(false, "saves: state finite"); return; }
                    }
                    if (!saved) continue;
                    saves++;
                    if (roll < -.3f) rights++; else if (roll > .3f) lefts++;
                    if (hands < 1.3f) lowSaves++; else highSaves++;
                    // Right of the keeper is positive "side"; a right dive rolls the hips negative.
                    if (Mathf.Abs(side) > .6f && Mathf.Abs(roll) > .3f && Mathf.Sign(roll) == Mathf.Sign(side)) wrongSide++;
                    if (!recovered) unrecovered++;
                }
        GD.Print($"[saves] {saves} saves, dives right {rights} / left {lefts}, low {lowSaves} / high {highSaves}, wrong side {wrongSide}, unrecovered {unrecovered}");
        Check(saves >= 6, "keeper makes saves against real shots");
        Check(rights > 0 && lefts > 0, "keeper dives both ways");
        Check(wrongSide == 0, "dives go toward the ball");
        Check(unrecovered == 0, "keeper stands up after every save");
    }
}

public partial class KickOff
{
    // Shots placed into each side of the keeper, along the ground and at head height.
    private void AimedSaves()
    {
        GD.Print("Aimed saves");
        float lowHands = 9, highHands = 0;
        foreach (var (side, high) in new[] { (1, false), (-1, false), (1, true), (-1, true) })
        {
            string label = $"{(high ? "high" : "low")} {(side > 0 ? "right" : "left")}";
            var m = Arena();
            var active = new[] { 9, 8, 11 };
            m.Players[9].P = new V(27.5f, 0);
            m.Ball = new Ball { P = new V(28, 0), H = MathGame.R };
            Check(Strike(m, active, new Command { Action = Act.Shoot, Power = 1 }, Touch.Laces, out _) >= 0, "live shot registered");
            var keeper = m.Players[11];
            keeper.P = new V(51, 0); keeper.Face = -V.UnitX; keeper.Velocity = default;
            m.Players[9].P = Park(9); m.Players[8].P = Park(8);
            float y = 1.8f * side * -1;
            var v = V.Normalize(new V(24, y)) * 20;
            m.Ball = high ? new Ball { P = new V(28, 0), H = .5f, Lift = 7.3f, Velocity = v } : new Ball { P = new V(28, 0), H = MathGame.R, Velocity = v };
            float roll = 0, hands = 0, bside = 0;
            bool saved = false;
            for (int t = 0; t < 260; t++)
            {
                var pose = Frame(m, [11], new Command(), null, 11);
                if (m.Tick == keeper.SaveTick + Lag)
                {
                    float gap = players[11].GloveGap(pose.Target);
                    GD.Print($"[{label}] palm to ball centre {gap:F3} m");
                    Check(gap < .19f, "glove meets ball");
                }
                var k = m.Players[11];
                if (k.LastAction == m.Tick && k.Contact == Touch.Save && !saved)
                {
                    saved = true;
                    bside = (m.Ball.P.X - k.P.X) * k.Face.Y - (m.Ball.P.Y - k.P.Y) * k.Face.X;
                }
                if (saved && Mathf.Abs(players[11].HipsRoll) > Mathf.Abs(roll)) roll = players[11].HipsRoll;
                if (saved) hands = Mathf.Max(hands, players[11].HandHeight());
            }
            GD.Print($"[save {label}] saved {saved}, roll {roll:F2}, hands {hands:F2} m");
            Check(saved, $"save {label}: keeper reaches it");
            // Dives follow the ball's side at the moment of the save; a dive to the keeper's right rolls the hips negative.
            Check(saved && Mathf.Abs(roll) > .5f && Mathf.Sign(roll) == -Mathf.Sign(bside), $"save {label}: dives toward the ball");
            if (saved) { if (high) highHands = Mathf.Max(highHands, hands); else lowHands = Mathf.Min(lowHands, hands); }
        }
        Check(highHands > lowHands + .1f, "high saves reach higher than low saves");
    }
}
