using Godot;
using FootballSim;
using System;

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
    private const int History = Match.ReplaySamples, ReplayTicks = Match.ReplayLength, Lag = 5;
    private readonly Picture[] tape = CreateTape();
    private static Picture[] CreateTape()
    {
        var frames = new Picture[History];
        for (int i = 0; i < History; i++) frames[i] = new Picture();
        return frames;
    }
    private int write, replayTicks, goalTick, impactTick;
    private Vector3 impact, springSpeed;
    private float zoom;
    private bool replayed;
    private bool Replaying => replayTicks > 0;

    private ContactEvent? latest;
    private void Observe(Match m){
        latest=null;
        m.Contacted+=e=>latest=e;
    }

    private void Capture()
    {
        var frame = tape[write];
        frame.Ball = match.Ball;
        frame.Tick = match.Tick;
        var hit=latest;
        latest=null;
        if(hit is ContactEvent e && e.Tick==match.Tick){
            frame.Ball.P=e.Ball;
            frame.Ball.H=e.BallHeight;
        }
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
        for (int i = 0; i < 22; i++)
        {
            var p = match.Players[i];
            var pad = p.Team == 0 ? home : away;
            float prep = match.Selected[p.Team] == p.Id && (p.Team == 0 || local) ? pad.Windup : 0;
            bool scorer = match.State == Phase.Goal && p.Team == (match.Direction(0) == Mathf.Sign(match.Ball.P.X) ? 0 : 1);
            float cheer = scorer && goalTick >= 0 ? (match.Tick - goalTick) / 120f : -1;
            frame.Bodies[p.Id] = players[p.Id].Capture(p,match,prep,
                cheer, match.State == Phase.Goal && !scorer,hit?.Player==p.Id?hit:null);
        }
        // Back-fill the lead-in of each event the simulation just resolved.
        for (int i = 0; i < 22; i++)
        {
            var p = match.Players[i];
            var now = frame.Bodies[p.Id];
            if(now.Tap==0 || p.SaveTick==match.Tick || hit?.Player==p.Id){
                for(int j=1;j<=Lag;j++){
                    ref var earlier=ref tape[(write-j+History)%History].Bodies[p.Id];
                    if(now.Tap==0)earlier=earlier with{Tap=-j/120f,Dribble=now.Dribble,TouchFoot=now.TouchFoot,TouchKind=now.TouchKind};
                    if(p.SaveTick==match.Tick)earlier=earlier with{Target=now.Target,Grip=1-j/(float)(Lag+1),Hands=now.Hands};
                    else if(hit?.Player==p.Id && earlier.Age<0)
                        earlier=earlier with{Target=earlier.Target.Lerp(now.Target,1-j/(float)(Lag+1))};
                }
            }
            if(now.Contact is Touch.Instep or Touch.Laces)continue;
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
            replayTicks = Math.Min(ReplayTicks, (int)(match.Tick/Match.ReplayRate));
            replayed = true;
            home.Clear();
            away.Clear();
            springSpeed = Vector3.Zero;
        }
    }

    private static BodyFrame Blend(BodyFrame a, BodyFrame b, float t)
    {
        if (t <= 0 || a.Position.DistanceSquaredTo(b.Position) > 9) return a;
        float d = b.Stride - a.Stride;
        if (d < -Mathf.Pi) d += Mathf.Tau;
        if (d > Mathf.Pi) d -= Mathf.Tau;
        return a with
        {
            Position = a.Position.Lerp(b.Position, t), Heading = Mathf.LerpAngle(a.Heading, b.Heading, t),
            Speed = Mathf.Lerp(a.Speed, b.Speed, t), Stride = Mathf.PosMod(a.Stride + d * t, Mathf.Tau),
            Lean = Mathf.Lerp(a.Lean, b.Lean, t), Pitch = Mathf.Lerp(a.Pitch, b.Pitch, t),
            Gaze = Mathf.Lerp(a.Gaze, b.Gaze, t), Age = a.Age + t / 120f, Tap=a.Tap+t/120f, Grip=Mathf.Lerp(a.Grip,b.Grip,t)
        };
    }

    private void DrawGame(float dt)
    {
        // Sub-tick interpolation between two recorded sim frames keeps motion smooth at any refresh rate.
        float alpha = dt > 0 ? (float)Engine.GetPhysicsInterpolationFraction() : 0;
        float cursor = Replaying ? (ReplayTicks-replayTicks)*History/(float)ReplayTicks : 0;
        int index = Replaying ? (write + (int)cursor) % History : (write + History-1-Lag)%History;
        if (Replaying) alpha = Mathf.Clamp(cursor - Mathf.Floor(cursor) + alpha*History/ReplayTicks, 0, 1);
        var frame = tape[index];
        var nextFrame = Replaying && (int)cursor==History-1 ? frame : tape[(index+1)%History];
        bool live=screen==Screen.Live && !Replaying;
        int nextHome=live?match.NextSwitch(0):-1,nextAway=live&&local?match.NextSwitch(1):-1;

        for (int i=0;i<22;i++)
        {
            var body = Blend(frame.Bodies[i], nextFrame.Bodies[i], alpha);
            int team = i / 11;
            int mark = !live || !(local || team == 0) ? 0 : match.Selected[team] == i ? 1 : (team==0?nextHome:nextAway) == i ? 2 : 0;
            players[i].Render(body, screen == Screen.Setup ? (float)Time.GetTicksMsec()/1000 : frame.Tick/120f + alpha/120f, survey && frames>313 ? 0 : mark);
            shadows[i] = body.Position;
        }
        var b = frame.Ball;
        var b2 = nextFrame.Ball;
        var ballAt = new Vector3(b.P.X,b.H,-b.P.Y);
        var ballNext = new Vector3(b2.P.X,b2.H,-b2.P.Y);
        ball.Position = ballAt.DistanceSquaredTo(ballNext) < 25 ? ballAt.Lerp(ballNext,alpha) : ballAt;
        shadows[22] = ball.Position;
        grass.SetShaderParameter("contacts",shadows);
        net.SetShaderParameter("impact",frame.Impact);
        net.SetShaderParameter("age",frame.Ripple);
        var velocity = new Vector3(b.Velocity.X,0,-b.Velocity.Y);
        var spin = Vector3.Up.Cross(velocity)/MathGame.R + Vector3.Up*b.Spin;
        if (spin.LengthSquared() > .001f && dt > 0)
            ball.Rotate(spin.Normalized(),spin.Length()*dt*(Replaying ? Match.ReplayRate : 1f));
        int id = match.Carrier;
        var pad=id<11?home:away;
        int target = live && id >= 0 && (id < 11 || local) && id == match.Selected[id/11]
            ? match.PreviewTarget(id,pad.Aim,pad.Power,pad.Assist) : -1;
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
        // One broadcast camera: elevated, close enough to read footballers, leading the play.
        Vector3 target = ball.Position * new Vector3(1,.3f,1) + velocity.LimitLength(23)*.34f;
        if (!Replaying && match.State == Phase.Play)
            target.X += match.Direction(match.Last/11)*1.8f;
        target.X = Mathf.Clamp(target.X,-50f,50f);
        if (focus.DistanceSquaredTo(target) > 20*20 || dt == 0)
        {
            focus = target;
            springSpeed = Vector3.Zero;
        }
        // Analytic critically damped spring with no dependence on render frequency.
        const float rate = 5.5f;
        var error = focus - target;
        var impulse = springSpeed + error*rate;
        float decay = Mathf.Exp(-rate*dt);
        focus = target + (error + impulse*dt)*decay;
        springSpeed = (springSpeed - impulse*rate*dt)*decay;
        // Slightly wider when the ball is in the air or travelling fast so the pass stays framed.
        float wide = Mathf.Clamp(velocity.Length()/26f,0,1)*.7f + Mathf.Clamp(ball.Position.Y/6f,0,1)*.3f;
        zoom = Mathf.Lerp(zoom,wide,1-Mathf.Exp(-2.5f*dt));
        float fov = Replaying ? 36 : 36 + 5*zoom;
        Vector3 offset = Replaying ? new Vector3(-Mathf.Sign(impact.X == 0 ? focus.X : impact.X)*12,6,13)
            : new Vector3(-focus.X*.12f,12.6f + 5.4f*zoom,18.6f + focus.Z*.13f + 6*zoom);
        var wanted = focus + offset;
        wanted.Z = Mathf.Clamp(wanted.Z,-44,48);
        wanted.Y = Mathf.Max(wanted.Y,3);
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
