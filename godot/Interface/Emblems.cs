using Godot;
using FootballSim;
using System;

// Shirts, crests, pitches and formations.
internal sealed partial class Painter
{
    private static readonly Vector2[] Shield = [new(-46, -44), new(-20, -50), new(0, -56), new(20, -50), new(46, -44), new(45, 6), new(38, 27), new(22, 44), new(0, 58), new(-22, 44), new(-38, 27), new(-45, 6)];
    private readonly Vector2[] outline = new Vector2[Shield.Length],
        // From the top of the shield down its right side to the tip, and all the way round.
        half = new Vector2[7], edge = new Vector2[Shield.Length + 1];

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

    // The same on mown grass.
    public void Grass(float x, float y, float w, float h, int strips = 10)
    {
        for (int i = 0; i < strips; i++) Box(x + i * w / strips, y, w / strips, h, i % 2 == 0 ? Palette.Turf : Palette.Mown);
        Pitch(x + 8, y + 8, w - 16, h - 16, new(Palette.Paper, .65f), 1.6f);
    }

    // Where a place of a formation lies on a pitch that is attacked to the right, as shares of its length and width.
    public static Vector2 Spot(Shape shape, int place) => Positions.Of(shape)[place] is var at ? new(place == 0 ? .065f : .56f + at.X * .0225f, .5f - at.Y / 53) : default;

    // Eleven numbered shirts in their places on a pitch.
    public void Formation(Fixture fixture, int team, float x, float y, float w, float h, float size = 1)
    {
        var side = fixture.Teams[team];
        Grass(x, y, w, h);
        for (int i = 0; i < 11; i++)
        {
            var at = new Vector2(x, y) + Spot(side.Shape, i) * new Vector2(w, h);
            Jersey(fixture.Club(team), i == 0 ? fixture.Keeper(team) : null, at.X, at.Y, .3f * size, side.Players[i].Number);
        }
    }

    // A shirt with its number, 100 units wide at scale 1. keeper: the colour of a goalkeeper's.
    private static readonly Vector2[] Cut = [new(-17, -46), new(-7, -40), new(7, -40), new(17, -46), new(34, -39), new(52, -14), new(37, -2), new(29, -11), new(29, 46), new(-29, 46), new(-29, -11), new(-37, -2), new(-52, -14), new(-34, -39)];
    private readonly Vector2[] cut = new Vector2[Cut.Length], seam = new Vector2[Cut.Length + 1];
    public void Jersey(Club club, Color? keeper, float x, float y, float scale, int number)
    {
        for (int k = 0; k <= Cut.Length; k++) seam[k] = new Vector2(x, y) + Cut[k % Cut.Length] * scale;
        Array.Copy(seam, cut, cut.Length);
        Board.DrawColoredPolygon(cut, keeper ?? club.Shirt);
        // The sleeves in the second colour of the club.
        if (keeper == null)
            for (int way = -1; way < 2; way += 2)
                Four(new Vector2(x, y) + new Vector2(way * 45, -23) * scale, new Vector2(x, y) + new Vector2(way * 52, -14) * scale, new Vector2(x, y) + new Vector2(way * 37, -2) * scale, new Vector2(x, y) + new Vector2(way * 31, -9) * scale, club.Second);
        Board.DrawPolyline(seam, new(Palette.Ink, .55f), 1.4f, true);
        int size = (int)(46 * scale);
        if (size >= 10) Text(Number(number), x - 50 * scale, y + 22 * scale, size, keeper == null ? club.Print : Palette.Ink, 100 * scale, Figures);
    }

    // The right half of a badge in one colour, and its edge as a line.
    private void Shade(float x, float y, float scale, Color color)
    {
        for (int k = 0; k < half.Length; k++) half[k] = new Vector2(x, y) + Shield[k + 2] * scale;
        Board.DrawColoredPolygon(half, color);
    }

    private void Outline(float x, float y, float scale, Color color, float width)
    {
        for (int k = 0; k < edge.Length; k++) edge[k] = new Vector2(x, y) + Shield[k % Shield.Length] * scale;
        Board.DrawPolyline(edge, color, width, true);
    }

    // A club's badge, 100 units wide at scale 1.
    public void Crest(Club club, float x, float y, float scale)
    {
        Plate(new Color("f4f7ff"), 1.07f);
        Plate(club.Trim, 1);
        Plate(club.Shirt, .87f);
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

        // Light from the upper left, and a fine edge round it.
        Shade(x, y, scale * .87f, new(0, 0, 0, .13f));
        Outline(x, y, scale * 1.07f, new(1, 1, 1, .9f), Mathf.Max(1, scale));

        void Plate(Color color, float size)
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
