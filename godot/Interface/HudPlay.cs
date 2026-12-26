using Godot;
using FootballSim;
using System;

// What stands over the picture while the ball is in play: score and clock, radar, who is under control, tactics, and what the buttons do.
internal sealed partial class Hud
{
    // The clock, the two sides with the colour and the marker they have on the radar, and the score on white between them. After it what is added to the
    // half, and below it a word about the state of play.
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
        const float y = Upper, h = 40, time = 84, block = 26, name = 62, middle = 76, sides = Rim + time, score = sides + block + name, end = score + middle + name + block;
        paint.Plate(Rim, y, end - Rim + 18, h, Dark, 0, 18);
        paint.Text(kicks ? "PENS" : clock, Rim, y + 30, 28, Palette.Paper, time, Painter.Figures);
        for (int t = 0; t < 2; t++)
        {
            var club = fixture.Club(t);
            float left = t == 0 ? sides : end - block, word = t == 0 ? sides + block : score + middle;
            paint.Box(left, y, block, h, club.Shirt);
            paint.Man(t, left + block / 2, y + h / 2, 6, club.Print);
            paint.Text(club.Short, word, y + 30, 28, Palette.Paper, name, Painter.Figures);
            for (int i = 0; i < reds[t]; i++) paint.Box(word + 6 + i * 14, y + h + 4, 10, 14, Palette.Red);
        }
        paint.Box(score, y, middle, h, Palette.Paper);
        paint.Text(Painter.Number(known.Teams[0].Goals), score, y + 32, 34, Palette.Ink, middle / 2 - 4, Painter.Figures);
        paint.Text(Painter.Number(known.Teams[1].Goals), score + middle / 2 + 4, y + 32, 34, Palette.Ink, middle / 2 - 4, Painter.Figures);
        paint.Box(score + middle / 2 - 4, y + h / 2 - 1, 8, 3, Palette.Ink);

        float at = end + 6;
        if (!kicks && match.Added > 0 && match.Remaining <= match.Added)
        {
            int minutes = (int)Math.Ceiling(match.Added * 45.0 / (Fixture.HalfMinutes[fixture.Half] * 60 * 120));
            paint.Plate(at, y, 66, h, Palette.Lime, 18, 18);
            paint.Text("+", at + 17, y + 30, 28, Palette.Ink, 0, Painter.Figures);
            paint.Text(Painter.Number(minutes), at + 32, y + 30, 28, Palette.Ink, 0, Painter.Figures);
            at += 54;
        }
        string? note = match.State switch
        {
            Phase.Penalty => "PENALTY",
            Phase.Play when match.Advantage => "ADVANTAGE",
            _ => match.Period > 1 && match.State == Phase.Play ? "EXTRA TIME" : null
        };
        if (note != null)
        {
            float w = Painter.Width(note, 24) + 52;
            paint.Plate(at, y, w, h, Palette.Paper, 18, 18);
            paint.Text(note, at, y + 29, 24, Palette.Ink, w);
        }
        if (kicks) Shootout();
    }

    // The kicks from the spot: full for a goal, a cross for a miss, a ring for one still to come.
    private void Shootout()
    {
        for (int t = 0; t < 2; t++)
        {
            float y = Upper + 46 + t * 38;
            const float w = 290;
            paint.Box(Rim, y, w, 36, Dark);
            paint.Box(Rim, y, 8, 36, fixture.Club(t).Shirt);
            paint.Text(fixture.Club(t).Short, Rim + 20, y + 27, 25, Palette.Paper, 0, Painter.Figures);
            var s = match.Teams[t];
            paint.Box(Rim + w - 44, y, 44, 36, Palette.Paper);
            paint.Text(Painter.Number(s.Penalties), Rim + w - 44, y + 28, 28, Palette.Ink, 44, Painter.Figures);
            for (int i = 0; i < Math.Max(5, s.Kicks) && i < 7; i++)
            {
                float x = Rim + 92 + i * 22;
                if (i >= s.Kicks + (match.Taken(t) ? 1 : 0)) paint.Arc(x, y + 18, 6, 0, Mathf.Tau, Palette.Pale, 1.5f);
                else if ((s.Converted >> i & 1) != 0) paint.Dot(x, y + 18, 7, Palette.Lime);
                else for (int way = -1; way < 2; way += 2) paint.Line(x - 5, y + 18 - 5 * way, x + 5, y + 18 + 5 * way, Palette.Amber, 3);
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
        if (age < 4.5) Facts.Strip(paint, fixture, known, fact, Rim, Upper + 48 + (reds[0] + reds[1] > 0 ? 16 : 0), Ease(age * 4) * Ease((4.5 - age) * 4));
    }

    private void Radar()
    {
        const float w = 232, h = 150, x = 800 - w / 2, y = 726;
        paint.Box(x - 6, y - 6, w + 12, h + 12, new(Palette.Night, .4f));
        paint.Pitch(x, y, w, h, new Color(Palette.Paper, .5f), 1.2f);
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
        paint.Dot(bx, by, 4.6f, Palette.Night);
        paint.Dot(bx, by, 3.4f, Colors.White);
    }

    // Who is under control on each side, on a plate that leans towards the middle: his number and name, how fresh he is, and how hard the kick will be
    // that is being held.
    private const float Foot = 822;
    private static readonly float[] Marks = [.6f, .82f];
    private void PlayerBar(int t)
    {
        int id = match.Selected[t];
        var player = match.Players[id];
        var club = fixture.Club(t);
        const float h = 38, block = 46, lean = 18, line = 3, breath = 7;
        string who = Painter.Caps(fixture.Player(id));
        float text = Painter.Width(who, 27), w = Mathf.Max(280, block + text + 54 + (player.Bookings > 0 ? 24 : 0));
        bool left = t == 0;
        float x = left ? Rim : Edge - w, colour = left ? x : Edge - block;
        paint.Plate(x, Foot, w, h, Dark, left ? 0 : -lean, left ? -lean : 0);
        paint.Plate(x, Foot, w, line, Palette.Blue, 0, 0);
        paint.Box(colour, Foot, block, h, player.Keeper ? fixture.Keeper(t) : club.Shirt);
        paint.Text(Painter.Number(fixture.Number(id)), colour, Foot + 29, 27, player.Keeper ? Palette.Ink : club.Print, block, Painter.Figures);
        paint.Text(who, left ? x + block + 14 : Edge - block - 14, Foot + 29, 27, Palette.Paper, left ? 0 : -1);
        if (player.Bookings > 0) paint.Box(left ? x + block + text + 26 : Edge - block - text - 38, Foot + 12, 11, 15, Palette.Yellow);
        // The arrow over his head.
        if (fixture.Ours(t)) paint.Arrow(left ? x + w + 38 : x - 38, Foot + h / 2 - 1, 0, 10, Palette.Markers[t]);
        // His breath, and behind it what is left of it for the match.
        paint.Box(left ? x : x - lean, Foot + h, w + lean, breath, new(Palette.Night, .95f));
        Length(player.Fresh, new(Palette.Paper, .35f));
        Length(player.Stamina, player.Stamina > .3f ? Palette.Lime : Palette.Amber);
        // Power of the kick being held, with marks where it begins to be a lot and too much.
        float power = fixture.Ours(t) ? controls[t].Power : 0;
        if (power <= 0) return;
        const float high = 16, reach = 280;
        float from = left ? Rim : Edge - reach;
        paint.Box(from, Foot - high - 6, reach, high, new(Palette.Night, .9f));
        paint.Box(from + 2, Foot - high - 4, (reach - 4) * power, high - 4, power > .82f ? Palette.Bad.Lerp(Palette.Red, .5f) : power > .6f ? Palette.Yellow : Palette.Lime);
        foreach (float mark in Marks) paint.Box(from + 1 + (reach - 4) * mark, Foot - high - 6, 2, high, Palette.Paper);

        void Length(float share, Color color) => paint.Box(left ? x : x - lean + (w + lean) * (1 - share), Foot + h + 1, (w + lean) * share, breath - 2, color);
    }

    // The quick tactics on offer, laid out like the D-pad, or else the latest order.
    private static readonly string[] Way = [Icon.Up, Icon.Left, Icon.Down, Icon.Right];
    private void Tactics(int t)
    {
        const float wide = 320;
        float x = t == 0 ? Rim : Edge - wide;
        if (controls[t].Offer is Call[] offer)
        {
            const float y = 626, h = 164;
            paint.Panel(x, y, wide, h, Dark, 20);
            for (int i = 0; i < 4; i++)
            {
                // Up, left, down, right, each with its key. What is in force stands on lime.
                float left = i switch { 1 => x, 3 => x + 160, _ => x + 80 }, line = y + (i switch { 0 => 26, 2 => 126, _ => 76 });
                bool on = match.InForce(t, offer[i]);
                string key = Prompts.Name(controls[t].Bindings[(int)Button.TacticUp + i]);
                float cap = Math.Max(24, Painter.Width(key, 18, Painter.Figures) + 12), word = Painter.Width(Name(offer[i]), 20) + 14;
                paint.Box(left + 80 - cap / 2, line - 17, cap, 22, Palette.Paper, 4);
                if (controls[t].Gamepad) paint.Icon(Way[i], left + 80, line - 6, 17, Palette.Ink);
                else paint.Text(key, left + 80 - cap / 2, line, 18, Palette.Ink, cap, Painter.Figures);
                if (on) paint.Box(left + 80 - word / 2, line + 8, word, 24, Palette.Lime);
                paint.Text(Name(offer[i]), left, line + 27, 20, on ? Palette.Ink : Palette.Paper, 160);
            }
            return;
        }
        float age = (tape.Now + ahead - told[t].At) / 120;
        if (age > 2.6f) return;
        float open = Ease(age * 6) * Ease((2.6f - age) * 4);
        const float top = 748;
        if (open < .05f) return;
        paint.Plate(x, top, wide * open, 40, Dark, 0, 14);
        if (open < .9f) return;
        paint.Text(told[t].Text, x + 16, top + 28, 23, Palette.Paper);
        for (int i = 0; i < Mentalities.Length; i++)
            paint.Box(x + wide - 112 + i * 17, top + 17, 13, 7, i <= told[t].Mentality + Match.Boldest ? Palette.Lime : Palette.Rail);
    }

    // A tired man and who could replace him, on offer whenever the ball is out of play. Two buttons bring him on, without a menu.
    private void Offer()
    {
        for (int t = 0; t < 2; t++)
        {
            if (!fixture.Ours(t) || !match.Halted || match.Fresher(t) is not (>= 0 and var id, var bench)) continue;
            string text = $"{fixture.Named(t, match.Lineup(t).Bench[bench].Number)} for {fixture.Player(id)}", key = Prompts.Of("RT+A", controls[t]);
            float w = Painter.PromptWidth(key, text) + 42, x = t == 0 ? Rim : Edge - w;
            paint.Plate(x, 748, w, 42, Dark, t == 0 ? 0 : 14, t == 0 ? 14 : 0);
            paint.Prompt(key, text, x + (t == 0 ? 14 : 28), 769, Palette.Paper);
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
        // As they are called on what this side has in its hands: one below the other at the upper right, the buttons under each other.
        var who = controls[ours ? side : 1 - side];
        const float line = 36, y = Upper + 92;
        float w = 0;
        foreach (var (key, what) in keys) w = Mathf.Max(w, Painter.PromptWidth(Prompts.Of(key, who), what));
        paint.Panel(Edge - w - 40, y, w + 40, keys.Length * line + 20, Dark, 20);
        for (int i = 0; i < keys.Length; i++) paint.Prompt(Prompts.Of(keys[i].Key, who), keys[i].What, Edge - w - 22, y + 10 + (i + .5f) * line, Palette.Paper);

        (string Key, string What)[]? Free() => match.Shooting ? ours ? AtGoal : InWall : match.Crossing && ours ? IntoBox : null;
    }

    private void Skip()
    {
        string button = controls[fixture.Seat].Gamepad ? "A" : "Enter";
        float w = Painter.PromptWidth(button, "Skip") + 44;
        paint.Plate(Edge - w, 816, w, 44, Dark, 14, 0);
        paint.Prompt(button, "Skip", Edge - w + 28, 838, Palette.Paper);
    }
}
