using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
namespace Orphans;

// The game writes most of its words into pictures, so Turkish needs pictures too. They are drawn here
// with Windows fonts (and a few hand strokes) at run time; nothing of the game is stored in the mod.
// Unity is not used, so the tests can draw every picture.

internal enum Face { Script, Serif, SerifBold, Sans, Arial, Palatino, Trebuchet, Times, Hand, Glossy, Scratch, Paint, Sticks }
internal enum Finish { Plain, Bevel, Stone, Worn, Shadow, Paint, Glossy }
internal enum Paper { None, Note, Sign }
internal enum Kind { Fill, Box, Disc, Ring, Holly }

// One line of words. Sizes are pixels of the game's own picture; ~ switches italic on and off.
internal sealed class Line
{
    internal readonly string Text;
    internal readonly Face Face;
    internal readonly float Cap, Baseline;
    internal float Left = -1, Centre, Width, Under, Thick, Angle, Squeeze = 1, Grow;
    internal bool SmallCaps;
    internal Line(string text, Face face, float cap, float baseline) { Text = text; Face = face; Cap = cap; Baseline = baseline; }
}

internal readonly record struct Shape(Kind Kind, float X, float Y, float W, float H, float Thick, uint Color);

internal sealed class Picture
{
    internal int W, H;
    internal Line[] Lines;
    internal uint Color = 0xFFFFFF;
    internal Finish Finish;
    internal Shape[] Shapes = Array.Empty<Shape>();
    // A part of the game's picture that carries no words (a mouse, a funnel) is kept as it is.
    internal (int X, int Y, int W, int H) Keep;
    internal Paper Paper;
    internal bool NeedsOriginal => Keep.W > 0 || Paper != Paper.None;
}

// RGBA picture, four bytes a pixel, the top row first.
internal sealed class Plate
{
    internal readonly int Width, Height;
    internal readonly byte[] Rgba;
    internal Plate(int width, int height) { Width = width; Height = height; Rgba = new byte[width * height * 4]; }

    internal void Blend(int x, int y, uint color, float alpha)
    {
        if (x < 0 || y < 0 || x >= Width || y >= Height || alpha <= 0) return;
        int i = (y * Width + x) * 4;
        float over = Math.Min(1, alpha), under = Rgba[i + 3] / 255f * (1 - over), total = over + under;
        for (int c = 0; c < 3; c++) Rgba[i + c] = (byte)Math.Clamp(((color >> (16 - 8 * c) & 255) * over + Rgba[i + c] * under) / total + .5f, 0, 255);
        Rgba[i + 3] = (byte)Math.Clamp(total * 255 + .5f, 0, 255);
    }
    internal byte Alpha(int x, int y) => x < 0 || y < 0 || x >= Width || y >= Height ? (byte)0 : Rgba[(y * Width + x) * 4 + 3];
}

// How much of each pixel a shape covers, placed at X, Y.
internal sealed class Mask
{
    internal int X, Y;
    internal readonly int W, H;
    internal readonly byte[] A;
    internal Mask(int x, int y, int w, int h) { X = x; Y = y; W = w; H = h; A = new byte[w * h]; }
    internal byte At(int x, int y) => x < 0 || y < 0 || x >= W || y >= H ? (byte)0 : A[y * W + x];
    internal void Add(int x, int y, byte value) { if (x >= 0 && y >= 0 && x < W && y < H && value > A[y * W + x]) A[y * W + x] = value; }

    internal Mask Trim()
    {
        int left = W, top = H, right = -1, bottom = -1;
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
            if (A[y * W + x] > 16)
            {
                left = Math.Min(left, x); right = Math.Max(right, x);
                top = Math.Min(top, y); bottom = Math.Max(bottom, y);
            }
        if (right < 0) return new Mask(X, Y, 0, 0);
        var cut = new Mask(X + left, Y + top, right - left + 1, bottom - top + 1);
        for (int y = 0; y < cut.H; y++) Array.Copy(A, (y + top) * W + left, cut.A, y * cut.W, cut.W);
        return cut;
    }

    // A heavier brush: every pixel takes the strongest of its neighbours.
    internal Mask Grown(float by)
    {
        int reach = (int)MathF.Ceiling(by);
        if (by <= 0 || W == 0) return this;
        var grown = new Mask(X - reach, Y - reach, W + 2 * reach, H + 2 * reach);
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            byte a = A[y * W + x];
            if (a == 0) continue;
            for (int dy = -reach; dy <= reach; dy++) for (int dx = -reach; dx <= reach; dx++)
                grown.Add(x + reach + dx, y + reach + dy, (byte)(a * Math.Clamp(by + .5f - MathF.Sqrt(dx * dx + dy * dy), 0, 1)));
        }
        return grown;
    }

    // Narrows by averaging, for Turkish words that are longer than the English ones.
    internal Mask Narrow(float by)
    {
        if (by >= .999f || W == 0) return this;
        var narrow = new Mask((int)MathF.Round(X * by), Y, Math.Max(1, (int)MathF.Ceiling(W * by)), H);
        float step = 1 / by;
        for (int y = 0; y < H; y++) for (int x = 0; x < narrow.W; x++)
        {
            float from = x * step, to = Math.Min(W, from + step), sum = 0;
            for (int s = (int)from; s < to; s++) sum += A[y * W + s] * (Math.Min(s + 1, to) - Math.Max(s, from));
            narrow.A[y * narrow.W + x] = (byte)Math.Clamp(sum / step + .5f, 0, 255);
        }
        return narrow;
    }

    internal static Mask Union(IReadOnlyList<Mask> parts)
    {
        var real = parts.Where(p => p.W > 0).ToArray();
        if (real.Length == 0) return new Mask(0, 0, 0, 0);
        int left = real.Min(p => p.X), top = real.Min(p => p.Y);
        var all = new Mask(left, top, real.Max(p => p.X + p.W) - left, real.Max(p => p.Y + p.H) - top);
        foreach (var p in real)
            for (int y = 0; y < p.H; y++) for (int x = 0; x < p.W; x++) all.Add(x + p.X - left, y + p.Y - top, p.A[y * p.W + x]);
        return all;
    }
}

internal static class Lettering
{
    // A Turkish picture of width x height pixels. The original picture (RGBA, top row first) is needed
    // only when a part of it stays.
    internal static Plate Draw(Picture picture, int width, int height, byte[] original = null)
    {
        var plate = new Plate(width, height);
        float sx = width / (float)picture.W, sy = height / (float)picture.H;
        if (original != null && original.Length == plate.Rgba.Length) Keep(picture, plate, original, sx, sy);
        foreach (var shape in picture.Shapes) Draw(plate, shape, sx, sy);
        var placed = Place(picture, width, height);
        foreach (var (line, mask) in placed)
        {
            Ink(plate, mask, picture, line, sy);
            if (line.Under <= 0) continue;
            for (int y = (int)(line.Under * sy); y < (line.Under + line.Thick) * sy; y++)
                for (int x = mask.X; x < mask.X + mask.W; x++) plate.Blend(x, y, picture.Color, 1);
        }
        return plate;
    }

    // Where every line ends up. Lines of one size stay one size, so a list does not look uneven.
    internal static List<(Line line, Mask mask)> Place(Picture picture, int width, int height)
    {
        float sx = width / (float)picture.W, sy = height / (float)picture.H;
        var natural = picture.Lines.Select(line => Words(line, line.Cap * sy)).ToArray();
        var shrink = new float[picture.Lines.Length];
        for (int i = 0; i < shrink.Length; i++)
        {
            float room = Room(picture.Lines[i], width, sx);
            shrink[i] = natural[i].W <= room ? 1 : Math.Min(1, room / natural[i].W / .8f);
        }
        var result = new List<(Line, Mask)>();
        for (int i = 0; i < picture.Lines.Length; i++)
        {
            var line = picture.Lines[i];
            float size = 1;
            for (int j = 0; j < shrink.Length; j++)
                if (picture.Lines[j].Face == line.Face && picture.Lines[j].Cap == line.Cap) size = Math.Min(size, shrink[j]);
            var mask = size < 1 ? Words(line, line.Cap * sy * size) : natural[i];
            float baseline = line.Baseline * sy;
            // Dots and breves of capitals can reach over the top of a low picture.
            if (picture.Lines.Length == 1 && mask.H > 0)
            {
                if (mask.H > height - 2)
                {
                    mask = Words(line, line.Cap * sy * size * (height - 2) / mask.H);
                    baseline = 1 - mask.Y;
                }
                if (baseline + mask.Y < 1) baseline = 1 - mask.Y;
                if (baseline + mask.Y + mask.H > height - 1) baseline = height - 1 - mask.Y - mask.H;
            }
            float room = Room(line, width, sx);
            if (mask.W > room) mask = mask.Narrow(room / mask.W);
            float left = line.Left >= 0 ? line.Left * sx : (line.Centre > 0 ? line.Centre * sx : width / 2f) - mask.W / 2f;
            var put = new Mask((int)MathF.Round(Math.Max(0, left)), (int)MathF.Round(baseline) + mask.Y, mask.W, mask.H);
            Array.Copy(mask.A, put.A, mask.A.Length);
            if (line.Angle != 0) put = Turn(put, line.Angle);
            result.Add((line, put));
        }
        return result;
    }

    static float Room(Line line, int width, float sx)
    {
        float margin = Math.Max(2, width / 100f);
        if (line.Width > 0) return line.Width * sx;
        if (line.Left >= 0) return width - line.Left * sx - margin;
        float centre = line.Centre > 0 ? line.Centre * sx : width / 2f;
        return 2 * Math.Min(centre, width - centre) - 2 * margin;
    }

    static Mask Words(Line line, float cap) => (line.Face is Face.Scratch or Face.Paint or Face.Sticks
        ? Strokes.Words(line.Text, line.Face, cap) : Fonts.Words(line.Text, line.Face, cap, line.SmallCaps).Grown(line.Grow * cap)).Narrow(line.Squeeze);

    static Mask Turn(Mask mask, float degrees)
    {
        float a = degrees * MathF.PI / 180, cos = MathF.Cos(a), sin = MathF.Sin(a);
        int w = (int)MathF.Ceiling(MathF.Abs(mask.W * cos) + MathF.Abs(mask.H * sin)), h = (int)MathF.Ceiling(MathF.Abs(mask.W * sin) + MathF.Abs(mask.H * cos));
        var turned = new Mask(mask.X - (w - mask.W) / 2, mask.Y - (h - mask.H) / 2, w, h);
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
        {
            float dx = x - w / 2f, dy = y - h / 2f, u = dx * cos + dy * sin + mask.W / 2f, v = -dx * sin + dy * cos + mask.H / 2f;
            int iu = (int)MathF.Floor(u), iv = (int)MathF.Floor(v);
            float fu = u - iu, fv = v - iv;
            turned.A[y * w + x] = (byte)(mask.At(iu, iv) * (1 - fu) * (1 - fv) + mask.At(iu + 1, iv) * fu * (1 - fv)
                + mask.At(iu, iv + 1) * (1 - fu) * fv + mask.At(iu + 1, iv + 1) * fu * fv);
        }
        return turned;
    }

    // Value noise: the same picture every time, on every player's screen.
    static float Hash(int x, int y)
    {
        unchecked
        {
            uint h = (uint)(x * 374761393 + y * 668265263);
            h = (h ^ (h >> 13)) * 1274126177;
            return (h ^ (h >> 16)) % 1024 / 1023f;
        }
    }
    static float Noise(float x, float y)
    {
        int ix = (int)MathF.Floor(x), iy = (int)MathF.Floor(y);
        float fx = x - ix, fy = y - iy;
        float top = Hash(ix, iy) + (Hash(ix + 1, iy) - Hash(ix, iy)) * fx, bottom = Hash(ix, iy + 1) + (Hash(ix + 1, iy + 1) - Hash(ix, iy + 1)) * fx;
        return top + (bottom - top) * fy;
    }

    static uint Grey(float value) { uint v = (uint)Math.Clamp(value, 0, 255); return v << 16 | v << 8 | v; }
    static uint Mix(uint a, uint b, float t)
    {
        uint Part(int shift) => (uint)Math.Clamp((a >> shift & 255) + ((int)(b >> shift & 255) - (int)(a >> shift & 255)) * t, 0, 255);
        return Part(16) << 16 | Part(8) << 8 | Part(0);
    }

    static void Ink(Plate plate, Mask mask, Picture picture, Line line, float scale)
    {
        uint color = picture.Color;
        float cap = line.Cap * scale;
        int edge = Math.Max(1, (int)(cap / 45));
        if (picture.Finish == Finish.Shadow)
        {
            int off = Math.Max(2, (int)(cap / 12));
            var soft = Blur(mask, Math.Max(1, (int)(cap / 14)));
            for (int y = 0; y < soft.H; y++) for (int x = 0; x < soft.W; x++) plate.Blend(soft.X + x + off, soft.Y + y + off, 0, soft.A[y * soft.W + x] / 255f * .85f);
        }
        if (picture.Finish == Finish.Glossy)
        {
            int rim = Math.Max(2, (int)(cap / 22));
            for (int y = -rim; y < mask.H + rim; y++) for (int x = -rim; x < mask.W + rim; x++)
            {
                int near = 0;
                for (int dy = -rim; dy <= rim; dy++) for (int dx = -rim; dx <= rim; dx++)
                    if (dx * dx + dy * dy <= rim * rim) near = Math.Max(near, mask.At(x + dx, y + dy));
                plate.Blend(mask.X + x, mask.Y + y, 0x5A0000, near / 255f);
            }
        }
        for (int y = 0; y < mask.H; y++) for (int x = 0; x < mask.W; x++)
        {
            float a = mask.A[y * mask.W + x] / 255f;
            if (a <= 0) continue;
            int px = mask.X + x, py = mask.Y + y;
            uint tone = color;
            switch (picture.Finish)
            {
                case Finish.Bevel:
                    if (mask.At(x + edge, y + edge) < 128) tone = Mix(color, 0x9A9A9A, .65f);
                    break;
                case Finish.Stone:
                {
                    float grain = Hash(px / Math.Max(1, edge / 2), py / Math.Max(1, edge / 2)) * 56 - 28;
                    float rust = Noise(px / (cap / 7 + 2), py / (cap / 7 + 2)) * .75f + Hash(px, py) * .25f;
                    float value = (color & 255) + grain - (rust > .69f ? 70 : 0);
                    if (mask.At(x + edge, y + edge) < 128 || mask.At(x - edge, y - edge) < 128) value -= 18;
                    tone = Grey(value);
                    break;
                }
                case Finish.Worn:
                    tone = Grey((color & 255) - Noise(px / 1.5f, py / (cap / 6 + 2)) * 45);
                    a *= .82f + .18f * Math.Min(1, Noise(px / 2f, py / 9f) * 2);
                    break;
                case Finish.Paint:
                    tone = Mix(color, 0x1A0000, Noise(px / (cap / 9 + 2), py / (cap / 9 + 2)) * .6f);
                    if (a < .98f || Hash(px / 3, py / 3) > .93f) a *= .55f + .45f * Hash(px, py);
                    break;
                case Finish.Glossy:
                {
                    tone = Mix(0xF02828, 0x8E0000, y / (float)mask.H);
                    int shine = Math.Max(2, (int)(cap / 16));
                    if (mask.At(x - shine, y - shine) < 100 && mask.At(x - shine / 2, y - shine / 2) > 100) tone = Mix(tone, 0xFFD2D2, .75f);
                    break;
                }
            }
            plate.Blend(px, py, tone, a);
        }
    }

    static Mask Blur(Mask mask, int radius)
    {
        var soft = new Mask(mask.X - radius, mask.Y - radius, mask.W + 2 * radius, mask.H + 2 * radius);
        var across = new float[soft.W * soft.H];
        int span = 2 * radius + 1;
        for (int y = 0; y < soft.H; y++)
        {
            float sum = 0;
            for (int x = -radius; x < soft.W; x++)
            {
                sum += mask.At(x, y - radius) - mask.At(x - span, y - radius);
                if (x >= 0) across[y * soft.W + x] = sum / span;
            }
        }
        for (int x = 0; x < soft.W; x++)
        {
            float sum = 0;
            for (int y = -radius; y < soft.H; y++)
            {
                if (y + radius < soft.H) sum += across[(y + radius) * soft.W + x];
                if (y - radius - 1 >= 0) sum -= across[(y - radius - 1) * soft.W + x];
                if (y >= 0) soft.A[y * soft.W + x] = (byte)Math.Clamp(sum / span, 0, 255);
            }
        }
        return soft;
    }

    static void Draw(Plate plate, Shape shape, float sx, float sy)
    {
        float x = shape.X * sx, y = shape.Y * sy, w = shape.W * sx, h = shape.H * sy, thick = shape.Thick * sy;
        if (shape.Kind == Kind.Holly) { Holly(plate, x, y, w, shape.H); return; }
        int left = 0, top = 0, right = plate.Width, bottom = plate.Height;
        if (shape.Kind is Kind.Box)
        {
            left = (int)x; top = (int)y; right = (int)MathF.Ceiling(x + w); bottom = (int)MathF.Ceiling(y + h);
        }
        else if (shape.Kind is Kind.Disc or Kind.Ring)
        {
            left = (int)(x - w) - 1; top = (int)(y - w) - 1; right = (int)(x + w) + 2; bottom = (int)(y + w) + 2;
        }
        for (int py = top; py < bottom; py++) for (int px = left; px < right; px++)
        {
            float a = 1;
            if (shape.Kind == Kind.Box && thick > 0)
                a = px < x + thick || px >= x + w - thick || py < y + thick || py >= y + h - thick ? 1 : 0;
            else if (shape.Kind is Kind.Disc or Kind.Ring)
            {
                // X, Y is the centre and W the radius.
                float far = MathF.Sqrt((px + .5f - x) * (px + .5f - x) + (py + .5f - y) * (py + .5f - y));
                a = Math.Clamp(w + .5f - far, 0, 1);
                if (shape.Kind == Kind.Ring) a *= Math.Clamp(far - (w - thick) + .5f, 0, 1);
            }
            plate.Blend(px, py, shape.Color, a);
        }
    }

    // A sprig of holly: spiky leaves and three berries.
    static void Holly(Plate plate, float x, float y, float size, float turn)
    {
        foreach (var (offset, scale) in new[] { (-70f, 1f), (35f, .95f), (150f, .7f) })
            Leaf(plate, x, y, size * scale, (turn + offset) * MathF.PI / 180);
        foreach (var (dx, dy) in new[] { (-.1f, -.02f), (.12f, .06f), (0f, .16f) })
        {
            float cx = x + dx * size, cy = y + dy * size, r = size * .11f;
            for (int py = (int)(cy - r) - 1; py <= cy + r + 1; py++) for (int px = (int)(cx - r) - 1; px <= cx + r + 1; px++)
            {
                float far = MathF.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));
                float light = MathF.Sqrt((px - cx + r * .35f) * (px - cx + r * .35f) + (py - cy + r * .35f) * (py - cy + r * .35f));
                uint tone = Mix(0xFF5A5A, 0x8C0008, Math.Clamp(light / (r * 1.3f), 0, 1));
                plate.Blend(px, py, tone, Math.Clamp(r + .5f - far, 0, 1));
            }
        }
    }

    static void Leaf(Plate plate, float x, float y, float length, float angle)
    {
        float cos = MathF.Cos(angle), sin = MathF.Sin(angle);
        for (int py = (int)(y - length) - 1; py <= y + length + 1; py++) for (int px = (int)(x - length) - 1; px <= x + length + 1; px++)
        {
            float cover = 0;
            float along = 0, across = 0;
            for (int s = 0; s < 4; s++)
            {
                float dx = px + .25f + (s & 1) * .5f - x, dy = py + .25f + (s >> 1) * .5f - y;
                float u = (dx * cos + dy * sin) / length, v = (-dx * sin + dy * cos) / length;
                if (u <= 0 || u >= 1) continue;
                float wide = .23f * MathF.Sin(u * MathF.PI) * (.72f + .45f * MathF.Abs(MathF.Sin(u * MathF.PI * 3.5f)));
                if (MathF.Abs(v) < wide) { cover += .25f; along = u; across = v; }
            }
            if (cover <= 0) continue;
            uint tone = Mix(0x6FA83C, 0x1F4A17, Math.Clamp(MathF.Abs(across) * 3.5f + along * .35f, 0, 1));
            if (MathF.Abs(across) < .012f) tone = 0x9BC46A;
            plate.Blend(px, py, tone, cover);
        }
    }

    static void Keep(Picture picture, Plate plate, byte[] original, float sx, float sy)
    {
        var rgba = plate.Rgba;
        if (picture.Paper == Paper.Note)
        {
            // The writing is at the top of the note; the bare paper below it covers it, mirrored so no seam shows.
            Array.Copy(original, rgba, rgba.Length);
            int area = (int)(500 * sy), across = (int)(512 * sx), from = (int)(505 * sy), tall = (int)(405 * sy);
            for (int y = 0; y < area; y++)
            {
                int v = y / tall % 2 == 0 ? y % tall : tall - 1 - y % tall;
                for (int x = 0; x < plate.Width; x++)
                {
                    int u = x / across % 2 == 0 ? x % across : across - 1 - x % across;
                    Array.Copy(original, ((from + v) * plate.Width + u) * 4, rgba, (y * plate.Width + x) * 4, 4);
                }
            }
        }
        else if (picture.Paper == Paper.Sign)
        {
            Array.Copy(original, rgba, rgba.Length);
            Wipe(plate);
        }
        if (picture.Keep.W <= 0) return;
        var (kx, ky, kw, kh) = picture.Keep;
        for (int y = (int)(ky * sy); y < Math.Min(plate.Height, (ky + kh) * sy); y++)
            for (int x = (int)(kx * sx); x < Math.Min(plate.Width, (kx + kw) * sx); x++)
                Array.Copy(original, (y * plate.Width + x) * 4, rgba, (y * plate.Width + x) * 4, 4);
    }

    // Paints out red lettering on pale paper from the paper around it.
    static void Wipe(Plate plate)
    {
        int w = plate.Width, h = plate.Height;
        var rgba = plate.Rgba;
        var ink = new bool[w * h];
        for (int i = 0; i < ink.Length; i++) ink[i] = rgba[i * 4] - rgba[i * 4 + 1] > 18;
        int reach = Math.Max(1, w / 90);
        var wide = (bool[])ink.Clone();
        for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            if (ink[y * w + x])
                for (int dy = -reach; dy <= reach; dy++) for (int dx = -reach; dx <= reach; dx++)
                    if (x + dx >= 0 && x + dx < w && y + dy >= 0 && y + dy < h) wide[(y + dy) * w + x + dx] = true;
        for (bool any = true; any;)
        {
            any = false;
            var next = (bool[])wide.Clone();
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                if (!wide[y * w + x]) continue;
                int r = 0, g = 0, b = 0, n = 0;
                for (int dy = -1; dy <= 1; dy++) for (int dx = -1; dx <= 1; dx++)
                {
                    int u = x + dx, v = y + dy;
                    if (u < 0 || v < 0 || u >= w || v >= h || wide[v * w + u]) continue;
                    int i = (v * w + u) * 4;
                    r += rgba[i]; g += rgba[i + 1]; b += rgba[i + 2]; n++;
                }
                if (n == 0) continue;
                int at = (y * w + x) * 4;
                rgba[at] = (byte)(r / n); rgba[at + 1] = (byte)(g / n); rgba[at + 2] = (byte)(b / n);
                next[y * w + x] = false;
                any = true;
            }
            wide = next;
        }
    }
}

// Words in a Windows font, through GDI: Unity's own run-time fonts are stripped from this game.
internal static class Fonts
{
    [StructLayout(LayoutKind.Sequential)] struct Header { public int Size, Width, Height; public short Planes, Bits; public int Compression, Image, AcrossPerMetre, DownPerMetre, Used, Important; }
    [StructLayout(LayoutKind.Sequential)] struct Extent { public int X, Y; }
    [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern int DeleteDC(IntPtr dc);
    [DllImport("gdi32.dll")] static extern IntPtr CreateDIBSection(IntPtr dc, ref Header info, uint usage, out IntPtr bits, IntPtr section, uint offset);
    [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [DllImport("gdi32.dll")] static extern int DeleteObject(IntPtr item);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr CreateFontW(int height, int width, int escapement, int orientation, int weight, uint italic, uint underline, uint strike, uint charset, uint precision, uint clip, uint quality, uint pitch, string face);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern int GetTextFaceW(IntPtr dc, int count, [Out] char[] name);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern int TextOutW(IntPtr dc, int x, int y, string text, int length);
    [DllImport("gdi32.dll", CharSet = CharSet.Unicode)] static extern int GetTextExtentPoint32W(IntPtr dc, string text, int length, out Extent extent);
    [DllImport("gdi32.dll")] static extern uint SetTextColor(IntPtr dc, uint color);
    [DllImport("gdi32.dll")] static extern int SetBkMode(IntPtr dc, int mode);
    [DllImport("gdi32.dll")] static extern uint SetTextAlign(IntPtr dc, uint align);
    [DllImport("gdi32.dll")] static extern int GdiFlush();

    static readonly Dictionary<string, bool> installed = new();
    static readonly Dictionary<(string, int, bool), float> capHeights = new();

    static bool Installed(string face)
    {
        if (installed.TryGetValue(face, out bool known)) return known;
        var dc = CreateCompatibleDC(IntPtr.Zero);
        var font = CreateFontW(-32, 0, 0, 0, 400, 0, 0, 0, 1, 4, 0, 4, 0, face);
        var before = SelectObject(dc, font);
        var name = new char[64];
        int length = GetTextFaceW(dc, name.Length, name);
        SelectObject(dc, before); DeleteObject(font); DeleteDC(dc);
        return installed[face] = length > 0 && new string(name, 0, length).TrimEnd('\0').Equals(face, StringComparison.OrdinalIgnoreCase);
    }

    static (string name, int weight, bool italic) Pick(Face face, bool italic)
    {
        switch (face)
        {
            // The game's handwriting is Monotype Corsiva, which only comes with Office.
            case Face.Script: return Installed("Monotype Corsiva") ? ("Monotype Corsiva", 400, false) : ("Palatino Linotype", 400, true);
            case Face.Serif: return ("Georgia", 400, !italic);
            case Face.SerifBold: return ("Georgia", 700, !italic);
            case Face.Arial: return ("Arial", 400, italic);
            case Face.Palatino: return ("Palatino Linotype", 400, italic);
            case Face.Trebuchet: return ("Trebuchet MS", 400, !italic);
            case Face.Times: return ("Times New Roman", 400, italic);
            case Face.Hand: return (Installed("Segoe Print") ? "Segoe Print" : "Ink Free", 400, italic);
            case Face.Glossy: return (Installed("Segoe Script") ? "Segoe Script" : "Gabriola", 700, italic);
            default: return ("Segoe UI", 400, italic);
        }
    }

    // One run of text. X and Y of the result are from the pen position on the baseline.
    // Small sizes are drawn three times as large and averaged, or GDI's hinting makes them jagged.
    static Mask Run(string text, (string name, int weight, bool italic) font, int size, out int advance)
    {
        int fine = size < 120 ? 3 : size < 240 ? 2 : 1, large = size * fine;
        var dc = CreateCompatibleDC(IntPtr.Zero);
        var made = CreateFontW(-large, 0, 0, 0, font.weight, font.italic ? 1u : 0, 0, 0, 1, 4, 0, 4, 0, font.name);
        var beforeFont = SelectObject(dc, made);
        IntPtr bitmap = IntPtr.Zero, beforeBitmap = IntPtr.Zero;
        try
        {
            GetTextExtentPoint32W(dc, text, text.Length, out var extent);
            advance = (extent.X + fine / 2) / fine;
            int pad = (size / 2 + 2) * fine, baseline = (size * 3 / 2 + 2) * fine;
            int w = (extent.X / fine + 1) * fine + 2 * pad, h = (size * 5 / 2 + 4) * fine;
            var header = new Header { Size = Marshal.SizeOf<Header>(), Width = w, Height = -h, Planes = 1, Bits = 32 };
            bitmap = CreateDIBSection(dc, ref header, 0, out var bits, IntPtr.Zero, 0);
            if (bitmap == IntPtr.Zero) return new Mask(0, 0, 0, 0);
            beforeBitmap = SelectObject(dc, bitmap);
            SetTextColor(dc, 0xFFFFFF);
            SetBkMode(dc, 1);
            SetTextAlign(dc, 24);
            TextOutW(dc, pad, baseline, text, text.Length);
            GdiFlush();
            var pixels = new byte[w * h * 4];
            Marshal.Copy(bits, pixels, 0, pixels.Length);
            var mask = new Mask(-pad / fine, -baseline / fine, w / fine, h / fine);
            for (int y = 0; y < mask.H; y++) for (int x = 0; x < mask.W; x++)
            {
                int sum = 0;
                for (int v = 0; v < fine; v++) for (int u = 0; u < fine; u++) sum += pixels[((y * fine + v) * w + x * fine + u) * 4 + 1];
                mask.A[y * mask.W + x] = (byte)(sum / (fine * fine));
            }
            return mask.Trim();
        }
        finally
        {
            if (beforeBitmap != IntPtr.Zero) SelectObject(dc, beforeBitmap);
            if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
            SelectObject(dc, beforeFont); DeleteObject(made); DeleteDC(dc);
        }
    }

    static float CapShare((string name, int weight, bool italic) font)
    {
        if (capHeights.TryGetValue(font, out float share)) return share;
        var mask = Run("H", font, 200, out _);
        return capHeights[font] = mask.H > 0 ? mask.H / 200f : .7f;
    }

    internal static Mask Words(string text, Face face, float cap, bool smallCaps)
    {
        var parts = new List<Mask>();
        int pen = 0;
        bool italic = false;
        int size = Math.Max(6, (int)MathF.Round(cap / CapShare(Pick(face, false))));
        foreach (var piece in text.Split('~'))
        {
            if (piece.Length > 0)
                foreach (var (run, small) in smallCaps ? Cased(piece) : new[] { (piece, false) })
                {
                    var mask = Run(run, Pick(face, italic), small ? Math.Max(5, size * 4 / 5) : size, out int advance);
                    mask.X += pen;
                    parts.Add(mask);
                    pen += advance;
                }
            italic = !italic;
        }
        return Mask.Union(parts);
    }

    // Small capitals: letters written small in the text are drawn as lower capitals.
    static IEnumerable<(string, bool)> Cased(string text)
    {
        int start = 0;
        bool small = false;
        for (int i = 0; i < text.Length; i++)
        {
            if (!char.IsLetter(text[i]) || char.IsLower(text[i]) == small) continue;
            if (i > start) yield return (small ? Capitals(text[start..i]) : text[start..i], small);
            start = i;
            small = !small;
        }
        if (start < text.Length) yield return (small ? Capitals(text[start..]) : text[start..], small);
    }

    internal static string Capitals(string text) => new(text.Select(c => c == 'i' ? 'İ' : c == 'ı' ? 'I' : char.ToUpperInvariant(c)).ToArray());
}

// The hand-scratched, painted and twig letters of the day screens and the walls.
internal static class Strokes
{
    // Ten units is the height of a capital. Strokes are split by ';', ~ marks a curved one.
    static readonly Dictionary<char, (float wide, string lines)> Glyphs = new()
    {
        ['A'] = (6, "0,10 3,0 6,10;1.2,6.4 4.9,6.2"),
        ['B'] = (5.8f, ".6,0 .5,10;~.3,.1 3.6,0 5,1.3 4.8,3.3 3.4,4.6 .6,4.9;~.6,4.9 4,4.8 5.8,6.3 5.6,8.6 3.8,9.9 .3,10"),
        ['D'] = (6.5f, "1,0 .7,10;~.2,.3 3,0 5.6,1.6 6.5,4.4 6,7 4.2,9 2,10.1 0,10.2"),
        ['E'] = (5, "5,.1 .5,0 .3,10 5,9.8;.4,4.9 4.2,4.7"),
        ['G'] = (7, "~6.8,1.6 5.2,.2 3.2,.1 1.3,1.2 .2,3.6 .1,6.3 1.1,8.8 3,10 5,9.6 6.6,8 6.9,5.6;4.1,5.8 7.6,5.4"),
        ['H'] = (6, ".5,0 .3,10;5.7,0 5.5,10;.4,5 5.6,4.8"),
        ['I'] = (1.4f, ".8,0 .6,10"),
        ['M'] = (7.4f, "0,10 1,0 3.8,6.6 6.6,0 7.4,10"),
        ['N'] = (6, ".3,10 .6,0 5.6,10 5.9,0"),
        ['O'] = (6.6f, "~3.8,0 1.6,.8 .3,3.4 .1,6.4 1.2,8.9 3,10 5,9.2 6.3,7 6.6,4 5.6,1.2 3.8,0 3,.4"),
        ['S'] = (6, "~5.8,1.3 4.3,.1 2.3,.2 .8,1.3 .6,2.9 1.8,4.2 4.1,5.2 5.6,6.6 5.6,8.4 4.2,9.7 2.2,10 0,8.8"),
        ['T'] = (6, "0,.2 6,0;3.1,0 2.9,10"),
        ['U'] = (6.3f, "~.3,0 .1,6 .7,8.8 2.5,10 4.3,9.7 5.7,8 6.2,5 6.3,0"),
        ['1'] = (3.4f, "0,2.6 2.9,0 2.2,10"),
        ['2'] = (5.6f, "~.3,2.4 1.3,.6 3,0 4.7,.7 5.3,2.4 4.6,4.3 .2,9.8;.2,9.8 5.6,9.6"),
        ['3'] = (5.4f, "~.5,1 2.4,0 4.4,.4 5,2.1 4,4 2,4.8;~2,4.8 4.3,5.3 5.4,7.2 4.6,9.3 2.5,10 0,9"),
        ['4'] = (6, "4.4,10 4.6,0 0,7 6,6.8"),
        ['5'] = (5.6f, "5.4,0 1.3,.3 .7,4.8;~.7,4.8 2.8,3.9 4.8,4.6 5.6,6.4 5,8.8 3,10 .2,9.3"),
        ['6'] = (5.6f, "~4.8,0 2.7,1.3 1,3.8 .3,6.6 1,9 3,10 4.8,9.2 5.5,7.3 4.7,5.5 2.8,4.9 .7,6.3"),
        ['('] = (2.2f, "~2.2,-.6 .8,1.8 .1,5 .7,8.4 2,10.6"),
        [')'] = (2.2f, "~0,-.6 1.4,1.8 2.1,5 1.5,8.4 .2,10.6"),
        ['.'] = (1.2f, ".5,9.5 .7,9.9"),
    };

    internal static bool Has(char c) => c == ' ' || Glyphs.ContainsKey(Base(c).letter);

    static (char letter, string mark) Base(char c) => c switch
    {
        'Ü' => ('U', "1.8,-2.8 2.2,-1.4;4.2,-2.8 4.6,-1.4"),
        'Ö' => ('O', "2.2,-2.3 2.4,-1.5;4.6,-2.3 4.8,-1.5"),
        'İ' => ('I', ".8,-2.5 1,-1.6"),
        'Ğ' => ('G', "~2.2,-2.6 3.1,-1.6 4.4,-1.5 5.4,-2.7"),
        'Ş' => ('S', "~3.1,10.2 3.8,11.2 3,12.2 1.9,12.2"),
        _ => (c, "")
    };

    internal static Mask Words(string text, Face face, float cap)
    {
        float unit = cap / 10, slant = face == Face.Scratch ? .14f : 0;
        float thick = cap * (face == Face.Paint ? .12f : face == Face.Sticks ? .058f : .03f);
        float width = 0;
        foreach (char c in text) width += c == ' ' ? 4 : Glyphs[Base(c).letter].wide + 1.9f;
        int pad = (int)(cap * .2f + thick) + 2;
        var mask = new Mask(-pad, -(int)(cap * 1.35f) - pad, (int)(width * unit + cap * slant * 1.4f) + 2 * pad, (int)(cap * 1.7f) + 2 * pad);
        var rng = new Random(2347);
        float pen = 0;
        foreach (char c in text)
        {
            if (c == ' ') { pen += 4; continue; }
            var (letter, mark) = Base(c);
            var (wide, lines) = Glyphs[letter];
            foreach (var stroke in (mark.Length > 0 ? lines + ";" + mark : lines).Split(';'))
            {
                var points = Read(stroke);
                int passes = face == Face.Scratch ? 3 : 1;
                for (int pass = 0; pass < passes; pass++)
                {
                    float jitter = face != Face.Scratch ? .16f : pass == 0 ? .25f : .85f;
                    float ax = 0, ay = 0, bx = (float)(rng.NextDouble() - .5) * jitter, by = (float)(rng.NextDouble() - .5) * jitter;
                    float cx = (float)(rng.NextDouble() - .5) * jitter, cy = (float)(rng.NextDouble() - .5) * jitter;
                    // Painted and twig strokes run a little past their corners.
                    float over = face == Face.Scratch ? .03f : .07f;
                    for (int i = 0; i < points.Count; i++)
                    {
                        float t = points.Count == 1 ? 0 : i / (points.Count - 1f);
                        var (px, py) = points[i];
                        px += bx + (cx - bx) * t; py += by + (cy - by) * t;
                        float x = (pen + px) * unit + slant * (10 - py) * unit + pad, y = py * unit - cap - mask.Y;
                        if (i > 0)
                        {
                            float ex = (x - ax) * over, ey = (y - ay) * over;
                            bool first = i == 1, last = i == points.Count - 1;
                            // A scratch starts heavy and thins out as the chalk lifts.
                            float weight = face != Face.Scratch ? 1 : (pass == 0 ? 1.25f - .6f * i / points.Count : .3f + (float)rng.NextDouble() * .25f);
                            Segment(mask, ax - (first ? ex : 0), ay - (first ? ey : 0), x + (last ? ex : 0), y + (last ? ey : 0), Math.Max(.8f, thick * weight / 2));
                        }
                        ax = x; ay = y;
                    }
                }
            }
            pen += wide + 1.9f;
        }
        return mask.Trim();
    }

    static List<(float x, float y)> Read(string stroke)
    {
        bool curved = stroke[0] == '~';
        var points = stroke.TrimStart('~').Split(' ').Select(p => p.Split(','))
            .Select(p => (x: float.Parse(p[0], System.Globalization.CultureInfo.InvariantCulture), y: float.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture))).ToList();
        if (!curved || points.Count < 3) return points;
        var smooth = new List<(float, float)>();
        for (int i = 0; i + 1 < points.Count; i++)
        {
            var a = points[Math.Max(0, i - 1)]; var b = points[i]; var c = points[i + 1]; var d = points[Math.Min(points.Count - 1, i + 2)];
            for (int s = i == 0 ? 0 : 1; s <= 6; s++)
            {
                float t = s / 6f;
                float At(float p0, float p1, float p2, float p3) => .5f * (2 * p1 + (p2 - p0) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t * t + (3 * p1 - p0 - 3 * p2 + p3) * t * t * t);
                smooth.Add((At(a.x, b.x, c.x, d.x), At(a.y, b.y, c.y, d.y)));
            }
        }
        return smooth;
    }

    static void Segment(Mask mask, float ax, float ay, float bx, float by, float radius)
    {
        float dx = bx - ax, dy = by - ay, length = dx * dx + dy * dy;
        for (int y = (int)(Math.Min(ay, by) - radius) - 1; y <= Math.Max(ay, by) + radius + 1; y++)
            for (int x = (int)(Math.Min(ax, bx) - radius) - 1; x <= Math.Max(ax, bx) + radius + 1; x++)
            {
                float t = length <= 0 ? 0 : Math.Clamp(((x - ax) * dx + (y - ay) * dy) / length, 0, 1);
                float far = MathF.Sqrt((x - ax - dx * t) * (x - ax - dx * t) + (y - ay - dy * t) * (y - ay - dy * t));
                mask.Add(x, y, (byte)(Math.Clamp(radius + .5f - far, 0, 1) * 255));
            }
    }
}
