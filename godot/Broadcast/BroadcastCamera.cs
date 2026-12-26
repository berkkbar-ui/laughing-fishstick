using Godot;

// The camera that follows play: from the stand above the halfway line, or from behind the goal of whoever plays.
internal sealed class BroadcastCamera(Camera3D camera)
{
    public static readonly string[] Names = ["Match", "Television", "Close", "High", "Behind goal"];
    // For each: its height and distance from the middle of the pitch, metres of picture height at the focus, normally and while the ball travels far
    // or high, and how much of the way along the pitch it travels with the play.
    private static readonly (float Height, float Back, float Frame, float Wide, float Travel)[] Views =
        // Match is made for playing: it travels with the ball, so that up on the stick is up in the picture everywhere on the pitch, and looks down a little more
        // steeply, so that the room between the men can be seen. Television stands as UEFA asks for its main camera (Regulations of the Champions League 2025/26, E.2.1): exactly on the halfway line, 12 to 15 degrees above
        // the centre spot. It only turns. Here that is on a gantry before the front of the upper tier.
        [(19, 56, 18.5f, 24, .94f), (14.6f, 56, 18.5f, 24.5f, 0), (12.5f, 50, 13, 17.5f, .92f), (33, 56, 28, 33, .6f), (13.5f, 25, 15, 19, 1)];
    // Which of them, and from 0 to 10 how high it stands and how near it shows the play.
    public int View, Height = 5, Zoom = 5;
    // The direction in which the camera behind the goal looks along the pitch.
    public int Way = 1;
    // Whether it looks along the pitch, so that the stick has to turn with it.
    public bool Along => View == 4;
    private Vector3 focus, speed;
    private float zoom;
    private bool jump;

    // What it looks at before the spring, the pace of the play and the side it leans to, each smoothed for itself.
    private Vector3 wish, pace;
    private float lean;

    // The next drawn frame jumps to the play instead of travelling there.
    public void Reset() => jump = true;

    // man: who has the ball or is meant to get it. carried: whether he has it: then the camera follows him and not every touch of the ball, and otherwise it
    // looks from the ball towards him. own: the player of whoever sits here, who stays in the picture when he is not far from it. lead: metres to look
    // ahead in the attacking direction.
    public void Follow(float dt, Vector3 ball, Vector3 velocity, float lead, Vector3 man, Vector3 stride, bool carried, Vector3 own)
    {
        float share = carried ? .85f : .3f;
        jump |= dt == 0;
        pace = jump ? velocity : pace.Lerp((carried ? stride : velocity).LimitLength(22), 1 - Mathf.Exp(-4.5f * dt));
        lean = jump ? lead : Mathf.Lerp(lean, lead, 1 - Mathf.Exp(-.9f * dt));
        Vector3 target = ball.Lerp(man with { Y = ball.Y }, share) * new Vector3(1, .3f, 1) + pace * .42f;
        float beyond = own.X - target.X, reach = Views[View].Frame * .72f;
        if (Mathf.Abs(beyond) > reach) target.X += Mathf.Clamp(beyond - Mathf.Sign(beyond) * reach, -5, 5);
        wish = jump ? target : wish.Lerp(target, 1 - Mathf.Exp(-9 * dt));
        target = wish;
        target.X = Mathf.Clamp(target.X + lean, -45, 45);
        // Not so near that the people before the camera get into the picture.
        target.Z = Mathf.Clamp(target.Z, -27, 22);
        jump |= focus.DistanceSquaredTo(target) > 40 * 40;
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
        zoom = jump ? wide : Mathf.Lerp(zoom, wide, 1 - Mathf.Exp(-1.2f * dt));
        jump = false;
        var view = Views[View];
        float height = view.Height * (1 + (Height - 5) * .05f), near = 1 - (Zoom - 5) * .055f;
        // Behind the goal it stops in front of the stand.
        camera.Position = Along ? new(Mathf.Clamp(focus.X - Way * view.Back, -63, 63), height, focus.Z * .7f) : new(focus.X * view.Travel, height, view.Back);
        float distance = camera.Position.DistanceTo(focus);
        camera.Fov = Mathf.Min(70, Mathf.RadToDeg(2 * Mathf.Atan(Mathf.Lerp(view.Frame, view.Wide, zoom) * near * .5f / distance)));
        camera.LookAt(focus);
        KeepInFrame(ball);
    }

    // The ball stays inside a safe part of the picture, also while the spring is catching up or the ball is high in the air: the camera turns by
    // exactly as much as is missing.
    private void KeepInFrame(Vector3 ball)
    {
        var size = camera.GetViewport().GetVisibleRect().Size;
        var at = camera.ToLocal(ball);
        if (size.Y < 1 || at.Z > -1) return;
        float tall = Mathf.Tan(Mathf.DegToRad(camera.Fov * .5f)), wide = tall * size.X / size.Y;
        float right = at.X / -at.Z, up = at.Y / -at.Z;
        camera.GlobalRotate(Vector3.Up, Mathf.Atan(Mathf.Clamp(right, -.68f * wide, .68f * wide)) - Mathf.Atan(right));
        camera.RotateObjectLocal(Vector3.Right, Mathf.Atan(up) - Mathf.Atan(Mathf.Clamp(up, -.56f * tall, .68f * tall)));
    }
}
