using Godot;
using FootballSim;
using System;
using System.Collections.Generic;
using System.Linq;

// Drawing on one full-screen control of 1600 x 900 units: panels, bars, type and the buttons to press. Emblems.cs draws shirts, crests and pitches.
internal sealed partial class Painter
{
    // Title: names and headings. Figures: scores and clocks, whose digits are all equally wide. Semi and Plain: everything that is read.
    public static readonly Font Title = GD.Load<Font>("res://fonts/Title.ttf"), Figures = GD.Load<Font>("res://fonts/Figures.ttf"),
        Semi = GD.Load<Font>("res://fonts/Semi.ttf"), Plain = GD.Load<Font>("res://fonts/Text.ttf"), Signs = GD.Load<Font>("res://fonts/Icons.ttf");
    private static readonly string[] Numbers = [.. Enumerable.Range(0, 200).Select(i => i.ToString())];
    private readonly Dictionary<(Color, float), StyleBoxFlat> boxes = [];
    // A sheet of paper with a little shadow, so that it stands off the picture behind it.
    private readonly StyleBoxFlat sheet = new() { BgColor = Palette.Paper, ShadowColor = new(0, 0, 0, .22f), ShadowSize = 9, ShadowOffset = new(0, 2) };
    private readonly Vector2[] corners = new Vector2[4], triangle = new Vector2[3];
    public readonly Control Board = new() { Size = new(1600, 900), MouseFilter = Control.MouseFilterEnum.Ignore };
    // The colour of whoever plays here marks what is chosen, and this is what is written on it.
    public Color Lead { get; private set; } = Palette.Ink;
    public Color OnLead { get; private set; } = Palette.Paper;

    public Painter(Node layer, Action draw)
    {
        layer.AddChild(Board);
        Board.Draw += draw;
    }

    public void Follow(Club club) => (Lead, OnLead) = (club.Shirt, club.Print);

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

    // What stands before the picture.
    public void Sheet(float x, float y, float w, float h)
    {
        if (w > 2 && h > 2) Board.DrawStyleBox(sheet, new(x, y, w, h));
    }

    // Around what the cursor stands on where that has colours of its own.
    public void Frame(float x, float y, float w, float h, Color color, float width = 5) => Board.DrawRect(new(x, y, w, h), color, false, width);

    // A sign from the icon typeface, with its middle at a point.
    public void Icon(string sign, float x, float y, int size, Color color) => Board.DrawString(Signs, new(x - size / 2f, y + size / 2f), sign, HorizontalAlignment.Left, -1, size, color);

    // The full length in a quiet colour, and share of it, 0 to 1, in the given one.
    public void Bar(float x, float y, float w, float h, float share, Color color, Color? track = null)
    {
        Box(x, y, w, h, track ?? Palette.Track);
        if (share > 0) Box(x, y, w * Mathf.Min(share, 1), h, color);
    }

    // width > 0 centres the text in it, width < 0 ends the text at x.
    public void Text(string text, float x, float baseline, int size, Color color, float width = 0, Font? font = null)
    {
        font ??= Semi;
        if (width < 0) x -= Width(text, size, font);
        Board.DrawString(font, new(x, baseline), text, width > 0 ? HorizontalAlignment.Center : HorizontalAlignment.Left, width > 0 ? width : -1, size, color);
    }

    // As large as it can be up to a size without being wider than that.
    public void Fit(string text, float x, float baseline, int size, Color color, float widest, Font font)
    {
        while (size > 12 && Width(text, size, font) > widest) size--;
        Text(text, x, baseline, size, color, 0, font);
    }

    // Text in as many lines as it takes to stay within a width.
    public void Prose(string text, float x, float baseline, int size, Color color, float width) =>
        Board.DrawMultilineString(Plain, new(x, baseline), text, HorizontalAlignment.Left, width, size, -1, color);

    public static float Width(string text, int size, Font? font = null) => (font ?? Semi).GetStringSize(text, HorizontalAlignment.Left, -1, size).X;

    public void Dot(float x, float y, float radius, Color color) => Board.DrawCircle(new(x, y), radius, color, true, -1, true);

    public void Diamond(float x, float y, float radius, Color color) => Four(new(x, y - radius), new(x + radius, y), new(x, y + radius), new(x - radius, y), color);

    // Home players are dots and away players diamonds, wherever they are only a few pixels wide.
    public void Man(int team, float x, float y, float radius, Color color)
    {
        if (team == 0) Dot(x, y, radius, color);
        else Diamond(x, y, radius * 1.3f, color);
    }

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
        foreach (string part in Prompts.Parts(button)) x += Cap(part, x, y, ink) + 4;
        Text(what, x + 4, y + 6, 17, ink);
        return x + 4 + Width(what, 17);
    }

    // One cap, or a sign between two of them. Returns how wide it is.
    public float Cap(string part, float x, float y, Color ink)
    {
        float w = CapWidth(part);
        if (part is "+" or "/") Text(part, x, y + 6, 16, ink, w);
        else
        {
            Box(x, y - 13, w, 26, ink, part.Length == 1 && Prompts.Round(part) ? 13 : 4);
            Text(part, x, y + 6, 17, ink.Luminance > .5f ? Palette.Ink : Palette.Paper, w, Figures);
        }
        return w;
    }

    public static float PromptWidth(string button, string what)
    {
        float w = 4 + Width(what, 17);
        foreach (string part in Prompts.Parts(button)) w += CapWidth(part) + 4;
        return w;
    }

    private static float CapWidth(string part) => part is "+" or "/" ? 12 : Math.Max(26, Width(part, 17, Figures) + 14);
}
