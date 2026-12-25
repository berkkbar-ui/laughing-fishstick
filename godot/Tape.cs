using Godot;
using FootballSim;
using System;
using System.Linq;

// What was on the pitch at one tick.
internal sealed class Picture
{
    public readonly BodyFrame[] Bodies = new BodyFrame[Tape.People];
    public Ball Ball;
    // Where the ball last hit a net, and how many seconds ago.
    public Vector3 Impact;
    public float Ripple = 9;

    public Picture Copy()
    {
        var copy = new Picture { Ball = Ball, Impact = Impact, Ripple = Ripple };
        Bodies.CopyTo(copy.Bodies, 0);
        return copy;
    }
}

// Records the last twelve seconds of the match for the live picture and the replays. The live picture trails the
// simulation by Lag ticks (42 ms), so that a wind-up can be shown before the touch the simulation has just resolved.
// Input and simulation are not delayed, and replays never step or rewind the match. An online match corrects its latest ticks when it hears
// from the other side: the tape then goes back with it and records them again.
internal sealed class Tape
{
    public const int People = 22 + Officials.Count, Lag = 5, Length = 1440;
    private readonly Picture[] frames = new Picture[Length];
    private readonly Officials officials = new();
    public readonly Foresight Foresight = new();
    private Match match = null!;
    private Athlete[] cast = [];
    private ContactEvent? touch;
    private Ball loose;
    private bool showLoose;
    private Vector3 impact;
    private int impactAt = -10000;

    // What the recorder knew after a tick, with the pictures that a later tick may still have changed.
    private sealed class Memory
    {
        public readonly Officials Officials = new();
        public readonly Foresight Foresight = new();
        public readonly Doing[] Players = new Doing[22];
        public readonly BodyFrame[][] Pictures = [.. new BodyFrame[Lag][].Select(_ => new BodyFrame[People])];
        public (Ball, bool, Vector3, int, int, int) Rest;
    }

    // One for each tick that an online match can go back to, and none for a match on this machine.
    private Memory[] memories = [];
    // How far the pictures are ahead of the match's own count of ticks.
    private int offset;
    // How far everybody, and last the ball, is still shown from where the match has moved him by a correction.
    public readonly Vector3[] Slips = new Vector3[People + 1];
    private readonly Vector3[] seen = new Vector3[People + 1];
    private int seenAt = -1;
    // The share of it left after a tick: most is gone in a tenth of a second. Beyond so many metres it is a cut and not a slip.
    private const float Fade = .85f, Cut = 2.5f;

    // Ticks recorded so far, and the one at which the latest goal was scored.
    public int Now { get; private set; }
    public int GoalAt { get; private set; } = -1;
    public bool NetHit => impactAt > 0;

    public Tape()
    {
        for (int i = 0; i < Length; i++) frames[i] = new Picture();
    }

    // online: the match may go back.
    public void Load(Match m, Athlete[] people, bool online = false)
    {
        memories = online ? [.. new Memory[Netplay.Horizon * 2].Select(_ => new Memory())] : [];
        match = m;
        cast = people;
        touch = null;
        showLoose = false;
        impactAt = -10000;
        GoalAt = -1;
        officials.Reset();
        m.Contacted += e => touch = e;
        m.Happened += officials.Hear;
        for (int i = 0; i <= Lag; i++) Record();
        offset = Now - m.Tick;
    }

    // Back to the end of a tick. The ticks since then are recorded again.
    public void Rewind(int tick)
    {
        // Whoever is in the picture right now should not jump.
        if (seenAt < 0)
        {
            seenAt = Now - Lag;
            for (int i = 0; i <= People; i++) seen[i] = Place(seenAt, i);
        }
        Now = tick + offset;
        var memory = memories[tick % memories.Length];
        memory.Officials.CopyTo(officials);
        memory.Foresight.CopyTo(Foresight);
        for (int i = 0; i < 22; i++) cast[i].Memory = memory.Players[i];
        for (int j = 0; j < Lag; j++) memory.Pictures[j].CopyTo(At(Now - j).Bodies, 0);
        (loose, showLoose, impact, impactAt, GoalAt, finished) = memory.Rest;
        touch = null;
    }

    private void Remember()
    {
        var memory = memories[match.Tick % memories.Length];
        officials.CopyTo(memory.Officials);
        Foresight.CopyTo(memory.Foresight);
        for (int i = 0; i < 22; i++) memory.Players[i] = cast[i].Memory;
        for (int j = 0; j < Lag; j++) At(Now - j).Bodies.CopyTo(memory.Pictures[j], 0);
        memory.Rest = (loose, showLoose, impact, impactAt, GoalAt, finished);
    }

    private Vector3 Place(int tick, int who)
    {
        var frame = At(tick);
        return who < People ? frame.Bodies[who].Position : new(frame.Ball.P.X, frame.Ball.H, -frame.Ball.P.Y);
    }

    // Let what a correction has moved slide to its new place.
    private void Settle()
    {
        for (int i = 0; i <= People; i++)
        {
            Slips[i] *= Fade;
            if (seenAt >= 0) Slips[i] += seen[i] - Place(seenAt, i);
            if (Slips[i].LengthSquared() > Cut * Cut) Slips[i] = default;
        }
        seenAt = -1;
    }

    private ref Picture At(int tick) => ref frames[(tick % Length + Length) % Length];

    // The two recorded pictures around a moment, and how far it lies between them.
    public (Picture A, Picture B, float T) Read(double moment)
    {
        double at = Math.Clamp(moment, Math.Max(0, Now - Length + 2), Now);
        int tick = (int)at;
        return (At(tick), At(Math.Min(tick + 1, Now)), (float)(at - tick));
    }

    // home and away: what the people who play have just ordered.
    public void Record(Command? home = null, Command? away = null)
    {
        Now++;
        var frame = At(Now);
        frame.Ball = match.Ball;
        var hit = touch;
        touch = null;
        if (hit is ContactEvent e && e.Tick == match.Tick)
        {
            frame.Ball.P = e.Ball;
            frame.Ball.H = e.BallHeight;
        }
        TrackGoal();
        TrackDeadBall(frame);
        frame.Impact = impact;
        frame.Ripple = (Now - impactAt) / 120f;
        for (int i = 0; i < 22; i++)
        {
            float glad = Gladness(match.Players[i], out float gloom);
            frame.Bodies[i] = cast[i].Capture(match.Players[i], match, glad, gloom, hit?.Player == i ? hit : null);
        }
        Foresight.Look(match, home, away);
        for (int i = 0; i < 22; i++)
        {
            bool now = match.Players[i].TouchTick == match.Tick;
            if ((now ? Meeting.Of(match.Players[i], match) : Foresight.Next(i, match.Tick)) is Meeting meeting)
                frame.Bodies[i] = Towards(frame.Bodies[i], meeting, match.Tick);
            if (Foresight.Coming(i, match.Tick) is Deed deed) frame.Bodies[i] = cast[i].Prepare(frame.Bodies[i], deed, match.Tick);
            // The pictures still to be shown know it for certain.
            for (int j = 1; now && j <= Lag; j++) At(Now - j).Bodies[i] = Towards(At(Now - j).Bodies[i], Meeting.Of(match.Players[i], match), match.Tick - j);
            var pace = match.Players[i].Velocity;
            if (pace.LengthSquared() > .01f) frame.Bodies[i] = frame.Bodies[i] with { Soon = System.Numerics.Vector2.Dot(Foresight.Pace(i), pace) / pace.Length() };
            BackFill(match.Players[i], frame.Bodies[i], hit?.Player == i);
        }
        officials.Step(match, frame.Bodies.AsSpan(22));
        if (memories.Length == 0) return;
        Remember();
        if (seenAt < 0 || Now >= seenAt + Lag) Settle();
    }

    private static BodyFrame Towards(BodyFrame body, Meeting m, int tick) => body with { Due = (m.Tick - tick) / 120f, DueFoot = m.Foot, DueKind = m.Kind, Meet = m.Ball };

    // Seconds a player has been celebrating (below 0: he is not) or suffering after a goal or the final whistle.
    private int finished;
    private float Gladness(Player p, out float gloom)
    {
        gloom = -1;
        finished = match.State == Phase.Finished ? finished == 0 ? Now : finished : 0;
        int side, since;
        if (match.State == Phase.Goal) (side, since) = (match.ScoringTeam, Match.GoalBreak - match.Break);
        else if (finished > 0 && match.Winner >= 0) (side, since) = (match.Winner, Now - finished);
        else return -1;
        float age = since / 120f - .3f;
        if (age < 0) return -1;
        // Nobody makes much of a goal that changes nothing: the scorer clenches his fist, and they go back to the middle.
        if (p.Team == side) return match.State == Phase.Goal && Vain && (p.Id != match.Last || age > 1.6f) ? -1 : age;
        gloom = age;
        return -1;
    }

    // A goal after which the side is still two or more behind.
    public bool Vain => match.Teams[1 - match.ScoringTeam].Goals - match.Teams[match.ScoringTeam].Goals >= 2;

    private void TrackGoal()
    {
        bool goal = match.State == Phase.Goal;
        if (goal && Match.GoalBreak - match.Break <= 1 && (GoalAt < 0 || Now - GoalAt > 60))
        {
            GoalAt = Now;
            impactAt = -10000;
        }
        if (!goal || Now - impactAt < 600 || Mathf.Abs(match.Ball.P.X) < 54.1f) return;
        impactAt = Now;
        impact = new(match.Ball.P.X, match.Ball.H, -match.Ball.P.Y);
    }

    // The simulation puts the ball on its spot at the whistle. The picture lets the old ball roll away until the taker is there.
    private void TrackDeadBall(Picture frame)
    {
        if (match.State is Phase.Play or Phase.Goal or Phase.Stopped or Phase.KickOff or Phase.Penalty or Phase.Shootout or Phase.Finished)
        {
            loose = match.Ball;
            showLoose = false;
            return;
        }
        if (!showLoose && MathGame.Dist(loose.P, match.Ball.P) > .6f) showLoose = true;
        if (!showLoose) return;
        loose.Step();
        // The advertising boards stop it.
        if (Mathf.Abs(loose.P.X) > 57 && loose.P.X * loose.Velocity.X > 0) loose.Velocity.X *= -.3f;
        if (Mathf.Abs(loose.P.Y) > 38 && loose.P.Y * loose.Velocity.Y > 0) loose.Velocity.Y *= -.3f;
        showLoose = MathGame.Dist(match.Players[match.Last].P, match.Ball.P) > 1.3f;
        frame.Ball = loose;
    }

    // Write the lead-in of an event the simulation has just resolved into the pictures that are still to be shown.
    private void BackFill(Player p, BodyFrame now, bool hit)
    {
        bool saved = p.SaveTick == match.Tick;
        if (saved || hit)
            for (int j = 1; j <= Lag; j++)
            {
                ref var earlier = ref At(Now - j).Bodies[p.Id];
                float approach = 1 - j / (float)(Lag + 1);
                if (saved) earlier = earlier with { Target = now.Target, Grip = Mathf.Max(earlier.Grip, approach), Hands = now.Hands, Caught = now.Holding };
                else if (hit && earlier.Age < 0) earlier = earlier with { Target = earlier.Target.Lerp(now.Target, approach) };
            }
        if (now.Age != 0 || now.Contact is Touch.None or Touch.Control or Touch.Instep or Touch.Laces) return;
        for (int j = 1; j <= Lag; j++)
        {
            ref var before = ref At(Now - j).Bodies[p.Id];
            if (before.Age > 0 && before.Age < .15f) break;
            before = before with
            {
                Contact = now.Contact, Kick = now.Kick, Age = -j / 120f, Foot = now.Foot, Take = now.Take, Slide = now.Slide, Dive = now.Dive, Altitude = now.Altitude,
                Target = before.Contact == now.Contact ? before.Target : now.Target
            };
        }
    }
}
