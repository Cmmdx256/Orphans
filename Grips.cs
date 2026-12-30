using System;
using System.Numerics;

namespace Orphans;

internal enum GripKind { None, Handle, Thick, Gun, Crossbow, Ring, Torch, Flat, Plank, Key, Spray, Remote, Cup, Box, Soft, Big, Tail, Can }

// Where the hands go on one item. Offset and Fore are parts of the item's own size, seen from
// the middle of it, in the axes of the camera that holds it in first person.
internal readonly record struct ItemGrip(GripKind Kind, bool Both, Vector3 Offset, Vector3 Fore);

// One hand's load as the body sees it. Axis is the long side of the item in camera axes and
// Second leads from the first hand to the other one. Size is the box around the item and
// Centre leads from the point it is held at to the middle of that box. All lengths are in the
// units of the figure.
internal readonly record struct Hold(GripKind Kind, bool Both, Vector3 Axis, Vector3 Second, Vector3 Size = default, Vector3 Centre = default);

internal static class Grips
{
    // Degrees added to each joint of the resting hand: the thumb turning in front of the palm,
    // the three thumb joints, then three joints each for index, middle, ring and little finger.
    // Then how far the resting spread between the fingers is closed, and how far the thumb is
    // drawn in towards the first finger.
    public const int Angles = 18, Closed = 16, Folded = 17;

    static float[] Shape(float turn, float fold, float a, float b, float c, (float, float, float) index, (float, float, float) rest, float spread = 0, float closed = .8f)
    {
        var s = new float[Angles];
        s[Closed] = closed;
        s[Folded] = fold;
        (s[0], s[1], s[2], s[3]) = (turn, a, b, c);
        (s[4], s[5], s[6]) = index;
        for (int finger = 0; finger < 3; finger++)
        {
            float more = spread * finger;
            (s[7 + finger * 3], s[8 + finger * 3], s[9 + finger * 3]) = (rest.Item1 + more, rest.Item2 + more, rest.Item3 + more * .5f);
        }
        return s;
    }

    // An empty hand. A held item shapes the hand by its own size instead, see HandFit.
    public static readonly float[] Relaxed = Shape(10, 24, 2, 8, 8, (10, 18, 8), (16, 24, 10), 4, .92f);
    public static readonly float[] Open = Shape(-4, 0, -4, -2, -2, (-10, -14, -8), (-8, -12, -6), 1, .15f);
    public static readonly float[] Pointing = Shape(-45, 20, 10, 40, 35, (-12, -16, -10), (68, 84, 52), 3, 1);
    public static readonly float[] Beckoning = Shape(14, 12, 6, 12, 10, (16, 22, 12), (22, 30, 16), 3);

    static readonly (string name, GripKind kind)[] items =
    {
        ("LanternHand", GripKind.Ring), ("FlashlightHand", GripKind.Torch),
        ("HammerHand", GripKind.Handle), ("ScrewdriverHand", GripKind.Handle), ("WrenchHand", GripKind.Handle),
        ("BrunnsVevHand", GripKind.Handle), ("IronDoorSpinlockStickHand", GripKind.Handle), ("Wheel_SpiderCellarHand", GripKind.Handle),
        ("AvbitareHand", GripKind.Handle), ("ChainCutterHand", GripKind.Handle),
        ("VasHand", GripKind.Thick), ("Vas2Hand", GripKind.Thick), ("MeatHand", GripKind.Thick),
        ("ShotgunHandP1", GripKind.Thick), ("ShotgunHandP2", GripKind.Thick), ("ShotgunHandP3", GripKind.Thick),
        ("OldShotgunHand", GripKind.Gun), ("ArmborstHand", GripKind.Crossbow),
        ("TB1Hand", GripKind.Flat), ("TB2Hand", GripKind.Flat), ("TB3Hand", GripKind.Flat), ("TB4Hand", GripKind.Flat),
        ("CodePlattaHand", GripKind.Flat), ("TextMessageHand", GripKind.Plank), ("BookHand", GripKind.Flat),
        ("PlankaHand", GripKind.Plank),
        ("SafeKeyHand", GripKind.Key), ("HanglockKeyHand", GripKind.Key), ("HouseKeyHand", GripKind.Key),
        ("VapennyckelHand", GripKind.Key), ("CarkeyHand", GripKind.Key), ("playHouseKey", GripKind.Key),
        ("SpecialKeyHand", GripKind.Key), ("SpiderMomKeyHand", GripKind.Key), ("PadlockKeySpiderCellarHand", GripKind.Key),
        ("PepperSprayHand", GripKind.Spray), ("RemoteControlHand", GripKind.Remote),
        ("SparkPlugHand", GripKind.Cup), ("BatteryHand", GripKind.Cup), ("Kugg1Hand", GripKind.Cup), ("Kugg2Hand", GripKind.Cup),
        ("ChristmasBallHand", GripKind.Cup), ("ChristmasBombHand", GripKind.Cup),
        ("BirdSeedBoxHand", GripKind.Box), ("TeddyHand", GripKind.Thick),
        ("MelonHand", GripKind.Big), ("TopplockHand", GripKind.Big), ("CarBatteryHand", GripKind.Big), ("FreezeTrapHand", GripKind.Big),
        ("DeadRatHand", GripKind.Tail), ("BensindunkHand", GripKind.Can)
    };

    public static bool Known(string name) => Array.Exists(items, i => i.name == name);

    // An item of a later game version is judged by its name, then by its shape. The size is
    // the one the figure shows it with.
    static GripKind Guess(string name, Vector3 size)
    {
        bool Has(string word) => name.Contains(word, StringComparison.OrdinalIgnoreCase);
        if (Has("shotgun") || Has("rifle") || Has("gun")) return GripKind.Gun;
        if (Has("armborst") || Has("crossbow")) return GripKind.Crossbow;
        if (Has("key") || Has("nyckel")) return GripKind.Key;
        if (Has("lantern") || Has("lykta")) return GripKind.Ring;
        float max = MathF.Max(size.X, MathF.Max(size.Y, size.Z)), min = MathF.Min(size.X, MathF.Min(size.Y, size.Z));
        float middle = size.X + size.Y + size.Z - max - min;
        if (max < .36f) return GripKind.Key;
        if (max > 2.5f * middle) return GripKind.Handle;
        if (middle > .75f) return GripKind.Big;
        if (min < .18f * max) return GripKind.Flat;
        return GripKind.Cup;
    }

    // A thing hangs askew in front of the first-person camera, so its box there is not its shape.
    // This is the turn, in the axes of that camera, that sets it straight for the hands of a
    // figure. Turn and size are those of its biggest part.
    // The teddy hangs head first in front of the camera. It is carried by the waist, head up.
    public static Quaternion Straight(string name, GripKind kind, Quaternion turn, Vector3 size)
    {
        var straight = Straight(kind, turn, size);
        return name == "TeddyHand" ? Quaternion.Concatenate(straight, Quaternion.CreateFromAxisAngle(Vector3.UnitX, -MathF.PI / 2)) : straight;
    }

    public static Quaternion Straight(GripKind kind, Quaternion turn, Vector3 size)
    {
        if (kind is not (GripKind.Gun or GripKind.Crossbow or GripKind.Flat or GripKind.Plank or GripKind.Box or GripKind.Soft or GripKind.Big or GripKind.Thick))
            return Quaternion.Identity;
        bool lies = kind is GripKind.Flat or GripKind.Plank;
        size = Vector3.Abs(size);
        float least = MathF.Min(size.X, MathF.Min(size.Y, size.Z)), most = MathF.Max(size.X, MathF.Max(size.Y, size.Z));
        // The side its player looks at comes to lie on top.
        var wish = lies ? Quaternion.Concatenate(turn, Quaternion.CreateFromAxisAngle(Vector3.UnitX, MathF.PI / 2)) : turn;
        var best = Quaternion.Identity;
        float near = -1;
        // The nearest of the 24 ways in which a box can stand on the axes.
        for (int tip = 0; tip < 6; tip++)
            for (int round = 0; round < 4; round++)
            {
                var stood = tip < 4 ? Quaternion.CreateFromAxisAngle(Vector3.UnitX, tip * MathF.PI / 2) : Quaternion.CreateFromAxisAngle(Vector3.UnitZ, (tip == 4 ? 1 : -1) * MathF.PI / 2);
                var way = Quaternion.Concatenate(stood, Quaternion.CreateFromAxisAngle(Vector3.UnitY, round * MathF.PI / 2));
                if (lies)
                {
                    var box = Vector3.Abs(Vector3.Transform(size, way));
                    if (box.Y > least * 1.01f || kind == GripKind.Plank && box.X < most * .99f) continue;
                }
                float likeness = MathF.Abs(Quaternion.Dot(way, wish));
                if (likeness > near) (near, best) = (likeness, way);
            }
        return Quaternion.Normalize(Quaternion.Concatenate(Quaternion.Inverse(turn), best));
    }

    public static ItemGrip For(string name, Vector3 size)
    {
        name ??= "";
        int known = Array.FindIndex(items, i => i.name == name);
        var kind = known >= 0 ? items[known].kind : Guess(name, size);
        // The point of the item that the hand takes. Things that rest on the palm are held at the
        // face that touches it.
        var offset = name switch
        {
            "LanternHand" => new Vector3(0, .43f, 0),
            "FlashlightHand" => new Vector3(0, 0, -.14f),
            _ => kind switch
            {
                GripKind.Handle => new(0, -.24f, 0),
                GripKind.Gun => new(0, -.15f, -.22f),
                GripKind.Crossbow => new(0, -.22f, -.25f),
                GripKind.Tail or GripKind.Can or GripKind.Ring => new(0, .45f, 0),
                GripKind.Spray => new(0, .2f, 0),
                GripKind.Remote => new(0, 0, -.15f),
                GripKind.Flat => new(0, -.5f, -.1f),
                GripKind.Plank => new(.22f, -.5f, 0),
                GripKind.Box or GripKind.Soft => new(0, -.5f, -.15f),
                GripKind.Big => new(.5f, -.12f, 0),
                _ => Vector3.Zero
            }
        };
        bool both = kind is GripKind.Gun or GripKind.Crossbow or GripKind.Big or GripKind.Plank;
        var fore = kind switch
        {
            // The barrel runs along the top of the box, the stock drops below it.
            GripKind.Gun => new Vector3(0, .1f, .08f),
            GripKind.Crossbow => new Vector3(0, -.22f, .04f),
            GripKind.Big => new Vector3(-.5f, -.12f, 0),
            GripKind.Plank => new Vector3(-.22f, -.5f, 0),
            _ => offset
        };
        return new(kind, both, offset, fore);
    }
}
