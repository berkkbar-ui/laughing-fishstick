using Godot;
using FootballSim;
using System;
using System.Collections.Generic;

// The television graphics over a match. Here is what they know and in what order they are drawn. HudPlay.cs has everything that stands there while the ball
// is in play, HudStory.cs what tells of something that has happened.
internal sealed partial class Hud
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
    private string newsName = "";
    private int newsAt;
    private float newsAge = 99, reveal;
    private string clock = "00:00", minute = "", scoreline = "";
    private int clockSeconds = -1;
    private readonly int[] reds = new int[2];
    // The latest word to the side at each controller, and when it was given.
    private readonly (int Mentality, Call Plan, string Text, int At)[] told = new (int, Call, string, int)[2];

    // The edges of everything that is always there.
    private const float Rim = 48, Edge = 1552, Upper = 36;
    // What stands before the picture is dark, and a little of the picture comes through it.
    private static readonly Color Dark = new(Palette.Night, .88f);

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
            // Whoever comes on has not scored yet.
            goals[e.Player] = 0;
            return;
        }
        if (e.Kind is not (FootballSim.Moment.Goal or FootballSim.Moment.Yellow or FootballSim.Moment.Red or FootballSim.Moment.Offside or FootballSim.Moment.Penalty)) return;
        news = e;
        // He may be replaced while his name is still shown.
        newsName = fixture.Player(e.Player);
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
                // Behind a dead ball the radar would only hide it, and between the halves nobody is steered.
                bool rest = match.State == Phase.Interval;
                if (director.Now == Director.View.Play && !rest) Radar();
                for (int t = 0; t < 2 && !rest; t++)
                {
                    PlayerBar(t);
                    if (fixture.Ours(t)) Tactics(t);
                }
                DeadBall();
                if (match.State != Phase.Shootout) Fact();
                Offer();
            }
        }
        if (reveal > 0) Facts.Draw(paint, fixture, known, 370, 176 + 40 * (1 - Ease(reveal)), 860, match.State == Phase.Finished ? "Full time" : match.IntervalTitle);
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
        const float x = Edge - 116, y = Upper + 48;
        paint.Plate(x, y, 116, 32, Dark, 10, 0);
        for (int i = 0; i < 4; i++) paint.Box(x + 20 + i * 7, y + 21 - i * 4, 5, 5 + i * 4, i >= bars ? Palette.Rail : bars > 1 ? Palette.Lime : Palette.Amber);
        paint.Text(Painter.Number(Math.Min(ms, 999)), x + 84, y + 23, 21, Palette.Paper, -1, Painter.Figures);
        paint.Text("ms", x + 88, y + 23, 18, Palette.Pale);
    }

    private void Notify()
    {
        float w = Painter.Width(Notice, 23) + 100, x = 800 - w * .5f;
        paint.Plate(x, 104, w, 48, Palette.Amber, 14, 14);
        paint.Icon(Icon.Wait, x + 38, 128, 24, Palette.Ink);
        paint.Text(Notice, x + 62, 136, 23, Palette.Ink);
    }

    public bool Meter;

    private void FrameRate()
    {
        double rate = Engine.GetFramesPerSecond();
        paint.Plate(Edge - 104, Upper, 104, 32, Dark, 10, 0);
        paint.Text(Painter.Number(Math.Min((int)rate, 999)), Edge - 44, Upper + 23, 21, rate < 55 ? Palette.Amber : Palette.Paper, -1, Painter.Figures);
        paint.Text("fps", Edge - 39, Upper + 23, 18, Palette.Pale);
    }
}
