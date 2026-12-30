using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Runtime.InteropServices;

namespace Orphans;

internal enum Part { Skin, Hair, Style, Shirt, Sleeve, Trousers, Shoes, Hat, Face, Bag }

// What a player chose to wear, four bits for each part. Zero is how the model was made,
// except for the sleeves, where it gives every seat in the room its own color.
internal readonly record struct Look(ulong Code)
{
    public const int Parts = 10, Size = 5;

    static readonly uint[]
        skins = { 0xce9979, 0xf0cbb0, 0xe0b091, 0xb9825c, 0x96633f, 0x744b31, 0x52351f, 0xaeb5a6 },
        hairs = { 0x251b19, 0x4b2e1e, 0x7a4a2a, 0xb0854a, 0xdcc48e, 0x8e3d1e, 0x8a8a88, 0xe4e0d8, 0x7e1f2e, 0x2c5490, 0x3d7a4c, 0x84509a },
        shirts = { 0xd8b564, 0x2e2f33, 0x77777a, 0xd9d4c7, 0x8e2a26, 0xb8672e, 0x5a7342, 0x2f7370, 0x37598a, 0x64497e, 0xb9748a, 0x6a4a32 },
        // The first one stands for the automatic color.
        sleeves = { 0, 0x393f44, 0x222326, 0xd9d4c7, 0x8e2a26, 0xb8672e, 0xd8b564, 0x5a7342, 0x2f7370, 0x37598a, 0x64497e, 0xb9748a, 0x6a4a32 },
        trousers = { 0x686665, 0x2e2f33, 0xb9b2a2, 0x8e2a26, 0xb8672e, 0xa98d4f, 0x5a7342, 0x2f7370, 0x37598a, 0x64497e, 0xb9748a, 0x6a4a32 },
        shoes = { 0x84776a, 0x2e2f33, 0x55565a, 0xd9d4c7, 0x8e2a26, 0xb8672e, 0xd8b564, 0x5a7342, 0x2f7370, 0x37598a, 0x64497e, 0x5e4029 };
    static readonly byte[] seats = { 1, 4, 7, 10, 5, 8, 3, 11, 9, 6, 12, 2 };

    public static readonly int[] Choices = { skins.Length, hairs.Length, 3, shirts.Length, sleeves.Length, trousers.Length, shoes.Length, 4, 4, 3 };

    public int this[Part part] => (int)(Code >> (int)part * 4 & 15);
    public Look With(Part part, int value) => new(Code & ~(15ul << (int)part * 4) | (ulong)(value & 15) << (int)part * 4);
    public Look Step(Part part, int by)
    {
        int count = Choices[(int)part];
        return With(part, ((this[part] + by) % count + count) % count);
    }

    public static Look Random(Random random)
    {
        var look = default(Look);
        for (int part = 0; part < Parts; part++) look = look.With((Part)part, random.Next(Choices[part]));
        return look;
    }

    bool Known
    {
        get
        {
            for (int part = 0; part < Parts; part++) if (this[(Part)part] >= Choices[part]) return false;
            return Code >> Parts * 4 == 0;
        }
    }

    public void Write(Span<byte> target)
    {
        for (int i = 0; i < Size; i++) target[i] = (byte)(Code >> i * 8);
    }

    public static bool TryRead(ReadOnlySpan<byte> source, out Look look)
    {
        look = default;
        if (source.Length != Size) return false;
        ulong code = 0;
        for (int i = 0; i < Size; i++) code |= (ulong)source[i] << i * 8;
        var read = new Look(code);
        if (!read.Known) return false;
        look = read;
        return true;
    }

    // The form kept in the settings file.
    public string Text => Code.ToString("x10", CultureInfo.InvariantCulture);
    public static bool TryParse(string text, out Look look)
    {
        look = default;
        if (text?.Length != Parts || !ulong.TryParse(text, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong code)) return false;
        var read = new Look(code);
        if (!read.Known) return false;
        look = read;
        return true;
    }

    static uint[] Shades(Part part) => part switch
    {
        Part.Skin => skins, Part.Hair => hairs, Part.Shirt => shirts, Part.Sleeve => sleeves,
        Part.Trousers => trousers, Part.Shoes => shoes, _ => null
    };
    public static bool Colored(Part part) => Shades(part) != null;
    // Only the colors, with the automatic one filled in: equal results share one texture.
    public Look Colors(int seat)
    {
        var look = this;
        for (int part = 0; part < Parts; part++) if (!Colored((Part)part)) look = look.With((Part)part, 0);
        return this[Part.Sleeve] == 0 ? look.With(Part.Sleeve, seats[(uint)seat % (uint)seats.Length]) : look;
    }
    // The chosen color as 0xRRGGBB.
    public uint Shade(Part part, int seat) => part == Part.Sleeve && this[part] == 0
        ? sleeves[seats[(uint)seat % (uint)seats.Length]] : Shades(part)[this[part]];

    // Colors the squares of the painted atlas: 1024 by 1024 RGBA, four squares a side.
    // The weave, the shading and the wear stay, only the dye changes.
    public void Paint(ReadOnlySpan<byte> source, Span<byte> target, int seat, bool male)
    {
        source.CopyTo(target);
        uint skin = Shade(Part.Skin, seat), hair = Shade(Part.Hair, seat);
        Dye(source, target, 0, skins[0], skin);
        // Lips follow the skin half of the way.
        if (skin != skins[0]) Dye(source, target, 8, 0x9c564d, Between(0x9c564d, Times(0x9c564d, skins[0], skin), .6f));
        Dye(source, target, 1, hairs[0], hair);
        if (hair != hairs[0]) Dye(source, target, 15, 0x392527, Between(0x392527, Times(0x392527, hairs[0], hair), .92f));
        if (male && (skin != skins[0] || hair != hairs[0])) Fade(source, target, 12, skin, hair);
        uint shirt = Shade(Part.Shirt, seat);
        if (shirt != shirts[0]) { Print(source, target, 4, shirts[0], shirt); Dye(source, target, 13, 0xd3ad56, shirt); }
        Dye(source, target, 3, sleeves[1], Shade(Part.Sleeve, seat));
        Dye(source, target, 2, trousers[0], Shade(Part.Trousers, seat));
        Dye(source, target, 5, shoes[0], Shade(Part.Shoes, seat));
    }

    const int Side = 1024, Tile = 256;
    static int Channel(uint color, int k) => (int)(color >> (2 - k) * 8 & 255);
    static uint Pack(Func<int, float> channel)
    {
        uint color = 0;
        for (int k = 0; k < 3; k++) color = color << 8 | (uint)Math.Clamp((int)(channel(k) + .5f), 0, 255);
        return color;
    }
    static uint Times(uint color, uint from, uint to) => Pack(k => Channel(color, k) * (float)Channel(to, k) / Channel(from, k));
    static uint Between(uint a, uint b, float t) => Pack(k => Channel(a, k) + (Channel(b, k) - Channel(a, k)) * t);
    static int Row(int tile, int y) => ((tile / 4 * Tile + y) * Side + tile % 4 * Tile) * 4;

    static void Dye(ReadOnlySpan<byte> source, Span<byte> target, int tile, uint from, uint to)
    {
        if (from == to) return;
        Span<byte> table = stackalloc byte[768];
        for (int k = 0; k < 3; k++)
            for (int v = 0; v < 256; v++)
                table[k * 256 + v] = (byte)Math.Min(255, v * Channel(to, k) / (float)Channel(from, k) + .5f);
        for (int y = 0; y < Tile; y++)
            for (int i = Row(tile, y), end = i + Tile * 4; i < end; i += 4)
            {
                target[i] = table[source[i]];
                target[i + 1] = table[256 + source[i + 1]];
                target[i + 2] = table[512 + source[i + 2]];
            }
    }

    // The print is dark ink. On dark cloth it turns into light ink.
    static void Print(ReadOnlySpan<byte> source, Span<byte> target, int tile, uint from, uint to)
    {
        float Light(uint c) => Channel(c, 0) * .3f + Channel(c, 1) * .59f + Channel(c, 2) * .11f;
        if (Light(to) > 95) { Dye(source, target, tile, from, to); return; }
        float whole = 1 / Light(from);
        for (int y = 0; y < Tile; y++)
            for (int i = Row(tile, y), end = i + Tile * 4; i < end; i += 4)
            {
                float share = (source[i] * .3f + source[i + 1] * .59f + source[i + 2] * .11f) * whole;
                float ink = Math.Clamp((.72f - share) / .40f, 0, 1), cloth = share * (1 - ink) + ink;
                for (int k = 0; k < 3; k++)
                    target[i + k] = (byte)Math.Min(255, Channel(to, k) * cloth * (1 - ink) + (202 - 12 * k) * ink + .5f);
            }
    }

    // The clipped sides of the short hair run from bare skin into dense roots.
    static void Fade(ReadOnlySpan<byte> source, Span<byte> target, int tile, uint skin, uint hair)
    {
        for (int y = 0; y < Tile; y++)
            for (int i = Row(tile, y), end = i + Tile * 4; i < end; i += 4)
            {
                float roots = Math.Clamp((206 - source[i]) / 170f, 0, 1);
                for (int k = 0; k < 3; k++)
                    target[i + k] = (byte)Math.Min(255, Channel(skin, k) * (1 - roots) + Channel(hair, k) * roots + .5f);
            }
    }
}

// A changed look or model has to be built, so a player who changes it all the time must wait.
internal sealed class Fitting
{
    public const float Pause = 1.5f;
    readonly (Look look, bool male)[] worn = new (Look, bool)[Frame.MaxPlayers];
    readonly float[] next = new float[Frame.MaxPlayers];

    // What the player is seen in now. The newest look follows after the pause.
    public (Look look, bool male) Wear(int player, Look look, bool male, float now)
    {
        var wanted = (look, male);
        if (wanted == worn[player] || now < next[player]) return worn[player];
        next[player] = now + Pause;
        return worn[player] = wanted;
    }
}

// Hair styles, hats, face wear and bags, made by tools/wardrobe.py for each model.
internal sealed class Wardrobe
{
    public const int Style = 0, Hat = 8, Face = 16, Bag = 24;
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public readonly record struct Point(Vector3 Place, Vector3 Normal, Vector2 Uv);
    public sealed record Piece(int Number, int Joint, Point[] Points, ushort[] Faces);
    // Triangles of the first surface that are loose locks, as first and one past the last.
    public (int from, int to)[] Hair { get; private init; }
    public Piece[] Pieces { get; private init; }

    public static Wardrobe Load(bool male)
    {
        using var input = new BinaryReader(typeof(Wardrobe).Assembly.GetManifestResourceStream("Orphans.Wardrobe"));
        if (input.ReadUInt32() != 0x3130574f) throw new InvalidDataException("Wardrobe");
        for (int model = 0; ; model++)
        {
            var hair = new (int, int)[input.ReadUInt16()];
            var pieces = new Piece[input.ReadByte()];
            for (int i = 0; i < hair.Length; i++) hair[i] = (input.ReadInt32(), input.ReadInt32());
            for (int i = 0; i < pieces.Length; i++)
            {
                int number = input.ReadByte(), joint = input.ReadByte();
                var points = new Point[input.ReadUInt16()];
                var faces = new ushort[input.ReadUInt16() * 3];
                Fill(input, MemoryMarshal.AsBytes(points.AsSpan()));
                Fill(input, MemoryMarshal.AsBytes(faces.AsSpan()));
                pieces[i] = new Piece(number, joint, points, faces);
            }
            if (model == (male ? 1 : 0)) return new Wardrobe { Hair = hair, Pieces = pieces };
        }
    }

    static void Fill(BinaryReader input, Span<byte> target)
    {
        while (!target.IsEmpty)
        {
            int read = input.Read(target);
            if (read == 0) throw new EndOfStreamException();
            target = target[read..];
        }
    }

    // The pieces a look needs, and whether the loose locks of the model stay.
    public static IEnumerable<int> Wanted(Look look, bool male)
    {
        int hat = look[Part.Hat], style = look[Part.Style];
        if (style > 0 && !Covers(hat, male) && (!male || style != 1)) yield return Style + style;
        if (hat > 0) yield return Hat + hat;
        // Nobody sees a face inside a paper bag.
        if (look[Part.Face] > 0 && hat != 3) yield return Face + look[Part.Face];
        if (look[Part.Bag] > 0) yield return Bag + look[Part.Bag];
    }
    public static bool OwnHair(Look look, bool male) => look[Part.Style] == 0 && !Covers(look[Part.Hat], male);
    public static bool Covers(int hat, bool male) => hat == 3 || male && hat > 0;
}
