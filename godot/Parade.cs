using Godot;
using FootballSim;

// Staged scenes outside the match: the captains behind the menu, the walk out of the tunnel and the line-ups.
internal static class Parade
{
    public const float Flyover = 5.5f, Walkout = 6.5f, Line = 6, Length = Flyover + Walkout + 2 * Line;
    private const float Pace = 1.45f, LineZ = -14;
    private static readonly Vector3 Away = new(0, 0, 300);

    private static BodyFrame Nobody => BodyFrame.Standing(Away, 0) with { Hidden = true };

    // Both number tens at the centre spot, half turned towards each other.
    public static BodyFrame Captains(int i) => i switch
    {
        9 => BodyFrame.Standing(new(-.62f, 0, .1f), Mathf.Pi + .38f) with { Gaze = -.25f },
        20 => BodyFrame.Standing(new(.62f, 0, .1f), Mathf.Pi - .38f) with { Gaze = .25f },
        _ => Nobody
    };

    // Officials in front, then the teams side by side, one and a half metres apart.
    public static BodyFrame Walk(int i, float t)
    {
        float x, back;
        if (i >= 22) (x, back) = ((i - 22) switch { 0 => 0, 1 => -.9f, _ => .9f }, i == 22 ? 0 : .5f);
        else (x, back) = (i < 11 ? -1.05f : 1.05f, 2.4f + 1.45f * ((i % 11 + 10) % 11 == 9 ? 0 : i % 11 + 1));
        float gone = t * Pace;
        var at = new Vector3(x, 0, -38 - back + gone);
        // Those still under the stand cannot be seen.
        if (at.Z < -47.5f) return Nobody;
        return BodyFrame.Standing(at, Mathf.Pi) with
        {
            Speed = Pace,
            Stride = Mathf.PosMod(Mathf.Pi * gone / MathGame.StepLength(Pace) + i * 1.7f, Mathf.Tau),
            Gaze = .22f * Mathf.Sin(t * .9f + i * 2.1f)
        };
    }

    public static float Place(int i) => i switch { 22 => 0, 23 => -.75f, 24 => .75f, < 11 => -1.75f - .84f * i, _ => 1.75f + .84f * (i - 11) };

    public static BodyFrame LineUp(int i, float t) =>
        BodyFrame.Standing(new(Place(i), 0, LineZ), Mathf.Pi) with { Gaze = .12f * Mathf.Sin(t * .7f + i * 1.9f), Nod = .03f * Mathf.Sin(t + i) };

    // The camera of each scene. Returns the subject's distance for the focus.
    public static float Film(Camera3D camera, float t)
    {
        if (t < Flyover)
        {
            float u = Mathf.SmoothStep(0, 1, t / Flyover);
            camera.Position = new Vector3(-46, 31, 26).Lerp(new(-14, 15, 33), u);
            camera.Fov = Mathf.Lerp(62, 46, u);
            camera.LookAt(new Vector3(10, 6, -22).Lerp(new(4, 4, -34), u));
            return 0;
        }
        t -= Flyover;
        if (t < Walkout)
        {
            float u = t / Walkout;
            camera.Position = new Vector3(3.4f, 1.25f, -29.5f).Lerp(new(2.6f, 1.55f, -23.5f), u);
            camera.Fov = 30;
            camera.LookAt(new Vector3(0, 1.25f, -38.5f + t * Pace));
            return 8;
        }
        t -= Walkout;
        bool away = t >= Line;
        float p = Mathf.SmoothStep(-.15f, 1.1f, (away ? t - Line : t) / Line);
        float side = away ? 1 : -1, x = side * Mathf.Lerp(away ? 2.2f : 9.9f, away ? 9.9f : 2.2f, p);
        camera.Position = new(x + side * .9f, 1.62f, LineZ + 2.7f);
        camera.Fov = 36;
        camera.LookAt(new Vector3(x, 1.42f, LineZ));
        return 2.8f;
    }

    public static void FilmMenu(Camera3D camera, float time)
    {
        camera.Position = new(.16f * Mathf.Sin(time * .21f), 1.18f, 4.9f);
        camera.Fov = 29;
        camera.LookAt(new Vector3(0, 1.02f, 0));
    }
}
