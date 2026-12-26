// Measures CPU-versus-CPU matches in normal time, several at once.
//   dotnet run -c Release --project tools/Lab -- play [GAMES] [HALF SECONDS] [HOME LEVEL] [AWAY LEVEL] [FIRST SEED]
//   dotnet run -c Release --project tools/Lab -- clubs [GAMES] [HALF SECONDS]     every pairing of clubs, and how each club plays
//   dotnet run -c Release --project tools/Lab -- rated HIGHER LOWER [GAMES] [HALF SECONDS]     the same clubs with everyone rated so
//   dotnet run -c Release --project tools/Lab -- passes [MATCHES] [DEGREES]     who gets a pass that somebody with a stick points roughly at a man
//   dotnet run -c Release --project tools/Lab -- players          every player's main stats and overalls
//   dotnet run -c Release --project tools/Lab -- trace SEED TICKS     every CPU decision, missed kick and incident
//   dotnet run -c Release --project tools/Lab -- speed                cost of a tick and of a snapshot
//   dotnet run -c Release --project tools/Lab -- replay FILE          an online match that came apart (desync-*.match), and who went wrong
using System.Diagnostics;
using FootballSim;

int Arg(int i, int otherwise) => args.Length > i ? int.Parse(args[i]) : otherwise;
switch (args.Length > 0 ? args[0] : "play")
{
    case "trace":
        var traced = new Match((uint)Arg(1, 1), halfSeconds: 180);
        traced.Log = Console.WriteLine;
        traced.Happened += e => Console.WriteLine($"t{e.Tick} == {e.Kind} by {e.Player} {(e.Other >= 0 ? "on " + e.Other : "")}");
        for (int i = 0; i < Arg(2, 4000) && traced.State != Phase.Finished; i++) traced.Step();
        break;
    case "clubs":
        Clubs(Arg(1, 400), Arg(2, 240));
        break;
    case "rated":
        Rated(Arg(1, 85), Arg(2, 75), Arg(3, 400), Arg(4, 240));
        break;
    case "passes":
        Passes.Run(Arg(1, 40), Arg(2, 10));
        break;
    case "players":
        Players();
        break;
    case "replay":
        Replay(Recording.Load(args[1]));
        break;
    case "speed":
        Speed();
        break;
    default:
        Play(Arg(1, 60), Arg(2, 180), Arg(3, 2), Arg(4, 2), Arg(5, 1));
        break;
}

static void Replay(Recording r)
{
    Console.WriteLine($"Recorded by the {(r.Team == 0 ? "home" : "away")} side on {r.Machine}, protocol {r.Protocol}");
    Console.WriteLine($"Seed {r.Setup.Seed}, {Squads.Clubs[r.Setup.Home.Club].Name} against {Squads.Clubs[r.Setup.Away.Club].Name}, levels {r.Setup.HomeLevel} and {r.Setup.AwayLevel}, halves of {r.Setup.HalfSeconds} s, {r.Commands.Count} ticks");
    if (r.Protocol != Netplay.Protocol) Console.WriteLine($"This is protocol {Netplay.Protocol}, which plays differently: check out the version that recorded it.");
    int first = 0;
    foreach (var m in r.Replay())
    {
        if (m.Tick % Netplay.Audit != 0) continue;
        uint here = m.Checksum(), ours = r.Checksums[m.Tick / Netplay.Audit - 1];
        if (here != ours && first == 0) first = m.Tick;
        if (m.Tick != r.Tick) continue;
        Console.WriteLine($"Tick {r.Tick}: {here:x8} here, {ours:x8} on the machine that recorded it, {r.Theirs:x8} on the other one");
        Console.WriteLine(here == ours ? "The other machine went wrong." : here == r.Theirs ? "The machine that recorded it went wrong." : "Neither agrees with this machine.");
    }
    Console.WriteLine(first == 0 ? "All checksums of the recording are the same here." : $"The recording departs from this machine between tick {first - Netplay.Audit} and tick {first}.");
}

static Match Finish(Match m)
{
    while (m.State != Phase.Finished) m.Step();
    return m;
}

static void Clubs(int games, int half)
{
    var clubs = Squads.Clubs;
    var styles = new Dictionary<string, double>[clubs.Length];
    for (int i = 0; i < styles.Length; i++) styles[i] = new();
    for (int a = 0; a < clubs.Length; a++)
        for (int b = a + 1; b < clubs.Length; b++)
        {
            int home = a, away = b;
            var played = Enumerable.Range(0, games).AsParallel().AsOrdered().Select(i =>
                Finish(new Match((uint)(i * 97 + 11), Lineup.Of(i % 2 == 0 ? home : away), Lineup.Of(i % 2 == 0 ? away : home), half, false))).ToArray();
            double[] goals = new double[2], xg = new double[2];
            for (int i = 0; i < games; i++)
                for (int t = 0; t < 2; t++)
                {
                    int side = (i + t) % 2, club = side == 0 ? a : b;
                    var s = played[i].Teams[t];
                    goals[side] += s.Goals;
                    xg[side] += s.Xg;
                    void Count(string what, double by) => styles[club][what] = styles[club].GetValueOrDefault(what) + by / (games * 3);
                    Count("goals", s.Goals); Count("shots", s.Shots); Count("passes", s.Attempts); Count("completed", s.Completed); Count("ball %", 100.0 * s.Possession / (played[i].Teams[0].Possession + played[i].Teams[1].Possession));
                    Count("crosses", s.Crosses); Count("headers", s.Headers); Count("through", s.Throughs); Count("runs", s.Runs); Count("long shots", s.LongShots); Count("moves", s.Dribbles);
                    Count("tackles", s.StandingTackles + s.Slides); Count("intercepted", s.Interceptions); Count("fouls", s.Fouls);
                }
            Console.WriteLine($"{clubs[a].Name} - {clubs[b].Name}: {goals[0]} - {goals[1]} goals, {goals[0] / (goals[0] + goals[1]):P1} for {clubs[a].Name}; xG {xg[0] / (xg[0] + xg[1]):P1}");
        }
    for (int c = 0; c < clubs.Length; c++)
        Console.WriteLine($"{clubs[c].Name,-8} {Lineup.Of(c).Rating}  " + string.Join("  ", styles[c].Select(s => $"{s.Key} {s.Value:0.##}")));
}

static void Rated(int higher, int lower, int games, int half)
{
    int clubs = Squads.Clubs.Length;
    double high = 0, low = 0;
    foreach (var m in Enumerable.Range(0, games).AsParallel().Select(i =>
    {
        // Every pairing of clubs, itself included, and every club as often on either side.
        int a = i / 2 % clubs, b = i / 2 / clubs % clubs;
        Lineup strong = Lineup.Of(a).Rated(higher), weak = Lineup.Of(b).Rated(lower);
        var m = Finish(new Match((uint)(i * 97 + 11), i % 2 == 0 ? strong : weak, i % 2 == 0 ? weak : strong, half, false));
        return (m.Teams[i % 2].Goals, m.Teams[1 - i % 2].Goals);
    })) (high, low) = (high + m.Item1, low + m.Item2);
    Console.WriteLine($"{games} games of 2 x {half} s: {higher} against {lower}: {high} - {low} goals, {high / (high + low):P1} for the better team");
}

static void Players()
{
    foreach (var club in Squads.Clubs)
    {
        var team = Lineup.Of(club.Index);
        Console.WriteLine($"{club.Name}, {club.Shape}, rated {team.Rating}");
        for (int i = 0; i < 11; i++)
        {
            var p = team.Players[i];
            var mains = Enumerable.Range(p.Keeper ? 6 : 0, 6).Select(k => $"{((Main)k).ToString()[..3]} {p.Of((Main)k)}");
            Console.WriteLine($"  {p.Number,2} {club.Names[p.Number - 1],-10} {p.Overall(),2} {p.Main,-3} {(p.Second == p.Main ? "" : $"{p.Second} {p.Overall(p.Second)}"),-7} {(p.Third == p.Main ? "" : $"{p.Third} {p.Overall(p.Third)}"),-7} plays {team.Position(i),-3} {team.Overall(i)}  {team.Roles[i],-12} {string.Join("  ", mains)}");
        }
    }
}

static void Speed()
{
    // Whole matches in a row, the first two to warm up.
    var matches = Enumerable.Range(5, 8).Select(seed => new Match((uint)seed, knockout: false)).ToArray();
    int ticks = 0;
    long before = 0;
    var clock = new Stopwatch();
    foreach (var played in matches)
    {
        if (played == matches[2]) { ticks = 0; before = GC.GetAllocatedBytesForCurrentThread(); clock.Start(); }
        for (; played.State != Phase.Finished; played.Step()) ticks++;
    }
    double step = clock.Elapsed.TotalMicroseconds / ticks;
    long bytes = GC.GetAllocatedBytesForCurrentThread() - before;
    var m = matches[0];
    clock.Restart();
    for (int i = 0; i < 20000; i++) m.Snapshot();
    Console.WriteLine($"step {step:F2} us, {bytes / (double)ticks:F2} bytes allocated; snapshot {clock.Elapsed.TotalMicroseconds / 20000:F2} us");
}

static void Play(int games, int half, int home, int away, int first)
{
    var total = new Tally();
    Parallel.For(0, games, () => new Tally(), (i, _, mine) => { mine.Game((uint)(first + i * 97), half, home, away); return mine; },
        mine => { lock (total) total.Add(mine); });
    total.Print(games, half, home, away);
}

// Sums over matches. Extra time is not counted.
sealed class Tally
{
    private readonly Dictionary<string, double> sums = new();
    private readonly List<int> goals = [];
    private void Count(string what, double by = 1) => sums[what] = sums.GetValueOrDefault(what) + by;

    public void Game(uint seed, int half, int home, int away)
    {
        var m = new Match(seed, Lineup.Of((int)(seed % 4)), Lineup.Of((int)(seed / 4 % 4)), half) { Level = { [0] = home, [1] = away } };
        m.Contacted += e =>
        {
            if (m.Period > 1) return;
            if (e.Save) Count(m.Players[e.Player].Slide > 0 ? "saves diving" : "saves standing");
            else if (e.Kind == Kick.Shot) Count("shots " + m.Players[e.Player].KickStyle);
        };
        // The last man on the ball before this tick: what a corner came off.
        var last = m.Players[0];
        m.Happened += e =>
        {
            if (m.Period > 1) return;
            Count("incident " + e.Kind);
            if (e.Kind == Moment.Corner) Count("corner off a " + last.Contact);
        };
        int holder = -1;
        bool ended = false;
        while (m.State != Phase.Finished && !ended)
        {
            last = m.Players[m.Last];
            m.Step();
            ended = m.Period == 1 && m.State == Phase.Interval;
            Count("ticks");
            if (m.State == Phase.Play) Count("ticks in play");
            if (m.Carrier < 0 || m.Players[m.Carrier].Team == holder) continue;
            holder = m.Players[m.Carrier].Team;
            Count("possessions");
        }
        goals.Add(m.Teams[0].Goals + m.Teams[1].Goals);
        for (int t = 0; t < 2; t++)
        {
            var s = m.Teams[t];
            string side = t == 0 ? "home " : "away ";
            Count(side + "goals", s.Goals); Count(side + "xg", s.Xg); Count(side + "shots", s.Shots);
            Count("goals", s.Goals); Count("xg", s.Xg); Count("shots", s.Shots); Count("on target", s.ShotsOnTarget);
            Count("in box", s.ShotsInBox); Count("shot metres", s.ShotDistance);
            Count("passes", s.Attempts); Count("completed", s.Completed);
            Count("crosses", s.Crosses); Count("through balls", s.Throughs); Count("give-and-go", s.GiveAndGo); Count("one-touch", s.OneTouch);
            Count("headers", s.Headers); Count("volleys", s.Volleys); Count("skill moves and knock-ons", s.Dribbles);
            Count("interceptions", s.Interceptions); Count("standing tackles", s.StandingTackles); Count("standing won", s.StandingWon);
            Count("slides", s.Slides); Count("slides won", s.SlidesWon); Count("fouls", s.Fouls); Count("saves", s.Saves);
            Count("catches", s.Catches); Count("parries", s.Parries); Count("missed kicks", s.Misses); Count("blocks", s.Blocks);
        }
    }

    public void Add(Tally other)
    {
        foreach (var (what, sum) in other.sums) Count(what, sum);
        goals.AddRange(other.goals);
    }

    public void Print(int games, int half, int home, int away)
    {
        double S(string what) => sums.GetValueOrDefault(what);
        double sd = Math.Sqrt(goals.Average(g => Math.Pow(g - goals.Average(), 2)));
        Console.WriteLine($"{games} games of 2 x {half} s, level {home} against {away}");
        Console.WriteLine($"goals {S("goals") / games:F2} (sd {sd:F2}, scoreless {goals.Count(g => g == 0)}, most {goals.Max()})   home {S("home goals")} - {S("away goals")} away   xG {S("home xg"):F1} - {S("away xg"):F1}");
        Console.WriteLine($"on target {S("on target") / S("shots"):P0}, in the box {S("in box") / S("shots"):P0}, mean {S("shot metres") / S("shots"):F1} m   passes completed {S("completed") / S("passes"):P1}   ball in play {S("ticks in play") / S("ticks"):P0}");
        Console.WriteLine("per game: " + string.Join("  ", sums.Where(s => !s.Key.StartsWith("home") && !s.Key.StartsWith("away") && s.Key is not ("shot metres" or "ticks" or "ticks in play"))
            .OrderBy(s => s.Key).Select(s => $"{s.Key} {s.Value / games:0.##}")));
    }
}
