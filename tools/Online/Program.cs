using System.Buffers.Binary;
using System.Diagnostics;
using FootballSim;
using FootballSim.Online;

// One of two players at Epic Online Services, each on a machine of his own. The keys come from the environment and are never printed.
//   Online keys                             whether all five are there
//   Online check host|guest CODE            sign in, share a lobby, send each other data, and call matches off before the service has answered
//   Online play host|guest CODE MATCHES     whole matches with halves of three minutes at four times their speed. Every fourth one is on a poor
//                                           line at normal speed: a tenth of the packets lost and the others 40 to 100 ms late. In the end the
//                                           guest vanishes from a match without a word, and the host plays it to the end
string[] missing = Keys.Missing;
if (args is ["keys"])
{
    Console.WriteLine(missing.Length == 0 ? "PASS the five EOS keys exist and are not empty" : $"FAIL missing or empty: {string.Join(", ", missing)}");
    return missing.Length == 0 ? 0 : 1;
}
int matches = args is ["play", _, _, var count] ? int.Parse(count) : 0;
if (args is not ["check", "host" or "guest", _] and not ["play", "host" or "guest", _, _] || missing.Length > 0)
{
    Console.WriteLine(missing.Length > 0 ? $"FAIL missing or empty: {string.Join(", ", missing)}" : "Online keys | Online check host|guest CODE | Online play host|guest CODE MATCHES");
    return 1;
}

bool host = args[1] == "host";
var clock = Stopwatch.StartNew();
var keys = Keys.FromEnvironment();
Lobby player;
try
{
    player = new Lobby(new EpicPlayer(keys, host ? "Host" : "Guest", Path.Combine(Path.GetTempPath(), "kickoff-epic"), line => Console.WriteLine($"     Epic: {line}")));
}
catch (Exception e)
{
    Console.WriteLine($"FAIL start: {keys.Clean(e.Message)}");
    return 1;
}
using (player)
{
    player.SignIn();
    if (!Until(() => player.Stage == LobbyStage.Ready, 60)) return Failed("sign in to Epic with a device ID");
    Passed("signed in to Epic with a device ID");

    // Nobody may find this one: the guest looks for it at the end.
    string off = args[2] + "-off";
    if (host)
    {
        player.Open(off);
        player.Leave();
        player.Open(args[2]);
        if (!Until(() => player.Stage is LobbyStage.Waiting or LobbyStage.Together, 60)) return Failed("create a lobby");
        Passed("created a lobby");
        // The other machine may still be installing.
        if (!Until(() => player.Stage == LobbyStage.Together, 600)) return Failed("nobody joined the lobby");
        Passed("the other player joined the lobby");
    }
    else
    {
        for (double end = clock.Elapsed.TotalSeconds + 600; player.Stage != LobbyStage.Together;)
        {
            player.Join(args[2]);
            Until(() => player.Stage is LobbyStage.Together or LobbyStage.Ready, 60);
            if (player.Stage == LobbyStage.Failed || clock.Elapsed.TotalSeconds > end) return Failed("find and join the lobby");
            if (player.Stage != LobbyStage.Together) Until(() => false, 3);
        }
        Passed("found the lobby by its code and joined it");
    }

    if (matches > 0) return Play() ? 0 : 1;

    // Numbered packets of the size of a match's, 60 a second for ten seconds. Each side answers those of the other.
    const int Count = 600;
    var line = player.Channel!;
    byte[] packet = new byte[200], buffer = new byte[1170];
    var left = new double[Count];
    int heard = 0, answered = 0, next = 0;
    double way = 0, last = clock.Elapsed.TotalSeconds, begun = -1;
    bool done = Until(() =>
    {
        double now = clock.Elapsed.TotalSeconds;
        for (int length; (length = line.Receive(buffer)) > 0;)
        {
            last = now;
            int number = BinaryPrimitives.ReadInt32LittleEndian(buffer.AsSpan(1));
            if (length != packet.Length || number is < -1 or >= Count) continue;
            if (begun < 0) begun = now;
            if (number < 0) continue;
            if (buffer[0] == 1) { heard++; buffer[0] = 2; line.Send(buffer.AsSpan(0, length)); }
            else { answered++; way += now - left[number]; }
        }
        // Knock until the other side is there, then begin.
        if (begun < 0) { if (now - last > .2) { last = now; Send(1, -1); } return false; }
        while (next < Count && now - begun > next / 60.0) { left[next] = now; Send(1, next++); }
        return next == Count && now - begun > Count / 60.0 + 4;
    }, 90);
    void Send(byte kind, int number)
    {
        packet[0] = kind;
        BinaryPrimitives.WriteInt32LittleEndian(packet.AsSpan(1), number);
        line.Send(packet);
    }
    if (!done || answered < Count * .8 || heard < Count * .8) return Failed($"send data: {heard} of {Count} packets came in, {answered} of {Count} were answered");
    Passed($"sent and received data over P2P: {heard} of {Count} packets came in, {answered} of {Count} were answered, {way / answered * 1000:F0} ms there and back");
    Until(() => false, 2);

    if (host)
    {
        // He goes, thinks better of coming back twice, and then does come and says so.
        if (!Until(() => player.Alone, 60)) return Failed("notice that the other has gone");
        bool back = Until(() =>
        {
            while (player.Channel!.Receive(buffer) > 0) if (buffer[0] == 3) return true;
            return false;
        }, 120);
        if (!back) return Failed("hear from the other after he came back");
        Passed("the other player went, came back and was heard");
        Until(() => false, 2);
        return 0;
    }
    player.Leave();
    Until(() => false, 3);
    player.Join(off);
    Until(() => player.Stage != LobbyStage.Searching, 60);
    if (player.Stage != LobbyStage.Ready) return Failed("a match that was called off can still be found");
    Passed("a match called off before Epic had answered cannot be found");
    foreach (var stage in new[] { LobbyStage.Searching, LobbyStage.Joining })
    {
        player.Join(args[2]);
        if (!Until(() => player.Stage == stage, 60)) return Failed($"get as far as {stage}");
        player.Leave();
        bool late = Until(() => player.Stage != LobbyStage.Ready || player.Channel != null, 6);
        if (late) return Failed($"stay away after calling it off while {stage}");
        Passed($"called off while {stage}, and nothing came of it");
    }
    player.Join(args[2]);
    if (!Until(() => player.Stage == LobbyStage.Together, 60)) return Failed("find room in the lobby again");
    Passed("there is room in the lobby again");
    line = player.Channel!;
    for (int i = 0; i < 20; i++) { Send(3, i); Until(() => false, .1); }
}
return 0;

// Both sides press buttons at random. Netplay itself compares the two matches once a second and stops when they differ.
bool Play()
{
    var hands = new Monkey(host ? 1 : 2);
    for (int number = 1; number <= matches + 1; number++)
    {
        bool poor = number % 4 == 0, last = number > matches;
        IChannel line = poor ? new Poor(player.Channel!, clock, number) : player.Channel!;
        // Both change their minds a few times before each is ready.
        var room = new Room(line, host, Lineup.Of(number % 4), 180, (uint)number);
        for (int change = 0; change < 5; change++)
        {
            room.Say(change % 2 == 1);
            room.Choose(Lineup.Of((number + change) % 4).Swap(1 + change, 9 - change), 180);
            Until(() => { room.Tick(); return room.Match != null; }, .3);
        }
        room.Say(true);
        if (!Until(() => { room.Tick(); return room.Match != null || room.Refused; }, 120) || room.Match is not Netplay match) return Failed($"agree on match {number}, silent for {room.Silence:F0} s") == 0;
        double begun = clock.Elapsed.TotalSeconds, pace = 120 * (poor ? 1 : 4), trip = 0;
        long due = 0;
        int waits = 0, after = 0;
        // A few seconds longer than the match, so that the other side hears of its end too.
        bool done = Until(() =>
        {
            for (; due < (clock.Elapsed.TotalSeconds - begun) * pace; due++)
            {
                if (!match.Advance(hands.Next()) && match.Link == Link.Playing) waits++;
                trip = Math.Max(trip, match.Trip);
                if (match.Link is Link.Desynced or Link.Refused || match.Link == Link.Lost && !last) return true;
                if (last && !host && match.World?.Tick > 6000) return true;
                if (match.Settled?.State == Phase.Finished && ++after > 1000) return true;
            }
            return false;
        }, 1500);
        var end = match.Settled;
        string what = $"match {number}{(poor ? " on a poor line" : "")}: {end?.Teams[0].Goals} - {end?.Teams[1].Goals}, checksum {end?.Checksum():x8} at tick {end?.Tick}, {match.Rollbacks} corrections of {match.Replayed / Math.Max(1.0, match.Rollbacks):F1} ticks, "
            + $"at most {trip * 1000 * 120 / pace:F0} ms there and back, stood still for {waits / 120.0:F1} s";
        if (last)
        {
            if (!host)
            {
                if (!done || match.Link != Link.Playing) return Failed($"vanish in the middle of a match: {match.Link}, {what}") == 0;
                Console.WriteLine($"     vanishes at tick {match.World?.Tick}");
                // Silent for long enough that the other gives him up. Then he closes Epic's service, which may crash if the program ends under it.
                Thread.Sleep(40000);
                return true;
            }
            if (!done || match.Link != Link.Lost || end?.State != Phase.Finished) return Failed($"play on when the other has vanished: {match.Link}, {what}") == 0;
            Passed($"played on against the computer when the other had vanished, to the end: {what}");
            return true;
        }
        if (match.Evidence is Recording evidence)
        {
            string file = $"desync-{args[1]}-{number}.match";
            evidence.Save(file);
            Console.WriteLine($"     the two came apart by tick {evidence.Tick}: Lab -- replay {file}");
        }
        if (!done || match.Link != Link.Playing || end?.State != Phase.Finished) return Failed($"{match.Link}, {what}") == 0;
        Passed(what);
    }
    return true;
}

bool Until(Func<bool> ready, double seconds)
{
    for (double end = clock.Elapsed.TotalSeconds + seconds; clock.Elapsed.TotalSeconds < end; Thread.Sleep(2))
    {
        player.Tick();
        if (ready()) return true;
        if (player.Stage == LobbyStage.Failed) return false;
    }
    return false;
}
void Passed(string what) => Console.WriteLine($"PASS {(host ? "host" : "guest")}: {what} ({clock.Elapsed.TotalSeconds:F1} s)");
int Failed(string what)
{
    Console.WriteLine($"FAIL {(host ? "host" : "guest")}: {what}. Stage {player.Stage}. {player.Trouble}");
    return 1;
}

// Loses a tenth of what goes out and holds the rest back for 40 to 100 ms.
sealed class Poor(IChannel line, Stopwatch clock, int seed) : IChannel
{
    private readonly Random dice = new(seed);
    private readonly PriorityQueue<byte[], double> way = new();

    public void Send(ReadOnlySpan<byte> packet)
    {
        if (dice.NextDouble() > .1) way.Enqueue(packet.ToArray(), clock.Elapsed.TotalSeconds + .04 + dice.NextDouble() * .06);
        while (way.TryPeek(out _, out double due) && due <= clock.Elapsed.TotalSeconds) line.Send(way.Dequeue());
    }

    public int Receive(Span<byte> buffer) => line.Receive(buffer);
}
