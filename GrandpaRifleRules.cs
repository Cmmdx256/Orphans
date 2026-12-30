using System;
using System.Numerics;

namespace Orphans;

// Whose his rifle is and what may be done with it. No engine types, so that the tests can run it.
// The host changes it, everybody else only copies what the host says.
internal sealed class RifleBook
{
    public const int Floor = -1, His = -2;
    // How the two owners that are no player go over the wire.
    public const byte HisCode = 254, FloorCode = 255;
    public const int Full = 2;
    public const float Cadence = .35f, TakeReach = 9, DropReach = 14;
    // A hit of the last shell may arrive after it was counted, or after the rifle was let go.
    public const float StrikeGrace = 1.5f;

    public int Owner { get; private set; } = His;
    public int Shells { get; private set; }
    // Goes up with every new owner, so that a late request never takes a newer drop.
    public ushort Revision { get; private set; }
    bool fallen;
    float loaded = float.NegativeInfinity;
    readonly float[] shot = new float[Frame.MaxPlayers];

    public RifleBook() => Array.Fill(shot, float.NegativeInfinity);

    internal static bool Player(int slot) => (uint)slot < Frame.MaxPlayers;

    // It stays where it is overnight, like everything else in the house. He has to find it again.
    public void NewDay()
    {
        Revision++;
        loaded = float.NegativeInfinity;
        Array.Fill(shot, float.NegativeInfinity);
    }

    // To the floor, out of anybody's hands. Out of his it is always loaded.
    public void PutDown()
    {
        if (!fallen) Shells = Full;
        fallen = true;
        Owner = Floor;
        Revision++;
    }

    public bool TakeBack()
    {
        if (Player(Owner)) return false;
        if (Owner == His) return true;
        Owner = His;
        fallen = false;
        Revision++;
        return true;
    }

    public bool Take(int slot, ushort revision, bool able, float distance)
    {
        if (!Player(slot) || Owner != Floor || revision != Revision || !able || !(distance <= TakeReach)) return false;
        Owner = slot;
        Revision++;
        return true;
    }

    public bool MayDrop(int slot, float distance) => Player(slot) && Owner == slot && distance <= DropReach;

    public bool Fire(int slot, float now)
    {
        // A little slack: two requests that were .35 s apart may arrive closer together.
        if (!Player(slot) || Owner != slot || Shells <= 0 || now - shot[slot] < Cadence - .05f) return false;
        Shells--;
        shot[slot] = now;
        return true;
    }

    // One of the game's shells goes in for one shot.
    public const float Loading = 1.25f;
    public bool Load(int slot, float now)
    {
        if (!Player(slot) || Owner != slot || Shells >= Full || now - loaded < Loading - .25f) return false;
        Shells++;
        loaded = now;
        return true;
    }

    // Whether a shot of this player can be his.
    public bool Armed(int slot, float now) => Player(slot) && (Owner == slot && Shells > 0 || now - shot[slot] < StrikeGrace);

    public static byte Code(int owner) => owner == His ? HisCode : owner == Floor ? FloorCode : (byte)owner;

    public static bool TryRead(Pose p, out int owner, out int shells, out ushort revision)
    {
        owner = p.LightFlags == HisCode ? His : p.LightFlags == FloorCode ? Floor : p.LightFlags;
        shells = p.LampPower;
        revision = p.Prompt;
        return owner < Frame.MaxPlayers && shells <= Full &&
            float.IsFinite(p.X) && float.IsFinite(p.Y) && float.IsFinite(p.Z);
    }

    // What the host said. True: the player who has it has just shot.
    public bool Copy(int owner, int shells, ushort revision)
    {
        bool fired = Player(owner) && owner == Owner && shells < Shells;
        Owner = owner;
        Shells = shells;
        Revision = revision;
        return fired;
    }
}

// The shells a guest has used and the host has not counted yet. Without it a slow line gives a third shot.
internal sealed class RifleDebt
{
    const float Forget = 3;
    int open;
    float at;

    public int Left(int shells, float now) => Math.Max(0, shells - (now - at < Forget ? open : 0));
    public void Shot(float now)
    {
        if (now - at >= Forget) open = 0;
        open++;
        at = now;
    }
    public void Counted(int shells) => open = Math.Max(0, open - Math.Max(0, shells));
    public void Clear() => open = 0;
}

// Where things meet him. He has no collider: a capsule stands for his body.
internal static class GrandpaReach
{
    public const float Height = 4.4f, Radius = .55f;
    public const float Look = 5, LookWidth = .6f, LookCone = 9;
    public const float SprayLength = 5, SprayCone = 35;

    // How far along the ray the capsule begins, or -1. The direction has length 1.
    public static float Ray(Vector3 from, Vector3 direction, float length, Vector3 feet)
    {
        var low = feet + new Vector3(0, Radius, 0);
        float tall = Height - 2 * Radius, best = float.MaxValue;
        var off = from - low;
        if (Vector3.DistanceSquared(from, low + new Vector3(0, Math.Clamp(off.Y, 0, tall), 0)) <= Radius * Radius) return 0;
        // The round wall.
        float a = direction.X * direction.X + direction.Z * direction.Z, b = off.X * direction.X + off.Z * direction.Z;
        float c = off.X * off.X + off.Z * off.Z - Radius * Radius, root = b * b - a * c;
        if (a > 1e-9f && root >= 0)
        {
            float t = (-b - MathF.Sqrt(root)) / a, y = off.Y + direction.Y * t;
            if (t >= 0 && y >= 0 && y <= tall) best = t;
        }
        // Its two round ends.
        for (int end = 0; end < 2; end++)
        {
            var o = off - new Vector3(0, end * tall, 0);
            float half = Vector3.Dot(o, direction), inside = half * half - (o.LengthSquared() - Radius * Radius);
            if (inside < 0) continue;
            float t = -half - MathF.Sqrt(inside);
            if (t >= 0 && t < best) best = t;
        }
        return best <= length ? best : -1;
    }

    // Whether something that flew from one point to the other went through him, and how far along.
    public static float Segment(Vector3 from, Vector3 to, Vector3 feet)
    {
        var way = to - from;
        float length = way.Length();
        return Ray(from, length > 1e-5f ? way / length : Vector3.UnitY, length, feet);
    }

    static bool Cone(Vector3 forward, Vector3 to, float degrees) =>
        Vector3.Dot(forward, to) >= MathF.Cos(degrees * MathF.PI / 180) * to.Length();

    // Looking at something small on the floor. The direction has length 1.
    public static bool LooksAt(Vector3 eye, Vector3 forward, Vector3 thing)
    {
        var to = thing - eye;
        float along = Vector3.Dot(to, forward);
        if (!(to.LengthSquared() <= Look * Look) || !(along > 0)) return false;
        return (to - forward * along).Length() < LookWidth || Cone(forward, to, LookCone);
    }

    // The part of him the spray would meet: his own height nearest to that of the eyes.
    public static Vector3 SprayPoint(Vector3 eye, Vector3 feet) =>
        new(feet.X, Math.Clamp(eye.Y, feet.Y + Radius, feet.Y + Height - Radius), feet.Z);

    public static bool Sprayed(Vector3 eye, Vector3 forward, Vector3 feet)
    {
        var to = SprayPoint(eye, feet) - eye;
        return to.Length() - Radius <= SprayLength && Cone(forward, to, SprayCone);
    }
}

// Where the shells of the rifle in the hand are shown: side by side at the right edge.
internal static class RifleHud
{
    public static Box Shell(float width, float height, int index, int all)
    {
        float h = height * .16f, w = h * 3 / 7, gap = w * .22f;
        float right = width - height * .045f;
        return new Box(right - (all - index) * w - (all - 1 - index) * gap, height * .6f, w, h);
    }
}
