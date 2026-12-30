using System;

namespace Orphans;

// Misses: the chase goes on. Ends: nobody is left to hit.
internal enum Blow { Lands, Misses, Ends }

// When ben OE runs somebody down. The numbers are those of the little Santa at Christmas: he wanders, notices
// who comes near, runs three times as fast as he walks, strikes once and then leaves everybody alone for a while.
// Unlike Santa he does not tire. Only a target that is gone, or a way that is closed, ends the chase.
internal sealed class BenHunt
{
    public const float Walking = 2.65f, Running = 7.9f;
    public const float Notice = 8, Lose = 30, Rest = 30, FirstRest = 10;
    // Somebody behind a wall is near and still a long way off.
    public const float Way = 14;
    // He stands before a closed way for this long, then he lets this one be for a while.
    public const float Patience = 4, Sulk = 8;
    // Somebody on a table is out of his way and still within the hammer's reach.
    public const float Reaching = .35f;

    float rest = FirstRest, shut, still;
    public int Target { get; private set; } = -1;
    public bool Chasing => Target >= 0;
    public bool Ready => Target < 0 && rest <= 0;

    public static bool Near(float x, float y, float z) => x * x + z * z < Notice * Notice && y is >= -1.5f and <= 3;

    // Away for the time he walks about. It also runs on while he swings.
    public void Tick(float dt) { if (rest > 0) rest -= dt; }

    // The nearest one he can walk to. way: the length of the walk, or less than zero without one.
    public bool Look(int slots, Func<int, (bool Fair, float X, float Y, float Z)> where, Func<int, float> way)
    {
        if (!Ready) return false;
        float best = Way;
        int found = -1;
        for (int slot = 0; slot < slots; slot++)
        {
            var (fair, x, y, z) = where(slot);
            if (!fair || !Near(x, y, z)) continue;
            float far = way(slot);
            if (far >= 0 && far <= best) { best = far; found = slot; }
        }
        if (found < 0) return false;
        Target = found;
        shut = still = 0;
        return true;
    }

    // False when it is over. fair: still somebody he may hit.
    public bool Keep(bool fair, float x, float y, float z, bool open, float dt)
    {
        if (Target < 0) return false;
        shut = open ? 0 : shut + dt;
        if (fair && shut < Patience && x * x + y * y + z * z < Lose * Lose) return true;
        // Whoever drops the item or hides has given him what he wants. He goes on without a grudge.
        End(shut >= Patience ? Sulk : 0);
        return false;
    }

    // He has come as close as the floor lets him. True when it is time to reach out.
    public bool Stuck(bool arrived, float dt) => (still = arrived ? still + dt : 0) >= Reaching;

    // The end of a swing. at: whom he swings at, who may be somebody that stood in the way of a chase. fair: still
    // somebody he may hit. reached: within the hammer's reach, without a wall or a door between them.
    public Blow Swing(int at, bool fair, bool reached) =>
        fair && reached ? Blow.Lands : Chasing && (fair || at != Target) ? Blow.Misses : Blow.Ends;

    public void Struck() => End(Rest);

    // Something other than the rules above keeps him from this one.
    public void Drop(float pause = Sulk) => End(pause);

    void End(float pause)
    {
        Target = -1;
        rest = Math.Max(rest, pause);
        shut = still = 0;
    }
}
