using Godot;
using FootballSim;
using System;

// The face of a footballer: eyes on the game, lids that blink, and what the effort or the score does to him.
// The shapes come from EXPRESSIONS in tools/blender/heads.py.
internal sealed partial class Athlete
{
    private const int Blink = 0, Strain = 1, Joyful = 2, Grief = 3;
    private static readonly string[] Expressions = ["Blink", "Strain", "Joy", "Grief"];
    // How far an eye turns before the head has to follow, in radians.
    private const float GazeWide = .5f, GazeUp = .28f, GazeDown = .42f;
    private readonly int[] shapes = new int[Expressions.Length];
    private readonly float[] mood = new float[Expressions.Length], shown = new float[Expressions.Length];
    private Vector2 eyes, eyesShown = new(9, 9);

    private void FindFace()
    {
        for (int k = 0; k < Expressions.Length; k++) shapes[k] = head.FindBlendShapeByName(Expressions[k]);
        eyesShown = new(9, 9);
        Array.Clear(shown);
    }

    private void Face(BodyFrame p, float time, float dt, bool jump)
    {
        // What is left between the head and the target is up to the eyes. They jump from point to point and rest there.
        var target = new Vector3(-Mathf.Sin(p.Gaze) * Mathf.Cos(p.Nod), Mathf.Sin(p.Nod), -Mathf.Cos(p.Gaze) * Mathf.Cos(p.Nod));
        var seen = rig.G[Bone.Head].Inverse() * target;
        float rest = (time + id * .37f) / .8f;
        var glance = new Vector2(Chance(Mathf.FloorToInt(rest)) - .5f, Chance(Mathf.FloorToInt(rest) + 911) - .5f) * new Vector2(.10f, .05f);
        var aim = new Vector2(Mathf.Atan2(seen.X, -seen.Z), Mathf.Asin(Mathf.Clamp(seen.Y, -1, 1)));
        // Nobody rolls his eyes at something behind him.
        aim *= 1 - Ease(1.2f, 2.2f, Mathf.Abs(aim.X));
        // In joy a man looks where he turns his face: with his head thrown back, eyes on the pitch would vanish behind the lids.
        if (p.Cheer >= 0) aim *= .2f;
        aim = new Vector2(Mathf.Clamp(aim.X + glance.X, -GazeWide, GazeWide), Mathf.Clamp(aim.Y + glance.Y, -GazeDown, GazeUp));
        eyes = jump ? aim : eyes.Lerp(aim, 1 - Mathf.Exp(-dt / .03f));
        if (eyes.DistanceSquaredTo(eyesShown) > 1e-4f) head.SetInstanceShaderParameter("gaze", eyesShown = eyes);

        bool struck = p.Contact != Touch.None;
        float down = p.Fall < 3 ? Window(0, .15f, 1.2f, 3, p.Fall) : 0;
        float effort = Mathf.Max(struck ? Mathf.Lerp(.35f, 1, p.Power) * Window(-.3f, -.05f, .12f, .5f, p.Age) : 0, .5f * Ease(6, 9, p.Speed));
        effort = Mathf.Max(effort, Mathf.Max(.7f * p.Brace.Length(), Mathf.Max(p.Slide || p.Dive != 0 ? .9f : 0, .8f * down)));
        bool happy = p.Cheer >= 0, sad = p.Gloom >= 0;
        Feel(Strain, happy ? 0 : effort, 9);
        Feel(Joyful, happy ? 1 : 0, 4);
        Feel(Grief, sad ? 1 : .5f * down, 3);

        // A blink every few seconds takes a fifth of a second. The lids also follow the eyes down, and shut when the head meets the ball.
        const float Cycle = 3.7f;
        float at = time + id * 1.37f;
        int turn = Mathf.FloorToInt(at / Cycle);
        float lids = Window(0, .06f, .08f, .2f, at - turn * Cycle - Chance(turn) * 3.4f);
        if (p.Contact == Touch.Header) lids = Mathf.Max(lids, Window(-.06f, -.01f, .04f, .14f, p.Age));
        mood[Blink] = Mathf.Max(lids, .55f * Ease(.08f, GazeDown, -eyes.Y));

        for (int k = 0; k < shapes.Length; k++)
        {
            if (Mathf.Abs(mood[k] - shown[k]) < .01f) continue;
            shown[k] = mood[k];
            head.SetBlendShapeValue(shapes[k], mood[k]);
        }

        void Feel(int shape, float want, float rate) => mood[shape] = jump ? want : Mathf.Lerp(mood[shape], want, 1 - Mathf.Exp(-dt * rate));
        float Chance(int n) => (uint)((n * 73856093) ^ (id * 19349663 + 83492791)) % 1000u / 1000f;
    }
}
