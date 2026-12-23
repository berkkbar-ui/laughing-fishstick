using Godot;
using FootballSim;
using System;

// Everything the rig needs to show one player at one tick.
internal readonly record struct BodyFrame(Vector3 Position, float Heading, float Speed,
    float Stride, float Lean, float Pitch, float Shield, bool Carry, bool Rushing,
    Touch Contact, float Age, float Windup, float Dive, bool Keeper, bool Slide,
    float Gaze, float Reach, float Cheer, bool Sad, float Altitude, float Fall = 0,
    int Foot = 1, float Duration = .2f, Vector3 Target = default, int Hands = 0, float Grip = 0,
    int TouchFoot = 0, float Tap = 1, int TouchKind = 0, Vector3 Dribble = default);

internal sealed partial class Athlete
{
    private Touch action;
    private int foot = 1;
    private float duration;
    private Vector3 contact, touchPoint;
    private int actionTick = -1000;
    private bool sliding;
    private float dive, altitude;

    private void ResetAction()
    {
        action = Touch.None;
        actionTick = -1000;
        sliding = false;
    }

    // Sample a player after a simulation tick. Called once per tick, in order: it remembers the action under way.
    public BodyFrame Capture(Player p, Match match, float windup, float cheer, bool sad, ContactEvent? hit)
    {
        TrackAction(p, match);
        if (p.TouchTick == match.Tick) touchPoint = new(match.Ball.P.X, match.Ball.H, -match.Ball.P.Y);
        if (hit is ContactEvent e && !e.Save)
        {
            foot = Math.Clamp(e.Foot, 0, 1);
            contact = new(e.Ball.X, e.BallHeight, -e.Ball.Y);
        }
        var move = action;
        int origin = actionTick;
        if (p.Kicking(match.Tick) && match.Tick >= p.SwingStart && p.KickKind is not (Kick.Throw or Kick.Header))
        {
            move = p.KickKind is Kick.Shot or Kick.Volley or Kick.Clear or Kick.Punt ? Touch.Laces : Touch.Instep;
            origin = p.KickStrike;
            duration = Math.Max(1, origin - p.SwingStart) / 120f;
            foot = p.KickFoot;
            var point = MathGame.ContactPoint(p.P, p.Face, foot, p.KickKind);
            contact = new(point.X, MathGame.R, -point.Y);
        }
        float grip = p.Keeper ? p.Holding ? 1 : 1 - Ease(.015f, .17f, (match.Tick - p.SaveTick) / 120f) : 0;
        var target = grip > 0 ? p.Holding && match.Tick > p.SaveTick
            ? new Vector3(match.Ball.P.X, match.Ball.H, -match.Ball.P.Y) : new Vector3(p.SaveX, p.SaveH, -p.SaveY) : contact;
        var face = p.Face;
        float lean = p.Lean.X * face.Y - p.Lean.Y * face.X;
        float pitch = p.Lean.X * face.X + p.Lean.Y * face.Y;
        var toBall = match.Ball.P - p.P;
        float gaze = 0;
        if (p.Id != match.Carrier && toBall.LengthSquared() > .25f)
            gaze = Mathf.Clamp(Mathf.Atan2(face.X * toBall.Y - face.Y * toBall.X, face.X * toBall.X + face.Y * toBall.Y), -1.1f, 1.1f);
        return new BodyFrame(new(p.P.X, 0, -p.P.Y), Mathf.Atan2(-p.Face.X, p.Face.Y),
            match.State == Phase.Play ? p.Velocity.Length() : 0, p.Stride, lean, pitch,
            p.Shield, p.Id == match.Carrier, p.Rushing, move, (match.Tick - origin) / 120f, windup, dive,
            p.Keeper, sliding, gaze, p.Keeper ? Reach(p, match) : 0, cheer, sad, altitude, Envelope((match.Tick - p.FallTick) / 120f, .24f, .94f),
            foot, duration, target, p.Holding ? 3 : p.SaveHands, grip, p.TouchFoot, (match.Tick - p.TouchTick) / 120f, p.TouchKind, touchPoint);
    }

    // The latest tackle, dive or touch, which the pose plays out over the following ticks.
    private void TrackAction(Player p, Match match)
    {
        // A tackle attempt comes from the simulation; a committed run-in becomes a slide, a stab otherwise.
        if (p.TackleTick == match.Tick && match.Tick - actionTick > 54)
        {
            foot = p.LungeFoot;
            action = Touch.Tackle;
            actionTick = match.Tick;
            sliding = p.Slide > 0;
        }
        if (p.Keeper && p.DiveTick == match.Tick)
        {
            action = Touch.Save;
            actionTick = match.Tick;
            sliding = false;
            dive = Side(p, p.P + p.Velocity) < 0 ? -1 : 1;
            altitude = Mathf.Clamp((match.Ball.H - .3f) / 1.5f, 0, 1);
        }
        if (p.LastAction == match.Tick && p.Contact is not Touch.Control)
        {
            bool underway = action == p.Contact && (action == Touch.Tackle || action == Touch.Save) && match.Tick - actionTick < 70;
            if (!underway)
            {
                sliding = false;
                action = p.Contact;
                actionTick = match.Tick;
            }
            if (action == Touch.Save)
            {
                dive = Side(p, match.Ball.P) < 0 ? -1 : 1;
                altitude = Mathf.Clamp((match.Ball.H - .3f) / 1.5f, 0, 1);
            }
        }
    }

    // Signed lateral offset (positive = the keeper's right) of a point in the keeper's frame.
    private static float Side(Player p, System.Numerics.Vector2 point) =>
        (point.X - p.P.X) * p.Face.Y - (point.Y - p.P.Y) * p.Face.X;

    // A keeper leans toward a fast shot that is heading at the goal; the dive itself is the Save touch.
    private static float Reach(Player p, Match match)
    {
        var b = match.Ball;
        var rel = b.P - p.P;
        float dist = rel.Length(), speed = b.Velocity.Length();
        if (speed < 9 || dist > 16 || dist < .5f || System.Numerics.Vector2.Dot(b.Velocity, -rel) < .6f * speed * dist)
            return 0;
        float forward = System.Numerics.Vector2.Dot(rel, p.Face);
        float travel = Math.Max(0, forward) / Math.Max(.1f, speed);
        float lateral = Side(p, b.P + b.Velocity * travel);
        return Mathf.Clamp(lateral / 2.4f, -1, 1) * Mathf.Clamp((16 - dist) / 9, 0, 1);
    }
}
