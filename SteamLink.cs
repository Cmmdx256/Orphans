using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
namespace Orphans;

// Reliable ordered Steam packets form one duplex TLS stream per lobby member.
// An epoch distinguishes retries (e.g. after a wrong password) from delayed data.
internal sealed class SteamLink : Stream
{
    internal const int Header = 17, Limit = 32768;
    // Room for everything a peer sends while the receiving game stalls.
    const int MaxQueued = 8 * 1024 * 1024, MaxPackets = 8192;
    int queued;
    readonly ulong lobby;
    internal readonly ulong Epoch;
    readonly Func<byte[],bool> send;
    readonly Queue<byte[]> queue = new();
    readonly SemaphoreSlim available = new(0);
    byte[] current;
    int offset;
    bool first;
    volatile bool closed;
    public bool Closed => closed;
    internal SteamLink(ulong lobby, ulong epoch, bool initiator, Func<byte[],bool> send)
    {
        this.lobby = lobby; Epoch = epoch; first = initiator; this.send = send;
    }
    internal bool Receive(ReadOnlySpan<byte> packet)
    {
        if (packet.Length < Header || packet.Length > Header + Limit ||
            BitConverter.ToUInt64(packet) != lobby || BitConverter.ToUInt64(packet.Slice(8)) != Epoch ||
            packet[16] > 2) return false;
        lock (queue)
        {
            if (closed) return false;
            bool full = queue.Count >= MaxPackets || queued + packet.Length - Header > MaxQueued;
            if (packet[16] != 2 && !full)
            {
                if (packet.Length == Header) return false;
                queue.Enqueue(packet.Slice(Header).ToArray());
                queued += packet.Length - Header;
                available.Release();
                return true;
            }
            closed = true;
            available.Release();
            if (packet[16] == 2) return false;
        }
        // Dispose stays silent once closed, so an overflow tells the peer here.
        try { send(Packet(2, default)); } catch { }
        return false;
    }
    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default)
    {
        if (buffer.Length == 0) return 0;
        if (current == null)
        {
            lock (queue) if (closed && queue.Count == 0) return 0;
            await available.WaitAsync(ct).ConfigureAwait(false);
            lock (queue)
            {
                if (!queue.TryDequeue(out current)) return 0;
                queued -= current.Length;
            }
            offset = 0;
        }
        int n = Math.Min(buffer.Length, current.Length - offset);
        current.AsMemory(offset, n).CopyTo(buffer);
        offset += n;
        if (offset == current.Length) current = null;
        return n;
    }
    byte[] Packet(byte kind, ReadOnlySpan<byte> data)
    {
        byte[] packet = new byte[Header + data.Length];
        BitConverter.TryWriteBytes(packet.AsSpan(), lobby);
        BitConverter.TryWriteBytes(packet.AsSpan(8), Epoch);
        packet[16] = kind;
        data.CopyTo(packet.AsSpan(Header));
        return packet;
    }
    public override ValueTask WriteAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default)
    {
        while (!data.IsEmpty)
        {
            ct.ThrowIfCancellationRequested();
            int n = Math.Min(Limit, data.Length);
            if (closed || !send(Packet(first ? (byte)1 : (byte)0, data.Span.Slice(0,n)))) throw new IOException();
            data = data.Slice(n);
            first = false;
        }
        return default;
    }
    protected override void Dispose(bool disposing)
    {
        bool notify;
        lock (queue)
        {
            notify = !closed;
            closed = true;
            if (notify) available.Release();
        }
        if (notify && disposing) try { send(Packet(2, default)); } catch { }
        base.Dispose(disposing);
    }
    public override Task<int> ReadAsync(byte[] b,int i,int n,CancellationToken ct) => ReadAsync(b.AsMemory(i,n),ct).AsTask();
    public override Task WriteAsync(byte[] b,int i,int n,CancellationToken ct) => WriteAsync(b.AsMemory(i,n),ct).AsTask();
    public override int Read(byte[] b,int i,int n) => ReadAsync(b,i,n,CancellationToken.None).GetAwaiter().GetResult();
    public override void Write(byte[] b,int i,int n) => WriteAsync(b,i,n,CancellationToken.None).GetAwaiter().GetResult();
    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override void Flush() {}
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override long Seek(long n,SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long n) => throw new NotSupportedException();
}
