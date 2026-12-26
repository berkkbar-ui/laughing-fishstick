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
        Third(club, fixture.Player(news.Player), title, goal ? scoreline : minute, goal ? minute : "", card, goal ? 124 : 84, (low ? 860 : 720) - (goal ? 124 : 84), open);
    }

    // The lower third: the club, a name and what there is to say about it, and at the end the score or the minute.
    private void Third(Club club, string name, string title, string figure, string under, Color? card, float h, float y, float open)
    {
        if (open < .03f) return;
        bool large = h > 100;
        int size = large ? 54 : 32;
        float text = Mathf.Max(Painter.Width(name, size, Painter.Title), Painter.Width(title, large ? 20 : 17) + 24) + 48, end = large ? 170 : figure == "" ? 0 : 82, w = h + Mathf.Max(text, large ? 380 : 240) + end;
        // It grows out of the block with the crest.
        paint.Sheet(Rim, y, h + (w - h) * open, h);
        paint.Box(Rim, y, h, h, club.Shirt);
        paint.Crest(club, Rim + h / 2, y + h / 2, h * .0072f);
        if (open < .92f) return;
        float left = Rim + h + 24, line = y + (large ? 38 : 66);
        if (card is Color color) paint.Box(left, line - 14, 11, 15, color);
        paint.Text(title, left + (card == null ? 0 : 20), line, large ? 20 : 17, Palette.Quiet, 0, large ? Painter.Semi : Painter.Plain);
        paint.Text(name, left - 1, y + (large ? 96 : 42), size, Palette.Ink, 0, Painter.Title);
        if (end == 0) return;
        paint.Box(Rim + w - end, y, end, h, Palette.Ink);
        paint.Text(figure, Rim + w - end, y + (large ? 72 : 52), large ? 48 : 27, Palette.Paper, end, Painter.Figures);
        if (under != "") paint.Text(under, Rim + w - end, y + 103, 20, Palette.Paper, end, Painter.Figures);
    }

    // Who comes on and who goes off.
    private void Changes()
    {
        double age = (tape.Now - changedAt + ahead) / 120.0;
        if (age > ChangeShown || changes.Count == 0) return;
        const float w = 340, row = 62;
        float open = Ease(age * 4) * Ease((ChangeShown - age) * 4), h = row * changes.Count + (changes.Count - 1) * 3, y = 730 - h;
        if (open < .05f) return;
        for (int i = 0; i < changes.Count; i++)
        {
            var (team, on, off) = changes[i];
            float top = y + i * (row + 3);
            paint.Sheet(Rim, top, w * open, row);
            paint.Box(Rim, top, row, row, fixture.Club(team).Shirt);
            paint.Crest(fixture.Club(team), Rim + row / 2, top + row / 2, .42f);
            if (open < .9f) continue;
            paint.Icon(Icon.Up, Rim + row + 22, top + 19, 20, Palette.Good);
            paint.Text(on, Rim + row + 42, top + 26, 20, Palette.Ink);
            paint.Icon(Icon.Down, Rim + row + 22, top + 43, 20, Palette.Bad);
            paint.Text(off, Rim + row + 42, top + 49, 17, Palette.Quiet, 0, Painter.Plain);
        }
    }

    private void ReplayTag()
    {
        paint.Box(Edge - 118, Upper, 118, 40, Palette.Ink);
        paint.Icon(Icon.Again, Edge - 98, Upper + 20, 22, Palette.Paper);
        paint.Text("Replay", Edge - 80, Upper + 27, 19, Palette.Paper);
        if (director.Scene is not Reel.Scene scene) return;
        // Whose moment it was: of a save the keeper's.
        Third(fixture.Club(scene.What.Player / 11), fixture.Player(scene.What.Player), fixture.Club(scene.What.Player / 11).Name, scene.Minute, "", null, 84, 776, 1);
    }

    // Broad bands in the club's colours cross the picture and hide the cut.
    private void Wipe()
    {
        float p = director.Wipe(ahead);
        if (p < 0) return;
        var club = fixture.Club(match.State == Phase.Goal ? match.ScoringTeam : 0);
        const float wide = 3000;
        float at = Mathf.Lerp(-wide - 300, 1900, Mathf.SmoothStep(0, 1, p));
        paint.Box(at, -200, wide, 1300, club.Trim);
        paint.Box(at + 120, -200, wide - 240, 1300, Palette.Paper);
        paint.Box(at + 160, -200, wide - 320, 1300, club.Shirt);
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
        const float half = 460, y = 640, h = 120, gap = 72;
        float wide = half * open;
        for (int side = 0; side < 2; side++)
        {
            var club = fixture.Club(side);
            float x = side == 0 ? 800 - gap / 2 - wide : 800 + gap / 2;
            paint.Box(x, y, wide, h, club.Shirt);
            if (open < .95f) continue;
            paint.Crest(club, side == 0 ? x + 70 : x + wide - 70, y + h / 2, .8f);
            paint.Text(club.Name, side == 0 ? x + 140 : x + wide - 140, y + 78, 50, club.Print, side == 0 ? 0 : -1, Painter.Title);
        }
        paint.Box(800 - gap / 2, y, gap, h, Palette.Ink);
        paint.Text("v", 800 - gap / 2, y + 73, 38, Palette.Paper, gap, Painter.Title);
        if (open < .95f) return;
        paint.Sheet(800 - gap / 2 - half, y + h, 2 * half + gap, 44);
        paint.Text($"Kick Off Cup,  {fixture.Club(0).Name} Park", 0, y + h + 29, 19, Palette.Ink, 1600);
    }

    private void LineUp(int team, float open)
    {
        if (open <= 0) return;
        var club = fixture.Club(team);
        var side = fixture.Teams[team];
        const float x = 120, y = 600, h = 236, head = 300, w = 1360, field = 340;
        paint.Sheet(x, y, head + (w - head) * open, h);
        paint.Box(x, y, head, h, club.Shirt);
        paint.Crest(club, x + 66, y + 76, .8f);
        paint.Text(club.Name, x + 26, y + 176, 42, club.Print, 0, Painter.Title);
        paint.Text($"{Fixture.Shapes[(int)side.Shape]},  overall {side.Rating}", x + 27, y + 206, 18, club.Print);
        if (open < .94f) return;
        int captain = fixture.Captain(team);
        for (int i = 0; i < 11; i++)
        {
            float left = x + head + 28 + i / 4 * 228, top = y + 50 + i % 4 * 48;
            paint.Text(Painter.Number(side.Players[i].Number), left, top, 22, Palette.Quiet, 32, Painter.Figures);
            string name = fixture.Player(team * 11 + i);
            paint.Text(name, left + 42, top - 1, 20, Palette.Ink);
            if (team * 11 + i == captain) paint.Text("C", left + 50 + Painter.Width(name, 20), top - 1, 15, Palette.Quiet);
            paint.Text(side.Position(i).ToString(), left + 42, top + 17, 14, Palette.Quiet, 0, Painter.Plain);
        }
        // The formation, attacking to the right.
        paint.Formation(fixture, team, x + w - field, y, field, h);
    }
}
