using System;
using Orphans;

internal static class ChangeQueueTests
{
    private static Change Change(Op op, uint id = 1) => new(op, id);

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run()
    {
        Check(!BoundedChangeQueue.IsContinuous(Op.Prop) && !BoundedChangeQueue.IsContinuous(Op.Fall),
            "physics and falling events must remain critical");

        var outgoing = new BoundedChangeQueue(2);
        Check(outgoing.Enqueue(Change(Op.Flag)) == ChangeQueueResult.Enqueued, "initial flag");
        Check(outgoing.Enqueue(Change(Op.Position, 2)) == ChangeQueueResult.Enqueued, "initial position");
        Check(outgoing.Enqueue(Change(Op.Active, 3)) == ChangeQueueResult.Coalesced, "critical event should evict a continuous sample");
        Check(outgoing.Count == 2 && outgoing.Dropped == 1, "outgoing queue should stay bounded");
        Check(outgoing.Dequeue().Op == Op.Flag && outgoing.Dequeue().Op == Op.Active, "critical events should retain order");

        var continuous = new BoundedChangeQueue(1);
        continuous.Enqueue(Change(Op.Position));
        Check(continuous.Enqueue(Change(Op.Position, 2)) == ChangeQueueResult.Coalesced, "continuous sample should coalesce");
        Check(continuous.Count == 1 && continuous.Dequeue().Id == 2, "newest continuous sample should win");

        // Losing the message that takes a fallen body away would leave a second enemy lying there.
        var bodies = new BoundedChangeQueue(3);
        bodies.Enqueue(new Change(Op.Doll, (1 << 8) | (1 << 5) | 2));
        bodies.Enqueue(new Change(Op.Doll, 1 << 8));
        bodies.Enqueue(new Change(Op.Fall, 1));
        Check(bodies.Enqueue(new Change(Op.Fall, 2)) == ChangeQueueResult.Coalesced &&
            bodies.Enqueue(new Change(Op.Doll, (1 << 8) | (1 << 5) | 3)) == ChangeQueueResult.Dropped &&
            bodies.Dequeue().Id == 1 << 8, "the removal of a body was evicted");

        var critical = new BoundedChangeQueue(1);
        critical.Enqueue(Change(Op.Flag));
        Check(critical.Enqueue(Change(Op.Active)) == ChangeQueueResult.Overflow, "critical overflow should be explicit");
        Check(critical.Dequeue().Op == Op.Flag, "overflow must not silently replace a critical event");

        var incoming = new ReceivedChangeQueue();
        Check(incoming.TryEnqueue(1, Change(Op.Position), 4, 2), "incoming position");
        Check(incoming.TryEnqueue(1, Change(Op.Doll, (1 << 5) | 2), 4, 2), "incoming doll sample");
        Check(incoming.TryEnqueue(1, Change(Op.Active), 4, 2), "incoming critical event should evict continuous data");
        Check(incoming.TryEnqueue(1, Change(Op.Flag, 2), 4, 2), "second incoming critical event");
        Check(!incoming.TryEnqueue(1, Change(Op.Active, 3), 4, 2), "critical per-sender flood should overflow");
        foreach (int sender in new[] { 0, 1 })
        {
            var received = new ReceivedChangeQueue();
            var remove = Change(Op.Doll, 1 << 8);
            Check(received.TryEnqueue(0, remove, 2, 2) &&
                received.TryEnqueue(0, Change(Op.Doll, (1 << 8) | (1 << 5)), 2, 2) &&
                received.TryEnqueue(sender, Change(Op.Fall), 2, 2) &&
                !received.TryEnqueue(sender, Change(Op.Flag), 2, 2) &&
                received.TryDequeue(out var first) && first.Change == remove, "incoming body removal was evicted");
        }
        Console.WriteLine("PASS bounded sync queues and overflow handling");

        // Someone who keeps flipping switches must not fill the queue of a slow guest.
        var flipped = new BoundedChangeQueue(64);
        flipped.Enqueue(Change(Op.Take, 900));
        flipped.Enqueue(Change(Op.Drop, 900));
        for (int i = 0; i < 10000; i++)
            Check(flipped.Enqueue(new Change(Op.Flag, (uint)(i % 10), new Pose(0, 0, 0, 0, (byte)(i / 10 & 1)))) != ChangeQueueResult.Overflow,
                "repeated switch changes filled the queue");
        var last = new byte[10];
        Check(flipped.Dequeue().Op == Op.Take && flipped.Dequeue().Op == Op.Drop, "item events keep their order");
        while (flipped.TryDequeue(out var change)) last[change.Id] = change.Data.Flags;
        foreach (var value in last) Check(value == 1, "the last switch position must arrive");
        Console.WriteLine("PASS repeated switch changes collapse to the last one");
    }
}
