#if FOOTBALL_READY
using System;
using System.Threading;
using System.Threading.Tasks;

namespace FootballSim.Unity
{
    public interface IEosLobby
    {
        Task<IEosSession> CreateAsync(string team, Shape shape, CancellationToken cancellation);
        Task<IEosSession> JoinAsync(string lobbyId, string team, Shape shape, CancellationToken cancellation);
    }

    // The transport adapter authenticates the peer, decodes snapshots and delivers on the match thread.
    public interface IEosSession : IDisposable
    {
        string LobbyId { get; }

        bool IsHost { get; }

        void SendInput(int tick, Command local);
        bool ReceiveInput(out int tick, out Command remote);
        void SendState(Match snapshot);
        bool ReceiveState(out Match snapshot);
    }

    public sealed class OnlineMatch
    {
        readonly IEosSession session;
        readonly Prediction client;
        readonly Match server;
        int lastPeerTick;
        Command peer;
        readonly System.Collections.Generic.SortedDictionary<int, Command> remote = new();
        public Match World => session.IsHost ? server : client.World;

        public OnlineMatch(IEosSession connection, Match initial)
        {
            session = connection;
            server = initial.Snapshot();
            client = new Prediction(initial);
        }

        public void Step(Command local)
        {
            if (!session.IsHost)
                while (session.ReceiveState(out var snapshot))
                    client.Reconcile(snapshot);
            if (World.State == Phase.Finished)
                return;
            int tick = World.Tick + 1;
            session.SendInput(tick, local);
            while (session.ReceiveInput(out int stamp, out Command input))
                if (stamp > lastPeerTick && stamp < tick + 240)
                {
                    // A late sample supplies the latest movement. Never replay a stale kick.
                    if (stamp < tick)
                    {
                        lastPeerTick = stamp;
                        if (tick - stamp > 24)
                            input.Action = Act.None;
                        peer = input;
                    }
                    else
                        remote[stamp] = input;
                }

            if (remote.TryGetValue(tick, out var current))
            {
                peer = current;
                lastPeerTick = tick;
            }

            if (tick - lastPeerTick > 36)
                peer = default;
            remote.Remove(tick);
            if (session.IsHost)
            {
                server.Step(local, peer);
                if (tick % 6 == 0 || server.State == Phase.Finished)
                    session.SendState(server.Snapshot());
            }
            else
                client.Advance(new Frame(tick, peer, local));
            peer.Action = Act.None;
        }
    }
}
#endif
