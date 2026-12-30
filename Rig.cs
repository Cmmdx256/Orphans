using System;
using System.IO;
using System.Numerics;

namespace Orphans;

// The traveller's skeleton and meshes without any engine type, so that the tests and the
// preview renders see exactly what the game shows. Side 0 is the figure's left, side 1 its right.
internal static class Bones
{
    public const int Hips = 0, Head = 1, Thigh = 2, Upper = 4, Shin = 6, Fore = 8, Chest = 10, Foot = 11, Toe = 13, Hand = 15, Finger = 17;
    // The model file holds the first 47. The rest turn half as far as a knee, an elbow or a
    // wrist, so that a deep bend or a turned hand keeps its volume.
    public const int Source = 47, Bend = 47, Twist = 51, Count = 53;
    // The ten a fallen body is made of: hips, head, thighs, upper arms, shins and forearms.
    public const int Ragdoll = 10;
    public const int Thumb = 0, Index = 1, Middle = 2, Ring = 3, Pinky = 4;

    public static int Digit(int side, int finger, int joint) => Finger + side * 15 + finger * 3 + joint;

    public static int Parent(int i) => i switch
    {
        Hips or 2 or 3 => -1,
        Head or 4 or 5 => Chest,
        >= Shin and < Chest => i - 4,
        Chest => Hips,
        >= Foot and < Toe => Shin + i - Foot,
        >= Toe and < Hand => Foot + i - Toe,
        >= Hand and < Finger => Fore + i - Hand,
        >= Finger and < Source => (i - Finger) % 3 == 0 ? Hand + (i - Finger) / 15 : i - 1,
        < Twist => Thigh + i - Bend,
        _ => Fore + i - Twist
    };

    // A parent has to come before its children when the pose is worked out.
    public static readonly int[] Order =
    {
        Hips, Chest, Head, 2, 3, 4, 5, 6, 7, 8, 9, 11, 12, 13, 14, 15, 16,
        17, 18, 19, 20, 21, 22, 23, 24, 25, 26, 27, 28, 29, 30, 31,
        32, 33, 34, 35, 36, 37, 38, 39, 40, 41, 42, 43, 44, 45, 46,
        47, 48, 49, 50, 51, 52
    };
}

internal struct SkinWeight
{
    public int Bone0, Bone1, Bone2, Bone3;
    public float Weight0, Weight1, Weight2, Weight3;
}

internal sealed class TravellerSurface
{
    public Vector3[] Points, Normals;
    public Vector2[] Uvs;
    public SkinWeight[] Weights;
    public int[] Faces;
}

internal sealed class TravellerModel
{
    public const uint Magic = 0x3330544f;
    public const int Texture = 1024 * 1024 * 4;
    public readonly Vector3[] Pivot = new Vector3[Bones.Count];
    public readonly TravellerSurface[] Surfaces = new TravellerSurface[2];
    public readonly byte[] Paint = new byte[Texture];

    public static TravellerModel Read(Stream stream)
    {
        using var br = new BinaryReader(stream);
        var model = new TravellerModel();
        if (br.ReadUInt32() != Magic || br.ReadByte() != Bones.Source) throw new InvalidDataException("Traveller");
        Vector3 Point() => new(br.ReadSingle(), br.ReadSingle(), br.ReadSingle());
        var pivot = model.Pivot;
        for (int i = 0; i < Bones.Source; i++) pivot[i] = Point();
        for (int side = 0; side < 2; side++)
        {
            pivot[Bones.Bend + side] = pivot[Bones.Shin + side];
            pivot[Bones.Bend + 2 + side] = pivot[Bones.Fore + side];
            pivot[Bones.Twist + side] = pivot[Bones.Fore + side];
        }
        for (int k = 0; k < 2; k++)
        {
            int n = br.ReadInt32(), length = br.ReadInt32();
            if (n < 3 || n > 65535 || length < 3 || length > 300000 || length % 3 != 0) throw new InvalidDataException("Traveller surface");
            var surface = model.Surfaces[k] = new TravellerSurface
            {
                Points = new Vector3[n], Normals = new Vector3[n], Uvs = new Vector2[n], Weights = new SkinWeight[n], Faces = new int[length]
            };
            for (int i = 0; i < n; i++)
            {
                surface.Points[i] = Point();
                surface.Normals[i] = Point();
                surface.Uvs[i] = new Vector2(br.ReadSingle(), br.ReadSingle());
                var weight = new SkinWeight
                {
                    Bone0 = br.ReadByte(), Bone1 = br.ReadByte(), Bone2 = br.ReadByte(), Bone3 = br.ReadByte(),
                    Weight0 = br.ReadSingle(), Weight1 = br.ReadSingle(), Weight2 = br.ReadSingle(), Weight3 = br.ReadSingle()
                };
                surface.Weights[i] = Crease(weight, surface.Points[i], pivot);
            }
            for (int i = 0; i < length; i++) surface.Faces[i] = br.ReadUInt16();
        }
        for (int filled = 0; filled < model.Paint.Length;)
        {
            int read = br.Read(model.Paint, filled, model.Paint.Length - filled);
            if (read == 0) throw new EndOfStreamException();
            filled += read;
        }
        return model;
    }

    // Blending a thigh and a shin, or both halves of an arm, collapses the skin in a sharp
    // bend. Route the shared part through the half turned joint, and turn the forearm with
    // the wrist the closer it is to the hand.
    static SkinWeight Crease(SkinWeight weight, Vector3 point, Vector3[] pivot)
    {
        Span<int> bone = stackalloc int[] { weight.Bone0, weight.Bone1, weight.Bone2, weight.Bone3 };
        Span<float> share = stackalloc float[] { weight.Weight0, weight.Weight1, weight.Weight2, weight.Weight3 };
        for (int joint = Bones.Shin; joint < Bones.Chest; joint++)
        {
            int upper = -1, lower = -1;
            for (int k = 0; k < 4; k++)
                if (share[k] > 0)
                {
                    if (bone[k] == joint - 4) upper = k;
                    else if (bone[k] == joint) lower = k;
                }
            if (upper < 0 || lower < 0) continue;
            float total = share[upper] + share[lower];
            int spare = share[lower] < share[upper] ? lower : upper;
            bone[spare] = Bones.Bend + joint - Bones.Shin;
            share[spare] *= 2;
            share[spare == lower ? upper : lower] = total - share[spare];
        }
        for (int side = 0; side < 2; side++)
        {
            int at = -1, free = -1;
            for (int k = 0; k < 4; k++)
                if (share[k] > 0 && bone[k] == Bones.Fore + side) at = k;
                else if (share[k] <= 0) free = k;
            if (at < 0) continue;
            var from = pivot[Bones.Fore + side];
            var along = pivot[Bones.Hand + side] - from;
            float t = Vector3.Dot(point - from, along) / along.LengthSquared();
            float turned = Math.Clamp((t - .3f) / .6f, 0, 1);
            turned = turned * turned * (3 - 2 * turned);
            if (turned <= 0) continue;
            if (free < 0 || turned >= 1)
            {
                if (turned > .5f) bone[at] = Bones.Twist + side;
                continue;
            }
            bone[free] = Bones.Twist + side;
            share[free] = share[at] * turned;
            share[at] -= share[free];
        }
        // Low skin-quality settings only read the first influences.
        for (int a = 0; a < 3; a++)
            for (int b = a + 1; b < 4; b++)
                if (share[b] > share[a]) { (share[a], share[b]) = (share[b], share[a]); (bone[a], bone[b]) = (bone[b], bone[a]); }
        return new SkinWeight
        {
            Bone0 = bone[0], Bone1 = bone[1], Bone2 = bone[2], Bone3 = bone[3],
            Weight0 = share[0], Weight1 = share[1], Weight2 = share[2], Weight3 = share[3]
        };
    }
}
