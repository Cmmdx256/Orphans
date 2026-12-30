using System;
using System.Collections.Generic;
using System.Linq;

namespace Orphans;

// A steady allowance with room for short bursts. The caller supplies the time.
internal sealed class Budget
{
    readonly double rate, burst;
    double tokens;
    long last;

    internal Budget(double perSecond, double burst)
    {
        rate = perSecond / 1000;
        tokens = this.burst = burst;
        last = long.MinValue;
    }

    void Refill(long now)
    {
        if (last != long.MinValue && now > last) tokens = Math.Min(burst, tokens + (now - last) * rate);
        last = now;
    }

    // Always spends, and returns how many milliseconds the sender is ahead.
    internal int Spend(int amount, long now)
    {
        Refill(now);
        tokens -= amount;
        return tokens >= 0 ? 0 : (int)Math.Ceiling(-tokens / rate);
    }

    internal bool TryTake(long now)
    {
        Refill(now);
        if (tokens < 1) return false;
        tokens--;
        return true;
    }
}

// Wrong passwords are counted per sender. A few typing mistakes cost nothing;
// after that every further mistake doubles the wait.
internal sealed class PasswordGuard
{
    const int Free = 5, MaxSources = 1024;
    const long FirstWait = 30_000, LongestWait = 600_000, Forget = 1_800_000;
    readonly Dictionary<string, (int failures, long until, long last)> sources = new(StringComparer.Ordinal);

    internal bool Blocked(string source, long now) =>
        sources.TryGetValue(source, out var entry) && now < entry.until;

    internal void Succeeded(string source) => sources.Remove(source);

    internal void Failed(string source, long now)
    {
        foreach (var old in sources.Where(x => now - x.Value.last > Forget).Select(x => x.Key).ToArray()) sources.Remove(old);
        if (!sources.TryGetValue(source, out var entry) && sources.Count >= MaxSources)
            sources.Remove(sources.OrderBy(x => x.Value.last).First().Key);
        int failures = entry.failures + 1;
        long wait = failures < Free ? 0 : Math.Min(LongestWait, FirstWait << Math.Min(failures - Free, 10));
        sources[source] = (failures, now + wait, now);
    }
}

// Connections that have not proved they hold the invite. When the waiting room
// is full, the oldest one from the busiest address makes way, so strangers who
// connect and stay silent cannot keep an invited player out.
internal sealed class Doorway
{
    readonly int limit;
    readonly List<(IDisposable link, string source)> waiting = new();
    internal Doorway(int limit) => this.limit = limit;
    internal int Count => waiting.Count;

    internal IDisposable Enter(IDisposable link, string source)
    {
        IDisposable evicted = null;
        if (waiting.Count >= limit)
        {
            string busiest = waiting.GroupBy(x => x.source).OrderByDescending(x => x.Count()).First().Key;
            int oldest = waiting.FindIndex(x => x.source == busiest);
            evicted = waiting[oldest].link;
            waiting.RemoveAt(oldest);
        }
        waiting.Add((link, source));
        return evicted;
    }

    internal void Leave(IDisposable link) => waiting.RemoveAll(x => ReferenceEquals(x.link, link));
}
