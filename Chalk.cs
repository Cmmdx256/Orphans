using System;
using System.Collections.Generic;
using UnityEngine;
namespace Orphans;

// Original monoline lettering for the menu. No sprites or fonts are extracted from the game.
internal static class Chalk
{
    static readonly Dictionary<char, string> Lines = new()
    {
        ['⁙'] = "1019 3039 5059 7079 0881",
        ['A'] = "094089 2575",
        ['B'] = "0900507183740404 046485876909",
        ['C'] = "8150200207195979",
        ['D'] = "09005082875909",
        ['E'] = "80000989 0464",
        ['F'] = "0080 0009 0464",
        ['G'] = "8270200217295979878545",
        ['H'] = "0009 8089 0474",
        ['I'] = "1030 2029 0939",
        ['J'] = "8078491906",
        ['K'] = "0009 8005 3489",
        ['L'] = "000979",
        ['M'] = "0910478089",
        ['N'] = "09008980",
        ['O'] = "205082875919070220",
        ['P'] = "0900507183740505",
        ['Q'] = "205082875919070220 5589",
        ['R'] = "09005071837405 4489",
        ['S'] = "816020021344658789592907",
        ['T'] = "0080 4049",
        ['U'] = "000719597980",
        ['V'] = "004980",
        ['W'] = "0029456980",
        ['X'] = "0089 8009",
        ['Y'] = "004580 4549",
        ['Z'] = "00800989",
        ['0'] = "205082875919070220 1772",
        ['1'] = "124049 1979",
        ['2'] = "0220607283550989",
        ['3'] = "0180446587691907",
        ['4'] = "600686 6069",
        ['5'] = "80000424648587691907",
        ['6'] = "7160200207296977543405",
        ['7'] = "008039 2474",
        ['8'] = "20608264340220 34648769190734",
        ['9'] = "8555250260806729",
        ['.'] = "1829", [','] = "2719", ['-'] = "0565", ['_'] = "0989",
        ['!'] = "1016 1819", ['?'] = "02206072845546 4849",
        [':'] = "1213 1718", ['/'] = "8009", ['|'] = "1019", ['+'] = "0484 4148",
        ['['] = "40000949", [']'] = "00404909",
        ['>'] = "108419", ['<'] = "700479", ['('] = "30121739", [')'] = "10323719",
        ['·'] = "1415", ['\''] = "2012", ['*'] = "4049 0277 7207", ['%'] = "8009 1021130110 7687796776"
    };

    const int Height = 84;
    const int TextureLimit = 96;
    static readonly Dictionary<(char letter, bool capital), Color32[]> glyphs = new();
    static readonly Dictionary<(string text, bool title, bool turkish), Texture2D> words = new();
    static readonly Queue<(string text, bool title, bool turkish)> order = new();

    static int Advance(char c) => c switch {
        ' ' => 25, 'I' or 'İ' or '(' or ')' => 29, '.' or ',' or '!' or ':' or '·' or '\'' or '|' => 21,
        _ => 54
    };

    // Draw each glyph once. Keep small HUD lettering denser than the larger menu strokes.
    static Color32[] Glyph(char letter, bool capital)
    {
        if (glyphs.TryGetValue((letter, capital), out var glyph)) return glyph;
        int width = Advance(letter);
        var pixels = new Color32[width * Height];
        Array.Fill(pixels, new Color32(255, 255, 255, 0));
        var rng = new System.Random(3247 + letter);
        int baseline = 71 - rng.Next(0, 2);
        int rise = capital ? 7 : 5;
        void Stroke(int x1, int y1, int x2, int y2)
        {
            int steps = Math.Max(1, Math.Max(Math.Abs(x2 - x1), Math.Abs(y2 - y1)));
            for (int j = 0; j <= steps; j++)
            {
                int cx = x1 + (x2 - x1) * j / steps, cy = y1 + (y2 - y1) * j / steps;
                for (int dx = -4; dx <= 4; dx++) for (int dy = -4; dy <= 4; dy++)
                {
                    int a = cx + dx, b = cy + dy;
                    if (a < 0 || b < 0 || a >= width || b >= Height || dx * dx + dy * dy > rng.Next(6, 19)) continue;
                    pixels[(Height - 1 - b) * width + a].a = (byte)rng.Next(128, 256);
                }
            }
        }
        char basic = letter switch {
            'Ç' => 'C', 'Ğ' => 'G', 'İ' => 'I', 'Ö' => 'O', 'Ş' => 'S', 'Ü' => 'U', _ => letter
        };
        if (basic != ' ') foreach (var segment in Lines[basic].Split(' '))
        {
            int px = 0, py = 0;
            for (int k = 0; k < segment.Length; k += 2)
            {
                int x = 6 + (segment[k] - '0') * 5 + rng.Next(-1, 2);
                int y = baseline - (9 - (segment[k + 1] - '0')) * rise + rng.Next(-1, 2);
                if (k > 0) Stroke(px, py, x, y);
                px = x; py = y;
            }
        }
        int top = baseline - rise * 9;
        if (letter is 'Ç' or 'Ş') { Stroke(26, 72, 29, 76); Stroke(29, 76, 22, 80); }
        if (letter == 'Ğ') { Stroke(17, top - 8, 26, top - 5); Stroke(26, top - 5, 35, top - 8); }
        if (letter is 'Ö' or 'Ü') { Stroke(16, top - 6, 17, top - 6); Stroke(35, top - 6, 36, top - 6); }
        if (letter == 'İ') Stroke(16, top - 6, 17, top - 6);
        for (int i = 0; i < pixels.Length; i++) if (pixels[i].a > 0 && rng.Next(9) == 0) pixels[i].a = 0;
        return glyphs[(letter, capital)] = pixels;
    }

    static char Upper(char c, bool turkish)
    {
        if (c == 'ı') return 'I';
        if (c == 'i' && turkish) return 'İ';
        c = char.ToUpperInvariant(c);
        if (c is ' ' or 'Ç' or 'Ğ' or 'İ' or 'Ö' or 'Ş' or 'Ü' || Lines.ContainsKey(c)) return c;
        return '?';
    }

    public static Texture2D Word(string word, bool title, bool turkish)
    {
        var key = (word, title, turkish);
        if (words.TryGetValue(key, out var existing) && existing) return existing;
        word = InterfaceText.Elide(word, 72);
        int length = word.Length;
        int width = 0;
        Span<char> letters = stackalloc char[length];
        for (int i = 0; i < length; i++) width += Advance(letters[i] = Upper(word[i], turkish));
        var data = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color32>(width * Height);
        var pixels = data.AsSpan();
        int left = 0;
        for (int i = 0; i < length; i++)
        {
            var glyph = Glyph(letters[i], !title || i == 0 || letters[i-1] == ' ');
            int stride = glyph.Length / Height;
            for (int row = 0; row < Height; row++)
                glyph.AsSpan(row * stride, stride).CopyTo(pixels.Slice(row * width + left, stride));
            left += stride;
        }
        var texture = new Texture2D(width, Height, TextureFormat.RGBA32, true);
        texture.hideFlags = HideFlags.HideAndDontSave;
        texture.SetPixels32(data);
        texture.Apply(true, true);
        if (!words.ContainsKey(key)) order.Enqueue(key);
        words[key] = texture;
        while (order.Count > TextureLimit) if (words.Remove(order.Dequeue(), out var old)) UnityEngine.Object.Destroy(old);
        return texture;
    }

    static Texture2D blank, across, down;
    static Texture2D Sheet(int width, int height, Func<int, int, byte> alpha)
    {
        var data = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color32>(width * height);
        var pixels = data.AsSpan();
        for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            pixels[y * width + x] = new Color32(255, 255, 255, alpha(x, y));
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave };
        texture.SetPixels32(data);
        texture.Apply(false, true);
        return texture;
    }

    public static Texture2D Blank => blank ? blank : blank = Sheet(2, 2, (_, _) => 255);

    // A soft round light.
    static Texture2D glow;
    public static Texture2D Glow => glow ? glow : glow = Sheet(64, 64, (x, y) =>
    {
        float far = Math.Min(1, MathF.Sqrt((x - 31.5f) * (x - 31.5f) + (y - 31.5f) * (y - 31.5f)) / 31.5f);
        return (byte)(255 * (1 - far) * (1 - far) * (1 + 2 * far));
    });

    // One edge of a button, drawn with the same dusty chalk as the letters.
    public static Texture2D Line(bool upright)
    {
        if (upright ? down : across) return upright ? down : across;
        const int length = 256, thick = 8;
        var rng = new System.Random(upright ? 91 : 37);
        var edge = new int[length];
        for (int i = 0, drift = 0; i < length; i++)
        {
            if (i % 9 == 0) drift = rng.Next(0, 3);
            edge[i] = drift;
        }
        byte Dust(int along, int side)
        {
            int inside = Math.Min(side - edge[along], thick - 1 - edge[(along * 7 + 40) % length] - side);
            return inside < 0 || rng.Next(11) == 0 ? (byte)0 : (byte)(inside == 0 ? rng.Next(40, 150) : rng.Next(150, 256));
        }
        return upright ? down = Sheet(thick, length, (x, y) => Dust(y, x)) : across = Sheet(length, thick, (x, y) => Dust(x, y));
    }

    internal static void Clear()
    {
        foreach (var sheet in new[] { blank, across, down, glow }) if (sheet) UnityEngine.Object.Destroy(sheet);
        foreach (var texture in words.Values) if (texture) UnityEngine.Object.Destroy(texture);
        words.Clear();
        order.Clear();
        glyphs.Clear();
    }
}
