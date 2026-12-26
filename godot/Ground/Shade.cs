using Godot;
using System;

// The soft darkness right under everybody: the sky that a boot, a body on the grass or the ball hides from the ground. No shadow map is fine enough
// for it, and without it people seem to float. A sphere of radius r at height h takes r²h / (h² + d²)^1.5 of the light from a point at distance d,
// so each part of a body is a sphere, and all of them are one draw.
internal sealed class Shade
{
    private const int Parts = 6, Floats = 16;
    // Metres above the grass, which has no height of its own.
    private const float Lift = .012f;
    private readonly float[] buffer = new float[(Tape.People * Parts + 1) * Floats];
    private readonly MultiMesh spots;

    public Shade(Node3D parent)
    {
        spots = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
            UseCustomData = true,
            Mesh = new PlaneMesh { Size = new(2, 2) },
            InstanceCount = Tape.People * Parts + 1,
            CustomAabb = new Aabb(new(-62, 0, -45), new(124, .1f, 90))
        };
        parent.AddChild(new MultiMeshInstance3D { Multimesh = spots, MaterialOverride = Shaders.Material("shade"), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    public void Cast(Athlete[] people, Vector3 ball)
    {
        // Whoever is not in the picture has no shade, and may never have had a pose.
        Array.Clear(buffer);
        for (int i = 0; i < people.Length; i++)
        {
            var who = people[i];
            if (!who.Shown) continue;
            for (int leg = 0; leg < 2; leg++)
            {
                Vector3 ankle = who.AnkleAt(leg), toe = who.ToeAt(leg);
                Put(i * Parts + leg * 2, ankle.Lerp(toe, .2f) + Vector3.Down * .03f, .072f);
                Put(i * Parts + leg * 2 + 1, ankle.Lerp(toe, .8f), .062f);
            }
            var (hips, neck) = who.Trunk;
            Put(i * Parts + 4, hips, .19f);
            Put(i * Parts + 5, hips.Lerp(neck, .75f), .20f);
        }
        Put(people.Length * Parts, ball, FootballSim.MathGame.R);
        spots.Buffer = buffer;
    }

    private void Put(int index, Vector3 at, float radius)
    {
        float height = Mathf.Max(at.Y, radius), whole = radius * radius * height;
        // As far as it takes a fiftieth of the light. What it does not reach is not drawn.
        float reach = Mathf.Sqrt(Mathf.Max(0, Mathf.Pow(whole * 50, 2 / 3f) - height * height));
        var row = buffer.AsSpan(index * Floats, Floats);
        (row[0], row[5], row[10]) = (reach, 1, reach);
        (row[3], row[7], row[11]) = (at.X, Lift, at.Z);
        (row[12], row[13], row[14]) = (whole, height * height, reach);
    }
}
