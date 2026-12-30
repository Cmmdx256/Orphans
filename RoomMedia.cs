using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
namespace Orphans;

internal sealed partial class Room
{
    internal const int AudioSize = VoiceCodec.Bytes;
    internal readonly record struct Message(int From, string Text, byte[] Audio);
    readonly Queue<Message>[] mail = Enumerable.Range(0, Frame.MaxPlayers + 1).Select(_ => new Queue<Message>()).ToArray();
    long nextChat;
    // Someone typing steadily stays inside the allowance the host gives below.
    internal const int ChatGap = 510;
    const int Inbox = Frame.MaxPlayers;
    // A block holds 60 ms of sound, so speech needs fewer than 17 a second.
    readonly Budget[] voiceBudget = Enumerable.Range(0, Frame.MaxPlayers).Select(_ => new Budget(20, 24)).ToArray();
    // Arrival times bunch up after a stall, so received chat gets an allowance, not a fixed gap.
    readonly Budget[] chatBudget = Enumerable.Range(0, Frame.MaxPlayers).Select(_ => new Budget(2, 4)).ToArray();
    volatile byte rules;
    public bool AllowLateJoin { get; private set; }
    readonly Look[] looks = new Look[Frame.MaxPlayers];
    public void Wear(Look look) { lock (gate) if (Slot >= 0) looks[Slot] = look; }
    public Look Look(int player) { lock (gate) return looks[player]; }
    public bool SharedDay => (rules & 1) != 0;
    public int LockedFov => (rules >> 1 & 15) == 0 ? 0 : 50 + (rules >> 1 & 15) * 5;
    public int VoiceRange => (rules >> 5) * 5;
    public void Configure(bool shared, int fov, int range, bool lateJoin = false)
    {
        if (!Host || locked || fov != 0 && (fov < 55 || fov > 110 || fov % 5 != 0) ||
            range < 0 || range > 35 || range % 5 != 0) throw new ArgumentException();
        AllowLateJoin = lateJoin;
        rules = (byte)((shared ? 1 : 0) | (fov == 0 ? 0 : ((fov - 50) / 5) << 1) | (range / 5 << 5));
    }
    public bool ReceiveMessage(out Message m) { lock (gate) return mail[Inbox].TryDequeue(out m); }
    public bool Say(string text)
    {
        lock (gate)
        {
            long now = Environment.TickCount64;
            if (Slot < 0 || now < nextChat || !Route(new Message(Slot, text, null))) return false;
            nextChat = now + ChatGap;
            return true;
        }
    }
    public void Speak(byte[] block)
    {
        if (block?.Length != AudioSize) throw new ArgumentException();
        lock (gate) if (Slot >= 0) Route(new Message(Slot, null, block));
    }
    internal static bool ChatLetter(char c) => char.IsLetterOrDigit(c) || " .,!?:'_+-/()".Contains(c);
    static string CleanChat(string value) => new string((value ?? "").Where(ChatLetter).Take(48).ToArray()).Trim();

    bool Route(Message m)
    {
        if (m.Audio == null)
        {
            string text = CleanChat(m.Text);
            if (text.Length == 0) return false;
            m = m with { Text = text };
        }
        void Add(int dest)
        {
            var q = mail[dest];
            if (q.Count >= 48)
            {
                if (m.Audio != null) return;
                q.Dequeue();
            }
            q.Enqueue(m);
        }
        if (m.Audio == null || m.From != Slot && Audible(state, m.From, Slot, VoiceRange)) Add(Inbox);
        if (Host)
        {
            for (int i = 1; i < Frame.MaxPlayers; i++)
                if ((roster & (1 << i)) != 0 && i != m.From && (m.Audio == null || Audible(state,m.From,i,VoiceRange))) Add(i);
        }
        else if (m.From == Slot) Add(0);
        return true;
    }

    internal static bool Audible(Frame f, int from, int to, int range)
    {
        if (range == 0 || f.Stage != Phase.Play) return true;
        if (!f.Alive(from) || !f.Alive(to)) return !f.Alive(from) && !f.Alive(to);
        var a=f.Players[from]; var b=f.Players[to];
        float x=a.X-b.X, y=a.Y-b.Y, z=a.Z-b.Z;
        return x*x+y*y+z*z <= range*range;
    }
    void WriteMedia(BinaryWriter w, int dest, bool server)
    {
        if (server) { w.Write(rules); w.Write(AllowLateJoin); }
        Span<byte> look = stackalloc byte[Orphans.Look.Size];
        for (int slot = server ? 0 : Slot; slot < (server ? Frame.MaxPlayers : Slot + 1); slot++)
        {
            looks[slot].Write(look);
            w.Write(look);
        }
        var q = mail[dest];
        int count = Math.Min(q.Count, server ? 24 : 2);
        w.Write((byte)count);
        for (int i=0;i<count;i++)
        {
            var m = q.Dequeue();
            w.Write((byte)m.From);
            if (m.Audio != null) { w.Write((byte)0); w.Write(m.Audio); }
            else
            {
                byte[] bytes = Encoding.UTF8.GetBytes(m.Text);
                w.Write((byte)bytes.Length);
                w.Write(bytes);
            }
        }
    }
    async Task ReadMedia(Stream stream, bool server, int id, CancellationToken ct)
    {
        const int size = Orphans.Look.Size;
        var head = new byte[server ? size + 1 : Frame.MaxPlayers * size + 3];
        await Read(stream,head,ct);
        if (!server)
        {
            if ((head[0] >> 1 & 15) > 12) throw new InvalidDataException();
            rules = head[0];
            AllowLateJoin = head[1] != 0;
            lock (gate) for (int slot=0;slot<Frame.MaxPlayers;slot++)
            {
                if (!Orphans.Look.TryRead(head.AsSpan(slot*size+2,size),out var look)) throw new InvalidDataException();
                if (slot!=id) looks[slot]=look;
            }
        }
        else
        {
            if (!Orphans.Look.TryRead(head.AsSpan(0,size),out var look)) throw new InvalidDataException();
            lock (gate) looks[id]=look;
        }
        int count = head[^1];
        if (count > (server ? 2 : 24)) throw new InvalidDataException();
        for (int i=0;i<count;i++)
        {
            var info = new byte[2];
            await Read(stream,info,ct);
            int from = info[0], n = info[1];
            if (from >= Frame.MaxPlayers || (server ? from != id : from == id) || n > 144) throw new InvalidDataException();
            byte[] data = new byte[n == 0 ? AudioSize : n];
            await Read(stream,data,ct);
            lock (gate) if (state.Has(from) && (n != 0 ? chatBudget[from].TryTake(Environment.TickCount64) :
                !server || voiceBudget[from].TryTake(Environment.TickCount64)))
                Route(n == 0 ? new Message(from,null,data) : new Message(from,Encoding.UTF8.GetString(data),null));
        }
    }
}
