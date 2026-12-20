using FootballSim.Network;
using System.Numerics;

namespace FootballSim.Tests;

public class NetworkContract
{
    private sealed class Pipe(bool host) : IEosSession
    {
        public Pipe Remote = null!;
        public bool IsHost => host;
        public string LobbyId => "loopback";
        private readonly Queue<(int, Command)> inputs = new();
        private readonly Queue<Match> snapshots = new();
        public int Corrections { get; private set; }

        public void SendInput(int tick, Command local) => Remote.inputs.Enqueue((tick, local));
        public bool ReceiveInput(out int tick, out Command remote)
        {
            bool found = inputs.TryDequeue(out var frame);
            (tick, remote) = frame;
            return found;
        }

        public void SendState(Match snapshot) => Remote.snapshots.Enqueue(snapshot);
        public bool ReceiveState(out Match snapshot)
        {
            if (!snapshots.TryDequeue(out snapshot!)) return false;
            Corrections++;
            return true;
        }

        public void Dispose()
        {
            inputs.Clear();
            snapshots.Clear();
        }
    }

    [Fact]
    public void HostCorrectsDivergentPeerAtTwentyHertz()
    {
        using var a = new Pipe(true);
        using var b = new Pipe(false);
        a.Remote = b;
        b.Remote = a;
        var initial = new Match(29);
        var home = new OnlineMatch(a, initial);
        var away = new OnlineMatch(b, initial);
        for (int t = 1; t <= 601; t++)
        {
            if (t == 599) away.World.Ball.P = new Vector2(11, 12);
            away.Step(new Command { Move = -Vector2.UnitX });
            home.Step(new Command { Move = Vector2.UnitX });
        }
        Assert.Equal(100, b.Corrections);
        Assert.Equal(601, away.World.Tick);
        Assert.Equal(home.World.Ball.P, away.World.Ball.P);
        Assert.Equal(home.World.Players.Select(p => p.P), away.World.Players.Select(p => p.P));
    }
}
