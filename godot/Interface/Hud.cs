using Godot;
using FootballSim;
using System;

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
        newsAt = factAt = -10000;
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

    private static readonly string[] Mentalities = ["Ultra defensive", "Defensive", "Balanced", "Attacking", "Ultra attacking"];
    private static readonly Call[] Orders = [Call.Trap, Call.Hunt, Call.Swap, Call.Join];
    private readonly bool[,] inForce = new bool[2, 4];

    private static string Name(Call call) => call switch
    {
        Call.Counter => "Counter-attack",
        Call.Pressure => "High pressure",
        Call.Possession => "Possession",
        Call.LongBall => "Long ball",
        Call.Trap => "Offside trap",
        Call.Hunt => "Team press",
        Call.Swap => "Swap wings",
        Call.Join => "Centre-back forward",
        _ => "Normal game plan"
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
            }
        }
        if (reveal > 0) Facts.Draw(paint, fixture, known, 420, 196 + 40 * (1 - Ease(reveal)), 760, match.State == Phase.Finished ? "FULL TIME" : match.IntervalTitle);
        else if (!director.Replaying) Caption();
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
        const float x = 1440, y = 96;
        paint.Box(x, y, 116, 32, Palette.Panel, 4);
        for (int i = 0; i < 4; i++) paint.Box(x + 12 + i * 7, y + 21 - i * 4, 5, 5 + i * 4, i >= bars ? Palette.Track : bars > 1 ? Palette.Accent : Palette.Warning, 1);
        paint.Text(Painter.Number(Math.Min(ms, 999)), x + 76, y + 24, 22, Palette.Ice, -1, Painter.Bold);
        paint.Text("ms", x + 81, y + 24, 21, Palette.Muted);
    }

    private void Notify()
    {
        float w = Painter.Width(Notice, 27) + 60, x = 800 - w * .5f;
        paint.Box(x, 104, w, 48, Palette.Panel, 4);
        paint.Box(x, 104, 6, 48, Palette.Warning);
        paint.Text(Notice, x, 137, 27, Palette.Ice, w);
    }

    public bool Meter;

    private void FrameRate()
    {
        double rate = Engine.GetFramesPerSecond();
        paint.Box(1452, 36, 104, 32, Palette.Panel, 4);
        paint.Text(Painter.Number(Math.Min((int)rate, 999)), 1512, 60, 22, rate < 55 ? Palette.Warning : Palette.Ice, -1, Painter.Bold);
        paint.Text("fps", 1517, 60, 21, Palette.Muted);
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
        const float x = 44, y = 36, h = 46, score = x + 224;
        paint.Box(x, y, 96, h, Palette.Ink);
        paint.Text(kicks ? "PENS" : clock, x, y + 33, 28, Palette.Ice, 96);
        paint.Box(x + 96, y, 368, h, Palette.Panel);
        paint.Box(score, y, 112, h, Palette.Ice);
        for (int t = 0; t < 2; t++)
        {
            var club = fixture.Club(t);
            // The dot or diamond is the one of this team on the radar.
            float left = t == 0 ? x + 102 : score + 112;
            paint.Box(t == 0 ? x + 96 : x + 458, y, 6, h, club.Shirt);
            paint.Man(t, t == 0 ? left + 22 : left + 100, y + h / 2, 8, Palette.Ice);
            paint.Man(t, t == 0 ? left + 22 : left + 100, y + h / 2, 6, club.Shirt);
            paint.Text(club.Short, t == 0 ? left + 32 : left, y + 33, 30, Palette.Ice, 90, Painter.Bold);
            for (int i = 0; i < reds[t]; i++) paint.Box((t == 0 ? left + 8 : left + 8) + i * 15, y + h + 5, 11, 15, Palette.Red, 2);
        }
        paint.Text(Painter.Number(known.Teams[0].Goals), score, y + 36, 36, Palette.Ink, 52, Painter.Bold);
        paint.Text(Painter.Number(known.Teams[1].Goals), score + 60, y + 36, 36, Palette.Ink, 52, Painter.Bold);
        paint.Box(score + 51, y + 22, 10, 3, Palette.Ink);
        if (!kicks && match.Added > 0 && match.Remaining <= match.Added)
        {
            int minutes = (int)Math.Ceiling(match.Added * 45.0 / (Fixture.HalfMinutes[fixture.Half] * 60 * 120));
            paint.Box(x, y + h + 2, 96, 30, Palette.Accent);
            paint.Text("+", x + 34, y + h + 25, 23, Palette.Ink, 0, Painter.Bold);
            paint.Text(Painter.Number(minutes), x + 48, y + h + 25, 23, Palette.Ink, 0, Painter.Bold);
        }
        string? note = match.State switch
        {
            Phase.Penalty => "PENALTY",
            Phase.Play when match.Advantage => "ADVANTAGE",
            _ => match.Period > 1 && match.State == Phase.Play ? "EXTRA TIME" : null
        };
        if (note != null)
        {
            paint.Box(score, y + h + 2, 112, 30, Palette.Accent);
            paint.Text(note, score, y + h + 25, 21, Palette.Ink, 112, Painter.Bold);
        }
        if (kicks) Shootout();
    }

    // The kicks from the spot: full for a goal, a cross for a miss, a ring for one still to come.
    private void Shootout()
    {
        for (int t = 0; t < 2; t++)
        {
            float y = 88 + t * 36;
            paint.Box(44, y, 224, 34, Palette.Panel);
            paint.Box(44, y, 6, 34, fixture.Club(t).Shirt);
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
        float x = 500 - (1 - open) * 60, y = director.Now == Director.View.Play && match.State != Phase.Goal ? 620 : 768, w = 600 * open;
        if (w < 40) return;
        paint.Box(x, y, w, 64, Palette.Panel);
        paint.Box(x, y, 8, 64, club.Shirt);
        paint.Box(x, y + 64, w, 34, goal ? Palette.Accent : Palette.Ice);
        if (open < .9f) return;
        paint.Crest(club, x + 50, y + 32, .48f);
        paint.Text(fixture.Player(news.Player).ToUpperInvariant(), x + 92, y + 46, 40, Palette.Ice, 0, Painter.Bold);
        paint.Text(goal ? scoreline : Painter.Number(fixture.Number(news.Player)), x + w - 24, y + 46, 40, goal ? Palette.Ice : Palette.Muted, -1, Painter.Bold);
        if (news.Kind is FootballSim.Moment.Yellow or FootballSim.Moment.Red)
            paint.Box(x + w - 100, y + 14, 26, 36, news.Kind == FootballSim.Moment.Red ? Palette.Red : Palette.Yellow, 3);
        paint.Text(title, x + 24, y + 90, 26, Palette.Ink, 0, Painter.Bold);
        paint.Text(minute, x + w - 24, y + 90, 26, Palette.Ink, -1, Painter.Bold);
    }

    private void Radar()
    {
        const float x = 667, y = 736, w = 266, h = 133;
        paint.Box(x - 10, y - 10, w + 20, h + 20, new Color(Palette.Ink, .55f), 6);
        paint.Pitch(x, y, w, h, new Color(Palette.Ice, .4f), 1.2f);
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

    private void PlayerCard(int t, float x)
    {
        int id = match.Selected[t];
        var player = match.Players[id];
        const float y = 802, w = 320;
        paint.Box(x, y, w, 50, Palette.Panel);
        paint.Box(x, y, 6, 50, fixture.Club(t).Shirt);
        paint.Text(Painter.Number(fixture.Number(id)), x + 14, y + 36, 31, Palette.Muted, 44, Painter.Bold);
        paint.Text(fixture.Player(id), x + 66, y + 35, 29, Palette.Ice);
        // The arrow over his head.
        if (fixture.Ours(t)) paint.Arrow(x + w - 24, y + 25, 0, 10, Palette.Markers[t]);
        if (player.Bookings > 0) paint.Box(x + w - 60, y + 14, 15, 21, Palette.Yellow, 2);
        // Stamina.
        paint.Bar(x, y + 50, w, 7, player.Stamina, player.Stamina > .3f ? Palette.Accent : Palette.Warning);
        // Power of the kick being held, with marks where it begins to be a lot and too much.
        float power = fixture.Ours(t) ? controls[t].Power : 0;
        if (power <= 0) return;
        paint.Box(x, y - 28, w, 20, Palette.Panel);
        paint.Bar(x + 4, y - 24, w - 8, 12, power, power > .82f ? Palette.Warning : power > .6f ? Palette.Yellow : Palette.Accent);
        foreach (float mark in Marks) paint.Box(x + 3 + (w - 8) * mark, y - 26, 2, 16, Palette.Ice);
    }
    private static readonly float[] Marks = [.6f, .82f];

    // The quick tactics on offer, laid out like the D-pad, or else the latest order.
    private void Tactics(int t, float x)
    {
        if (controls[t].Offer is Call[] offer)
        {
            paint.Box(x, 624, 320, 136, Palette.Panel, 4);
            for (int i = 0; i < 4; i++)
            {
                // Up, left, down, right. A dot stands before what is in force.
                float left = i switch { 1 => x, 3 => x + 160, _ => x + 80 }, line = 624 + (i switch { 0 => 40, 2 => 114, _ => 77 });
                bool on = match.InForce(t, offer[i]);
                paint.Text(Name(offer[i]), left, line, 24, on ? Palette.Accent : Palette.Ice, 160);
                if (on) paint.Dot(left + 72 - Painter.Width(Name(offer[i]), 24) / 2, line - 8, 4, Palette.Accent);
            }
            return;
        }
        float age = (tape.Now + ahead - told[t].At) / 120;
        if (age > 2.6f) return;
        float open = Ease(age * 6) * Ease((2.6f - age) * 4), y = 728;
        paint.Box(x, y, 320 * open, 40, Palette.Panel);
        if (open < .9f) return;
        paint.Text(told[t].Text, x + 18, y + 29, 26, Palette.Ice);
        for (int i = 0; i < Mentalities.Length; i++)
            paint.Box(x + 222 + i * 17, y + 14, 13, 12, i <= told[t].Mentality + Match.Boldest ? Palette.Accent : Palette.Track);
    }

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
        float x = 800 - w * .5f, y = director.Now == Director.View.Play ? 672 : 736;
        paint.Box(x, y, w, 46, Palette.Panel, 4);
        x += 20;
        foreach (var (key, what) in keys) x = paint.Prompt(Prompts.Of(key, who), what, x, y + 23, Palette.Ice) + 26;

        (string, string)[]? Free() => match.Shooting ? ours ? AtGoal : InWall : match.Crossing && ours ? IntoBox : null;
    }

    private void Skip()
    {
        string button = controls[fixture.Seat].Gamepad ? "A" : "Enter";
        float w = Painter.PromptWidth(button, "Skip") + 28;
        paint.Box(1556 - w, 812, w, 46, Palette.Panel, 4);
        paint.Prompt(button, "Skip", 1556 - w + 14, 835, Palette.Ice);
    }

    private void ReplayTag()
    {
        paint.Box(1420, 36, 136, 44, Palette.Panel);
        paint.Box(1420, 36, 6, 44, Palette.Accent);
        paint.Text("REPLAY", 1426, 68, 29, Palette.Ice, 130, Painter.Bold);
        if (director.Scene is not Reel.Scene scene) return;
        // Whose moment it was: of a save the keeper's.
        var club = fixture.Club(scene.What.Player / 11);
        const float x = 44, y = 802, w = 480;
        paint.Box(x, y, w, 56, Palette.Panel);
        paint.Box(x, y, 6, 56, club.Shirt);
        paint.Crest(club, x + 44, y + 28, .42f);
        paint.Text(fixture.Player(scene.What.Player).ToUpperInvariant(), x + 82, y + 40, 34, Palette.Ice, 0, Painter.Bold);
        paint.Text(scene.Minute, x + w - 22, y + 39, 30, Palette.Muted, -1, Painter.Bold);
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
            float w = 980 * open, x = 800 - w * .5f;
            paint.Box(x, 636, w, 124, Palette.Panel);
            paint.Box(x, 760, w, 40, Palette.Accent);
            if (open < .92f) return;
            for (int side = 0; side < 2; side++)
            {
                var club = fixture.Club(side);
                paint.Box(side == 0 ? x : x + w - 8, 636, 8, 124, club.Shirt);
                paint.Crest(club, side == 0 ? 386 : 1214, 698, .98f);
                paint.Text(club.Name.ToUpperInvariant(), side == 0 ? 452 : 858, 721, 62, Palette.Ice, 290, Painter.Bold);
            }
            paint.Text("V", 755, 714, 44, Palette.Muted, 90, Painter.Bold);
            paint.Text($"KICK OFF CUP  -  {fixture.Club(0).Name.ToUpperInvariant()} PARK", x, 789, 27, Palette.Ink, w, Painter.Bold);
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
        const float y = 500, h = 300;
        float w = 1240 * open, x = 800 - w * .5f;
        paint.Box(x, y, w, h, Palette.Panel, 4);
        paint.Box(x, y, w, 6, club.Shirt);
        if (open < .94f) return;
        paint.Crest(club, x + 84, y + 78, .9f);
        paint.Text(club.Name.ToUpperInvariant(), x + 150, y + 74, 56, Palette.Ice, 0, Painter.Bold);
        var side = fixture.Teams[team];
        paint.Text($"{Fixture.Shapes[(int)side.Shape]}     overall {side.Rating}", x + 152, y + 112, 28, Palette.Accent, 0, Painter.Bold);
        for (int i = 0; i < 11; i++)
        {
            float left = x + 40 + i / 4 * 264, top = y + 174 + i % 4 * 35;
            paint.Text(Painter.Number(side.Players[i].Number), left, top, 28, Palette.Muted, 32, Painter.Bold);
            paint.Text(fixture.Player(team * 11 + i), left + 42, top, 28, Palette.Ice);
            paint.Text(side.Position(i).ToString(), left + 158, top, 23, Palette.Muted);
            paint.Text(Painter.Number(side.Overall(i)), left + 206, top, 28, Palette.Ice, 0, Painter.Bold);
        }
        // The formation, attacking to the right.
        paint.Formation(fixture, team, x + w - 400, y + 34, 366, 236);
    }
}
