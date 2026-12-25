using System;
using System.Collections.Generic;
using System.Linq;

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

    // A service with lobbies in this process that takes its time: a request arrives least to least + spread ticks later, and its answer is on
    // the way as long again. So answers come in any order, and long after somebody has thought better of it.
    public sealed class SlowLobbies(int least, int spread, int seed)
    {
        readonly Random dice = new(seed);
        readonly List<(int Due, Member To, Action What)> way = new();
        readonly Dictionary<string, (string? Code, List<Member> Inside)> open = new();
        int Way => least + dice.Next(spread + 1);
        int made;
        public int Now;
        // The codes of all lobbies there are. One that nobody can find has none.
        public IEnumerable<string?> Codes => open.Values.Select(l => l.Code);

        // Somebody who uses the service, and his line to whomever he meets there.
        public ILobbyService Player(string name, IChannel line) => new Member(this, name, line);

        sealed class Member(SlowLobbies service, string name, IChannel line) : ILobbyService
        {
            Action<string, string, bool> moved = (_, _, _) => { };
            public Action<string, string, bool> Moved { set => moved = value; }

            void Later(Action what) => service.way.Add((service.Now + service.Way, this, what));

            public void Tick()
            {
                for (int i; (i = service.way.FindIndex(w => w.To == this && w.Due <= service.Now)) >= 0;)
                {
                    var what = service.way[i].What;
                    service.way.RemoveAt(i);
                    what();
                }
            }

            public void SignIn(Action<string?> answer) => Later(() => answer(null));

            public void Create(Action<string, string?> answer) => Later(() =>
            {
                string lobby = $"lobby {++service.made}";
                service.open[lobby] = (null, [this]);
                Later(() => answer(lobby, null));
            });

            public void Publish(string lobby, string code, Action<string?> answer) => Later(() =>
            {
                bool there = service.open.TryGetValue(lobby, out var l);
                if (there) service.open[lobby] = (code, l.Inside);
                Later(() => answer(there ? null : "gone"));
            });

            public void Find(string code, Action<string?, string?> answer) => Later(() =>
            {
                string? lobby = service.open.FirstOrDefault(l => l.Value.Code == code).Key;
                Later(() => answer(lobby, null));
            });

            public void Enter(string lobby, Action<string, string?> answer) => Later(() =>
            {
                if (!service.open.TryGetValue(lobby, out var l) || l.Inside.Count > 1) { Later(() => answer("", "gone or full")); return; }
                Tell(lobby, true);
                l.Inside.Add(this);
                string host = l.Inside[0].Name;
                Later(() => answer(host, null));
            });

            public void Quit(string lobby, bool own) => Later(() =>
            {
                if (!service.open.TryGetValue(lobby, out var l) || !l.Inside.Remove(this)) return;
                Tell(lobby, false);
                if (own) service.open.Remove(lobby);
            });

            string Name => name;

            void Tell(string lobby, bool there)
            {
                foreach (var other in service.open[lobby].Inside) other.Later(() => other.moved(lobby, name, there));
            }

            public IChannel Connect(string member) => line;
            public void Disconnect(string member) { }
            public void Dispose() { }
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
