using Godot;
using FootballSim;
using System;

// Boots and hands meet the ball where the simulation plays it, and the eyes follow it.
internal sealed partial class Athlete
{
    // How many seconds before a touch the boot sets out for the ball.
    private const float Notice = .15f;
    // Seconds in which a keeper brings a caught ball in to his chest.
    private const float Hug = .28f;
    private Vector3 carry, carryRate;     // how far the hips are carried after a boot that the leg alone would not bring to the ball
    private readonly Vector3[] pull = new Vector3[2], pullRate = new Vector3[2], driftRate = new Vector3[2];     // how far each boot is off its clip
    private readonly bool[] pulled = new bool[2];
    private readonly Vector3[] plain = new Vector3[2];    // the toes as the clip has them

    private void ReachBall(BodyFrame p, Vector3 promised, float dt)
    {
        // The boot meets the ball where the simulation plays it: in a dribble and at a first touch, in a kick and in a tackle.
        if (p.Due < Notice && p.DueKind != 9 && p.Meet.Y < .8f && busy < .6f)
            Boot(p.DueFoot, p.Meet, promised - plain[p.DueFoot], p.Due, dt);
        if (p.Contact is Touch.Instep or Touch.Laces && p.Kick is not (Kick.Throw or Kick.Header) && p.Age is > -Notice and <= .004f)
        {
            var clip = KickClip(p);
            var strike = StrikeOf(clip, p.Foot == 0) + Vector3.Back * MathGame.R;
            Boot(p.Foot, body.ToLocal(p.Target), strike + Towards(p, StrikeOf(clip, p.Foot == 0), .42f) - shift - plain[p.Foot], -p.Age, dt);
        }
        if (p.Contact == Touch.Tackle && !p.Slide && p.Age is > 0 and < .08f || p.Contact == Touch.Block && p.Age is > -.12f and <= .004f)
        {
            var to = body.ToLocal(p.Target);
            if (to.Z < -.2f && to.Y < .7f && to.LengthSquared() < 1.4f) Boot(p.Foot, to, Vector3.Zero, p.Contact == Touch.Block ? -p.Age : .08f - p.Age, dt);
        }
        // In a jump the hands go up before the ball is in them.
        float grip = p.Contact == Touch.Save && p.Dive == 0 && p.Slide ? Mathf.Max(p.Grip, Window(-.17f, -.03f, .06f, .3f, p.Age - Stretch)) : p.Grip;
        int hands = grip > p.Grip ? 3 : p.Hands;
        Held = null;
        if (grip <= 0 || hands == 0) return;
        var ball = body.ToLocal(p.Target);
        if (p.Keeper && p.Holding)
        {
            // The ball gives way into his arms and stays there, standing or lying, until he sets about releasing it.
            float mine = Ease(0, Hug, p.Held) * (p.Kick is Kick.Throw or Kick.Punt && p.Age < 0 ? Ease(.1f, .4f, -p.Age) : 1);
            ball = ball.Lerp((rig.PalmAt(0) + rig.PalmAt(1)) / 2, mine);
            Held = body.ToGlobal(ball);
        }
        int near = hands == 1 ? 0 : hands == 2 ? 1 : ball.X < rig.At[0].X ? 0 : 1;
        if (p.Kick != Kick.Throw && (!p.Holding || p.Keeper && p.Held < Hug))
        {
            // Carry the body the part of the way that the arms cannot stretch.
            var d = ball - rig.At[Bone.Arm(near)];
            float beyond = d.Length() - (rig.Upper + rig.Lower + .04f);
            if (beyond > 0) rig.Move(d.Normalized() * Mathf.Min(beyond, .7f) * grip);
        }
        // Palms sit on the ball's surface, one at each side.
        for (int j = 0; j < 2; j++)
        {
            if ((hands & (1 << j)) == 0) continue;
            var palm = rig.PalmAt(j);
            var from = (palm - ball).Normalized();
            var side = rig.G[Bone.Chest] * (j == 0 ? Vector3.Left : Vector3.Right);
            var surface = ball + (from * .5f + side + rig.G[Bone.Chest] * Vector3.Back * .4f).Normalized() * (MathGame.R + .015f);
            rig.ReachHand(j, rig.At[Bone.Hand(j)] + (surface - palm) * grip);
        }
    }

    // Bring a boot's tip to the near side of the ball within the time left, as evenly as that allows. on: how far the clip will have
    // taken it by then.
    private void Boot(int side, Vector3 ball, Vector3 on, float left, float dt)
    {
        var toe = rig.Toe(side) + on;
        var from = toe - ball;
        from.Z = Mathf.Max(from.Z, .04f);
        from.Y = Mathf.Clamp(from.Y, -.03f, .05f);
        var to = (ball + from.Normalized() * MathGame.R / body.Scale.Y - toe).LimitLength(.45f);
        // Carry the hips the part of the way that the leg cannot stretch.
        Vector3 hip = rig.At[Bone.Thigh(side)], reach = rig.At[Bone.Foot(side)] + on + to - hip;
        float beyond = reach.Length() - (rig.Thigh + rig.Shin) * .97f;
        Arrive(ref pull[side], ref pullRate[side], to, left, dt);
        Arrive(ref carry, ref carryRate, beyond > 0 ? reach.Normalized() * Mathf.Min(beyond, .14f) : Vector3.Zero, left, dt);
        pulled[side] = true;
        reaching[side] = Mathf.Max(reaching[side], 1 - left / Notice);
    }

    // Move something so that it is there, and at rest, when the time is up.
    private static void Arrive(ref Vector3 at, ref Vector3 rate, Vector3 to, float left, float dt)
    {
        if (dt <= 0) return;
        // What turns out different at the last moment is not made up for in one jump.
        float all = Mathf.Max(left + dt, .035f);
        Vector3 push = (6 * (to - at) - 4 * all * rate) / (all * all), ease = (6 * all * rate - 12 * (to - at)) / (all * all * all);
        at += rate * dt + push * (dt * dt / 2) + ease * (dt * dt * dt / 6);
        rate += push * dt + ease * (dt * dt / 2);
    }

    // Where the clips will have the toe when the ball is touched.
    private Vector3 Promised(BodyFrame p)
    {
        SampleForward(p.Speed, p.Stride / Mathf.Tau + p.Due * p.Speed / (2 * MathGame.StepLength(p.Speed)), layer);
        if (p.DueKind == 3)
        {
            Trap.Sample(0, other, p.DueFoot == 0);
            layer.Blend(other, 1 - Ease(2, 4.5f, p.Speed));
        }
        rig.Solve(layer);
        return rig.Toe(p.DueFoot);
    }

    // Move the feet by what the ball asks of them. Once it is played the boot follows through and swings back into the clip.
    private void Swing(float dt, bool jump)
    {
        bool asked = pulled[0] || pulled[1];
        for (int i = 0; i < 2; i++)
        {
            if (jump) pull[i] = pullRate[i] = Vector3.Zero;
            else if (!pulled[i]) Spring(ref pull[i], ref pullRate[i], Vector3.Zero, 22, dt);
            pulled[i] = false;
            reaching[i] = Mathf.Max(reaching[i], Ease(.03f, .12f, pull[i].Length()));
        }
        if (jump) carry = carryRate = Vector3.Zero;
        else if (!asked) Spring(ref carry, ref carryRate, Vector3.Zero, 22, dt);
        Span<Vector3> ankle = [rig.At[Bone.Foot(0)], rig.At[Bone.Foot(1)]];
        if (carry.IsZeroApprox() && pull[0].IsZeroApprox() && pull[1].IsZeroApprox()) return;
        rig.Move(carry);
        for (int i = 0; i < 2; i++) rig.Put(i, ankle[i] + pull[i]);
    }

    // The card and the flag in the hand of an official.
    private void Carried(BodyFrame p)
    {
        bool card = p.Gesture is Gesture.YellowCard or Gesture.RedCard;
        if (prop == null) return;
        if (id == 22)
        {
            prop.Visible = card && raised > .5f;
            if (card) ((StandardMaterial3D)prop.MaterialOverride).AlbedoColor = p.Gesture == Gesture.RedCard ? new Color("d81e2c") : new Color("f6d21c");
        }
        // The card stands above the fist, the flag at the end of its short stick.
        var up = rig.G[Bone.Hand(1)] * Vector3.Right;
        var turn = id == 22 ? Basis.Identity : new Basis(new Quaternion(Vector3.Up, up.Normalized()));
        prop.Basis = turn;
        prop.Position = rig.PalmAt(1) + (id == 22 ? up * .06f : turn * new Vector3(.15f, .27f, 0));
    }

    // Eyes on the ball: turn the head from where the clip points it, as far as a neck goes.
    private void Look(BodyFrame p)
    {
        if (watch <= .01f) return;
        var forward = rig.Forward(Bone.Head);
        float yaw = Mathf.Atan2(-forward.X, -forward.Z), pitch = Mathf.Asin(Mathf.Clamp(forward.Y, -1, 1));
        float turn = Mathf.Clamp(Mathf.AngleDifference(yaw, p.Gaze), -1, 1), nod = Mathf.Clamp(p.Nod - pitch, -.6f, .7f);
        for (int k = 0; k < 2; k++)
        {
            float share = (k == 0 ? .4f : .6f) * watch;
            var axis = rig.G[Bone.Neck + k] * Vector3.Right;
            rig.Turn(Bone.Neck + k, new Quaternion(Vector3.Up, turn * share) * new Quaternion(axis.Normalized(), nod * share));
        }
    }
}
