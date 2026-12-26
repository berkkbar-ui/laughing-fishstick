using Godot;
using FootballSim;
using System;

// A foot that carries weight stays where it has landed. The lock sits at the ball of the foot, so that the heel can lift.
internal sealed partial class Athlete
{
    private readonly Vector3[] foothold = new Vector3[2], drift = new Vector3[2], ballWas = new Vector3[2];
    private readonly bool[] locked = new bool[2], stepping = new bool[2];
    // How far each foot is held to the ground, 0 to 1, and how high it clears the grass otherwise.
    private readonly float[] hold = new float[2], holdRate = new float[2], clearance = new float[2], clearRate = new float[2];
    // Where each sole was drawn last, and how fast it moves over the pitch: one that goes somewhere is lifted, not dragged.
    private readonly Vector3[] trod = new Vector3[2];
    private readonly float[] skim = new float[2];
    private readonly Vector3[] settling = new Vector3[2], settleRate = new Vector3[2];
    // In one-off moves a foot stays where it lands while its ankle is this close to standing height and slower than this.
    // A foothold further than LockReach from where the clip has the foot is given up for a new step.
    private const float LockHeight = .055f, LockSpeed = 1.6f, LockReach = .28f;

    // The larger of a height and nought, without a corner.
    private static float Floor(float height) => .015f * Mathf.Log(1 + Mathf.Exp(height / .015f));

    // Whether a foot that stays where it is would hang in the air, however low the hips can go.
    private bool OutOfReach(int side, Vector3 ball, Vector3 place)
    {
        var hip = rig.At[Bone.Thigh(side)];
        var ankle = rig.At[Bone.Foot(side)] + body.GlobalTransform.Basis.Inverse() * (place - ball);
        float flat = new Vector2(ankle.X - hip.X, ankle.Z - hip.Z).Length(), leg = rig.Thigh + rig.Shin, height = hip.Y - .09f - ankle.Y + rig.Sole(side);
        return flat * flat + height * height > leg * leg;
    }

    // Hold each standing foot at the spot where it landed. The lock sits at the ball of the foot, so the heel can lift.
    private void Plant(BodyFrame p, float dt, bool jump)
    {
        Span<Vector3> target = stackalloc Vector3[2];
        float drop = 0;
        // How much shorter than its full length a leg stays: a man who stands has his knees all but straight, 8 degrees, and one who runs lands on a bent
        // one, 25 degrees.
        float give = Mathf.Lerp(.005f, .048f, Ease(.3f, 5, p.Speed));
        for (int i = 0; i < 2; i++)
        {
            // The standing foot of a kick stays behind on the grass while the body goes on over it.
            var stay = i != p.Foot && p.Contact is Touch.Instep or Touch.Laces ? Standing(p) : Vector3.Zero;
            var ankle = rig.At[Bone.Foot(i)] + stay;
            var ground = body.ToGlobal(rig.Ball(i) + stay);
            var glide = jump || dt <= 0 ? Vector3.Zero : ((ground - ballWas[i]) with { Y = 0 }) / dt;
            float pace = jump || dt <= 0 ? 9 : glide.Length(), sole = rig.Sole(i);
            ballWas[i] = ground;
            // The gait knows which foot carries the weight. In a one-off move it is the low and slow one.
            bool loaded = stance < .3f ? pose.Weight[i] > (locked[i] ? .35f : .6f)
                : ankle.Y < rig.AnkleHeight + LockHeight && sole < .03f && pace < LockSpeed + (locked[i] ? 1.2f : 0) + p.Speed * .12f + 3 * braking;
            if (jump || footless > 0 || reaching[i] > 0) loaded = false;
            if (!loaded || drift[i].Length() < .05f) stepping[i] = false;
            if (loaded && !locked[i] && !stepping[i]) foothold[i] = ground + drift[i];
            var off = (foothold[i] - ground) with { Y = 0 };
            // Too far off, or behind him at the full stretch of his leg: time for a step.
            stepping[i] |= loaded && (off.Length() > LockReach || locked[i] && OutOfReach(i, ground, foothold[i]));
            bool lands = !locked[i];
            locked[i] = loaded && !stepping[i];
            // A standing foot touches the grass, a moving one clears it, and boots never cut into the pitch. All of this eases in and out:
            // a foot that is held or let go at once would jerk the knee.
            float clear = stepping[i] ? .06f : Mathf.Max(.02f * (1 - Ease(0, .3f, stance)), Mathf.Max(.045f * Ease(0, .25f, braking), footless > 0 ? 0 : .06f * Ease(.6f, 2.5f, skim[i])));
            if (jump) (drift[i], driftRate[i], hold[i], holdRate[i], clearance[i], clearRate[i]) = (Vector3.Zero, Vector3.Zero, 0, 0, clear, 0);
            else
            {
                if (!locked[i]) Spring(ref drift[i], ref driftRate[i], Vector3.Zero, 20, dt);
                else if (dt > 0)
                {
                    // It comes to rest within two hundredths of a second and then does not move at all.
                    if (lands) (settling[i], settleRate[i]) = (Vector3.Zero, glide + driftRate[i]);
                    else Spring(ref settling[i], ref settleRate[i], Vector3.Zero, 110, dt);
                    driftRate[i] = (off + settling[i] - drift[i]) / dt;
                    drift[i] = off + settling[i];
                }
                Spring(ref hold[i], ref holdRate[i], locked[i] ? 1 : 0, 60, dt);
                Spring(ref clearance[i], ref clearRate[i], clear, 30, dt);
            }
            float free = 1 - reaching[i];
            target[i] = ankle + body.GlobalTransform.Basis.Inverse() * drift[i] * free + Vector3.Up * Mathf.Lerp(Floor(clearance[i] * free - sole), sole < 0 ? -sole : -sole * Mathf.Exp(-150 * sole * sole), hold[i] * free);
            reaching[i] = jump ? 0 : Mathf.MoveToward(reaching[i], 0, 8 * dt);
            if (footless == 0)
            {
                // Sink the hips when a planted foot would be out of reach.
                var hip = rig.At[Bone.Thigh(i)];
                float flat = new Vector2(target[i].X - hip.X, target[i].Z - hip.Z).Length(), leg = (rig.Thigh + rig.Shin) * (1 - give / 2);
                if (locked[i] && flat < leg) drop = Mathf.Max(drop, hip.Y - target[i].Y - Mathf.Sqrt(leg * leg - flat * flat));
            }
        }
        if (jump) sink = sinkRate = 0;
        else Spring(ref sink, ref sinkRate, Mathf.Clamp(drop, 0, .09f), 30, dt);
        rig.Move(Vector3.Down * sink);
        for (int i = 0; i < 2; i++)
        {
            rig.ReachFoot(i, target[i], give);
            var at = body.ToGlobal(rig.Ball(i));
            skim[i] = jump || dt <= 0 ? 0 : new Vector2(at.X - trod[i].X, at.Z - trod[i].Z).Length() / dt;
            trod[i] = at;
        }
    }

    // How far a standing foot on the grass is from where the clip has it, which knows nothing of the player's speed.
    private Vector3 Standing(BodyFrame p)
    {
        float t = p.Age, lead = Mathf.Min(p.Duration, .24f), w = Window(-lead, -.4f * lead, .05f, .2f, t);
        if (w <= 0 || p.Speed < .1f) return Vector3.Zero;
        float course = Mathf.AngleDifference(heading, p.Course), reach = .4f / p.Speed;
        return new Vector3(-Mathf.Sin(course), 0, -Mathf.Cos(course)) * p.Speed * w * Mathf.Clamp(-.03f - t, -reach, reach);
    }
}
