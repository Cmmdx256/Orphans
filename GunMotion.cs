using System;
using static System.MathF;

namespace Orphans;

// How a long gun moves in the hands that hold it: taken up, loaded and fired. The player who holds it, whoever looks
// through that player's eyes and whoever stands beside them all see the same. Knows nothing of the engine.
internal sealed class GunMotion
{
    internal const float Raising = .4f, Kicking = .3f;
    enum Act : byte { None, Raise, Load, Kick }
    Act act;
    float age;

    // Seen from behind the gun: down, to the left and back, as parts of its length, and degrees.
    public float Drop { get; private set; }
    public float Side { get; private set; }
    public float Back { get; private set; }
    public float Tilt { get; private set; }
    public float Roll { get; private set; }
    // For a whole figure: how hard it is thrown back, how far the gun hangs down to be loaded, and the way of the
    // free hand from the pocket to the breech.
    public float Recoil { get; private set; }
    public float Open { get; private set; }
    public float Way { get; private set; }
    public bool Shell { get; private set; }
    public bool Busy => act != Act.None;

    public void Raise() => Start(Act.Raise);
    public void Load() => Start(Act.Load);
    public void Kick() => Start(Act.Kick);
    public void Rest() { act = Act.None; Clear(); }
    void Start(Act what) { act = what; age = 0; Clear(); }
    void Clear() { Drop = Side = Back = Tilt = Roll = Recoil = Open = Way = 0; Shell = false; }

    static float Ease(float t) { t = Math.Clamp(t, 0, 1); return t * t * (3 - 2 * t); }

    public void Step(float dt)
    {
        if (act == Act.None) return;
        age += dt;
        Clear();
        switch (act)
        {
            case Act.Raise:
                Drop = 1 - Ease(age / Raising);
                Tilt = 34 * Drop;
                if (age > Raising) Rest();
                break;
            case Act.Kick:
                Recoil = Back = Ease(age / .05f) * (1 - Ease((age - .05f) / (Kicking - .05f)));
                Tilt = -9 * Back;
                if (age > Kicking) Rest();
                break;
            case Act.Load:
                // The barrels go down and to the side, the shell goes in, and up again with a jerk.
                Open = Ease(age / .3f) * (1 - Ease((age - .9f) / .22f));
                Tilt = 20 * Open - 5 * Ease((age - 1.02f) / .08f) * (1 - Ease((age - 1.1f) / .15f));
                Roll = 26 * Open;
                Drop = -.05f * Open;
                Side = .1f * Open;
                Back = -3.4f * Open;
                Way = Ease((age - .3f) / .42f);
                Shell = age is > .25f and < .8f;
                if (age > RifleBook.Loading) Rest();
                break;
        }
    }
}

// Follows a gun in somebody else's hands: what has changed since the last look tells what they did.
internal sealed class GunWatch
{
    public readonly GunMotion Motion = new();
    long gun = -1;
    int loaded;

    // gun: which one, and whose. Less than zero: none.
    public void Look(long which, int shells, float dt, bool raise = true)
    {
        if (which < 0) Motion.Rest();
        else if (which != gun) { Motion.Rest(); if (raise) Motion.Raise(); }
        else if (shells < loaded) Motion.Kick();
        else if (shells > loaded) Motion.Load();
        gun = which;
        loaded = shells;
        Motion.Step(dt);
    }
}
