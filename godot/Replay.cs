using Godot;
using FootballSim;
using System;
using System.Linq;

public partial class KickOff
{
    // Presentation-only samples. Replay never steps or rewinds the authoritative match.
    private sealed class Picture
    {
        public readonly BodyFrame[] Bodies = new BodyFrame[22];
        public Ball Ball;
        public int Tick;
        public float Ripple;
        public Vector3 Impact;
    }

    // Visuals trail the simulation by Lag ticks (42 ms) so wind-ups can be shown before the touch that
    // the simulation has already resolved. Input and simulation are not delayed.
    private const int History = 180, ReplayTicks = 300, Lag = 5;
    private readonly Picture[] tape = Enumerable.Range(0,History).Select(_ => new Picture()).ToArray();
    private int write, replayTicks, goalTick, impactTick;
    private Vector3 impact, springSpeed;
    private float zoom;
    private bool replayed;
    private bool Replaying => replayTicks > 0;
    private int CurrentRig => match.State == Phase.Shootout ? 2 : view;

    private void Capture()
    {
        var frame = tape[write];
        frame.Ball = match.Ball;
        frame.Tick = match.Tick;
        if (match.State == Phase.Goal)
        {
            if (goalTick < 0)
            {
                goalTick = match.Tick;
                impactTick = -1;
                impact = new(match.Ball.P.X,match.Ball.H,-match.Ball.P.Y);
            }
            if (impactTick < 0 && Mathf.Abs(match.Ball.P.X) >= 54.18f)
            {
                impactTick = match.Tick;
                impact = new(match.Ball.P.X, match.Ball.H, -match.Ball.P.Y);
            }
        }
        else goalTick = -1;
        frame.Impact = impact;
        frame.Ripple = impactTick < 0 ? 3 : (match.Tick-impactTick)/120f;
        foreach (var p in match.Players)
        {
            var pad = p.Team == 0 ? home : away;
            float prep = match.Selected[p.Team] == p.Id && (p.Team == 0 || local) ? pad.Windup : 0;
            bool scorer = match.State == Phase.Goal && p.Team == (match.Direction(0) == Mathf.Sign(match.Ball.P.X) ? 0 : 1);
            float cheer = scorer && goalTick >= 0 ? (match.Tick - goalTick) / 120f : -1;
            frame.Bodies[p.Id] = players[p.Id].Capture(p,match,prep,
                cheer, match.State == Phase.Goal && !scorer);
        }
        // Back-fill the lead-in of each event the simulation just resolved.
        foreach (var p in match.Players)
        {
            var now = frame.Bodies[p.Id];
            if (now.Age != 0 || now.Contact is Touch.None or Touch.Control) continue;
            for (int j = 1; j <= Lag; j++)
            {
                ref var before = ref tape[(write - j + History) % History].Bodies[p.Id];
                if (before.Age > 0 && before.Age < .15f) break;
                before = before with { Contact = now.Contact, Age = -j / 120f, Slide = now.Slide, Dive = now.Dive, Altitude = now.Altitude };
            }
        }
        write = (write + 1) % History;
        // Start before a period boundary even for a last-second goal.
        if (goalTick >= 0 && (match.Tick == goalTick + 36 ||
            (match.Tick < goalTick + 36 && match.Remaining == 0)))
        {
            replayTicks = ReplayTicks;
            replayed = true;
            home.Clear();
            away.Clear();
            springSpeed = Vector3.Zero;
        }
    }

    private void DrawGame(float dt)
    {
        int index = Replaying ? (write + (ReplayTicks-replayTicks)*History/ReplayTicks) % History : (write + History-1-Lag)%History;
        var frame = tape[index];
        bool live = screen == Screen.Live && !Replaying;
        for (int i=0;i<22;i++)
        {
            var body = frame.Bodies[i];
            int team = i / 11;
            int mark = !live || !(local || team == 0) ? 0 : match.Selected[team] == i ? 1 : match.NextSwitch(team) == i ? 2 : 0;
            players[i].Render(body, screen == Screen.Setup ? (float)Time.GetTicksMsec()/1000 : frame.Tick/120f, mark);
            shadows[i] = body.Position;
        }
        var b = frame.Ball;
        ball.Position = new Vector3(b.P.X,b.H,-b.P.Y);
        shadows[22] = ball.Position;
        grass.SetShaderParameter("contacts",shadows);
        net.SetShaderParameter("impact",frame.Impact);
        net.SetShaderParameter("age",frame.Ripple);
        var velocity = new Vector3(b.Velocity.X,0,-b.Velocity.Y);
        var spin = Vector3.Up.Cross(velocity)/MathGame.R + Vector3.Up*b.Spin;
        if (spin.LengthSquared() > .001f && dt > 0)
            ball.Rotate(spin.Normalized(),spin.Length()*dt*(Replaying ? .5f : 1f));
        int id = match.Carrier;
        int target = live && id >= 0 && (id < 11 || local) && id == match.Selected[id/11]
            ? match.PreviewTarget(id,id < 11 ? home.Aim : away.Aim) : -1;
        targetRing.Visible = target >= 0;
        if (target >= 0) targetRing.Position = shadows[target] + Vector3.Up*.05f;
        if (screen == Screen.Setup)
        {
            camera.Position = new Vector3(-1,3.2f,12);
            camera.Fov = 49;
            camera.LookAt(new Vector3(0,3.2f,0));
            return;
        }
        CameraFollow(dt,velocity);
    }

    private void CameraFollow(float dt, Vector3 velocity)
    {
        int rig = CurrentRig;
        Vector3 target = ball.Position * new Vector3(1,.38f,1) + velocity.LimitLength(18)*.17f;
        if (rig == 3 && !Replaying)
        {
            // Pro view favours the controlled player over the ball.
            int id = match.Selected[0];
            target = target.Lerp(players[id].Position, .55f);
        }
        // Look ahead of the team in possession so the attack has room in frame.
        if (!Replaying && match.State == Phase.Play)
            target.X += match.Direction(match.Last/11)*3.5f;
        if (rig == 1) target.X *= .75f;
        target.X = Mathf.Clamp(target.X,-52.5f,52.5f);
        if (focus.DistanceSquaredTo(target) > 20*20 || dt == 0)
        {
            focus = target;
            springSpeed = Vector3.Zero;
        }
        // Analytic critically damped spring with no dependence on render frequency.
        const float rate = 6;
        var error = focus - target;
        var impulse = springSpeed + error*rate;
        float decay = Mathf.Exp(-rate*dt);
        focus = target + (error + impulse*dt)*decay;
        springSpeed = (springSpeed - impulse*rate*dt)*decay;
        zoom = Mathf.Lerp(zoom,Mathf.Clamp((Mathf.Abs(focus.X)-31)/16,0,1),1-Mathf.Exp(-3*dt));
        float fov = Replaying ? 39 : rig == 3 ? 54 : rig == 2 ? 44 : rig == 1 ? 46 : 36 - 3*zoom;
        Vector3 offset = Replaying ? new Vector3(-Mathf.Sign(impact.X == 0 ? focus.X : impact.X)*13,7,14)
            : rig switch
            {
                0 => new Vector3(-focus.X*.16f,17,23 + focus.Z*.4f),
                1 => new Vector3(-focus.X*.06f,30,31 + focus.Z*.3f),
                2 => new Vector3(-focus.X*.1f,26,34 + focus.Z*.35f),
                _ => new Vector3(-match.Direction(0)*11,4.8f,0)
            };
        // Keep the lens above the touchline furniture and off the far bench.
        var wanted = focus + offset;
        if (rig != 3 || Replaying) wanted.Z = Mathf.Clamp(wanted.Z, -38, 38);
        wanted.Y = Mathf.Max(wanted.Y, 3);
        // Frame-rate independent damping of the lens itself removes residual jitter.
        float k = 1 - Mathf.Exp(-10*dt);
        camera.Position = dt == 0 ? wanted : camera.Position.Lerp(wanted,k);
        camera.Fov = Mathf.Lerp(camera.Fov,fov,dt == 0 ? 1 : 1-Mathf.Exp(-4*dt));
        camera.LookAt(focus);
        KeepBallInFrame();
    }

    // The ball stays inside a safe screen rectangle even while the spring is still catching up.
    private void KeepBallInFrame()
    {
        var size = GetViewport().GetVisibleRect().Size;
        if (size.X < 1 || camera.IsPositionBehind(ball.Position)) return;
        var screen = camera.UnprojectPosition(ball.Position)/size;
        float excessX = screen.X < .2f ? screen.X - .2f : screen.X > .8f ? screen.X - .8f : 0;
        float excessY = screen.Y < .18f ? screen.Y - .18f : screen.Y > .72f ? screen.Y - .72f : 0;
        if (excessX == 0 && excessY == 0) return;
        var basis = camera.GlobalTransform.Basis;
        var forward = new Vector3(-basis.Z.X,0,-basis.Z.Z).Normalized();
        float scale = camera.Position.DistanceTo(focus)*.9f;
        focus += (basis.X*excessX*scale*1.1f - forward*excessY*scale*.8f)*.6f;
        camera.LookAt(focus);
    }
}
