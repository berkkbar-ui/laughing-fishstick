using Godot;
using FootballSim;
using System;
using V = System.Numerics.Vector2;

// The referee and his two assistants. They follow the match but take no part in it, so they live outside the simulation.
internal sealed class Officials
{
    public const int Count = 3;
    private readonly V[] place = new V[Count], pace = new V[Count];
    private readonly float[] heading = new float[Count], stride = new float[Count];
    // Whether he runs with his face to where he goes, or keeps it on the ball and steps sideways and backwards.
    private readonly bool[] runs = new bool[Count];
    // What was whistled last, and a booking that waits for the ball to go out of play because the referee has played advantage.
    private Incident call, booking;
    private int callTick = -10000, waved = -10000;
    private bool playing;

    public void Reset()
    {
        place[0] = new(-6, -8);
        place[1] = new(18, MathGame.Side + 1.2f);
        place[2] = new(-18, -MathGame.Side - 1.2f);
        callTick = waved = -10000;
        (booking, playing) = (default, false);
        for (int i = 0; i < Count; i++)
        {
            pace[i] = default;
            heading[i] = i == 1 ? Mathf.Pi : 0;
            stride[i] = 0;
            runs[i] = false;
        }
    }

    public void CopyTo(Officials other)
    {
        place.CopyTo(other.place, 0);
        pace.CopyTo(other.pace, 0);
        heading.CopyTo(other.heading, 0);
        stride.CopyTo(other.stride, 0);
        runs.CopyTo(other.runs, 0);
        (other.call, other.callTick, other.booking, other.waved, other.playing) = (call, callTick, booking, waved, playing);
    }

    public void Hear(Incident e)
    {
        if (e.Kind is not (Moment.Foul or Moment.Yellow or Moment.Red or Moment.Penalty or Moment.Offside or Moment.Goal or Moment.Corner)) return;
        if (e.Kind == Moment.Penalty && e.Tick == callTick) return;
        if (e.Kind is Moment.Yellow or Moment.Red) booking = e;
        (call, callTick) = (e, e.Tick);
    }

    public void Step(Match m, Span<BodyFrame> into)
    {
        int since = m.Tick - callTick;
        V ball = m.Ball.P;
        // A man who was booked while play went on sees his card as soon as it stops.
        if (booking.Kind != default && m.State is not (Phase.Play or Phase.Stopped) && m.Tick - booking.Tick > 60 && m.Tick - callTick > 60) (call, callTick, since) = (booking, m.Tick, 0);
        bool card = call.Kind is Moment.Yellow or Moment.Red && m.State is Phase.Stopped or Phase.Throw or Phase.GoalKick or Phase.Corner or Phase.FreeKick && since < 420;
        if (card && since > 370 || m.State == Phase.KickOff) booking = default;
        if (m.Advantage && !playing) waved = m.Tick;
        playing = m.Advantage;
        for (int i = 0; i < Count; i++)
        {
            V target = i == 0 ? Referee(m, ball, card) : new V(Offside(m, i == 1 ? 1 : -1), place[i].Y);
            bool hurry = i > 0 || card || V.Distance(target, place[0]) > 12;
            Walk(i, target, i == 0 ? 7.4f : 7.6f, hurry ? 1.25f : 2.4f, card && i == 0 ? m.Players[call.Player].P : ball);
            var (gesture, to) = i == 0 ? Signal(m, since, card && V.Distance(place[0], target) < 1.5f) : Flag(m, since, i == 1 ? 1 : -1);
            float speed = pace[i].Length(), course = speed > .1f ? Mathf.Atan2(-pace[i].X, pace[i].Y) : heading[i];
            V see = ball - place[i];
            float gaze = Mathf.Clamp(Mathf.AngleDifference(heading[i], Mathf.Atan2(-see.X, see.Y)), -1.1f, 1.1f);
            into[i] = BodyFrame.Standing(new(place[i].X, 0, -place[i].Y), heading[i]) with
            { Speed = speed, Course = course, Stride = stride[i], Gaze = gaze, Gesture = gesture, Target = new(to.X, 1, -to.Y) };
        }
    }

    // What the referee shows, as the Laws of the Game ask him to, and where he points: the way the free kick goes, to the penalty mark, to the centre after a goal, to the corner
    // or the goal area. Both arms sweep forward for advantage.
    private (Gesture, V) Signal(Match m, int since, bool card)
    {
        V me = place[0];
        if (card && since is > 110 and < 360) return (call.Kind == Moment.Red ? Gesture.RedCard : Gesture.YellowCard, default);
        if (m.Tick - waved < 170 && m.State == Phase.Play) return (Gesture.Advantage, default);
        // The arm goes up for offside, whose free kick is indirect.
        if (call.Kind == Moment.Offside && since is > 40 and < 300 && m.State != Phase.Play) return (Gesture.Call, default);
        if (since is > 6 and < 170)
            switch (call.Kind)
            {
                case Moment.Foul or Moment.Yellow or Moment.Red when m.State == Phase.Stopped || m.State == Phase.FreeKick:
                    return (Gesture.Point, me + new V(20 * m.Direction(1 - call.Player / 11), 0));
                case Moment.Penalty: return (Gesture.Point, new V(MathF.Sign(me.X) * (MathGame.End - 11), 0));
                case Moment.Goal: return (Gesture.Point, default);
            }
        if (m.State is Phase.Corner or Phase.GoalKick && m.Break > 110) return (Gesture.Point, m.Ball.P);
        if (m.State == Phase.Throw && m.Break > 60) return (Gesture.Point, me + new V(20 * m.Direction(m.Last / 11), 0));
        return (Gesture.None, default);
    }

    // The assistant on whose side it is raises his flag for offside and for a throw-in.
    private (Gesture, V) Flag(Match m, int since, int half) =>
        call.Kind == Moment.Offside && since < 240 && Math.Sign(m.Players[call.Player].P.X) == half || m.State == Phase.Throw && m.Break > 40 && m.Ball.P.X * half > 0 && m.Ball.P.Y * half > 0
            ? (Gesture.Flag, default) : (Gesture.None, default);

    // He runs the diagonal: behind the play, with the ball between him and the assistant of that half, so that both see it from their side. He keeps out of the way of
    // the ball, the passes and the players. To book somebody he goes up to him.
    private V Referee(Match m, V ball, bool card)
    {
        if (card)
        {
            V away = MathGame.Unit(place[0] - m.Players[call.Player].P);
            return m.Players[call.Player].P + away * 1.5f;
        }
        int dir = m.Direction(m.Last / 11);
        float half = Math.Clamp(ball.X / 14, -1, 1);
        if (m.State is Phase.Penalty or Phase.Shootout) return ball + new V(3 * dir, -9);
        // At a corner he watches the box, at a goal kick he waits where it comes down, and at a free kick at goal he stands beside the wall.
        if (m.State == Phase.Corner || m.Crossing) return new V(Math.Sign(ball.X) * 36, -Math.Sign(ball.Y) * 9);
        if (m.State == Phase.GoalKick) return new V(-dir * 4, -half * 10);
        if (m.Shooting) return ball + new V(dir * 6, ball.Y > 0 ? -9 : 9);
        // He goes ahead of time to where the ball is going.
        V play = ball + MathGame.Limit(m.Ball.Velocity, 18) * .5f;
        V spot = new(Math.Clamp(play.X * .92f - dir * 10, -42, 42), Math.Clamp(play.Y * .8f - half * 9, -26, 26));
        if (m.Receiver >= 0)
        {
            // Not between the ball and the man it is meant for.
            V to = m.Players[m.Receiver].P - ball, line = MathGame.Unit(to), off = spot - ball;
            float along = V.Dot(off, line), across = MathGame.Cross2(line, off);
            if (along > 0 && along < to.Length() + 4 && Math.Abs(across) < 4) spot += MathGame.Left(line) * ((across >= 0 ? 4 : -4) - across);
        }
        V push = default;
        foreach (var p in m.Players)
        {
            float near = V.Distance(p.P, place[0]);
            if (!p.SentOff && near < 3) push += MathGame.Unit(place[0] - p.P) * (3 - near) * 1.6f;
        }
        V gap = spot - ball;
        return (gap.LengthSquared() < 64 ? ball + MathGame.Unit(gap) * 8 : spot) + push;
    }

    // Level with the second-last defender of his half, or with the ball if it is nearer the goal.
    private static float Offside(Match m, int half)
    {
        float first = 0, second = 0;
        int defending = m.Direction(0) == half ? 1 : 0;
        for (int i = defending * 11; i < defending * 11 + 11; i++)
        {
            float x = m.Players[i].P.X * half;
            if (m.Players[i].SentOff || x <= second) continue;
            second = Mathf.Min(x, first);
            first = Mathf.Max(x, first);
        }
        return half * Mathf.Clamp(Mathf.Max(second, m.Ball.P.X * half), 0, MathGame.End);
    }

    // soon: how many seconds he takes over what is left of the way.
    private void Walk(int i, V target, float top, float soon, V watch)
    {
        V gap = target - place[i];
        float far = gap.Length();
        V want = far < .5f ? default : gap / far * Mathf.Min(top, far / soon);
        pace[i] += MathGame.Limit(want - pace[i], 5.5f * MathGame.Dt);
        place[i] += pace[i] * MathGame.Dt;
        float speed = pace[i].Length();
        // Nobody goes sideways faster than a quick walk: he turns into his run when he has ground to cover, and back to the ball when he is nearly there.
        runs[i] = speed > (runs[i] ? 1.5f : 2.1f);
        V look = runs[i] ? pace[i] : watch - place[i];
        if (look.LengthSquared() > .01f)
            heading[i] += Mathf.Clamp(Mathf.AngleDifference(heading[i], Mathf.Atan2(-look.X, look.Y)), -.045f, .045f);
        stride[i] = speed < .2f ? stride[i] : Mathf.PosMod(stride[i] + MathGame.Dt * Mathf.Pi * speed / MathGame.StepLength(speed), Mathf.Tau);
    }
}
