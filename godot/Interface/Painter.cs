using Godot;
using System;
using System.Collections.Generic;
using System.Linq;

// Drawing on one full-screen control of 1600 x 900 units: panels, plates, bars, type and the buttons to press. Emblems.cs draws shirts, crests and pitches.
internal sealed partial class Painter
{
    // Title: names and headings. Figures: scores and clocks, whose digits are all equally wide. Semi and Plain: everything that is read.
    public static readonly Font Title = GD.Load<Font>("res://fonts/Title.ttf"), Figures = GD.Load<Font>("res://fonts/Figures.ttf"),
        // The first page: names on tiles, and what is read beside them.
        Name = GD.Load<Font>("res://fonts/Name.ttf"), Body = GD.Load<Font>("res://fonts/Body.ttf"),
        Semi = GD.Load<Font>("res://fonts/Semi.ttf"), Plain = GD.Load<Font>("res://fonts/Text.ttf"), Signs = GD.Load<Font>("res://fonts/Icons.ttf");
    private static readonly Texture2D stadium = GD.Load<Texture2D>("res://textures/backdrop.webp");
    private static readonly string[] Numbers = [.. Enumerable.Range(0, 200).Select(i => i.ToString())];
    private static readonly Dictionary<string, string> capitals = [];
    private readonly Dictionary<(Color, float), StyleBoxFlat> boxes = [];
    private readonly Vector2[] corners = new Vector2[4], triangle = new Vector2[3], bevelled = new Vector2[5], star = new Vector2[10];
    public readonly Control Board = new() { Size = new(1600, 900), MouseFilter = Control.MouseFilterEnum.Ignore };

    public Painter(Node layer, Action draw)
    {
        layer.AddChild(Board);
        Board.Draw += draw;
    }

    // Text for a number, and a word in capitals, without making a new string every frame.
    public static string Number(int n) => n >= 0 && n < Numbers.Length ? Numbers[n] : n.ToString();
    public static string Caps(string text)
    {
        if (capitals.TryGetValue(text, out var large)) return large;
        if (capitals.Count > 2000) capitals.Clear();
        return capitals[text] = text.ToUpperInvariant();
    }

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

    // The stadium behind the pages, also beside them on a wider or taller screen.
    public void Backdrop() => Board.DrawTextureRect(stadium, new(-400, -225, 2400, 1350), false);

    // A dark panel without its upper right corner.
    public const float Bevel = 34;
    public void Panel(float x, float y, float w, float h, Color? color = null, float bevel = Bevel)
    {
        if (w <= bevel || h <= bevel) return;
        var fill = color ?? new(Palette.Slate, .95f);
        (bevelled[0], bevelled[1], bevelled[2], bevelled[3], bevelled[4]) = (new(x, y), new(x + w - bevel, y), new(x + w, y + bevel), new(x + w, y + h), new(x, y + h));
        Board.DrawColoredPolygon(bevelled, fill);
        Board.DrawLine(bevelled[1], bevelled[2], new(fill, fill.A * .5f), 1.5f, true);
    }

    // A plate whose ends lean like this: / . before and after: how far each of them does.
    public void Plate(float x, float y, float w, float h, Color color, float before = 0, float after = 14)
    {
        if (w <= before + after) return;
        Vector2 a = new(x + before, y), b = new(x + w, y), c = new(x + w - after, y + h), d = new(x, y + h);
        Four(a, b, c, d, color);
        var edge = new Color(color, color.A * .5f);
        if (after != 0) Board.DrawLine(b, c, edge, 1.5f, true);
        if (before != 0) Board.DrawLine(a, d, edge, 1.5f, true);
    }

    // One of several white rows, every other one a little darker, and the one under the cursor.
    public void Strip(float x, float y, float w, float h, int number = 0) => Box(x, y, w, h, new(number % 2 == 0 ? Palette.Paper : Palette.Ground, .95f));

    // A heading over rows or over a part of a panel.
    public void Heading(string text, float x, float y, float w, float h = 40)
    {
        Box(x, y, w, h, new(Palette.Head, .96f));
        Text(text, x + 16, y + h / 2 + 8.5f, 25, Palette.Paper, 0, Title);
    }

    // A picture that fills a card with round corners, whatever the shape of either, light from its upper edge to its lower one as two colours say.
    private readonly Vector2[] card = new Vector2[4 * (Steps + 1)], places = new Vector2[4 * (Steps + 1)];
    private readonly Color[] shades = new Color[4 * (Steps + 1)];
    private const int Steps = 6;
    public void Card(Texture2D? picture, Rect2 to, float radius, Color above, Color below)
    {
        Round(to, radius);
        var size = picture?.GetSize() ?? Vector2.One;
        var part = to.Size / Mathf.Max(to.Size.X / size.X, to.Size.Y / size.Y);
        for (int i = 0; i < card.Length; i++)
        {
            var share = (card[i] - to.Position) / to.Size;
            places[i] = ((size - part) / 2 + part * share) / size;
            shades[i] = above.Lerp(below, share.Y);
        }
        Board.DrawPolygon(card, shades, picture == null ? null : places, picture);
    }

    // A line around such a card.
    public void Ring(Rect2 to, float radius, Color color, float width)
    {
        Round(to, radius);
        for (int i = 0; i < card.Length; i++) Board.DrawLine(card[i], card[(i + 1) % card.Length], color, width, true);
    }

    private void Round(Rect2 to, float radius)
    {
        for (int i = 0; i < card.Length; i++)
        {
            int corner = i / (Steps + 1);
            float angle = Mathf.Pi + (corner + i % (Steps + 1) / (float)Steps) * Mathf.Pi / 2;
            var middle = new Vector2(corner is 1 or 2 ? to.End.X - radius : to.Position.X + radius, corner >= 2 ? to.End.Y - radius : to.Position.Y + radius);
            card[i] = middle + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius;
        }
    }

    // From one colour on the left to another on the right.
    private readonly Color[] sides = new Color[4];
    public void Shade(float x, float y, float w, float h, Color left, Color right) => Shade(x, y, w, h, left, right, right, left);
    public void Shade(float x, float y, float w, float h, Color a, Color b, Color c, Color d)
    {
        (corners[0], corners[1], corners[2], corners[3]) = (new(x, y), new(x + w, y), new(x + w, y + h), new(x, y + h));
        (sides[0], sides[1], sides[2], sides[3]) = (a, b, c, d);
        Board.DrawPolygon(corners, sides);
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

    // The same straight on the picture, with a shadow that keeps it readable over anything bright.
    public void Over(string text, float x, float baseline, int size, Color color, float width = 0, Font? font = null)
    {
        Text(text, x + 1.5f, baseline + 1.5f, size, new(0, 0, 0, .6f), width, font);
        Text(text, x, baseline, size, color, width, font);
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

    // How good a team is, in five stars and halves of them. The middle of the first is at x. 60 has one star and 85 all five.
    public void Stars(int rating, float x, float y, float size, Color? empty = null)
    {
        int halves = Math.Clamp((int)MathF.Round((rating - 60) / 25f * 8) + 2, 1, 10);
        for (int i = 0; i < 5; i++)
        {
            float at = x + i * size * 2.35f;
            Star(at, y, size, empty ?? Palette.Rail, 10);
            if (halves > 2 * i) Star(at, y, size, Palette.Yellow, halves == 2 * i + 1 ? 6 : 10);
        }
    }

    // points: all ten, or the six of its left half.
    private void Star(float x, float y, float size, Color color, int points)
    {
        for (int k = 0; k < 10; k++)
        {
            float angle = -MathF.PI / 2 - k * MathF.PI / 5, far = k % 2 == 0 ? size : size * .42f;
            star[k] = new(x + MathF.Cos(angle) * far, y + MathF.Sin(angle) * far);
        }
        Board.DrawColoredPolygon(points == 10 ? star : star[..points], color);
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
    private const int Said = 21;
    public float Prompt(string button, string what, float x, float y, Color? ink = null)
    {
        foreach (string part in Prompts.Parts(button)) x += Cap(part, x, y, ink ?? Palette.Paper) + 4;
        if (ink is Color color) Text(what, x + 5, y + 7, Said, color);
        else Over(what, x + 5, y + 7, Said, Palette.Paper);
        return x + 5 + Width(what, Said);
    }

    // The same on the first page: a key is an outline and nothing more. Key returns how wide it is, Hint where what it does ends.
    public float Key(string part, float x, float y)
    {
        float w = Math.Max(28, Width(part, 16, Name) + 18);
        Ring(new(x, y - 14, w, 28), part.Length == 1 && Prompts.Round(part) ? 14 : 7, Palette.Ash, 1.5f);
        Text(part, x, y + 6, 16, Palette.Chalk, w, Name);
        return w;
    }

    public float Hint(string button, string what, float x, float y)
    {
        x += Key(button, x, y) + 10;
        Text(what, x, y + 6, 18, Palette.Ash, 0, Body);
        return x + Width(what, 18, Body);
    }

    // One cap, or a sign between two of them. Returns how wide it is.
    public float Cap(string part, float x, float y, Color ink)
    {
        float w = CapWidth(part);
        if (part is "+" or "/")
        {
            Text(part, x, y + 7, 19, ink, w);
            return w;
        }
        bool round = part.Length == 1 && Prompts.Round(part);
        Box(x - 1.5f, y - 14.5f, w + 3, 29, new(Palette.Paper, .7f), round ? 14.5f : 6);
        Box(x, y - 13, w, 26, Palette.Night, round ? 13 : 5);
        Text(part, x, y + 7, 20, round ? Prompts.Face(part) : Palette.Paper, w, Figures);
        return w;
    }

    public static float PromptWidth(string button, string what)
    {
        float w = 5 + Width(what, Said);
        foreach (string part in Prompts.Parts(button)) w += CapWidth(part) + 4;
        return w;
    }

    private static float CapWidth(string part) => part is "+" or "/" ? 12 : Math.Max(26, Width(part, 20, Figures) + 14);
}
