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

    // Drag coefficient of one tick of level flight.
    private static float Drag(float speed, float spin = 0)
    {
        var b = new Ball { H = 5, Velocity = V.UnitX * speed, Spin = spin };
        b.Step();
        return (speed - b.Velocity.Length()) / MathGame.Dt / (.5f * 1.2f * MathF.PI * .11f * .11f / .43f * speed * speed);
    }

    // Wind tunnels give about 0.43 to 0.47 for a slow football and 0.15 to 0.18 for a fast one. The drop ends at a Reynolds
    // number of 2.2 to 3.0 x 10^5, which is 15 to 21 m/s in air of 20 degrees.
    [Fact]
    public void DragFallsAtTheMeasuredSpeed()
    {
        Assert.InRange(Drag(6), .43f, .48f);
        Assert.InRange(Drag(25), .15f, .185f);
        Assert.InRange(Drag(21), .15f, .185f);
        Assert.True(Drag(13) > 1.3f * Drag(21), "at 13 m/s the drop has not ended");
    }

    // Filmed free kicks that curl have a drag coefficient of 0.25 to 0.30 and a lift coefficient of 0.23 to 0.29 (Bray and Kerwin).
    [Fact]
    public void ACurlingBallFeelsMoreDragAndALiftAsFilmed()
    {
        const float speed = 25, spin = 60;
        var b = new Ball { H = 5, Velocity = V.UnitX * speed, Spin = spin };
        b.Step();
        float lift = b.Velocity.Y / MathGame.Dt / (.5f * 1.2f * MathF.PI * .11f * .11f / .43f * speed * speed);
        Assert.InRange(lift, .23f, .29f);
        Assert.InRange(Drag(speed, spin), .25f, .30f);
    }

    // Sidespin and topspin are one rotation: together they cannot lift more than a ball can be lifted.
    [Fact]
    public void SpinAboutTwoAxesAddsUpAsAVector()
    {
        float Force(float side, float top)
        {
            var b = new Ball { H = 5, Velocity = V.UnitX * 20, Spin = side, Top = top };
            b.Step();
            return new V(b.Velocity.Y, b.Lift + MathGame.Gravity * MathGame.Dt).Length();
        }
        Assert.Equal(Force(90, 0), Force(63.64f, 63.64f), .002f);
        Assert.Equal(Force(150, 0), Force(150, 150), .003f);
    }

    // FIFA's turf test: a ball that rolls down from one metre comes to rest 4 to 10 m on, and one dropped from 2 m comes back up 0.6 to 1 m.
    [Fact]
    public void TurfPassesTheRollAndTheReboundTest()
    {
        var roll = new Ball { H = MathGame.R, Velocity = V.UnitX * MathF.Sqrt(2 * MathGame.Gravity / (1 + 2f / 3)) };
        for (int i = 0; i < 1200; i++) roll.Step();
        Assert.InRange(roll.P.X, 4, 10);

        var drop = new Ball { H = 2 + MathGame.R };
        float top = 0;
        bool up = false;
        for (int i = 0; i < 200; i++)
        {
            float before = drop.Lift;
            drop.Step();
            if (up && drop.Lift <= 0) break;
            up |= before < 0 && drop.Lift > 0;
            if (up) top = Math.Max(top, drop.H - MathGame.R);
        }
        Assert.InRange(top, .6f, 1);
    }
}
