using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using V = System.Numerics.Vector2;

namespace FootballSim
{
    // Unreliable datagrams of up to 1,170 bytes to and from the one opponent, in any order. Epic's peer-to-peer interface
    // offers exactly this, and so does anything else that can carry a packet.
    public interface IChannel
    {
        void Send(ReadOnlySpan<byte> packet);
        // The length of the next packet, copied to the buffer, or 0 when there is none.
        int Receive(Span<byte> buffer);
    }

    // A command as it travels: eight bytes. Both machines play the unpacked form, also of their own input, so that neither
    // ever sees a stick position the other does not.
    public static class Wire
    {
        public const int Size = 8;

        // Bits: action 4, trick 4, style 3, assist 2, call 4, held buttons 8, power 7, then the two sticks, 8 for each axis.
        const int Styled = 8, Assisted = 11, Called = 13, Flags = 17, Powered = 25, Sticks = 32;

        public static ulong Pack(in Command c)
        {
            static ulong Byte(float value) => (byte)(sbyte)MathF.Round(Math.Clamp(value, -1, 1) * 127);
            ulong flags = (c.Sprint ? 1u : 0) | (c.Jockey ? 2u : 0) | (c.Contain ? 4u : 0) | (c.Press ? 8u : 0) | (c.Rush ? 16u : 0) | (c.GiveGo ? 32u : 0) | (c.Pull ? 64u : 0) | (c.Skip ? 128u : 0);
            return (ulong)c.Action | (ulong)c.Trick << 4 | (ulong)c.Style << Styled | (ulong)c.Assist << Assisted | (ulong)c.Call << Called | flags << Flags
                | (ulong)MathF.Round(Math.Clamp(c.Power, 0, 1) * 127) << Powered
                | Byte(c.Move.X) << Sticks | Byte(c.Move.Y) << Sticks + 8 | Byte(c.Look.X) << Sticks + 16 | Byte(c.Look.Y) << Sticks + 24;
        }

        public static Command Unpack(ulong bits)
        {
            static float Axis(ulong value) => Math.Max((sbyte)(byte)value / 127f, -1);
            uint flags = (uint)(bits >> Flags) & 255;
            return new Command
            {
                Action = (Act)Math.Min((int)(bits & 15), (int)Act.Support),
                Trick = (Trick)Math.Min((int)(bits >> 4 & 15), (int)Trick.Knock),
                Style = (Style)Math.Min((int)(bits >> Styled & 7), (int)Style.Ground),
                Assist = (Assist)Math.Min((int)(bits >> Assisted & 3), (int)Assist.Manual),
                Call = (Call)Math.Min((int)(bits >> Called & 15), (int)Call.Duty),
                Sprint = (flags & 1) != 0,
                Jockey = (flags & 2) != 0,
                Contain = (flags & 4) != 0,
                Press = (flags & 8) != 0,
                Rush = (flags & 16) != 0,
                GiveGo = (flags & 32) != 0,
                Pull = (flags & 64) != 0,
                Skip = (flags & 128) != 0,
                Power = (bits >> Powered & 127) / 127f,
                Move = new V(Axis(bits >> Sticks), Axis(bits >> Sticks + 8)),
                Look = new V(Axis(bits >> Sticks + 16), Axis(bits >> Sticks + 24))
            };
        }

        // What an opponent who has not been heard from is presumably doing: what he did last, except that a press is not repeated.
        public static ulong Held(ulong bits) => bits & ~(0xFFul | 15ul << Called | 128ul << Flags);
    }

    public enum Link : byte { Greeting, Playing, Refused, Lost, Desynced }

    // A match between two machines. Only commands travel. Each side plays on at once with a guess of what the other is doing;
    // when the real command arrives and differs, the match goes back to that tick and is played again up to the present.
    // The host is the home side and sends the setup, on which the two have agreed before (see Room).
    public sealed class Netplay
    {
        // Raise this whenever the simulation or a packet changes: two versions cannot play each other.
        public const int Protocol = 11;
        // Local commands take effect a little later, which hides most of the way to the opponent without being felt.
        public const int Delay = 4;
        // The furthest the present may run ahead of what both sides know. Beyond it the match waits.
        public const int Horizon = 48;
        const int Ring = 256, Patience = 720;
        // Ticks from one comparison of checksums to the next.
        public const int Audit = 120;
        internal const byte Hello = 1, Ready = 2, Input = 3, Bye = 4, Refuse = 5, Differ = 7;

        readonly IChannel channel;
        readonly byte[] packet = new byte[1170];
        // Commands by tick, this side's and the other's, and the guesses the present was played with.
        readonly ulong[] mine = new ulong[Ring], theirs = new ulong[Ring], guessed = new ulong[Ring];
        // Everything that was settled: both commands of each tick, and the checksum after every Audit ticks.
        List<(ulong Home, ulong Away)> commands = [];
        List<uint> audits = [];
        MatchSetup setup;
        Match? truth;
        // The latest tick played, played with both real commands, received without a gap from the other side, and received there.
        int now, settled, heard, acknowledged;
        int silent, polls, waited, latest;
        // How far ahead of the other's last word each side is, averaged so that a late packet does not pass for a slow clock, and the ticks
        // from sending a command to hearing that it has arrived.
        float lead, theirLead, trip;
        // A press made in a tick that did not pass. It counts in the next one.
        Command missed;
        // What the bench has called and has not been sent yet, in its order. A call may say what it means by Power, as a kick does: then the two take turns.
        readonly Queue<(Call Call, float Power)> calls = new(16);
        // The tick in which the latest of them is obeyed.
        int called;

        // The host gives the setup, and the guest waits for it.
        public Netplay(IChannel channel, MatchSetup? host = null)
        {
            this.channel = channel;
            Team = host.HasValue ? 0 : 1;
            if (host.HasValue) Begin(host.Value);
        }

        public int Team { get; }
        public Link Link { get; private set; }
        public MatchSetup Setup => setup;
        // The match to show and steer. The object stays the same however often it goes back.
        public Match? World { get; private set; }
        // The same match as far as both sides know it: ask here before announcing a goal, a card or a result.
        public Match? Settled => truth;
        // For whoever keeps a record of the World: it has gone back to this tick, and it has played one, for the first time or again.
        // Going back and playing up to the present again happen within one Advance.
        public Action<int>? Returned;
        public Action<Command?, Command?>? Played;
        // What is needed to find out why the two came apart. Only a match that is Desynced has it.
        public Recording? Evidence { get; private set; }
        // After the last whistle: the other side is back in the room and wants to play again.
        public bool Invited { get; private set; }
        public int Ahead => now - settled;
        // Whether the World has obeyed everything that this side's bench has called.
        public bool Obeyed => calls.Count == 0 && now >= called;
        // Whether the match stands still because nothing has been heard from the other side for too long.
        public bool Waiting => Link == Link.Playing && Ahead >= Horizon;
        // Seconds since the last word from the other side, and seconds for a command to get there and be confirmed.
        public float Silence => silent * MathGame.Dt;
        public float Trip => trip * MathGame.Dt;
        public int Rollbacks { get; private set; }
        public int Replayed { get; private set; }

        void Begin(MatchSetup agreed)
        {
            setup = agreed;
            truth = agreed.Kickoff();
            World = agreed.Kickoff();
            // Room for both halves with stoppages, so that nothing has to grow during the match.
            commands = new(agreed.HalfSeconds * 3 * 120);
            audits = new(commands.Capacity / Audit);
        }

        // Call once for each tick of real time. Returns whether the match moved on: not while greeting, nor for the odd
        // tick in which it waits for the other side.
        public bool Advance(in Command local)
        {
            polls++;
            if (Link is Link.Refused) return false;
            while (Link != Link.Lost && channel.Receive(packet) is int length and > 0) Read(packet.AsSpan(0, length));
            if (Link is Link.Greeting && polls % 12 == 1) Greet();
            if (World == null || Link == Link.Refused) return false;
            if (Link is Link.Greeting or Link.Playing && ++silent > Patience) Link = Link.Lost;
            if (Link == Link.Greeting) return false;
            if (Link == Link.Desynced) return false;
            if (Link == Link.Lost)
            {
                // The computer takes over for whoever has gone. What was only presumed of him now counts.
                while (settled < now) Play(truth!, mine[++settled % Ring], guessed[settled % Ring]);
                settled = ++now;
                Store(mine, now + Delay, Wire.Pack(Take(Gather(local))));
                Play(truth!, mine[now % Ring], null);
                Play(World, mine[now % Ring], null);
                return true;
            }
            Settle();
            var command = Gather(local);
            if (Ahead >= Horizon || Early()) { missed = command; Tell(); return false; }
            now++;
            Store(mine, now + Delay, Wire.Pack(Take(command)));
            ulong guess = heard >= now ? theirs[now % Ring] : Wire.Held(theirs[heard % Ring]);
            guessed[now % Ring] = guess;
            Play(World, mine[now % Ring], guess);
            if (now % 2 == 0) Tell();
            return true;
        }

        // What is pressed now, together with what was pressed in ticks that did not pass. Calls wait in a queue of their own.
        Command Gather(Command command)
        {
            if (command.Call != Call.None) calls.Enqueue((command.Call, command.Power));
            command.Call = Call.None;
            if (command.Action == Act.None && missed.Action != Act.None) (command.Action, command.Power, command.Style) = (missed.Action, missed.Power, missed.Style);
            if (command.Trick == Trick.None && missed.Trick != Trick.None) (command.Trick, command.Look) = (missed.Trick, missed.Look);
            command.Skip |= missed.Skip;
            return command;
        }

        // The tick passes: the next call goes with it, unless a kick needs the Power that says what the call means.
        Command Take(Command command)
        {
            missed = default;
            if (!calls.TryPeek(out var next) || next.Call >= Call.Form && command.Action != Act.None) return command;
            calls.Dequeue();
            command.Call = next.Call;
            if (next.Call >= Call.Form) command.Power = next.Power;
            called = now + Delay;
            return command;
        }

        // Tell the other side at once instead of leaving it to wait in vain.
        public void Leave()
        {
            Span<byte> bye = [Bye];
            for (int i = 0; i < 3; i++) channel.Send(bye);
            Link = Link.Lost;
        }

        void Play(Match m, ulong own, ulong? other)
        {
            Command? a = Wire.Unpack(own), b = other.HasValue ? Wire.Unpack(other.Value) : null;
            if (Team == 1) (a, b) = (b, a);
            m.Step(a, b);
            if (m == World) Played?.Invoke(a, b);
        }

        static void Store(ulong[] ring, int tick, ulong bits) => ring[tick % Ring] = bits;

        // Play the known part for good. If a guess in it was wrong, go back to the tick before and play everything since then again.
        void Settle()
        {
            int known = Math.Min(now, heard), right = settled;
            while (right < known && guessed[(right + 1) % Ring] == theirs[(right + 1) % Ring]) right++;
            Confirm(right);
            if (right == known) return;
            Rollbacks++;
            World!.Restore(truth!);
            Returned?.Invoke(right);
            Confirm(known);
            for (int tick = right + 1; tick <= now; tick++)
            {
                guessed[tick % Ring] = tick <= heard ? theirs[tick % Ring] : Wire.Held(theirs[heard % Ring]);
                Play(World, mine[tick % Ring], guessed[tick % Ring]);
                Replayed++;
            }
        }

        void Confirm(int until)
        {
            while (settled < until)
            {
                settled++;
                ulong own = mine[settled % Ring], other = theirs[settled % Ring];
                Play(truth!, own, other);
                commands.Add(Team == 0 ? (own, other) : (other, own));
                if (settled % Audit == 0) audits.Add(truth!.Checksum());
            }
        }

        // Whichever side runs ahead gives way, at most one tick in ten, until both guess equally far.
        bool Early()
        {
            if (lead - theirLead < 3 || polls - waited < 10) return false;
            waited = polls;
            return true;
        }

        void Greet()
        {
            var w = packet.AsSpan();
            BinaryPrimitives.WriteInt32LittleEndian(w[1..], Protocol);
            if (Team == 1)
            {
                if (World == null) return;
                w[0] = Ready;
                channel.Send(w[..5]);
                return;
            }
            w[0] = Hello;
            BinaryPrimitives.WriteUInt32LittleEndian(w[5..], setup.Seed);
            BinaryPrimitives.WriteInt32LittleEndian(w[9..], setup.HalfSeconds);
            w[13] = (byte)(setup.Knockout ? 1 : 0);
            w[14] = (byte)setup.HomeLevel;
            w[15] = (byte)setup.AwayLevel;
            setup.Home.Write(w[16..]);
            setup.Away.Write(w[(16 + Lineup.Size)..]);
            channel.Send(w[..HelloSize]);
        }

        // All commands the other side has not confirmed, newest last, with what it needs to keep time and to compare notes.
        void Tell()
        {
            var w = packet.AsSpan();
            int last = now + Delay, first = Math.Max(1, Math.Max(acknowledged + 1, last - 100)), audit = settled / Audit;
            w[0] = Input;
            BinaryPrimitives.WriteInt32LittleEndian(w[1..], first);
            BinaryPrimitives.WriteInt32LittleEndian(w[5..], heard);
            BinaryPrimitives.WriteInt32LittleEndian(w[9..], now);
            BinaryPrimitives.WriteInt32LittleEndian(w[13..], audit);
            BinaryPrimitives.WriteUInt32LittleEndian(w[17..], audit > 0 ? audits[audit - 1] : 0);
            w[21] = (byte)(sbyte)Math.Clamp(lead * 2, -100, 100);
            w[22] = (byte)(last - first + 1);
            int at = 23;
            for (int tick = first; tick <= last; tick++, at += Wire.Size)
                BinaryPrimitives.WriteUInt64LittleEndian(w[at..], mine[tick % Ring]);
            channel.Send(w[..at]);
        }

        const int HelloSize = 16 + 2 * Lineup.Size;

        // Nothing in a packet is trusted: a malformed one is dropped, and players better than this copy of the game knows them
        // are refused.
        internal void Read(ReadOnlySpan<byte> r)
        {
            switch (r[0])
            {
                case Hello when Team == 1 && Link == Link.Greeting && r.Length >= 5:
                    if (BinaryPrimitives.ReadInt32LittleEndian(r[1..]) != Protocol) { Turn(); return; }
                    if (World != null || r.Length != HelloSize) return;
                    Lineup? home = Lineup.Read(r[16..]), away = Lineup.Read(r[(16 + Lineup.Size)..]);
                    int half = BinaryPrimitives.ReadInt32LittleEndian(r[9..]);
                    if (half is < 60 or > 3600 || home == null || away == null || r[14] > 3 || r[15] > 3) return;
                    if (!home.Official || !away.Official ) { Turn(); return; }
                    Begin(new MatchSetup(BinaryPrimitives.ReadUInt32LittleEndian(r[5..]), home, away, half, r[13] == 1, r[14], r[15]));
                    polls = 0;
                    return;
                case Ready when Team == 0 && Link == Link.Greeting && r.Length == 5:
                    if (BinaryPrimitives.ReadInt32LittleEndian(r[1..]) != Protocol) { Turn(); return; }
                    Link = Link.Playing;
                    return;
                case Bye when World != null && Link is Link.Greeting or Link.Playing:
                    Link = Link.Lost;
                    return;
                case Refuse when Link == Link.Greeting:
                    Link = Link.Refused;
                    return;
                case Differ when World != null && Link == Link.Playing && r.Length == 9:
                    // The other side has noticed it first.
                    int seen = BinaryPrimitives.ReadInt32LittleEndian(r[1..]);
                    if (seen > 0 && Math.Abs(seen - settled / Audit) < 8) Part(seen, BinaryPrimitives.ReadUInt32LittleEndian(r[5..]));
                    return;
                case Room.Here when truth?.State == Phase.Finished:
                    // There he sends no more commands.
                    Invited = true;
                    silent = 0;
                    return;
                case Input when World != null && Link is Link.Greeting or Link.Playing:
                    Hear(r);
                    return;
            }
        }

        void Turn()
        {
            TurnAway(channel);
            Link = Link.Refused;
        }

        internal static void TurnAway(IChannel channel)
        {
            Span<byte> no = [Refuse];
            for (int i = 0; i < 3; i++) channel.Send(no);
        }

        void Hear(ReadOnlySpan<byte> r)
        {
            if (r.Length < 23 || r.Length != 23 + r[22] * Wire.Size) return;
            int first = BinaryPrimitives.ReadInt32LittleEndian(r[1..]), ack = BinaryPrimitives.ReadInt32LittleEndian(r[5..]),
                tick = BinaryPrimitives.ReadInt32LittleEndian(r[9..]), audit = BinaryPrimitives.ReadInt32LittleEndian(r[13..]);
            // The last command is always Delay ahead of the sender's present: whoever says otherwise only wants to upset the clock.
            if (first < 1 || ack > now + Delay || first > heard + 1 || tick != first + r[22] - 1 - Delay) return;
            // The guest hears the host play and starts too.
            Link = Link.Playing;
            silent = 0;
            if (ack > acknowledged)
            {
                float way = now + Delay - ack;
                trip = acknowledged == 0 ? way : trip + (way - trip) * .05f;
                acknowledged = ack;
            }
            for (int i = 0; i < r[22]; i++)
            {
                int at = first + i;
                if (at != heard + 1 || at > settled + Ring / 2) continue;
                Store(theirs, at, BinaryPrimitives.ReadUInt64LittleEndian(r[(23 + i * Wire.Size)..]));
                heard = at;
            }
            if (tick > latest) (latest, lead, theirLead) = (tick, lead + (now - tick - lead) * .05f, (sbyte)r[21] * .5f);
            uint sum = BinaryPrimitives.ReadUInt32LittleEndian(r[17..]);
            if (audit <= 0 || audit > audits.Count || audits[audit - 1] == sum) return;
            Span<byte> differ = stackalloc byte[9];
            differ[0] = Differ;
            BinaryPrimitives.WriteInt32LittleEndian(differ[1..], audit);
            BinaryPrimitives.WriteUInt32LittleEndian(differ[5..], audits[audit - 1]);
            for (int i = 0; i < 3; i++) channel.Send(differ);
            Part(audit, sum);
        }

        // The two machines no longer play the same match. That must never happen, so everything is kept that can explain it.
        void Part(int audit, uint sum)
        {
            Link = Link.Desynced;
            Evidence = new Recording { Setup = setup, Team = Team, Commands = commands, Checksums = audits, Tick = audit * Audit, Theirs = sum };
        }
    }
}
