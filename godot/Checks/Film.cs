using Godot;
using FootballSim;
using System;
using System.Linq;
using System.Collections.Generic;

// --film=MOVE[:N],MOVE[:N]...: every picture of the Nth such move of a CPU match, saved to the user data folder as film-MOVE-N-0001.png and so on.
// MOVE is a kick (pass, through, loft, cross, shot, clear), power (a power shot), header, save, dive, catch (in a dive), chest, block, stab, slide, duel, fall, stumble, cheer, scorer, goal, touch, start, stop, turn, run or a tick.
// Or else one of the kicks that somebody at the keyboard takes, with everything on the screen: freekick, penalty or powershot.
// --fps=30, 60 or 120 (60)     --from=side, front, back or television (side)     --before=1.0 --after=1.2 seconds     --alone hides everybody else     --seed, --clubs, --hour as for --stills
internal sealed class Film : Checks
{
    private sealed record Take(string Name, int Number)
    {
        public int Found, Tick = int.MaxValue, Who;
        public Vector3 Spot, Ahead;
        public bool Played => Keys.ContainsKey(Name);
    }

    // Which keys are held from when to when, in ticks after the taker is ready.
    private static readonly Dictionary<string, (int From, int To, Button Key)[]> Keys = new()
    {
        ["freekick"] = [(20, 90, Button.Right), (100, 150, Button.Left), (170, 192, Button.Shoot)],
        ["penalty"] = [(60, 86, Button.Shoot), (70, 260, Button.Up), (70, 260, Button.Left)],
        ["powershot"] = [(0, 190, Button.Right), (0, 130, Button.Sprint), (142, 184, Button.Up), (138, 176, Button.Switch), (138, 176, Button.Press), (142, 170, Button.Shoot)]
    };
    private int ready;

    // What the person at the keyboard does at this tick of a take.
    private Command? Hands()
    {
        var take = takes[now];
        if (!take.Played) return null;
        if (take.Name != "freekick" || Game.match.Placed) ready++;
        Hold(Game.home, [.. Keys[take.Name].Where(k => ready >= k.From && ready < k.To).Select(k => k.Key)]);
        return Game.home.Read(false, Game.match, Game.director.Steer);
    }

    private readonly Take[] takes;
    private readonly string from = Game.Option("--from") ?? "side";
    private readonly int fps = int.Parse(Game.Option("--fps") ?? "60"),
        before = (int)(120 * float.Parse(Game.Option("--before") ?? "1.0")), after = (int)(120 * float.Parse(Game.Option("--after") ?? "1.2"));
    private readonly bool alone = Game.Option("--alone") != null;
    private int now, saved = -1;

    public Film(Game game, string moves) : base(game)
    {
        takes = [.. moves.ToLowerInvariant().Split(',').Select(m => m.Split(':')).Select(m => new Take(m[0], m.Length > 1 ? int.Parse(m[1]) : 1))];
        Stills.Choose(game);
        Restart();
        while (takes.Any(t => !t.Played && t.Found < t.Number) && game.match.State != Phase.Finished)
        {
            game.Step(null, null);
            foreach (var take in takes)
                for (int i = 0; i < 22 && !take.Played && take.Found < take.Number; i++)
                {
                    if (!(int.TryParse(take.Name, out int tick) ? game.match.Tick == tick && i == game.match.Last : Starts(take.Name, i)) || ++take.Found < take.Number) continue;
                    var body = game.tape.Read(game.tape.Now).A.Bodies[i];
                    (take.Who, take.Tick, take.Spot, take.Ahead) = (i, game.match.Tick, body.Position, new Vector3(-Mathf.Sin(body.Heading), 0, -Mathf.Cos(body.Heading)));
                    GD.Print($"{take.Name} {take.Number}: player {i}, tick {take.Tick}, {body.Speed:F1} m/s");
                }
        }
        takes = [.. takes.Where(t => t.Played || t.Tick < int.MaxValue).OrderBy(t => t.Tick)];
        if (from != "television")
        {
            game.stadium.Detail = 0;
            game.camera.CullMask &= ~Stadium.Bowl;
        }
        Restart();
        if (takes.Length > 0) Wind();
    }

    private void Restart()
    {
        Game.Prepare();
        Game.Enter(Game.Stage.Live);
        Game.tape.Foresight.Blind = true;
    }

    // Play on, or once more from the start, to where the next take begins. The poses settle over half a second before the first picture.
    private void Wind()
    {
        saved = -1;
        if (takes[now].Played)
        {
            Restart();
            var match = Game.match;
            while (match.State != Phase.Play) match.Step(null, null);
            ready = 0;
            if (takes[now].Name == "powershot") Break(match);
            else match.Stage(takes[now].Name == "penalty" ? Phase.Penalty : Phase.FreeKick, 0, new(31, 7));
            for (int i = 0; i < 60 || takes[now].Name == "freekick" && !match.Placed; i++)
            {
                Game.Step(default(Command), null);
                Game.Picture(1 / 120f, 0);
            }
            takes[now].Tick = match.Tick;
            return;
        }
        int first = takes[now].Tick - before;
        if (Game.match.Tick > first - 80) Restart();
        // The tape needs only the last seconds before it.
        while (Game.match.Tick < first - 400) Game.match.Step(null, null);
        while (Game.match.Tick < first)
        {
            Game.tape.Foresight.Blind = Game.match.Tick < first - 80;
            Game.Step(null, null);
            if (Game.match.Tick > first - 60) Game.Picture(1 / 120f, 0);
        }
    }

    // A forward away on his own, with everybody but the goalkeeper behind him.
    private static void Break(Match match)
    {
        foreach (var p in match.Players)
            if (!p.Keeper) (p.P, p.Velocity) = (new(Math.Min(p.P.X, 8), p.P.Y), default);
        match.Players[9].P = new(22, -3);
        match.Ball = new Ball { P = new(22.5f, -3), H = MathGame.R };
        match.GiveBall(9);
    }

    public override bool Stepping => false;
    public override bool Drawing => false;

    // Whether a move begins at the latest tick.
    private bool Starts(string name, int i)
    {
        var tape = Game.tape;
        BodyFrame b = tape.Read(tape.Now).A.Bodies[i], old = tape.Read(tape.Now - 48).A.Bodies[i], just = tape.Read(tape.Now - 1).A.Bodies[i];
        bool now = b.Age == 0;
        // Course and speed six tenths of a second ago, against now and a tick ago.
        var then = tape.Read(tape.Now - 72).A.Bodies[i];
        bool Turned(BodyFrame x) => x.Speed > 2.5f && then.Speed > 2.5f && Mathf.Abs(Mathf.AngleDifference(then.Course, x.Course)) > 1.6f;
        return name switch
        {
            "header" => now && b.Contact == Touch.Header,
            "save" => now && b.Contact == Touch.Save,
            "dive" => now && b.Contact == Touch.Save && b.Dive != 0,
            "catch" => b.Keeper && b.Holding && !just.Holding && b.Dive != 0,
            "chest" => now && b.Contact == Touch.Chest,
            "block" => now && b.Contact == Touch.Block,
            "stab" => now && b.Contact is Touch.Tackle or Touch.Block && !b.Slide,
            "slide" => now && b.Contact == Touch.Tackle && b.Slide,
            "duel" => b.Brace.Length() > .5f && old.Brace.Length() < .1f && just.Brace.Length() <= .5f && b.Speed > 2.5f,
            "fall" => b.Fall < .004f,
            "stumble" => b.Stumble < .004f,
            "cheer" => b.Cheer >= 0 && just.Cheer < 0,
            "scorer" => i == Game.match.Last && Game.match.State == Phase.Goal && Game.match.Break == Match.GoalBreak,
            "goal" => i == 0 && Game.match.State == Phase.Goal && Game.match.Break == Match.GoalBreak,
            "touch" => b.Tap < .004f && b.TouchKind == 3,
            "start" => b.Speed > 3 && just.Speed <= 3 && old.Speed < .8f,
            "stop" => b.Speed < 1 && just.Speed >= 1 && old.Speed > 4,
            "turn" => Turned(b) && !Turned(just),
            "run" => b.Speed > 7 && just.Speed <= 7,
            "power" => now && b.Contact == Touch.Laces && b.Style == Style.Power,
            _ => now && b.Contact is Touch.Instep or Touch.Laces && b.Kick.ToString().Equals(name, StringComparison.OrdinalIgnoreCase)
        };
    }

    public override void Frame()
    {
        if (now == takes.Length)
        {
            Finish(true);
            return;
        }
        var take = takes[now];
        // A picture can be read once the frame after it has begun.
        if (saved >= 0) Game.GetViewport().GetTexture().GetImage().SavePng(System.IO.Path.Combine(OS.GetUserDataDir(), $"film-{take.Name}-{take.Number}-{saved:D4}.png"));
        if (Game.match.Tick >= take.Tick + after)
        {
            if (++now < takes.Length) Wind();
            return;
        }
        for (int i = 0; i < 120 / fps; i++) Game.Step(Hands(), null);
        Game.Picture(1f / fps, 0);
        saved++;
        Game.hud.Shown = take.Played || from == "television";
        if (from == "television" || take.Played && take.Name != "powershot") return;
        if (take.Played) (take.Who, take.Spot, take.Ahead) = (9, Game.cast.People[9].Position, Vector3.Right);
        // A camera on the grass that follows the player only by turning, so that a sliding foot shows. It runs along with a staged shot.
        var side = take.Ahead.Cross(Vector3.Up);
        var place = take.Spot + (from switch { "front" => take.Ahead * 5, "back" => take.Ahead * -5, _ => side * 5.2f + take.Ahead }) + Vector3.Up * 1.1f;
        Game.director.SetFocus(5);
        Game.camera.Position = place;
        Game.camera.LookAt(Game.cast.People[take.Who].Position + Vector3.Up * .85f);
        Game.camera.Fov = 32;
        // Only what is near counts here. Without the rest a computer without a graphics card draws ten times as fast.
        foreach (var other in Game.cast.People)
            if (alone && other != Game.cast.People[take.Who] || other.Position.DistanceTo(Game.cast.People[take.Who].Position) > 6) other.Visible(false);
    }
}
