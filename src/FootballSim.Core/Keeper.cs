using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // Goalkeeping: read the shot after a reaction delay, choose to set, step across or dive, and meet the ball with
    // the hands. Every save records where the hands met the ball so the presentation can place them there.
    public sealed partial class Match
    {
        // Reaction ticks from the strike to the keeper's first movement, by difficulty (World Class reacts fastest).
        int ReactionTicks(int team) => Level[team] switch { 0 => 32, 1 => 26, 2 => 21, _ => 17 };
        public const int DiveTicks = 42;

        // Lateral reach of the hands from the keeper's root during a dive, by dive age in ticks.
        public static float DiveReach(int age) => .5f + 1.18f * Math.Clamp(age / 24f, 0, 1) * (2 - Math.Clamp(age / 24f, 0, 1));
        public static float DiveHandHeight(int age, float target) =>
            1.25f + (Math.Clamp(target, .15f, 2.35f) - 1.25f) * Math.Clamp(age / 18f, 0, 1);

        void KeeperReact(Player k)
        {
            if (shooter < 0 || Players[shooter].Team == k.Team || Last != shooter || k.DiveFor == shotTick) return;
            if (Tick - shotTick < ReactionTicks(k.Team)) return;
            int g = -Direction(k.Team);
            // Find where the ball crosses the keeper's plane.
            var b = Ball;
            int t = 0;
            while (t < 150 && (b.P.X - k.P.X) * g < 0) { b.Step(); t++; }
            if (t >= 150) { k.DiveFor = shotTick; return; }
            float dy = b.P.Y - k.P.Y;
            // Off target by a distance: watch it go.
            var e = b;
            int u = 0;
            while (u < 60 && Abs(e.P.X) < End) { e.Step(); u++; }
            bool target = Abs(e.P.Y) < Post + .35f && e.H < Bar + .3f;
            if (!target && Abs(dy) > .9f) { k.DiveFor = shotTick; return; }
            // Too early to leave the ground: hold the set position, then dive so the hands
            // reach full stretch as the ball arrives (a dive lasts DiveTicks and is fully extended after about 24).
            if (t > 30 && Abs(dy) >= .45f)
            {
                k.Target = k.P;
                return;
            }
            k.DiveFor = shotTick;
            if (Abs(dy) < .45f && b.H < 1.95f)
            {
                // Set and gather: shuffle into line, the save is made by the body and hands at the ball.
                k.Target = new V(k.P.X, b.P.Y);
                return;
            }
            float side = Sign(dy);
            float need = Max(0, Abs(dy) - DiveReach(Math.Min(t, 30)) * .55f);
            float push = Math.Clamp(need / Max(t * Dt, .12f) + .4f, 1.6f, 2.7f) * (.85f + .15f * k.Skill);
            k.Face = new V(-g, 0);
            k.Velocity = new V(k.Velocity.X * .3f, side * push);
            k.Slide = DiveTicks;
            k.DiveTick = Tick;
            k.DiveSide = side;
            k.DiveH = b.H;
            k.TackleTick = -1000;
            Teams[k.Team].Dives++;
        }

        // Hands during a dive: extended laterally toward the dive side at the height of the ball.
        public static V DiveHands(Player k, int age) => k.P + new V(0, k.DiveSide * DiveReach(age) * .72f);

        void DiveStep(Player k)
        {
            k.Slide--;
            int age = DiveTicks - k.Slide;
            k.Velocity *= 1 - 2.4f * Dt;
            k.P += k.Velocity * Dt;
            k.P.X = Math.Clamp(k.P.X, -End - 1, End + 1);
            k.P.Y = Math.Clamp(k.P.Y, -Side, Side);
            if (k.Slide == 0) { k.Cooldown = 30; k.Down = 40; return; }
            if (State is not (Phase.Play or Phase.Penalty or Phase.Shootout) || Last / 11 == k.Team || Carrier >= 0) return;
            V hands = DiveHands(k, age);
            float handH = DiveHandHeight(age, k.DiveH);
            float dh = Ball.H - handH;
            bool reached = V.DistanceSquared(hands, Ball.P) < .3f * .3f && Abs(dh) < .45f;
            // The trailing body (forearms, chest) also stops balls between the root and the hands.
            V mid = (hands + k.P) * .5f;
            bool body = V.DistanceSquared(mid, Ball.P) < .28f * .28f && Ball.H < Max(handH, .6f) + .25f;
            if (!reached && !body) return;
            float speed = Len(Ball.Velocity);
            float stretch = Math.Clamp(Abs(Ball.P.Y - k.P.Y) / 1.8f, 0, 1);
            bool hold = speed < 15 + 6 * k.Skill && stretch < .65f && Rand() < .55f + .3f * k.Skill;
            var stats = Teams[k.Team];
            if (shooter >= 0) stats.Saves++;
            RecordSave(k, hold, reached ? hands : mid, reached ? handH : Max(handH, .6f));
            Last = k.Id;
            shooter = passer = Receiver = -1;
            k.LastAction = Tick;
            k.Contact = Touch.Save;
            int g = -Direction(k.Team);
            if (hold)
            {
                stats.Catches++;
                k.Holding = true;
                k.HoldTick = Tick;
                Carrier = k.Id;
                k.Decision = Tick + 160 + (int)(Rand() * 100);
                HoldBall(k);
                return;
            }
            stats.Parries++;
            if (Ball.H > 1.95f && Rand() < .7f)
            {
                // Fingertips over the bar.
                Ball.Velocity = new V(g * 2.5f, Ball.Velocity.Y * .3f);
                Ball.Lift = 4.2f;
                Ball.H = Max(Ball.H, 2.25f);
            }
            else
            {
                // Palmed away from goal toward the side of the dive.
                Ball.Velocity = new V(-g * speed * (.18f + .12f * Rand()), k.DiveSide * speed * (.25f + .15f * Rand()));
                Ball.Lift = 1.5f + 2 * Rand();
            }
        }

        void RecordSave(Player k, bool hold, V hands, float handH)
        {
            Contacted?.Invoke(new ContactEvent(Tick, k.Id, Kick.None, true, hands, handH, Ball.P, Ball.H, k.Face, Unit(Ball.Velocity), -1));
            k.SaveTick = Tick;
            k.SaveX = Ball.P.X;
            k.SaveY = Ball.P.Y;
            k.SaveH = Ball.H;
            k.SaveCatch = hold;
            float lateral = Cross2(k.Face, Ball.P - k.P);
            k.SaveHands = hold || Abs(lateral) < 1.1f ? 3 : lateral > 0 ? 1 : 2;
        }
    }
}
