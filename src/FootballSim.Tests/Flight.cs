using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// The ball in the air, on the turf and against the goal frame.
public class Flight
{
    [Fact]
    public void RollAndFlight()
    {
        var b = new Ball
        {
            Velocity = V.UnitX * 12,
            H = .11f
        };
        for (int i = 0; i < 240; i++)
            b.Step();
        Assert.InRange(Math.Abs(b.P.X - MathGame.Roll(12, 2)), 0, .05f);
        b.Lift = 6;
        b.Spin = 25;
        bool bounce = false;
        for (int i = 0; i < 240; i++)
        {
            float before = b.Lift;
            b.Step();
            bounce |= before < 0 && b.Lift > 0;
        }

        Assert.True(bounce && b.P.Y > 0);
    }

    [Fact]
    public void GoalFrameUsesPostAndBarTubeCentres()
    {
        var inside = new Ball { P = new V(52.3f, MathGame.Post - MathGame.R - .01f), H = MathGame.R, Velocity = V.UnitX * 20 };
        for (int i = 0; i < 4; i++) inside.Step();
        Assert.True(inside.Velocity.X > 0, "a ball fully inside the post should not strike the tube");

        var post = new Ball { P = new V(52.3f, MathGame.Post + MathGame.Tube), H = 1.2f, Velocity = V.UnitX * 20 };
        for (int i = 0; i < 4; i++) post.Step();
        Assert.True(post.Velocity.X < 0, "a ball on the post axis should rebound");

        var under = new Ball { P = new V(52.3f, 0), H = MathGame.Bar - MathGame.R - .01f, Lift = 0, Velocity = V.UnitX * 20 };
        for (int i = 0; i < 4; i++) under.Step();
        Assert.True(under.Velocity.X > 0, "a ball fully under the bar should not strike the tube");

        var bar = new Ball { P = new V(52.3f, 0), H = MathGame.Bar + MathGame.Tube, Lift = 0, Velocity = V.UnitX * 20 };
        for (int i = 0; i < 4; i++) bar.Step();
        Assert.True(bar.Velocity.X < 0 || bar.Lift > 0, "a ball on the bar axis should rebound");
    }
}
