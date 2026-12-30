using System;
using System.Numerics;

namespace Orphans;

// How a day begins for those the mod brings into the house. Granny stands at one of her places until the players
// are out of bed. Grandpa and ben OE used to walk about from the first black moment on, always from the same spot:
// whoever got up met them where he had left them the evening before.
internal sealed class Morning
{
    // From the end of the last day until somebody is on his feet it takes the game seventeen seconds.
    public const float Latest = 26, Away = 14;
    float asleep;
    bool up;

    public void Night() { asleep = 0; up = false; }

    // standing: the player of this computer can move. The first day waits for that, a later one not for ever: he may
    // have got out of the house already and only be looking on.
    public bool Up(bool standing, int day, float dt)
    {
        asleep += dt;
        return up |= standing || day > 1 && asleep >= Latest;
    }

    // Any place that is far enough from all he should keep away from, or the farthest there is.
    public static int Place(ReadOnlySpan<Vector3> places, ReadOnlySpan<Vector3> avoid, Random random)
    {
        int chosen = -1, fair = 0;
        for (int i = 0; i < places.Length; i++)
        {
            float near = float.PositiveInfinity;
            foreach (var a in avoid) near = MathF.Min(near, Vector3.Distance(places[i], a));
            if (near >= Away && random.Next(++fair) == 0) chosen = i;
        }
        return chosen >= 0 ? chosen : GrandpaMind.Farthest(places, avoid);
    }
}
