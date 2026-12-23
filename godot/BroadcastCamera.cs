using Godot;

// The main television camera: in the stand above the halfway line, on a long lens that travels with the play.
internal sealed class BroadcastCamera(Camera3D camera)
{
    // Metres of picture height at the focus, normally and while the ball travels far or high.
    private const float Frame = 18.5f, Wide = 24.5f;
    private Vector3 focus, speed;
    private float zoom;
    private bool jump;

    // The next drawn frame jumps to the play instead of travelling there.
    public void Reset() => jump = true;

    // lead: metres to look ahead in the attacking direction.
    public void Follow(float dt, Vector3 ball, Vector3 velocity, float lead)
    {
        Vector3 target = ball * new Vector3(1, .3f, 1) + velocity.LimitLength(22) * .32f;
        target.X = Mathf.Clamp(target.X + lead, -45, 45);
        target.Z = Mathf.Clamp(target.Z, -27, 27);
        jump |= dt == 0 || focus.DistanceSquaredTo(target) > 40 * 40;
        if (jump)
        {
            focus = target;
            speed = Vector3.Zero;
        }
        // Critically damped spring, solved exactly so that it does not depend on the frame rate.
        const float rate = 4;
        var error = focus - target;
        var impulse = speed + error * rate;
        float decay = Mathf.Exp(-rate * dt);
        focus = target + (error + impulse * dt) * decay;
        speed = (speed - impulse * rate * dt) * decay;
        float wide = Mathf.Clamp(Mathf.Clamp((velocity.Length() - 9) / 16, 0, 1) * .7f + Mathf.Clamp(ball.Y / 6, 0, 1) * .5f, 0, 1);
        zoom = jump ? wide : Mathf.Lerp(zoom, wide, 1 - Mathf.Exp(-1.8f * dt));
        jump = false;
        camera.Position = new(focus.X * .80f, 18.5f, 54.5f + focus.Z * .03f);
        float distance = camera.Position.DistanceTo(focus);
        camera.Fov = Mathf.RadToDeg(2 * Mathf.Atan(Mathf.Lerp(Frame, Wide, zoom) * .5f / distance));
        camera.LookAt(focus);
        KeepInFrame(ball);
    }

    // The ball stays inside a safe part of the picture even while the spring is still catching up.
    private void KeepInFrame(Vector3 ball)
    {
        var size = camera.GetViewport().GetVisibleRect().Size;
        if (size.X < 1 || camera.IsPositionBehind(ball)) return;
        var at = camera.UnprojectPosition(ball) / size;
        float x = at.X - Mathf.Clamp(at.X, .16f, .84f), y = at.Y - Mathf.Clamp(at.Y, .16f, .78f);
        if (x == 0 && y == 0) return;
        float tall = 2 * camera.Position.DistanceTo(focus) * Mathf.Tan(Mathf.DegToRad(camera.Fov * .5f));
        focus += new Vector3(x * tall * size.X / size.Y, 0, y * tall * 1.6f);
        camera.LookAt(focus);
    }
}
