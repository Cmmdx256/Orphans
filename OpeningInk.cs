using System;
using System.Collections.Generic;
using System.Numerics;

namespace Orphans;

// The line under the game's own opening title, written in blood by nobody. The letters are the mod's own: strokes of a
// hand, not a font. Knows nothing of the engine, so that it can be drawn and tested without the game.
// Everything is measured in the pixels of a picture 1280 wide and 720 high, counted from its top left corner.
internal sealed class OpeningInk
{
    // When things happen, in seconds from the first picture of the opening. The music strikes at Hit and swells again
    // while the line is written.
    public const float Bead = 1.15f, Fall = 2.84f, Hit = 3.22f, Burst = .26f,
        Settle = 7.95f, Settled = 8.9f, Write = 8.72f, Swoosh = 9.52f, Heavy = 9.74f, Written = 10.8f,
        Leave = 13.85f, Left = 14.08f, Eyes = 14.46f, Shut = 15.16f, Dark = 15.36f;

    // Where the finished title and the line below it stand.
    public const float Middle = 640, TitleWidth = 850, TitleTop = 112;
    const float Baseline = 548, Small = 50, Large = 70;
    // The part of the picture that is painted.
    public const float X = 196, Y = 440, W = 888, H = 210;

    readonly record struct Glyph(float Width, Vector2[][] Strokes);
    static Vector2[] Path(params float[] xy)
    {
        var path = new Vector2[xy.Length / 2];
        for (int i = 0; i < path.Length; i++) path[i] = new(xy[i * 2], xy[i * 2 + 1]);
        return path;
    }

    // Capitals are 10 high and small letters 6. A new path is a corner or a lifted finger.
    static readonly Dictionary<char, Glyph> letters = new()
    {
        ['M'] = new(9.2f, new[] { Path(1.3f, 10.2f, .8f, 5, 0, -.1f), Path(1.3f, 10, 2.7f, 6.6f, 4.5f, 3), Path(4.5f, 3, 6.2f, 6.8f, 8.1f, 10.4f), Path(8.1f, 10.3f, 8.5f, 5.1f, 9.3f, -.2f) }),
        ['o'] = new(6, new[] { Path(3.5f, 6, 1.1f, 5.2f, .1f, 2.9f, 1, .7f, 3.1f, 0, 5.2f, .9f, 6, 3.1f, 5.1f, 5.3f, 2.9f, 6.2f) }),
        ['d'] = new(6, new[] { Path(5.5f, 4.9f, 3.5f, 6.1f, 1.1f, 5, .1f, 2.8f, 1, .5f, 2.9f, 0, 4.7f, 1, 5.7f, 2.8f), Path(6.1f, 10.7f, 5.8f, 5, 5.9f, 1.1f, 6.7f, -.1f) }),
        ['e'] = new(5.5f, new[] { Path(.5f, 3, 3, 3.3f, 5.4f, 3.7f), Path(5.4f, 3.7f, 4.8f, 5.6f, 3, 6.2f, 1, 5.1f, .1f, 2.8f, 1, .6f, 3.1f, -.1f, 5.5f, 1.1f) }),
        ['B'] = new(6.8f, new[] { Path(1.3f, 10.3f, .8f, 5, 0, -.2f), Path(.4f, 9.6f, 3.6f, 10.5f, 5.9f, 8.8f, 4.7f, 6.4f, 1.1f, 5.4f), Path(1.1f, 5.4f, 5.1f, 5.3f, 6.6f, 2.8f, 4.8f, .4f, -.3f, -.1f) }),
        ['C'] = new(7.6f, new[] { Path(7.4f, 8.3f, 6, 10, 3.5f, 9.7f, 1, 7.2f, .1f, 4.1f, 1.2f, 1.1f, 3.8f, -.1f, 6.2f, .5f, 7.8f, 2.2f) }),
        ['m'] = new(9.4f, new[] { Path(.1f, 6.3f, .5f, 3.2f, .3f, -.1f), Path(.5f, 3.9f, 1.9f, 5.9f, 3.7f, 5.9f, 4.4f, 4.1f, 4.4f, 0), Path(4.5f, 3.9f, 6, 5.9f, 7.9f, 5.8f, 8.7f, 4, 9.2f, -.2f) }),
        ['x'] = new(5.8f, new[] { Path(.1f, 6.6f, 2.8f, 3.1f, 6.1f, -.5f), Path(5.9f, 6.9f, 2.9f, 3, -.3f, -.7f) }),
        ['2'] = new(6.5f, new[] { Path(.3f, 7.5f, 1.4f, 9.6f, 3.6f, 10.1f, 5.6f, 8.6f, 5.1f, 6, 2.8f, 3, 0, .1f), Path(0, .1f, 3.3f, .7f, 6.9f, 0) }),
        ['5'] = new(6.3f, new[] { Path(6.4f, 10.3f, 3.6f, 9.9f, 1.2f, 9.9f), Path(1.2f, 9.9f, .9f, 7.7f, .6f, 5.6f), Path(.6f, 5.6f, 3, 6.5f, 5.5f, 5.3f, 6.2f, 3, 5, .7f, 2.6f, -.2f, 0, .9f) }),
        ['6'] = new(6.1f, new[] { Path(5.5f, 10.3f, 2.8f, 8.3f, .8f, 5.1f, .2f, 2.6f, 1.1f, .6f, 3.1f, -.1f, 5.3f, .8f, 6.1f, 2.9f, 5, 4.9f, 3, 5.4f, .9f, 4) }),
        // The left arm of the y. Its long stroke runs on below the name, as the l of the title does.
        ['y'] = new(5.6f, new[] { Path(.1f, 6.4f, .9f, 3.6f, 2.9f, 2.4f, 4.6f, 3.6f) })
    };

    readonly struct Dab(Vector2 at, float radius, float when)
    {
        public readonly Vector2 At = at;
        public readonly float Radius = radius, When = when;
    }

    // Blood that runs down from a letter: from where, how far, and between which moments.
    readonly record struct Run(Vector2 From, float Length, float Width, float Start, float Time);

    readonly List<Dab> dabs = new();
    readonly List<Run> runs = new();
    // Where the finger is and how fast it goes in which stroke, for the sound.
    public readonly List<(int Stroke, float When, float Speed, float Weight, float X)> Touch = new();

    public readonly int Columns, Rows;
    readonly float scale;
    readonly byte[] cover;
    readonly float[] born;
    readonly byte[] picture;
    // Four bytes for each point, from the bottom row up as the engine wants it.
    public byte[] Pixels => picture;

    // scale: how many points are painted for one pixel of the measure.
    public OpeningInk(float scale)
    {
        this.scale = scale;
        Columns = (int)MathF.Round(W * scale);
        Rows = (int)MathF.Round(H * scale);
        cover = new byte[Columns * Rows];
        born = new float[Columns * Rows];
        picture = new byte[Columns * Rows * 4];
        Compose();
        Soak();
    }

    static float Width(string word, float gap)
    {
        float all = 0;
        foreach (char c in word) all += letters[c].Width + gap;
        return all - gap;
    }

    const float Gap = 1.5f, Between = 4.2f, Before = 4.4f, Close = 1.75f;
    static readonly float whole = (Width("Modded", Gap) + Between + Width("By", Gap) + Before) * Small / 10 + Width("Cmmdx256", Close) * Large / 10;
    // Where the finger comes down first.
    public static readonly Vector2 Start = new(Middle - whole / 2 + 2.3f * Small / 10, Baseline - 10.2f * Small / 10);

    void Compose()
    {
        float small = Small / 10, large = Large / 10;
        var random = new Random(256);
        float x = Middle - whole / 2;
        // How long a stroke takes grows slower than its length: short ones are not hurried, long ones are flung.
        float at = Write;
        var strokes = new List<(Vector2[] Path, float Weight, bool Runs)>();
        void Word(string word, float size, float gap, float weight)
        {
            foreach (char c in word)
            {
                var glyph = letters[c];
                float lift = (random.NextSingle() - .5f) * .7f, grow = 1 + (random.NextSingle() - .5f) * .07f, lean = .1f + (random.NextSingle() - .5f) * .05f;
                foreach (var stroke in glyph.Strokes)
                {
                    var path = new Vector2[stroke.Length];
                    for (int i = 0; i < path.Length; i++)
                    {
                        var p = stroke[i] * grow;
                        path[i] = new(x + (p.X + p.Y * lean) * size, Baseline - (p.Y + lift) * size);
                    }
                    strokes.Add((path, weight, stroke[^1].Y < 1.2f));
                }
                x += (glyph.Width + gap) * size;
            }
        }
        void Lay(float until)
        {
            float all = 0;
            foreach (var s in strokes) all += MathF.Pow(Long(s.Path), .72f);
            float each = (until - at) / all;
            foreach (var s in strokes)
            {
                float takes = MathF.Pow(Long(s.Path), .72f) * each;
                Draw(s.Path, s.Weight, at, takes * .84f, random, s.Runs);
                at += takes;
            }
            strokes.Clear();
        }

        Word("Modded", small, Gap, 4.2f);
        x += (Between - Gap) * small;
        Word("By", small, Gap, 4.2f);
        // Now the y is where it is, and its tail loops back and runs on below the name.
        float y = x - (letters['y'].Width + Gap) * small, from = x + (Before - Gap) * small;
        Lay(Swoosh);
        Vector2 T(float a, float b) => new(y + (a + b * .1f) * small, Baseline - b * small);
        float right = from + Width("Cmmdx256", Close) * large;
        strokes.Add((new[] { T(5.6f, 6.7f), T(4.2f, 2), T(2.6f, -2.2f), T(.7f, -4), T(-1.3f, -3.6f), T(-1, -2.3f), T(2, -1.95f), T(8, -2.05f),
            new(from + (right - from) * .35f, Baseline + 2.15f * small), new(from + (right - from) * .72f, Baseline + 1.9f * small), new(right + 10, Baseline + 2.05f * small) }, 2.6f, false));
        Lay(Heavy);
        x = from;
        Word("Cmmdx256", large, Close, 7);
        Lay(Written);
    }

    static float Long(Vector2[] path)
    {
        float all = 0;
        for (int i = 1; i < path.Length; i++) all += Vector2.Distance(path[i - 1], path[i]);
        return all;
    }

    static Vector2 Curve(Vector2[] p, float t)
    {
        int i = Math.Clamp((int)t, 0, p.Length - 2);
        t -= i;
        var a = i > 0 ? p[i - 1] : p[0] * 2 - p[1];
        var d = i + 2 < p.Length ? p[i + 2] : p[^1] * 2 - p[^2];
        // A curve through all four points.
        Vector2 b = p[i], c = p[i + 1];
        return .5f * (2 * b + (c - a) * t + (2 * a - 5 * b + 4 * c - d) * (t * t) + (3 * b - a - 3 * c + d) * (t * t * t));
    }

    int drawn;
    // One stroke of the finger: it presses at the start, runs dry towards the end and never keeps quite to its way.
    void Draw(Vector2[] path, float weight, float at, float takes, Random random, bool runs)
    {
        float length = Long(path);
        int steps = Math.Max(4, (int)(length * scale / 1.2f));
        float wobble = random.NextSingle() * 9, wave = random.NextSingle() * 9;
        var before = path[0];
        drawn++;
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            var p = Curve(path, t * (path.Length - 1));
            // Slow in, quick, slow out.
            float when = at + takes * (.5f - .5f * MathF.Cos(MathF.PI * MathF.Pow(t, .92f)));
            float press = 1.18f - .42f * t + .16f * MathF.Sin(wobble + t * length * .06f) + .1f * MathF.Sin(wave + t * length * .19f);
            // The finger comes down and is lifted.
            press *= MathF.Min(1, .55f + 3 * t) * MathF.Min(1, .5f + 3.4f * (1 - t));
            p += new Vector2(MathF.Sin(wave + t * length * .045f), MathF.Cos(wobble + t * length * .052f)) * .55f;
            dabs.Add(new(p, weight * press, when));
            if (i % 4 == 0) Touch.Add((drawn, when, Vector2.Distance(p, before) / Math.Max(.004f, takes / steps * 4) / 900, weight / 7, p.X));
            if (i % 4 == 0) before = p;
        }
        // Specks beside the stroke, more of them where it was flung.
        for (int n = (int)(length * weight * .012f); n > 0; n--)
        {
            float t = random.NextSingle(), turn = random.NextSingle() * 6.283f, far = weight * (1.3f + 2.6f * MathF.Pow(random.NextSingle(), 2));
            var p = Curve(path, t * (path.Length - 1)) + new Vector2(MathF.Cos(turn), MathF.Sin(turn)) * far;
            dabs.Add(new(p, .5f + 1.1f * MathF.Pow(random.NextSingle(), 3), at + takes * t + .05f));
        }
        if (!runs || random.NextSingle() > .62f) return;
        // What is too much runs down from the lower end.
        var end = path[^1];
        if (path[0].Y > end.Y) end = path[0];
        this.runs.Add(new(end + new Vector2((random.NextSingle() - .5f) * weight * .5f, -weight * .3f), (14 + 44 * MathF.Pow(random.NextSingle(), 1.6f)) * (.6f + weight * .08f),
            .9f + weight * .17f, at + takes + .25f + random.NextSingle() * .9f, 2.4f + random.NextSingle() * 1.8f));
    }

    // Smooth blots without a grid to be seen, from 0 to 1.
    static float Blot(float x, float y, int seed)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float fx = x - ix, fy = y - iy;
        fx = fx * fx * (3 - 2 * fx);
        fy = fy * fy * (3 - 2 * fy);
        float At(int a, int b)
        {
            uint h = (uint)(a * 374761393 + b * 668265263 + seed * 1274126177);
            h = (h ^ h >> 13) * 1274126177;
            return ((h ^ h >> 16) & 0xffff) / 65535f;
        }
        return (At(ix, iy) * (1 - fx) + At(ix + 1, iy) * fx) * (1 - fy) + (At(ix, iy + 1) * (1 - fx) + At(ix + 1, iy + 1) * fx) * fy;
    }
    static float Rough(float x, float y, int seed) => .6f * Blot(x, y, seed) + .4f * Blot(x * 2.1f + 5, y * 2.1f + 3, seed + 1);
    static float Smooth(float low, float high, float v)
    {
        v = Math.Clamp((v - low) / (high - low), 0, 1);
        return v * v * (3 - 2 * v);
    }

    // The strokes become blood: ragged at the edge and torn open inside, like the letters of the title.
    void Soak()
    {
        var near = new float[cover.Length];
        Array.Fill(near, 9);
        Array.Fill(born, float.MaxValue);
        foreach (var dab in dabs)
        {
            float cx = (dab.At.X - X) * scale, cy = (dab.At.Y - Y) * scale, r = Math.Max(.6f, dab.Radius * scale), far = r * 1.75f + 1;
            int x0 = Math.Max(0, (int)(cx - far)), x1 = Math.Min(Columns - 1, (int)(cx + far)), y0 = Math.Max(0, (int)(cy - far)), y1 = Math.Min(Rows - 1, (int)(cy + far));
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                {
                    float dx = x + .5f - cx, dy = y + .5f - cy, d = MathF.Sqrt(dx * dx + dy * dy) / r;
                    if (d > 1.75f) continue;
                    int i = y * Columns + x;
                    if (d < near[i]) near[i] = d;
                    // It spreads a little after the finger has passed.
                    float when = dab.When + .05f * d;
                    if (when < born[i]) born[i] = when;
                }
        }
        float grain = 1 / (scale * 2.7f), hole = 1 / (scale * 2.3f);
        for (int y = 0; y < Rows; y++)
            for (int x = 0; x < Columns; x++)
            {
                int i = y * Columns + x;
                if (near[i] > 1.75f) continue;
                float value = 1.02f - near[i] + (Rough(x * grain, y * grain, 7) - .5f) * 1.5f;
                float torn = Rough(x * hole * .8f + 40, y * hole, 23);
                if (torn > .57f) value -= (torn - .57f) * 5.2f * Math.Min(1, near[i] * 1.6f + .35f);
                cover[i] = (byte)(255 * Smooth(.12f, .34f, value));
            }
    }

    // Whether the picture still changes at this moment.
    public static bool Moves(float now) => now is > Write and < Left;

    // The whole picture as it is at a moment.
    public void Paint(float now)
    {
        const byte Red = 237;
        for (int y = 0; y < Rows; y++)
        {
            int to = (Rows - 1 - y) * Columns * 4, i = y * Columns;
            for (int x = 0; x < Columns; x++, i++, to += 4)
            {
                float age = now - born[i];
                int a = age <= 0 ? 0 : age >= .09f ? cover[i] : (int)(cover[i] * (age / .09f));
                // Fresh blood is lighter for a moment.
                int fresh = age is > 0 and < .5f ? (int)(96 * (1 - age / .5f)) : 0;
                picture[to] = (byte)Math.Min(255, Red + fresh / 4);
                picture[to + 1] = (byte)fresh;
                picture[to + 2] = (byte)(fresh * 3 / 4);
                picture[to + 3] = (byte)a;
            }
        }
        foreach (var run in runs) Trickle(run, now);
    }

    void Trickle(Run run, float now)
    {
        float t = (now - run.Start) / run.Time;
        if (t <= 0) return;
        // It gathers, goes, and stops when there is no more of it.
        t = Math.Min(1, t);
        float gone = run.Length * (t < .25f ? 1.2f * t * t : .075f + .925f * (1 - MathF.Pow(1 - (t - .25f) / .75f, 2.2f)));
        float head = run.Width * (1.5f - .35f * t), thin = run.Width * .62f;
        float cx = (run.From.X - X) * scale, top = (run.From.Y - Y) * scale, bottom = top + gone * scale, big = head * scale;
        int x0 = Math.Max(0, (int)(cx - big - 2)), x1 = Math.Min(Columns - 1, (int)(cx + big + 2)), y0 = Math.Max(0, (int)top), y1 = Math.Min(Rows - 1, (int)(bottom + big * 1.3f + 1));
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                float dx = x + .5f - cx - MathF.Sin((y - top) * .05f / scale + run.Start * 9) * .5f * scale, dy = y + .5f - bottom;
                // A thin thread with a drop at its end.
                float thread = dy > 0 ? 9 : MathF.Abs(dx) / (thin * scale * (1 + .5f * MathF.Exp(-(y - top) / (4 * scale))));
                float drop = MathF.Sqrt(dx * dx + (dy > 0 ? dy * dy * .7f : dy * dy * .3f)) / big;
                float a = Smooth(1.12f, .82f, Math.Min(thread, drop));
                if (a <= 0) continue;
                int to = ((Rows - 1 - y) * Columns + x) * 4;
                int have = picture[to + 3], want = (int)(255 * a);
                if (want <= have) continue;
                picture[to] = 237; picture[to + 1] = picture[to + 2] = 0;
                picture[to + 3] = (byte)want;
            }
    }

    // ---- The drop of the beginning ----

    // How the drop hangs and falls: its place above the middle (1 at the upper edge of the picture, 0 where it lands),
    // how big it is and how long it is drawn out. Nothing while there is none.
    public static (float Up, float Size, float Long)? Drop(float now)
    {
        if (now < Bead || now >= Hit) return null;
        if (now < Fall)
        {
            float t = (now - Bead) / (Fall - Bead), grown = Smooth(0, 1, t);
            // It swells, trembles, and pulls a neck before it lets go.
            float shiver = .035f * MathF.Sin(now * 21) * t * t, neck = Smooth(.72f, 1, t);
            return (1.06f - .13f * grown - .05f * neck, .22f + .78f * grown, 1 + .16f * grown + .5f * neck + shiver);
        }
        float fallen = (now - Fall) / (Hit - Fall);
        return (.88f * (1 - fallen * fallen), 1, 1.66f - .36f * Smooth(0, .35f, fallen) + .75f * fallen * fallen);
    }

    // How far the ring has opened where the drop landed: 0 to 1, a little too far and back.
    public static float Ring(float now)
    {
        float t = Math.Clamp((now - Hit) / Burst, 0, 1), u = t - 1;
        return 1 + 2.1f * u * u * u + 1.1f * u * u;
    }

    // The drop that falls from the foot of the title to where the first letter begins: how much of it hangs there, and
    // how far it has fallen.
    public static (float Size, float Fallen)? Second(float now)
    {
        const float Lets = Write - .24f;
        if (now < Settle + .15f || now >= Write) return null;
        float down = Math.Max(0, (now - Lets) / (Write - Lets));
        return (Smooth(Settle + .15f, Lets, now), down * down);
    }

    // The title eases from the pace it had to its last place: from and to are places, pace is measured in units a second.
    public static float Ease(float from, float to, float pace, float now)
    {
        const float Time = Settled - Settle;
        float u = Math.Clamp((now - Settle) / Time, 0, 1), u2 = u * u, u3 = u2 * u;
        return (2 * u3 - 3 * u2 + 1) * from + (u3 - 2 * u2 + u) * Time * pace + (3 * u2 - 2 * u3) * to;
    }
    // After that everything comes closer, hardly to be noticed.
    public static float Creep(float now) => 1 + .022f * Smooth(0, 1, (now - Settle) / (Leave - Settle));

    // The light on the wall while everything is there. It is an old bulb.
    public static float Bulb(float now)
    {
        if (now < Settled) return 1;
        // At the end it gives up.
        if (now >= Leave) return now < Leave + .06f ? .12f : now < Leave + .14f ? .75f : .75f * (1 - Smooth(Leave + .14f, Left, now));
        float dip = 1;
        foreach (var (at, deep, length) in flickers) if (now >= at && now < at + length) dip = Math.Min(dip, deep);
        return dip * (1 - .035f * (.5f + .5f * MathF.Sin(now * 5.3f) * MathF.Sin(now * 1.9f)));
    }
    static readonly (float At, float Deep, float Length)[] flickers = { (11.62f, .42f, .07f), (11.76f, .7f, .05f), (12.98f, .3f, .06f), (13.12f, .62f, .08f) };

    // The two rings do not need the bulb.
    public static float Rings(float now) => now < Leave ? 0 : (now < Leave + .06f ? .5f : 1) * (1 - Smooth(Shut + .06f, Dark - .03f, now));
    // How far they have moved together, to where a face would be.
    public static float Together(float now) => Smooth(Left, Eyes - .04f, now);

    // What looks out of the two rings when all else is gone: how far it is open and where it looks, -1 to 1.
    public static (float Open, float Side, float Down) Look(float now)
    {
        if (now < Eyes || now > Shut + .1f) return default;
        float open = Smooth(0, .1f, now - Eyes) * (1 - Smooth(0, .08f, now - Shut));
        // One blink before the last.
        float blink = MathF.Abs(now - Eyes - .5f);
        if (blink < .06f) open *= blink / .06f;
        // First at the names, then at whoever sits there.
        float away = 1 - Smooth(Eyes + .27f, Eyes + .33f, now);
        return (open, -.75f * away * Smooth(Eyes + .1f, Eyes + .15f, now), .3f * away);
    }

    // ---- What is heard ----

    // Models/Opening.wav: the drop that tears, falls and bursts, a pen that is clicked open, writes the line and is put
    // away, two late drops and the bulb. tools/opening_sound.py makes it to these times out of the strokes in Touch.
    public const string Sound = "Orphans.Opening.wav";

    // The pen is heard where it writes: -1 at the left edge of the picture, 1 at the right.
    public float Side(float now)
    {
        if (now < Write - .6f || now > Written + 1) return 0;
        int i = 0;
        while (i + 1 < Touch.Count && Touch[i + 1].When <= now) i++;
        return Math.Clamp((Touch[i].X - Middle) / 640, -1, 1);
    }

    // ---- Small pictures ----

    // Four bytes a point, from the bottom row up. A drop with a neck, a round speck, and an eye.
    public const int DropW = 64, DropH = 128, Speck = 32, EyeW = 128, EyeH = 64;
    static byte[] Picture(int w, int h, Func<float, float, (float R, float G, float B, float A)> at)
    {
        var all = new byte[w * h * 4];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                var (r, g, b, a) = at((x + .5f) / w * 2 - 1, (y + .5f) / h);
                int i = (y * w + x) * 4;
                (all[i], all[i + 1], all[i + 2], all[i + 3]) = ((byte)(255 * Math.Clamp(r, 0, 1)), (byte)(255 * Math.Clamp(g, 0, 1)), (byte)(255 * Math.Clamp(b, 0, 1)), (byte)(255 * Math.Clamp(a, 0, 1)));
            }
        return all;
    }
    public static byte[] DropPicture() => Picture(DropW, DropH, (x, up) =>
    {
        // Round below, and above the belly the neck runs out.
        float y = up * 2, wide = 2.85f * MathF.Sqrt(up) * MathF.Pow(1 - up, 1.5f);
        float a = Smooth(.06f, -.06f, MathF.Abs(x) - wide) * (wide > .01f ? 1 : 0);
        float shine = Smooth(.2f, .05f, MathF.Sqrt((x + .36f) * (x + .36f) + (y - .72f) * (y - .72f) * .35f)), dark = Smooth(.35f, 1, MathF.Abs(x) / MathF.Max(.05f, wide));
        return (.93f - .3f * dark + shine * .07f, .62f * shine, .55f * shine, a);
    });
    public static byte[] SpeckPicture() => Picture(Speck, Speck, (x, up) =>
    {
        float y = up * 2 - 1;
        return (.93f, 0, 0, Smooth(1, .7f, MathF.Sqrt(x * x + y * y)));
    });
    public static byte[] EyePicture() => Picture(EyeW, EyeH, (x, up) =>
    {
        // An almond of milk with a pin-hole of a pupil.
        float y = up * 2 - 1, lid = .8f * MathF.Pow(MathF.Max(0, 1 - x * x / .8f), .75f);
        float a = Smooth(.1f, -.05f, MathF.Abs(y) - lid) * (x * x < .8f ? 1 : 0);
        float r = MathF.Sqrt(x * x * 4 + y * y), ball = 1 - .35f * Smooth(.3f, 1.7f, r), vein = .22f * Smooth(.8f, 1.8f, r) * Rough(x * 9 + 9, y * 5 + 9, 5);
        float hole = Smooth(.2f, .29f, r), iris = 1 - .25f * Smooth(.62f, .5f, r) * hole;
        return (ball * hole * iris + .04f, (ball - vein) * hole * iris + .02f, (ball - vein * 1.2f) * hole * iris * .95f + .02f, a);
    });
}
