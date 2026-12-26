using System;
using System.Collections.Generic;
using System.IO;

namespace FootballSim
{
    // A club as Squads.txt describes it.
    public sealed record Roster(int Index, string Name, Shape Shape, Call Plan, string[] Names, Profile[] Players, Role[] Roles);

    // The permanent data of the game, read once from Squads.txt inside this assembly.
    public static class Squads
    {
        // Out of a hundred for each of the 41 detailed stats: what a main stat is made of, and what a position asks for.
        public static readonly byte[][] Mains = Table(12), Weights = Table(14);
        public static readonly Roster[] Clubs;
        static byte[][] Table(int rows) { var t = new byte[rows][]; for (int i = 0; i < rows; i++) t[i] = new byte[Profile.All]; return t; }

        static Squads()
        {
            var clubs = new List<(string Name, Shape Shape, Call Plan, List<string> Names, List<Profile> Players, List<Role> Roles)>();
            using var reader = new StreamReader(typeof(Squads).Assembly.GetManifestResourceStream("Squads.txt")!);
            while (reader.ReadLine() is string line)
            {
                var w = line.Split('#')[0].Split([' ', '\t', '|'], StringSplitOptions.RemoveEmptyEntries);
                if (w.Length == 0) continue;
                switch (w[0])
                {
                    case "main": Fill(Mains[(int)Enum.Parse<Main>(w[1])], w); break;
                    case "position": Fill(Weights[(int)Enum.Parse<Position>(w[1])], w); break;
                    case "club": clubs.Add((w[1], ShapeOf(w[2]), Enum.Parse<Call>(w[3]), [], [], [])); break;
                    default:
                        // Number, name, foot and the other one, positions, role, strengths, stats.
                        var positions = Array.ConvertAll(w[4].Split('/'), Enum.Parse<Position>);
                        var gifts = w[6] == "-" ? [] : Array.ConvertAll(w[6].Split('/'), Enum.Parse<Talent>);
                        var stats = Array.ConvertAll(w[7..], byte.Parse);
                        if (stats.Length != (positions[0] == Position.GK ? Profile.All - Profile.Outfield : Profile.Outfield)) throw new InvalidDataException(line);
                        clubs[^1].Names.Add(w[1]);
                        clubs[^1].Players.Add(new Profile(int.Parse(w[0]), positions, w[2] == "R" ? 1 : 0, int.Parse(w[3]),
                            gifts.Length > 0 ? gifts[0] : Talent.None, gifts.Length > 1 ? gifts[1] : Talent.None, stats));
                        clubs[^1].Roles.Add(Enum.Parse<Role>(w[5]));
                        break;
                }
            }
            Clubs = new Roster[clubs.Count];
            for (int i = 0; i < Clubs.Length; i++)
                Clubs[i] = new Roster(i, clubs[i].Name, clubs[i].Shape, clubs[i].Plan, [.. clubs[i].Names], [.. clubs[i].Players], [.. clubs[i].Roles]);

            static void Fill(byte[] into, string[] w)
            {
                for (int i = 2; i + 1 < w.Length; i += 2) into[(int)Enum.Parse<Stat>(w[i])] = byte.Parse(w[i + 1]);
            }
        }

        static Shape ShapeOf(string text) => text switch { "4-3-3" => Shape.FourThreeThree, "4-4-2" => Shape.FourFourTwo, "4-2-3-1" => Shape.FourTwoThreeOne, "5-3-2" => Shape.FiveThreeTwo, "3-4-3" => Shape.ThreeFourThree, _ => Shape.ThreeFiveTwo };
    }

    // Eleven men in their places, and what each is to do there. It never changes: a swap makes a new one.
    public sealed class Lineup : IEquatable<Lineup>
    {
        public const int Size = 3 + 11 * (Profile.Size + 1);
        public int Club { get; }
        public Shape Shape { get; }
        // The plan the side starts with and comes back to.
        public Call Plan { get; }
        readonly Profile[] players;
        readonly Role[] roles;
        // By place: 0 is the goalkeeper, the others as in Positions.Of.
        public ReadOnlySpan<Profile> Players => players;
        public ReadOnlySpan<Role> Roles => roles;

        Lineup(int club, Shape shape, Call plan, Profile[] players, Role[] roles) =>
            (Club, Shape, Plan, this.players, this.roles) = (club, shape, plan, players, roles);

        public Position Position(int place) => Positions.Of(Shape)[place].Position;
        public int Overall(int place) => players[place].Overall(Position(place));

        // The mean of the eleven, rounded.
        public int Rating
        {
            get
            {
                int sum = 0;
                for (int i = 0; i < 11; i++) sum += Overall(i);
                return (2 * sum + 11) / 22;
            }
        }

        // A club's own first eleven in the places of a formation that make the best team.
        public static Lineup Of(int club, Shape? shape = null, Call? plan = null)
        {
            var roster = Squads.Clubs[club];
            return Best(club, shape ?? roster.Shape, plan ?? roster.Plan, roster.Players.AsSpan(0, 11), roster.Roles.AsSpan(0, 11));
        }

        // The same eleven in another formation, everybody where he helps most.
        public Lineup In(Shape shape) => Best(Club, shape, Plan, players, roles);

        // The best eleven of the whole squad for this formation: the best sum over all places, found by trying every exchange until none helps.
        public Lineup Strongest()
        {
            var team = this;
            for (bool better = true; better;)
            {
                better = false;
                for (int place = 0; place < 11; place++)
                    foreach (var man in team.Bench)
                        if (man.Keeper == (place == 0) && team.With(place, man).In(Shape) is var other && other.Sum > team.Sum) (team, better) = (other, true);
            }
            return team;
        }

        int Sum { get { int sum = 0; for (int i = 0; i < 11; i++) sum += Overall(i); return sum; } }

        // The men of the squad who are not in the eleven, by number.
        private Profile[]? bench;
        public Profile[] Bench => bench ??= Array.FindAll(Squads.Clubs[Club].Players, man => Array.FindIndex(players, p => p.Number == man.Number) < 0);

        internal static Lineup Best(int club, Shape form, Call plan, ReadOnlySpan<Profile> men, ReadOnlySpan<Role> tasks)
        {
            // The best sum for every set of men in the first places, one place after another.
            var best = new int[1 << 10];
            var last = new int[1 << 10];
            Array.Fill(best, -1);
            best[0] = 0;
            for (int set = 0; set < best.Length; set++)
            {
                if (best[set] < 0) continue;
                int place = int.PopCount(set) + 1;
                if (place > 10) continue;
                var position = Positions.Of(form)[place].Position;
                for (int who = 0; who < 10; who++)
                {
                    int next = set | 1 << who;
                    if (next == set) continue;
                    // Between two equal teams the one in which more men play their first position.
                    var man = men[who + 1];
                    int sum = best[set] + 16 * man.Overall(position) + (man.Main == position ? 9 : 0) + (who + 1 == place ? 1 : 0);
                    if (sum > best[next]) (best[next], last[next]) = (sum, who);
                }
            }
            var players = new Profile[11];
            var roles = new Role[11];
            (players[0], roles[0]) = (men[0], tasks[0]);
            for (int set = best.Length - 1, place = 10; place > 0; set &= ~(1 << last[set]), place--)
            {
                players[place] = men[last[set] + 1];
                roles[place] = Fitting(tasks[last[set] + 1], Positions.Of(form)[place].Position);
            }
            return new Lineup(club, form, plan, players, roles);
        }

        // A team of eleven ordinary men without a plan, for tests and measurements.
        public static Lineup Plain(int club, Shape shape = Shape.FourThreeThree)
        {
            var players = new Profile[11];
            var roles = new Role[11];
            for (int i = 0; i < 11; i++)
            {
                var position = Positions.Of(shape)[i].Position;
                (players[i], roles[i]) = (Profile.Plain(i + 1, position), FootballSim.Roles.Usual(position));
            }
            return new Lineup(club, shape, Call.None, players, roles);
        }

        internal static Role Fitting(Role wish, Position position) => FootballSim.Roles.Of(Positions.Line(position)).Contains(wish) ? wish : FootballSim.Roles.Usual(position);

        // Two men change places. Each keeps his role where it makes sense. The goalkeeper stays in goal.
        public Lineup Swap(int a, int b)
        {
            if (a == 0 || b == 0 || a == b) return this;
            var (men, tasks) = ((Profile[])players.Clone(), (Role[])roles.Clone());
            (men[a], men[b]) = (men[b], men[a]);
            (tasks[a], tasks[b]) = (Fitting(roles[b], Position(a)), Fitting(roles[a], Position(b)));
            return new Lineup(Club, Shape, Plan, men, tasks);
        }

        public Lineup With(int place, Role role)
        {
            var tasks = (Role[])roles.Clone();
            tasks[place] = Fitting(role, Position(place));
            return new Lineup(Club, Shape, Plan, players, tasks);
        }

        public Lineup With(int place, Profile man)
        {
            var men = (Profile[])players.Clone();
            men[place] = man;
            return new Lineup(Club, Shape, Plan, men, roles);
        }

        // Somebody from the bench for the man in a place, with the role he plays for his club where that makes sense.
        public Lineup Bring(int place, Profile man)
        {
            if (man.Keeper != (place == 0)) return this;
            return With(place, man).With(place, Squads.Clubs[Club].Roles[man.Number - 1]);
        }

        public Lineup With(Call plan) => new(Club, Shape, plan, players, roles);

        // The same team, every man's stats moved until each is rated so in his place: for measurements.
        public Lineup Rated(int rating)
        {
            var men = (Profile[])players.Clone();
            for (int i = 0; i < 11; i++)
                for (int k = 0; k < 6 && men[i].Overall(Position(i)) != rating; k++) men[i] = men[i].Shifted(rating - men[i].Overall(Position(i)));
            return new Lineup(Club, Shape, Plan, men, roles);
        }

        public void Write(Span<byte> to)
        {
            (to[0], to[1], to[2]) = ((byte)Club, (byte)Shape, (byte)Plan);
            for (int i = 0; i < 11; i++)
            {
                var man = to.Slice(3 + i * (Profile.Size + 1), Profile.Size + 1);
                players[i].Write(man);
                man[Profile.Size] = (byte)roles[i];
            }
        }

        // Null when it is not a team: a packet is not to be trusted.
        public static Lineup? Read(ReadOnlySpan<byte> from)
        {
            if (from.Length < Size || from[0] >= Squads.Clubs.Length || from[1] > (byte)Shape.ThreeFourThree || (Call)from[2] is not (Call.None or Call.Counter or Call.Pressure or Call.Possession or Call.LongBall)) return null;
            var players = new Profile[11];
            var roles = new Role[11];
            for (int i = 0; i < 11; i++)
            {
                var man = from.Slice(3 + i * (Profile.Size + 1), Profile.Size + 1);
                if (Profile.Read(man) is not Profile who || who.Keeper != (i == 0)) return null;
                (players[i], roles[i]) = (who, (Role)man[Profile.Size]);
                if (roles[i] != Fitting(roles[i], Positions.Of((Shape)from[1])[i].Position)) return null;
            }
            return new Lineup(from[0], (Shape)from[1], (Call)from[2], players, roles);
        }

        // Whether these are the club's own men, each once and with the stats they have in this copy of the game.
        public bool Official
        {
            get
            {
                var roster = Squads.Clubs[Club];
                Span<byte> mine = stackalloc byte[Profile.Size], given = stackalloc byte[Profile.Size];
                int seen = 0;
                foreach (var man in players)
                {
                    if (man.Number > roster.Players.Length || (seen & 1 << man.Number) != 0) return false;
                    seen |= 1 << man.Number;
                    man.Write(given);
                    roster.Players[man.Number - 1].Write(mine);
                    if (!mine.SequenceEqual(given)) return false;
                }
                return true;
            }
        }

        public bool Equals(Lineup? other)
        {
            if (other is null) return false;
            Span<byte> a = stackalloc byte[Size], b = stackalloc byte[Size];
            Write(a);
            other.Write(b);
            return a.SequenceEqual(b);
        }
        public override bool Equals(object? other) => Equals(other as Lineup);
        public override int GetHashCode() => HashCode.Combine(Club, Shape, Plan);
    }
}
