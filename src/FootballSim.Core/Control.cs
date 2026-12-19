using System;
using V = System.Numerics.Vector2;
using static System.MathF;
using static FootballSim.MathGame;

namespace FootballSim
{
    // One pending edge per controller, consumed on a valid contact or switch.
    public struct ActionBuffer
    {
        public const int Lifetime = 18;
        public Act Pending { get; private set; }
        public int Remaining { get; private set; }
        public void Queue(Act action)
        {
            Pending = action;
            Remaining = Lifetime;
        }

        public Act Read(bool available)
        {
            if (Remaining == 0) return Act.None;
            var action = Pending;
            if (--Remaining == 0 || (available && action == Act.Switch)) Clear();
            return available ? action : Act.None;
        }

        public void Clear() => this = default;
    }

    public sealed partial class Match
    {
        // Last records touch attribution, Carrier only tracks controlled ground touches.
        public int Carrier { get; private set; } = -1;

        private void Carry()
        {
            var p = Players[Carrier];
            var order = orders[Carrier];
            V side = new V(-p.Face.Y, p.Face.X);
            float speed = p.Velocity.Length();
            float step = Sin(p.Stride);
            float tap = Abs(step);
            float reach = .49f + Min(1, speed / 5) * (.05f + .076f * tap);
            if (order.Sprint) reach += .115f * tap;
            p.Shield = 0;
            foreach (var opponent in Players)
            {
                if (opponent.Team == p.Team) continue;
                var gap = opponent.P - p.P;
                if (gap.LengthSquared() < 3.24f && V.Dot(gap, p.Face) < -.22f)
                    p.Shield = Max(p.Shield, 1 - gap.Length() / 1.8f);
            }
            reach = Min(.735f, reach + p.Shield * .12f);
            V target = p.P + reach * p.Face + side * (.095f * step);
            // Bound the correction on receipt. A challenge or a kick releases this constraint.
            V previous = Ball.P;
            V predicted = previous + p.Velocity * Dt;
            Ball.P = predicted + Limit((target - predicted) * .55f, .105f);
            Ball.Velocity = (Ball.P - previous) / Dt;
            Ball.Spin *= .88f;
            Ball.H = R;
            Ball.Lift = 0;
        }

        public int PreviewTarget(int id, V aim)
        {
            if (id < 0 || id >= Players.Length || (id != Carrier && id != Last)) return -1;
            uint state = seed;
            int target = Choose(Players[id], aim, true);
            seed = state;
            return target;
        }
    }
}
