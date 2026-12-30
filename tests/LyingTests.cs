using System;
using Orphans;

// A hard landing lays the player down for three and a half seconds. Whatever cuts that short used to
// leave them without a body for the rest of the game.
static class LyingTests
{
    public static void Run()
    {
        // The game gets the player up by itself: nothing to do.
        var own = new LyingWatch();
        for (float t = 0; t < 1; t += .02f) if (own.Stuck(t, true, false, true)) throw new Exception("Raised a standing player");
        for (float t = 1; t < 4.52f; t += .02f) if (own.Stuck(t, true, true, false)) throw new Exception($"Raised at {t} while the game still would");
        for (float t = 4.52f; t < 8; t += .02f) if (own.Stuck(t, true, false, true)) throw new Exception("Raised a player who got up");

        // Hit or put to bed while lying: the game's own way up is gone with the day.
        var hit = new LyingWatch();
        if (hit.Stuck(0, true, true, false) || hit.Stuck(1, true, true, false)) throw new Exception("Raised too early");
        for (float t = 1; t < 20; t += .5f) if (hit.Stuck(t, false, true, false)) throw new Exception("Raised a player who is out");
        if (!hit.Stuck(20, true, false, false) && !hit.Stuck(20.3f, true, false, false)) throw new Exception("Woke up without a body");

        // Still marked as lying on waking up.
        var marked = new LyingWatch();
        marked.Stuck(0, true, true, false);
        marked.Stuck(1, false, true, false);
        if (!marked.Stuck(20, true, true, false) && !marked.Stuck(20.3f, true, true, false)) throw new Exception("Woke up lying");

        // Nothing ever came to get them up.
        var forgotten = new LyingWatch();
        bool raised = false;
        for (float t = 0; t < 6 && !raised; t += .02f) raised = forgotten.Stuck(t, true, true, false);
        if (!raised) throw new Exception("Lies for good");

        // A body switched off for one or two frames while something is being moved is not a fall.
        var moved = new LyingWatch();
        for (float t = 0; t < 2; t += .02f) if (moved.Stuck(t, true, false, (int)(t * 50) % 10 != 0)) throw new Exception("Raised a player who was being moved");

        // A fall after the first one counts from its own beginning.
        var again = new LyingWatch();
        for (float t = 0; t < 3; t += .1f) again.Stuck(t, true, true, false);
        again.Stuck(3, true, false, true);
        if (again.Stuck(3.1f, true, true, false) || again.Stuck(6, true, true, false)) throw new Exception("Second fall was cut short");
        Console.WriteLine("PASS a player who was hit while lying after a hard landing gets up again");
    }
}
