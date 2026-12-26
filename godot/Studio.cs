using Godot;
using FootballSim;

// Where two teams are shown while they are chosen: a player of each in front of a wall in the colours of both clubs. The stadium is put away meanwhile.
internal sealed class Studio
{
    private static readonly Vector3 Away = new(0, 0, 300);
    private readonly Node3D root = new();
    private readonly ShaderMaterial wall = Shaders.Material("wall"), floor = Shaders.Material("stage");
    // Light along the edges of each player, in the colour of his club.
    private readonly SpotLight3D[] edges = new SpotLight3D[2];
    private const float Edge = 22;
    private readonly Godot.Environment air = new()
    {
        BackgroundMode = Godot.Environment.BGMode.Color,
        BackgroundColor = Palette.Ink,
        AmbientLightSource = Godot.Environment.AmbientSource.Color,
        AmbientLightColor = new("d6d9e2"),
        AmbientLightEnergy = .42f,
        TonemapMode = Godot.Environment.ToneMapper.Agx,
        TonemapAgxContrast = 1.4f
    };
    private Vector2 lit;

    public Studio(Node3D parent)
    {
        parent.AddChild(root);
        root.AddChild(new MeshInstance3D { Mesh = new QuadMesh(), MaterialOverride = wall, ExtraCullMargin = 1000, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        root.AddChild(new MeshInstance3D { Mesh = new PlaneMesh { Size = new(9, 7) }, MaterialOverride = floor });
        foreach (var material in new[] { wall, floor }) material.SetShaderParameter("ink", Palette.Ink);
        Lamp(new(-2.4f, 3.4f, 4.2f), new(0, 1, 0), "ffe8d0", 6);
        Lamp(new(2.8f, 2.4f, 4.2f), new(0, 1.1f, 0), "e6efff", 2.4f);
        // Each from behind his own man and past the other one, whose nose and lips would catch a white spark of it.
        for (int side = 0; side < 2; side++)
        {
            edges[side] = Lamp(new((side * 2 - 1) * 1.5f, 2.6f, -2.2f), new((side * 2 - 1) * .75f, 1.1f, .1f), "ffffff", Edge);
            (edges[side].SpotAngle, edges[side].LightSpecular) = (17, .3f);
        }
        root.Visible = false;
    }

    private SpotLight3D Lamp(Vector3 from, Vector3 to, string color, float energy)
    {
        var lamp = new SpotLight3D { LightColor = new(color), LightEnergy = energy, SpotRange = 9, SpotAngle = 32, SpotAngleAttenuation = .6f, ShadowEnabled = true, ShadowBlur = 1.6f };
        root.AddChild(lamp);
        lamp.LookAtFromPosition(from, to);
        return lamp;
    }

    // Whether the studio is there instead of the stadium.
    public void Open(bool open, Camera3D camera, Stadium stadium)
    {
        if (root.Visible == open) return;
        (root.Visible, stadium.Shown, camera.Environment) = (open, !open, open ? air : null);
        lit = Vector2.Zero;
    }

    public void Dress(Club home, Club away)
    {
        Color[] shirts = [home.Shirt, away.Shirt];
        wall.SetShaderParameter("shirt", shirts);
        wall.SetShaderParameter("trim", new[] { home.Trim, away.Trim });
        wall.SetShaderParameter("second", new[] { home.Second, away.Second });
        floor.SetShaderParameter("shirt", shirts);
        for (int side = 0; side < 2; side++) edges[side].LightColor = shirts[side].Lerp(Colors.White, .55f);
    }

    // Both number tens, half turned towards each other, or only those who are there.
    public void Film(Cast cast, Camera3D camera, bool home, bool away, float time, float dt)
    {
        cast.Stage(i => i == 9 && home || i == 20 && away
            ? BodyFrame.Standing(new(i == 9 ? -.59f : .59f, 0, .1f), Mathf.Pi + (i == 9 ? .38f : -.38f)) with { Gaze = i == 9 ? -.25f : .25f, Gesture = i == 9 ? Gesture.Fold : Gesture.Akimbo }
            : BodyFrame.Standing(Away, 0) with { Hidden = true }, home && away ? new(0, MathGame.R, .75f) : Away, time);
        // The light comes up on whoever has come.
        lit = new(Mathf.MoveToward(lit.X, home ? 1 : 0, dt * 2.5f), Mathf.MoveToward(lit.Y, away ? 1 : 0, dt * 2.5f));
        wall.SetShaderParameter("lit", lit);
        floor.SetShaderParameter("lit", lit);
        (edges[0].LightEnergy, edges[1].LightEnergy) = (Edge * lit.X, Edge * lit.Y);
        camera.Position = new(.16f * Mathf.Sin(time * .21f), 1.18f, 4.9f);
        camera.Fov = 27;
        camera.LookAt(new Vector3(0, 1.06f, 0));
    }
}
