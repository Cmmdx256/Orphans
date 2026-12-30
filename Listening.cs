using UnityEngine;

namespace Orphans;

internal sealed partial class Game
{
    AudioListener ownEar, watchEar;
    bool earMoved;

    // The listener stays on the player's own head. Someone watching another player has
    // to hear the house from the camera that moved away, not from where they went down.
    void Listen()
    {
        bool away = observing && room.State.Stage == Phase.Play && view && cam && view != cam && view.isActiveAndEnabled;
        if (away == earMoved) return;
        if (away)
        {
            if (!ownEar) ownEar = cam.GetComponent<AudioListener>();
            if (!ownEar || !ownEar.enabled) return;
            if (!watchEar) watchEar = view.gameObject.AddComponent<AudioListener>();
        }
        earMoved = away;
        if (ownEar) ownEar.enabled = !away;
        if (watchEar) watchEar.enabled = away;
    }
}
