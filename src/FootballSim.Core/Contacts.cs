using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // Ball reception: who reaches a loose ball, and what the first contact does to it.
    public sealed partial class Match
    {
        // Loose ball: the nearest player who can legally play it brings it under control, heads, chests or blocks it.
        void Loose()
        {
            int hit = -1;
            float best = float.MaxValue;
            for (int i = 0; i < 22; i++)
            {
                var p = Players[i];
                if (p.SentOff || p.Cooldown > 0 || p.Slide > 0 || p.Kicking(Tick)) continue;
                if (p.Id == Last && Tick - p.LastAction < 30 && p.Contact != Touch.Control && p.Contact != Touch.Chest) continue;
                float d = V.DistanceSquared(p.P, Ball.P);
                bool hands = Hands(p);
                // Standing hands: generous for slow balls, tight for a struck shot the keeper has to react to.
                float reach = hands ? (p.Rushing ? 1.3f : Len(Ball.Velocity) > 16 ? .45f : 1.0f) : p.Id == Receiver ? .85f : .68f;
                float top = hands ? 2.6f : 1.95f;
                if (Ball.H > top || d > reach * reach || d >= best) continue;
                best = d;
                hit = p.Id;
            }
            if (hit < 0) return;
            var r = Players[hit];
            Receive(r, orders[hit], Human(r));
        }

        void Receive(Player p, Command cmd, bool human)
        {
            int t = p.Team;
            if ((offside & (1 << p.Id)) != 0)
            {
                Tell(Moment.Offside, p.Id);
                Restart(Phase.FreeKick, 1 - t, Ball.P);
                return;
            }
            var stats = Teams[t];
            float speed = Len(Ball.Velocity);
            bool hands = Hands(p) && Last / 11 != t;
            bool fresh = Last != p.Id, wasShot = shooter >= 0;
            if (passer >= 0 && passer != p.Id && passer / 11 == t) stats.Completed++;
            else if (passer >= 0 && passer / 11 != t) stats.Interceptions++;
            Last = p.Id;
            Receiver = passer = shooter = -1;
            offside = 0;
            restartKind = Phase.Play;
            Selected[t] = p.Id;
            p.LastAction = Tick;
            if (hands)
            {
                if (wasShot) stats.Saves++;
                Gather(p, speed);
                return;
            }
            // Time on the ball: a receiver in space settles and looks up before choosing; a pressed one acts quickly.
            if (fresh) p.Decision = Tick + (human ? 0 : (int)((14 + 10 * (3 - Level[t])) + Rand() * 22 + Math.Min(Space(t, p.P), 8) * 7 + (Quick ? 0 : 60 + Rand() * 90)));
            if (speed > 18 && fresh) Block(p);
            else if (Ball.H > 1.55f) NodOn(p, speed);
            else Cushion(p, cmd, human, speed);
        }

        // A standing keeper gathers the ball into his hands, or pushes a hard shot away.
        void Gather(Player p, float speed)
        {
            bool hold = speed < 22 || Rand() < .4f;
            // The hands go to the ball within arm's reach of the body.
            RecordSave(p, hold, p.P + Limit(Ball.P - p.P, .95f), Math.Clamp(Ball.H, .2f, 2.3f));
            p.Contact = Touch.Save;
            p.Cooldown = hold ? 0 : 18;
            if (hold)
            {
                Catch(p, 140, 120);
                return;
            }
            Teams[p.Team].Parries++;
            float side = Ball.P.Y - p.P.Y >= 0 ? 1 : -1;
            Ball.Velocity = Unit(new V(Direction(p.Team), side * 1.6f)) * Math.Clamp(speed * .3f, 5, 9);
            Ball.Lift = 2.5f;
        }

        // A fast ball into a body is a block, not a controlled touch.
        void Block(Player p)
        {
            p.Contact = Touch.Block;
            p.Cooldown = 22;
            Teams[p.Team].Blocks++;
            Ball.Velocity = Reflect(Ball.Velocity, Unit(Ball.P - p.P)) * .38f + p.Velocity * .25f;
            Ball.Lift = Rand() * 3;
        }

        // Unplanned header: nod it on toward the attacking direction or away from goal.
        void NodOn(Player p, float speed)
        {
            p.Contact = Touch.Header;
            p.Cooldown = 30;
            V away = Unit(new V(Direction(p.Team) * 2, (Rand() - .5f) * 2));
            Ball.Velocity = away * Math.Clamp(speed * .5f + 4, 6, 12);
            Ball.Lift = 2 + Rand() * 2;
        }

        // First touch: cushion it, or push it into space along the stick. Pressure and pace make it heavier.
        void Cushion(Player p, Command cmd, bool human, float speed)
        {
            float pressure = Max(0, 1 - Space(p.Team, p.P) / 4);
            V intent = human ? cmd.Move : FirstTouchDirection(p);
            bool push = intent.LengthSquared() > .1f;
            V along = push ? Unit(intent) : p.Face;
            float lead = !push ? .45f : human ? (cmd.Sprint ? 2.3f : 1.1f) : 1.0f;
            float quality = Math.Clamp(p.Skill * (1 - .45f * pressure) * (1 - Max(0, speed - 8) / 30) * (Ball.H > .5f ? .85f : 1), .2f, 1);
            V aim = p.P + p.Velocity * .3f + along * lead;
            V roll = (aim - Ball.P) / .3f;
            float sloppy = (1 - quality) * (Rand() - .5f) * 1.6f;
            Ball.Velocity = Limit(Rotate(roll, sloppy) * (1 + (1 - quality) * (Rand() - .3f)), 12);
            p.Contact = Ball.H > .84f ? Touch.Chest : Touch.Control;
            if (Ball.H > R) { Ball.Lift = -1.5f; Ball.H = Min(Ball.H, .9f); } else Ball.Lift = 0;
            Ball.Spin *= .2f;
            Carrier = p.Id;
            p.Target = p.P + (push ? along : new V(Direction(p.Team), 0)) * 2;
            p.TouchTick = Tick;
            p.TouchKind = 3;
            p.TouchFoot = Cross2(p.Face, Ball.P - p.P) > 0 ? 0 : 1;
            p.Cooldown = 6;
            Teams[p.Team].FirstTouches++;
        }

        // Where a CPU receiver sends the first touch: forward into space if open, away from the nearest opponent otherwise.
        V FirstTouchDirection(Player p)
        {
            int dir = Direction(p.Team);
            V forward = new V(dir, 0);
            float open = Space(p.Team, p.P + forward * 4);
            if (open > 4) return forward;
            V away = default;
            for (int i = 0; i < 22; i++)
            {
                var o = Players[i];
                if (!o.SentOff && o.Team != p.Team && V.DistanceSquared(o.P, p.P) < 25)
                    away += Unit(p.P - o.P);
            }
            if (away == default) return default;
            away = Unit(away + forward * .5f);
            // Never cushion the ball back toward your own goal mouth.
            if (p.P.X * dir < -30 && away.X * dir < .2f) away = Unit(new V(dir * .4f, Sign(p.P.Y + .01f)));
            return away;
        }
    }
}
