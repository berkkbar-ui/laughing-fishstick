using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using System.Linq;

// The commentator. He hears what the match reports as far as it is certain, and says one thing at a time: what matters more cuts in, and what has
// waited too long is dropped. No line is heard twice in a match. The clips and their topics are made by tools/voice.
internal sealed class Commentary
{
    private sealed record Clip(string Topic, float Start, float Length, string Words);

    // Something to say. From and Until: when it may begin, in seconds. The words are chosen when it is his turn, from several topics.
    private sealed record Remark(int Weight, float From, float Until, Func<string[]> Topics, string Name = "");

    private const int Goal = 10, Turn = 8, Event = 6, Aside = 4, Chatter = 1;
    // What is left of a sentence that is always finished.
    private const float Rest = .45f;

    private static readonly ILookup<string, Clip> Script = Read();
    private readonly AudioStreamPlayer voice;
    private readonly List<Remark> waiting = [];
    private readonly Queue<Clip> sentence = new();
    // How often each line has been said, and in which match the last time.
    private readonly Dictionary<Clip, (int Times, int Match)> said = [];
    private readonly Random chance = new();
    private Match match = null!;
    private Fixture fixture = null!;
    private int matches, weight, lastCarrier, named;
    private float clock, until, clipEnd;
    private bool closing, dueling;
    // The last strike at goal: where it was struck from, how, and whether the ball was placed.
    private ContactEvent strike;
    private Phase before, struckFrom;

    // 0 is silence.
    public float Level = .8f;
    // Topic and words of everything he says, for the tests.
    public event Action<string, string>? Said;
    public bool Speaking => clock < until;

    private static ILookup<string, Clip> Read()
    {
        using var reader = new System.IO.StreamReader(typeof(Commentary).Assembly.GetManifestResourceStream("commentary")!);
        float Number(string s) => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(line => line.TrimEnd('\r').Split('\t'))
            .Select(f => new Clip(f[0], Number(f[1]), Number(f[2]), f[3])).ToLookup(c => c.Topic);
    }

    public Commentary(Node parent)
    {
        voice = new AudioStreamPlayer { Stream = GD.Load<AudioStream>("res://sounds/Commentary.ogg") };
        parent.AddChild(voice);
    }

    // known: the match as far as it is certain.
    public void Load(Match known, Fixture fixture)
    {
        (match, this.fixture) = (known, fixture);
        known.Happened += Hear;
        known.Contacted += Strike;
        matches++;
        waiting.Clear();
        Hush();
        (before, struckFrom, lastCarrier, named, closing, dueling) = (known.State, Phase.Play, -1, -1, false, false);
        strike = default;
    }

    public void Hush()
    {
        voice.Stop();
        sentence.Clear();
        until = clock;
        weight = 0;
    }

    public void Welcome() => Say(Aside, 1.2f, 6, "Welcome");

    private void Say(int weight, float delay, float patience, params string[] topics) => Say(weight, delay, patience, () => topics);
    private void Say(int weight, float delay, float patience, Func<string[]> topics, string name = "") =>
        waiting.Add(new(weight, clock + delay, clock + delay + patience, topics, name));

    private string Name(int player) => fixture.Player(player);
    private string Club(int team) => fixture.Club(team).Name;

    private void Strike(ContactEvent e)
    {
        if (e.Save || e.Kind is not (Kick.Shot or Kick.Volley or Kick.Header)) return;
        strike = e;
        struckFrom = before;
        if (e.Kind != Kick.Header && match.State is Phase.Play) Say(Aside, 0, .3f, () => [], "Shout." + Name(e.Player));
    }

    private void Hear(Incident e)
    {
        switch (e.Kind)
        {
            case Moment.KickOff:
                if (match.Period == 1 && match.Clock == 0) Say(Event, .3f, 6, "SecondHalf");
                break;
            case Moment.Goal:
                Scored(e.Player);
                break;
            case Moment.Save:
                bool spot = before is Phase.Penalty or Phase.Shootout;
                Say(spot ? Turn : Event, 0, 4, () => spot && Left("SpotSaved") ? ["SpotSaved"] : [match.Players[e.Player].SaveCatch ? "SaveHeld" : "SaveParried", "Save"],
                    spot ? "" : "Shout." + Name(e.Player));
                break;
            case Moment.Miss:
                bool over = Math.Abs(match.Ball.P.Y) < 5.5f && match.Ball.H > 2.3f;
                if (before is Phase.Penalty or Phase.Shootout) Say(Turn, 0, 4, () => [Left("SpotMissed") ? "SpotMissed" : over ? "Over" : "Wide"]);
                else Say(Event, .1f, 4, () => [over ? "Over" : "Wide"], "Name." + Name(e.Player));
                break;
            case Moment.Foul:
                Say(Aside, .5f, 2, "Foul");
                break;
            case Moment.Yellow or Moment.Red:
                Say(Turn, .4f, 5, () => [e.Kind == Moment.Red ? "Red" : "Yellow"], "Name." + Name(e.Player));
                break;
            case Moment.Penalty:
                Say(Turn, .2f, 4, "Penalty");
                break;
            case Moment.Offside:
                Say(Aside, .3f, 2, "Offside");
                break;
            case Moment.Corner:
                Say(Aside, 1, 2, "Corner");
                break;
            case Moment.Change:
                Say(Aside, 1, 8, () => ["Change." + Club(e.Player / 11)], "Name." + Name(e.Player));
                break;
            case Moment.HalfTime:
                Say(Turn, .5f, 6, "HalfTime");
                break;
            case Moment.FullTime:
                Say(Turn, .3f, 6, "FullTime");
                Say(Event, 2.4f, 8, match.Winner < 0 ? "Draw" : "Winner." + Club(match.Winner));
                break;
        }
    }

    private void Scored(int scorer)
    {
        if (match.State == Phase.Shootout)
        {
            Say(Turn, 0, 2, "GoalSpot", "Goal");
            return;
        }
        bool own = match.OwnGoal;
        int team = own ? 1 - scorer / 11 : scorer / 11;
        float far = strike.Player == scorer ? MathF.Sqrt(MathF.Pow(52.5f - Math.Abs(strike.Point.X), 2) + strike.Point.Y * strike.Point.Y) : 15;
        string how = own ? "GoalOwn" : before == Phase.Penalty ? "GoalSpot" : struckFrom == Phase.FreeKick ? "GoalFree" : strike.Kind == Kick.Header ? "GoalHeader"
            : far > 21 ? "GoalFar" : far < 7.5f ? "GoalNear" : "Goal";
        Say(Goal, 0, 3, () => Left(how) && chance.Next(3) > 0 ? [how] : ["Goal"], own ? "" : "Shout." + Name(scorer));
        int mine = match.Teams[team].Goals, theirs = match.Teams[1 - team].Goals;
        string score = mine == theirs ? "Level" : mine < theirs ? "Reply" : mine == theirs + 1 ? "Lead" : "Extend";
        Say(Event, 5.5f, 6, score + "." + Club(team));
    }

    // Once per tick of real time.
    public void Tick()
    {
        clock += 1f / 120;
        if (match.State == Phase.Shootout && !dueling)
        {
            dueling = true;
            Say(Turn, 1.5f, 5, "Shootout");
        }
        if (match.State == Phase.FreeKick && before != Phase.FreeKick && match.Shooting) Say(Aside, 1.6f, 2, "Danger");
        Chat();
        before = match.State == Phase.Play && match.Placed ? before : match.State;
        Speak();
    }

    // Quiet moments: who has the ball, a tackle, an attack, the state of the match.
    private void Chat()
    {
        if (match.State != Phase.Play || match.Placed) return;
        float quiet = clock - until;
        foreach (var p in match.Players)
        {
            if (p.LastAction != match.Tick || quiet < 1.2f) continue;
            if (p.Contact == Touch.Tackle && chance.Next(3) == 0) Say(Chatter, .3f, .8f, "Tackle");
            if (p.Contact == Touch.Block) Say(Aside, .1f, .8f, "Block");
        }
        int carrier = match.Carrier;
        if (carrier < 0 || carrier == lastCarrier) return;
        lastCarrier = carrier;
        if (waiting.Count > 0 || quiet < .8f) return;
        bool tight = match.Period < 2 && match.Minute > 80 && Math.Abs(match.Teams[0].Goals - match.Teams[1].Goals) < 2;
        float ahead = match.Players[carrier].P.X * match.Direction(carrier / 11);
        if (tight && !closing && quiet > 2)
        {
            closing = true;
            Say(Chatter, 0, 1, "LateTight");
        }
        else if (ahead > 14 && quiet > 4 && chance.Next(3) == 0) Say(Chatter, 0, .5f, "Attack");
        else if (ahead < 10 && quiet > 5 && chance.Next(2) == 0) Say(Chatter, 0, .5f, "Quiet");
        else if (carrier != named && chance.Next(4) > 0)
        {
            named = carrier;
            Say(Chatter, .1f, .5f, () => [], "Name." + Name(carrier));
        }
    }

    private void Speak()
    {
        waiting.RemoveAll(r => r.Until < clock);
        if (clock >= until && sentence.Count > 0)
        {
            Play(sentence.Dequeue());
            return;
        }
        Remark? next = null;
        foreach (var r in waiting) if (r.From <= clock && (next == null || r.Weight > next.Weight)) next = r;
        if (next == null) return;
        // An event of the same weight cuts in as well, because the one before it is over.
        bool cut = next.Weight > weight || next.Weight == weight && weight >= Event;
        if (clock < until && (!cut || until - clock < Rest)) return;
        waiting.Remove(next);
        if (next.Weight >= Event) waiting.RemoveAll(r => r.Weight < Event);
        sentence.Clear();
        weight = next.Weight;
        var line = Choose(next.Topics());
        // Without a new line left, or now and then before one, he says the name.
        if (next.Name != "" && (line == null || weight >= Turn || chance.Next(3) == 0) && Script[next.Name].FirstOrDefault() is Clip name) sentence.Enqueue(name);
        if (line != null) sentence.Enqueue(line);
        if (sentence.Count > 0) Play(sentence.Dequeue());
    }

    // Whether there is a line on this topic that has not been heard in this match.
    private bool Left(string topic) => Script[topic].Any(clip => said.GetValueOrDefault(clip).Match != matches);

    // The line of these topics that has been heard least, and never one from this match.
    private Clip? Choose(string[] topics)
    {
        Clip? best = null;
        int least = int.MaxValue, equal = 0;
        foreach (string topic in topics)
            foreach (var clip in Script[topic])
            {
                var (times, at) = said.GetValueOrDefault(clip);
                if (at == matches || times > least) continue;
                equal = times < least ? 1 : equal + 1;
                least = times;
                if (chance.Next(equal) == 0) best = clip;
            }
        if (best != null) said[best] = (least + 1, matches);
        return best;
    }

    private void Play(Clip clip)
    {
        until = clock + clip.Length + .1f;
        clipEnd = clip.Start + clip.Length;
        if (Level > 0) voice.Play(clip.Start);
        Said?.Invoke(clip.Topic, clip.Words);
    }

    // Every frame. All clips lie one after the other in one recording, so he has to be stopped at the end of each.
    public void Update(bool paused)
    {
        voice.StreamPaused = paused;
        voice.VolumeDb = Level <= 0 ? -80 : Mathf.LinearToDb(Level) + 2;
        if (voice.Playing && !paused && voice.GetPlaybackPosition() >= clipEnd) voice.Stop();
    }
}
