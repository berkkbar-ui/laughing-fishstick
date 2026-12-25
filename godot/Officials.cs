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
    private Incident call;
    private int callTick = -10000;

    public void Reset()
    {
        place[0] = new(-6, -8);
        place[1] = new(18, MathGame.Side + 1.2f);
        place[2] = new(-18, -MathGame.Side - 1.2f);
        callTick = -10000;
        for (int i = 0; i < Count; i++)
        {
            pace[i] = default;
            heading[i] = i == 1 ? Mathf.Pi : 0;
            stride[i] = 0;
        }
    }

    public void CopyTo(Officials other)
    {
        place.CopyTo(other.place, 0);
        pace.CopyTo(other.pace, 0);
        heading.CopyTo(other.heading, 0);
        stride.CopyTo(other.stride, 0);
        (other.call, other.callTick) = (call, callTick);
    }

    public void Hear(Incident e)
    {
        if (e.Kind is not (Moment.Foul or Moment.Yellow or Moment.Red or Moment.Penalty or Moment.Offside or Moment.Goal)) return;
        if (e.Kind == Moment.Penalty && e.Tick == callTick) return;
        (call, callTick) = (e, e.Tick);
    }

    public void Step(Match m, Span<BodyFrame> into)
    {
        int since = m.Tick - callTick;
        V ball = m.Ball.P;
        bool card = call.Kind is Moment.Yellow or Moment.Red && m.State == Phase.Stopped;
        for (int i = 0; i < Count; i++)
        {
            V target = i == 0 ? Referee(m, ball, card) : new V(Offside(m, i == 1 ? 1 : -1), place[i].Y);
            Walk(i, target, i == 0 ? 6.6f : 7.2f, card && i == 0 ? m.Players[call.Player].P : ball);
            var gesture = i == 0
                ? card && since is > 110 and < 380 && V.Distance(place[0], target) < 1.5f ? call.Kind == Moment.Red ? Gesture.RedCard : Gesture.YellowCard
                    : since is > 6 and < 150 && call.Kind is Moment.Foul or Moment.Penalty ? Gesture.Point : Gesture.None
                : call.Kind == Moment.Offside && since < 240 && Math.Sign(m.Players[call.Player].P.X) == (i == 1 ? 1 : -1) ? Gesture.Flag : Gesture.None;
            float speed = pace[i].Length(), course = speed > .1f ? Mathf.Atan2(-pace[i].X, pace[i].Y) : heading[i];
            V to = ball - place[i];
            float gaze = Mathf.Clamp(Mathf.AngleDifference(heading[i], Mathf.Atan2(-to.X, to.Y)), -1.1f, 1.1f);
            into[i] = BodyFrame.Standing(new(place[i].X, 0, -place[i].Y), heading[i]) with
            { Speed = speed, Course = course, Stride = stride[i], Gaze = gaze, Gesture = gesture };
        }
    }

    // Behind play and to its left, out of the passing lanes. To book a player he goes up to him.
    private V Referee(Match m, V ball, bool card)
    {
        if (card)
        {
            V away = MathGame.Unit(place[0] - m.Players[call.Player].P);
            return m.Players[call.Player].P + away * 1.5f;
        }
        int dir = m.Direction(m.Last / 11);
        V spot = m.State is Phase.Penalty or Phase.Shootout ? ball + new V(3 * dir, -9)
            : new V(ball.X * .88f - dir * 8, ball.Y * .62f + (ball.Y > 0 ? -7 : 7));
        V gap = spot - ball;
        return gap.LengthSquared() < 49 ? ball + MathGame.Unit(gap) * 7 : spot;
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

    private void Walk(int i, V target, float top, V watch)
    {
        V gap = target - place[i];
        float far = gap.Length();
        V want = far < .5f ? default : gap / far * Mathf.Min(top, far * .8f);
        pace[i] += MathGame.Limit(want - pace[i], 5.5f * MathGame.Dt);
        place[i] += pace[i] * MathGame.Dt;
        float speed = pace[i].Length();
        // He runs forwards when he has ground to cover, and otherwise faces the ball.
        V look = speed > 3.2f ? pace[i] : watch - place[i];
        if (look.LengthSquared() > .01f)
            heading[i] += Mathf.Clamp(Mathf.AngleDifference(heading[i], Mathf.Atan2(-look.X, look.Y)), -.045f, .045f);
        stride[i] = speed < .2f ? stride[i] : Mathf.PosMod(stride[i] + MathGame.Dt * Mathf.Pi * speed / MathGame.StepLength(speed), Mathf.Tau);
    }
}
