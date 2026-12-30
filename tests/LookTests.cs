using System;
using System.IO;
using System.Linq;
using System.Numerics;
using Orphans;

static class LookTests
{
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
    }

    const int Side = 1024, Tile = 256;

    static byte[] Atlas(string model)
    {
        using var stream = typeof(LookTests).Assembly.GetManifestResourceStream("Orphans." + model);
        var all = new byte[stream.Length];
        stream.ReadExactly(all);
        return all[^(Side * Side * 4)..];
    }

    // The average color of one square of the atlas, optionally only some of its rows.
    static Vector3 Mean(byte[] atlas, int tile, float from = 0, float to = 1)
    {
        Vector3 sum = default;
        int count = 0;
        for (int y = (int)(from * Tile); y < (int)(to * Tile); y++)
            for (int x = 0; x < Tile; x++, count++)
            {
                int at = ((tile / 4 * Tile + y) * Side + tile % 4 * Tile + x) * 4;
                sum += new Vector3(atlas[at], atlas[at + 1], atlas[at + 2]);
            }
        return sum / count;
    }

    static bool Same(byte[] a, byte[] b, int tile)
    {
        for (int y = 0; y < Tile; y++)
        {
            int at = ((tile / 4 * Tile + y) * Side + tile % 4 * Tile) * 4;
            if (!a.AsSpan(at, Tile * 4).SequenceEqual(b.AsSpan(at, Tile * 4))) return false;
        }
        return true;
    }

    // A guest could send another look or model with every packet, and each one costs time.
    static void Flood()
    {
        var fitting = new Fitting();
        var red = default(Look).With(Part.Shirt, 2);
        Check(fitting.Wear(3, red, true, 10) == (red, true), "first look waits");
        int changes = 0;
        var last = (red, true);
        for (int i = 0; i < 100; i++)
        {
            var worn = fitting.Wear(3, default(Look).With(Part.Trousers, i % Look.Choices[(int)Part.Trousers]), i % 2 == 0, 10 + i * .01f);
            if (worn != last) changes++;
            last = worn;
        }
        Check(changes == 0, "look flood " + changes);
        Check(fitting.Wear(3, red, false, 10.5f) == (red, true), "model flood");
        var wanted = default(Look).With(Part.Hat, 3);
        Check(fitting.Wear(4, wanted, false, 10.5f) == (wanted, false), "one player slows another");
        Check(fitting.Wear(3, wanted, false, 10 + Fitting.Pause) == (wanted, false), "last look lost");
        Console.WriteLine("PASS a flood of new looks and models is slowed down");
    }

    static void Packing()
    {
        var bytes = new byte[Look.Size];
        for (int part = 0; part < Look.Parts; part++)
            for (int value = 0; value < Look.Choices[part]; value++)
            {
                var look = default(Look).With((Part)part, value);
                look.Write(bytes);
                Check(look[(Part)part] == value && Look.TryRead(bytes, out var copy) && copy == look &&
                    Look.TryParse(look.Text, out copy) && copy == look, "look " + (Part)part + " " + value);
                Check(Enumerable.Range(0, Look.Parts).All(p => p == part || look[(Part)p] == 0), "one part moved another");
            }
        var full = default(Look);
        for (int part = 0; part < Look.Parts; part++) full = full.With((Part)part, Look.Choices[part] - 1);
        full.Write(bytes);
        Check(Look.TryRead(bytes, out var again) && again == full, "every part at its last choice");
        Console.WriteLine("PASS a look keeps every choice in five bytes");

        for (int part = 0; part < Look.Parts; part++)
            for (int value = Look.Choices[part]; value < 16; value++)
            {
                Array.Clear(bytes);
                bytes[part / 2] = (byte)(value << part % 2 * 4);
                Check(!Look.TryRead(bytes, out _), "unknown choice accepted " + (Part)part + " " + value);
            }
        foreach (string text in new[] { null, "", "0", "00000000000", "zzzzzzzzzz", "ffffffffff", "-000000001" })
            Check(!Look.TryParse(text, out var bad) && bad == default, "bad text accepted " + text);
        Check(!Look.TryRead(new byte[Look.Size - 1], out _) && !Look.TryRead(new byte[Look.Size + 1], out _), "wrong length");
        Console.WriteLine("PASS unknown choices and broken settings are refused");

        var stepped = default(Look).Step(Part.Hat, -1);
        Check(stepped[Part.Hat] == Look.Choices[(int)Part.Hat] - 1 && stepped.Step(Part.Hat, 1) == default, "stepping wraps");
        var random = new Random(5);
        var seen = Enumerable.Range(0, 300).Select(_ => Look.Random(random)).ToArray();
        foreach (var look in seen) { look.Write(bytes); Check(Look.TryRead(bytes, out _), "random look"); }
        for (int part = 0; part < Look.Parts; part++)
            Check(seen.Select(l => l[(Part)part]).Distinct().Count() == Look.Choices[part], "random never picks some " + (Part)part);
        Check(Enumerable.Range(0, Frame.MaxPlayers).Select(s => default(Look).Shade(Part.Sleeve, s)).Distinct().Count() == Frame.MaxPlayers,
            "automatic sleeves tell every player apart");
        Console.WriteLine("PASS stepping, surprise looks and automatic colors");
    }

    static void Painting()
    {
        foreach (bool male in new[] { false, true })
        {
            var source = Atlas(male ? "TravellerMale" : "Traveller");
            var result = new byte[source.Length];
            default(Look).Paint(source, result, 0, male);
            Check(source.AsSpan().SequenceEqual(result), "the first player looks as painted");

            // Which squares each part may change.
            var tiles = new (Part part, int[] tiles)[] {
                (Part.Skin, male ? new[] { 0, 8, 12 } : new[] { 0, 8 }), (Part.Hair, male ? new[] { 1, 12, 15 } : new[] { 1, 15 }),
                (Part.Shirt, new[] { 4, 13 }), (Part.Sleeve, new[] { 3 }), (Part.Trousers, new[] { 2 }), (Part.Shoes, new[] { 5 }) };
            foreach (var (part, touched) in tiles)
                for (int value = 1; value < Look.Choices[(int)part]; value++)
                {
                    var look = default(Look).With(part, value);
                    look.Paint(source, result, 0, male);
                    if (part == Part.Sleeve && look.Shade(part, 0) == default(Look).Shade(part, 0)) continue;
                    for (int tile = 0; tile < 16; tile++)
                        Check(Same(source, result, tile) != touched.Contains(tile), $"{part} {value} square {tile} {male}");
                    uint want = look.Shade(part, 0);
                    var target = new Vector3(want >> 16 & 255, want >> 8 & 255, want & 255);
                    // The back of the shirt carries no print, so its average is the color itself.
                    var mean = Mean(result, touched[^1] == 12 ? touched[0] : touched[part == Part.Shirt ? 1 : 0], .2f, .8f);
                    float allowed = part is Part.Hair ? .30f : .20f;
                    Check((mean - target).Length() <= 14 + target.Length() * allowed, $"{part} {value} looks {mean} instead of {target}");
                }
        }
        Console.WriteLine("PASS each part paints its own squares in the chosen color");

        var female = Atlas("Traveller");
        var painted = new byte[female.Length];
        for (int value = 0; value < Look.Choices[(int)Part.Shirt]; value++)
        {
            default(Look).With(Part.Shirt, value).Paint(female, painted, 0, false);
            // Pixels that were cloth and pixels that were ink in the original print.
            float cloth = 0, ink = 0;
            int clothes = 0, inks = 0;
            for (int y = 40; y < 216; y++)
                for (int x = 40; x < 216; x++)
                {
                    int at = ((Tile + y) * Side + x) * 4;
                    float before = female[at] + female[at + 1] + female[at + 2], now = painted[at] + painted[at + 1] + painted[at + 2];
                    if (before < 200) { ink += now; inks++; } else if (before > 400) { cloth += now; clothes++; }
                }
            Check(inks > 500 && clothes > 5000 && Math.Abs(cloth / clothes - ink / inks) > 130, "the print fades on shirt " + value);
        }
        Console.WriteLine("PASS the print stays readable on every shirt");

        var beard = Atlas("TravellerMale");
        var blond = new byte[beard.Length];
        var chosen = default(Look).With(Part.Hair, 4).With(Part.Skin, 5);
        chosen.Paint(beard, blond, 0, true);
        static Vector3 Rgb(uint c) => new(c >> 16 & 255, c >> 8 & 255, c & 255);
        Check((Mean(blond, 12, 0, .08f) - Rgb(chosen.Shade(Part.Skin, 0))).Length() < 45 &&
            (Mean(blond, 12, .8f, 1) - Rgb(chosen.Shade(Part.Hair, 0))).Length() < 60, "short hair does not follow skin and hair");
        Console.WriteLine("PASS short hair fades from the skin into the hair color");
    }

    static void Pieces()
    {
        for (int kind = 0; kind < 2; kind++)
        {
            bool male = kind == 1;
            using var stream = typeof(LookTests).Assembly.GetManifestResourceStream(male ? "Orphans.TravellerMale" : "Orphans.Traveller");
            using var model = new BinaryReader(stream);
            stream.Position = 4;
            stream.Position = 5 + 12 * stream.ReadByte();
            int vertices = model.ReadInt32(), indices = model.ReadInt32();
            var tiles = new int[vertices];
            for (int i = 0; i < vertices; i++)
            {
                stream.Position += 24;
                tiles[i] = (int)(model.ReadSingle() * 4) + 4 * (int)(model.ReadSingle() * 4);
                stream.Position += 20;
            }
            var faces = new int[indices];
            for (int i = 0; i < indices; i++) faces[i] = model.ReadUInt16();

            var wardrobe = Wardrobe.Load(male);
            Check(wardrobe.Hair.Length > 0, "loose hair");
            foreach (var (from, to) in wardrobe.Hair)
            {
                Check(from >= 0 && from < to && to * 3 <= indices, "hair range");
                for (int i = from * 3; i < to * 3; i++) Check(tiles[faces[i]] is 1 or 15, "more than hair would disappear");
            }
            var wanted = new System.Collections.Generic.List<int>();
            for (int i = 1; i < Look.Choices[(int)Part.Style]; i++) if (!male || i != 1) wanted.Add(Wardrobe.Style + i);
            for (int i = 1; i < Look.Choices[(int)Part.Hat]; i++) wanted.Add(Wardrobe.Hat + i);
            for (int i = 1; i < Look.Choices[(int)Part.Face]; i++) wanted.Add(Wardrobe.Face + i);
            for (int i = 1; i < Look.Choices[(int)Part.Bag]; i++) wanted.Add(Wardrobe.Bag + i);
            Check(wardrobe.Pieces.Select(p => p.Number).OrderBy(n => n).SequenceEqual(wanted.OrderBy(n => n)), "every choice has its piece");
            foreach (var piece in wardrobe.Pieces)
            {
                string name = piece.Number + (male ? " male" : " female");
                Check(piece.Joint == (piece.Number > Wardrobe.Bag ? 0 : 1), "joint " + name);
                Check(piece.Points.Length > 50 && piece.Faces.Length % 3 == 0 && piece.Faces.All(i => i < piece.Points.Length), "faces " + name);
                int along = 0;
                for (int i = 0; i < piece.Points.Length; i++)
                {
                    var (p, n, uv) = piece.Points[i];
                    Check(MathF.Abs(p.X) < .45f && p.Y > 1.3f && p.Y < 3.4f && MathF.Abs(p.Z) < .75f, "place " + name + " " + p);
                    Check(MathF.Abs(n.Length() - 1) < .01f, "normal " + name);
                    float u = uv.X * 4 % 1, v = uv.Y * 4 % 1;
                    Check(uv.X is > 0 and < 1 && uv.Y is > 0 and < 1 && u is > .015f and < .985f && v is > .015f and < .985f, "bleeding color " + name);
                }
                for (int i = 0; i < piece.Faces.Length; i += 3)
                {
                    var (a, an, _) = piece.Points[piece.Faces[i]];
                    var (b, bn, _) = piece.Points[piece.Faces[i + 1]];
                    var (c, cn, _) = piece.Points[piece.Faces[i + 2]];
                    if (Vector3.Dot(Vector3.Cross(b - a, c - a), an + bn + cn) >= 0) along++;
                }
                Check(along >= piece.Faces.Length / 3 * .97f, "inside out " + name);
            }
        }
        Console.WriteLine("PASS every hair style, hat, face piece and bag fits both models");
    }

    public static void Run()
    {
        Packing();
        Flood();
        Painting();
        Pieces();
    }
}
