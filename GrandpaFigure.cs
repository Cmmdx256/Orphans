using System;
using System.IO;
using System.IO.Compression;
using System.Numerics;
using System.Runtime.InteropServices;
using System.Text;

namespace Orphans;

// What he carries. The bar and the bare hands are for the time without his rifle.
internal enum GrandpaHand : byte { Rifle, Bar, Empty }
internal enum GrandpaLook : byte { Normal, Halloween, Christmas, Nightmare }

// One figure read from the files inside the plugin. No engine types, so that the tests can read it too.
internal sealed class GrandpaFigure
{
    // His files are kept in the plugin under these names. A build without them does not offer him.
    const string Kept = "Orphans.Grandpa.";
    public static string File(GrandpaLook look) => look + ".bin";
    public static Stream Open(string name) => typeof(GrandpaFigure).Assembly.GetManifestResourceStream(Kept + name);
    const int Largest = 24_000_000;
    // Kinds of stiff parts: his rifle, the bar, the eyes, and what a theme adds.
    public const int Rifle = 1, Bar = 2, Eyes = 3, Extra = 4;

    public sealed class Part
    {
        public int Kind, Picture, Joint;
        public Vector3[] Points, Normals;
        public Vector2[] Uvs;
        public int[] Faces;
    }
    public sealed class Clip
    {
        public string Name;
        public float Length;
        public int Frames;
        public short[] Turns;
        public Vector3[] Hips;
    }

    public string[] Names;
    public int[] Parents;
    public Vector3[] Places, Offsets;
    public Quaternion[] Turns;
    // Where the last joint of each finger ends. Worked out while reading, as the shape itself
    // is let go once the game has its mesh.
    public readonly System.Collections.Generic.Dictionary<int, Vector3> Tips = new();
    static readonly string[] fingers = { "thumb", "pek", "mid", "ring", "lill" };
    Vector3 End(int joint)
    {
        float far = 0;
        var from = Places[joint];
        for (int i = 0; i < Points.Length; i++) if (Bones[i * 4] == joint) far = Math.Max(far, Vector3.Distance(Points[i], from));
        Vector3 sum = default;
        int n = 0;
        for (int i = 0; i < Points.Length; i++)
            if (Bones[i * 4] == joint && Vector3.Distance(Points[i], from) > far * .82f) { sum += Points[i]; n++; }
        return n > 0 ? sum / n : from - Vector3.UnitY * .13f;
    }

    public Vector3[] Points, Normals;
    public Vector2[] Uvs;
    public byte[] Bones;
    public float[] Weights;
    public int[] Faces;
    public Part[] Parts;
    public Vector3 Muzzle, Stock;
    public Clip[] Clips;
    public (int Size, byte[] Rgb)[] Pictures;

    public int Joint(string name) => Array.IndexOf(Names, name);
    public Clip Find(string name) => Array.Find(Clips, c => c.Name == name) ?? throw new InvalidDataException(name);

    // The glasses of a figure that has some, in the figure's own axes around a place between the eyes.
    public (Part Part, (int Size, byte[] Rgb) Picture) Glasses(Vector3 nose)
    {
        int head = Joint("granpaHead");
        var worn = Array.Find(Parts, p => p.Kind == Extra && p.Joint == head);
        if (worn == null) return default;
        var part = new Part
        {
            Kind = Extra, Joint = head, Uvs = worn.Uvs, Faces = worn.Faces,
            Points = Array.ConvertAll(worn.Points, p => Places[head] + Vector3.Transform(p, Turns[head]) - nose),
            Normals = Array.ConvertAll(worn.Normals, n => Vector3.Transform(n, Turns[head]))
        };
        return (part, Pictures[worn.Picture]);
    }

    public static bool Present()
    {
        var kept = typeof(GrandpaFigure).Assembly.GetManifestResourceNames();
        for (var look = GrandpaLook.Normal; look <= GrandpaLook.Nightmare; look++)
            if (Array.IndexOf(kept, Kept + File(look)) < 0) return false;
        return true;
    }

    public static GrandpaFigure Read(Stream file)
    {
        Span<byte> head = stackalloc byte[8];
        for (int got = 0; got < 8;)
        {
            int n = file.Read(head[got..]);
            if (n == 0) throw new EndOfStreamException();
            got += n;
        }
        int size = BitConverter.ToInt32(head[4..]);
        if (BitConverter.ToUInt32(head) != 0x315a5047 || size is < 64 or > Largest) throw new InvalidDataException("Grandpa");
        var data = new byte[size];
        using (var open = new DeflateStream(file, CompressionMode.Decompress, true))
            for (int got = 0; got < size;)
            {
                int n = open.Read(data, got, size - got);
                if (n == 0) throw new EndOfStreamException();
                got += n;
            }
        using var r = new BinaryReader(new MemoryStream(data, false));
        return Read(r, size);
    }

    static GrandpaFigure Read(BinaryReader r, int size)
    {
        static Exception Bad(string what) => new InvalidDataException("Grandpa " + what);
        // A count from the file never asks for more memory than the file itself has left.
        T[] Many<T>(int least, int most) where T : struct
        {
            int n = r.ReadInt32(), one = Marshal.SizeOf<T>();
            if (n < least || n > most || (long)n * one > size - r.BaseStream.Position) throw Bad("length");
            var bytes = r.ReadBytes(n * one);
            var all = new T[n];
            bytes.AsSpan().CopyTo(MemoryMarshal.AsBytes(all.AsSpan()));
            return all;
        }
        float[] Floats(int least, int most)
        {
            var all = Many<float>(least, most);
            foreach (float v in all) if (!(MathF.Abs(v) < 1000)) throw Bad("number");
            return all;
        }
        Vector3[] Spots(int least, int most)
        {
            var f = Floats(least * 3, most * 3);
            if (f.Length % 3 != 0) throw Bad("points");
            return MemoryMarshal.Cast<float, Vector3>(f).ToArray();
        }
        Vector2[] Flat(int n)
        {
            var f = Floats(n * 2, n * 2);
            return MemoryMarshal.Cast<float, Vector2>(f).ToArray();
        }
        int[] Triangles(int points)
        {
            var f = Many<ushort>(3, 120000);
            if (f.Length % 3 != 0) throw Bad("faces");
            var all = new int[f.Length];
            for (int i = 0; i < all.Length; i++) if ((all[i] = f[i]) >= points) throw Bad("faces");
            return all;
        }
        string Word()
        {
            int n = r.ReadByte();
            if (n is < 1 or > 24) throw Bad("name");
            return Encoding.ASCII.GetString(r.ReadBytes(n));
        }
        Vector3 Spot()
        {
            var v = new Vector3(r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            return v.Length() < 1000 ? v : throw Bad("place");
        }

        if (r.ReadUInt32() != 0x31415047) throw Bad("kind");
        int joints = r.ReadByte();
        if (joints is < 8 or > 64) throw Bad("joints");
        var f = new GrandpaFigure { Names = new string[joints], Parents = new int[joints], Places = new Vector3[joints], Offsets = new Vector3[joints], Turns = new Quaternion[joints] };
        for (int i = 0; i < joints; i++)
        {
            f.Names[i] = Word();
            f.Parents[i] = r.ReadSByte();
            if (f.Parents[i] >= i || f.Parents[i] < -1) throw Bad("joints");
        }
        for (int i = 0; i < joints; i++)
        {
            f.Places[i] = Spot();
            var q = new Quaternion(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle());
            if (!(MathF.Abs(q.Length() - 1) < .01f)) throw Bad("turn");
            f.Turns[i] = Quaternion.Normalize(q);
            int p = f.Parents[i];
            f.Offsets[i] = p < 0 ? f.Places[i] : Vector3.Transform(f.Places[i] - f.Places[p], Quaternion.Conjugate(f.Turns[p]));
        }
        f.Points = Spots(3, 65535);
        int points = f.Points.Length;
        f.Normals = Spots(points, points);
        f.Uvs = Flat(points);
        f.Bones = Many<byte>(points * 4, points * 4);
        foreach (byte b in f.Bones) if (b >= joints) throw Bad("skin");
        f.Weights = Floats(points * 4, points * 4);
        for (int i = 0; i < points; i++)
        {
            float sum = 0;
            for (int k = 0; k < 4; k++) sum += f.Weights[i * 4 + k] >= 0 ? f.Weights[i * 4 + k] : 9;
            if (MathF.Abs(sum - 1) > .01f) throw Bad("skin");
        }
        f.Faces = Triangles(points);
        for (int i = 0; i < f.Names.Length; i++)
            if (f.Names[i].Contains("2.") && Array.Exists(fingers, n => f.Names[i].StartsWith(n))) f.Tips[i] = f.End(i);
        f.Parts = new Part[r.ReadByte()];
        if (f.Parts.Length > 16) throw Bad("parts");
        for (int i = 0; i < f.Parts.Length; i++)
        {
            var part = f.Parts[i] = new Part { Kind = r.ReadByte(), Picture = r.ReadByte(), Joint = r.ReadByte() };
            if (part.Kind is < Rifle or > Extra || part.Joint >= joints) throw Bad("part");
            part.Points = Spots(3, 65535);
            part.Normals = Spots(part.Points.Length, part.Points.Length);
            part.Uvs = Flat(part.Points.Length);
            part.Faces = Triangles(part.Points.Length);
        }
        f.Muzzle = Spot();
        f.Stock = Spot();
        f.Clips = new Clip[r.ReadByte()];
        if (f.Clips.Length is < 1 or > 24) throw Bad("clips");
        for (int i = 0; i < f.Clips.Length; i++)
        {
            var clip = f.Clips[i] = new Clip { Name = Word(), Length = r.ReadSingle(), Frames = r.ReadUInt16() };
            if (!(clip.Length is > 0 and < 60) || clip.Frames is < 2 or > 1800) throw Bad("clip");
            clip.Turns = Many<short>(clip.Frames * joints * 4, clip.Frames * joints * 4);
            clip.Hips = Spots(clip.Frames, clip.Frames);
        }
        foreach (string needed in GrandpaPose.Needed) f.Find(needed);
        f.Pictures = new (int, byte[])[r.ReadByte()];
        for (int i = 0; i < f.Pictures.Length; i++)
        {
            int side = r.ReadUInt16();
            if (side is < 16 or > 1024 || (side & side - 1) != 0) throw Bad("picture");
            var rgb = r.ReadBytes(side * side * 3);
            if (rgb.Length != side * side * 3) throw new EndOfStreamException();
            f.Pictures[i] = (side, rgb);
        }
        foreach (var part in f.Parts) if (part.Picture >= f.Pictures.Length) throw Bad("picture");
        return f;
    }
}

// The wire carries these numbers. New ones go at the end.
internal enum GrandpaMotion : byte { Roam, Search, Chase, Aim, Fire, Strike, Bed, Hurt, Dazed, Down, Gone, Take, Crawl, Frozen }

// What he says. The names are those of the sound files beside his figure, the numbers go over the wire.
internal enum GrandpaLine : byte { None, See1, See2, See3, See4, Hide1, Roam1, Roam2, Roam3, Roam4, Roam5, Roam6, Laugh1, Laugh2, Hurt1, Hurt2, Snore1, Snore2, Snore3, Snore4 }
