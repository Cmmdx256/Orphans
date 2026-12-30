using System;
using System.Collections.Generic;

namespace Orphans;

// One sound of the shared world can reach a computer twice: its own game plays it and
// another player reports it. Only the first of the two is heard.
internal sealed class SoundMemory
{
    // Wider than the distance between a player's eyes and the thing they touch.
    public const float Reach = 4;
    // Longer than a clip, a door swing or a slow connection lag behind each other.
    public const float Window = 1.2f;
    sealed class Play
    {
        public uint Clip, Group;
        public float X, Y, Z, At;
        public int Origin;
        public bool Used;
    }
    readonly List<Play> plays = new();

    // Group is not zero for things that pick one of several clips, so two computers may
    // pick differently for the same event.
    bool Same(Play p, uint clip, uint group, float x, float y, float z) =>
        (p.Clip == clip || group != 0 && p.Group == group) &&
        (p.X - x) * (p.X - x) + (p.Y - y) * (p.Y - y) + (p.Z - z) * (p.Z - z) <= Reach * Reach;

    void Add(uint clip, uint group, float x, float y, float z, float now, int origin)
    {
        if (plays.Count >= 64) plays.RemoveAt(0);
        plays.Add(new Play { Clip = clip, Group = group, X = x, Y = y, Z = z, At = now, Origin = origin });
    }

    // This computer's own game is about to play it. False: it was just heard from another player.
    public bool Own(uint clip, uint group, float x, float y, float z, float now)
    {
        plays.RemoveAll(p => now - p.At > Window);
        foreach (var p in plays)
            if (p.Origin >= 0 && !p.Used && Same(p, clip, group, x, y, z)) { p.Used = true; return false; }
        Add(clip, group, x, y, z, now, -1);
        return true;
    }

    // Another player reports it. The same player reporting again did it again.
    public bool Reported(uint clip, uint group, float x, float y, float z, float now, int origin)
    {
        plays.RemoveAll(p => now - p.At > Window);
        foreach (var p in plays)
            if (p.Origin != origin && Same(p, clip, group, x, y, z)) return false;
        Add(clip, group, x, y, z, now, origin);
        return true;
    }
}

// When the steel pipe rings for somebody Grandpa gets, since this computer knows of it.
internal static class PipeRules
{
    // A bullet is there at once. Whoever it hits goes down after this time, and he hears it then.
    public const float Shot = .15f;
    // A guest may know of the hit before he sees what Grandpa does. So long he waits to see it.
    public const float Doubt = .3f;

    // handed: he has them before him and strikes. fires: his rifle has just gone off.
    public static bool Rings(bool handed, bool fires, float since) =>
        since >= (handed ? GrandpaPose.Meets : fires ? Shot : Doubt);
}

// A sound another player keeps going, such as the well winch: they report it again and
// again while it lasts.
internal static class HeldSound
{
    public const float Every = .35f;
    // Longer than two reports apart, so that one lost or late report leaves no gap.
    public const float Keep = 1;
}

// The thud of one dropped thing: the game's own when it comes, ours when it does not,
// and one thud although it rattles down the stairs or a copy is nudged into place.
internal sealed class DropThud
{
    // How long after a drop it counts as the same landing.
    public const float Landing = 4;
    readonly float deadline, end;

    public DropThud(float now, float height, float heard = float.NegativeInfinity)
    {
        deadline = now + Fall(height) + .35f;
        end = now + Landing;
        // The game may have played it before the drop was noticed.
        Heard = now - heard < 1.5f;
    }

    public static float Fall(float height) =>
        float.IsFinite(height) ? Math.Clamp(MathF.Sqrt(2 * MathF.Max(0, height) / 9.81f), 0, 2.5f) : 1;

    public bool Heard { get; private set; }

    // The game wants to play it.
    public bool Allow()
    {
        if (Heard) return false;
        return Heard = true;
    }

    // True once, when the thing must have landed and nothing was heard.
    public bool Missing(float now) => now >= deadline && Allow();

    public bool Over(float now) => now > end;
}
