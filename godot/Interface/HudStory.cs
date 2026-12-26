using Godot;
using FootballSim;
using System;

// What the graphics tell: goals, cards and changes, whose moment a replay shows, the wipe before it, and the teams before the match.
internal sealed partial class Hud
{
    // What a goal means: how many the scorer has now, or what it does to the match.
    private readonly int[] goals = new int[22];
    private string headline = "";
    private string Headline(Incident e)
    {
        int side = known.ScoringTeam, lead = known.Teams[side].Goals - known.Teams[1 - side].Goals;
        if (e.Player / 11 != side) return "Own goal";
        int mine = ++goals[e.Player];
        return mine == 3 ? "Hat-trick" : mine > 3 ? $"{mine} goals today" : lead == 0 ? "Equaliser" : lead == 1 && known.Minute >= 80 ? "Late goal" : mine == 2 ? "Second goal today" : "Goal";
    }

    // Name and news slide in at the lower left for a few seconds.
    private void Caption()
    {
        float hold = news.Kind == FootballSim.Moment.Goal ? 6.5f : 4;
        if (newsAge < .35 || newsAge > hold) return;
        float open = Ease((newsAge - .35f) * 3) * Ease((hold - newsAge) * 3);
        bool goal = news.Kind == FootballSim.Moment.Goal;
        var club = fixture.Club(goal ? known.ScoringTeam : news.Player / 11);
        string title = news.Kind switch
        {
            FootballSim.Moment.Goal => headline,
            FootballSim.Moment.Yellow => "Yellow card",
            FootballSim.Moment.Red => "Red card",
            FootballSim.Moment.Penalty => "Penalty",
            _ => "Offside"
        };
        Color? card = news.Kind switch { FootballSim.Moment.Yellow => Palette.Yellow, FootballSim.Moment.Red => Palette.Red, _ => null };
        // As low as it can be, above the names when those are shown.
        bool low = director.Now != Director.View.Play || match.State == Phase.Goal;
        Third(club, newsName, title, goal ? scoreline : minute, goal ? minute : "", card, goal ? 132 : 88, (low ? 860 : 716) - (goal ? 132 : 88), open);
    }

    // The lower third: the club, a name and what there is to say about it, and at the end on white the score or the minute.
    private void Third(Club club, string name, string title, string figure, string under, Color? card, float h, float y, float open)
    {
        if (open < .03f) return;
        bool large = h > 100;
        int size = large ? 66 : 40, small = large ? 27 : 22;
        name = Painter.Caps(name);
        title = Painter.Caps(title);
        const float lean = 26;
        float text = Mathf.Max(Painter.Width(name, size, Painter.Title), Painter.Width(title, small) + 24) + 56, end = large ? 170 : figure == "" ? 0 : 96, w = h + Mathf.Max(text, large ? 420 : 260) + end;
        // It grows out of the block with the crest.
        paint.Plate(Rim, y, h + (w + lean - h) * open, h, new(Palette.Night, .93f), 0, lean);
        paint.Box(Rim, y, h, h, club.Shirt);
        paint.Crest(club, Rim + h / 2, y + h / 2, h * .0072f);
        if (open < .92f) return;
        float left = Rim + h + 22, line = y + (large ? 42 : 74);
        if (card is Color color) paint.Box(left, line - 16, 12, 16, color);
        paint.Text(title, left + (card == null ? 0 : 22), line, small, Palette.Lime);
        paint.Text(name, left - 1, y + (large ? 107 : 47), size, Palette.Paper, 0, Painter.Title);
        if (end == 0) return;
        paint.Plate(Rim + w - end, y, end + lean, h, Palette.Paper, lean, lean);
        paint.Text(figure, Rim + w - end, y + (large ? 80 : 57), large ? 62 : 36, Palette.Ink, end + lean, Painter.Figures);
        if (under != "") paint.Text(under, Rim + w - end, y + 114, 27, Palette.Quiet, end + lean - 8, Painter.Figures);
    }

    // Who comes on and who goes off.
    private void Changes()
    {
        double age = (tape.Now - changedAt + ahead) / 120.0;
        if (age > ChangeShown || changes.Count == 0) return;
        const float w = 360, row = 66;
        float open = Ease(age * 4) * Ease((ChangeShown - age) * 4), h = row * changes.Count + (changes.Count - 1) * 3, y = 730 - h;
        if (open < .05f) return;
        for (int i = 0; i < changes.Count; i++)
        {
            var (team, on, off) = changes[i];
            float top = y + i * (row + 3);
            paint.Plate(Rim, top, w * open, row, Dark, 0, 18);
            paint.Box(Rim, top, row, row, fixture.Club(team).Shirt);
            paint.Crest(fixture.Club(team), Rim + row / 2, top + row / 2, .42f);
            if (open < .9f) continue;
            paint.Icon(Icon.Up, Rim + row + 22, top + 21, 22, Palette.Lime);
            paint.Text(on, Rim + row + 42, top + 30, 26, Palette.Paper);
            paint.Icon(Icon.Down, Rim + row + 22, top + 46, 22, Palette.Amber);
            paint.Text(off, Rim + row + 42, top + 54, 22, Palette.Pale);
        }
    }

    private void ReplayTag()
    {
        paint.Plate(Edge - 148, Upper, 148, 42, Dark, 16, 0);
        paint.Icon(Icon.Again, Edge - 110, Upper + 21, 24, Palette.Lime);
        paint.Text("REPLAY", Edge - 92, Upper + 31, 27, Palette.Paper);
        if (director.Scene is not Reel.Scene scene) return;
        // Whose moment it was: of a save the keeper's.
        int who = scene.What.Player, side = who / 11;
        Third(fixture.Club(side), fixture.Named(side, scene.Men[who]), fixture.Club(side).Name, scene.Minute, "", null, 88, 772, 1);
    }

    // Broad leaning bands in the club's colours cross the picture and hide the cut.
    private void Wipe()
    {
        float p = director.Wipe(ahead);
        if (p < 0) return;
        var club = fixture.Club(match.State == Phase.Goal ? match.ScoringTeam : 0);
        const float wide = 3700, lean = 700;
        float at = Mathf.Lerp(-wide - 300, 1900, Mathf.SmoothStep(0, 1, p));
        paint.Plate(at, -200, wide, 1300, Palette.Navy, lean, lean);
        paint.Plate(at + 90, -200, wide - 180, 1300, Palette.Lime, lean, lean);
        paint.Plate(at + 120, -200, wide - 240, 1300, club.Trim, lean, lean);
        paint.Plate(at + 220, -200, wide - 440, 1300, club.Shirt, lean, lean);
        paint.Crest(club, at + wide / 2, 450, 2.3f);
    }

    // Titles over the scenes before the match.
    private void Intro()
    {
        float t = IntroTime;
        Skip();
        if (t < Parade.Flyover)
        {
            Versus(Ease(t * 1.6 - .5) * Ease((Parade.Flyover - t) * 3));
            return;
        }
        t -= Parade.Flyover + Parade.Walkout;
        if (t < 0) return;
        int team = t < Parade.Line ? 0 : 1;
        if (team == 1) t -= Parade.Line;
        LineUp(team, Ease(t * 2 - .3) * Ease((Parade.Line - t) * 3));
    }

    // Who plays whom, and where.
    private void Versus(float open)
    {
        if (open <= 0) return;
        const float half = 470, y = 632, h = 124, gap = 96, lean = 30;
        float wide = half * open;
        for (int side = 0; side < 2; side++)
        {
            var club = fixture.Club(side);
            float x = side == 0 ? 800 - gap / 2 - wide : 800 + gap / 2;
            paint.Plate(x, y, wide, h, new(Palette.Night, .93f), side == 0 ? lean : 0, side == 0 ? 0 : lean);
            if (open < .95f) continue;
            float middle = side == 0 ? x + 96 : x + wide - 96;
            paint.Crest(club, middle, y + h / 2, .86f);
            paint.Text(Painter.Caps(club.Name), side == 0 ? middle + 62 : middle - 62, y + 72, 58, Palette.Paper, side == 0 ? 0 : -1, Painter.Title);
            paint.Stars(fixture.Teams[side].Rating, side == 0 ? middle + 74 : middle - 74 - 4 * 23.5f, y + 96, 10);
        }
        paint.Box(800 - gap / 2, y, gap, h, Palette.Lime);
        paint.Text("VS", 800 - gap / 2, y + 80, 52, Palette.Ink, gap, Painter.Title);
        if (open < .95f) return;
        paint.Plate(800 - 330, y + h, 660, 44, Palette.Paper, -20, 20);
        paint.Text($"KICK OFF CUP     {Painter.Caps(fixture.Club(0).Name)} PARK", 0, y + h + 31, 25, Palette.Ink, 1600);
    }

    private void LineUp(int team, float open)
    {
        if (open <= 0) return;
        var club = fixture.Club(team);
        var side = fixture.Teams[team];
        const float x = 120, y = 584, h = 252, head = 300, w = 1360, field = 380;
        paint.Panel(x, y, head + (w - head) * open, h, new(Palette.Slate, .95f));
        paint.Box(x, y, head, h, Palette.Navy);
        paint.Box(x, y, 8, h, club.Shirt);
        paint.Crest(club, x + 74, y + 76, .86f);
        paint.Text(Painter.Caps(club.Name), x + 28, y + 182, 54, Palette.Paper, 0, Painter.Title);
        paint.Text($"{Fixture.Shapes[(int)side.Shape]}   Overall {side.Rating}", x + 29, y + 218, 25, Palette.Lime);
        if (open < .94f) return;
        int captain = fixture.Captain(team);
        for (int i = 0; i < 11; i++)
        {
            float left = x + head + 24 + i / 4 * 216, top = y + 52 + i % 4 * 52;
            paint.Text(Painter.Number(side.Players[i].Number), left, top + 6, 32, Palette.Lime, 34, Painter.Figures);
            string name = fixture.Player(team * 11 + i);
            paint.Text(name, left + 46, top, 25, Palette.Paper);
            if (team * 11 + i == captain) paint.Text("C", left + 54 + Painter.Width(name, 25), top, 20, Palette.Lime);
            paint.Text(side.Position(i).ToString(), left + 46, top + 19, 18, Palette.Pale);
        }
        // The formation, attacking to the right.
        paint.Formation(fixture, team, x + w - field - 14, y + 14, field - 20, h - 28);
    }
}
