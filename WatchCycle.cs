namespace Orphans;

// Whom a spectator looks at next: the players by slot, then Granny, then Grandpa, and round again.
internal static class WatchCycle
{
    public const int Granny = Frame.MaxPlayers, Grandpa = Frame.MaxPlayers + 1, Count = Frame.MaxPlayers + 2;

    // open has a bit for everybody who can be watched now. -1 when there is nobody.
    public static int Next(int current, int step, int open)
    {
        // With nobody chosen yet, one step back is the last of all.
        if (current < 0 && step < 0) current = Count;
        for (int n = 1; n <= Count; n++)
        {
            int next = ((current + step * n) % Count + Count) % Count;
            if ((open & 1 << next) != 0) return next;
        }
        return -1;
    }
}
