using Godot;
using FootballSim;
using System;
using System.Collections.Generic;

// Drawing in broadcast style on one full-screen control of 1600 x 900 units: panels, type, crests and pitches.
internal sealed class Painter
{
    public static readonly Color Ink = new("0a1020"), Panel = new("0b1430f0"), Soft = new("16224ae6"), Ice = new("f4f7ff"),
        Muted = new("9fb0d0"), Accent = new("35e0a1"), Warning = new("ff6b57"), Yellow = new("f6d21c"), Red = new("d81e2c");
    public static readonly Font Bold = GD.Load<Font>("res://fonts/BarlowCondensed-Bold.ttf"),
        Semi = GD.Load<Font>("res://fonts/BarlowCondensed-SemiBold.ttf"), Medium = GD.Load<Font>("res://fonts/BarlowCondensed-Medium.ttf");
    private static readonly Vector2[] Shield = [new(-46, -44), new(-20, -50), new(0, -56), new(20, -50), new(46, -44), new(45, 6), new(38, 27), new(22, 44), new(0, 58), new(-22, 44), new(-38, 27), new(-45, 6)];
    private static readonly string[] Numbers = CreateNumbers();
    private readonly Dictionary<(Color, float), StyleBoxFlat> boxes = new();
    private readonly Vector2[] quad = new Vector2[4], outline = new Vector2[Shield.Length];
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

    // A panel whose sides lean like italic type.
    public void Slant(float x, float y, float w, float h, Color color, float lean = .18f)
    {
        float o = h * lean;
        quad[0] = new(x + o, y);
        quad[1] = new(x + w + o, y);
        quad[2] = new(x + w, y + h);
        quad[3] = new(x, y + h);
        Board.DrawColoredPolygon(quad, color);
    }

    // width > 0 centres the text in it, width < 0 ends the text at x.
    public void Text(string text, float x, float baseline, int size, Color color, float width = 0, Font? font = null)
    {
        font ??= Semi;
        if (width < 0) x -= font.GetStringSize(text, HorizontalAlignment.Left, -1, size).X;
        Board.DrawString(font, new(x, baseline), text, width > 0 ? HorizontalAlignment.Center : HorizontalAlignment.Left, width > 0 ? width : -1, size, color);
    }

    public static float Width(string text, int size, Font? font = null) => (font ?? Semi).GetStringSize(text, HorizontalAlignment.Left, -1, size).X;

    public void Dot(float x, float y, float radius, Color color) => Board.DrawCircle(new(x, y), radius, color, true, -1, true);

    public void Line(float x, float y, float x2, float y2, Color color, float width = 1.5f) => Board.DrawLine(new(x, y), new(x2, y2), color, width, true);

    public void Arc(float x, float y, float radius, float from, float to, Color color, float width) =>
        Board.DrawArc(new(x, y), radius, from, to, 32, color, width, true);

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
    public void Formation(Club club, Lineup side, int team, float x, float y, float w, float h, int chosen = -1)
    {
        Pitch(x, y, w, h, new Color("f4f7ff40"));
        var places = Positions.Of(side.Shape);
        for (int i = 0; i < 11; i++)
        {
            float dx = x + w * (i == 0 ? .06f : .56f + places[i].X * .0215f), dy = y + h * (.5f - places[i].Y / 54);
            Dot(dx, dy, i == chosen ? 17 : 14, i == chosen ? Accent : Ice);
            Dot(dx, dy, 12, i == 0 ? Club.KeeperShirt(team) : club.Shirt);
            Text(Number(side.Players[i].Number), dx - 14, dy + 7, 19, i == 0 ? Ink : club.Print, 28, Bold);
        }
    }

    // A club's badge, 100 units wide at scale 1.
    public void Crest(Club club, float x, float y, float scale)
    {
        Sheet(new Color("f4f7ff"), 1.07f);
        Sheet(club.Trim, 1);
        Sheet(club.Shirt, .87f);
        var second = club.Second.IsEqualApprox(club.Trim) ? new Color("f4f7ff") : club.Second;
        switch (System.Array.IndexOf(Club.All, club))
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
