using FootballSim;
public static class Trace
{
    public static bool verbose;
    public static void Own(int from, int count)
    {
        for (int sd = from; sd < from + count; sd++)
        {
            var m = new Match((uint)sd, halfSeconds: 180);
            var hist = new Queue<string>();
            while (m.State != Phase.Finished && m.Period < 2)
            {
                int g = m.Teams[0].Goals + m.Teams[1].Goals;
                m.Step();
                var l = m.Players[m.Last];
                hist.Enqueue($"t{m.Tick} last {m.Last} ({l.Contact}) carrier {m.Carrier} ball ({m.Ball.P.X:F1},{m.Ball.P.Y:F1}) v ({m.Ball.Velocity.X:F1},{m.Ball.Velocity.Y:F1}) lastP ({l.P.X:F1},{l.P.Y:F1}) face ({l.Face.X:F2},{l.Face.Y:F2}) touchK {l.TouchKind} touchT {m.Tick - l.TouchTick} kick {l.KickKind} hold {l.Holding} keeper {m.Players[11*(l.Team)].P.X:F1}");
                if (hist.Count > 40) hist.Dequeue();
                if (m.Teams[0].Goals + m.Teams[1].Goals > g && m.OwnGoal)
                {
                    Console.WriteLine($"OWN GOAL seed {sd} dir of team {l.Team} = {m.Direction(l.Team)}");
                    foreach (var h in hist.Where((x, i) => i % 3 == 0)) Console.WriteLine(h);
                    return;
                }
            }
        }
    }
    public static void Run(uint seed, int ticks, int every)
    {
        var m = new Match(seed, halfSeconds: 180);
        if (Environment.GetEnvironmentVariable("DECISIONS") == "1") Match.Log = s => Console.WriteLine(s);
        int lastAttempts = 0, lastShots = 0;
        var phases = new Dictionary<string, int>();
        var path = Environment.GetEnvironmentVariable("DUMP");
        using var dump = path != null ? new StreamWriter(path) : null;
        for (int i = 0; i < ticks && m.State != Phase.Finished; i++)
        {
            m.Step();
            string k = m.State + (m.Carrier >= 0 ? (m.Players[m.Carrier].Holding ? "/hold" : m.Players[m.Carrier].Kicking(m.Tick) ? "/kick" : "/carry") : "/loose");
            phases[k] = phases.GetValueOrDefault(k) + 1;
            int att = m.Teams[0].Attempts + m.Teams[1].Attempts, sh = m.Teams[0].Shots + m.Teams[1].Shots;
            if (i % every == 0 || att != lastAttempts || sh != lastShots)
            {
                var c = m.Carrier >= 0 ? m.Players[m.Carrier] : null;
                Console.WriteLine($"t{m.Tick} {m.State} carrier {m.Carrier} last {m.Last} recv {m.Receiver} ball ({m.Ball.P.X:F1},{m.Ball.P.Y:F1},{m.Ball.H:F2}) v {m.Ball.Velocity.Length():F1}" +
                    (c != null ? $" c@({c.P.X:F1},{c.P.Y:F1}) v{c.Velocity.Length():F1} dec {c.Decision - m.Tick} kick {c.KickKind} plan {c.PlanAct}->{c.PlanTarget}" : "") +
                    (att != lastAttempts ? " PASS" : "") + (sh != lastShots ? " SHOT" : ""));
            }
            if (dump != null && i % 30 == 0 && m.State == Phase.Play)
                dump.WriteLine($"{m.Tick},{m.Ball.P.X:F2},{m.Ball.P.Y:F2},{m.Carrier},{m.Direction(0)}," + string.Join(",", m.Players.Select(q => $"{q.P.X:F2},{q.P.Y:F2},{(q.RunUntil > m.Tick ? 1 : 0)}")));
            if (verbose && m.Carrier < 0 && i % 20 == 0)
            {
                var near = m.Players.OrderBy(q => System.Numerics.Vector2.Distance(q.P, m.Ball.P)).Take(3);
                Console.WriteLine("   near: " + string.Join("  ", near.Select(q => $"{q.Id} d{System.Numerics.Vector2.Distance(q.P, m.Ball.P):F2} cd{q.Cooldown} v{q.Velocity.Length():F1} tgt({q.Target.X:F1},{q.Target.Y:F1}) kick {q.KickKind} slide {q.Slide} int {q.IntentUntil - m.Tick}")));
            }
            lastAttempts = att; lastShots = sh;
        }
        foreach (var kv in phases.OrderByDescending(k => k.Value)) Console.WriteLine($"{kv.Key}: {kv.Value}");
    }
}
