using FootballSim;
public static class Flow
{
    public static void Run(int from, int count)
    {
        var zone = new long[4]; long samples = 0;
        var ends = new Dictionary<string, int>();
        int possessions = 0;
        for (int sd = from; sd < from + count; sd++)
        {
            var m = new Match((uint)sd, halfSeconds: 180);
            int team = -1, shots0 = 0; bool deep = false; string lastAct = "";
            while (m.State != Phase.Finished && m.Period < 2)
            {
                var pre = m.State; int prevShots = m.Teams[0].Shots + m.Teams[1].Shots;
                m.Step();
                if (m.State != Phase.Play) { if (pre == Phase.Play && team >= 0) { string k = "stoppage " + m.State; ends[k] = ends.GetValueOrDefault(k) + 1; team = -1; } continue; }
                int own = m.Carrier >= 0 ? m.Carrier / 11 : -1;
                if (own >= 0) { var cp = m.Players[m.Carrier]; if (cp.KickKind != Kick.None) lastAct = cp.KickKind.ToString(); else if (own == team) lastAct = "carry"; }
                if (m.Teams[0].Shots + m.Teams[1].Shots > prevShots && team >= 0) { ends[deep ? "F3 shot" : "shot"] = ends.GetValueOrDefault(deep ? "F3 shot" : "shot") + 1; team = -2; deep = false; }
                if (team >= 0 && m.Ball.P.X * m.Direction(team) > 20) deep = true;
                if (own >= 0 && own != team)
                {
                    if (team >= 0) { var c = m.Players[m.Carrier]; string k = (deep ? "F3 " : "") + "lost: " + c.Contact + " after " + lastAct; ends[k] = ends.GetValueOrDefault(k) + 1; }
                    deep = false;
                    team = own; possessions++;
                }
                if (m.Tick % 30 == 0 && own >= 0)
                {
                    float ax = m.Ball.P.X * m.Direction(own);
                    zone[ax < -17.5f ? 0 : ax < 17.5f ? 1 : ax < 36 ? 2 : 3]++; samples++;
                }
            }
        }
        Console.WriteLine($"possessions/match {possessions / (double)count:F1}; possession time by zone: own third {100.0 * zone[0] / samples:F0}% middle {100.0 * zone[1] / samples:F0}% final third {100.0 * zone[2] / samples:F0}% box-ish {100.0 * zone[3] / samples:F0}%");
        foreach (var kv in ends.OrderByDescending(k => k.Value)) Console.WriteLine($"  {kv.Key}: {kv.Value / (double)count:F1}/match");
    }
}
