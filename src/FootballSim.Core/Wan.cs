using System;
using System.Collections.Generic;

namespace FootballSim
{
    // A line between two ends in one process that is as slow and unreliable as asked: for tests and trials. Times are in ticks. A packet
    // takes from least to least + spread, so that packets overtake each other, and a share of them is lost.
    public sealed class Wan(int least, int spread, double loss, int seed)
    {
        readonly Random dice = new(seed);
        readonly double loss = loss;
        int Way => least + dice.Next(spread + 1);
        readonly List<(int Due, int To, byte[] Data)> way = new();
        public int Now, Bytes, Packets;
        // Nothing gets through.
        public bool Cut;

        public IChannel End(int side) => new Side(this, side);

        sealed class Side(Wan wan, int side) : IChannel
        {
            public void Send(ReadOnlySpan<byte> packet)
            {
                if (packet.Length is < 1 or > 1170) throw new ArgumentException($"A packet of {packet.Length} bytes");
                wan.Bytes += packet.Length;
                wan.Packets++;
                if (wan.Cut || wan.dice.NextDouble() < wan.loss) return;
                wan.way.Add((wan.Now + wan.Way, 1 - side, packet.ToArray()));
            }

            public int Receive(Span<byte> buffer)
            {
                int i = wan.way.FindIndex(p => p.To == side && p.Due <= wan.Now);
                if (i < 0) return 0;
                var data = wan.way[i].Data;
                wan.way.RemoveAt(i);
                data.CopyTo(buffer);
                return data.Length;
            }
        }
    }

    // Somebody who turns the stick all the time and presses any button now and then: nobody corrects a guess more often.
    public sealed class Monkey(int seed)
    {
        readonly Random dice = new(seed);
        ulong held;

        public Command Next()
        {
            if (dice.Next(12) == 0) held = Wire.Held((ulong)dice.NextInt64());
            return Wire.Unpack(dice.Next(45) == 0 ? (ulong)dice.NextInt64() : held);
        }
    }
}
