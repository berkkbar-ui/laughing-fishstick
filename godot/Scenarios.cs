using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using System.Linq;
using V = System.Numerics.Vector2;

// --scenarios: staged situations played through the real match, controls, menus and rig, then measured. --scenarios=Runs,Saves plays only these.
internal sealed partial class Scenarios(Game game) : Checks(game)
{
    private readonly List<string> failures = [];
    private Match m = null!;
    private Tape tape = null!;

    public override bool Stepping => false;
    public override bool Drawing => false;
    private Athlete[] People => Game.cast.People;

    public override void Frame()
    {
        Game.audio.Stop();
        Action[] all = [Levels, Menus, Buttons, Runs, Everyone, Strikes, Skills, DeadBalls, Markers, Tackles, Header, Saves, Networked];
        foreach (var scenario in all)
            if (Game.Option("--scenarios") is "" or null || Game.Option("--scenarios")!.Split(',').Contains(scenario.Method.Name))
            {
                try { scenario(); }
                catch (Exception e) { Check(false, $"{scenario.Method.Name} broke off: {e}"); }
            }
        GD.Print(failures.Count == 0 ? "SCENARIOS PASSED" : $"SCENARIOS FAILED ({failures.Count})");
        foreach (string f in failures) GD.Print("  " + f);
        Finish(failures.Count == 0);
    }

    private void Check(bool ok, string what)
    {
        GD.Print((ok ? "  ok   " : "  FAIL ") + what);
        if (!ok) failures.Add(what);
    }

    private void Runs()
    {
        Run("sprint", 260, 120, t => new Command { Move = V.UnitX, Sprint = true }, 6.5f, .02f);
        Run("dribble", 360, 60, t => new Command { Move = t < 180 ? V.UnitX : new V(.7f, .7f) }, 4, .4f, true);
    }

    // The level is the opponent's. Against the computer the player's own team-mates stay at the baseline.
    private void Levels()
    {
        GD.Print("Difficulty");
        for (int level = 0; level < Fixture.Levels.Length; level++)
            foreach (bool two in new[] { false, true })
            {
                var match = new Fixture { Level = level, TwoPlayers = two }.Kickoff(1);
                Check(match.Level[1] == level && match.Level[0] == (two ? level : 2), $"{Fixture.Levels[level]}, {(two ? "two players: both sides" : "computer: the opponent only")}");
            }
    }

    // Half a minute of a match between computers: whoever runs stands on his feet instead of sliding over the grass, and no
    // chest changes its speed by more than 5 m/s from one tick to the next. A joint that turns 17 rad/s faster than a tick before snaps: that is
    // the hardest a knee is swung in a full kick, 2000 rad/s².
    private void Everyone()
    {
        GD.Print("All players in a match");
        m = new Match(5);
        tape = new Tape();
        Game.cast.Dress(Game.fixture);
        tape.Load(m, People);
        var (sole, chest, pace) = (new Vector3[22, 2], new Vector3[22], new Vector3[22]);
        var (joint, turning) = (new Quaternion[22, Bone.Count], new Vector3[22, Bone.Count]);
        // How far each sole has slid since it touched the grass, and how often that was far enough to see.
        var slid = new float[22, 2];
        int steps = 0, jumps = 0, snaps = 0, ticks = 0, live = 0, slides = 0;
        double slip = 0;
        while (ticks < 3600)
        {
            m.Step();
            Show();
            live = m.State == Phase.Play ? live + 1 : 0;
            if (live > 0) ticks++;
            for (int i = 0; i < 22; i++)
            {
                var (who, p) = (People[i], m.Players[i]);
                float least = 99;
                for (int f = 0; f < 2; f++)
                {
                    var at = who.SoleAt(f);
                    float way = new Vector2(at.X - sole[i, f].X, at.Z - sole[i, f].Z).Length();
                    if (who.SoleHeight(f) < .012f) least = Mathf.Min(least, way * 120);
                    // Faster than 5 m/s it is no longer a slide but the start of a step.
                    if (live <= 60 || p.Slide > 0 || p.Grounded(m.Tick) || p.Kicking(m.Tick)) slid[i, f] = 0;
                    else if (who.SoleHeight(f) < .012f && way * 120 < 5) slid[i, f] += way;
                    else
                    {
                        if (slid[i, f] > .08f) slides++;
                        slid[i, f] = 0;
                    }
                    sole[i, f] = at;
                }
                var now = (who.ChestAt - chest[i]) * 120;
                if (live > 60)
                {
                    if (now.DistanceTo(pace[i]) > 5) jumps++;
                    if (least < 99 && System.Numerics.Vector2.Dot(p.Velocity, p.Face) > 2 && !p.Kicking(m.Tick) && m.Tick - p.LastAction > 50 && p.Slide <= 0 && !p.Grounded(m.Tick))
                    {
                        steps++;
                        slip += least;
                    }
                }
                (chest[i], pace[i]) = (who.ChestAt, now);
                for (int b = 0; b < Bone.Count; b++)
                {
                    var q = who.Joint(b);
                    var by = ticks == 0 ? Quaternion.Identity : (q * joint[i, b].Inverse()).Normalized();
                    var turn = new Vector3(by.X, by.Y, by.Z) * (by.W < 0 ? -240 : 240);
                    if (live > 60 && turn.DistanceTo(turning[i, b]) > 17) snaps++;
                    (joint[i, b], turning[i, b]) = (q, turn);
                }
            }
        }
        float minutes = 22 * ticks / 7200f;
        GD.Print($"  slip under a running player {slip / steps:F2} m/s, slides of a boot over 8 cm {slides / minutes:F1}, jumps {jumps / minutes:F1} and snaps of a joint {snaps / minutes:F0} a player and minute");
        Check(slip / steps < .2, "running feet hold the ground");
        Check(slides / minutes < 2, "no boot slides over the grass where it should stand");
        Check(jumps / minutes < 4, "bodies move without jumps");
        Check(snaps / minutes <= 10, "joints turn no harder than a human's");
    }

    // Menus driven by real input, saving to a file of their own.
    private void Menus()
    {
        GD.Print("Menus");
        const string path = "user://scenario.cfg";
        void Forget() { if (FileAccess.FileExists(path)) DirAccess.RemoveAbsolute(path); }
        bool Saved() => FileAccess.FileExists(path);
        var (home, away) = (new Controls(false), new Controls(true));
        var settings = new Settings(home, away) { Path = path };
        var layer = new CanvasLayer();
        Game.AddChild(layer);
        bool started = false, resumed = false;
        var squads = new Fixture();
        var menu = new Menu(layer, squads, settings, new Online(squads)) { Start = () => started = true, Resume = () => resumed = true };
        void Pad(JoyButton b) => menu.Input(Key.None, b);
        void Press(Key k) => menu.Input(k, JoyButton.Invalid);
        void Point(string row) { for (int i = 0; i == 0 || menu.RowName != row; i++) menu.Hover(i); }
        Forget();
        menu.Open(Menu.Page.Setup);
        Pad(JoyButton.A);
        Check(started, "kick off is the first choice");
        // The squad screen, once with a pad and once with the keyboard: two players change places, and a role changes.
        foreach (bool pad in new[] { true, false })
        {
            void Down() { if (pad) Pad(JoyButton.DpadDown); else Press(Key.Down); }
            void Choose() { if (pad) Pad(JoyButton.A); else Press(Key.Enter); }
            menu.Open(Menu.Page.Setup);
            Point(pad ? "Home squad" : "Away squad");
            int side = pad ? 0 : 1;
            var (before, by) = (squads.Teams[side], pad ? "a pad" : "the keyboard");
            Choose();
            Check(menu.Now == Menu.Page.Squad, $"the squad opens with {by}");
            for (int i = 0; i < 8; i++) Down();
            Choose();
            Down();
            Choose();
            var after = squads.Teams[side];
            Check(after.Players[8] == before.Players[9] && after.Players[9] == before.Players[8], $"two players change places with {by}");
            var role = after.Roles[9];
            if (pad) Pad(JoyButton.DpadRight); else Press(Key.Right);
            Check(squads.Teams[side].Roles[9] != role, $"a role changes with {by}");
            if (pad) Pad(JoyButton.B); else Press(Key.Escape);
            Check(menu.Now == Menu.Page.Setup, $"and back with {by}");
        }

        menu.Open(Menu.Page.Pause);
        Pad(JoyButton.DpadDown);
        Pad(JoyButton.A);
        Check(menu.Now == Menu.Page.Settings, "settings open from pause");
        Pad(JoyButton.B);
        Check(menu.Now == Menu.Page.Pause && !resumed, "B goes back one page");
        Pad(JoyButton.B);
        Check(resumed && !Saved(), "B resumes from pause, and looking around saves nothing");

        menu.Open(Menu.Page.Settings);
        Point("Camera shake");
        Pad(JoyButton.A);
        var fresh = new Settings(home, away) { Path = path };
        fresh.Load();
        Check(!settings.Shake && !fresh.Shake, "the shake of the camera can be turned off, and stays off");
        Forget();
        Point("Crowd");
        settings.Crowd = 1;
        Pad(JoyButton.DpadRight);
        Check(menu.RowName == "Crowd" && !Saved(), "a level at its limit saves nothing");
        Pad(JoyButton.DpadLeft);
        Check(Mathf.IsEqualApprox(settings.Crowd, .9f) && Saved(), "a changed level is saved");
        Forget();
        Point("Shoot / tackle");
        Pad(JoyButton.A);
        Press(Key.K);
        Check(menu.Listening && menu.Notice.Contains("player 1, pass") && !Saved(), $"a key in use is refused: {menu.Notice}");
        Press(Key.Kp6);
        Check(menu.Listening && menu.Notice.Contains("player 2, shoot"), $"also one of the other side: {menu.Notice}");
        Press(Key.Escape);
        Check(!menu.Listening && menu.Now == Menu.Page.Settings, "Escape only cancels the rebinding");
        Pad(JoyButton.A);
        Press(Key.V);
        Check(home.Bindings[(int)Button.Shoot] == Key.V && Saved(), "a free key is bound and saved");
        var (freshHome, freshAway) = (new Controls(false), new Controls(true));
        new Settings(freshHome, freshAway) { Path = path }.Load();
        Check(freshHome.Bindings.SequenceEqual(home.Bindings) && freshAway.Bindings.SequenceEqual(away.Bindings), "keys load again");
        Forget();

        // The chosen match comes back the next time, and a damaged file does no harm.
        var chosen = new Fixture { TwoPlayers = true, Half = 3, Level = 0, Hour = 1 };
        chosen.Teams[0] = Lineup.Of(2, Shape.ThreeFiveTwo).Swap(3, 9).Swap(1, 9);
        chosen.Teams[0] = chosen.Teams[0].With(9, Roles.Of(Positions.Line(chosen.Teams[0].Position(9)))[^1]);
        chosen.Teams[1] = Lineup.Of(3);
        settings.Remember(chosen);
        var recalled = new Fixture();
        fresh = new Settings(home, away) { Path = path };
        fresh.Load();
        fresh.Recall(recalled);
        Check(recalled.Teams[0].Equals(chosen.Teams[0]) && recalled.Teams[1].Equals(chosen.Teams[1]) && (recalled.TwoPlayers, recalled.Half, recalled.Level, recalled.Hour) == (true, 3, 0, 1),
            "clubs, line-ups and the kind of match are remembered");
        using (var damaged = FileAccess.Open(path, FileAccess.ModeFlags.Write))
            damaged.StoreString("[game]\nquality=77\nassist=-3\ncrowd=9.0\n[match]\nhalf=\"x\"\nlevel=99\n[home]\nclub=12\nshape=-1\nplayers=PackedInt32Array(40, 3, 3)\nroles=PackedInt32Array(-1, 500)\n");
        fresh = new Settings(home, away) { Path = path };
        fresh.Load();
        fresh.Recall(recalled = new Fixture());
        Check(fresh.Quality is >= 0 and < 3 && fresh.Assist == 0 && fresh.Crowd == 1 && recalled.Teams[0].Club == 0 && recalled.Level == 2 && recalled.Half is >= 0 and < 4, "a damaged settings file does no harm");
        Forget();

        menu.Open(Menu.Page.Settings);
        Point("Credits and licences");
        Pad(JoyButton.A);
        Check(menu.Now == Menu.Page.Credits, "the credits open from the settings");
        Pad(JoyButton.B);
        Check(menu.Now == Menu.Page.Settings, "and lead back to them");
        bool closed = false;
        menu.Close = () => closed = true;
        menu.Open(Menu.Page.Setup);
        Point("Quit");
        Pad(JoyButton.A);
        Check(closed, "the game can be left from its menu");
        layer.QueueFree();

        // A match that fails ends in the menu with a word about it, and the next one can begin.
        Game.Enter(Game.Stage.Live);
        Game.Pause("The controller has lost its connection");
        Check(Game.stage == Game.Stage.Paused && Game.menu.Notice != "", "a lost controller pauses the match and says why");
        Game.Recover(new InvalidOperationException("a test of what happens when the game fails"));
        Check(Game.stage == Game.Stage.Menu && Game.menu.Notice.Contains("went wrong"), "a failure leads back to the menu");
    }

    // Button sequences and the orders they must give.
    private void Buttons()
    {
        GD.Print("Buttons");
        var pad = new Controls(false);
        // The style in which the kick was finally asked for.
        var late = Style.Normal;
        Command Play(int hold, params Button[] held) => Sequence((hold, held));
        Command Sequence(params (int Ticks, Button[] Held)[] steps)
        {
            Arena();
            pad.Clear();
            var given = new Command();
            late = Style.Normal;
            void Keep(Command c)
            {
                if (c.Action != Act.None && given.Action == Act.None || c.Trick != Trick.None || c.Call != Call.None) given = c;
                if (c.Style != Style.Normal) late = c.Style;
                m.Step(new Command());
            }
            pad.Read(false, m);
            foreach (var (ticks, held) in steps.Append((8, [])))
            {
                Hold(pad, held);
                for (int i = 0; i < ticks; i++) Keep(pad.Read(false, m));
            }
            return given;
        }
        void Gives(string what, Command c, Act act, Style style = Style.Normal, Trick trick = Trick.None) =>
            Check(c.Action == act && c.Style == style && c.Trick == trick, $"{what}: {c.Action} {c.Style} {c.Trick}");
        Gives("pass", Play(6, Button.Pass), Act.Pass);
        Gives("RB + pass", Play(6, Button.Press, Button.Pass), Act.Pass, Style.Driven);
        Check(Play(6, Button.Switch, Button.Pass).GiveGo, "LB + pass runs on for the return");
        Gives("through", Play(6, Button.Through), Act.Through);
        Gives("RB + through", Play(6, Button.Press, Button.Through), Act.Through, Style.Driven);
        Gives("LB + through", Play(6, Button.Switch, Button.Through), Act.Through, Style.Chip);
        Gives("lob", Play(6, Button.Cross), Act.Loft);
        var soft = Play(6, Button.Shoot);
        var hard = Play(Controls.FullCharge, Button.Shoot);
        Gives("shot", soft, Act.Shoot);
        Check(hard.Power > .98f && soft.Power < .5f, $"holding longer shoots harder ({soft.Power:F2}, {hard.Power:F2})");
        Gives("RB + shot", Play(6, Button.Press, Button.Shoot), Act.Shoot, Style.Finesse);
        Gives("LB + shot", Play(6, Button.Switch, Button.Shoot), Act.Shoot, Style.Chip);
        Gives("LB + RB + shot", Play(6, Button.Switch, Button.Press, Button.Shoot), Act.Shoot, Style.Power);
        Gives("LB + RB + through", Play(6, Button.Switch, Button.Press, Button.Through), Act.Through, Style.Power);
        Gives("RB + lob", Play(6, Button.Press, Button.Cross), Act.Loft, Style.Driven);
        Gives("LB + lob", Play(6, Button.Switch, Button.Cross), Act.Cross);
        Check(Sequence((6, [Button.Shoot]), (1, []), (3, [Button.Shoot])).Action == Act.Shoot && late == Style.Low, $"shot, shot: {late}");
        Check(Sequence((6, [Button.Press, Button.Shoot]), (1, [Button.Press]), (3, [Button.Press, Button.Shoot])).Action == Act.Shoot && late == Style.Low, $"RB + shot, shot: {late}");
        Check(Sequence((6, [Button.Switch, Button.Cross]), (1, [Button.Switch]), (3, [Button.Switch, Button.Cross])).Action == Act.Cross && late == Style.Low, $"cross, cross: {late}");
        Check(Sequence((4, [Button.Switch, Button.Cross]), (1, [Button.Switch]), (2, [Button.Switch, Button.Cross]), (1, [Button.Switch]), (2, [Button.Switch, Button.Cross])).Action == Act.Cross && late == Style.Ground, $"cross three times: {late}");
        Gives("RB alone", Play(6, Button.Press), Act.Support);
        Gives("cross then pass", Sequence((6, [Button.Switch, Button.Cross]), (4, [Button.Cross, Button.Pass])), Act.None, trick: Trick.FakeShot);
        Gives("shot then pass", Sequence((6, [Button.Shoot]), (4, [Button.Shoot, Button.Pass])), Act.None, trick: Trick.FakeShot);
        Gives("LB alone", Play(6, Button.Switch), Act.Switch);
        Gives("stick flicked sideways", Play(6, Button.LookUp), Act.None, trick: Trick.Feint);
        Gives("stick held sideways", Play(40, Button.LookUp), Act.None, trick: Trick.Roll);
        Gives("stick forward", Play(6, Button.LookRight), Act.None, trick: Trick.Stepover);
        Gives("stick back", Play(6, Button.LookLeft), Act.None, trick: Trick.Drag);
        Gives("LB + stick", Play(6, Button.Switch, Button.LookUp), Act.None, trick: Trick.Spin);
        Gives("RT + stick", Play(6, Button.Sprint, Button.LookRight), Act.None, trick: Trick.Knock);
        Check(Play(2, Button.TacticRight).Call == Call.Bolder && Play(2, Button.TacticLeft).Call == Call.Calmer, "right and left on the D-pad change the mentality");
        Check(Sequence((2, [Button.TacticUp]), (2, []), (2, [Button.TacticUp])).Call == Call.Trap && Sequence((2, [Button.TacticDown]), (2, []), (2, [Button.TacticLeft])).Call == Call.Possession,
            "up and down open the quick tactics");
        // The same buttons in defence.
        Command Defend(Button button, int ticks = 1)
        {
            Arena();
            m.GiveBall(20);
            pad.Clear();
            pad.Read(false, m);
            Input.ParseInputEvent(new InputEventKey { Keycode = pad.Bindings[(int)button], Pressed = true });
            Input.FlushBufferedEvents();
            for (int i = 0; i < ticks; i++) pad.Read(false, m);
            var c = pad.Read(false, m);
            Input.ParseInputEvent(new InputEventKey { Keycode = pad.Bindings[(int)button], Pressed = false });
            Input.FlushBufferedEvents();
            return c;
        }
        Check(Defend(Button.Pass).Contain && Defend(Button.Press).Press && Defend(Button.Through).Rush && Defend(Button.Shield).Jockey, "A contains, RB presses, Y calls the keeper, LT jockeys");
        Check(Defend(Button.Shoot, 20).Pull && !Defend(Button.Shoot).Pull, "B held pulls the shirt, B tapped does not");
    }

    private static V Park(int id) => new(id * 2 - 22, id < 11 ? 31 : -31);

    // A match in open play with player 9 on the ball facing the away goal.
    private void Arena(uint seed = 7)
    {
        m = new Match(seed);
        tape = new Tape();
        Game.cast.Dress(Game.fixture);
        while (m.State != Phase.Play) m.Step(default(Command));
        tape.Load(m, People);
        m.GiveBall(9);
    }

    // One tick in which only the active players are free to move. Returns what the picture shows of one player.
    private BodyFrame Tick(int[] active, Command home = default, Command? away = null, int watch = 9)
    {
        foreach (var p in m.Players)
            if (!active.Contains(p.Id)) (p.P, p.Velocity) = (Park(p.Id), default);
        m.Step(home, away);
        var picture = Show(home, away);
        if (!m.Players.All(p => float.IsFinite(p.P.X + p.P.Y) && p.Stamina is >= 0 and <= 1) || !float.IsFinite(m.Ball.P.X + m.Ball.P.Y + m.Ball.H))
            throw new InvalidOperationException($"The match broke at tick {m.Tick}");
        return picture.Bodies[watch];
    }

    private Picture Show(Command? home = null, Command? away = null)
    {
        tape.Record(home, away);
        var picture = tape.Read(tape.Now - Tape.Lag).A;
        for (int i = 0; i < 22; i++) People[i].Render(picture.Bodies[i], tape.Now / 120f, 0);
        return picture;
    }

    private bool Upright(int id) => Mathf.Abs(People[id].HipsPitch) < .45f && Mathf.Abs(People[id].HipsRoll) < .2f && People[id].HipsY > .72f;

    // Boots on the ground, steps that hold their place and a body that faces its way.
    private void Run(string name, int ticks, int from, Func<int, Command> drive, float pace, float facing, bool carries = false)
    {
        GD.Print(name);
        Arena();
        var runner = People[9];
        var last = new Vector3[2];
        float deepest = 9, highest = 0, slip = 0, turn = 0, off = 0, heading = 0;
        int planted = 0, samples = 0;
        bool carried = true;
        for (int t = 0; t < ticks; t++)
        {
            Tick([9], drive(t));
            carried &= m.Carrier == 9 || t < 3;
            float yaw = Mathf.Atan2(-runner.Forward.X, -runner.Forward.Z);
            for (int i = 0; i < 2 && t > from; i++)
            {
                deepest = Mathf.Min(deepest, runner.SoleHeight(i));
                highest = Mathf.Max(highest, runner.SoleHeight(i));
                if (!runner.Planted(i)) continue;
                planted++;
                slip += new Vector2(runner.SoleAt(i).X - last[i].X, runner.SoleAt(i).Z - last[i].Z).Length() * 120;
            }
            if (t > from)
            {
                samples++;
                turn = Mathf.Max(turn, Mathf.Abs(Mathf.AngleDifference(heading, yaw)));
                var v = m.Players[9].Velocity;
                if (v.Length() > 3) off = Mathf.Max(off, 1 - runner.Forward.Dot(new Vector3(v.X, 0, -v.Y).Normalized()));
            }
            for (int i = 0; i < 2; i++) last[i] = runner.SoleAt(i);
            heading = yaw;
        }
        float speed = m.Players[9].Velocity.Length();
        GD.Print($"  speed {speed:F2} m/s, soles {deepest:F3} to {highest:F3} m, a foot planted {planted * 100 / samples} % of the time sliding {slip / Math.Max(1, planted):F2} m/s, turn {turn:F3} rad per tick, facing error {off:F3}");
        Check(deepest > -.012f, $"{name}: boots do not cut into the pitch");
        Check(planted > samples * .15f && slip / Math.Max(1, planted) < .35f, $"{name}: standing feet hold their place");
        Check(turn < .12f && off < facing, $"{name}: turns smoothly and faces its way");
        Check(speed > pace && (!carries || carried), $"{name}: keeps its pace{(carries ? " and the ball" : "")}");
    }

    // Press a button until the simulation reports the touch.
    private Touch Strike(int[] active, Command press, int actor = 9)
    {
        for (int t = 0; t < 90; t++)
        {
            Tick(active, press);
            var p = m.Players[actor];
            if (p.LastAction == m.Tick && p.Contact != Touch.Control) return p.Contact;
        }
        return Touch.None;
    }

    private void Strikes()
    {
        GD.Print("Kicks");
        foreach (var (name, order, touch, speed, swing) in new[]
        {
            ("pass", new Command { Action = Act.Pass, Move = V.UnitY }, Touch.Instep, 6f, .5f),
            ("lob", new Command { Action = Act.Loft, Move = V.UnitX, Power = .6f }, Touch.Instep, 8f, .5f),
            ("shot", new Command { Action = Act.Shoot, Power = .9f }, Touch.Laces, 20f, .9f),
            ("finesse shot", new Command { Action = Act.Shoot, Power = .7f, Style = Style.Finesse }, Touch.Laces, 16f, .7f),
            ("low shot", new Command { Action = Act.Shoot, Power = .6f, Style = Style.Low }, Touch.Laces, 18f, .7f),
            ("chip", new Command { Action = Act.Shoot, Power = .6f, Style = Style.Chip }, Touch.Laces, 6f, .5f)
        })
        {
            Arena();
            var p = m.Players[9];
            (p.P, p.Face) = (new V(36, 2), V.UnitX);
            m.Ball = new Ball { P = new V(36.5f, 2), H = MathGame.R };
            for (int t = 0; t < 40; t++) Tick([9, 8]);
            m.Players[8].P = p.P + new V(-.3f, 7);
            var got = Strike([9, 8], order);
            float left = m.Ball.Velocity.Length(), gap = 9, leg = 0;
            bool up = false;
            for (int t = 0; t < 200; t++)
            {
                var seen = Tick([9, 8]);
                if (Mathf.Abs(seen.Age) < .001f) gap = People[9].ToeAt(seen.Foot).DistanceTo(seen.Target) - MathGame.R;
                if (t < 50) leg = Mathf.Max(leg, People[9].ThighAngle(p.KickFoot));
                up |= t > 80 && Upright(9);
            }
            GD.Print($"  {name}: {left:F1} m/s, boot to ball {gap * 100:F1} cm, thigh {leg:F2} rad");
            Check(got == touch && left > speed, $"{name}: struck with the {touch.ToString().ToLowerInvariant()}");
            Check(Mathf.Abs(gap) < .05f, $"{name}: the boot meets the ball");
            Check(leg > swing, $"{name}: the leg follows through");
            Check(up, $"{name}: recovers its balance (pitch {People[9].HipsPitch:F2}, roll {People[9].HipsRoll:F2}, hips {People[9].HipsY:F2} m)");
        }
    }

    private void Skills()
    {
        GD.Print("Skill moves");
        foreach (var trick in new[] { Trick.Feint, Trick.Roll, Trick.Stepover, Trick.Drag, Trick.Spin, Trick.FakeShot })
        {
            Arena();
            for (int t = 0; t < 60; t++) Tick([9], new Command { Move = V.UnitX });
            Tick([9], new Command { Move = V.UnitX, Trick = trick, Look = V.UnitY });
            bool began = m.Players[9].Trick == trick, kept = true;
            float jump = 0;
            Vector3 hips = People[9].Position;
            for (int t = 0; t < 150; t++)
            {
                Tick([9], new Command { Move = V.UnitX });
                kept &= m.Carrier == 9;
                jump = Mathf.Max(jump, People[9].Position.DistanceTo(hips));
                hips = People[9].Position;
            }
            Check(began && kept && jump < .09f && Upright(9), $"{trick}: starts, keeps the ball and flows (largest step {jump * 100:F1} cm per tick)");
        }
    }

    // A free kick over a jumping wall, a corner to a marked place and a penalty, taken with the sticks and buttons.
    private void DeadBalls()
    {
        GD.Print("Set pieces");
        Set(Phase.FreeKick, new(30, 5));
        while (!m.Placed) Pass(new Command { Look = V.UnitY });
        var taker = m.Players[m.Last];
        int run = m.Tick;
        float leap = 0, sole = 9, launch = 0, gap = 9;
        bool struck = false;
        for (int t = 0; t < 420 && m.State == Phase.Play; t++)
        {
            var seen = Pass(new Command { Action = t == 0 ? Act.Shoot : Act.None, Power = .7f, Move = V.UnitY }, new Command { Rush = m.Tick > run + 40 });
            if (!struck && taker.LastAction == m.Tick) (struck, launch) = (true, m.Ball.Velocity.Length());
            var a = seen.Bodies[taker.Id];
            if (struck && Mathf.Abs(a.Age) < .001f) gap = People[taker.Id].ToeAt(a.Foot).DistanceTo(a.Target) - MathGame.R;
            for (int i = 12; i < 22; i++)
            {
                leap = Mathf.Max(leap, seen.Bodies[i].Position.Y);
                if (seen.Bodies[i].Position.Y > .3f) sole = Mathf.Min(sole, People[i].Position.Y + Mathf.Min(People[i].SoleHeight(0), People[i].SoleHeight(1)));
            }
        }
        GD.Print($"  free kick {launch:F1} m/s, boot to ball {gap * 100:F1} cm, wall {leap:F2} m up, soles {sole:F2} m");
        Check(struck && launch > 17 && Mathf.Abs(gap) < .05f, "the free kick is struck after a run-up, boot on ball");
        Check(leap > .35f && sole > .2f, "the wall jumps, feet and all");

        Set(Phase.Corner, new(MathGame.End - .45f, 33.55f));
        while (!m.Placed) Pass(default);
        var before = m.Routine.Mark;
        for (int t = 0; t < 40; t++) Pass(new Command { Move = -V.UnitY });
        var mark = m.Routine.Mark;
        Check(before.Y - mark.Y > 2, "the stick moves the mark of a corner");
        var down = new V(99, 99);
        bool flew = false;
        for (int t = 0; t < 500 && down.X > 90; t++)
        {
            Pass(new Command { Action = t == 0 ? Act.Cross : Act.None, Power = .5f });
            flew |= m.Ball.Lift > 1 && m.Ball.Velocity.Length() > 10;
            if (flew && m.Ball.Lift < 0 && m.Ball.H < 2.2f) down = m.Ball.P;
            else if (flew && m.Players.Any(p => p.LastAction == m.Tick)) break;
        }
        Check(flew && (down.X > 90 || V.Distance(down, mark) < 4.5f), $"the corner comes down near the mark ({(down.X > 90 ? "headed before" : $"{V.Distance(down, mark):F1} m off")})");

        Set(Phase.Penalty, default);
        for (int t = 0; t < 70; t++) Pass(default);
        Check(m.State == Phase.Penalty && m.Ball.Velocity == V.Zero, "a penalty waits for the taker");
        bool shot = false;
        float aim = 0;
        for (int t = 0; t < 420 && m.State == Phase.Penalty; t++)
        {
            Pass(new Command { Action = t == 10 ? Act.Shoot : Act.None, Power = .5f, Move = t < 5 ? V.UnitX : V.UnitY * .6f });
            if (!shot && m.Ball.Velocity.X > 10) (shot, aim) = (true, m.Ball.P.Y + m.Ball.Velocity.Y * (MathGame.End - m.Ball.P.X) / m.Ball.Velocity.X);
        }
        Check(shot && aim is > .8f and < 4.5f, $"the penalty goes to the side the stick points to ({aim:F1} m)");

        void Set(Phase kind, V spot)
        {
            Arena();
            m.Stage(kind, 0, spot);
        }
        Picture Pass(Command home, Command? away = null)
        {
            m.Step(home, away);
            return Show(home, away);
        }
    }

    // The marker of a shot, and the jolt and the thump of a power shot, with the whole game running and real keys.
    private void Markers()
    {
        GD.Print("Markers and power shots");
        var (match, sight) = (Game.match, Game.cast.Sight);
        void Begin(bool two)
        {
            Game.fixture.TwoPlayers = two;
            Game.Prepare(7);
            Game.Enter(Game.Stage.Live);
            match = Game.match;
            while (match.State != Phase.Play) match.Step(default(Command), two ? default(Command) : null);
        }
        void Go(int ticks, params Button[] held)
        {
            Hold(Game.home, held);
            for (int i = 0; i < ticks; i++)
            {
                Game.Step(Game.home.Read(Game.fixture.TwoPlayers, match, Game.director.Steer), Game.fixture.TwoPlayers ? default(Command) : null);
                Game.Picture(1 / 120f, 0);
            }
        }

        foreach (bool two in new[] { false, true })
        {
            Begin(two);
            match.Stage(Phase.FreeKick, 0, new V(30, 5));
            for (int i = 0; i < 1500 && !match.Placed; i++) Go(1);
            Go(60);
            float quiet = sight.Wide;
            bool shown = sight.Shown;
            // Along the goal and past both posts.
            float jump = 0;
            foreach (var way in new[] { Button.Right, Button.Left })
                for (int i = 0; i < 260; i++)
                {
                    var last = sight.Spot;
                    Go(1, way);
                    jump = Mathf.Max(jump, last.DistanceTo(sight.Spot));
                }
            Check(jump < .1f, $"free kick: the marker glides, {jump * 100:F0} cm at most from one tick to the next");
            Go(Controls.FullCharge - 4, Button.Shoot);
            Check(shown && sight.Shown && sight.Wide > 1.3f * quiet, $"free kick, {(two ? "two players" : "one player")}: the marker grows from {quiet:F2} to {sight.Wide:F2} m");
            for (int i = 0; i < 300 && match.Placed; i++) Go(1);
            Go(2);
            Check(!sight.Shown, "and is gone once the ball is away");
        }

        Begin(false);
        match.Stage(Phase.Penalty, 0, default);
        Go(70);
        float small = sight.Wide;
        bool seen = sight.Shown;
        Go(Controls.FullCharge, Button.Shoot);
        float full = sight.Wide;
        Go(30, Button.Shoot);
        Check(seen && sight.Shown && full > 1.3f * small && sight.Wide > 1.3f * full, $"penalty: the marker grows from {small:F2} to {full:F2} m with power, and to {sight.Wide:F2} m when the button is held on");
        Go(1);

        bool any = false;
        foreach (bool two in new[] { false, true })
            for (int team = two ? 0 : 1; team < 2; team++)
            {
                Begin(two);
                match.Stage(Phase.Penalty, team, default);
                for (int i = 0; i < 200; i++) { Go(1); any |= sight.Shown; }
            }
        Check(!any, "nobody sees a marker at the other side's penalty or with two players at one screen");

        // The same power shot with and without the shake.
        var looks = new System.Collections.Generic.List<Vector3>[2];
        int struck = 0;
        bool thump = false;
        for (int k = 0; k < 2; k++)
        {
            Begin(false);
            Game.director.Shakes = k == 1;
            foreach (var p in match.Players.Where(p => p.Id != 9 && !p.Keeper)) (p.P, p.Velocity) = (Park(p.Id), default);
            match.Players[9].P = new V(28, 0);
            match.Ball = new Ball { P = new V(28.5f, 0), H = MathGame.R };
            match.GiveBall(9);
            looks[k] = [];
            Go(1);
            Go(20, Button.Switch, Button.Press, Button.Shoot);
            for (int i = 0; i < 200; i++)
            {
                Go(1);
                if (match.Players[9].LastAction == match.Tick) (struck, thump) = (i, Game.audio.Thumps);
                looks[k].Add(Game.camera.GlobalTransform.Basis.Z);
            }
        }
        float Apart(int from, int to) => Enumerable.Range(from, to - from).Max(i => looks[0][i].DistanceTo(looks[1][i]));
        Check(struck > 0 && thump, "a power shot has a sound of its own");
        Check(Apart(0, struck) < 1e-6f && Apart(struck, struck + 40) > .0015f && Apart(struck + 70, 200) < 1e-6f,
            $"the camera jolts by {Mathf.RadToDeg(Apart(struck, struck + 40)):F2} degrees and is still again within half a second");
        Game.director.Shakes = true;
        Game.fixture.TwoPlayers = false;
    }

    // Away player 12 stands on the ball and home player 9 meets him from the front, from close by or at pace.
    private void Tackles()
    {
        foreach (bool slide in new[] { false, true })
        {
            string name = slide ? "sliding tackle" : "standing tackle";
            GD.Print(name);
            Arena();
            Player a = m.Players[9], o = m.Players[12];
            (o.P, o.Face, o.Velocity) = (default, V.UnitX, default);
            (a.P, a.Face, a.Velocity) = (new V(slide ? 8 : 1.35f, 0), -V.UnitX, new V(slide ? -7 : 0, 0));
            m.GiveBall(12);
            m.Ball = new Ball { P = new V(.45f, 0), H = MathGame.R };
            for (int t = 0; t < (slide ? 0 : 20); t++) Tick([9, 12], new Command(), new Command());
            float lowest = 9, thigh = 0;
            bool touched = false, lost = false, slid = false;
            for (int t = 0; t < 300; t++)
            {
                bool go = !touched && t < 90 && (!slide || V.Distance(a.P, m.Ball.P) < 3.1f);
                var seen = Tick([9, 12], new Command { Move = slide ? -V.UnitX : default, Sprint = slide, Action = go ? slide ? Act.Slide : Act.Tackle : Act.None }, new Command { Move = V.UnitX * .001f });
                slid |= seen.Slide;
                lowest = Mathf.Min(lowest, People[9].HipsY);
                thigh = Mathf.Max(thigh, Mathf.Max(People[9].ThighAngle(0), People[9].ThighAngle(1)));
                if (a.LastAction == m.Tick && a.Contact == Touch.Tackle && !touched) (touched, lost) = (true, m.Carrier != 12);
            }
            GD.Print($"  hips down to {lowest:F2} m, thigh {thigh:F2} rad");
            Check(touched && lost, $"{name}: wins the ball");
            Check(slid == slide && (slide ? lowest < .5f : lowest > .6f && thigh > .5f), $"{name}: {(slide ? "goes to ground" : "lunges on its feet")}");
            Check(Upright(9), $"{name}: gets up again");
        }
    }

    private void Header()
    {
        GD.Print("Header");
        Arena();
        var p = m.Players[9];
        (p.P, p.Face, p.Velocity, p.Cooldown) = (new V(10, 0), V.UnitX, default, 0);
        m.Last = 8;
        m.Release(new Ball { P = new V(17, 0), H = 1.6f, Lift = 5.4f, Velocity = new V(-8, 0) });
        float rest = 0, peak = 0;
        var touch = Touch.None;
        for (int t = 0; t < 260; t++)
        {
            Tick([9], new Command { Action = t == 60 ? Act.Shoot : Act.None });
            if (t == 5) rest = People[9].HipsY;
            if (p.LastAction == m.Tick && p.Contact == Touch.Header) touch = Touch.Header;
            peak = Mathf.Max(peak, People[9].HipsY);
        }
        GD.Print($"  hips from {rest:F2} to {peak:F2} m");
        Check(touch == Touch.Header, "a high ball is headed");
        Check(peak > rest + .12f && Upright(9), "the player jumps for it and lands on his feet");
    }

    // Shots at the away keeper from many places, played by the real simulation.
    private void Saves()
    {
        GD.Print("Saves");
        int saves = 0, right = 0, left = 0, wrong = 0, down = 0;
        float worst = 0, low = 9, high = 0;
        foreach (float y in new[] { -9f, -3f, 3f, 9f })
            foreach (float at in new[] { -2.4f, -1.2f, 1.2f, 2.4f })
                foreach (float height in new[] { .2f, 1.7f })
                {
                    Arena(11);
                    var k = m.Players[11];
                    for (int t = 0; t < 40; t++) Tick([11], watch: 11);
                    m.Last = 9;
                    var ball = new Ball { P = new V(32, y), H = MathGame.R };
                    ball.Launch(new V(MathGame.End, at), height, 21);
                    m.Release(ball, true);
                    float roll = 0, reach = 0, side = 0;
                    int saved = -1;
                    bool up = false;
                    for (int t = 0; t < 420 && (saved < 0 || t < saved + 230); t++)
                    {
                        var seen = Tick([11], watch: 11);
                        if (saved < 0 && k.SaveTick == m.Tick) (saved, side) = (t, (k.SaveX - k.P.X) * k.Face.Y - (k.SaveY - k.P.Y) * k.Face.X);
                        if (m.Tick == k.SaveTick + Tape.Lag) worst = Mathf.Max(worst, People[11].GloveGap(seen.Target));
                        if (saved < 0) continue;
                        up |= t > saved + 60 && Upright(11);
                        reach = Mathf.Max(reach, People[11].HandHeight());
                        if (Mathf.Abs(People[11].HipsRoll) > Mathf.Abs(roll)) roll = People[11].HipsRoll;
                    }
                    if (saved < 0) continue;
                    saves++;
                    if (roll < -.3f) right++; else if (roll > .3f) left++;
                    if (height > 1) high = Mathf.Max(high, reach); else low = Mathf.Min(low, reach);
                    if (Mathf.Abs(side) > .6f && Mathf.Abs(roll) > .3f && Mathf.Sign(roll) == Mathf.Sign(side)) wrong++;
                    if (!up) down++;
                }
        GD.Print($"  {saves} of 32 saved, dives {right} right and {left} left, {wrong} the wrong way, {down} not back on their feet, palm to ball centre at worst {worst:F2} m, hands {low:F2} to {high:F2} m");
        Check(saves is >= 12 and <= 28, "the keeper stops many of these shots, not all");
        Check(right > 2 && left > 2 && wrong == 0, "he dives to both sides, always towards the ball");
        Check(worst < .24f, "his gloves meet the ball");
        Check(high > low + .3f, "high shots are reached higher than low ones");
        Check(down == 0, "he gets up after every save");
    }
}
