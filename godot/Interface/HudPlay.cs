using Godot;
using FootballSim;
using System;

// What stands over the picture while the ball is in play: score and clock, radar, who is under control, tactics, and what the buttons do.
internal sealed partial class Hud
{
    // Colour, marker on the radar and name of one side, the score, and after a gap the clock, what is added to it, and a word about the state of play.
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
        const float x = Rim, y = Upper, h = 40, block = 28, name = 62, middle = 82, w = 2 * (block + name) + middle, score = x + block + name;
        paint.Sheet(x, y, w, h);
        for (int t = 0; t < 2; t++)
        {
            var club = fixture.Club(t);
            float left = t == 0 ? x : x + w - block;
            paint.Box(left, y, block, h, club.Shirt);
            paint.Man(t, left + block / 2, y + h / 2, 6, club.Print);
            paint.Text(club.Short, t == 0 ? x + block : x + w - block - name, y + 28, 22, Palette.Ink, name, Painter.Figures);
            for (int i = 0; i < reds[t]; i++) paint.Box((t == 0 ? x + block : x + w - block - name) + 6 + i * 14, y + h + 4, 10, 14, Palette.Red);
        }
        paint.Box(score, y, middle, h, Palette.Ink);
        paint.Text(Painter.Number(known.Teams[0].Goals), score, y + 30, 27, Palette.Paper, middle / 2 - 4, Painter.Figures);
        paint.Text(Painter.Number(known.Teams[1].Goals), score + middle / 2 + 4, y + 30, 27, Palette.Paper, middle / 2 - 4, Painter.Figures);
        paint.Box(score + middle / 2 - 4, y + h / 2 - 1, 8, 3, Palette.Paper);

        float at = x + w + 4;
        const float time = 78;
        paint.Sheet(at, y, time, h);
        paint.Text(kicks ? "Pens" : clock, at, y + 28, 22, Palette.Ink, time, Painter.Figures);
        at += time;
        if (!kicks && match.Added > 0 && match.Remaining <= match.Added)
        {
            int minutes = (int)Math.Ceiling(match.Added * 45.0 / (Fixture.HalfMinutes[fixture.Half] * 60 * 120));
            paint.Box(at, y, 44, h, Palette.Ink);
            paint.Text("+", at + 8, y + 28, 22, Palette.Paper, 0, Painter.Figures);
            paint.Text(Painter.Number(minutes), at + 22, y + 28, 22, Palette.Paper, 0, Painter.Figures);
            at += 44;
        }
        string? note = match.State switch
        {
            Phase.Penalty => "Penalty",
            Phase.Play when match.Advantage => "Advantage",
            _ => match.Period > 1 && match.State == Phase.Play ? "Extra time" : null
        };
        if (note != null)
        {
            paint.Box(at + 4, y, Painter.Width(note, 18) + 28, h, Palette.Ink);
            paint.Text(note, at + 18, y + 27, 18, Palette.Paper);
        }
        if (kicks) Shootout();
    }

    // The kicks from the spot: full for a goal, a cross for a miss, a ring for one still to come.
    private void Shootout()
    {
        for (int t = 0; t < 2; t++)
        {
            float y = Upper + 46 + t * 36;
            const float w = 262;
            paint.Sheet(Rim, y, w, 34);
            paint.Box(Rim, y, 8, 34, fixture.Club(t).Shirt);
            paint.Text(fixture.Club(t).Short, Rim + 20, y + 25, 20, Palette.Ink, 0, Painter.Figures);
            var s = match.Teams[t];
            paint.Text(Painter.Number(s.Penalties), Rim + w - 14, y + 25, 22, Palette.Ink, -1, Painter.Figures);
            for (int i = 0; i < Math.Max(5, s.Kicks) && i < 7; i++)
            {
                float x = Rim + 90 + i * 20;
                if (i >= s.Kicks + (match.Taken(t) ? 1 : 0)) paint.Arc(x, y + 17, 5.5f, 0, Mathf.Tau, Palette.Quiet, 1.5f);
                else if ((s.Converted >> i & 1) != 0) paint.Dot(x, y + 17, 6.5f, Palette.Good);
                else for (int way = -1; way < 2; way += 2) paint.Line(x - 5, y + 17 - 5 * way, x + 5, y + 17 + 5 * way, Palette.Bad, 3);
            }
        }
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
        if (age < 4.5) Facts.Strip(paint, fixture, known, fact, Rim, Upper + 46 + (reds[0] + reds[1] > 0 ? 16 : 0), Ease(age * 4) * Ease((4.5 - age) * 4));
    }

    private void Radar()
    {
        const float w = 232, h = 150, x = 800 - w / 2, y = 724;
        paint.Box(x - 8, y - 8, w + 16, h + 16, new(Palette.Ink, .42f));
        paint.Pitch(x, y, w, h, new Color(Palette.Paper, .5f), 1.1f);
        for (int i = 0; i < 22; i++)
        {
            var p = match.Players[i];
            if (p.SentOff) continue;
            float px = x + w * (.5f + p.P.X / 105), py = y + h * (.5f - p.P.Y / 68);
            if (i == match.Selected[p.Team] && fixture.Ours(p.Team)) paint.Dot(px, py, 9, Palette.Markers[p.Team]);
            paint.Man(p.Team, px, py, 6, Palette.Paper);
            paint.Man(p.Team, px, py, 4.8f, p.Keeper ? fixture.Keeper(p.Team) : fixture.Club(p.Team).Shirt);
        }
        float bx = x + w * (.5f + match.Ball.P.X / 105), by = y + h * (.5f - match.Ball.P.Y / 68);
        paint.Dot(bx, by, 4.6f, Palette.Ink);
        paint.Dot(bx, by, 3.4f, Colors.White);
    }

    // Who is under control on each side: his number and name, how fresh he is, and how hard the kick will be that is being held.
    private const float Foot = 822;
    private static readonly float[] Marks = [.6f, .82f];
    private void PlayerBar(int t)
    {
        int id = match.Selected[t];
        var player = match.Players[id];
        var club = fixture.Club(t);
        const float h = 34, block = 40, reach = 240;
        string who = fixture.Player(id);
        float text = Painter.Width(who, 20), w = Mathf.Max(170, block + text + 30 + (player.Bookings > 0 ? 20 : 0));
        bool left = t == 0;
        float x = left ? Rim : Edge - w;
        paint.Sheet(x, Foot, w, h);
        paint.Box(left ? x : x + w - block, Foot, block, h, player.Keeper ? fixture.Keeper(t) : club.Shirt);
        paint.Text(Painter.Number(fixture.Number(id)), left ? x : x + w - block, Foot + 25, 20, player.Keeper ? Palette.Ink : club.Print, block, Painter.Figures);
        paint.Text(who, left ? x + block + 14 : x + w - block - 14, Foot + 24, 20, Palette.Ink, left ? 0 : -1);
        if (player.Bookings > 0) paint.Box(left ? x + block + text + 24 : x + w - block - text - 34, Foot + 10, 10, 14, Palette.Yellow);
        // The arrow over his head.
        if (fixture.Ours(t)) paint.Arrow(left ? x + w + 18 : x - 18, Foot + h / 2 - 1, 0, 9, Palette.Markers[t]);
        // His breath, and behind it what is left of it for the match.
        paint.Box(x, Foot + h, w, 6, new(Palette.Ink, .75f));
        Length(player.Fresh, new(Palette.Paper, .4f));
        Length(player.Stamina, player.Stamina > .3f ? Palette.Paper : Palette.Amber);
        // Power of the kick being held, with marks where it begins to be a lot and too much.
        float power = fixture.Ours(t) ? controls[t].Power : 0;
        if (power <= 0) return;
        float from = left ? Rim : Edge - reach;
        paint.Box(from, Foot - 22, reach, 14, new(Palette.Ink, .8f));
        paint.Box(from + 2, Foot - 20, (reach - 4) * power, 10, power > .82f ? Palette.Amber : power > .6f ? Palette.Yellow : Palette.Paper);
        foreach (float mark in Marks) paint.Box(from + 1 + (reach - 4) * mark, Foot - 22, 2, 14, Palette.Ink);

        void Length(float share, Color color) => paint.Box(left ? x : x + w * (1 - share), Foot + h + 1, w * share, 4, color);
    }

    // The quick tactics on offer, laid out like the D-pad, or else the latest order.
    private static readonly string[] Way = [Icon.Up, Icon.Left, Icon.Down, Icon.Right];
    private void Tactics(int t)
    {
        const float wide = 320;
        float x = t == 0 ? Rim : Edge - wide;
        if (controls[t].Offer is Call[] offer)
        {
            const float y = 634, h = 160;
            paint.Sheet(x, y, wide, h);
            for (int i = 0; i < 4; i++)
            {
                // Up, left, down, right, each with its key. What is in force stands on ink.
                float left = i switch { 1 => x, 3 => x + 160, _ => x + 80 }, line = y + (i switch { 0 => 26, 2 => 124, _ => 75 });
                bool on = match.InForce(t, offer[i]);
                string key = Prompts.Name(controls[t].Bindings[(int)Button.TacticUp + i]);
                float cap = Math.Max(24, Painter.Width(key, 15, Painter.Figures) + 12), word = Painter.Width(Name(offer[i]), 15) + 12;
                paint.Box(left + 80 - cap / 2, line - 17, cap, 22, Palette.Ink, 4);
                if (controls[t].Gamepad) paint.Icon(Way[i], left + 80, line - 6, 17, Palette.Paper);
                else paint.Text(key, left + 80 - cap / 2, line - 1, 15, Palette.Paper, cap, Painter.Figures);
                if (on) paint.Box(left + 80 - word / 2, line + 8, word, 22, Palette.Ink);
                paint.Text(Name(offer[i]), left, line + 24, 15, on ? Palette.Paper : Palette.Ink, 160);
            }
            return;
        }
        float age = (tape.Now + ahead - told[t].At) / 120;
        if (age > 2.6f) return;
        float open = Ease(age * 6) * Ease((2.6f - age) * 4);
        const float top = 752;
        if (open < .05f) return;
        paint.Sheet(x, top, wide * open, 38);
        if (open < .9f) return;
        paint.Text(told[t].Text, x + 16, top + 26, 18, Palette.Ink);
        for (int i = 0; i < Mentalities.Length; i++)
            paint.Box(x + wide - 98 + i * 17, top + 16, 13, 6, i <= told[t].Mentality + Match.Boldest ? Palette.Ink : Palette.Track);
    }

    // A tired man and who could replace him, on offer whenever the ball is out of play. Two buttons bring him on, without a menu.
    private void Offer()
    {
        for (int t = 0; t < 2; t++)
        {
            if (!fixture.Ours(t) || !match.Halted || match.Fresher(t) is not (>= 0 and var id, var bench)) continue;
            string text = $"{fixture.Named(t, match.Lineup(t).Bench[bench].Number)} for {fixture.Player(id)}", key = Prompts.Of("RT+A", controls[t]);
            float w = Painter.PromptWidth(key, text) + 28, x = t == 0 ? Rim : Edge - w;
            paint.Sheet(x, 752, w, 40);
            paint.Prompt(key, text, x + 14, 772, Palette.Ink);
        }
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
        float w = 10;
        foreach (var (key, what) in keys) w += Painter.PromptWidth(Prompts.Of(key, who), what) + 24;
        float x = 800 - w * .5f, y = director.Now == Director.View.Play ? 662 : 812;
        paint.Sheet(x, y, w, 44);
        x += 16;
        foreach (var (key, what) in keys) x = paint.Prompt(Prompts.Of(key, who), what, x, y + 22, Palette.Ink) + 24;

        (string, string)[]? Free() => match.Shooting ? ours ? AtGoal : InWall : match.Crossing && ours ? IntoBox : null;
    }

    private void Skip()
    {
        string button = controls[fixture.Seat].Gamepad ? "A" : "Enter";
        float w = Painter.PromptWidth(button, "Skip") + 28;
        paint.Sheet(Edge - w, 812, w, 44);
        paint.Prompt(button, "Skip", Edge - w + 14, 834, Palette.Ink);
    }
}
