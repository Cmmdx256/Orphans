using System;
using System.Collections.Generic;
using System.Linq;

// Fixed-window throttling for requests that can allocate shared server state.
// The clock is supplied by the caller so the policy can be tested deterministically.
internal sealed class AttemptThrottle
{
    private const int MaxTrackedKeys = 1024;

    private sealed class Entry
    {
        internal DateTimeOffset WindowStart;
        internal int Count;
    }

    private readonly int limit;
    private readonly TimeSpan window;
    private readonly Dictionary<string, Entry> entries = new(StringComparer.Ordinal);

    internal AttemptThrottle(int limit, TimeSpan window)
    {
        if (limit <= 0) throw new ArgumentOutOfRangeException(nameof(limit));
        if (window <= TimeSpan.Zero) throw new ArgumentOutOfRangeException(nameof(window));
        this.limit = limit;
        this.window = window;
    }

    internal bool TryAcquire(string key, DateTimeOffset now)
    {
        key = string.IsNullOrEmpty(key) ? "unknown" : key;
        lock (entries)
        {
            if (!entries.TryGetValue(key, out var entry) || now < entry.WindowStart || now - entry.WindowStart >= window)
            {
                PruneLocked(now);
                if (!entries.ContainsKey(key) && entries.Count >= MaxTrackedKeys) return false;
                entries[key] = new Entry { WindowStart = now, Count = 1 };
                return true;
            }

            if (entry.Count >= limit) return false;
            entry.Count++;
            return true;
        }
    }

    internal void Prune(DateTimeOffset now)
    {
        lock (entries) PruneLocked(now);
    }

    private void PruneLocked(DateTimeOffset now)
    {
        foreach (var key in entries.Where(pair => now < pair.Value.WindowStart || now - pair.Value.WindowStart >= window)
                     .Select(pair => pair.Key).ToArray())
            entries.Remove(key);
    }
}
