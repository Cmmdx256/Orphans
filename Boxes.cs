using System;

namespace Orphans;

// Menu geometry in pixels, counted from the top left corner. It knows nothing about
// Unity, so the tests can try every window shape for buttons that touch or fall outside.
internal readonly record struct Box(float X, float Y, float W, float H)
{
    public float Right => X + W;
    public float Bottom => Y + H;
    public float MidX => X + W / 2;
    public float MidY => Y + H / 2;
    public bool Contains(float x, float y) => x >= X && x < Right && y >= Y && y < Bottom;
    public Box Inset(float by) => new(X + by, Y + by, Math.Max(0, W - by * 2), Math.Max(0, H - by * 2));
    // The n-th of several equal parts side by side.
    public Box Column(int n, int count, float space)
    {
        float w = (W - space * (count - 1)) / count;
        return new(X + n * (w + space), Y, w, H);
    }
    public Box Left(float w) => new(X, Y, w, H);
    public Box Rest(float taken, float space) => new(X + taken + space, Y, Math.Max(0, W - taken - space), H);
}

// Hands out rows from the top and the bottom of an area. Rows never overlap, and they
// shrink together when a small window cannot hold all of them.
internal sealed class Stack
{
    readonly Box area;
    readonly float unit;
    float top, bottom;
    public float Space => unit * .14f;

    public Stack(Box area, float units, float largest)
    {
        this.area = area;
        unit = Math.Min(largest, area.H / units);
        top = area.Y;
        bottom = area.Bottom;
    }

    public Box Next(float units = 1)
    {
        var row = new Box(area.X, top, area.W, unit * units - Space);
        top += unit * units;
        return row;
    }
    public void Skip(float units) => top += unit * units;
    public Box Foot(float units = 1)
    {
        bottom -= unit * units;
        return new(area.X, bottom + Space, area.W, unit * units - Space);
    }
    // Everything between the rows handed out so far.
    public Box Middle => new(area.X, top, area.W, Math.Max(0, bottom - top));
}

internal static class Pages
{
    // The menu column on the left, under the place of the game's own Play button.
    public static Box Side(float w, float h, float play)
    {
        float width = Math.Min(h * .62f, w * .44f);
        return new(Math.Max(h * .02f, play - width / 2), h * .03f, width, h * .94f);
    }
    // The player's own character on the right, below the game's title.
    public static Box Card(float w, float h) => new(w - h * .305f, h * .39f, h * .27f, h * .53f);
    // Lobby chat in the gap between the two.
    public static Box Chat(float w, float h, float play)
    {
        float left = Side(w, h, play).Right + h * .02f;
        return new(left, h * .64f, Card(w, h).X - h * .02f - left, h * .3f);
    }
    // A picture of the whole player with its name below.
    public static (Box picture, Box name) Portrait(Box card)
    {
        float edge = card.H * .012f, line = card.H * .115f;
        return (new(card.X + edge, card.Y + edge, card.W - edge * 2, card.H - line - edge), new(card.X + edge, card.Bottom - line * 1.04f, card.W - edge * 2, line));
    }
    // Settings and the choice of character.
    public static Box Wide(float w, float h)
    {
        float width = Math.Min(w * .94f, h * 1.6f);
        return new((w - width) / 2, h * .05f, width, h * .9f);
    }
}
