using System;
using System.Collections.Generic;
using Orphans;

internal enum ChangeQueueResult { Enqueued, Coalesced, Dropped, Overflow }

// Replaceable visual/position samples can coalesce when a peer falls behind.
// Physics, falling, and critical gameplay events are preserved when possible;
// if no sample can be evicted, overflow is reported explicitly.
internal sealed class BoundedChangeQueue
{
    private readonly Queue<Change> queue = new();
    private readonly int capacity;

    internal BoundedChangeQueue(int capacity)
    {
        if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
        this.capacity = capacity;
    }

    internal int Count => queue.Count;
    internal int Dropped { get; private set; }

    internal ChangeQueueResult Enqueue(Change change)
    {
        // A peer that falls far behind only needs the last position of each switch.
        if (queue.Count > capacity / 2 && IsState(change.Op) &&
            RemoveOldest(older => older.Op == change.Op && older.Id == change.Id))
        {
            queue.Enqueue(change);
            return ChangeQueueResult.Coalesced;
        }
        if (queue.Count < capacity)
        {
            queue.Enqueue(change);
            return ChangeQueueResult.Enqueued;
        }

        if (TryRemoveOldestContinuous(change.Op, change.Id))
        {
            queue.Enqueue(change);
            Dropped++;
            return ChangeQueueResult.Coalesced;
        }

        Dropped++;
        return IsContinuous(change) ? ChangeQueueResult.Dropped : ChangeQueueResult.Overflow;
    }

    internal Change Dequeue() => queue.Dequeue();

    internal bool TryDequeue(out Change change)
    {
        if (queue.Count == 0)
        {
            change = default;
            return false;
        }
        change = queue.Dequeue();
        return true;
    }

    internal void Clear() => queue.Clear();

    internal static bool IsContinuous(Op op) => op is Op.Position or Op.Doll or Op.EnemyRig or Op.Sound;
    // The message that takes a fallen body away carries no kind. Nothing repeats it.
    internal static bool IsContinuous(Change change) =>
        IsContinuous(change.Op) && (change.Op != Op.Doll || (change.Id & 0x60) != 0);

    private static bool IsState(Op op) => op is Op.Flag or Op.Active or Op.Tag or Op.Counter or Op.Clip;

    private bool TryRemoveOldestContinuous(Op? op = null, uint? id = null)
    {
        if (RemoveOldest(change => IsContinuous(change) &&
                (!op.HasValue || change.Op == op.Value) && (!id.HasValue || change.Id == id.Value))) return true;
        return (op.HasValue || id.HasValue) && RemoveOldest(IsContinuous);
    }

    private bool RemoveOldest(Predicate<Change> predicate)
    {
        bool removed = false;
        int count = queue.Count;
        for (int i = 0; i < count; i++)
        {
            var change = queue.Dequeue();
            if (!removed && predicate(change)) removed = true;
            else queue.Enqueue(change);
        }
        return removed;
    }
}

// The incoming queue applies both a global bound and, on the host, a per-sender
// bound. Continuous samples may be evicted; malformed critical floods still
// produce an explicit overflow result for the transport to handle.
internal sealed class ReceivedChangeQueue
{
    private readonly Queue<(int Player, Change Change)> queue = new();
    private ushort requested;

    // A seat can change hands between dequeue and BeginCatchup.
    internal bool Requested(int player) => (requested & (1 << player)) != 0;

    internal int Count => queue.Count;
    internal int Dropped { get; private set; }

    internal bool TryEnqueue(int player, Change change, int globalCapacity, int perSenderCapacity)
    {
        while (!Fits(player, globalCapacity, perSenderCapacity))
        {
            // Another sender's sample only helps when the whole queue is what is full.
            bool shared = queue.Count >= globalCapacity &&
                (perSenderCapacity == int.MaxValue || CountFrom(player) < perSenderCapacity);
            if (!TryRemoveOldestContinuous(player, shared))
            {
                Dropped++;
                return false;
            }
            Dropped++;
        }
        queue.Enqueue((player, change));
        return true;
    }

    internal bool TryDequeue(out (int Player, Change Change) entry)
    {
        if (queue.Count == 0)
        {
            entry = default;
            return false;
        }
        entry = queue.Dequeue();
        if (entry.Change.Op == Op.RequestState) requested |= (ushort)(1 << entry.Player);
        return true;
    }

    internal void Clear(int player)
    {
        requested &= (ushort)~(1 << player);
        for (int i = queue.Count; i > 0; i--)
        {
            var entry = queue.Dequeue();
            if (entry.Player != player) queue.Enqueue(entry);
        }
    }

    private bool Fits(int player, int globalCapacity, int perSenderCapacity) =>
        queue.Count < globalCapacity && (perSenderCapacity == int.MaxValue || CountFrom(player) < perSenderCapacity);

    private int CountFrom(int player)
    {
        int count = 0;
        foreach (var entry in queue) if (entry.Player == player) count++;
        return count;
    }

    private bool TryRemoveOldestContinuous(int preferredPlayer, bool anyone)
    {
        if (RemoveOldest(entry => entry.Player == preferredPlayer && BoundedChangeQueue.IsContinuous(entry.Change))) return true;
        return anyone && RemoveOldest(entry => BoundedChangeQueue.IsContinuous(entry.Change));
    }

    private bool RemoveOldest(Predicate<(int Player, Change Change)> predicate)
    {
        bool removed = false;
        int count = queue.Count;
        for (int i = 0; i < count; i++)
        {
            var entry = queue.Dequeue();
            if (!removed && predicate(entry)) removed = true;
            else queue.Enqueue(entry);
        }
        return removed;
    }
}
