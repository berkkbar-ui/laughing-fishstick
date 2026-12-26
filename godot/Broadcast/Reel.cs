using FootballSim;
using System;
using System.Collections.Generic;
using System.Linq;

// The best moments of a match, copied from the tape: for half-time and full time, and the latest goal for its replays, which last longer than the tape.
internal sealed class Reel
{
    // Ticks before and after the moment itself that a break shows, how many after it are copied, and how many scenes are kept.
    public const int Before = 330, After = 160, Most = 6;
    private const int Kept = 210;

    // What: the incident. Men: the shirt numbers of the 22 who were there, as others may have come on by the time it is shown. Minute: when it was, as text.
    // Side: the end of the pitch where it happened. Frames: the pictures from Start on.
    public sealed record Scene(Incident What, int[] Men, string Minute, int Period, int Side, float Worth, int Start, Picture[] Frames)
    {
        public (Picture A, Picture B, float T) Read(double moment)
        {
            double at = Math.Clamp(moment - Start, 0, Frames.Length - 1);
            int i = (int)at;
            return (Frames[i], Frames[Math.Min(i + 1, Frames.Length - 1)], (float)(at - i));
        }
    }

    private readonly List<Scene> scenes = [];
    // Moments whose end is still to be recorded, by the tick of the tape at which they happened.
    private readonly List<(int At, Incident What, int[] Men, string Minute, int Period, int Side, float Worth)> coming = [];
    private Match match = null!, known = null!;
    private Tape tape = null!;
    // The latest goal, from the run-up of the shot until the ball lies in the net.
    public Scene? Goal { get; private set; }

    public void Load(Match match, Match known, Tape tape)
    {
        (this.match, this.known, this.tape) = (match, known, tape);
        Goal = null;
        scenes.Clear();
        coming.Clear();
        known.Happened += Hear;
    }

    private void Hear(Incident e)
    {
        // A shoot-out has been seen from close up already.
        if (known.State == Phase.Shootout) return;
        var ball = known.Ball;
        float worth = e.Kind switch
        {
            Moment.Goal => 100,
            // The harder the shot, the better the save.
            Moment.Save => 30 + ball.Velocity.Length(),
            // Close to the frame of the goal.
            Moment.Miss => 40 - 6 * Math.Max(0, Math.Max(Math.Abs(ball.P.Y) - 3.7f, ball.H - 2.4f)),
            Moment.Red => 45,
            _ => 0
        };
        if (worth <= 25) return;
        coming.Add((tape.Now - (match.Tick - e.Tick), e, [.. known.Players.Select(p => (int)p.Who.Number)], $"{(int)known.Minute + 1}'", known.Period, Math.Sign(ball.P.X), worth));
    }

    // Once a tick, after the tape has recorded it.
    public void Tick()
    {
        for (int i = coming.Count - 1; i >= 0; i--)
        {
            var (at, what, men, minute, period, side, worth) = coming[i];
            // Online, the latest ticks may still change until both sides know them.
            if (tape.Now - (match.Tick - known.Tick) < at + Kept + Tape.Lag) continue;
            coming.RemoveAt(i);
            int start = Math.Max(at - Before, 0);
            Scene Copy() => new(what, men, minute, period, side, worth, start, [.. Enumerable.Range(start, at + Kept - start).Select(t => tape.Read(t).A.Copy())]);
            if (what.Kind == Moment.Goal) Goal = Copy();
            // A save or a miss that led to a goal is seen with the goal.
            if (scenes.Any(s => Math.Abs(s.Start + Before - at) < After + Before / 2 && s.Worth >= worth)) continue;
            scenes.RemoveAll(s => Math.Abs(s.Start + Before - at) < After + Before / 2);
            if (scenes.Count == Most)
            {
                var least = scenes.MinBy(s => s.Worth)!;
                if (least.Worth >= worth) continue;
                scenes.Remove(least);
            }
            scenes.Add(what.Kind == Moment.Goal ? Goal! : Copy());
        }
    }

    // The best few of a period, or of the whole match, in the order in which they happened.
    public Scene[] Best(int count, int? period = null) =>
        [.. scenes.Where(s => period == null || s.Period == period).OrderByDescending(s => s.Worth).Take(count).OrderBy(s => s.Start)];
}
