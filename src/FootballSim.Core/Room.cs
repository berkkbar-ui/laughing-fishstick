using System;
using System.Buffers.Binary;
using System.Threading;

namespace FootballSim
{
    // The break before a match: two have met, each has a team, changes it as he likes, sees the other's and says when he is ready. That locks
    // his team. Whatever holds for one side it repeats ten times a second, so a packet may be lost. When both are ready the host sends off the match.
    public sealed class Room
    {
        // The first byte of its packets, which Netplay does not use for anything else.
        internal const byte Here = 8;
        const int Size = 18 + Lineup.Size;

        readonly IChannel channel;
        readonly uint seed;
        readonly byte[] packet = new byte[1170];
        // Every change of mind on this side has a number. The other side says which was the last it has heard, so that nobody is taken to
        // agree with something that no longer holds. A later room begins with a higher number, so that whatever is still on its way from an
        // earlier one counts as old.
        static int rooms;
        int version = Interlocked.Increment(ref rooms) << 12, heard, confirmed, polls, silent;

        public Room(IChannel channel, bool host, Lineup mine, int half, uint seed = 0) =>
            (this.channel, Hosting, Mine, Half, this.seed) = (channel, host, mine, half, seed);

        public bool Hosting { get; }
        public Lineup Mine { get; private set; }
        // The other's team, once he has been heard.
        public Lineup? Theirs { get; private set; }
        // Seconds in a half, for the host to say.
        public int Half { get; private set; }
        public bool Ready { get; private set; }
        public bool TheyAreReady { get; private set; }
        // Seconds since the last word from the other side.
        public float Silence => silent * MathGame.Dt;
        // The other side has another version of the game, or players that this one does not know.
        public bool Refused { get; private set; }
        // The match, once both are ready.
        public Netplay? Match { get; private set; }

        // Another team or half length. Whoever has said that he is ready has to take it back first.
        public void Choose(Lineup mine, int half)
        {
            if (Ready || mine.Equals(Mine) && (half == Half || !Hosting)) return;
            Mine = mine;
            if (Hosting) Half = half;
            version++;
        }

        // Ready, or not after all. It can no longer be taken back when both are, because the match may have begun on the other machine.
        public void Say(bool ready)
        {
            if (ready == Ready || Ready && TheyAreReady) return;
            Ready = ready;
            version++;
        }

        // Once for each tick of real time.
        public void Tick()
        {
            if (Refused || Match != null) return;
            silent++;
            while (Match == null && !Refused && channel.Receive(packet) is int length and > 0) Read(packet.AsSpan(0, length));
            if (Match != null || Refused) return;
            if (Hosting && Ready && TheyAreReady && confirmed == version)
                Match = new Netplay(channel, Agreed(seed, Mine, Theirs!));
            else if (polls++ % 12 == 0) Tell();
        }

        // Both sides have the same rules and the same help, and each the team that was shown to the other.
        MatchSetup Agreed(uint seed, Lineup home, Lineup away) => new(seed, home, away, Half, true, 2, 2);

        void Tell()
        {
            var w = packet.AsSpan(0, Size);
            w[0] = Here;
            BinaryPrimitives.WriteInt32LittleEndian(w[1..], Netplay.Protocol);
            BinaryPrimitives.WriteInt32LittleEndian(w[5..], version);
            BinaryPrimitives.WriteInt32LittleEndian(w[9..], heard);
            w[13] = (byte)(Ready ? 1 : 0);
            BinaryPrimitives.WriteInt32LittleEndian(w[14..], Half);
            Mine.Write(w[18..]);
            channel.Send(w);
        }

        // Nothing in a packet is trusted, see Netplay.
        void Read(ReadOnlySpan<byte> r)
        {
            // The host has heard that both are ready and sends the match, which he repeats until he is answered. It has to be exactly the one that
            // was agreed on. The host has only the seed to choose.
            if (r[0] == Netplay.Hello && !Hosting && Ready && TheyAreReady)
            {
                var match = new Netplay(channel);
                match.Read(r);
                if (match.World != null && match.Setup.Equals(Agreed(match.Setup.Seed, Theirs!, Mine))) Match = match;
            }
            if (r[0] == Netplay.Refuse) Refused = true;
            if (r[0] != Here || r.Length < 5) return;
            if (BinaryPrimitives.ReadInt32LittleEndian(r[1..]) != Netplay.Protocol) { Turn(); return; }
            if (r.Length != Size || Lineup.Read(r[18..]) is not Lineup theirs) return;
            if (!theirs.Official) { Turn(); return; }
            silent = 0;
            // Packets may overtake each other.
            int number = BinaryPrimitives.ReadInt32LittleEndian(r[5..]), known = BinaryPrimitives.ReadInt32LittleEndian(r[9..]), half = BinaryPrimitives.ReadInt32LittleEndian(r[14..]);
            if (number < heard) return;
            (heard, confirmed, Theirs, TheyAreReady) = (number, Math.Max(confirmed, known), theirs, r[13] == 1);
            if (!Hosting && half is >= 60 and <= 3600) Half = half;
        }

        void Turn()
        {
            Netplay.TurnAway(channel);
            Refused = true;
        }
    }
}
