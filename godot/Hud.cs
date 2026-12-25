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
        newsAt = -10000;
        clockSeconds = -1;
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
                PlayerCard(0, 40);
                PlayerCard(1, 1240);
                for (int t = 0; t < 2; t++) if (fixture.Ours(t)) Tactics(t, t == 0 ? 40 : 1240);
                DeadBall();
            }
        }
        if (reveal > 0) Statistics(reveal);
        else if (!director.Replaying) Caption();
        if (match.Break > 60 && match.State is Phase.Goal or Phase.Interval) Hint("A", "Skip");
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
        const float x = 1452, y = 96;
        var ink = bars > 2 ? Painter.Accent : bars == 2 ? Painter.Yellow : Painter.Warning;
        paint.Slant(x - 10, y, 116, 30, Painter.Panel);
        for (int i = 0; i < 4; i++) paint.Box(x + 6 + i * 7, y + 20 - i * 4, 5, 5 + i * 4, i < bars ? ink : new Color("3a4870"), 1);
        paint.Text(Painter.Number(Math.Min(ms, 999)), x + 66, y + 23, 21, Painter.Ice, -1, Painter.Bold);
        paint.Text("ms", x + 70, y + 23, 19, Painter.Muted);
    }

    private void Notify()
    {
        float w = Painter.Width(Notice, 27) + 60;
        paint.Slant(800 - w * .5f, 104, w, 46, Painter.Panel);
        paint.Slant(800 - w * .5f, 104, 8, 46, Painter.Yellow);
        paint.Text(Notice, 800 - w * .5f, 136, 27, Painter.Ice, w + 8);
    }

    public bool Meter;

    private void FrameRate()
    {
        double rate = Engine.GetFramesPerSecond();
        paint.Slant(1462, 34, 96, 30, Painter.Panel);
        paint.Text(Painter.Number(Math.Min((int)rate, 999)), 1474, 57, 21, rate < 55 ? Painter.Red : Painter.Accent, 0, Painter.Bold);
        paint.Text("fps", 1516, 57, 19, Painter.Muted);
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
        const float x = 44, y = 34, h = 44;
        paint.Slant(x, y, 92, h, Painter.Ink);
        paint.Text(kicks ? "PENS" : clock, x + 6, y + 31, 27, Painter.Ice, 88);
        for (int t = 0; t < 2; t++)
        {
            float left = x + 98 + t * 236;
            var club = fixture.Club(t);
            paint.Slant(left, y, 110, h, Painter.Panel);
            paint.Slant(t == 0 ? left : left + 102, y, 8, h, club.Shirt);
            paint.Text(club.Short, left + 4, y + 32, 29, Painter.Ice, 110, Painter.Bold);
            for (int i = 0; i < reds[t]; i++) paint.Box(left + 14 + i * 13, y + h + 5, 9, 13, Painter.Red, 1);
        }
        paint.Slant(x + 211, y, 120, h, Painter.Ice);
        paint.Text(Painter.Number(known.Teams[0].Goals), x + 214, y + 34, 34, Painter.Ink, 58, Painter.Bold);
        paint.Text(Painter.Number(known.Teams[1].Goals), x + 278, y + 34, 34, Painter.Ink, 58, Painter.Bold);
        paint.Box(x + 270, y + 21, 9, 3, Painter.Ink);
        if (!kicks && match.Added > 0 && match.Remaining <= match.Added)
        {
            int minutes = (int)Math.Ceiling(match.Added * 45.0 / (Fixture.HalfMinutes[fixture.Half] * 60 * 120));
            paint.Slant(x - 1, y + h + 3, 54, 28, Painter.Accent);
            paint.Text("+", x + 8, y + h + 25, 22, Painter.Ink, 0, Painter.Bold);
            paint.Text(Painter.Number(minutes), x + 22, y + h + 25, 22, Painter.Ink, 0, Painter.Bold);
        }
        string? note = match.State switch
        {
            Phase.Penalty => "PENALTY",
            Phase.Play when match.Advantage => "ADVANTAGE",
            _ => match.Period > 1 && match.State == Phase.Play ? "EXTRA TIME" : null
        };
        if (note != null)
        {
            paint.Slant(x + 211, y + h + 3, 120, 28, Painter.Accent);
            paint.Text(note, x + 211, y + h + 24, 19, Painter.Ink, 122, Painter.Bold);
        }
        if (kicks) Shootout();
    }

    private void Shootout()
    {
        for (int t = 0; t < 2; t++)
        {
            float y = 116 + t * 34;
            paint.Slant(44, y, 200, 30, Painter.Panel);
            paint.Text(fixture.Club(t).Short, 60, y + 23, 21, Painter.Ice, 0, Painter.Bold);
            var s = match.Teams[t];
            paint.Text(Painter.Number(s.Penalties), 206, y + 24, 23, Painter.Accent, 0, Painter.Bold);
            for (int i = 0; i < Math.Max(5, s.Kicks); i++)
                if (i < 7) paint.Dot(112 + i * 13, y + 15, 4.5f, i >= s.Kicks + (match.Taken(t) ? 1 : 0) ? new Color("3a4870") : (s.Converted >> i & 1) != 0 ? Painter.Accent : Painter.Warning);
        }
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
        string headline = news.Kind switch
        {
            FootballSim.Moment.Goal => news.Player / 11 != team ? "OWN GOAL" : "GOAL",
            FootballSim.Moment.Yellow => "YELLOW CARD",
            FootballSim.Moment.Red => "RED CARD",
            FootballSim.Moment.Penalty => "PENALTY",
            _ => "OFFSIDE"
        };
        // As low as it can be, above the radar when that is shown.
        float x = 500 - (1 - open) * 60, y = director.Now == Director.View.Play && match.State != Phase.Goal ? 620 : 772, w = 600 * open;
        if (w < 40) return;
        paint.Slant(x, y, w, 62, Painter.Panel);
        paint.Slant(x, y, 12, 62, club.Shirt);
        paint.Slant(x + 10, y + 62, w - 12, 32, goal ? Painter.Accent : Painter.Ice);
        if (open < .9f) return;
        paint.Crest(club, x + 62, y + 31, .46f);
        paint.Text(fixture.Player(news.Player).ToUpperInvariant(), x + 104, y + 45, 40, Painter.Ice, 0, Painter.Bold);
        paint.Text(goal ? scoreline : Painter.Number(fixture.Number(news.Player)), x + w - 24, y + 45, 40, goal ? Painter.Accent : Painter.Muted, -1, Painter.Bold);
        if (news.Kind is FootballSim.Moment.Yellow or FootballSim.Moment.Red)
            paint.Box(x + w - 100, y + 13, 26, 36, news.Kind == FootballSim.Moment.Red ? Painter.Red : Painter.Yellow, 3);
        paint.Text(headline, x + 30, y + 86, 25, Painter.Ink, 0, Painter.Bold);
        paint.Text(minute, x + w - 30, y + 86, 25, Painter.Ink, -1, Painter.Bold);
    }

    private void Radar()
    {
        const float x = 667, y = 736, w = 266, h = 133;
        paint.Box(x - 9, y - 9, w + 18, h + 18, new Color("0b14307a"), 10);
        paint.Pitch(x, y, w, h, new Color("f4f7ff59"), 1.2f);
        for (int i = 0; i < 22; i++)
        {
            var p = match.Players[i];
            if (p.SentOff) continue;
            float px = x + w * (.5f + p.P.X / 105), py = y + h * (.5f - p.P.Y / 68);
            if (i == match.Selected[p.Team] && fixture.Ours(p.Team)) paint.Dot(px, py, 7, Painter.Ice);
            paint.Dot(px, py, 5, Painter.Ink);
            paint.Dot(px, py, 4.1f, p.Keeper ? Club.KeeperShirt(p.Team) : fixture.Club(p.Team).Shirt);
        }
        paint.Dot(x + w * (.5f + match.Ball.P.X / 105), y + h * (.5f - match.Ball.P.Y / 68), 3.4f, Colors.White);
    }

    private void PlayerCard(int t, float x)
    {
        int id = match.Selected[t];
        var player = match.Players[id];
        var club = fixture.Club(t);
        const float y = 806, w = 320;
        paint.Slant(x, y, w, 50, Painter.Panel);
        paint.Slant(x, y, 8, 50, club.Shirt);
        paint.Text(Painter.Number(fixture.Number(id)), x + 16, y + 36, 30, Painter.Accent, 44, Painter.Bold);
        paint.Text(fixture.Player(id), x + 66, y + 35, 28, Painter.Ice, 0, Painter.Semi);
        if (player.Bookings > 0) paint.Box(x + w - 24, y + 14, 14, 20, Painter.Yellow, 2);
        // Stamina.
        paint.Slant(x - 1, y + 53, w, 7, new Color("0b143099"));
        paint.Slant(x - 1, y + 53, w * player.Stamina, 7, player.Stamina > .3f ? Painter.Accent : Painter.Warning);
        // Power of the kick being held.
        float power = fixture.Ours(t) ? controls[t].Power : 0;
        if (power <= 0) return;
        paint.Slant(x, y - 24, w, 14, new Color("0b1430d0"));
        paint.Slant(x + 2, y - 22, (w - 4) * power, 10, power > .82f ? Painter.Warning : power > .6f ? Painter.Yellow : Painter.Accent);
    }

    // The quick tactics on offer, laid out like the D-pad, or else the latest order.
    private void Tactics(int t, float x)
    {
        if (controls[t].Offer is Call[] offer)
        {
            paint.Box(x, 628, 320, 132, Painter.Panel, 8);
            for (int i = 0; i < 4; i++)
            {
                // Up, left, down, right.
                float left = i switch { 1 => x, 3 => x + 160, _ => x + 80 }, line = 628 + (i switch { 0 => 38, 2 => 112, _ => 75 });
                paint.Text(Name(offer[i]), left, line, 24, match.InForce(t, offer[i]) ? Painter.Accent : Painter.Ice, 160);
            }
            return;
        }
        float age = (tape.Now + ahead - told[t].At) / 120;
        if (age > 2.6f) return;
        float open = Ease(age * 6) * Ease((2.6f - age) * 4), y = 736;
        paint.Slant(x, y, 320 * open, 38, Painter.Panel);
        if (open < .9f) return;
        paint.Text(told[t].Text, x + 18, y + 28, 26, Painter.Ice, 0, Painter.Semi);
        for (int i = 0; i < Mentalities.Length; i++)
            paint.Slant(x + 222 + i * 17, y + 14, 13, 11, i <= told[t].Mentality + Match.Boldest ? Painter.Accent : new Color("3a4870"));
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
        float w = 24;
        foreach (var (key, what) in keys) w += Wide(key) + Painter.Width(what, 24) + 34;
        float x = 800 - w * .5f;
        float y = director.Now == Director.View.Play ? 676 : 814;
        paint.Box(x, y, w, 44, Painter.Panel, 8);
        x += 20;
        foreach (var (key, what) in keys)
        {
            float wide = Wide(key);
            paint.Box(x, y + 9, wide, 26, Painter.Ice, 13);
            paint.Text(key, x, y + 29, 20, Painter.Ink, wide, Painter.Bold);
            paint.Text(what, x + wide + 8, y + 31, 24, Painter.Ice);
            x += wide + Painter.Width(what, 24) + 34;
        }

        (string, string)[]? Free() => match.Shooting ? ours ? AtGoal : InWall : match.Crossing && ours ? IntoBox : null;
        static float Wide(string key) => Math.Max(26, Painter.Width(key, 20, Painter.Bold) + 16);
    }

    private void Hint(string key, string what)
    {
        paint.Box(1444, 838, 34, 34, Painter.Ice, 17);
        paint.Text(key, 1444, 863, 24, Painter.Ink, 34, Painter.Bold);
        paint.Text(what, 1488, 863, 26, Painter.Ice);
    }

    private void ReplayTag()
    {
        paint.Slant(1384, 40, 150, 42, Painter.Panel);
        paint.Slant(1384, 40, 8, 42, Painter.Accent);
        paint.Text("REPLAY", 1390, 71, 29, Painter.Ice, 150, Painter.Bold);
        if (director.Scene is not Reel.Scene scene) return;
        // Whose moment it was: of a save the keeper's.
        var club = fixture.Club(scene.What.Player / 11);
        const float x = 44, y = 790, w = 520;
        paint.Slant(x, y, w, 54, Painter.Panel);
        paint.Slant(x, y, 12, 54, club.Shirt);
        paint.Crest(club, x + 56, y + 27, .4f);
        paint.Text(fixture.Player(scene.What.Player).ToUpperInvariant(), x + 94, y + 39, 34, Painter.Ice, 0, Painter.Bold);
        paint.Text(scene.Minute, x + w - 22, y + 38, 30, Painter.Accent, -1, Painter.Bold);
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
        paint.Slant(at + 240, -10, 2620, 920, Painter.Ink, .4f);
        paint.Crest(club, at + 1550 + 184, 450, 2.3f);
    }

    private void Statistics(float open)
    {
        var (a, b) = (known.Teams[0], known.Teams[1]);
        float w = 760 * Ease(open), x = 800 - w * .5f, y = 214;
        paint.Box(x, y, w, 500, Painter.Panel, 10);
        if (open < .95f) return;
        paint.Text(match.State == Phase.Finished ? "FULL TIME" : match.IntervalTitle, x, y + 48, 34, Painter.Accent, w, Painter.Bold);
        for (int t = 0; t < 2; t++)
        {
            float cx = t == 0 ? x + 92 : x + w - 92;
            paint.Crest(fixture.Club(t), cx, y + 88, .85f);
            paint.Text(fixture.Club(t).Name.ToUpperInvariant(), cx - 100, y + 170, 27, Painter.Ice, 200, Painter.Bold);
        }
        paint.Text(Painter.Number(a.Goals), 660, y + 136, 86, Painter.Ice, 110, Painter.Bold);
        paint.Text("-", 770, y + 128, 62, Painter.Muted, 60, Painter.Bold);
        paint.Text(Painter.Number(b.Goals), 830, y + 136, 86, Painter.Ice, 110, Painter.Bold);
        if (a.Kicks + b.Kicks > 0) paint.Text($"{a.Penalties} - {b.Penalties} on penalties", x, y + 170, 25, Painter.Muted, w);
        int held = Math.Max(1, a.Possession + b.Possession), share = (int)Math.Round(100.0 * a.Possession / held);
        Bar(0, "Possession", share, 100 - share, "%");
        Bar(1, "Shots", a.Shots, b.Shots);
        Bar(2, "On target", a.ShotsOnTarget, b.ShotsOnTarget);
        Bar(3, "Pass accuracy", a.Completed * 100 / Math.Max(1, a.Attempts), b.Completed * 100 / Math.Max(1, b.Attempts), "%");
        Bar(4, "Tackles won", a.StandingWon + a.SlidesWon, b.StandingWon + b.SlidesWon);
        Bar(5, "Saves", a.Saves, b.Saves);
        Bar(6, "Fouls", a.Fouls, b.Fouls);

        void Bar(int row, string name, int left, int right, string unit = "")
        {
            float top = y + 196 + row * 42, middle = x + w * .5f;
            paint.Text(Painter.Number(left) + unit, x + 40, top + 24, 27, Painter.Ice, 0, Painter.Bold);
            paint.Text(Painter.Number(right) + unit, x + w - 40, top + 24, 27, Painter.Ice, -1, Painter.Bold);
            paint.Text(name, x, top + 20, 22, Painter.Muted, w);
            float sum = Math.Max(1, left + right), reach = 270;
            paint.Box(middle - reach, top + 29, reach * 2, 4, new Color("26345e"));
            paint.Box(middle - reach * left / sum, top + 29, reach * left / sum, 4, fixture.Club(0).Shirt.Lightened(.15f));
            paint.Box(middle, top + 29, reach * right / sum, 4, fixture.Club(1).Shirt.Lightened(.15f));
        }
    }

    // Titles over the scenes before the match.
    private void Intro()
    {
        float t = IntroTime;
        Hint("A", "Skip");
        if (t < Parade.Flyover)
        {
            float open = Ease(t * 1.6 - .5) * Ease((Parade.Flyover - t) * 3);
            if (open <= 0) return;
            float w = 980 * open;
            paint.Slant(800 - w * .5f, 640, w, 120, Painter.Panel);
            paint.Slant(800 - w * .5f - 10, 764, w, 38, Painter.Accent);
            if (open < .92f) return;
            paint.Crest(fixture.Club(0), 392, 700, .95f);
            paint.Crest(fixture.Club(1), 1222, 700, .95f);
            paint.Text(fixture.Club(0).Name.ToUpperInvariant(), 460, 722, 62, Painter.Ice, 290, Painter.Bold);
            paint.Text(fixture.Club(1).Name.ToUpperInvariant(), 860, 722, 62, Painter.Ice, 290, Painter.Bold);
            paint.Text("V", 760, 716, 44, Painter.Muted, 90, Painter.Bold);
            paint.Text("KICK OFF CUP  -  " + fixture.Club(0).Name.ToUpperInvariant() + " PARK", 310, 792, 26, Painter.Ink, 980, Painter.Bold);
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
        const float y = 560, h = 300;
        float w = 1240 * open, x = 800 - w * .5f;
        paint.Box(x, y, w, h, Painter.Panel, 8);
        paint.Box(x, y, w, 6, club.Shirt);
        if (open < .94f) return;
        paint.Crest(club, x + 84, y + 76, .85f);
        paint.Text(club.Name.ToUpperInvariant(), x + 150, y + 78, 56, Painter.Ice, 0, Painter.Bold);
        var side = fixture.Teams[team];
        paint.Text($"{Fixture.Shapes[(int)side.Shape]}     rated {side.Rating}", x + 152, y + 112, 27, Painter.Accent, 0, Painter.Bold);
        for (int i = 0; i < 11; i++)
        {
            float left = x + 40 + i / 4 * 264, top = y + 172 + i % 4 * 35;
            paint.Text(Painter.Number(side.Players[i].Number), left, top, 28, Painter.Accent, 32, Painter.Bold);
            paint.Text(fixture.Player(team * 11 + i), left + 42, top, 28, Painter.Ice);
            paint.Text(side.Position(i).ToString(), left + 158, top, 22, Painter.Muted);
            paint.Text(Painter.Number(side.Overall(i)), left + 206, top, 28, Painter.Ice, 0, Painter.Bold);
        }
        // The formation, attacking to the right.
        paint.Formation(club, side, team, x + w - 400, y + 34, 366, 236);
    }
}
