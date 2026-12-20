using System;
using V = System.Numerics.Vector2;
using static System.MathF;
using static FootballSim.MathGame;

namespace FootballSim
{
    public enum Act
    {
        None,
        Pass,
        Through,
        Loft,
        Cross,
        Shoot,
        Tackle,
        Switch
    }

    public enum Touch
    {
        None,
        Control,
        Instep,
        Laces,
        Header,
        Chest,
        Tackle,
        Block,
        Save
    }

    public enum Phase
    {
        KickOff,
        Play,
        Throw,
        Corner,
        GoalKick,
        FreeKick,
        Goal,
        Interval,
        Shootout,
        Penalty,
        Finished
    }

    public enum Shape
    {
        FourThreeThree,
        FourFourTwo,
        ThreeFiveTwo
    }

    public struct Command
    {
        public V Move;
        public Act Action;
        public bool Sprint, Jockey;
        public float Power;
    }

    public static class MathGame
    {
        public const float Dt = 1f / 120, R = .11f, End = 52.5f, Side = 34, Post = 3.66f, Bar = 2.44f;
        public static V Unit(V v) => v.LengthSquared() < .00001f ? default : V.Normalize(v);
        public static V Limit(V v, float m) => v.LengthSquared() > m * m ? Unit(v) * m : v;
        public static V Rotate(V v, float a) => new V(v.X * Cos(a) - v.Y * Sin(a), v.Y * Cos(a) + v.X * Sin(a));
        // Closed form for dv/dt = -a - k v². Clamp at rest.
        const float A = 1.28f, K = .0105f;
        public static float Launch(float d, float residual) => Sqrt((residual * residual + A / K) * Exp(2 * K * d) - A / K);
        public static float Roll(float s, float t)
        {
            float u = Atan(s * Sqrt(K / A));
            return Log(Cos(Max(0, u - t * Sqrt(A * K))) / Cos(u)) / K;
        }
    }

    public struct Ball
    {
        public V P, Velocity;
        public float H, Lift, Spin;
        public void Step()
        {
            float s = Velocity.Length();
            if (H <= R && Lift <= 0)
            {
                float next = Max(0, s - (1.28f + .0105f * s * s) * Dt);
                P += Velocity * (Dt * .5f * (1 + next / Max(.00001f, s)));
                Velocity *= next / Max(.00001f, s);
                Spin *= .98f;
            }
            else
            {
                float drag = .0105f * Sqrt(s * s + Lift * Lift);
                Velocity += Dt * (new V(-Velocity.Y, Velocity.X) * (.007f * Spin) - drag * Velocity);
                Lift -= Dt * (9.81f + drag * Lift);
                H += Lift * Dt;
                P += Velocity * Dt;
                Spin *= .998f;
                if (H <= R)
                {
                    H = R;
                    Lift = Lift < -.8f ? -Lift * .5f : 0;
                    Velocity *= .86f;
                }
            }

            float x = Abs(P.X) - End, y = Abs(P.Y) - Post, z = H - Bar;
            bool bar = Abs(z) < .17f && y < 0;
            float d = x * x + (bar ? z * z : y * y);
            if (d < .17f * .17f && H < Bar + .17f)
            {
                var normal = new V(Sign(P.X) * x, bar ? 0 : Sign(P.Y) * y);
                float approach = V.Dot(normal, Velocity) + (bar ? z * Lift : 0);
                if (approach < 0)
                {
                    float impulse = 1.7f * approach / Max(.00001f, d);
                    Velocity -= normal * impulse;
                    if (bar)
                        Lift -= z * impulse;
                }
            }
        }
    }

    public sealed class Player
    {
        public Player Copy() => (Player)MemberwiseClone();
        public int Id, Cooldown, LastAction, Decision;
        // Tick of the latest tackle attempt, whether or not it reached the ball (read by presentation).
        public int TackleTick = -1000, DiveTick = -1000;
        // Ticks left in a slide tackle or keeper dive (steering locked while > 0).
        public int Slide, Down, Bookings, FallTick=-999;
        public bool SentOff=>Bookings>=2;
        public int Team => Id / 11;
        public bool Keeper => Id % 11 == 0;

        public V P, Velocity, Face, Lean, Target;
        public float Pace, Skill, Balance = 1;
        public Touch Contact;
        public bool Rushing;
        public float Stride, Shield, Stamina = 1;
        public void Move(Command input, V ball, bool carrying = false)
        {
            // Fatigue trims sprint speed and acceleration gradually; a spent player is slower, never unusable.
            float fit = .88f + .12f * Stamina;
            V desired = Limit(input.Move, 1) * (input.Jockey ? 3.8f : input.Sprint ? Pace * fit : 5.6f);
            // Getting up after a slide or dive: slow, heavy first steps.
            if (Down > 0) { Down--; desired *= .3f; }
            V turn = input.Jockey ? ball - P : desired;
            float angle = turn.LengthSquared() < .01f ? 0 : Atan2(Face.X * turn.Y - Face.Y * turn.X, V.Dot(Face, turn));
            bool pivot = carrying && !input.Sprint;
            float rate = Dt * (pivot ? 18f : 12 - .85f * Velocity.Length());
            Face = Unit(Rotate(Face, Math.Clamp(angle, -rate, rate)));
            V acc = Limit((desired - Velocity) * 9, (V.Dot(Velocity, desired - Velocity) < 0 ? (pivot ? 22 : 15) : 10) * Balance * (.9f + .1f * Stamina));
            Lean += (acc * .016f - Lean) * Dt * 10;
            Balance += Dt * 4 * (1 - .22f * Abs(Sin(angle)) * Velocity.Length() / 8 - Balance);
            Velocity += acc * Dt;
            float speed = Velocity.Length();
            Stride = (Stride + Dt * Min(18, speed * 2.6f)) % (2 * PI);
            Stamina = Math.Clamp(Stamina + Dt * (speed > 6 ? -.022f : speed < 3 ? .014f : .002f), 0, 1);
            if (!carrying) Shield = 0;
            P += Velocity * Dt;
            P.X = Math.Clamp(P.X, -End, End);
            P.Y = Math.Clamp(P.Y, -Side, Side);
            Cooldown--;
        }
    }
}
