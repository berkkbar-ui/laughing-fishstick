using Godot;
using FootballSim;

// What the taker of a free kick or a penalty sees before he strikes: an ellipse on the goal line where the ball is heading, as wide as it may stray,
// and at a free kick the first third of its way there.
internal sealed class Sight
{
    private const int Dots = 16;
    private readonly MeshInstance3D marker;
    private readonly ShaderMaterial paint = Shaders.Material("sight");
    private readonly MultiMeshInstance3D way;

    public Sight(Node3D parent)
    {
        marker = new MeshInstance3D { Mesh = new QuadMesh(), MaterialOverride = paint, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        way = new MultiMeshInstance3D
        {
            Multimesh = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = new SphereMesh { Radius = .045f, Height = .09f, RadialSegments = 10, Rings = 5 },
                InstanceCount = Dots
            },
            MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("ffffffd8"), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha },
            Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        };
        parent.AddChild(marker);
        parent.AddChild(way);
    }

    public bool Shown => marker.Visible;
    // Half the width of the marker in metres.
    public float Wide { get; private set; }
    // Its middle on the goal line, across and up.
    public Vector2 Spot { get; private set; }

    public void Hide() => marker.Visible = way.Visible = false;

    // power and style: of the kick as it is being charged, or as it has been ordered.
    public void Show(Match match, float power, Style style)
    {
        var ball = match.Preview(power, style, out var spread);
        var start = ball.P;
        float end = match.Direction(match.Last / 11) * MathGame.End;
        if (match.State is Phase.Penalty or Phase.Shootout) end = Mathf.Sign(match.Routine.Mark.X) * MathGame.End;
        float whole = Mathf.Abs(end - start.X), third = whole / 3;
        int dot = 0;
        // Only until it is close: on the line it could strike a post and come back.
        for (int i = 0; i < 480 && Mathf.Abs(ball.P.X - start.X) < whole - .4f; i++)
        {
            ball.Step();
            // A dot at every sixteenth of the first third.
            for (; dot < Dots && Mathf.Abs(ball.P.X - start.X) >= third * (dot + 1) / Dots; dot++)
                way.Multimesh.SetInstanceTransform(dot, new Transform3D(Basis.FromScale(Vector3.One * (1.15f - .5f * dot / Dots)), new Vector3(ball.P.X, ball.H, -ball.P.Y)));
        }
        float rest = Mathf.Abs(ball.Velocity.X) > 1 ? (end - ball.P.X) / ball.Velocity.X : 0;
        ball.P += ball.Velocity * rest;
        ball.H = Mathf.Max(MathGame.R, ball.H + ball.Lift * rest);
        Spot = new Vector2(-ball.P.Y, ball.H);
        way.Visible = match.Shooting;
        Wide = spread.X;
        var half = new Vector2(spread.X, spread.Y) + Vector2.One * .15f;
        ((QuadMesh)marker.Mesh).Size = half * 2;
        marker.Position = new Vector3(end, ball.H, -ball.P.Y);
        marker.Rotation = new Vector3(0, end > 0 ? -Mathf.Pi / 2 : Mathf.Pi / 2, 0);
        paint.SetShaderParameter("half_size", half);
        paint.SetShaderParameter("spread", new Vector2(spread.X, spread.Y));
        // Another colour, and crossed out, once the middle of it misses the goal.
        paint.SetShaderParameter("tint", ball.InMouth ? Palette.Yellow : Palette.Warning);
        paint.SetShaderParameter("missed", ball.InMouth ? 0 : 1);
        marker.Visible = true;
    }
}
