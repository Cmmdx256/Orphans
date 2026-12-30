using System;

namespace Orphans;

// The music of a chase, as the game fades it: it rises while somebody is hunted, the music of the
// house sinks under it, and both turn round when the hunt is over.
internal static class HuntMusic
{
    internal const float House = .3f;
    const float Rise = .2f, Fall = .1f, Cut = 1.05f;

    // Whether the one on this screen is hunted: by Granny while she is after them, or by Grandpa.
    internal static bool Hears(int listener, int granny, bool chasing, int grandpa) =>
        listener >= 0 && (chasing && granny == listener || grandpa == listener);

    // caught: it ends with the blow, not slowly. music: the player left the music of the house on.
    internal static (float hunt, float house) Step(float hunt, float house, bool wanted, bool caught, bool music, float loud, float dt)
    {
        hunt = wanted ? Math.Min(loud, hunt + Rise * dt) : Math.Max(0, hunt - (caught ? Cut : Fall) * dt);
        if (music) house = wanted ? Math.Max(0, house - Rise * dt) : Math.Min(House, house + Rise * dt);
        return (hunt, house);
    }
}
