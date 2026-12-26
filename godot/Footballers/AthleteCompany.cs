using Godot;
using FootballSim;

// Whoever is next to him: an arm around a team-mate in joy, and room for the elbows of everybody else.
internal sealed partial class Athlete
{
    private Athlete? next;    // whoever is nearest to him, and how far away
    private float distance;
    private bool glad;
    private readonly float[] clasp = new float[2];      // how far each hand is on a team-mate's shoulder, and where that is
    private readonly Vector3[] hug = new Vector3[2];
    private readonly Vector3[] room = new Vector3[2], roomRate = new Vector3[2];    // how far each hand gives way to the man beside him

    private void Meet(Athlete[] all)
    {
        (next, distance) = (null, 9);
        foreach (var other in all)
        {
            float gap = other == this || !other.body.Visible ? 9 : other.body.Position.DistanceTo(body.Position);
            if (gap < distance) (next, distance) = (other, gap);
        }
    }

    // Around the scorer a hand goes to the shoulder of the man beside him.
    private void Embrace(BodyFrame p, float dt, bool jump)
    {
        for (int j = 0; j < 2; j++)
        {
            float want = 0;
            if (p.Cheer >= 0 && next is { glad: true } mate)
            {
                var there = body.ToLocal(mate.body.Position);
                float side = j == 0 ? -there.X : there.X;
                want = Ease(1.5f, 1.1f, distance) * Ease(-.1f, .25f, side / Mathf.Max(distance, .01f)) * Ease(4, 1.5f, p.Speed);
                int shoulder = mate.body.ToLocal(body.Position).X < 0 ? 0 : 1;
                var place = body.ToLocal(mate.body.ToGlobal(mate.rig.At[Bone.Arm(shoulder)])) + Vector3.Up * .1f;
                hug[j] = clasp[j] < .02f ? place : hug[j].Lerp(place, 1 - Mathf.Exp(-12 * dt));
            }
            clasp[j] = jump ? want : Mathf.MoveToward(clasp[j], want, 2.5f * dt);
            if (clasp[j] > 0) rig.ReachHand(j, rig.At[Bone.Hand(j)].Lerp(hug[j], Ease(0, 1, clasp[j])));
        }
    }

    // No arm goes through the man beside him: where it would, it gives way to the surface of his trunk, as softly as an arm that is pushed.
    private void MakeRoom(float dt, bool jump)
    {
        const float thick = .26f;
        bool close = next != null && distance < 1.4f;
        var trunk = close ? next!.Trunk : default;
        Vector3 low = body.ToLocal(trunk.Low), up = body.ToLocal(trunk.High) - low;
        for (int j = 0; j < 2; j++)
        {
            var push = Vector3.Zero;
            for (float part = .25f; part <= 1 && close; part += .25f)
            {
                var at = rig.At[Bone.Fore(j)].Lerp(rig.PalmAt(j), part);
                float along = (at - low).Dot(up) / up.LengthSquared();
                var off = at - low - up * along;
                float gap = off.Length(), inside = (thick - gap) * Ease(-.15f, .05f, along) * Ease(1.25f, 1.05f, along);
                // Halfway up the forearm the hand has to move further to make the same room.
                inside /= Mathf.Max(part, .5f);
                if (inside > push.Length()) push = (gap > .01f ? off / gap : -low.Normalized()) * inside;
            }
            if (jump) (room[j], roomRate[j]) = (push, Vector3.Zero);
            else Spring(ref room[j], ref roomRate[j], push, 22, dt);
            float deep = room[j].Length();
            if (deep > .0005f) rig.ReachHand(j, rig.At[Bone.Hand(j)] + room[j], Ease(0, .05f, deep));
        }
    }
}
