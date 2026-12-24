using System;

namespace FootballSim
{
    // Everything two machines must agree on before a match. The same setup and the same commands give the same match, bit for bit.
    public readonly record struct MatchSetup(uint Seed, Lineup Home, Lineup Away, int HalfSeconds, bool Knockout, int HomeLevel, int AwayLevel)
    {
        public Match Kickoff()
        {
            var m = new Match(Seed, Home, Away, HalfSeconds, Knockout);
            m.Level[0] = HomeLevel;
            m.Level[1] = AwayLevel;
            return m;
        }
    }

    // Copying a match, and telling two copies apart.
    public sealed partial class Match
    {
        // An independent copy without listeners.
        public Match Snapshot()
        {
            var m = (Match)MemberwiseClone();
            m.Players = Array.ConvertAll(Players, p => p.Copy());
            m.Teams = Array.ConvertAll(Teams, t => t.Copy());
            m.sides = Array.ConvertAll(sides, s => s.Copy());
            m.Selected = (int[])Selected.Clone();
            m.Level = (int[])Level.Clone();
            m.orders = (Command[])orders.Clone();
            m.Contacted = null;
            m.Happened = null;
            m.Log = null;
            return m;
        }

        // Put this match, which was set up alike, into the state of another. Its listeners stay.
        public void Restore(Match from)
        {
            for (int i = 0; i < 22; i++) Players[i] = from.Players[i].Copy();
            for (int i = 0; i < 2; i++)
            {
                Teams[i] = from.Teams[i].Copy();
                sides[i] = from.sides[i].Copy();
            }
            from.Selected.CopyTo(Selected, 0);
            from.Level.CopyTo(Level, 0);
            from.orders.CopyTo(orders, 0);
            (seed, Tick, Period, Clock, Added, State, Ball) = (from.seed, from.Tick, from.Period, from.Clock, from.Added, from.State, from.Ball);
            (Carrier, Last, Receiver, passer, shooter, giveGo) = (from.Carrier, from.Last, from.Receiver, from.passer, from.shooter, from.giveGo);
            (holders, turnover, offside, through, conceding) = (from.holders, from.turnover, from.offside, from.through, from.conceding);
            (shotTick, striker, released, keeperPace, keeperGap) = (from.shotTick, from.striker, from.released, from.keeperPace, from.keeperGap);
            (advantageEnd, advantageTeam, foulSpot) = (from.advantageEnd, from.advantageTeam, from.foulSpot);
            (pause, setPiece, restartKind, takeSpot, takeFace) = (from.pause, from.setPiece, from.restartKind, from.takeSpot, from.takeFace);
            (nextTeam, nextSpot, nextPenalty) = (from.nextTeam, from.nextSpot, from.nextPenalty);
            (routine, throwSpot, penaltyTeam, duel, flight) = (from.routine, from.throwSpot, from.penaltyTeam, from.duel, from.flight);
        }

        // Step without telling anyone: for ticks that are played a second time.
        public void Repeat(Command? home, Command? away)
        {
            var (contacted, happened) = (Contacted, Happened);
            Contacted = null;
            Happened = null;
            Step(home, away);
            Contacted = contacted;
            Happened = happened;
        }

        // Two copies of a match that differ anywhere soon differ here: every random draw and every collision feeds into it.
        public uint Checksum()
        {
            uint sum = 2166136261;
            void Add(int bits) => sum = unchecked((sum ^ (uint)bits) * 16777619);
            void Real(float value) => Add(BitConverter.SingleToInt32Bits(value));
            Add((int)seed);
            Add(Tick);
            Add((int)State);
            Add(Carrier);
            Add(Teams[0].Goals * 64 + Teams[1].Goals);
            Real(Ball.P.X);
            Real(Ball.P.Y);
            Real(Ball.H);
            foreach (var p in Players)
            {
                Real(p.P.X);
                Real(p.P.Y);
                Real(p.Stamina);
            }
            return sum;
        }
    }
}
