using Godot;
using FootballSim;

// The people of the menus: they stand on the pitch in front of the crowd, out of focus behind them, in the light of a photographer who has brought
// lamps of his own. The first page has the captain of the player's club to itself. Where a match is chosen both captains are there.
internal sealed class Studio
{
    // Where they stand: beside the centre circle, with the main stand behind them.
    private static readonly Vector3 Spot = new(6, 0, -3), Away = new(0, 0, 300);
    private readonly Node3D root = new() { Position = Spot, Visible = false };
    // Light along the edges of each player, in the colour of his club.
    private readonly SpotLight3D[] edges = new SpotLight3D[2];
    private const float Edge = 26;
    private Vector2 lit;
    private float front;

    public Studio(Node3D parent)
    {
        parent.AddChild(root);
        Lamp(new(-2.6f, 3.3f, 4.4f), new(0, 1, 0), "ffe9d6", 7);
        Lamp(new(3.2f, 2.2f, 4.2f), new(0, 1.1f, 0), "dfe9ff", 2.6f);
        // Each from behind his own man and past the other one, whose nose and lips would catch a white spark of it.
        for (int side = 0; side < 2; side++)
        {
            edges[side] = Lamp(new((side * 2 - 1) * 1.6f, 2.7f, -2.4f), new((side * 2 - 1) * .75f, 1.1f, .1f), "ffffff", Edge);
            (edges[side].SpotAngle, edges[side].LightSpecular) = (19, .3f);
        }
    }

    private SpotLight3D Lamp(Vector3 from, Vector3 to, string color, float energy)
    {
        var lamp = new SpotLight3D { LightColor = new(color), LightEnergy = energy, SpotRange = 9, SpotAngle = 32, SpotAngleAttenuation = .6f, ShadowEnabled = true, ShadowBlur = 1.6f };
        root.AddChild(lamp);
        lamp.LookAtFromPosition(from, to);
        return lamp;
    }

    // Whether the lamps are there.
    public void Open(bool open)
    {
        if (root.Visible == open) return;
        root.Visible = open;
        lit = default;
    }

    public void Dress(Club home, Club away)
    {
        (edges[0].LightColor, edges[1].LightColor) = (home.Shirt.Lerp(Colors.White, .6f), away.Shirt.Lerp(Colors.White, .6f));
    }

    // Two men, the captains: of the home side alone, or both, half turned towards each other, as far as they are there. first: whether this
    // is the first page, on whose right side he stands. Returns how far away they are.
    public float Film(Cast cast, Camera3D camera, (int Home, int Away) captains, bool home, bool away, bool first, float time, float dt)
    {
        float to = first ? 1 : 0;
        front = Settings.Tested ? to : Mathf.MoveToward(front, to, dt * 2.2f);
        float near = Mathf.SmoothStep(0, 1, front);
        away &= !first;
        cast.Stage(i => i == captains.Home && home ? Stand(Mathf.Lerp(-.62f, .02f, near), Mathf.Lerp(.38f, -.2f, near), -.25f, Gesture.Fold)
            : i == captains.Away && away ? Stand(.62f, -.38f, .25f, Gesture.Akimbo)
            : BodyFrame.Standing(Away, 0) with { Hidden = true },
            first ? Spot + new Vector3(-.42f, MathGame.R, .42f) : home && away ? Spot + new Vector3(0, MathGame.R, .75f) : Away, time);
        // The light comes up on whoever has come.
        lit = new(Mathf.MoveToward(lit.X, home ? 1 : 0, dt * 2.5f), Mathf.MoveToward(lit.Y, away ? 1 : 0, dt * 2.5f));
        (edges[0].LightEnergy, edges[1].LightEnergy) = (Edge * lit.X, Edge * lit.Y);
        // On the first page the camera is nearer and looks past him to the left.
        var from = new Vector3(.16f * Mathf.Sin(time * .21f), 1.18f, 4.9f).Lerp(new(-.5f + .22f * Mathf.Sin(time * .17f), 1.24f, 3.7f), near);
        camera.Position = Spot + from;
        camera.Fov = Mathf.Lerp(27, 31, near);
        camera.LookAt(Spot + new Vector3(0, 1.06f, 0).Lerp(new(-.78f, 1.12f, 0), near));
        return 4.2f;

        static BodyFrame Stand(float x, float turn, float gaze, Gesture gesture) =>
            BodyFrame.Standing(Spot + new Vector3(x, 0, .1f), Mathf.Pi + turn) with { Gaze = gaze, Gesture = gesture };
    }
}
