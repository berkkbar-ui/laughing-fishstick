using Godot;

// One broadcast camera: elevated, close enough to read footballers, leading the play. Replays use a lower, closer angle.
internal sealed class BroadcastCamera(Camera3D camera)
{
    private Vector3 focus, speed;
    private float zoom;

    // The next drawn frame jumps to the play instead of travelling there.
    public void Reset() => focus = Vector3.Zero;
    // Stop the camera's drift, as at the start of a replay.
    public void Cut() => speed = Vector3.Zero;

    public void Setup()
    {
        camera.Position = new Vector3(-1, 3.2f, 12);
        camera.Fov = 49;
        camera.LookAt(new Vector3(0, 3.2f, 0));
    }

    // lead: metres to look ahead in the attacking direction. impact: where the goal being replayed hit the net.
    public void Follow(float dt, Vector3 ball, Vector3 velocity, float lead, Vector3? impact)
    {
        Vector3 target = ball * new Vector3(1, .3f, 1) + velocity.LimitLength(23) * .34f;
        target.X = Mathf.Clamp(target.X + lead, -50f, 50f);
        if (focus.DistanceSquaredTo(target) > 20 * 20 || dt == 0)
        {
            focus = target;
            speed = Vector3.Zero;
        }
        // Analytic critically damped spring with no dependence on render frequency.
        const float rate = 5.5f;
        var error = focus - target;
        var impulse = speed + error * rate;
        float decay = Mathf.Exp(-rate * dt);
        focus = target + (error + impulse * dt) * decay;
        speed = (speed - impulse * rate * dt) * decay;
        // Slightly wider when the ball is in the air or travelling fast so the pass stays framed.
        float wide = Mathf.Clamp(velocity.Length() / 26f, 0, 1) * .7f + Mathf.Clamp(ball.Y / 6f, 0, 1) * .3f;
        zoom = Mathf.Lerp(zoom, wide, 1 - Mathf.Exp(-2.5f * dt));
        float fov = impact.HasValue ? 36 : 36 + 5 * zoom;
        Vector3 offset = impact is Vector3 net ? new Vector3(-Mathf.Sign(net.X == 0 ? focus.X : net.X) * 12, 6, 13)
            : new Vector3(-focus.X * .12f, 12.6f + 5.4f * zoom, 18.6f + focus.Z * .13f + 6 * zoom);
        var wanted = focus + offset;
        wanted.Z = Mathf.Clamp(wanted.Z, -44, 48);
        wanted.Y = Mathf.Max(wanted.Y, 3);
        camera.Position = dt == 0 ? wanted : camera.Position.Lerp(wanted, 1 - Mathf.Exp(-10 * dt));
        camera.Fov = Mathf.Lerp(camera.Fov, fov, dt == 0 ? 1 : 1 - Mathf.Exp(-4 * dt));
        camera.LookAt(focus);
        KeepInFrame(ball);
    }

    // The ball stays inside a safe screen rectangle even while the spring is still catching up.
    private void KeepInFrame(Vector3 ball)
    {
        var size = camera.GetViewport().GetVisibleRect().Size;
        if (size.X < 1 || camera.IsPositionBehind(ball)) return;
        var screen = camera.UnprojectPosition(ball) / size;
        float excessX = screen.X < .2f ? screen.X - .2f : screen.X > .8f ? screen.X - .8f : 0;
        float excessY = screen.Y < .18f ? screen.Y - .18f : screen.Y > .72f ? screen.Y - .72f : 0;
        if (excessX == 0 && excessY == 0) return;
        var basis = camera.GlobalTransform.Basis;
        var forward = new Vector3(-basis.Z.X, 0, -basis.Z.Z).Normalized();
        float scale = camera.Position.DistanceTo(focus) * .9f;
        focus += (basis.X * excessX * scale * 1.1f - forward * excessY * scale * .8f) * .6f;
        camera.LookAt(focus);
    }
}
