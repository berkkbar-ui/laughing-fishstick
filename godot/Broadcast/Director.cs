using Godot;
using FootballSim;
using System;
using V = System.Numerics.Vector2;

// Chooses the television picture: which camera, and which moment of the tape it shows. The match decides how long every
// stoppage lasts (Match.Break); the director only fills that time.
internal sealed class Director
{
    // Taker: behind a free kick at goal or a penalty. Box: from above the taker of a cross into the box. Party: the scorer among his team-mates, with
    // the stand behind them. Bench: a coach. Stand: the supporters who have something to cheer. ShotReplay: from behind the man who shoots. Best: a scene
    // from the reel.
    public enum View { Play, Taker, Box, Scorer, Party, Bench, Stand, Booking, Reaction, HighReplay, ShotReplay, LowReplay, Best, Ground }
    // Length of the wipe between scenes in ticks. The screen is covered at its middle, where the picture changes.
    private const int WipeTicks = 60;
    // The three angles of a goal, in ticks of the picture. Each runs slower around its moment: the first two around the strike, the last around the line.
    // From far out the ball is on its way for longer, and the second hurries to see it go in.
    private static readonly Slow High = new(430, 190, 60, .95f, .40f), Shot = new(400, 150, 90, .75f, .22f), Far = new(400, 110, 90, .90f, .22f), Low = new(430, 210, 100, .70f, .20f);
    private const float BestRate = .9f;
    // How long a scene of the reel lasts, and the parts of the intervals before the reel begins.
    private const int BestTicks = (int)((Reel.Before + Reel.After) / BestRate), Pause = 160, Winners = 620;
    private readonly Reel reel;
    private Reel.Scene[] best = [];
    private int bestAt;
    // The scene of the reel that is shown, or null.
    public Reel.Scene? Scene { get; private set; }

    private readonly Camera3D camera;
    public readonly BroadcastCamera Broadcast;
    private readonly CameraAttributesPractical lens = new() { DofBlurAmount = .055f };
    private Match match = null!;
    private Tape tape = null!;
    private Phase phase;
    // Ticks the camera takes to travel from behind a set piece to its place in the stand.
    private const int GlideTicks = 100;
    private int since, total, touched, subject = -1, wipeAt = -1000, cutAt, struckAt, glideAt = -1000;
    private Transform3D from;
    private float fromFov;
    private Incident booking;
    private Vector3 anchor, look;
    private float zoom;
    private bool fresh;

    public View Now { get; private set; }
    // The recorded tick to show, with its fraction.
    public double Moment { get; private set; }
    // The scene that is shown from the reel, if there is one. The replays of a goal end long after the tape has forgotten it: the reel keeps it for them.
    public Reel.Scene? Reeled => Now is View.HighReplay or View.ShotReplay or View.LowReplay ? reel.Goal : Scene;
    // The pictures around a moment.
    public (Picture A, Picture B, float T) Read(double moment) => Reeled?.Read(moment) ?? tape.Read(moment);
    public bool Replaying => Now is View.HighReplay or View.ShotReplay or View.LowReplay or View.Best;
    // How fast the moment moves on.
    public float Rate { get; private set; } = 1;
    // Close-ups blur the background.
    public bool Focus { get; set; } = true;
    // Ticks since the match entered its present phase.
    public int Age => tape.Now - since;
    // Ticks since the present view was cut to.
    public int Shown => tape.Now - cutAt;

    public Director(Camera3D camera, Reel reel)
    {
        (this.camera, this.reel) = (camera, reel);
        camera.Attributes = lens;
        Broadcast = new(camera);
    }

    // known: the same match as far as it is certain.
    public void Load(Match m, Match known, Tape t)
    {
        (match, tape) = (m, t);
        phase = m.State;
        since = t.Now;
        total = m.Break;
        subject = -1;
        (calls, coach) = (0, -1);
        wipeAt = glideAt = bestAt = -1000;
        best = [];
        struckAt = t.Now;
        Now = View.Play;
        Scene = null;
        fresh = true;
        Broadcast.Reset();
        joltAt = -10000;
        m.Contacted += e =>
        {
            if (e.Kind == Kick.Shot && m.Players[e.Player].KickStyle == Style.Power) joltAt = t.Now + 1;
            touched = e.Player;
        };
        (arrived, comer) = (-10000, -1);
        known.Happened += e =>
        {
            if (e.Kind == FootballSim.Moment.Change && m.State is not (Phase.KickOff or Phase.Interval)) (arrived, comer) = (t.Now, e.Player);
            if (e.Kind is FootballSim.Moment.Foul or FootballSim.Moment.Yellow or FootballSim.Moment.Red) booking = e;
            if (e.Kind is FootballSim.Moment.Miss or FootballSim.Moment.Save or FootballSim.Moment.Offside or FootballSim.Moment.Foul)
                subject = e.Kind is FootballSim.Moment.Save or FootballSim.Moment.Foul ? e.Other : e.Player;
        };
    }

    // Whether the picture shakes when a power shot is struck.
    public bool Shakes = true;
    private const float Jolt = .4f;
    private int joltAt = -10000;

    // A jolt of a few thousandths of the picture that dies away within half a second.
    private void Shake()
    {
        float t = (float)(Moment - joltAt) / 120;
        if (!Shakes || t is < 0 or > Jolt) return;
        float swing = Mathf.DegToRad(camera.Fov) * .014f * Mathf.Exp(-9 * t);
        camera.RotateObjectLocal(Vector3.Right, swing * Mathf.Sin(t * 95));
        camera.RotateObjectLocal(Vector3.Up, .6f * swing * Mathf.Sin(t * 71 + 1));
    }

    // How far a wipe has crossed the screen (0 to 1), or -1.
    public float Wipe(float ahead)
    {
        float p = (tape.Now + ahead - wipeAt) / WipeTicks;
        return p is < 0 or > 1 ? -1 : p;
    }

    // The team of the person at this machine: the camera behind the goal looks where it attacks.
    public int Seat;

    // The stick in pitch directions. Behind the taker of a set piece, or a goal, it is turned with the camera.
    public V Steer(V stick)
    {
        if (!Broadcast.Along && Now is not (View.Taker or View.Box) && tape.Now - glideAt > GlideTicks) return stick;
        var right = camera.GlobalTransform.Basis.X;
        var x = MathGame.Unit(new V(right.X, -right.Z));
        return x * stick.X + new V(-x.Y, x.X) * stick.Y;
    }

    // ahead: the fraction of a tick since the last one.
    public void Cue(float ahead)
    {
        if (match.State != phase)
        {
            phase = match.State;
            since = tape.Now;
            total = match.Break;
            // Nobody has done anything special: then the man who put it out of play.
            if (phase is Phase.GoalKick or Phase.Corner)
            {
                if (subject < 0) subject = touched;
                // Every third time his coach has something to say about it.
                coach = ++calls % 3 == 2 ? subject / 11 : -1;
            }
            if (phase == Phase.Goal) Praise();
            best = [];
        }
        // The last scene has to be on the reel before the pictures are chosen.
        if (phase is Phase.Interval or Phase.Finished && Age >= Pause && bestAt < since)
        {
            best = phase == Phase.Interval ? reel.Best(2, match.Period) : reel.Best(4);
            bestAt = since + (phase == Phase.Finished && match.Winner >= 0 ? Winners : Pause) + WipeTicks / 2;
        }
        if (match.State != Phase.Play || match.Placed) struckAt = tape.Now;
        if (phase is Phase.Goal or Phase.Interval && match.Break <= WipeTicks / 2 || phase == Phase.Goal && ToReplay is > 0 and <= WipeTicks / 2) StartWipe();
        Moment = tape.Now - Tape.Lag + ahead;
        Rate = 1;
        var scene = Scene;
        Scene = null;
        var next = Choose(ahead);
        if (next == Now && scene == Scene) return;
        if (next == View.Play && Now is View.Taker or View.Box && match.State == Phase.Play) (glideAt, from, fromFov) = (tape.Now, camera.GlobalTransform, camera.Fov);
        Now = next;
        cutAt = tape.Now;
        fresh = true;
        if (next == View.Play) Broadcast.Reset();
    }

    // Leave out what is left of the reel after the final whistle. Returns whether there was any.
    public bool SkipReel()
    {
        if (Now != View.Best || phase != Phase.Finished) return false;
        best = [];
        return true;
    }

    // The best moments, one after the other, then the ground.
    private View Highlights(float ahead, View until)
    {
        if (best.Length == 0) return View.Ground;
        float t = tape.Now - bestAt + ahead;
        // A wipe hides every cut to and from a scene.
        if (t < best.Length * BestTicks && Mathf.PosMod(t + WipeTicks / 2, BestTicks) < WipeTicks / 2) StartWipe();
        if (t < 0) return until;
        int i = (int)(t / BestTicks);
        if (i >= best.Length) return View.Ground;
        Scene = best[i];
        Moment = Scene.Start + (t - i * BestTicks) * BestRate;
        Rate = BestRate;
        return View.Best;
    }

    // A replay that slows down around one moment. At: when that comes. Wide: how long it stays slow on either side.
    private sealed record Slow(int Length, int At, int Wide, float Fast, float Slowest)
    {
        // How many ticks of the match lie between the moment and time t of the replay, and how fast they go by.
        public (float Off, float Rate) Read(float t)
        {
            float x = t - At, far = Mathf.Abs(x), ease = Mathf.Clamp((far - Wide * .5f) / Wide, 0, 1);
            // The integral of a rate that rises evenly from the slowest to the fast one between half and one and a half times the width.
            float off = far * Slowest + (Fast - Slowest) * (ease * ease * Wide * .5f + Mathf.Max(0, far - Wide * 1.5f));
            return (Mathf.Sign(x) * off, Mathf.Lerp(Slowest, Fast, ease));
        }
    }

    private View Again(View view, Slow slow, int mark, float t)
    {
        (float off, Rate) = slow.Read(t);
        Moment = mark + off;
        return view;
    }

    // Every goal has a story of its own, and the pictures between it and the replay tell that.
    private View first, second, third;
    private int strike, calls, coach = -1;
    private void Praise()
    {
        int side = match.ScoringTeam, lead = match.Teams[side].Goals - match.Teams[1 - side].Goals;
        // The shot, or for an own goal and the like the last moment before the line.
        int ago = match.Tick - match.ShotTick;
        strike = tape.Now - (match.OwnGoal || ago is < 0 or > 170 ? 60 : ago);
        coach = side;
        (first, second, third) = match.OwnGoal ? (View.Reaction, View.Stand, View.Party)
            // Far behind or far ahead: it matters less and less.
            : tape.Vain ? (View.Scorer, View.Bench, View.Play)
            : lead >= 3 ? (View.Scorer, View.Bench, View.Party)
            // Late, and it turns the match.
            : match.Minute >= 80 && lead is 0 or 1 ? (View.Scorer, View.Stand, View.Bench)
            // Every other time his coach is seen before the replays.
            : (View.Scorer, View.Party, (match.Teams[0].Goals + match.Teams[1].Goals) % 2 == 1 ? View.Bench : View.Party);
        if (tape.Vain) coach = 1 - side;
        if (match.OwnGoal) subject = match.Last;
    }

    private int ToReplay => match.Break - (Match.GoalBreak - Match.Celebration);

    private void StartWipe()
    {
        if (tape.Now - wipeAt > WipeTicks) wipeAt = tape.Now;
    }

    // Who has come on last, and when.
    private int arrived = -10000, comer = -1;

    private View Choose(float ahead)
    {
        int age = Age;
        // A substitute is seen as he runs on.
        if (tape.Now - arrived < 300 && phase is Phase.Throw or Phase.GoalKick or Phase.Corner or Phase.FreeKick && match.Break > 60)
        {
            subject = comer;
            return View.Reaction;
        }
        switch (phase)
        {
            case Phase.Goal:
            {
                if (age < 120) return View.Play;
                float replay = -ToReplay + ahead;
                if (replay < 0) return age < 380 ? first : age < 560 ? second : third;
                if (replay < High.Length) return Again(View.HighReplay, High, strike, replay);
                if (replay < High.Length + Shot.Length) return Again(View.ShotReplay, tape.GoalAt - strike > 105 ? Far : Shot, strike, replay - High.Length);
                return Again(View.LowReplay, Low, tape.GoalAt, replay - High.Length - Shot.Length);
            }
            case Phase.Stopped:
                return total >= 300 ? age > 70 ? View.Booking : View.Play : age > 50 && subject >= 0 ? View.Reaction : View.Play;
            case Phase.Interval:
                return age < Pause ? View.Play : Highlights(ahead, View.Play);
            case Phase.Finished:
                return age < Pause ? View.Play : age < Winners && match.Winner >= 0 ? View.Scorer : Highlights(ahead, match.Winner >= 0 ? View.Scorer : View.Play);
            case Phase.Penalty or Phase.Shootout:
                return View.Taker;
            case Phase.GoalKick or Phase.Corner when subject >= 0 && age < 185:
                return age <= 45 ? View.Play : coach >= 0 ? View.Bench : View.Reaction;
            // The man who was fouled or offside. A free kick at goal needs the time for aiming.
            case Phase.FreeKick when subject >= 0 && age < 110 && !match.Shooting:
                return View.Reaction;
            case Phase.FreeKick or Phase.Corner:
                return age < 40 ? Now : match.Shooting ? View.Taker : match.Crossing ? View.Box : View.Play;
            case Phase.Play:
                subject = -1;
                // Stay until the ball is on its way: past the wall, or halfway into the box.
                return Now is View.Taker or View.Box && tape.Now - struckAt < (Now == View.Taker ? 70 : 34) ? Now : View.Play;
            default:
                return View.Play;
        }
    }

    // Point the camera once the players stand where this frame shows them.
    public void Film(float dt, Cast cast, Ball ballState, Vector3 impact)
    {
        var ball = cast.Ball;
        float focus = 0;
        switch (Now)
        {
            case View.Play:
            {
                var velocity = new Vector3(ballState.Velocity.X, 0, -ballState.Velocity.Y);
                Broadcast.Way = match.Direction(Seat);
                bool carried = match.Carrier >= 0;
                int man = carried ? match.Carrier : match.Receiver;
                var who = man >= 0 ? cast.People[man].Position : ball;
                var stride = man >= 0 ? new Vector3(match.Players[man].Velocity.X, 0, -match.Players[man].Velocity.Y) : velocity;
                Broadcast.Follow(fresh ? 0 : dt, ball, velocity, match.State == Phase.Play ? match.Direction(match.Last / 11) * 3 : 0, who, stride, carried,
                    cast.People[match.Selected[Seat]].Position);
                Glide();
                break;
            }
            case View.Taker:
            {
                bool penalty = match.State is Phase.Penalty or Phase.Shootout, waiting = match.Placed || match.State == Phase.FreeKick || penalty && match.Players[match.Last].LastAction != match.ShotTick;
                if (fresh || waiting)
                {
                    anchor = new(match.Ball.P.X, 0, -match.Ball.P.Y);
                    // It turns with the aim of a free kick. A penalty taker gives nothing away.
                    var mark = penalty ? new V(match.Routine.Mark.X, 0) : match.Routine.Mark;
                    look = fresh ? new(mark.X, 0, -mark.Y) : look.Lerp(new(mark.X, 0, -mark.Y), 1 - Mathf.Exp(-dt * 9));
                }
                var line = (look - anchor).Normalized();
                camera.Position = anchor - line * (penalty ? 7.8f : 6.9f) + line.Cross(Vector3.Up) * (penalty ? 1.1f : .55f) + Vector3.Up * (penalty ? 2.3f : 2.05f);
                camera.Fov = penalty ? 42 : 40;
                camera.LookAt(look.Lerp(anchor, .25f) + Vector3.Up * 1.35f);
                break;
            }
            case View.Box:
            {
                if (fresh || match.Placed || match.State != Phase.Play)
                {
                    anchor = new(match.Ball.P.X, 0, -match.Ball.P.Y);
                    float end = match.Direction(match.Last / 11);
                    // Between the middle of the box and the mark, so that both stay in the picture.
                    var middle = new Vector3(end * (MathGame.End - 9), 0, 0).Lerp(new(match.Routine.Mark.X, 0, -match.Routine.Mark.Y), .35f);
                    look = fresh ? middle : look.Lerp(middle, 1 - Mathf.Exp(-dt * 3));
                }
                var line = (look - anchor).Normalized();
                camera.Position = anchor - line * 8.5f + Vector3.Up * 6.2f;
                camera.Fov = 38;
                camera.LookAt(look.Lerp(anchor, .22f) + Vector3.Up * .6f);
                break;
            }
            case View.Scorer:
            {
                int hero = match.State == Phase.Goal && !match.OwnGoal ? match.Last : (match.State == Phase.Goal ? match.ScoringTeam : match.Winner) * 11 + 9;
                var who = cast.People[hero];
                var corner = new Vector3(Math.Sign(who.Position.X) * 46, 0, Math.Sign(who.Position.Z) * 30);
                var to = corner - who.Position;
                if (fresh) look = to.LengthSquared() > 9 && match.State == Phase.Goal ? to.Normalized() : who.Forward;
                Close(who.Position, look * 4.7f + look.Cross(Vector3.Up) * 1.3f, 1.35f, 1.22f, 31, dt, .28f);
                focus = 4.9f;
                break;
            }
            case View.Party:
            {
                int hero = match.OwnGoal ? match.ScoringTeam * 11 + 9 : match.Last;
                var who = cast.People[hero];
                if (fresh) look = new Vector3(-Math.Sign(who.Position.X) * 7.5f, 0, -Math.Sign(who.Position.Z) * 7.5f);
                // Slowly nearer, with the nearest supporters over the shoulders of the players.
                Close(who.Position, look * (1 - .0004f * Shown), 1.9f, 1.55f, 38, dt, .5f);
                break;
            }
            case View.Bench:
            {
                var who = cast.Line.Coach(coach);
                // From the side of the pitch where the play is, so that he looks past the camera.
                if (fresh) look = new Vector3(Math.Sign(ball.X - who.Position.X) * 1.2f, 0, 3.1f);
                Close(who.Position, look, 1.62f, 1.38f, 30, dt, .4f);
                focus = 3.4f;
                break;
            }
            case View.Stand:
            {
                // The home end or the visitors' corner, slowly along the rows.
                bool visitors = match.ScoringTeam == 1;
                camera.Position = visitors ? new(18, 3.4f, -24) : new(-30, 3.4f, -20);
                camera.Fov = 27;
                camera.LookAt(new Vector3((visitors ? 30 : -34) + Shown * .012f, 6.2f, -46));
                break;
            }
            case View.Booking:
            {
                Vector3 player = cast.People[booking.Player].Position, referee = cast.People[22].Position;
                var middle = player.Lerp(referee, .5f);
                var across = player.DistanceSquaredTo(referee) < 25 ? (referee - player).Cross(Vector3.Up).Normalized() : Vector3.Back;
                if (across.Z < 0) across = -across;
                if (player.DistanceSquaredTo(referee) >= 25) middle = player;
                Close(middle, across * 4.4f, 1.55f, 1.32f, 32, dt, .5f);
                focus = 4.6f;
                break;
            }
            case View.Reaction:
            {
                var who = cast.People[subject];
                if (fresh) look = who.Forward;
                Close(who.Position, look * 2.9f + look.Cross(Vector3.Up) * .6f, 1.6f, 1.48f, 27 - Mathf.Min(3, Age * .02f), dt, .3f);
                focus = 3;
                break;
            }
            case View.HighReplay or View.Best:
            {
                float side = Scene?.Side ?? Math.Sign(impact.X == 0 ? ball.X : impact.X);
                Track(ball, dt, .22f);
                camera.Position = new(side * 63.5f, 7.6f, anchor.Z * .35f + 5);
                camera.Fov = Mathf.Clamp(Mathf.RadToDeg(2 * Mathf.Atan(6.5f / camera.Position.DistanceTo(anchor))), 16, 46);
                camera.LookAt(anchor + Vector3.Up * .7f);
                break;
            }
            case View.ShotReplay:
            {
                // Over the shoulder of the man who shoots, a little to the side on which he stands.
                float side = Math.Sign(impact.X == 0 ? ball.X : impact.X);
                if (fresh)
                {
                    var (a, _, _) = Read(strike);
                    var from = new Vector3(a.Ball.P.X, 0, -a.Ball.P.Y);
                    look = from;
                    anchor = ball;
                }
                var line = (new Vector3(side * MathGame.End, 0, 0) - look).Normalized();
                Track(ball, dt, .10f);
                camera.Position = look - line * 7.5f + line.Cross(Vector3.Up) * (look.Z * side > 0 ? 1.8f : -1.8f) + Vector3.Up * 2.1f;
                camera.Fov = 34;
                camera.LookAt(anchor.Lerp(look + line * 9, .45f) + Vector3.Up * .9f);
                break;
            }
            case View.LowReplay:
            {
                float side = Math.Sign(impact.X == 0 ? ball.X : impact.X), near = ball.Z > 0 ? -1 : 1;
                if (fresh) look = new(side * 38, 1.25f, near * 21);
                Track(ball, dt, .14f);
                camera.Position = look;
                camera.Fov = Mathf.Clamp(Mathf.RadToDeg(2 * Mathf.Atan(2.5f / look.DistanceTo(anchor))), 9, 40);
                camera.LookAt(anchor with { Y = Mathf.Max(anchor.Y, .95f) });
                focus = look.DistanceTo(anchor);
                break;
            }
            case View.Ground:
            {
                zoom += dt;
                camera.Position = new(-34 + zoom * 1.6f, 25 - zoom * .3f, 31);
                camera.Fov = 58;
                camera.LookAt(new Vector3(12 + zoom, 5, -26));
                break;
            }
        }
        if (Now is View.Play or View.Taker) Shake();
        if (Now != View.Ground) zoom = 0;
        fresh = false;
        SetFocus(focus);
    }

    // After a set piece the picture travels to the camera in the stand instead of cutting to it.
    private void Glide()
    {
        float t = (tape.Now - glideAt) / (float)GlideTicks;
        if (t is < 0 or >= 1) return;
        t = Mathf.SmoothStep(0, 1, t);
        var to = camera.GlobalTransform;
        camera.GlobalTransform = new(new Basis(from.Basis.GetRotationQuaternion().Slerp(to.Basis.GetRotationQuaternion(), t)), from.Origin.Lerp(to.Origin, t));
        camera.Fov = Mathf.Lerp(fromFov, camera.Fov, t);
    }

    // Metres to a close subject, 0 for a wide picture.
    public float Subject { get; private set; }

    // Blur what lies well behind a close subject. 0 keeps everything sharp.
    public void SetFocus(float distance)
    {
        Subject = distance;
        lens.DofBlurFarEnabled = Focus && distance > 0;
        if (distance <= 0) return;
        lens.DofBlurFarDistance = distance * 1.5f + .6f;
        lens.DofBlurFarTransition = distance * 2.2f + 2;
    }

    // Follow a point smoothly, starting on it after a cut.
    private void Track(Vector3 target, float dt, float lag) => anchor = fresh ? target : anchor.Lerp(target, 1 - Mathf.Exp(-dt / lag));

    private void Close(Vector3 at, Vector3 offset, float height, float aim, float fov, float dt, float lag)
    {
        Track(at, dt, lag);
        camera.Position = anchor + offset + Vector3.Up * height;
        camera.Fov = fov;
        camera.LookAt(anchor + Vector3.Up * aim);
    }
}
