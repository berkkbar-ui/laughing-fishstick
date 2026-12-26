using Godot;
using System;
using System.Collections.Generic;

// How a row looks: a line with its value at the end, a tile with its value under the name, a button, the one thing most people came for, or nothing,
// because the page draws it.
internal enum Look { Line, Tile, Button, Main, Bare }

// Something the cursor can stand on. Act: what choosing it does. Turn: what left and right do; a row with only that is a choice.
internal sealed record Row(Rect2 Area, string Name, Look Look, Action? Act, Action<int>? Turn = null, Func<string>? Value = null, string Help = "", Func<float>? Share = null);

// One page of the menus: its rows, and what it draws behind and over them.
internal abstract class Screen(Menu menu)
{
    // The edges of everything on a page, and where its body begins and ends.
    protected const float Left = 64, Right = 1536, Top = 152, Bottom = 836;
    protected readonly Menu Menu = menu;
    protected Painter Paint => Menu.Paint;
    protected Fixture Fixture => Menu.Fixture;
    public readonly List<Row> Rows = [];

    // Fill in the rows. Called when the page opens and whenever what it offers has changed.
    public abstract void Build();
    // The row on which the cursor begins.
    public virtual int First => 0;
    // How dark the picture behind the page is. 1: it cannot be seen, and the stadium at night takes its place.
    public virtual float Cover => 1;
    // Whether the page draws the top and the bottom of the screen itself.
    public virtual bool Whole => false;
    // What other buttons do on this page, for the line at the bottom.
    public virtual IEnumerable<(string Button, string What)> More => [];
    public virtual void Behind() { }
    public virtual void Over() { }
    public virtual void Opened() { }
    // A page may keep an event for itself, and may have something of its own to go back from.
    public virtual bool Take(Key key, JoyButton pad) => false;
    public virtual bool Back() => false;
    // Whether something of the page's own has changed since it was drawn.
    public virtual bool Stale() => false;

    protected void Button(float x, float y, float w, float h, string name, Action act, bool main = false, string help = "") =>
        Rows.Add(new(new(x, y, w, h), name, main ? Look.Main : Look.Button, act, Help: help));
    protected void Choice(float x, float y, float w, float h, string name, Func<string> value, Action<int> turn, Look look = Look.Line, string help = "", Func<float>? share = null) =>
        Rows.Add(new(new(x, y, w, h), name, look, null, turn, value, help, share));
    protected static int Turned(int value, int by, int count) => (value + by + count) % count;

    // A word across the page that has to be seen.
    protected void Tell(string say, float y)
    {
        Paint.Box(Left, y, Right - Left, 56, Palette.Amber);
        Paint.Text(say, Left, y + 37, 24, Palette.Ink, Right - Left);
    }
}
