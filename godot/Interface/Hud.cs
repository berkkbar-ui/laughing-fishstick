using Godot;
using FootballSim;
using System;
using System.Collections.Generic;

// The television graphics over a match: score bug, captions, line-ups, statistics, radar and the wipe before a replay.
internal sealed class Hud
{
    private readonly Painter paint;
    // Who plays each side.
    private Controls[] controls = [];
    private Match match = null!, known = null!;
    private Fixture fixture = null!;
    private Director director = null!;
    private Tape tape = null!;
    // The caption at the bottom of the picture.
    private Incident news;
    private int newsAt;
    private float newsAge = 99, reveal;
    private string clock = "00:00", minute = "", scoreline = "";
    private int clockSeconds = -1;
    private readonly int[] reds = new int[2];
    // The latest word to the side at each controller, and when it was given.
    private readonly (int Mentality, Call Plan, string Text, int At)[] told = new (int, Call, string, int)[2];

    // What is on screen besides the match itself.
    public bool Shown { get => paint.Board.Visible; set => paint.Board.Visible = value; }
    public float IntroTime = -1;
    private float ahead;

    public Hud(CanvasLayer layer) => paint = new Painter(layer, Draw);

    // known: the same match as far as it is certain, from which the score and the news come. pads: who plays each side.
    public void Load(Match m, Match known, Fixture f, Director d, Tape t, Controls[] pads)
    {
        (match, this.known, fixture, director, tape, controls) = (m, known, f, d, t, pads);
        (Line, Notice) = (null, "");
        newsAt = factAt = changedAt = -10000;
        changes.Clear();
        (clockSeconds, fact, factMinute) = (-1, -1, 0);
        Array.Clear(goals);
        Array.Clear(reds);
        for (int side = 0; side < 2; side++) told[side] = (0, m.Strategy(side), "", -10000);
        known.Happened += Hear;
    }

    private void Hear(Incident e)
    {
        if (e.Kind == FootballSim.Moment.Red) reds[e.Player / 11]++;
        // The row of kicks tells the story of a shootout.
        if (known.State == Phase.Shootout) return;
        if (e.Kind == FootballSim.Moment.Change)
        {
            if (tape.Now - changedAt > ChangeShown * 120) changes.Clear();
            (changedAt, changedBy) = (tape.Now, e.Player / 11);
            changes.Add((changedBy, fixture.Player(e.Player), fixture.Named(changedBy, e.Other)));
            return;
        }
        if (e.Kind is not (FootballSim.Moment.Goal or FootballSim.Moment.Yellow or FootballSim.Moment.Red or FootballSim.Moment.Offside or FootballSim.Moment.Penalty)) return;
        news = e;
        newsAt = tape.Now;
        if (e.Kind == FootballSim.Moment.Goal) headline = Headline(e);
        minute = $"{(int)known.Minute + 1}'";
        scoreline = $"{known.Teams[0].Goals} - {known.Teams[1].Goals}";
    }

    // fraction: how far the picture is past the last tick.
    public void Update(float fraction)
    {
        newsAge = (tape.Now + fraction - newsAt) / 120;
        ahead = fraction;
        bool panel = match.State is Phase.Interval or Phase.Finished && director.Now == Director.View.Ground;
        reveal = panel ? Mathf.Clamp((director.Shown + fraction) / 60, 0, 1) : 0;
        for (int t = 0; t < 2; t++) if (fixture.Ours(t)) Listen(t);
        paint.Board.QueueRedraw();
    }

    // Who has come on for whom at the latest stoppage.
    private readonly List<(int Team, string On, string Off)> changes = [];
    private int changedAt, changedBy;
    private const float ChangeShown = 5.5f;

    // The minute of a match as the clock in the corner shows it.
    public static string Clock(Match match) => match.State == Phase.Interval ? match.IntervalTitle : $"{(int)match.Minute + 1}'";

    public static readonly string[] Mentalities = ["Ultra defensive", "Defensive", "Balanced", "Attacking", "Ultra attacking"];
    private static readonly Call[] Orders = [Call.Trap, Call.Hunt, Call.Swap, Call.Join];
    private readonly bool[,] inForce = new bool[2, 4];

    public static string Name(Call call) => call switch
    {
        Call.Counter => "Counter-attack",
        Call.Pressure => "High pressure",
        Call.Possession => "Possession",
        Call.LongBall => "Long ball",
        Call.Trap => "Offside trap",
        Call.Hunt => "Team press",
        Call.Swap => "Swap wings",
        Call.Join => "Centre-back forward",
        _ => "Balanced"
    };

    // Notice a change of mentality, plan or order, to show it for a moment.
    private void Listen(int t)
    {
        var (mentality, plan) = (match.Mentality(t), match.Strategy(t));
        if (mentality != told[t].Mentality) told[t] = (mentality, plan, Mentalities[mentality + Match.Boldest], tape.Now);
        else if (plan != told[t].Plan) told[t] = (mentality, plan, Name(plan), tape.Now);
        for (int i = 0; i < Orders.Length; i++)
        {
            bool on = match.InForce(t, Orders[i]);
            if (on && !inForce[t, i]) told[t] = (mentality, plan, Name(Orders[i]), tape.Now);
            inForce[t, i] = on;
        }
    }

    private static float Ease(double t) => Mathf.SmoothStep(0, 1, Mathf.Clamp((float)t, 0, 1));

    private void Draw()
    {
        if (match == null) return;
        if (Meter) FrameRate();
        if (IntroTime >= 0)
        {
            Intro();
            return;
        }
        if (director.Replaying) ReplayTag();
        else
        {
            ScoreBug();
            if (director.Now is Director.View.Play or Director.View.Taker or Director.View.Box && match.State != Phase.Goal)
            {
                // Behind a dead ball the radar would only hide it.
                if (director.Now == Director.View.Play) Radar();
                PlayerCard(0, 44);
                PlayerCard(1, 1236);
                for (int t = 0; t < 2; t++) if (fixture.Ours(t)) Tactics(t, t == 0 ? 44 : 1236);
                DeadBall();
                if (match.State != Phase.Shootout) Fact();
                Offer();
            }
        }
        if (reveal > 0) Facts.Draw(paint, fixture, known, 420, 196 + 40 * (1 - Ease(reveal)), 760, match.State == Phase.Finished ? "FULL TIME" : match.IntervalTitle);
        else if (!director.Replaying)
        {
            Caption();
            Changes();
        }
        if (match.Break > 60 && match.State is Phase.Goal or Phase.Interval) Skip();
        Wipe();
        if (Line != null) Connection();
        if (Notice != "") Notify();
    }

    // The line of an online match, to show how good it is, and what there is to say about it.
    public Netplay? Line;
    public string Notice = "";

    // Four bars, one less for each 50 ms that a command takes there and back, and the time itself.
    private void Connection()
    {
        if (Line!.Link != Link.Playing) return;
        int ms = (int)(Line.Trip * 1000), bars = Line.Waiting ? 0 : Math.Clamp(4 - ms / 50, 1, 4);
        const float x = 1440, y = 92;
        paint.Box(x, y, 116, 32, new(Palette.Ink, .7f), 8);
        for (int i = 0; i < 4; i++) paint.Box(x + 12 + i * 7, y + 21 - i * 4, 5, 5 + i * 4, i >= bars ? Palette.Track : bars > 1 ? Palette.Accent : Palette.Warning, 1);
        paint.Text(Painter.Number(Math.Min(ms, 999)), x + 78, y + 23, 20, Palette.Ice, -1, Painter.Bold);
        paint.Text("ms", x + 83, y + 22, 15, Palette.Muted);
    }

    private void Notify()
    {
        float w = Painter.Width(Notice, 20) + 84, x = 800 - w * .5f;
        paint.Glass(x, 104, w, 50);
        paint.Icon(Icon.Wait, x + 30, 129, 24, Palette.Warning);
        paint.Text(Notice, x + 54, 136, 20, Palette.Ice);
    }

    public bool Meter;

    private void FrameRate()
    {
        double rate = Engine.GetFramesPerSecond();
        paint.Box(1452, 36, 104, 32, new(Palette.Ink, .7f), 8);
        paint.Text(Painter.Number(Math.Min((int)rate, 999)), 1514, 59, 20, rate < 55 ? Palette.Warning : Palette.Ice, -1, Painter.Bold);
        paint.Text("fps", 1519, 58, 15, Palette.Muted);
    }

    private void ScoreBug()
    {
        int seconds = match.Clock <= 240 && match.State == Phase.KickOff
            ? (match.Period < 2 ? match.Period * 45 : 90 + 15 * (match.Period - 2)) * 60 : (int)(match.Minute * 60);
        if (seconds != clockSeconds)
        {
            clockSeconds = seconds;
            clock = $"{seconds / 60:00}:{seconds % 60:00}";
        }
        bool kicks = match.State == Phase.Shootout || match.Teams[0].Kicks + match.Teams[1].Kicks > 0;
        const float x = 44, y = 34, h = 44, time = 92, side = 118, middle = 104, score = x + time + side, w = time + 2 * side + middle;
        paint.Glass(x, y, w, h, 9);
        paint.Text(kicks ? "PENS" : clock, x, y + 31, 26, Palette.Ice, time, Painter.Bold);
        for (int t = 0; t < 2; t++)
        {
            var club = fixture.Club(t);
            float left = t == 0 ? x + time : score + middle;
            // A block in the colours of the club, and at its outer edge the dot or diamond that it has on the radar.
            paint.Box(left, y, side, h, club.Shirt);
            paint.Fade(left, y, side, h, 0, new(1, 1, 1, .14f), new(0, 0, 0, .16f));
            paint.Box(t == 0 ? left : left + side - 5, y, 5, h, club.Second);
            float legend = t == 0 ? left + 19 : left + side - 19;
            paint.Man(t, legend, y + h / 2, 7, club.Print);
            paint.Man(t, legend, y + h / 2, 4.6f, club.Shirt);
            paint.Text(club.Short, t == 0 ? left + 26 : left + 4, y + 33, 31, club.Print, side - 30, Painter.Bold);
            for (int i = 0; i < reds[t]; i++) paint.Box(left + 8 + i * 15, y + h + 6, 11, 15, Palette.Red, 2);
        }
        paint.Text(Painter.Number(known.Teams[0].Goals), score, y + 35, 37, Palette.Ice, middle / 2 - 4, Painter.Bold);
        paint.Text(Painter.Number(known.Teams[1].Goals), score + middle / 2 + 4, y + 35, 37, Palette.Ice, middle / 2 - 4, Painter.Bold);
        paint.Box(score + middle / 2 - 5, y + h / 2 - 1, 10, 3, Palette.Muted, 1);
        if (!kicks && match.Added > 0 && match.Remaining <= match.Added)
        {
            int minutes = (int)Math.Ceiling(match.Added * 45.0 / (Fixture.HalfMinutes[fixture.Half] * 60 * 120));
            paint.Box(x + 14, y + h + 5, time - 28, 27, Palette.Accent, 8);
            paint.Text("+", x + 29, y + h + 26, 22, Palette.Ink, 0, Painter.Bold);
            paint.Text(Painter.Number(minutes), x + 43, y + h + 26, 22, Palette.Ink, 0, Painter.Bold);
        }
        string? note = match.State switch
        {
            Phase.Penalty => "PENALTY",
            Phase.Play when match.Advantage => "ADVANTAGE",
            _ => match.Period > 1 && match.State == Phase.Play ? "EXTRA TIME" : null
        };
        if (note != null)
        {
            float wide = Painter.Width(note, 20, Painter.Bold) + 26;
            paint.Box(score + middle / 2 - wide / 2, y + h + 5, wide, 27, Palette.Accent, 8);
            paint.Text(note, score + middle / 2 - wide / 2, y + h + 25, 20, Palette.Ink, wide, Painter.Bold);
        }
        if (kicks) Shootout();
    }

    // The kicks from the spot: full for a goal, a cross for a miss, a ring for one still to come.
    private void Shootout()
    {
        for (int t = 0; t < 2; t++)
        {
            float y = 88 + t * 36;
            paint.Box(44, y, 224, 33, new(Palette.Ink, .78f), 8);
            paint.Box(50, y + 7, 4, 19, fixture.Club(t).Shirt, 2);
            paint.Text(fixture.Club(t).Short, 60, y + 25, 23, Palette.Ice, 0, Painter.Bold);
            var s = match.Teams[t];
            paint.Text(Painter.Number(s.Penalties), 256, y + 25, 25, Palette.Ice, -1, Painter.Bold);
            for (int i = 0; i < Math.Max(5, s.Kicks) && i < 7; i++)
            {
                float x = 120 + i * 17;
                if (i >= s.Kicks + (match.Taken(t) ? 1 : 0)) paint.Arc(x, y + 17, 5, 0, Mathf.Tau, Palette.Muted, 1.5f);
                else if ((s.Converted >> i & 1) != 0) paint.Dot(x, y + 17, 6, Palette.Accent);
                else for (int way = -1; way < 2; way += 2) paint.Line(x - 5, y + 17 - 5 * way, x + 5, y + 17 + 5 * way, Palette.Warning, 3);
            }
        }
    }

    // What a goal means: how many the scorer has now, or what it does to the match.
    private readonly int[] goals = new int[22];
    private string headline = "";
    private string Headline(Incident e)
    {
        int side = known.ScoringTeam, lead = known.Teams[side].Goals - known.Teams[1 - side].Goals;
        if (e.Player / 11 != side) return "OWN GOAL";
        int mine = ++goals[e.Player];
        return mine == 3 ? "HAT-TRICK" : mine > 3 ? $"{mine} GOALS TODAY" : lead == 0 ? "EQUALISER" : lead == 1 && known.Minute >= 80 ? "LATE GOAL" : mine == 2 ? "SECOND GOAL TODAY" : "GOAL";
    }

    // Every ten minutes or so, when the ball is out of play, one figure of the match under the score.
    private int fact, factAt;
    private float factMinute;
    private void Fact()
    {
        double age = (tape.Now - factAt + ahead) / 120.0;
        if (age > 4.5 && known.Minute - factMinute >= 10 && match.State is Phase.GoalKick or Phase.Corner or Phase.Throw or Phase.FreeKick && newsAge > 5)
        {
            (factAt, factMinute, fact, age) = (tape.Now, (float)known.Minute, (fact + 1) % Facts.Strips, 0);
        }
        if (age < 4.5) Facts.Strip(paint, fixture, known, fact, 44, 118, Ease(age * 4) * Ease((4.5 - age) * 4));
    }

    // Name and news slide in at the bottom for a few seconds.
    private void Caption()
    {
        float hold = news.Kind == FootballSim.Moment.Goal ? 6.5f : 4;
        if (newsAge < .35 || newsAge > hold) return;
        float open = Ease((newsAge - .35f) * 3) * Ease((hold - newsAge) * 3);
        bool goal = news.Kind == FootballSim.Moment.Goal;
        int team = goal ? known.ScoringTeam : news.Player / 11;
        var club = fixture.Club(team);
        string title = news.Kind switch
        {
            FootballSim.Moment.Goal => headline,
            FootballSim.Moment.Yellow => "YELLOW CARD",
            FootballSim.Moment.Red => "RED CARD",
            FootballSim.Moment.Penalty => "PENALTY",
            _ => "OFFSIDE"
        };
        // As low as it can be, above the radar when that is shown.
        bool low = director.Now != Director.View.Play || match.State == Phase.Goal;
        if (goal) Banner(club, title, open, low ? 700 : 590);
        else
        {
            const float w = 520, h = 76;
            float x = 800 - w / 2 - (1 - open) * 50, y = low ? 770 : 640;
            if (open < .05f) return;
            paint.Glass(x, y, w * open, h);
            if (open < .92f) return;
            paint.Crest(club, x + 44, y + h / 2, .5f);
            paint.Text(fixture.Player(news.Player).ToUpperInvariant(), x + 86, y + 39, 34, Palette.Ice, 0, Painter.Head);
            bool card = news.Kind is FootballSim.Moment.Yellow or FootballSim.Moment.Red;
            if (card) paint.Box(x + 88, y + 49, 11, 15, news.Kind == FootballSim.Moment.Red ? Palette.Red : Palette.Yellow, 2);
            paint.Text(title, x + (card ? 106 : 87), y + 63, 16, Palette.Muted);
            paint.Text(minute, x + w - 24, y + 49, 32, Palette.Accent, -1, Painter.Bold);
        }
    }

    // A goal: across the picture in the colours of the club, with the scorer in large letters.
    private void Banner(Club club, string title, float open, float y)
    {
        const float w = 860, h = 120;
        float x = 800 - w / 2, wide = w * open;
        if (open < .03f) return;
        float left = 800 - wide / 2;
        paint.Glow(left, y, wide, h, 14, new(0, 0, 0, .4f), 24);
        paint.Box(left, y, wide, h, club.Shirt, 14);
        paint.Fade(left, y, wide, h, 13, new(1, 1, 1, .12f), new(0, 0, 0, .22f));
        if (open < .9f) return;
        paint.Slant(x + 128, y, 7, h, club.Second, .22f);
        paint.Slant(x + 142, y, 3, h, club.Second, .22f);
        paint.Crest(club, x + 74, y + h / 2, .86f);
        paint.Text(title, x + 184, y + 42, 28, new(club.Print, .82f), 0, Painter.Head);
        paint.Text(fixture.Player(news.Player).ToUpperInvariant(), x + 182, y + 99, 66, club.Print, 0, Painter.Head);
        paint.Box(x + w - 208, y, 208, h, new(Palette.Ink, .86f), 14);
        paint.Text(scoreline, x + w - 208, y + 66, 58, Palette.Ice, 208, Painter.Bold);
        paint.Text(minute, x + w - 208, y + 100, 22, Palette.Accent, 208, Painter.Bold);
    }

    // Who comes on and who goes off.
    private void Changes()
    {
        double age = (tape.Now - changedAt + ahead) / 120.0;
        if (age > ChangeShown || changes.Count == 0) return;
        float open = Ease(age * 4) * Ease((ChangeShown - age) * 4), w = 430, h = 58 * changes.Count + 12, x = 44 - (1 - open) * 40, y = 690 - h;
        if (open < .3f) return;
        paint.Glass(x, y, w, h);
        for (int i = 0; i < changes.Count; i++)
        {
            var (team, on, off) = changes[i];
            float line = y + 8 + i * 58;
            paint.Crest(fixture.Club(team), x + 34, line + 28, .4f);
            paint.Icon(Icon.Up, x + 76, line + 17, 20, Palette.Accent);
            paint.Text(on, x + 94, line + 24, 20, Palette.Ice);
            paint.Icon(Icon.Down, x + 76, line + 41, 20, Palette.Warning);
            paint.Text(off, x + 94, line + 47, 17, Palette.Muted, 0, Painter.Medium);
        }
        paint.Text("CHANGE", x + w - 20, y + 32, 22, Palette.Muted, -1, Painter.Head);
    }

    // A tired man and who could replace him, on offer whenever the ball is out of play. Two buttons bring him on, without a menu.
    private void Offer()
    {
        for (int t = 0; t < 2; t++)
        {
            if (!fixture.Ours(t) || !match.Halted || match.Fresher(t) is not (>= 0 and var id, var bench)) continue;
            string text = $"{fixture.Named(t, match.Lineup(t).Bench[bench].Number)} for {fixture.Player(id)}", key = Prompts.Of("RT+A", controls[t]);
            float w = Painter.PromptWidth(key, text) + 64, x = t == 0 ? 44 : 1556 - w;
            paint.Glass(x, 738, w, 42, 10);
            paint.Icon(Icon.Trade, x + 26, 759, 24, Palette.Accent);
            paint.Prompt(key, text, x + 46, 760, Palette.Ice);
        }
    }

    private void Radar()
    {
        const float w = 236, h = 150, x = 800 - w / 2, y = 728;
        paint.Fade(x - 12, y - 12, w + 24, h + 24, 14, new(Palette.Ink, .34f), new(Palette.Ink, .62f));
        paint.Pitch(x, y, w, h, new Color(Palette.Ice, .34f), 1.1f);
        for (int i = 0; i < 22; i++)
        {
            var p = match.Players[i];
            if (p.SentOff) continue;
            float px = x + w * (.5f + p.P.X / 105), py = y + h * (.5f - p.P.Y / 68);
            if (i == match.Selected[p.Team] && fixture.Ours(p.Team)) paint.Dot(px, py, 9, Palette.Markers[p.Team]);
            paint.Man(p.Team, px, py, 6, Palette.Ice);
            paint.Man(p.Team, px, py, 4.8f, p.Keeper ? fixture.Keeper(p.Team) : fixture.Club(p.Team).Shirt);
        }
        float bx = x + w * (.5f + match.Ball.P.X / 105), by = y + h * (.5f - match.Ball.P.Y / 68);
        paint.Dot(bx, by, 4.6f, Palette.Ink);
        paint.Dot(bx, by, 3.4f, Colors.White);
    }

    // Who is under control on each side: his number and name, how fresh he is, and how hard the kick will be that is being held.
    private void PlayerCard(int t, float x)
    {
        int id = match.Selected[t];
        var player = match.Players[id];
        const float y = 800, w = 320, h = 50;
        bool left = t == 0;
        paint.Fade(x - 14, y, w + 28, h, 10, new(Palette.Ink, left ? .86f : .1f), new(Palette.Ink, left ? .1f : .86f), true);
        float at = left ? x + 26 : x + w - 26;
        paint.Jersey(fixture.Club(t), player.Keeper ? fixture.Keeper(t) : null, at, y + 25, .4f, fixture.Number(id));
        paint.Text(fixture.Player(id).ToUpperInvariant(), left ? x + 60 : x + w - 60, y + 30, 31, Palette.Ice, left ? 0 : -1, Painter.Head);
        // The arrow over his head.
        float name = Painter.Width(fixture.Player(id).ToUpperInvariant(), 31, Painter.Head);
        if (fixture.Ours(t)) paint.Arrow(left ? x + 78 + name : x + w - 78 - name, y + 19, 0, 8, Palette.Markers[t]);
        if (player.Bookings > 0) paint.Box(left ? x + 94 + name : x + w - 106 - name, y + 10, 12, 17, Palette.Yellow, 2);
        // His breath, and behind it what is left of it for the match.
        float bar = left ? x + 61 : x + w - 61 - 170, full = left ? bar : bar + 170;
        paint.Box(bar, y + 38, 170, 5, new(Palette.Track, .9f), 2);
        Length(player.Fresh, new(Palette.Ice, .34f));
        Length(player.Stamina, player.Stamina > .3f ? Palette.Accent : Palette.Warning);
        // Power of the kick being held, with marks where it begins to be a lot and too much.
        float power = fixture.Ours(t) ? controls[t].Power : 0;
        if (power <= 0) return;
        paint.Box(x, y - 26, w, 18, new(Palette.Ink, .8f), 9);
        float inside = w - 8;
        paint.Box(x + 4, y - 22, Mathf.Max(10, inside * power), 10, power > .82f ? Palette.Warning : power > .6f ? Palette.Yellow : Palette.Accent, 5);
        foreach (float mark in Marks) paint.Box(x + 3 + inside * mark, y - 24, 2, 14, Palette.Ice);

        void Length(float share, Color color)
        {
            float wide = 170 * share;
            if (wide > 5) paint.Box(left ? full : full - wide, y + 38, wide, 5, color, 2);
        }
    }
    private static readonly float[] Marks = [.6f, .82f];

    // The quick tactics on offer, laid out like the D-pad, or else the latest order.
    private void Tactics(int t, float x)
    {
        if (controls[t].Offer is Call[] offer)
        {
            paint.Glass(x, 604, 320, 156);
            for (int i = 0; i < 4; i++)
            {
                // Up, left, down, right, each with its key. A dot stands before what is in force.
                float left = i switch { 1 => x, 3 => x + 160, _ => x + 80 }, line = 604 + (i switch { 0 => 28, 2 => 122, _ => 75 });
                bool on = match.InForce(t, offer[i]);
                string key = Prompts.Name(controls[t].Bindings[(int)Button.TacticUp + i]);
                float cap = Math.Max(24, Painter.Width(key, 17, Painter.Bold) + 12);
                paint.Box(left + 80 - cap / 2, line - 17, cap, 22, on ? Palette.Accent : Palette.Ice, 6);
                if (controls[t].Gamepad) paint.Icon(Way[i], left + 80, line - 6, 17, Palette.Ink);
                else paint.Text(key, left + 80 - cap / 2, line, 17, Palette.Ink, cap, Painter.Bold);
                paint.Text(Name(offer[i]), left, line + 25, 15, on ? Palette.Accent : Palette.Ice, 160);
            }
            return;
        }
        float age = (tape.Now + ahead - told[t].At) / 120;
        if (age > 2.6f) return;
        float open = Ease(age * 6) * Ease((2.6f - age) * 4), y = 722;
        if (open < .05f) return;
        paint.Glass(x, y, 320 * open, 42, 10);
        if (open < .9f) return;
        paint.Text(told[t].Text, x + 18, y + 28, 18, Palette.Ice);
        for (int i = 0; i < Mentalities.Length; i++)
            paint.Box(x + 222 + i * 17, y + 18, 13, 6, i <= told[t].Mentality + Match.Boldest ? Palette.Accent : Palette.Track, 3);
    }
    private static readonly string[] Way = [Icon.Up, Icon.Left, Icon.Down, Icon.Right];

    private static readonly (string Key, string What)[]
        AtGoal = [("L", "Aim"), ("R", "Run-up"), ("B", "Curl"), ("LB+B", "Drive"), ("X", "Cross"), ("A", "Pass")],
        IntoBox = [("L", "Aim"), ("X", "Cross"), ("A", "Short"), ("LT", "Call a man short"), ("LB", "Take over a man")],
        InWall = [("Y", "Jump"), ("LT / RT", "Move across"), ("RB", "Creep forward"), ("A", "Charge")],
        FromSpot = [("R", "Run-up"), ("L up", "Start"), ("L", "Aim"), ("B", "Height and power"), ("LT / RT", "Slow / fast")],
        OnLine = [("L", "Move"), ("R", "Dive")],
        ByLine = [("L", "Walk, aim"), ("A", "Short"), ("X", "Long"), ("LB", "Take over a man")];

    // What the buttons do while the ball is dead, for whoever has a say in it.
    private void DeadBall()
    {
        int side = match.State is Phase.Penalty or Phase.Shootout ? match.PenaltyTeam : match.Last / 11;
        bool ours = fixture.Ours(side);
        var keys = match.State switch
        {
            Phase.Penalty or Phase.Shootout => ours ? FromSpot : OnLine,
            Phase.Throw => ours ? ByLine : null,
            Phase.Corner or Phase.FreeKick => Free(),
            Phase.Play when match.Placed => match.Throwing ? ours ? ByLine : null : Free(),
            _ => null
        };
        if (keys == null) return;
        // As they are called on what this side has in its hands.
        var who = controls[ours ? side : 1 - side];
        float w = 14;
        foreach (var (key, what) in keys) w += Painter.PromptWidth(Prompts.Of(key, who), what) + 26;
        float x = 800 - w * .5f, y = director.Now == Director.View.Play ? 658 : 740;
        paint.Glass(x, y, w, 46, 12);
        x += 20;
        foreach (var (key, what) in keys) x = paint.Prompt(Prompts.Of(key, who), what, x, y + 23, Palette.Ice) + 26;

        (string, string)[]? Free() => match.Shooting ? ours ? AtGoal : InWall : match.Crossing && ours ? IntoBox : null;
    }

    private void Skip()
    {
        string button = controls[fixture.Seat].Gamepad ? "A" : "Enter";
        float w = Painter.PromptWidth(button, "Skip") + 28;
        paint.Glass(1556 - w, 812, w, 46, 12);
        paint.Prompt(button, "Skip", 1556 - w + 14, 835, Palette.Ice);
    }

    private void ReplayTag()
    {
        paint.Glass(1412, 34, 144, 44, 9);
        paint.Slant(1424, 44, 6, 24, Palette.Accent, .22f);
        paint.Text("REPLAY", 1430, 68, 31, Palette.Ice, 122, Painter.Head);
        if (director.Scene is not Reel.Scene scene) return;
        // Whose moment it was: of a save the keeper's.
        var club = fixture.Club(scene.What.Player / 11);
        const float x = 44, y = 790, w = 420, h = 64;
        paint.Glass(x, y, w, h);
        paint.Crest(club, x + 40, y + h / 2, .44f);
        paint.Text(fixture.Player(scene.What.Player).ToUpperInvariant(), x + 78, y + 45, 38, Palette.Ice, 0, Painter.Head);
        paint.Text(scene.Minute, x + w - 22, y + 43, 30, Palette.Accent, -1, Painter.Bold);
    }

    // Slanted bands in the club's colours cross the picture and hide the cut.
    private void Wipe()
    {
        float p = director.Wipe(ahead);
        if (p < 0) return;
        var club = fixture.Club(match.State == Phase.Goal ? match.ScoringTeam : 0);
        float at = Mathf.Lerp(-3300, 1700, Mathf.SmoothStep(0, 1, p));
        paint.Slant(at, -10, 3100, 920, club.Trim, .4f);
        paint.Slant(at + 90, -10, 2920, 920, club.Shirt, .4f);
        paint.Slant(at + 240, -10, 2620, 920, Palette.Ink, .4f);
        paint.Crest(club, at + 1550 + 184, 450, 2.3f);
    }

    // Titles over the scenes before the match.
    private void Intro()
    {
        float t = IntroTime;
        Skip();
        if (t < Parade.Flyover)
        {
            float open = Ease(t * 1.6 - .5) * Ease((Parade.Flyover - t) * 3);
            if (open <= 0) return;
            float w = 980 * open, x = 800 - w * .5f, y = 634;
            paint.Glass(x, y, w, 150, 16);
            if (open < .92f) return;
            for (int side = 0; side < 2; side++)
            {
                var club = fixture.Club(side);
                paint.Fade(side == 0 ? x + 1 : x + w / 2, y + 1, w / 2 - 1, 104, side == 0 ? 0 : 0, new(club.Shirt, side == 0 ? .7f : 0), new(club.Shirt, side == 0 ? 0 : .7f), true);
                paint.Crest(club, side == 0 ? 384 : 1216, y + 54, .86f);
                paint.Text(club.Name.ToUpperInvariant(), side == 0 ? 446 : 854, y + 78, 64, Palette.Ice, 300, Painter.Head);
            }
            paint.Text("V", 755, y + 70, 40, Palette.Muted, 90, Painter.Head);
            paint.Text($"Kick Off Cup at {fixture.Club(0).Name} Park", x, y + 134, 19, Palette.Accent, w);
            return;
        }
        t -= Parade.Flyover + Parade.Walkout;
        if (t < 0) return;
        int team = t < Parade.Line ? 0 : 1;
        if (team == 1) t -= Parade.Line;
        LineUp(team, Ease(t * 2 - .3) * Ease((Parade.Line - t) * 3));
    }

    private void LineUp(int team, float open)
    {
        if (open <= 0) return;
        var club = fixture.Club(team);
        const float y = 500, h = 310;
        float w = 1240 * open, x = 800 - w * .5f;
        paint.Glass(x, y, w, h, 16);
        if (open < .94f) return;
        paint.Fade(x + 1, y + 1, w - 2, 120, 15, new(club.Shirt, .5f), new(club.Shirt, 0));
        paint.Crest(club, x + 80, y + 70, .86f);
        paint.Text(club.Name.ToUpperInvariant(), x + 144, y + 74, 62, Palette.Ice, 0, Painter.Head);
        var side = fixture.Teams[team];
        paint.Text($"{Fixture.Shapes[(int)side.Shape]}     overall {side.Rating}", x + 146, y + 104, 20, Palette.Ice);
        for (int i = 0; i < 11; i++)
        {
            float left = x + 40 + i / 4 * 268, top = y + 172 + i % 4 * 35;
            paint.Text(Painter.Number(side.Players[i].Number), left, top, 26, Palette.Accent, 32, Painter.Bold);
            paint.Text(fixture.Player(team * 11 + i), left + 42, top - 1, 20, Palette.Ice);
            paint.Text(side.Position(i).ToString(), left + 170, top - 1, 15, Palette.Muted, 0, Painter.Medium);
            paint.Text(Painter.Number(side.Overall(i)), left + 212, top, 26, Palette.Ice, 0, Painter.Bold);
        }
        // The formation, attacking to the right.
        paint.Formation(fixture, team, x + w - 390, y + 34, 360, 246);
    }
}
