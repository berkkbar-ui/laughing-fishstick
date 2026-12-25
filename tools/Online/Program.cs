using System.Buffers.Binary;
using System.Diagnostics;
using FootballSim;
using FootballSim.Online;

// One of two players at Epic Online Services, each on a machine of his own. The keys come from the environment and are never printed.
//   Online keys                    whether all five are there
//   Online check host|guest CODE   sign in, share a lobby, send each other data
string[] missing = Keys.Missing;
if (args is ["keys"])
{
    Console.WriteLine(missing.Length == 0 ? "PASS the five EOS keys exist and are not empty" : $"FAIL missing or empty: {string.Join(", ", missing)}");
    return missing.Length == 0 ? 0 : 1;
}
if (args is not ["check", "host" or "guest", _] || missing.Length > 0)
{
    Console.WriteLine(missing.Length > 0 ? $"FAIL missing or empty: {string.Join(", ", missing)}" : "Online keys | Online check host|guest CODE");
    return 1;
}

bool host = args[1] == "host";
var clock = Stopwatch.StartNew();
var keys = Keys.FromEnvironment();
EpicPlayer player;
try
{
    player = new EpicPlayer(keys, host ? "Host" : "Guest", Path.Combine(Path.GetTempPath(), "kickoff-epic"), line => Console.WriteLine($"     Epic: {line}"));
}
catch (Exception e)
{
    Console.WriteLine($"FAIL start: {keys.Clean(e.Message)}");
    return 1;
}
using (player)
{
    player.SignIn();
    if (!Until(() => player.Stage == Stage.Ready, 60)) return Failed("sign in to Epic with a device ID");
    Passed("signed in to Epic with a device ID");

    if (host)
    {
        player.Open(args[2]);
        if (!Until(() => player.Stage is Stage.Waiting or Stage.Together, 60)) return Failed("create a lobby");
        Passed("created a lobby");
        // The other machine may still be installing.
        if (!Until(() => player.Stage == Stage.Together, 600)) return Failed("nobody joined the lobby");
        Passed("the other player joined the lobby");
    }
    else
    {
        for (double end = clock.Elapsed.TotalSeconds + 600; player.Stage != Stage.Together;)
        {
            player.Join(args[2]);
            Until(() => player.Stage is Stage.Together or Stage.Ready, 60);
            if (player.Stage == Stage.Failed || clock.Elapsed.TotalSeconds > end) return Failed("find and join the lobby");
            if (player.Stage != Stage.Together) Until(() => false, 3);
        }
        Passed("found the lobby by its code and joined it");
    }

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
}
return 0;

bool Until(Func<bool> ready, double seconds)
{
    for (double end = clock.Elapsed.TotalSeconds + seconds; clock.Elapsed.TotalSeconds < end; Thread.Sleep(2))
    {
        player.Tick();
        if (ready()) return true;
        if (player.Stage == Stage.Failed) return false;
    }
    return false;
}
void Passed(string what) => Console.WriteLine($"PASS {(host ? "host" : "guest")}: {what} ({clock.Elapsed.TotalSeconds:F1} s)");
int Failed(string what)
{
    Console.WriteLine($"FAIL {(host ? "host" : "guest")}: {what}. Stage {player.Stage}. {player.Trouble}");
    return 1;
}
