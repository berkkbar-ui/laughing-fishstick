using Godot;

// The main television camera: high in the stand on a long lens, travelling with the play. Replays use a low camera by the goal.
internal sealed class BroadcastCamera(Camera3D camera)
{
    // Metres of pitch shown from top to bottom of the picture at the focus.
    private const float Height = 21, Frame = 21.5f, WideFrame = 27;
    private Vector3 focus, speed;
    private float zoom, orbit;

    // The next drawn frame jumps to the play instead of travelling there.
    public void Reset() => focus = Vector3.Up * 99;
    // Stop the camera's drift, as at the start of a replay.
    public void Cut() => speed = Vector3.Zero;

    // Behind the menus: a slow move across the ground.
    public void Setup(float time)
    {
        orbit = time * .02f;
        camera.Position = new Vector3(-38 + 6 * Mathf.Sin(orbit), 9, 26);
        camera.Fov = 48;
        camera.LookAt(new Vector3(14 + 5 * Mathf.Sin(orbit), 7.5f, -14));
    }

    // lead: metres to look ahead in the attacking direction. impact: where the goal being replayed hit the net.
    public void Follow(float dt, Vector3 ball, Vector3 velocity, float lead, Vector3? impact)
    {
        Vector3 target = ball * new Vector3(1, .3f, 1) + velocity.LimitLength(22) * .32f;
        target.X = Mathf.Clamp(target.X + lead, -46, 46);
        target.Z = Mathf.Clamp(target.Z, -30, 30);
        bool jump = focus.DistanceSquaredTo(target) > 24 * 24 || dt == 0;
        if (jump)
        {
            focus = target;
            speed = Vector3.Zero;
        }
        // Critically damped spring, solved exactly so that it does not depend on the frame rate.
        const float rate = 4.2f;
        var error = focus - target;
        var impulse = speed + error * rate;
        float decay = Mathf.Exp(-rate * dt);
        focus = target + (error + impulse * dt) * decay;
        speed = (speed - impulse * rate * dt) * decay;
        // Wider while the ball is high or travels fast, so that a long pass stays in the picture.
        float wide = Mathf.Clamp(Mathf.Clamp((velocity.Length() - 9) / 16, 0, 1) * .7f + Mathf.Clamp(ball.Y / 6, 0, 1) * .5f, 0, 1);
        zoom = jump ? wide : Mathf.Lerp(zoom, wide, 1 - Mathf.Exp(-1.8f * dt));
        if (impact is Vector3 net)
        {
            camera.Position = new Vector3(net.X - Mathf.Sign(net.X) * 11, 2.6f, Mathf.Abs(net.Z) < .1f ? 13 : 13 * Mathf.Sign(net.Z));
            camera.Fov = 34;
            camera.LookAt(new Vector3(focus.X, Mathf.Max(ball.Y * .5f, .9f), focus.Z));
            return;
        }
        camera.Position = new Vector3(focus.X * .86f, Height, 46 + focus.Z * .4f);
        float distance = camera.Position.DistanceTo(focus);
        camera.Fov = Mathf.RadToDeg(2 * Mathf.Atan(Mathf.Lerp(Frame, WideFrame, zoom) * .5f / distance));
        camera.LookAt(focus);
        KeepInFrame(ball);
    }

    // The ball stays inside a safe part of the picture even while the spring is still catching up.
    private void KeepInFrame(Vector3 ball)
    {
        var size = camera.GetViewport().GetVisibleRect().Size;
        if (size.X < 1 || camera.IsPositionBehind(ball)) return;
        var at = camera.UnprojectPosition(ball) / size;
        float x = at.X - Mathf.Clamp(at.X, .16f, .84f), y = at.Y - Mathf.Clamp(at.Y, .14f, .80f);
        if (x == 0 && y == 0) return;
        float tall = 2 * camera.Position.DistanceTo(focus) * Mathf.Tan(Mathf.DegToRad(camera.Fov * .5f));
        focus += new Vector3(x * tall * size.X / size.Y, 0, y * tall * 1.6f);
        camera.LookAt(focus);
    }
}
