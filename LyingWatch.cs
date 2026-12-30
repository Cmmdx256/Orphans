namespace Orphans;

// A hard landing lays the player down and switches their body off. The game gets them up with a
// timer that dies when they are hit, put to bed or climb into something, and nothing else does it.
internal sealed class LyingWatch
{
    // The game takes 3.51 seconds. A body that is off without a fall is given a moment as well.
    const float Longest = 4.5f, Bodiless = .5f, Settle = .2f;
    float since = float.NaN;
    bool cut;

    // playing: this player is up and about, not caught, spectating or in a hiding place.
    public bool Stuck(float now, bool playing, bool lying, bool body)
    {
        if (!playing)
        {
            // Whatever was going to raise them does not run on.
            cut = true;
            since = float.NaN;
            return false;
        }
        if (body && !lying)
        {
            cut = false;
            since = float.NaN;
            return false;
        }
        if (float.IsNaN(since)) since = now;
        return now - since >= (cut ? Settle : lying ? Longest : Bodiless);
    }
}
