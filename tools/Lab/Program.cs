// Measures CPU-versus-CPU matches in normal time, several at once.
//   dotnet run -c Release --project tools/Lab -- play [GAMES] [HALF SECONDS] [HOME LEVEL] [AWAY LEVEL] [FIRST SEED]
//   dotnet run -c Release --project tools/Lab -- trace SEED TICKS     every CPU decision, missed kick and incident
//   dotnet run -c Release --project tools/Lab -- speed                cost of a tick and of a snapshot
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
    case "speed":
        Speed();
        break;
    default:
        Play(Arg(1, 60), Arg(2, 180), Arg(3, 2), Arg(4, 2), Arg(5, 1));
        break;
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
        var m = new Match(seed, (Shape)(seed % 3), (Shape)(seed / 3 % 3), half) { Level = { [0] = home, [1] = away } };
        m.Contacted += e =>
        {
            if (m.Period > 1) return;
            if (e.Save) Count(m.Players[e.Player].Slide > 0 ? "saves diving" : "saves standing");
            else if (e.Kind == Kick.Shot) Count("shots " + m.Players[e.Player].KickStyle);
        };
        m.Happened += e => { if (m.Period < 2) Count("incident " + e.Kind); };
        int holder = -1;
        bool ended = false;
        while (m.State != Phase.Finished && !ended)
        {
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
