using Godot;
using FootballSim;
using System;

public partial class KickOff
{
    // Presentation-only samples. Replay never steps or rewinds the authoritative match.
    private sealed class Picture
    {
        public readonly BodyFrame[] Bodies = new BodyFrame[22];
        public Ball Ball;
        public int Tick;
        public float Ripple;
        public Vector3 Impact;
    }

    // Visuals trail the simulation by Lag ticks (42 ms) so wind-ups can be shown before the touch that
    // the simulation has already resolved. Input and simulation are not delayed.
    private const int History = Match.ReplaySamples, ReplayTicks = Match.ReplayLength, Lag = 5;
    private readonly Picture[] tape = CreateTape();
    private static Picture[] CreateTape()
    {
        var frames = new Picture[History];
        for (int i = 0; i < History; i++) frames[i] = new Picture();
        return frames;
    }
    private int write, replayTicks, goalTick, impactTick;
    private Vector3 impact;
    private bool replayed;
    private bool Replaying => replayTicks > 0;

    private ContactEvent? latest;
    private void Observe(Match m)
    {
        latest = null;
        m.Contacted += e => latest = e;
    }

    private void Capture()
    {
        var frame = tape[write];
        frame.Ball = match.Ball;
        frame.Tick = match.Tick;
        var hit = latest;
        latest = null;
        if (hit is ContactEvent e && e.Tick == match.Tick)
        {
            frame.Ball.P = e.Ball;
            frame.Ball.H = e.BallHeight;
        }
        TrackGoal();
        frame.Impact = impact;
        frame.Ripple = impactTick < 0 ? 3 : (match.Tick - impactTick) / 120f;
        bool goal = match.State == Phase.Goal;
        int scoring = match.Direction(0) == Mathf.Sign(match.Ball.P.X) ? 0 : 1;
        for (int i = 0; i < 22; i++)
        {
            var p = match.Players[i];
            bool scorer = goal && p.Team == scoring;
            float cheer = scorer && goalTick >= 0 ? (match.Tick - goalTick) / 120f : -1;
            float gloom = goal && !scorer && goalTick >= 0 ? (match.Tick - goalTick) / 120f : 0;
            frame.Bodies[i] = players[i].Capture(p, match, cheer, goal && !scorer, gloom, hit?.Player == i ? hit : null);
        }
        for (int i = 0; i < 22; i++) BackFill(match.Players[i], frame.Bodies[i], hit?.Player == i);
        write = (write + 1) % History;
        // Start before a period boundary even for a last-second goal.
        if (goalTick >= 0 && (match.Tick == goalTick + 36 || match.Tick < goalTick + 36 && match.Remaining == 0))
        {
            replayTicks = Math.Min(ReplayTicks, (int)(match.Tick / Match.ReplayRate));
            replayed = true;
            home.Clear();
            away.Clear();
            broadcast.Cut();
        }
    }

    // The tick of a goal, and the tick and place where the ball then meets the net.
    private void TrackGoal()
    {
        if (match.State != Phase.Goal) { goalTick = -1; return; }
        var at = new Vector3(match.Ball.P.X, match.Ball.H, -match.Ball.P.Y);
        if (goalTick < 0)
        {
            goalTick = match.Tick;
            impactTick = -1;
            impact = at;
        }
        if (impactTick < 0 && Mathf.Abs(match.Ball.P.X) >= 54.18f)
        {
            impactTick = match.Tick;
            impact = at;
        }
    }

    // Write the lead-in of an event the simulation just resolved into the frames that are still to be shown.
    private void BackFill(Player p, BodyFrame now, bool hit)
    {
        bool saved = p.SaveTick == match.Tick;
        if (now.Tap == 0 || saved || hit)
            for (int j = 1; j <= Lag; j++)
            {
                ref var earlier = ref Earlier(j, p.Id);
                float approach = 1 - j / (float)(Lag + 1);
                if (now.Tap == 0) earlier = earlier with { Tap = -j / 120f, Dribble = now.Dribble, TouchFoot = now.TouchFoot, TouchKind = now.TouchKind };
                if (saved) earlier = earlier with { Target = now.Target, Grip = approach, Hands = now.Hands };
                else if (hit && earlier.Age < 0) earlier = earlier with { Target = earlier.Target.Lerp(now.Target, approach) };
            }
        if (now.Age != 0 || now.Contact is Touch.None or Touch.Control or Touch.Instep or Touch.Laces) return;
        for (int j = 1; j <= Lag; j++)
        {
            ref var before = ref Earlier(j, p.Id);
            if (before.Age > 0 && before.Age < .15f) break;
            before = before with { Contact = now.Contact, Kick = now.Kick, Age = -j / 120f, Slide = now.Slide, Dive = now.Dive, Altitude = now.Altitude };
        }
    }

    private ref BodyFrame Earlier(int ticks, int id) => ref tape[(write - ticks + History) % History].Bodies[id];

    private static BodyFrame Blend(BodyFrame a, BodyFrame b, float t)
    {
        if (t <= 0 || a.Position.DistanceSquaredTo(b.Position) > 9) return a;
        float d = b.Stride - a.Stride;
        if (d < -Mathf.Pi) d += Mathf.Tau;
        if (d > Mathf.Pi) d -= Mathf.Tau;
        return a with
        {
            Position = a.Position.Lerp(b.Position, t),
            Heading = Mathf.LerpAngle(a.Heading, b.Heading, t),
            Speed = Mathf.Lerp(a.Speed, b.Speed, t),
            Stride = Mathf.PosMod(a.Stride + d * t, Mathf.Tau),
            Lean = Mathf.Lerp(a.Lean, b.Lean, t),
            Pitch = Mathf.Lerp(a.Pitch, b.Pitch, t),
            Course = Mathf.LerpAngle(a.Course, b.Course, t),
            Gaze = Mathf.Lerp(a.Gaze, b.Gaze, t),
            Nod = Mathf.Lerp(a.Nod, b.Nod, t),
            Cheer = a.Cheer < 0 ? a.Cheer : a.Cheer + t / 120f,
            Gloom = a.Sad ? a.Gloom + t / 120f : 0,
            Fall = a.Fall + t / 120f,
            Stumble = a.Stumble + t / 120f,
            SkillAge = a.SkillAge + t / 120f,
            Age = a.Age + t / 120f,
            Tap = a.Tap + t / 120f,
            Grip = Mathf.Lerp(a.Grip, b.Grip, t)
        };
    }

    // How close the ball is to a goal, for the crowd: 0 in midfield, about a half in the box.
    private float Tension() => match.State == Phase.Play ? .5f * Mathf.SmoothStep(22, 46, Mathf.Abs(match.Ball.P.X)) : 0;

    private void DrawGame(float dt)
    {
        // Sub-tick interpolation between two recorded sim frames keeps motion smooth at any refresh rate.
        float alpha = dt > 0 ? (float)Engine.GetPhysicsInterpolationFraction() : 0;
        float cursor = Replaying ? (ReplayTicks - replayTicks) * History / (float)ReplayTicks : 0;
        int index = Replaying ? (write + (int)cursor) % History : (write + History - 1 - Lag) % History;
        if (Replaying) alpha = Mathf.Clamp(cursor - Mathf.Floor(cursor) + alpha * History / ReplayTicks, 0, 1);
        var frame = tape[index];
        var nextFrame = Replaying && (int)cursor == History - 1 ? frame : tape[(index + 1) % History];
        bool live = screen == Screen.Live && !Replaying;
        int nextHome = live ? match.NextSwitch(0) : -1, nextAway = live && local ? match.NextSwitch(1) : -1;

        for (int i = 0; i < 22; i++)
        {
            var body = Blend(frame.Bodies[i], nextFrame.Bodies[i], alpha);
            int team = i / 11;
            int mark = !live || !(local || team == 0) ? 0 : match.Selected[team] == i ? 1 : (team == 0 ? nextHome : nextAway) == i ? 2 : 0;
            players[i].Render(body, screen == Screen.Setup ? (float)Time.GetTicksMsec() / 1000 : frame.Tick / 120f + alpha / 120f, survey && !overlay.Visible ? 0 : mark);
        }
        var b = frame.Ball;
        var b2 = nextFrame.Ball;
        var ballAt = new Vector3(b.P.X, b.H, -b.P.Y);
        var ballNext = new Vector3(b2.P.X, b2.H, -b2.P.Y);
        ball.Position = ballAt.DistanceSquaredTo(ballNext) < 25 ? ballAt.Lerp(ballNext, alpha) : ballAt;
        stadium.Update(dt, match.State == Phase.Goal || Replaying ? 1 : Tension(), frame.Impact, frame.Ripple);
        stadium.Show($"{Short[teams[0]]}  {match.Teams[0].Goals} - {match.Teams[1].Goals}  {Short[teams[1]]}");
        var velocity = new Vector3(b.Velocity.X, 0, -b.Velocity.Y);
        var spin = Vector3.Up.Cross(velocity) / MathGame.R + Vector3.Up * b.Spin;
        if (spin.LengthSquared() > .001f && dt > 0)
            ball.Rotate(spin.Normalized(), spin.Length() * dt * (Replaying ? Match.ReplayRate : 1f));
        int id = match.Carrier;
        var pad = id < 11 ? home : away;
        int target = live && id >= 0 && (id < 11 || local) && id == match.Selected[id / 11]
            ? match.PreviewTarget(id, pad.Aim, pad.Power, pad.Assist) : -1;
        targetRing.Visible = target >= 0;
        if (target >= 0) targetRing.Position = players[target].Position + Vector3.Up * .05f;
        if (screen == Screen.Setup)
        {
            broadcast.Setup(Time.GetTicksMsec() / 1000f);
            return;
        }
        float lead = !Replaying && match.State == Phase.Play ? match.Direction(match.Last / 11) * 1.8f : 0;
        broadcast.Follow(dt, ball.Position, velocity, lead, Replaying ? impact : null);
    }
}
