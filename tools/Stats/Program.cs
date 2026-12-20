// CPU-vs-CPU match statistics measured from outside the simulation, so the same harness
// works on any engine version. Usage: dotnet run -c Release -- FIRST COUNT LEVEL [halfSeconds]
using FootballSim;
using V = System.Numerics.Vector2;

if (args.Length > 0 && args[0] == "flow") { Flow.Run(int.Parse(args[1]), int.Parse(args[2])); return; }
if (args.Length > 0 && args[0] == "own") { Trace.Own(int.Parse(args[1]), int.Parse(args[2])); return; }
if (args.Length > 0 && args[0] == "trace") { Trace.Run(uint.Parse(args[1]), int.Parse(args[2]), int.Parse(args[3])); return; }
int first = args.Length > 0 ? int.Parse(args[0]) : 5001;
int count = args.Length > 1 ? int.Parse(args[1]) : 100;
int level = args.Length > 2 ? int.Parse(args[2]) : 2;
int half = args.Length > 3 ? int.Parse(args[3]) : 180;

long shots = 0, goals = 0, inBox = 0, beyond20 = 0, onTarget = 0, attempts = 0, completed = 0, scoreless = 0;
long missN = 0, dispN = 0, slideF = 0, tripF = 0, crossN = 0, throughN = 0, runsN = 0, oneT = 0, ggN = 0, whiff = 0, catches = 0, parries = 0, dribN = 0, intN = 0, xgSum = 0;
long slides = 0, slideBall = 0, slideFoul = 0, standing = 0, standingWon = 0, saves = 0, crosses = 0, throughs = 0;
long[] bins = new long[6]; // <6, 6-11, 11-16.5, 16.5-20, 20-25, 25+
double distSum = 0;
var perMatchGoals = new List<int>();
var saveKinds = new Dictionary<string, int> { ["dive"] = 0, ["standing"] = 0 };
var goalKinds = new Dictionary<string,int>();
for (int s = first; s < first + count; s++)
{
    var m = new Match((uint)s, halfSeconds: half);
    m.Contacted += e => { if (e.Save) { var kk = m.Players[e.Player]; saveKinds[kk.Slide > 0 ? "dive" : "standing"]++; if (Environment.GetEnvironmentVariable("SAVES") == "1") Console.WriteLine($"SAVE {(kk.Slide > 0 ? "dive" : "stand")} keeper ({kk.P.X:F1},{kk.P.Y:F1}) ball ({e.Ball.X:F1},{e.Ball.Y:F1},h{e.BallHeight:F2}) speed {m.Ball.Velocity.Length():F1} lastAct {m.Players[m.Last].Contact} hands ({e.Point.X:F1},{e.Point.Y:F1})"); } };
    m.Level[0] = m.Level[1] = level;
    var prevShots = new int[2];
    var slideOpen = new int[22];
    var slideHad = new bool[22];
    int ntGoals = -1;
    while (m.State != Phase.Finished && m.Tick < 2_000_000)
    {
        var before = m.Ball;
        int g0 = m.Teams[0].Goals + m.Teams[1].Goals;
        m.Step();
        if (m.Teams[0].Goals + m.Teams[1].Goals > g0 && m.Period < 2)
        {
            var sc = m.Players[m.Last];
            string key = (sc.Team == m.ScoringTeam ? "" : "own ") + sc.Contact + (m.Tick - sc.LastAction < 400 ? "" : " old");
            goalKinds[key] = goalKinds.GetValueOrDefault(key) + 1;
            if (Environment.GetEnvironmentVariable("GOALS") == "1")
            {
                var k = m.Players[(1 - m.ScoringTeam) * 11];
                Console.WriteLine($"GOAL t{m.Tick} by p{sc.Id} {sc.Contact} from ({sc.P.X:F1},{sc.P.Y:F1}) ball at line ({before.P.X:F1},{before.P.Y:F1},h{before.H:F2}) v {before.Velocity.Length():F1} keeper ({k.P.X:F1},{k.P.Y:F1}) dive {k.Slide} age {m.Tick - k.DiveTick} down {k.Down} cd {k.Cooldown}");
            }
        }
        if (m.Period >= 2) { if (m.State == Phase.Finished) break; else continue; }
        if (m.Period == 1 && m.State is Phase.Interval or Phase.Finished && ntGoals < 0) ntGoals = m.Teams[0].Goals + m.Teams[1].Goals;
        for (int t = 0; t < 2; t++)
        {
            if (m.Teams[t].Shots > prevShots[t])
            {
                var shooter = m.Players[m.Last];
                var at = before.P; int dir = m.Direction(t);
                float dx = MathGame.End - at.X * dir, dy = Math.Abs(at.Y);
                float d = DetMath.Sqrt(dx * dx + dy * dy);
                shots++; distSum += d;
                if (dx <= 16.5f && dy <= 20.16f) inBox++;
                if (d > 20) beyond20++;
                bins[d < 6 ? 0 : d < 11 ? 1 : d < 16.5 ? 2 : d < 20 ? 3 : d < 25 ? 4 : 5]++;
                // projected on target
                var b = m.Ball; float tt = (MathGame.End * dir - b.P.X) / (b.Velocity.X == 0 ? 1e-3f : b.Velocity.X);
                if (tt > 0 && Math.Abs(b.P.Y + b.Velocity.Y * tt) < MathGame.Post) onTarget++;
            }
            prevShots[t] = m.Teams[t].Shots;
        }
        foreach (var p in m.Players)
        {
            if (p.Keeper) continue;
            if (p.Slide > 0 && slideOpen[p.Id] == 0) { slideOpen[p.Id] = 1; slideHad[p.Id] = false; slides++; }
            if (slideOpen[p.Id] == 1 && p.LastAction == m.Tick && p.Contact == Touch.Tackle) slideHad[p.Id] = true;
            if (slideOpen[p.Id] == 1 && p.Slide == 0) { slideOpen[p.Id] = 0; if (slideHad[p.Id]) slideBall++; }
            if (p.Slide == 0 && p.TackleTick == m.Tick) standing++;
            if (p.Slide == 0 && p.LastAction == m.Tick && p.Contact == Touch.Tackle) standingWon++;
        }
        if (m.State == Phase.Finished) break;
    }
    var a = m.Teams[0]; var bb = m.Teams[1];
    // Normal-time goals only: subtract nothing because the loop above stops collecting at extra time;
    // goals are read from the stats snapshot at end of normal time below.
    attempts += a.Attempts + bb.Attempts; completed += a.Completed + bb.Completed;
    saves += a.Saves + bb.Saves;
    slideFoul += a.Fouls + bb.Fouls;
    foreach (var st in m.Teams) { slideF += st.SlideFouls; tripF += st.TripFouls; crossN += st.Crosses; throughN += st.Throughs; runsN += st.Runs; oneT += st.OneTouch; ggN += st.GiveAndGo; whiff += st.Whiffs; missN += st.Misses; dispN += st.Dispossessed; catches += st.Catches; parries += st.Parries; dribN += st.Dribbles; intN += st.Interceptions; }
    int g = ntGoals >= 0 ? ntGoals : a.Goals + bb.Goals;
    perMatchGoals.Add(g); goals += g; if (g == 0) scoreless++;
}
Console.WriteLine($"seeds {first}-{first + count - 1} level {level} half {half}s");
Console.WriteLine($"shots/match {shots / (double)count:F2}  goals/match {goals / (double)count:F2}  scoreless {scoreless}");
Console.WriteLine($"shots inside box {inBox}/{shots} = {100.0 * inBox / Math.Max(1, shots):F1}%   beyond 20 m {100.0 * beyond20 / Math.Max(1, shots):F1}%   mean distance {distSum / Math.Max(1, shots):F1} m   on target {100.0 * onTarget / Math.Max(1, shots):F1}%");
Console.WriteLine($"distance bins <6:{bins[0]} 6-11:{bins[1]} 11-16.5:{bins[2]} 16.5-20:{bins[3]} 20-25:{bins[4]} 25+:{bins[5]}");
Console.WriteLine($"passes {completed}/{attempts} = {100.0 * completed / Math.Max(1, attempts):F1}%");
Console.WriteLine($"slides {slides} with ball contact {slideBall} ({100.0 * slideBall / Math.Max(1, slides):F1}%), without contact {100.0 * (slides - slideBall) / Math.Max(1, slides):F1}%, fouls {slideFoul}");
Console.WriteLine("goal touches: " + string.Join(", ", goalKinds.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value}")));
Console.WriteLine($"fouls: slide {slideF} trip {tripF}   per match {(slideF + tripF) / (double)count:F2}");
Console.WriteLine($"per match: crosses {crossN / (double)count:F1} through balls {throughN / (double)count:F1} runs {runsN / (double)count:F1} one-touch {oneT / (double)count:F1} give-and-go {ggN / (double)count:F1} knock-ons {dribN / (double)count:F1} interceptions {intN / (double)count:F1} whiffs {whiff / (double)count:F2} (miss {missN / (double)count:F2}, dispossessed {dispN / (double)count:F2}) catches {catches / (double)count:F2} parries {parries / (double)count:F2}");
Console.WriteLine($"standing tackle attempts {standing} ball won {standingWon}   saves {saves}");
Console.WriteLine($"keeper hand contacts: dive {saveKinds["dive"]} standing {saveKinds["standing"]}");
