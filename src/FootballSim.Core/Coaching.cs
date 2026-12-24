using System;
using V = System.Numerics.Vector2;
using static FootballSim.DetMath;
using static FootballSim.MathGame;

namespace FootballSim
{
    // What a side can be told during play: bolder or calmer, one of four plans, and four orders of the moment.
    public enum Call : byte
    {
        None,
        Bolder,
        Calmer,
        // Plans, on until they are called again or another one is.
        Counter,
        Pressure,
        Possession,
        LongBall,
        // Orders: the back line steps up together, everyone hunts the ball, the wide men swap sides, a centre-back joins the attack.
        Trap,
        Hunt,
        Swap,
        Join
    }

    public sealed partial class Match
    {
        public const int Boldest = 2;
        const int TrapTicks = 240, HuntTicks = 900;

        // From -2, everyone behind the ball, to 2, everyone forward.
        public int Mentality(int team) => sides[team].Mentality;
        // The plan a side follows, or None.
        public Call Strategy(int team) => sides[team].Plan;
        // Whether an order or plan is in force.
        public bool InForce(int team, Call call) => call switch
        {
            Call.Trap => Tick < sides[team].TrapUntil,
            Call.Hunt => Tick < sides[team].HuntUntil,
            Call.Swap => sides[team].Swapped,
            Call.Join => sides[team].Joined,
            _ => call != Call.None && sides[team].Plan == call
        };

        void Hear(int team, Call call)
        {
            var side = sides[team];
            switch (call)
            {
                case Call.None: return;
                case Call.Bolder: side.Mentality = Math.Min(side.Mentality + 1, Boldest); break;
                case Call.Calmer: side.Mentality = Math.Max(side.Mentality - 1, -Boldest); break;
                case Call.Trap: side.TrapUntil = Tick + TrapTicks; break;
                case Call.Hunt: side.HuntUntil = InForce(team, Call.Hunt) ? 0 : Tick + HuntTicks; break;
                case Call.Swap: side.Swapped = !side.Swapped; break;
                case Call.Join: side.Joined = !side.Joined; break;
                default: side.Plan = side.Plan == call ? Call.None : call; break;
            }
        }

        // A CPU side reads the score and the clock: it pushes forward when it is behind and sits back on a lead near the end.
        void Coach(int team)
        {
            var side = sides[team];
            if (side.Manned || Level[team] == 0) return;
            int lead = Teams[team].Goals - Teams[1 - team].Goals;
            float minute = Minute;
            side.Mentality = lead < 0 ? minute > 75 ? 2 : minute > 55 ? 1 : 0
                : lead > 0 ? minute > 82 ? -2 : minute > 65 ? -1 : 0 : 0;
            side.Plan = lead < 0 && minute > 80 ? Call.LongBall : lead < 0 && minute > 60 ? Call.Pressure : lead > 0 && minute > 70 ? Call.Counter : Lineup(team).Plan;
            // The last throw of the dice.
            side.Joined = lead == -1 && minute > 86;
        }

        // The position a player takes up in the formation, which orders can change.
        V Station(Player p)
        {
            V slot = Slot(p);
            var side = sides[p.Team];
            if (side.Swapped && slot.X >= -1 && Abs(slot.Y) > 14) slot.Y = -slot.Y;
            // Number 4 of a back four, number 3 of a back three.
            if (side.Joined && p.Id % 11 == (Slot(Players[p.Team * 11 + 4]).X < -1 ? 3 : 2)) slot = new V(14, slot.Y * .3f);
            return slot;
        }
    }
}
