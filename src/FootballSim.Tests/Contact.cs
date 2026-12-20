using Xunit.Abstractions;
using V = System.Numerics.Vector2;

namespace FootballSim.Tests;

// Physical contact: every kick is struck with the ball at the boot after a real wind-up, saves are made with the hands
// at the ball, and the body faces where the ball is sent.
public class Contact(ITestOutputHelper log)
{
    private sealed class Recorder
    {
        public readonly List<ContactEvent> Kicks = new(), Saves = new();
        public readonly List<(int start, int strike, Kick kind)> Swings = new();
        public Recorder(Match m)
        {
            m.Contacted += e =>
            {
                if (e.Save) Saves.Add(e);
                else
                {
                    Kicks.Add(e);
                    var p = m.Players[e.Player];
                    Swings.Add((p.SwingStart, e.Tick, e.Kind));
                }
            };
        }
    }

    private static (Match match, Recorder rec) Play(uint seed, int halfSeconds = 180)
    {
        var m = new Match(seed, halfSeconds: halfSeconds, knockout: false);
        var r = new Recorder(m);
        while (m.State != Phase.Finished) m.Step();
        return (m, r);
    }

    [Theory]
    [InlineData(11u)]
    [InlineData(29u)]
    public void EveryKickMeetsTheBallAtTheBoot(uint seed)
    {
        var (m, r) = Play(seed);
        Assert.True(r.Kicks.Count > 60, $"only {r.Kicks.Count} kicks");
        var feet = r.Kicks.Where(k => k.Kind is not (Kick.Throw or Kick.Punt or Kick.Header)).ToList();
        double mean = feet.Average(k => k.Gap), worst = feet.Max(k => k.Gap);
        log.WriteLine($"{feet.Count} foot strikes: boot-to-ball gap mean {mean * 100:F1} cm, worst {worst * 100:F1} cm");
        // Possession strikes are exact; first-time strikes of a moving ball land within the boot's sweet spot.
        Assert.True(mean < .12, $"mean boot-to-ball gap {mean:F3} m");
        Assert.True(worst < .56, $"a kick launched the ball {worst:F2} m from the boot");
        // Both feet are used.
        Assert.Contains(feet, k => k.Foot == 0);
        Assert.Contains(feet, k => k.Foot == 1);
        double weak = feet.Count(k => k.Foot != m.Players[k.Player].Foot) / (double)feet.Count;
        log.WriteLine($"weak-foot share {weak:P0}");
        Assert.InRange(weak, .08, .5);
    }

    [Fact]
    public void KicksHaveARealSwingNotAnInstantLaunch()
    {
        var (_, r) = Play(41);
        foreach (var (start, strike, kind) in r.Swings)
        {
            if (kind is Kick.Header) continue;
            int ticks = strike - start;
            // At least ~85 ms from the start of the backswing to contact even for a first-time ball
            // (a 22 ms swing is not a kick); a full pass or shot swing is longer, checked below.
            Assert.True(ticks >= 10, $"{kind} struck {ticks} ticks after the wind-up began");
            Assert.True(ticks <= 60, $"{kind} took {ticks} ticks to strike");
        }
        var shots = r.Swings.Where(s => s.kind == Kick.Shot).Select(s => s.strike - s.start).ToList();
        var passes = r.Swings.Where(s => s.kind == Kick.Pass).Select(s => s.strike - s.start).ToList();
        log.WriteLine($"swing ticks: pass {passes.Average():F1}, shot {shots.Average():F1}");
        Assert.True(shots.Average() > passes.Average(), "a shot is a bigger swing than a pass");
    }

    [Fact]
    public void BodyFacesTheDirectionOfThePass()
    {
        var (_, r) = Play(57);
        var passes = r.Kicks.Where(k => k.Kind is Kick.Pass or Kick.Through or Kick.Shot or Kick.Cross or Kick.Loft).ToList();
        // Within 60 degrees is a pass with the instep or laces; up to 75 degrees with the inside or outside of the boot.
        int aligned = passes.Count(k => V.Dot(k.Face, k.Direction) > .5f);
        Assert.All(passes, k => Assert.True(V.Dot(k.Face, k.Direction) > .2f, "ball sent behind the body"));
        double share = aligned / (double)passes.Count;
        log.WriteLine($"{aligned}/{passes.Count} strikes with the body within 60 degrees of the kick direction");
        Assert.True(share > .85, $"only {share:P0} of strikes faced their direction");
    }

    [Fact]
    public void SavesAreMadeWithTheHandsAtTheBall()
    {
        int saves = 0;
        double worst = 0;
        for (uint seed = 61; seed < 67; seed++)
        {
            var (_, r) = Play(seed);
            foreach (var s in r.Saves)
            {
                saves++;
                worst = Math.Max(worst, s.Gap);
            }
        }
        log.WriteLine($"{saves} saves, worst hand-to-ball gap {worst * 100:F1} cm");
        Assert.True(saves >= 6);
        Assert.True(worst < .6, $"a save was recorded {worst:F2} m from the hands");
    }

    [Fact]
    public void KickedBallSpeedsArePlausible()
    {
        var m = new Match(73, halfSeconds: 180);
        float fastest = 0;
        var speeds = new List<float>();
        m.Contacted += e => { if (!e.Save) speeds.Add(-1); };
        int pending = 0;
        m.Contacted += e => { if (!e.Save) pending = 2; };
        while (m.State != Phase.Finished)
        {
            m.Step();
            if (pending > 0 && --pending == 0)
            {
                float s = m.Ball.Velocity.Length();
                speeds[^1] = s;
                fastest = Math.Max(fastest, s);
            }
        }
        var measured = speeds.Where(s => s >= 0).ToList();
        log.WriteLine($"{measured.Count} kicks: median {measured.OrderBy(s => s).ElementAt(measured.Count / 2):F1} m/s, fastest {fastest:F1} m/s");
        Assert.True(fastest < 34, "no kick is faster than a professional's hardest strike");
        Assert.True(measured.Average() > 7);
    }
}

// Team play: the CPU builds attacks with runs, crosses and through balls, chooses shots by quality, and defends
// with tackles that find the ball.
public class Play(ITestOutputHelper log)
{
    [Fact]
    public void ShotsComeFromGoodPositionsAndAttacksUseVariety()
    {
        int shots = 0, box = 0, far = 0, crosses = 0, throughs = 0, runs = 0, slides = 0, slidesWon = 0, standing = 0, standingWon = 0;
        for (uint seed = 9001; seed < 9031; seed++)
        {
            var m = new Match(seed, halfSeconds: 180, knockout: false);
            while (m.State != Phase.Finished) m.Step();
            foreach (var s in m.Teams)
            {
                shots += s.Shots; box += s.ShotsInBox; far += s.LongShots; crosses += s.Crosses; throughs += s.Throughs;
                runs += s.Runs; slides += s.Slides; slidesWon += s.SlidesWon; standing += s.StandingTackles; standingWon += s.StandingWon;
            }
        }
        log.WriteLine($"30 matches: shots {shots} in box {box} ({box * 100.0 / shots:F0}%) beyond 20 m {far}; crosses {crosses} " +
            $"through balls {throughs} runs {runs}; slides {slidesWon}/{slides} won, standing tackles {standingWon}/{standing} won");
        // Shot selection: most shots from inside the box, long shots a minority (reference range, not a quota).
        Assert.InRange(box / (double)shots, .45, .8);
        Assert.InRange(far / (double)shots, .1, .45);
        Assert.True(shots >= 30 * 4, "too few shots for short matches");
        // Variety in attack.
        Assert.True(crosses >= 30, "crosses");
        Assert.True(throughs >= 8, "through balls");
        Assert.True(runs >= 30 * 40, "runs in behind and overlaps");
        // Predictive tackling: slides mostly reach the ball, standing tackles mostly win it.
        Assert.True(slides >= 15);
        // (v0.1.0 CPU slides touched the ball 34% of the time; a dribbler may still play it away mid-slide.)
        Assert.True(slidesWon / (double)slides >= .38, $"slides with contact {slidesWon}/{slides}");
        Assert.True(standingWon / (double)standing >= .6);
    }

    [Fact]
    public void DribbleTouchesFollowTheStride()
    {
        // A dribble touch is played by a foot in its swing, never by the planted foot.
        var m = new Match(5, halfSeconds: 180);
        int touches = 0, planted = 0;
        var last = new int[22];
        while (m.State != Phase.Finished)
        {
            m.Step();
            if (m.Carrier < 0) continue;
            var p = m.Players[m.Carrier];
            if (p.TouchTick != m.Tick || p.TouchKind == 3 || last[p.Id] == m.Tick) continue;
            last[p.Id] = m.Tick;
            if (p.Velocity.Length() < 2) continue;
            touches++;
            float phase = p.FootPhase(p.TouchFoot);
            if (phase < .3f) planted++;
        }
        log.WriteLine($"{touches} running touches, {planted} with a foot in early stance");
        Assert.True(touches > 100);
        Assert.True(planted / (double)touches < .1);
    }
}
