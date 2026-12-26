using Godot;
using FootballSim;
using System;

// Everyone and everything that moves on the pitch: 22 players, three officials and the ball.
internal sealed class Cast
{
    public readonly Athlete[] People = new Athlete[Tape.People];
    private readonly Node3D ball;
    private readonly Shirts shirts;
    private readonly Marker target, mark;
    private readonly Shade shade;
    public readonly Sight Sight;
    public readonly Touchline Line;

    public Cast(Node3D parent)
    {
        shirts = new Shirts(parent);
        for (int i = 0; i < People.Length; i++) People[i] = new Athlete(parent, i);
        ball = GD.Load<PackedScene>("res://models/Ball.glb").Instantiate<Node3D>();
        ((MeshInstance3D)ball.FindChildren("*", "MeshInstance3D", true, false)[0]).MaterialOverride = Shaders.Material("ball");
        parent.AddChild(ball);
        // The team-mate a pass would go to.
        target = new(parent, Palette.Paper, .46f, .03f, .1f, .8f, false, 6);
        // Where a cross from a set piece comes down.
        mark = new(parent, Palette.Yellow, 1.1f, .09f, .34f);
        shade = new Shade(parent);
        Sight = new Sight(parent);
        Line = new Touchline(parent);
    }

    public Vector3 Ball => ball.Position;

    // share: how much of the match has been played.
    public void Soil(float share)
    {
        foreach (var who in People) who.Soil(share);
    }

    public Texture2D Letters => shirts.Texture;

    public void Dress(Fixture fixture)
    {
        for (int i = 0; i < 22; i++) worn[i] = Wears(fixture, null, i);
        shirts.Print(fixture, worn);
        for (int i = 0; i < People.Length; i++) Dress(fixture, i);
    }

    // Who the 22 are at present: the number of each and whether he wears the armband.
    private readonly (int Number, bool Band)[] worn = new (int, bool)[22];
    private static (int, bool) Wears(Fixture fixture, int[]? then, int i) => (then?[i] ?? fixture.Number(i), i == fixture.Captain(i / 11, then));

    // Before each picture: somebody may have come on for another one, and a replay shows those who were there. then: their numbers, see Reel.
    public void Swap(Fixture fixture, int[]? then)
    {
        uint changed = 0;
        for (int i = 0; i < 22; i++)
        {
            var now = Wears(fixture, then, i);
            if (now == worn[i]) continue;
            worn[i] = now;
            changed |= 1u << i;
        }
        if (changed == 0) return;
        shirts.Print(fixture, worn);
        for (int i = 0; i < 22; i++) if ((changed >> i & 1) != 0) Dress(fixture, i);
    }

    private void Dress(Fixture fixture, int i)
    {
        if (i < 22) People[i].Become(fixture.Teams[i / 11].Club, worn[i].Number);
        else People[i].Become(-1, i, Athlete.Stranger(fixture, i - 22));
        People[i].Kit(i < 22 ? fixture.Club(i / 11) : null, i < 22 && i % 11 == 0 ? fixture.Keeper(i / 11) : null, shirts.Texture, i < 22 && worn[i].Band);
    }

    // The recorded match between two pictures. marks: the marker under each player, see Athlete.Render. slips: how far each is shown from his
    // place, and last the ball.
    public void Show(Picture a, Picture b, float t, double clock, float dt, float rate, ReadOnlySpan<int> marks, int receiver, ReadOnlySpan<Vector3> slips)
    {
        for (int i = 0; i < People.Length; i++)
        {
            var frame = BodyFrame.Blend(a.Bodies[i], b.Bodies[i], t);
            People[i].Render(frame with { Position = frame.Position + slips[i] }, (float)(clock / 120), i < 22 ? marks[i] : 0, People);
        }
        Vector3 from = new(a.Ball.P.X, a.Ball.H, -a.Ball.P.Y), to = new(b.Ball.P.X, b.Ball.H, -b.Ball.P.Y);
        ball.Position = (from.DistanceSquaredTo(to) < 25 ? from.Lerp(to, t) : to) + slips[People.Length];
        foreach (int keeper in new[] { 0, 11 })
            if (a.Bodies[keeper].Holding && People[keeper].Held is Vector3 held) ball.Position = held;
        var velocity = new Vector3(a.Ball.Velocity.X, 0, -a.Ball.Velocity.Y);
        // Rolling without slipping on the ground; in flight the ball keeps the spin it was struck with.
        var spin = a.Ball.H <= MathGame.R + .01f ? Vector3.Up.Cross(velocity) / MathGame.R
            : Vector3.Up.Cross(velocity.Normalized()) * a.Ball.Top + Vector3.Up * a.Ball.Spin;
        if (dt > 0 && spin.LengthSquared() > .001f) ball.Rotate(spin.Normalized(), spin.Length() * dt * rate);
        shade.Cast(People, ball.Position);
        target.Visible = receiver >= 0;
        if (receiver >= 0) target.Place(People[receiver].Position);
    }

    // The landing point of a corner or wide free kick, for whoever is taking it.
    public void Mark(System.Numerics.Vector2? at)
    {
        mark.Visible = at.HasValue;
        if (at is System.Numerics.Vector2 p) mark.Place(new(p.X, 0, -p.Y));
    }

    // Whoever stands where the camera is would fill the picture with an elbow. He is left out of it.
    public void StepAside(Vector3 camera)
    {
        foreach (var who in People)
            if (camera.Y < 2.6f && new Vector2(who.Position.X - camera.X, who.Position.Z - camera.Z).Length() < 1.5f) who.Visible(false);
    }

    // A staged scene before the match.
    public void Stage(Func<int, BodyFrame> pose, Vector3 ballAt, float time)
    {
        for (int i = 0; i < People.Length; i++) People[i].Render(pose(i), time, 0, People);
        ball.Position = ballAt;
        shade.Cast(People, ballAt);
        target.Visible = mark.Visible = false;
        Sight.Hide();
        Line.Hide();
    }
}
