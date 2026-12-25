using Godot;
using FootballSim;
using System;
using System.Collections.Generic;

// Drawing on one full-screen control of 1600 x 900 units: panels, type, buttons, crests and pitches.
internal sealed class Painter
{
    public static readonly Font Bold = GD.Load<Font>("res://fonts/BarlowCondensed-Bold.ttf"),
        Semi = GD.Load<Font>("res://fonts/BarlowCondensed-SemiBold.ttf"), Medium = GD.Load<Font>("res://fonts/BarlowCondensed-Medium.ttf");
    private static readonly Vector2[] Shield = [new(-46, -44), new(-20, -50), new(0, -56), new(20, -50), new(46, -44), new(45, 6), new(38, 27), new(22, 44), new(0, 58), new(-22, 44), new(-38, 27), new(-45, 6)];
    private static readonly string[] Numbers = CreateNumbers();
    private readonly Dictionary<(Color, float), StyleBoxFlat> boxes = [];
    private readonly Vector2[] corners = new Vector2[4], triangle = new Vector2[3], outline = new Vector2[Shield.Length],
        // From the top of the shield down its right side to the tip, and all the way round.
        half = new Vector2[7], edge = new Vector2[Shield.Length + 1];
    public readonly Control Board = new() { Size = new(1600, 900), MouseFilter = Control.MouseFilterEnum.Ignore };

    public Painter(Node layer, Action draw)
    {
        layer.AddChild(Board);
        Board.Draw += draw;
    }

    private static string[] CreateNumbers()
    {
        var result = new string[200];
        for (int i = 0; i < result.Length; i++) result[i] = i.ToString();
        return result;
    }

    // Text for a number, without making a new string every frame.
    public static string Number(int n) => n >= 0 && n < Numbers.Length ? Numbers[n] : n.ToString();

    public void Box(float x, float y, float w, float h, Color color, float radius = 0)
    {
        if (radius <= 0)
        {
            Board.DrawRect(new(x, y, w, h), color);
            return;
        }
        if (!boxes.TryGetValue((color, radius), out var box))
        {
            box = new StyleBoxFlat { BgColor = color, AntiAliasing = true };
            box.SetCornerRadiusAll((int)radius);
            boxes[(color, radius)] = box;
        }
        Board.DrawStyleBox(box, new(x, y, w, h));
    }

    // The full length in a quiet colour, and share of it, 0 to 1, in the given one.
    public void Bar(float x, float y, float w, float h, float share, Color color)
    {
        Box(x, y, w, h, Palette.Track);
        Box(x, y, w * share, h, color);
    }

    // width > 0 centres the text in it, width < 0 ends the text at x.
    public void Text(string text, float x, float baseline, int size, Color color, float width = 0, Font? font = null)
    {
        font ??= Semi;
        if (width < 0) x -= Width(text, size, font);
        Board.DrawString(font, new(x, baseline), text, width > 0 ? HorizontalAlignment.Center : HorizontalAlignment.Left, width > 0 ? width : -1, size, color);
    }

    // Text in as many lines as it takes to stay within a width.
    public void Prose(string text, float x, float baseline, int size, Color color, float width) =>
        Board.DrawMultilineString(Semi, new(x, baseline), text, HorizontalAlignment.Left, width, size, -1, color);

    public static float Width(string text, int size, Font? font = null) => (font ?? Semi).GetStringSize(text, HorizontalAlignment.Left, -1, size).X;

    public void Dot(float x, float y, float radius, Color color) => Board.DrawCircle(new(x, y), radius, color, true, -1, true);

    public void Diamond(float x, float y, float radius, Color color) => Four(new(x, y - radius), new(x + radius, y), new(x, y + radius), new(x - radius, y), color);

    // Home players are dots and away players diamonds, wherever they are only a few pixels wide.
    public void Man(int team, float x, float y, float radius, Color color)
    {
        if (team == 0) Dot(x, y, radius, color);
        else Diamond(x, y, radius * 1.3f, color);
    }

    // A panel whose sides lean by so much of its height.
    public void Slant(float x, float y, float w, float h, Color color, float lean) =>
        Four(new(x + h * lean, y), new(x + w + h * lean, y), new(x + w, y + h), new(x, y + h), color);

    private void Four(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color color)
    {
        (corners[0], corners[1], corners[2], corners[3]) = (a, b, c, d);
        Board.DrawColoredPolygon(corners, color);
    }

    // An arrow head that points left (-1) or right (1), or down (0).
    public void Arrow(float x, float y, int way, float size, Color color)
    {
        Vector2 tip = way == 0 ? new(0, .7f) : new(way * .6f, 0), first = way == 0 ? new(-1, -.5f) : new(-way * .5f, -1), second = way == 0 ? new(1, -.5f) : new(-way * .5f, 1);
        var at = new Vector2(x, y);
        (triangle[0], triangle[1], triangle[2]) = (at + first * size, at + tip * size, at + second * size);
        Board.DrawColoredPolygon(triangle, color);
    }

    // The sign for yes.
    public void Tick(float x, float y, float size, Color color)
    {
        Line(x - size, y, x - size * .3f, y + size * .7f, color, size * .45f);
        Line(x - size * .3f, y + size * .7f, x + size, y - size * .7f, color, size * .45f);
    }

    public void Line(float x, float y, float x2, float y2, Color color, float width = 1.5f) => Board.DrawLine(new(x, y), new(x2, y2), color, width, true);

    public void Arc(float x, float y, float radius, float from, float to, Color color, float width) =>
        Board.DrawArc(new(x, y), radius, from, to, 32, color, width, true);

    // A button as it looks on what the player holds, and what it does, left to right from x with the middle at y. Returns where it ends.
    public float Prompt(string button, string what, float x, float y, Color ink)
    {
        foreach (string part in Prompts.Parts(button))
        {
            float w = CapWidth(part);
            if (part is "+" or "/") Text(part, x, y + 8, 22, ink, w);
            else
            {
                Box(x, y - 14, w, 28, Palette.Ice, part.Length == 1 && Prompts.Round(part) ? 14 : 6);
                Text(part, x, y + 8, 21, Palette.Ink, w, Bold);
            }
            x += w + 4;
        }
        Text(what, x + 5, y + 8, 24, ink);
        return x + 5 + Width(what, 24);
    }

    public static float PromptWidth(string button, string what)
    {
        float w = 5 + Width(what, 24);
        foreach (string part in Prompts.Parts(button)) w += CapWidth(part) + 4;
        return w;
    }

    private static float CapWidth(string part) => part is "+" or "/" ? 12 : Math.Max(28, Width(part, 21, Bold) + 16);

    // The outline of a pitch, seen from above with the main stand at the bottom.
    public void Pitch(float x, float y, float w, float h, Color color, float line = 1.5f)
    {
        var mid = new Vector2(x + w * .5f, y + h * .5f);
        Board.DrawRect(new(x, y, w, h), color, false, line);
        Line(mid.X, y, mid.X, y + h, color, line);
        Arc(mid.X, mid.Y, h * .134f, 0, Mathf.Tau, color, line);
        for (int side = 0; side < 2; side++)
        {
            float deep = w * .157f, wide = h * .593f, small = w * .052f, narrow = h * .269f;
            Board.DrawRect(new(side == 0 ? x : x + w - deep, mid.Y - wide * .5f, deep, wide), color, false, line);
            Board.DrawRect(new(side == 0 ? x : x + w - small, mid.Y - narrow * .5f, small, narrow), color, false, line);
        }
    }

    // Eleven numbered shirts in their places on a pitch, attacking to the right.
    public void Formation(Fixture fixture, int team, float x, float y, float w, float h, int chosen = -1)
    {
        var (club, side) = (fixture.Club(team), fixture.Teams[team]);
        Pitch(x, y, w, h, new Color(Palette.Ice, .25f));
        var places = Positions.Of(side.Shape);
        for (int i = 0; i < 11; i++)
        {
            float dx = x + w * (i == 0 ? .06f : .56f + places[i].X * .0215f), dy = y + h * (.5f - places[i].Y / 54);
            Dot(dx, dy, i == chosen ? 18 : 14.5f, i == chosen ? Palette.Accent : Palette.Ice);
            Dot(dx, dy, 13, i == 0 ? fixture.Keeper(team) : club.Shirt);
            Text(Number(side.Players[i].Number), dx - 14, dy + 7, 20, i == 0 ? Palette.Ink : club.Print, 28, Bold);
        }
    }

    // The right half of a badge in one colour, and its edge as a line.
    public void Shade(float x, float y, float scale, Color color)
    {
        for (int k = 0; k < half.Length; k++) half[k] = new Vector2(x, y) + Shield[k + 2] * scale;
        Board.DrawColoredPolygon(half, color);
    }

    public void Outline(float x, float y, float scale, Color color, float width)
    {
        for (int k = 0; k < edge.Length; k++) edge[k] = new Vector2(x, y) + Shield[k % Shield.Length] * scale;
        Board.DrawPolyline(edge, color, width, true);
    }

    // A club's badge, 100 units wide at scale 1.
    public void Crest(Club club, float x, float y, float scale)
    {
        Sheet(new Color("f4f7ff"), 1.07f);
        Sheet(club.Trim, 1);
        Sheet(club.Shirt, .87f);
        var second = club.Second.IsEqualApprox(club.Trim) ? new Color("f4f7ff") : club.Second;
        switch (club.Index)
        {
            case 0:
                // A sail over water.
                Shape(club.Print, new(-3, -36), new(-3, 12), new(-29, 12));
                Shape(second, new(4, -24), new(25, 12), new(4, 12));
                Shape(club.Print, new(-31, 18), new(31, 18), new(22, 28), new(-22, 28));
                Shape(club.Trim, new(-20, 32), new(20, 32), new(0, 43));
                break;
            case 1:
                // Twin peaks.
                Shape(second, new(-36, 24), new(-10, -30), new(4, 0), new(14, -16), new(36, 24));
                Shape(club.Trim, new(-18, 24), new(0, -2), new(18, 24));
                break;
            case 2:
                // Two bars joined.
                Shape(second, new(-29, -32), new(-13, -32), new(-13, 28), new(-29, 14));
                Shape(second, new(13, -32), new(29, -32), new(29, 14), new(13, 28));
                Shape(second, new(-13, -8), new(13, -8), new(13, 8), new(-13, 8));
                break;
            default:
                // A bolt.
                Shape(second, new(8, -38), new(-25, 6), new(-4, 6), new(-11, 40), new(25, -8), new(5, -8), new(20, -38));
                break;
        }

        void Sheet(Color color, float size)
        {
            for (int k = 0; k < Shield.Length; k++) outline[k] = new Vector2(x, y) + Shield[k] * scale * size;
            Board.DrawColoredPolygon(outline, color);
        }
        void Shape(Color color, params Vector2[] path)
        {
            for (int k = 0; k < path.Length; k++) path[k] = new Vector2(x, y) + path[k] * scale;
            Board.DrawColoredPolygon(path, color);
        }
    }
}
