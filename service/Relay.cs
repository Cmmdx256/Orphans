#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

// No client-supplied destination. Pair two outbound sockets by opaque key.
// A relay operator sees network addresses and timings, but not the invitation
// ticket or the inner pinned TLS session.
internal sealed class RelayServer
{
    const int PairedPerSource = 32, PairedTotal = 256;
    sealed record Pair(TcpClient Client, string Source, TaskCompletionSource Done);
    sealed record Registration(string Source, TaskCompletionSource<Pair> Match);
    readonly byte[] tagKey = RandomNumberGenerator.GetBytes(32);
    readonly ConcurrentDictionary<string, Registration> waiting = new();
    readonly Dictionary<string,int> counts = new();
    int paired;
    // Connections not yet heard from, registered rooms, and guests waiting for a room.
    // Guests get room for a full house behind one router.
    readonly Unpaired silent = new(64, 64), rooms = new(4, 64), guests = new(16, 128);

    // When a source has used its share, its oldest connection makes way; when the pool is
    // full, the oldest one of the busiest source does. Cancelling its handler closes it.
    sealed class Unpaired
    {
        readonly int share, limit;
        readonly List<(CancellationTokenSource Cancel, string Source)> list = new();
        internal Unpaired(int share, int limit) { this.share = share; this.limit = limit; }

        internal void Enter(CancellationTokenSource cancel, string source)
        {
            CancellationTokenSource? evicted = null;
            lock (list)
            {
                bool greedy = list.Count(x => x.Source == source) >= share;
                if (greedy || list.Count >= limit)
                {
                    string from = greedy ? source : list.GroupBy(x => x.Source).OrderByDescending(x => x.Count()).First().Key;
                    int oldest = list.FindIndex(x => x.Source == from);
                    evicted = list[oldest].Cancel;
                    list.RemoveAt(oldest);
                }
                list.Add((cancel, source));
            }
            // Its handler may have just ended.
            try { evicted?.Cancel(); } catch (ObjectDisposedException) { }
        }

        internal void Leave(CancellationTokenSource cancel) { lock (list) list.RemoveAll(x => x.Cancel == cancel); }
    }

    // Who a connection counts against: one IPv4 address, or an IPv6 /64, which a single
    // subscriber can fill with as many addresses as it likes.
    internal static string SourceKey(IPAddress ip)
    {
        if (ip.IsIPv4MappedToIPv6) ip = ip.MapToIPv4();
        if (ip.AddressFamily != AddressFamily.InterNetworkV6) return ip.ToString();
        var bytes = ip.GetAddressBytes();
        Array.Clear(bytes, 8, 8);
        return new IPAddress(bytes) + "/64";
    }

    bool Reserve(string host, string guest)
    {
        lock (counts)
        {
            int each = host == guest ? 2 : 1;
            if (paired + 2 > PairedTotal || counts.GetValueOrDefault(host) + each > PairedPerSource ||
                counts.GetValueOrDefault(guest) + each > PairedPerSource) return false;
            counts[host] = counts.GetValueOrDefault(host) + 1;
            counts[guest] = counts.GetValueOrDefault(guest) + 1;
            paired += 2;
            return true;
        }
    }

    void Release(string host, string guest)
    {
        lock (counts)
        {
            if (--counts[host] == 0) counts.Remove(host);
            if (--counts[guest] == 0) counts.Remove(guest);
            paired -= 2;
        }
    }

    internal async Task RunAsync(TcpListener listener, CancellationToken stop)
    {
        while (!stop.IsCancellationRequested)
        {
            TcpClient client;
            string source;
            try
            {
                client = await listener.AcceptTcpClientAsync(stop);
                try { source = SourceKey(((IPEndPoint)client.Client.RemoteEndPoint!).Address); }
                catch (Exception) { client.Dispose(); throw; }
            }
            // A client can abort before or right after it is accepted.
            catch (Exception ex) when (ex is SocketException or ObjectDisposedException or NullReferenceException)
            {
                await Task.Delay(1, stop);
                continue;
            }
            _ = Handle(client, source, stop);
        }
    }
    async Task Handle(TcpClient client, string source, CancellationToken stop)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop);
        try
        {
            silent.Enter(timeout, source);
            timeout.CancelAfter(5000);
            var ct = timeout.Token;
            client.NoDelay = true;
            var wire = client.GetStream();
            var hello = new byte[33];
            await wire.ReadExactlyAsync(hello, ct);
            silent.Leave(timeout);
            if (hello[0] == 3)
            {
                // Only the maker of a room holds the secret behind its invite channel.
                var key = Convert.ToHexString(SHA256.HashData(SHA256.HashData(hello.AsSpan(1)).AsSpan(0, 16)));
                var match = new TaskCompletionSource<Pair>(TaskCreationOptions.RunContinuationsAsynchronously);
                var room = new Registration(source, match);
                rooms.Enter(timeout, source);
                // The same host coming back takes the place of its earlier connection, which may be
                // dead without the relay having noticed.
                while (!waiting.TryAdd(key, room))
                    if (waiting.TryRemove(key, out var earlier)) earlier.Match.TrySetCanceled();
                try
                {
                    await wire.WriteAsync(new byte[] { 1 }, ct);
                    timeout.CancelAfter(55000);
                    using var reg = ct.Register(() => match.TrySetCanceled(ct));
                    var peer = await match.Task;
                    rooms.Leave(timeout);
                    // From here a full waiting list or the wait running out no longer concerns this pair.
                    using var greeting = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    greeting.CancelAfter(5000);
                    var other = peer.Client.GetStream();
                    // The host can tell guests apart by this tag without learning their address.
                    var hail = new byte[9];
                    hail[0] = 2;
                    HMACSHA256.HashData(tagKey, Encoding.ASCII.GetBytes(peer.Source)).AsSpan(0, 8).CopyTo(hail.AsSpan(1));
                    await wire.WriteAsync(hail, greeting.Token);
                    await other.WriteAsync(new byte[] { 2 }, greeting.Token);
                    using var pair = CancellationTokenSource.CreateLinkedTokenSource(stop);
                    var up = Copy(wire, other, pair.Token);
                    var down = Copy(other, wire, pair.Token);
                    await Task.WhenAny(up, down);
                    pair.Cancel();
                    try { await Task.WhenAll(up, down); } catch (OperationCanceledException) { }
                }
                finally
                {
                    match.TrySetCanceled();
                    waiting.TryRemove(new KeyValuePair<string, Registration>(key, room));
                    if (match.Task.IsCompletedSuccessfully)
                    {
                        Release(source, match.Task.Result.Source);
                        match.Task.Result.Done.TrySetResult();
                    }
                }
            }
            else if (hello[0] == 2)
            {
                // A host registers a fresh socket after each match. Allow
                // simultaneously joining guests to wait briefly for it.
                guests.Enter(timeout, source);
                var key = Convert.ToHexString(hello.AsSpan(1));
                var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                while (!ct.IsCancellationRequested)
                {
                    if (waiting.TryGetValue(key, out var room))
                    {
                        // With no place for the pair, the guest leaves and the room keeps waiting.
                        if (!Reserve(room.Source, source)) return;
                        if (waiting.TryRemove(new KeyValuePair<string, Registration>(key, room)) &&
                            room.Match.TrySetResult(new Pair(client, source, done)))
                        {
                            guests.Leave(timeout);
                            // The host task owns this socket until the pair closes.
                            await done.Task.WaitAsync(stop);
                            return;
                        }
                        Release(room.Source, source);
                    }
                    await Task.Delay(75, ct);
                }
            }
        }
        catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException or InvalidOperationException) { }
        finally
        {
            silent.Leave(timeout);
            rooms.Leave(timeout);
            guests.Leave(timeout);
            client.Dispose();
        }
    }
    static async Task Copy(NetworkStream source, NetworkStream dest, CancellationToken ct)
    {
        using var idle = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var buffer = new byte[16384];
        long window = Environment.TickCount64;
        int bytes = 0;
        while (true)
        {
            idle.CancelAfter(30000);
            int count = await source.ReadAsync(buffer, idle.Token);
            if (count == 0) return;
            if (Environment.TickCount64 - window >= 1000) { window = Environment.TickCount64; bytes = 0; }
            if ((bytes += count) > 512 * 1024) return;
            await dest.WriteAsync(buffer.AsMemory(0, count), idle.Token);
        }
    }
}
