using Godot;
using FootballSim;
using System;
using V = System.Numerics.Vector2;

// Chooses the television picture: which camera, and which moment of the tape it shows. The match decides how long every
// stoppage lasts (Match.Break); the director only fills that time.
internal sealed class Director
{
    public enum View { Play, Taker, Scorer, Booking, Reaction, HighReplay, LowReplay, Ground }
    // Length of the wipe between scenes in ticks. The screen is covered at its middle, where the picture changes.
    private const int WipeTicks = 60;
    private const int HighTicks = 640;
    private const float HighRate = .62f, LowRate = .42f;

    private readonly Camera3D camera;
    private readonly BroadcastCamera broadcast;
    private readonly CameraAttributesPractical lens = new() { DofBlurAmount = .055f };
    private Match match = null!;
    private Tape tape = null!;
    private Phase phase;
    private int since, total, subject = -1, wipeAt = -1000, takerUntil, cutAt;
    private Incident booking;
    private Vector3 anchor, look;
    private float zoom;
    private bool fresh;

    public View Now { get; private set; }
    // The recorded tick to show, with its fraction.
    public double Moment { get; private set; }
    public bool Replaying => Now is View.HighReplay or View.LowReplay;
    public float Rate => Now == View.HighReplay ? HighRate : Now == View.LowReplay ? LowRate : 1;
    // Close-ups blur the background.
    public bool Focus { get; set; } = true;
    // Ticks since the match entered its present phase.
    public int Age => tape.Now - since;
    // Ticks since the present view was cut to.
    public int Shown => tape.Now - cutAt;

    public Director(Camera3D camera)
    {
        this.camera = camera;
        camera.Attributes = lens;
        broadcast = new(camera);
    }

    public void Load(Match m, Tape t)
    {
        (match, tape) = (m, t);
        phase = m.State;
        since = t.Now;
        total = m.Break;
        subject = -1;
        wipeAt = takerUntil = -1000;
        Now = View.Play;
        fresh = true;
        broadcast.Reset();
        m.Happened += e =>
        {
            if (e.Kind is FootballSim.Moment.Foul or FootballSim.Moment.Yellow or FootballSim.Moment.Red) booking = e;
            if (e.Kind is FootballSim.Moment.Miss or FootballSim.Moment.Save) subject = e.Kind == FootballSim.Moment.Miss ? e.Player : e.Other;
        };
    }

    // How far a wipe has crossed the screen (0 to 1), or -1.
    public float Wipe(float ahead)
    {
        float p = (tape.Now + ahead - wipeAt) / WipeTicks;
        return p is < 0 or > 1 ? -1 : p;
    }

    // The stick in pitch directions. Behind the taker of a set piece it is turned with the camera.
    public V Steer(V stick)
    {
        if (Now != View.Taker) return stick;
        var right = camera.GlobalTransform.Basis.X;
        var x = MathGame.Unit(new V(right.X, -right.Z));
        return x * stick.X + new V(-x.Y, x.X) * stick.Y;
    }

    // ahead: the fraction of a tick since the last one.
    public void Cue(float ahead)
    {
        if (match.State != phase)
        {
            if (match.State == Phase.Play && Now == View.Taker) takerUntil = int.MaxValue;
            phase = match.State;
            since = tape.Now;
            total = match.Break;
        }
        // Stay behind the taker until the ball is well on its way.
        if (takerUntil == int.MaxValue && !match.Placed) takerUntil = tape.Now + 70;
        if (phase is Phase.Goal or Phase.Interval && match.Break <= WipeTicks / 2 || phase == Phase.Goal && ToReplay is > 0 and <= WipeTicks / 2) StartWipe();
        Moment = tape.Now - Tape.Lag + ahead;
        var next = Choose(ahead);
        if (next == Now) return;
        Now = next;
        cutAt = tape.Now;
        fresh = true;
        if (next == View.Play) broadcast.Reset();
    }

    private int ToReplay => match.Break - (Match.GoalBreak - Match.Celebration);

    private void StartWipe()
    {
        if (tape.Now - wipeAt > WipeTicks) wipeAt = tape.Now;
    }

    private View Choose(float ahead)
    {
        int age = Age;
        switch (phase)
        {
            case Phase.Goal:
            {
                if (age < 120) return View.Play;
                float replay = -ToReplay + ahead;
                if (replay < 0) return View.Scorer;
                if (replay < HighTicks)
                {
                    Moment = tape.GoalAt - 330 + replay * HighRate;
                    return View.HighReplay;
                }
                Moment = tape.GoalAt - 170 + (replay - HighTicks) * LowRate;
                return View.LowReplay;
            }
            case Phase.Stopped:
                return total >= 300 && age > 70 ? View.Booking : View.Play;
            case Phase.Interval:
                return age > 160 ? View.Ground : View.Play;
            case Phase.Finished:
                return age < 150 ? View.Play : age < 620 && match.Winner >= 0 ? View.Scorer : View.Ground;
            case Phase.Penalty or Phase.Shootout:
                return View.Taker;
            case Phase.FreeKick when InRange:
                return age > 40 ? View.Taker : Now;
            case Phase.GoalKick or Phase.Corner when subject >= 0:
                if (age is > 45 and < 185) return View.Reaction;
                if (age >= 185) subject = -1;
                return View.Play;
            case Phase.Play:
                subject = -1;
                return tape.Now < takerUntil && Now == View.Taker ? View.Taker : View.Play;
            default:
                return View.Play;
        }
    }

    private bool InRange => MathGame.Dist(match.Ball.P, new(match.Direction(match.Last / 11) * MathGame.End, 0)) < 30 && Math.Abs(match.Ball.P.Y) < 20;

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
                broadcast.Follow(fresh ? 0 : dt, ball, velocity, match.State == Phase.Play ? match.Direction(match.Last / 11) * 1.8f : 0);
                break;
            }
            case View.Taker:
            {
                var goal = new Vector3((match.State == Phase.Shootout ? 1 : match.Direction(match.Last / 11)) * MathGame.End, 1.1f, 0);
                var spot = new Vector3(match.Ball.P.X, 0, -match.Ball.P.Y);
                if (fresh || match.State != Phase.Play) anchor = spot;
                var line = (goal - anchor) with { Y = 0 };
                line = line.Normalized();
                camera.Position = anchor - line * 7.6f + line.Cross(Vector3.Up) * 1.1f + Vector3.Up * 2.3f;
                camera.Fov = 42;
                camera.LookAt(goal.Lerp(anchor, .25f) + Vector3.Up * .35f);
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
            case View.HighReplay:
            {
                float side = Math.Sign(impact.X == 0 ? ball.X : impact.X);
                Track(ball, dt, .22f);
                camera.Position = new(side * 63.5f, 7.6f, anchor.Z * .35f + 5);
                camera.Fov = Mathf.Clamp(Mathf.RadToDeg(2 * Mathf.Atan(6.5f / camera.Position.DistanceTo(anchor))), 16, 46);
                camera.LookAt(anchor + Vector3.Up * .7f);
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
        if (Now != View.Ground) zoom = 0;
        fresh = false;
        SetFocus(focus);
    }

    // Blur what lies well behind a close subject. 0 keeps everything sharp.
    public void SetFocus(float distance)
    {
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
