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
        Join,
        // Changes for good. Power says which, in steps of 1/127: the formation; two men who change places; a man of the bench and the man he comes on for;
        // a man and which of the roles of his place he plays. The men are 0 to 10 in the order of their ids and not their places, which another change
        // may have altered by the time the order is heard.
        Form,
        Trade,
        Change,
        Duty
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

        // Laws of the Game, Law 3: five substitutes, and nobody comes back.
        public const int MostChanges = 5;
        const int ChangeTicks = 4 * 120;

        public Shape Formation(int team) => sides[team].Shape;
        public int ChangesMade(int team) => sides[team].Changes;
        public ReadOnlySpan<(int Id, int Bench)> Waiting(int team) => sides[team].Waiting;
        // Whether somebody of the bench, by his place in Lineup.Bench, can still come on.
        public bool Available(int team, int bench) =>
            bench >= 0 && Lineup(team).Bench is var men && bench < men.Length && (sides[team].Gone & 1u << men[bench].Number) == 0 && !On(team, men[bench].Number);
        bool On(int team, int number)
        {
            for (int i = team * 11; i < team * 11 + 11; i++) if (Players[i].Who.Number == number) return true;
            return false;
        }

        // The man who plays in a place of the formation now.
        public Player InPlace(int team, int spot)
        {
            for (int i = team * 11; i < team * 11 + 11; i++) if (Players[i].Spot == spot) return Players[i];
            return Players[team * 11];
        }

        // The orders that make a change.
        private static Command Tell(Call call, int detail) => new() { Call = call, Power = detail / 127f };
        public static Command Reform(Shape shape) => Tell(Call.Form, (int)shape);
        public static Command Trade(Player one, Player other) => Tell(Call.Trade, one.Id % 11 * 11 + other.Id % 11);
        public static Command Bring(int bench, Player off) => Tell(Call.Change, bench * 11 + off.Id % 11);
        public static Command Assign(Player man, int role) => Tell(Call.Duty, man.Id % 11 * 11 + role);
        // Obey an order at once, on a copy that shows what would come of it.
        public void Obey(int team, in Command order) => Hear(team, order);

        // Somebody takes the field in a place. A metre wears a man of the usual stamina out so much that he has three quarters left after a whole match.
        void Enter(Player p, Profile who, Position place, Role role)
        {
            p.Be(who, place, role);
            (p.Fresh, p.Stamina) = (1, 1);
            const float usual = .25f, metresPerSecond = 3.4f;
            p.Wear = usual * (1 - .28f * p.Is(Stat.Stamina)) * (p.Has(Talent.Engine) ? .75f : 1) / (2 * half * Dt * metresPerSecond);
        }

        // Everybody goes to where he helps most in another formation. The men stay who they are, only their places change.
        void Reform(int team, Shape shape)
        {
            if (shape == sides[team].Shape || shape > Shape.ThreeFourThree) return;
            var (men, roles) = (new Profile[11], new Role[11]);
            for (int i = 0; i < 11; i++) if (InPlace(team, i) is var p) (men[i], roles[i]) = (p.Who, p.Role);
            var next = FootballSim.Lineup.Best(Lineup(team).Club, shape, Call.None, men, roles);
            sides[team].Shape = shape;
            for (int i = team * 11; i < team * 11 + 11; i++)
                for (int place = 0; place < 11; place++)
                    if (ReferenceEquals(next.Players[place], Players[i].Who)) Assign(Players[i], place, next.Roles[place]);
        }

        void Assign(Player p, int place, Role role)
        {
            var position = Positions.Of(sides[p.Team].Shape)[place].Position;
            p.Spot = place;
            p.Be(p.Who, position, FootballSim.Lineup.Fitting(role, position));
        }

        // The role of a man in his place, by its number among those that can be played there.
        void Give(Player p, int role)
        {
            var roles = Roles.Of(Positions.Line(p.Place));
            if (role < roles.Length) Assign(p, p.Spot, roles[role]);
        }

        void Trade(int team, int a, int b)
        {
            if (a is < 1 or > 10 || b is < 1 or > 10 || a == b) return;
            Player one = Players[team * 11 + a], other = Players[team * 11 + b];
            (int here, int there) = (one.Spot, other.Spot);
            Assign(one, there, one.Role);
            Assign(other, here, other.Role);
        }

        // A change is made as soon as the ball is out of play. The same man asked for again is let alone.
        void Ask(int team, int bench, int man)
        {
            var side = sides[team];
            if (man > 10 || !Available(team, bench)) return;
            int id = team * 11 + man;
            bool again = Array.Exists(side.Waiting, w => w == (id, bench));
            var others = Array.FindAll(side.Waiting, w => w.Id != id && w.Bench != bench);
            if (again) { side.Waiting = others; return; }
            if (Players[id].SentOff || Lineup(team).Bench[bench].Keeper != Players[id].Keeper || side.Changes + others.Length >= MostChanges) return;
            side.Waiting = [.. others, (id, bench)];
        }

        void Substitute(int team)
        {
            var side = sides[team];
            if (side.Waiting.Length == 0) return;
            // Whoever is about to take the restart does so first.
            bool still = State is Phase.KickOff or Phase.Interval;
            (int Id, int Bench)[] later = still ? [] : Array.FindAll(side.Waiting, w => w.Id == Last);
            foreach (var (id, bench) in side.Waiting)
            {
                var p = Players[id];
                if (p.SentOff || side.Changes >= MostChanges || !still && id == Last) continue;
                int off = p.Who.Number;
                var man = Lineup(team).Bench[bench];
                side.Gone |= 1u << off;
                side.Changes++;
                Enter(p, man, p.Place, FootballSim.Lineup.Fitting(Squads.Clubs[Lineup(team).Club].Roles[man.Number - 1], p.Place));
                (p.Bookings, p.Offences) = (0, 0);
                // He runs on at the halfway line, in front of the benches, while the restart waits for him.
                if (!still) (p.P, p.Velocity, p.Face, pause) = (new V((team == 0 ? -1.2f : 1.2f) * (1 + side.Changes), 1 - Side), default, V.UnitY, Math.Max(pause, ChangeTicks));
                Tell(Moment.Change, id, off);
            }
            side.Waiting = later;
        }

        void Hear(int team, in Command order)
        {
            var side = sides[team];
            int detail = (int)MathF.Round(order.Power * 127);
            var call = order.Call;
            switch (call)
            {
                case Call.Form: Reform(team, (Shape)detail); break;
                case Call.Trade: Trade(team, detail / 11, detail % 11); break;
                case Call.Change: Ask(team, detail / 11, detail % 11); break;
                case Call.Duty: if (detail / 11 <= 10) Give(Players[team * 11 + detail / 11], detail % 11); break;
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
            Refresh(team, minute);
        }

        // Fresh legs: from the hour on, one tired man after another gives way to the best man on the bench for his place, if that makes the team better.
        // One who has been booked goes sooner. Half a team rarely has much left after an hour, so the changes come about where real coaches make them.
        void Refresh(int team, float minute)
        {
            var side = sides[team];
            const float first = 58, between = 7;
            if (minute < first + between * side.Changes || side.Waiting.Length > 0) return;
            if (Fresher(team) is var (id, man) && id >= 0) Ask(team, man, id % 11);
        }

        // The change that would do a side the most good now: who goes off and who of the bench comes on, or -1 when nobody is tired enough.
        public (int Id, int Bench) Fresher(int team)
        {
            if (sides[team].Changes >= MostChanges) return (-1, -1);
            var bench = Lineup(team).Bench;
            (int id, int man, float most) = (-1, -1, 1.5f);
            for (int i = team * 11 + 1; i < team * 11 + 11; i++)
            {
                var p = Players[i];
                if (p.SentOff || p.Fresh > .9f) continue;
                float now = p.Who.Overall(p.Place) - 34 * (1 - p.Fresh) - 3 * p.Bookings;
                for (int b = 0; b < bench.Length; b++)
                    if (!bench[b].Keeper && Available(team, b) && bench[b].Overall(p.Place) - now is var gain && gain > most) (id, man, most) = (i, b, gain);
            }
            return (id, man);
        }

        // The position a player takes up in the formation, which orders can change.
        V Station(Player p)
        {
            V slot = Slot(p);
            var side = sides[p.Team];
            if (side.Swapped && slot.X >= -1 && Abs(slot.Y) > 14) slot.Y = -slot.Y;
            // Number 4 of a back four, number 3 of a back three.
            if (side.Joined && p.Spot == (Slot(InPlace(p.Team, 4)).X < -1 ? 3 : 2)) slot = new V(14, slot.Y * .3f);
            return slot;
        }
    }
}
