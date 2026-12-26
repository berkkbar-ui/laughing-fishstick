using System;

namespace FootballSim
{
    public enum Position : byte { GK, CB, LB, RB, LWB, RWB, CDM, CM, CAM, LM, RM, LW, RW, ST }

    // Positions that share their roles.
    public enum Line : byte { Keeper, Centre, Full, Middle, Wide, Striker }

    // The six main stats of outfield players, then those of goalkeepers.
    public enum Main : byte { Pace, Shooting, Passing, Dribbling, Defending, Physical, Diving, Handling, Kicking, Reflexes, Speed, Positioning }

    // The detailed stats. Each one is read by the match: look for its name to see what it does there.
    public enum Stat : byte
    {
        Acceleration, SprintSpeed,
        Finishing, LongShots, ShotPower, Movement, Volleys, Penalties,
        ShortPassing, LongPassing, Vision, Crossing, Curve, FreeKicks,
        Dribbling, BallControl, Agility, Balance, Reactions, Composure,
        Marking, StandingTackle, SlidingTackle, Interceptions, Heading,
        Strength, Stamina, Aggression, Jumping,
        // Goalkeepers only.
        Reach, Spring, Catching, Parrying, KickLength, Distribution, Reading, Recovery, Rush, Stride, Angles, Command
    }

    // What a player does better than his stats say. The effect of each stands where the match asks for it.
    public enum Talent : byte
    {
        None,
        // Bent shots: more bend, less error.
        Curler,
        // Power shots keep their aim.
        Hammer,
        // Long passes: straighter and quicker.
        Switcher,
        // Crosses and corners: closer to the mark.
        Server,
        // Free kicks and penalties.
        Specialist,
        // Skill moves fool more opponents.
        Showman,
        // The first steps.
        Starter,
        // Tires slowly.
        Engine,
        // Slide tackles reach further and keep the ball.
        Sweeper,
        // Cuts out passes further from his body.
        Reader,
        // Duels in the air.
        Tower,
        // Shields the ball against anyone.
        Oak,
        // Goalkeepers: reads penalties, or gets down to low shots sooner.
        Mindreader,
        Cat
    }

    // Who a player is: permanent, the same in every match. Everything about him that a match changes is in Player.
    public sealed class Profile
    {
        public const int Outfield = 29, All = 41, Size = Outfield + 7;
        readonly byte[] stats = new byte[All];
        // How far each stat is from 75, about two thirds at 60 and 90. Small differences show less than their share, so that a team
        // rated 85 scores about seventy per cent of the goals against one rated 75, and not nine in ten.
        static float Scaled(float steps) => .68f * steps * (Math.Abs(steps) < 1 ? .4f + .6f * steps * steps : 1);
        readonly float[] scale = new float[All];
        // Shirt number, from 1.
        public byte Number { get; }
        public Position Main { get; }
        // Up to two more. The same as the main one when there is none.
        public Position Second { get; }
        public Position Third { get; }
        // Preferred foot, 0 left and 1 right, and how good the other one is, 1 to 5.
        public byte Foot { get; }
        public byte Weak { get; }
        public Talent First { get; }
        public Talent Other { get; }
        public bool Keeper => Main == Position.GK;

        public Profile(int number, ReadOnlySpan<Position> positions, int foot, int weak, Talent first, Talent other, ReadOnlySpan<byte> own)
        {
            (Number, Foot, Weak, First, Other) = ((byte)number, (byte)foot, (byte)weak, first, other);
            Main = positions[0];
            Second = positions.Length > 1 ? positions[1] : Main;
            Third = positions.Length > 2 ? positions[2] : Main;
            if (Keeper)
            {
                own.CopyTo(stats.AsSpan(Outfield));
                // With the ball at his feet and in a crowd he is an ordinary footballer.
                stats.AsSpan(0, Outfield).Fill(60);
                Copy(Stat.Rush, Stat.Acceleration);
                Copy(Stat.Stride, Stat.SprintSpeed);
                Copy(Stat.Distribution, Stat.ShortPassing);
                Copy(Stat.Distribution, Stat.LongPassing);
                stats[(int)Stat.Strength] = stats[(int)Stat.Stamina] = stats[(int)Stat.Agility] = stats[(int)Stat.Balance] = 75;
                void Copy(Stat from, Stat to) => stats[(int)to] = stats[(int)from];
            }
            else
            {
                own.CopyTo(stats);
                stats.AsSpan(Outfield).Fill(20);
            }
            for (int i = 0; i < All; i++) scale[i] = Scaled((stats[i] - 75) / 15f);
        }

        public int this[Stat stat] => stats[(int)stat];
        public float Scale(Stat stat) => scale[(int)stat];
        public bool Has(Talent talent) => First == talent || Other == talent;
        public bool Plays(Position position) => position == Main || position == Second || position == Third;

        // The stats that belong to him: 29, or 12 for a goalkeeper.
        ReadOnlySpan<byte> Own => Keeper ? stats.AsSpan(Outfield) : stats.AsSpan(0, Outfield);

        // Somebody who is 75 at everything, so that a test measures the game and not one player.
        public static Profile Plain(int number, Position position)
        {
            var own = new byte[position == Position.GK ? All - Outfield : Outfield];
            Array.Fill(own, (byte)75);
            bool left = position is Position.LB or Position.LWB or Position.LM or Position.LW;
            return new Profile(number, [position], left ? 0 : 1, 3, Talent.None, Talent.None, own);
        }

        // The same man with one stat, or all of them, changed: for tests and measurements.
        public Profile With(Stat stat, int value)
        {
            var own = Own.ToArray();
            own[(int)stat - (Keeper ? Outfield : 0)] = (byte)value;
            return new Profile(Number, [Main, Second, Third], Foot, Weak, First, Other, own);
        }

        public Profile Shifted(int by)
        {
            var own = Own.ToArray();
            for (int i = 0; i < own.Length; i++) own[i] = (byte)Math.Clamp(own[i] + by, 1, 99);
            return new Profile(Number, [Main, Second, Third], Foot, Weak, First, Other, own);
        }

        public Profile Gifted(Talent first, Talent other = Talent.None) => new(Number, [Main, Second, Third], Foot, Weak, first, other, Own);

        public Profile Footed(int foot) => new(Number, [Main, Second, Third], foot, Weak, First, Other, Own);

        // A main stat, from its detailed ones.
        public int Of(Main main) => Weigh(Squads.Mains[(int)main]);

        // How good he is there, from what the place asks for. Where he has never played he loses some of that.
        public int Overall(Position position) => Keeper != (position == Position.GK) ? 20 : Math.Max(1, Weigh(Squads.Weights[(int)position]) - (int)(12 * (1 - Fit(position))));

        public int Overall() => Overall(Main);

        // How well he knows a place: 1 at home, a little less in his other positions, much less in a line he does not belong to.
        public float Fit(Position position) => position == Main ? 1 : Plays(position) ? .95f
            : Positions.Line(position) == Positions.Line(Main) ? .7f : .25f;

        int Weigh(byte[] weights)
        {
            int sum = 0;
            for (int i = 0; i < All; i++) sum += weights[i] * stats[i];
            return (sum + 50) / 100;
        }

        // As it travels to an opponent: number, positions, foot, strengths, stats.
        public void Write(Span<byte> to)
        {
            to.Clear();
            (to[0], to[1], to[2], to[3], to[4], to[5], to[6]) = (Number, (byte)Main, (byte)Second, (byte)Third, (byte)(Foot << 4 | Weak), (byte)First, (byte)Other);
            Own.CopyTo(to[7..]);
        }

        // Null when it makes no sense.
        public static Profile? Read(ReadOnlySpan<byte> from)
        {
            const byte last = (byte)Position.ST, most = (byte)Talent.Cat;
            int foot = from[4] >> 4, weak = from[4] & 15;
            if (from[0] is < 1 or > 99 || from[1] > last || from[2] > last || from[3] > last || foot > 1 || weak is < 1 or > 5 || from[5] > most || from[6] > most) return null;
            var own = from.Slice(7, from[1] == 0 ? All - Outfield : Outfield);
            foreach (byte value in own) if (value is < 1 or > 99) return null;
            return new Profile(from[0], [(Position)from[1], (Position)from[2], (Position)from[3]], foot, weak, (Talent)from[5], (Talent)from[6], own);
        }
    }

    public static class Positions
    {
        public static Line Line(Position position) => position switch
        {
            Position.GK => FootballSim.Line.Keeper,
            Position.CB => FootballSim.Line.Centre,
            Position.LB or Position.RB or Position.LWB or Position.RWB => FootballSim.Line.Full,
            Position.CDM or Position.CM or Position.CAM => FootballSim.Line.Middle,
            Position.ST => FootballSim.Line.Striker,
            _ => FootballSim.Line.Wide
        };

        // The places of a formation from the right to the left, line by line. Metres ahead of the middle of the team and across,
        // to the left positive.
        public static ReadOnlySpan<(Position Position, float X, float Y)> Of(Shape shape) => Places[(int)shape];

        static readonly (Position, float, float)[][] Places =
        [
            [
                (Position.GK, -50, 0), (Position.RB, -14, -20.25f), (Position.CB, -14, -6.75f), (Position.CB, -14, 6.75f), (Position.LB, -14, 20.25f),
                (Position.CM, 1, -13), (Position.CDM, -5, 0), (Position.CM, 1, 13), (Position.RW, 14, -18), (Position.ST, 14, 0), (Position.LW, 14, 18)
            ],
            [
                (Position.GK, -50, 0), (Position.RB, -14, -20.25f), (Position.CB, -14, -6.75f), (Position.CB, -14, 6.75f), (Position.LB, -14, 20.25f),
                (Position.RM, 0, -20.25f), (Position.CM, 0, -6.75f), (Position.CM, 0, 6.75f), (Position.LM, 0, 20.25f), (Position.ST, 14, -9.5f), (Position.ST, 14, 9.5f)
            ],
            [
                (Position.GK, -50, 0), (Position.CB, -14, -18), (Position.CB, -14, 0), (Position.CB, -14, 18), (Position.RWB, -1, -21.6f),
                (Position.CM, -2, -9), (Position.CAM, 4, 0), (Position.CM, -2, 9), (Position.LWB, -1, 21.6f), (Position.ST, 14, -9.5f), (Position.ST, 14, 9.5f)
            ],
            [
                (Position.GK, -50, 0), (Position.RB, -14, -20.25f), (Position.CB, -14, -6.75f), (Position.CB, -14, 6.75f), (Position.LB, -14, 20.25f),
                (Position.CDM, -4, -6.75f), (Position.CDM, -4, 6.75f), (Position.RM, 5.5f, -19), (Position.CAM, 5.5f, 0), (Position.LM, 5.5f, 19), (Position.ST, 14, 0)
            ],
            [
                (Position.GK, -50, 0), (Position.RWB, -12, -21.6f), (Position.CB, -14, -11), (Position.CB, -15, 0), (Position.CB, -14, 11), (Position.LWB, -12, 21.6f),
                (Position.CM, 0, -11), (Position.CDM, -4, 0), (Position.CM, 0, 11), (Position.ST, 14, -8), (Position.ST, 14, 8)
            ],
            [
                (Position.GK, -50, 0), (Position.CB, -14, -16), (Position.CB, -14, 0), (Position.CB, -14, 16), (Position.RM, 0, -21),
                (Position.CM, -2, -7), (Position.CM, -2, 7), (Position.LM, 0, 21), (Position.RW, 14, -17), (Position.ST, 14, 0), (Position.LW, 14, 17)
            ]
        ];
    }

    // How a man plays his position without the ball. Each line has its own two or three, in this order.
    public enum Role : byte
    {
        // Goalkeepers: near the line, or far off it behind a high defence.
        OnHisLine, OffHisLine,
        // Centre-backs: in the line, stepping out to meet his man, stepping up with the ball.
        StaysBack, StepsOut, StepsUp,
        // Full-backs.
        StaysHome, Overlaps, TucksIn,
        // Midfielders: in front of the defence, from box to box, behind the strikers.
        Holds, BoxToBox, Attacks,
        // Wide men.
        HugsTheLine, CutsInside, TracksBack,
        // Strikers: a target up front, a runner in behind, one who drops to link play.
        Target, Runner, Link
    }

    public static class Roles
    {
        public static ReadOnlySpan<Role> Of(Line line) => Choices[(int)line];
        static readonly Role[][] Choices =
        [
            [Role.OnHisLine, Role.OffHisLine], [Role.StaysBack, Role.StepsOut, Role.StepsUp], [Role.StaysHome, Role.Overlaps, Role.TucksIn],
            [Role.Holds, Role.BoxToBox, Role.Attacks], [Role.HugsTheLine, Role.CutsInside, Role.TracksBack], [Role.Target, Role.Runner, Role.Link]
        ];

        // What a place usually asks for when nobody says otherwise.
        public static Role Usual(Position position) => position switch
        {
            Position.GK => Role.OnHisLine,
            Position.CB => Role.StaysBack,
            Position.LB or Position.RB => Role.StaysHome,
            Position.LWB or Position.RWB => Role.Overlaps,
            Position.CDM => Role.Holds,
            Position.CM => Role.BoxToBox,
            Position.CAM => Role.Attacks,
            Position.LM or Position.RM => Role.TracksBack,
            Position.ST => Role.Runner,
            _ => Role.HugsTheLine
        };
    }
}
