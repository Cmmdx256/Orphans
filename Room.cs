using System;

using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;

using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Threading;
using System.Threading.Tasks;

namespace Orphans;

internal enum Phase : byte { Lobby, Loading, Play, Won, Lost }
internal enum Hit : byte { None, Granny, Spider, Mother, Fall, Explosion, Other, Grandpa }
internal readonly record struct Pose(float X, float Y, float Z, float Yaw, byte Flags)
{
    public const int Size = 11 * sizeof(float) + 16;
    public ulong Held { get; init; }
    public ushort Prompt { get; init; }
    public sbyte Pitch { get; init; }
    public byte HeadHeight { get; init; }
    public float ViewX { get; init; }
    public float ViewY { get; init; }
    public float ViewZ { get; init; }
    public float ViewYaw { get; init; }
    public float ViewPitch { get; init; }
    public float ViewRoll { get; init; }
    public float FieldOfView { get; init; } // Zero means no camera sample yet.
    public byte LightFlags { get; init; }
    public byte LampPower { get; init; }
    public byte FlashPower { get; init; }
    // Bit 7 of the player view byte is independent of lamp and hit bits.
    public const byte MaleModel = 128;
    public bool Male => (LightFlags & MaleModel) != 0;
    public const ushort LobbyReadyMask = 0x8000;
    public bool Ready => (Flags & 1) != 0;
    public bool LobbyReady => (Prompt & LobbyReadyMask) != 0;
    public bool Hidden => (Flags & 2) != 0;
    public bool Low => (Flags & 4) != 0;
    // A bed, coffin or car switches the player object off and shows its own camera.
    public const byte Elsewhere = 16;
    public bool Away => (Flags & Elsewhere) != 0;
    public bool Lying => Away && (Flags & 8) != 0;
    public bool Crawling => !Away && (Flags & 8) != 0;
    public void Write(BinaryWriter w)
    {
        w.Write(X); w.Write(Y); w.Write(Z); w.Write(Yaw); w.Write(Flags); w.Write(HeadHeight); w.Write(Pitch);
        w.Write(ViewX); w.Write(ViewY); w.Write(ViewZ);
        w.Write(ViewYaw); w.Write(ViewPitch); w.Write(ViewRoll); w.Write(FieldOfView);
        w.Write(LightFlags); w.Write(LampPower); w.Write(FlashPower); w.Write(Held); w.Write(Prompt);
    }
    public static Pose Read(BinaryReader r)
    {
        var p = new Pose(r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadSingle(), r.ReadByte())
        {
            HeadHeight = r.ReadByte(), Pitch = r.ReadSByte(),
            ViewX = r.ReadSingle(), ViewY = r.ReadSingle(), ViewZ = r.ReadSingle(),
            ViewYaw = r.ReadSingle(), ViewPitch = r.ReadSingle(), ViewRoll = r.ReadSingle(),
            FieldOfView = r.ReadSingle(),
            LightFlags = r.ReadByte(), LampPower = r.ReadByte(), FlashPower = r.ReadByte(), Held = r.ReadUInt64(), Prompt = r.ReadUInt16()
        };
        if (!(Math.Abs(p.X) <= 160 && Math.Abs(p.Z) <= 160 && Math.Abs(p.Y) <= 120 &&
             Math.Abs(p.Yaw) <= 360 && p.Flags <= 31 && p.Pitch is >= -90 and <= 90)) throw new InvalidDataException();
        if (!(Math.Abs(p.ViewX) <= 160 && Math.Abs(p.ViewZ) <= 160 && Math.Abs(p.ViewY) <= 120 &&
             p.ViewYaw is >= 0 and <= 360 && p.ViewPitch is >= 0 and <= 360 &&
             p.ViewRoll is >= 0 and <= 360 && p.FieldOfView is >= 0 and <= 179)) throw new InvalidDataException();
        return p;
    }
}
internal sealed record Frame(Phase Stage, ushort Active, byte Clip, byte Exit, Pose Enemy, Pose[] Players)
{
    public const int MaxPlayers = 12;
    public const int Size = 40 + Pose.Size * (MaxPlayers + 1);
    public byte Capacity { get; init; } = 4;
    public byte Preview { get; init; }
    public bool Limping { get; init; }
    public bool BenOE { get; init; }
    public bool Clever { get; init; }
    public bool CleverGrandpa { get; init; }
    public bool Grandpa { get; init; }
    public bool NoSewerSpider { get; init; }
    public ushort Escaped { get; init; }
    public uint Routes { get; init; }
    public ushort QuietCar { get; init; }
    public byte ExitFor(int slot) => (byte)((Routes >> (slot * 2)) & 3);
    public bool CarFor(int slot) => (QuietCar & (1 << slot)) != 0;
    public CarState Car { get; init; }
    public ushort Riders => Car.Riders;
    public byte Driver => Car.Driver;
    public byte Setup { get; init; }
    public ushort Out { get; init; }
    public ulong Hits { get; init; }
    public bool CarWithoutGranny { get; init; }
    public bool EnteredHouse { get; init; }
    public Hit HitFor(int slot)
    {
        if ((uint)slot >= MaxPlayers) throw new ArgumentOutOfRangeException(nameof(slot));
        return (Hit)((Hits >> (4 * slot)) & 15);
    }
    public Frame WithHit(int slot, Hit hit)
    {
        if ((uint)slot >= MaxPlayers) throw new ArgumentOutOfRangeException(nameof(slot));
        if (hit > Hit.Grandpa) throw new ArgumentOutOfRangeException(nameof(hit));
        int shift = 4 * slot;
        return this with { Hits = (Hits & ~(15UL << shift)) | ((ulong)hit << shift) };
    }
    public bool Alive(int i) => Has(i) && ((Out | Escaped) & (1 << i)) == 0;
    public bool AllOut => (Active & ~(Out | Escaped)) == 0;
    public static byte Options(int difficulty, int theme, int lamp, bool locks, bool intro)
    {
        if ((uint)difficulty >= 5 || (uint)theme >= 4 || (uint)lamp >= 2) throw new ArgumentOutOfRangeException();
        return (byte)(1 + difficulty + 5 * theme + 20 * lamp + (locks ? 40 : 0) + (intro ? 80 : 0));
    }
    public static int ThemeIndex(byte options)
    {
        if (options is < 1 or > 160) throw new ArgumentOutOfRangeException(nameof(options));
        return (options - 1) / 5 % 4;
    }
    public float ClipTime { get; init; }
    public float ClipSpeed { get; init; }
    public byte Day { get; init; } = 1;
    public static Frame Empty => new(Phase.Lobby, 1, 0, 0, default, new Pose[Frame.MaxPlayers]);
    public bool Has(int i) => (uint)i < MaxPlayers && (Active & (1 << i)) != 0;
    public int Count => System.Numerics.BitOperations.PopCount((uint)Active);
    public byte[] Pack()
    {
        using var ms = new MemoryStream(Size);
        using var w = new BinaryWriter(ms);
        w.Write((byte)Stage); w.Write(Active); w.Write(Clip); w.Write((byte)((Day << 2) | Exit));
        Enemy.Write(w);
        foreach (var p in Players) p.Write(w);
        w.Write(ClipTime); w.Write(ClipSpeed); w.Write(Setup); w.Write(Out); w.Write(Escaped); w.Write(Car.Seats); w.Write(Car.Bits); w.Write(Car.Turn);
        w.Write((byte)((CarWithoutGranny ? 1 : 0) | (EnteredHouse ? 2 : 0) | (NoSewerSpider ? 4 : 0) | (BenOE ? 8 : 0) | (Limping ? 16 : 0) | (Clever ? 32 : 0) | (Grandpa ? 64 : 0) | (CleverGrandpa ? 128 : 0)));
        w.Write(Capacity); w.Write(Preview);
        w.Write(Hits); w.Write(Routes); w.Write(QuietCar);
        return ms.ToArray();
    }
    public static Frame Parse(byte[] data)
    {
        if (data.Length != Size) throw new InvalidDataException();
        using var r = new BinaryReader(new MemoryStream(data));
        var s = (Phase)r.ReadByte();
        ushort a = r.ReadUInt16(); byte d = r.ReadByte(), c = r.ReadByte();
        if (s > Phase.Lost || (a & 1) == 0 || a >= 1 << MaxPlayers || d > 64 || c < 4 || c >= 28)
            throw new InvalidDataException();
        var e = Pose.Read(r);
        var players = new Pose[Frame.MaxPlayers];
        for (int i = 0; i < Frame.MaxPlayers; i++) players[i] = Pose.Read(r);
        float position = r.ReadSingle(), speed = r.ReadSingle();
        if (!(position >= 0 && position <= 1 && Math.Abs(speed) <= 16)) throw new InvalidDataException();
        byte setup = r.ReadByte();
        ushort down = r.ReadUInt16(), escaped = r.ReadUInt16();
        bool seated = CarState.TryRead(r.ReadUInt16(), r.ReadUInt16(), r.ReadByte(), out var car);
        byte flags = r.ReadByte(), capacity = r.ReadByte(), preview = r.ReadByte();
        if (setup > 160 || preview > 160 || capacity is < 1 or > MaxPlayers ||
            a >= (1 << capacity) || (down | escaped) >= 1 << MaxPlayers ||
            (down & escaped) != 0 || !seated) throw new InvalidDataException();
        var frame = new Frame(s, a, d, (byte)(c & 3), e, players)
        {
            Day = (byte)(c >> 2), ClipTime = position, ClipSpeed = speed, Setup = setup,
            CarWithoutGranny = (flags & 1) != 0, EnteredHouse = (flags & 2) != 0, NoSewerSpider = (flags & 4) != 0,
            BenOE = (flags & 8) != 0, Limping = (flags & 16) != 0, Clever = (flags & 32) != 0, Grandpa = (flags & 64) != 0, CleverGrandpa = (flags & 128) != 0,
            Capacity = capacity, Preview = preview, Escaped = escaped, Car = car,
            Out = down, Hits = r.ReadUInt64(), Routes = r.ReadUInt32(), QuietCar = r.ReadUInt16()
        };
        if ((frame.Routes >> 24) != 0 || (frame.QuietCar & ~frame.Escaped) != 0 || (frame.Hits >> 48) != 0)
            throw new InvalidDataException();
        for (int i = 0; i < Frame.MaxPlayers; i++) if (frame.HitFor(i) > Hit.Grandpa) throw new InvalidDataException();
        return frame;
    }
}
internal enum Op : byte { Flag, Active, Clip, Tag, Take, Drop, Used, End, Synced, Position, Counter, DayEnd, Actor, ActorClip, Sensor, Door, Slide, Down, Fall, Doll, Prop, Trap, DoorRepair, EnemyRig, Ride, Strike, Chalk, RequestState, BenOE, Rout, Sound, Grandpa }
internal readonly record struct Change(Op Op, uint Id, Pose Data = default)
{
    public const int Size = 5 + Pose.Size;
    public void Write(BinaryWriter w) { w.Write((byte)Op); w.Write(Id); Data.Write(w); }
    public static Change Read(BinaryReader r)
    {
        var op = (Op)r.ReadByte();
        if (op > Op.Grandpa) throw new InvalidDataException();
        return new(op, r.ReadUInt32(), Pose.Read(r));
    }
}
internal sealed record RoomPlayerStatus(int Slot, string Name, bool Connected, bool Local, bool Ready);
internal sealed record RoomStatus(bool Host, int Slot, string Stage, int Count, int Capacity, string Error, int Port, string Transport, bool Listening, bool Healthy, RoomPlayerStatus[] Players);

internal sealed partial class Room : IDisposable
{
    const int Width = 48, Batch = 40;
    const int MaxPending = 4096, MaxReceived = 8192, MaxReceivedPerSender = 512;
    readonly BoundedChangeQueue[] pending = Enumerable.Range(0, Frame.MaxPlayers).Select(_ => new BoundedChangeQueue(MaxPending)).ToArray();
    readonly ReceivedChangeQueue received = new();
    internal static Action<string> Warning = _ => { };
    static void Warn(string message) => Warning(message);
    readonly string[] names = new string[Frame.MaxPlayers];
    readonly string local;
    public static string Clean(string s) => new string((s ?? "").Where(c => char.IsLetterOrDigit(c) || " ._-".Contains(c)).Take(16).ToArray()).Trim();
    static byte[] Encode(string s) { var bytes = new byte[Width]; System.Text.Encoding.UTF8.GetBytes(Clean(s)).CopyTo(bytes, 0); return bytes; }
    static string Decode(ReadOnlySpan<byte> b) => Clean(System.Text.Encoding.UTF8.GetString(b));
    // Salted with the invite and slow on purpose, so a fake host cannot try guesses cheaply.
    // It therefore runs off the game thread, and the password is dropped once used.
    void DeriveKey(byte[] invite)
    {
        byte[] key;
        try
        {
            key = Rfc2898DeriveBytes.Pbkdf2(System.Text.Encoding.UTF8.GetBytes(password), invite.AsSpan(0, 64).ToArray(),
                210_000, HashAlgorithmName.SHA256, 32);
        }
        finally { password = null; }
        lock (gate)
        {
            if (stop.IsCancellationRequested) System.Array.Clear(key, 0, key.Length);
            stop.Token.ThrowIfCancellationRequested();
            passwordKey = key;
        }
    }
    public Room(string name = "Player") { local = Clean(name); names[0] = local; }
    public string Name(int i) { lock (gate) return string.IsNullOrEmpty(names[i]) ? "P" + (i + 1) : names[i]; }
    public bool Next(out (int player, Change change) entry) { lock (gate) return received.TryDequeue(out entry); }
    public void Send(Change e, int only = -1)
    {
        lock (gate) for (int i = 0; i < Frame.MaxPlayers; i++) if ((Host ? i > 0 && (roster & (1 << i)) != 0 : i == 0) && (only < 0 || i == only))
        {
            if (Host && (awaiting & (1 << i)) != 0) continue;
            var result = pending[i].Enqueue(e);
            if (result == ChangeQueueResult.Overflow)
            {
                Warn("Orphans: critical sync queue overflow for slot " + i);
                if (!Host) Error = "Sync queue full";
                else peers[i]?.Dispose();
            }
        }
    }
    async Task ReceiveExtra(SslStream ssl, bool server, int id, CancellationToken ct)
    {
        if (!server)
        {
            var b = new byte[Frame.MaxPlayers * Width]; await Read(ssl, b, ct);
            lock (gate) for (int i = 0; i < Frame.MaxPlayers; i++) names[i] = Decode(b.AsSpan(i * Width, Width));
        }
        await ReadMedia(ssl,server,id,ct);
        var count = new byte[1]; await Read(ssl, count, ct);
        if (count[0] == 0) return;
        if (count[0] > Batch || state.Stage == Phase.Lobby) throw new InvalidDataException();
        var data = new byte[count[0] * Change.Size]; await Read(ssl, data, ct);
        using var reader = new BinaryReader(new MemoryStream(data));
        var changes = new Change[count[0]];
        for (int i = 0; i < changes.Length; i++) changes[i] = Change.Read(reader);
        if (server)
        {
            // Reading a fast sender later slows it down instead of filling the
            // queues of the other guests.
            long now = Environment.TickCount64;
            int wait = Math.Max(changeBudget[id].Spend(changes.Length, now),
                relayBudget[id].Spend(changes.Count(c => Relayed(c.Op)), now));
            if (wait > 0) await Task.Delay(Math.Min(wait, 5000), ct);
        }
        lock (gate)
        {
            foreach (var change in changes)
            {
                if (server && (leaving & (1 << id)) != 0) continue;
                if (server && (awaiting & (1 << id)) != 0 && change.Op != Op.RequestState) continue;
                // Pose.Read rejects non-finite and out-of-bounds samples before dispatch.
                int source = server ? id : 0;
                if (!received.TryEnqueue(source, change, MaxReceived, server ? MaxReceivedPerSender : int.MaxValue))
                {
                    Warn("Orphans: incoming sync queue overflow from slot " + source);
                    throw new InvalidDataException("Sync queue full");
                }
            }
        }
    }

    const SslProtocols Protocols = SslProtocols.Tls12 | SslProtocols.Tls13;
    readonly object gate = new();
    readonly CancellationTokenSource stop = new();
    readonly Pose[] inputs = new Pose[Frame.MaxPlayers];
    readonly IDisposable[] peers = new IDisposable[Frame.MaxPlayers];
    readonly HashSet<IDisposable> sockets = new();
    ushort roster = 1;
    volatile bool locked;
    // Late joiners who have not played yet; their seat opens again if they leave.
    ushort usedSlots, awaiting, unplayed, leaving;
    public volatile bool JoinedLate;
    public bool Accepting => !locked || AllowLateJoin && state.Stage == Phase.Play &&
        state.Setup != 0 && (usedSlots & ((1 << state.Capacity) - 1)) != ((1 << state.Capacity) - 1);
    internal bool BeginCatchup(int slot)
    {
        lock (gate)
        {
            if (!Host || slot < 1 || slot >= Frame.MaxPlayers || (awaiting & 1 << slot) == 0 ||
                (leaving & 1 << slot) != 0 || !state.Has(slot) || !received.Requested(slot)) return false;
            awaiting &= (ushort)~(1 << slot);
            return true;
        }
    }
    // The normal client sends one message about every 60 ms. These allowances sit
    // above anything it needs and below what another guest's queue can carry.
    readonly Budget[] changeBudget = Enumerable.Range(0, Frame.MaxPlayers).Select(_ => new Budget(400, 1600)).ToArray();
    // The host passes these on to every other guest, where the floods of several senders add up.
    readonly Budget[] relayBudget = Enumerable.Range(0, Frame.MaxPlayers).Select(_ => new Budget(120, 600)).ToArray();
    static bool Relayed(Op op) => op is Op.Flag or Op.Active or Op.Clip or Op.Tag or Op.Counter or
        Op.Take or Op.Drop or Op.Used or Op.Position or Op.Fall or Op.Sound or Op.Chalk or Op.Grandpa;
    readonly Doorway doorway = new(24);
    readonly PasswordGuard passwords = new();
    const byte WrongPassword = 255, TooManyAttempts = 254, Removed = 253;
    const int MaxBanned = 256;
    readonly List<string> banned = new();
    readonly string[] sources = new string[Frame.MaxPlayers];
    // Loopback is shared by everyone on this computer, so it cannot name one player.
    static bool Bannable(string source) => !string.IsNullOrEmpty(source) &&
        !(IPAddress.TryParse(source, out var ip) && IPAddress.IsLoopback(ip));
    static string Source(TcpClient tcp)
    {
        try { return (tcp.Client?.RemoteEndPoint as IPEndPoint)?.Address.ToString() ?? ""; }
        catch (SocketException) { return ""; }
        catch (ObjectDisposedException) { return ""; }
    }
    // How the chalk lettering draws a name: two names are the same if they look the same.
    internal static string Shown(string name)
    {
        var drawn = new System.Text.StringBuilder(name.Length);
        foreach (char letter in name)
        {
            char c = letter is '\u0131' or '\u0130' ? 'I' : char.ToUpperInvariant(letter);
            if (c is not (>= 'A' and <= 'Z' or >= '0' and <= '9' or 'Ç' or 'Ğ' or 'Ö' or 'Ş' or 'Ü' or ' ' or '.' or '_' or '-')) c = '?';
            if (c != ' ' || drawn.Length == 0 || drawn[^1] != ' ') drawn.Append(c);
        }
        return drawn.ToString();
    }
    string UniqueName(string wanted, int slot)
    {
        string name = wanted.Length == 0 ? "P" + (slot + 1) : wanted;
        for (int n = 2; ; n++)
        {
            bool taken = false;
            for (int i = 0; i < Frame.MaxPlayers; i++)
                taken |= i != slot && (roster & (1 << i)) != 0 && Shown(Name(i)) == Shown(name);
            if (!taken) return name;
            string suffix = " " + n, stem = wanted.Length == 0 ? "P" + (slot + 1) : wanted;
            name = stem[..Math.Min(stem.Length, 16 - suffix.Length)].TrimEnd() + suffix;
        }
    }
    // Seconds since someone took a seat without getting into the house.
    readonly long[] seated = new long[Frame.MaxPlayers];
    public float Waiting(int slot)
    {
        lock (gate) return (unplayed & (1 << slot)) == 0 ? 0 : (Environment.TickCount64 - seated[slot]) / 1000f;
    }
    internal static int RelayRetry = 1000;
    // The host sends a player out of the room. A ban lasts as long as the room. The player
    // gets one last frame without its own seat, which is how it learns why.
    public bool Remove(int slot, bool ban = true, string name = null)
    {
        IDisposable link;
        lock (gate)
        {
            if (!Host || slot < 1 || slot >= Frame.MaxPlayers || peers[slot] == null ||
                (leaving & (1 << slot)) != 0 || name != null && Name(slot) != name) return false;
            link = peers[slot];
            leaving |= (ushort)(1 << slot);
            if (ban && Bannable(sources[slot]) && !banned.Contains(sources[slot]))
            {
                if (banned.Count >= MaxBanned) banned.RemoveAt(0);
                banned.Add(sources[slot]);
            }
        }
        // A connection that does not take that frame is cut anyway.
        _ = Task.Delay(1000).ContinueWith(_ => link.Dispose(), TaskScheduler.Default);
        return true;
    }
    TcpListener listener;
    int listenerPort;
    volatile bool listenerActive, relayLost;
    X509Certificate2 certificate;
    byte[] ticket;
    string password;
    byte[] passwordKey;
    volatile Frame state = Frame.Empty;
    public Frame State => state;
    public volatile int Slot = -1;
    public volatile string Error;
    public volatile string Invite;
    public bool Host => Slot == 0;

    public RoomStatus GetStatus()
    {
        lock (gate)
        {
            bool listening = listener != null && listenerActive;
            int port = listening ? listenerPort : 0;
            string transport = Steam ? "Steam" : listenAddress == null ? "None" : listenAddress.Equals(IPAddress.None) ? "Relay" :
                listenAddress.Equals(IPAddress.Loopback) ? "Local" : "Direct";
            var players = new System.Collections.Generic.List<RoomPlayerStatus>();
            for (int i = 0; i < Frame.MaxPlayers; i++)
                if ((roster & (1 << i)) != 0)
                {
                    bool ready = state.Stage == Phase.Lobby ? IsReady(state, i) : state.Players[i].Ready;
                    players.Add(new RoomPlayerStatus(i, string.IsNullOrEmpty(names[i]) ? "P" + (i + 1) : names[i], true, i == Slot, ready));
                }
            bool healthy = Error == null && Slot >= 0 && !stop.IsCancellationRequested && !relayLost && (listener == null || listening);
            return new RoomStatus(Host, Slot, state.Stage.ToString(), state.Count, state.Capacity, Error, port, transport,
                listening, healthy, players.ToArray());
        }
    }

    static string Relay => FileConfig.Read("relay.txt");
    internal static bool RelayEndpoint(string text, out Uri uri)
    {
        uri = null;
        return !string.IsNullOrEmpty(text) && text.Length < 260 &&
            Uri.TryCreate("tcp://" + text, UriKind.Absolute, out uri) &&
            uri.HostNameType is UriHostNameType.Dns or UriHostNameType.IPv4 or UriHostNameType.IPv6 &&
            uri.Port is >= 1024 and <= 65535 && uri.AbsolutePath == "/" &&
            uri.UserInfo == "" && uri.Query == "" && uri.Fragment == "";
    }
    public static IPAddress[] Adapters() => RelayEndpoint(Relay, out _)
        ? new[] { IPAddress.None, IPAddress.Loopback, IPAddress.Any }
        : new[] { IPAddress.Loopback, IPAddress.Any };
    Uri endpoint;
    IPAddress listenAddress;
    string directHost;
    int directPort;
    byte[] channel, secret;
    // The invite channel is a hash of the host's secret, so only the host can register
    // it with the relay. The certificate pin and ticket never reach the relay.
    // The host gets a source for the paired guest; a guest gets null.
    async Task<string> Rendezvous(TcpClient tcp, bool server, CancellationToken token)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
        timeout.CancelAfter(8000);
        var ct = timeout.Token;
        await tcp.ConnectAsync(endpoint.DnsSafeHost, endpoint.Port, ct);
        tcp.NoDelay = true;
        var wire = tcp.GetStream();
        var hello = new byte[33];
        hello[0] = server ? (byte)3 : (byte)2;
        (server ? secret : SHA256.HashData(channel)).CopyTo(hello, 1);
        await wire.WriteAsync(hello, ct);
        byte[] ack = new byte[1];
        if (server)
        {
            await Read(wire, ack, ct);
            if (ack[0] != 1) throw new IOException();
            Invite = invitation;
            // It answers. That nobody comes before the registration runs out is no failure.
            relayTries = 0;
            relayLost = false;
            timeout.CancelAfter(65000);
        }
        await Read(wire, ack, ct);
        if (ack[0] != 2) throw new IOException();
        if (!server) return null;
        var tag = new byte[8];
        await Read(wire, tag, ct);
        return "relay:" + Convert.ToHexString(tag);
    }
    string invitation;
    int relayTries;
    public bool Steam { get; private set; }
    public void Create(IPAddress ip, int capacity = 4, bool noSewerSpider = false, string password = null, bool steam = false)
    {
        if (capacity is < 1 or > Frame.MaxPlayers || Slot >= 0) throw new ArgumentException();
        this.password = string.IsNullOrEmpty(password) ? null : password;
        Steam = steam;
        if (steam) channel = new byte[16];
        else if (IPAddress.None.Equals(ip))
        {
            if (!RelayEndpoint(Relay, out endpoint)) throw new InvalidOperationException("Relay unavailable");
            secret = RandomNumberGenerator.GetBytes(32);
            channel = SHA256.HashData(secret).AsSpan(0, 16).ToArray();
            listenAddress = IPAddress.None;
        }
        else
        {
            listenAddress = ip;
            if (!IPAddress.Loopback.Equals(ip) && !IPAddress.Any.Equals(ip)) throw new ArgumentException();
            channel = new byte[16];
            listener = new TcpListener(ip, IPAddress.Any.Equals(ip) ? DirectAddress.HostPort : DirectAddress.DefaultPort);
            listener.ExclusiveAddressUse = true;
            listener.Start(24);
            listenerPort = ((IPEndPoint)listener.LocalEndpoint).Port;
            listenerActive = true;
        }
        state = Frame.Empty with { Capacity = (byte)capacity, NoSewerSpider = noSewerSpider };
        Slot = 0;
        _ = Task.Run(Serve);
    }
    async Task Serve()
    {
        try
        {
            using var key = RSA.Create(2048);
            var req = new CertificateRequest("CN=orphans.local", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
            using var temp = req.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));
#if NET10_0_OR_GREATER
            using var cert = X509CertificateLoader.LoadPkcs12(temp.Export(X509ContentType.Pfx), (string)null, X509KeyStorageFlags.UserKeySet);
#else
            using var cert = new X509Certificate2(temp.Export(X509ContentType.Pfx), (string)null, X509KeyStorageFlags.UserKeySet);
#endif
            certificate = cert;
            ticket = RandomNumberGenerator.GetBytes(16);
            var token = channel.Concat(cert.GetCertHash(HashAlgorithmName.SHA256)).Concat(ticket).ToArray();
            string prefix = InviteText.Prefix;
            if (password != null)
            {
                DeriveKey(token);
                token = token.Concat(new byte[] { 1 }).ToArray();
                prefix = InviteText.PasswordPrefix;
            }
            invitation = prefix + Convert.ToBase64String(token);
            if (listener != null || Steam) Invite = invitation;
            if (Steam)
            {
                await Task.Delay(Timeout.Infinite, stop.Token);
                return;
            }
            int failures = 0;
            while (!stop.IsCancellationRequested)
            {
                TcpClient tcp;
                string source;
                if (listener != null)
                {
                    try { tcp = await listener.AcceptTcpClientAsync(stop.Token); }
                    // The other side can abort before it is accepted. That must not end the room.
                    catch (SocketException) when (!stop.IsCancellationRequested && ++failures < 1000)
                    {
                        await Task.Delay(failures < 100 ? 1 : 50, stop.Token);
                        continue;
                    }
                    failures = 0;
                    source = Source(tcp);
                }
                else
                {
                    if (!Accepting)
                    {
                        await Task.Delay(250, stop.Token);
                        continue;
                    }
                    tcp = new TcpClient();
                    try { source = await Rendezvous(tcp, true, stop.Token); }
                    catch (Exception) when (!stop.IsCancellationRequested)
                    {
                        tcp.Dispose();
                        if (++relayTries >= 4 && Invite == null) throw;
                        relayLost = relayTries >= 4;
                        await Task.Delay(RelayRetry, stop.Token);
                        continue;
                    }
                    catch { tcp.Dispose(); throw; }
                }
                IDisposable evicted;
                lock (gate)
                {
                    if (!Accepting || stop.IsCancellationRequested)
                    {
                        tcp.Dispose(); continue;
                    }
                    sockets.Add(tcp);
                    evicted = doorway.Enter(tcp, source);
                }
                evicted?.Dispose();
                _ = Task.Run(() => Exchange(tcp, null, null, source));
            }
        }
        catch (Exception e) { Fail(endpoint == null ? "Cannot open room" : "Relay unavailable", e); }
    }
    internal void AcceptSteam(Stream link, string source = "steam")
    {
        IDisposable evicted;
        lock (gate)
        {
            if (!Steam || !Host || Invite == null || !Accepting || stop.IsCancellationRequested)
            { link.Dispose(); return; }
            sockets.Add(link);
            evicted = doorway.Enter(link, source);
        }
        evicted?.Dispose();
        _ = Task.Run(() => Exchange(null, null, link, source));
    }
    public void Join(string code, string host = null, int port = 0, string relayAddress = null, string password = null, Stream steam = null)
    {
        if (code == null || code.Length > 128 || !InviteText.Decode(code.Trim(), out var raw) || Slot >= 0)
            throw new FormatException();
        bool passwordInvite = InviteText.RequiresPassword(raw);
        if (passwordInvite && string.IsNullOrEmpty(password)) { Error = "Password required"; return; }
        if (!passwordInvite && !string.IsNullOrEmpty(password)) { Error = "Invite does not require a password"; return; }
        this.password = passwordInvite ? password : null;
        channel = raw.AsSpan(0, 16).ToArray();
        if (steam != null)
        {
            if (host != null || relayAddress != null || channel.Any(x => x != 0)) throw new FormatException();
            Steam = true;
            lock (gate) sockets.Add(steam);
            _ = Task.Run(() => Exchange(null, raw, steam));
            return;
        }
        if (host != null)
        {
            if (channel.Any(x => x != 0) || port is < 1 or > 65535) throw new FormatException();
            directHost = host;
            directPort = port;
        }
        if (relayAddress != null && !channel.Any(x => x != 0)) throw new FormatException();
        if (channel.Any(x => x != 0) && !RelayEndpoint(relayAddress ?? Relay, out endpoint))
        {
            Error = "Relay unavailable";
            return;
        }
        var tcp = new TcpClient();
        lock (gate) sockets.Add(tcp);
        _ = Task.Run(() => Exchange(tcp, raw));
    }
    static async Task Read(Stream ssl, byte[] data, CancellationToken ct)
    {
        for (int pos = 0; pos < data.Length;)
        {
            int n = await ssl.ReadAsync(data.AsMemory(pos), ct);
            if (n == 0) throw new EndOfStreamException();
            pos += n;
        }
    }
    async Task Exchange(TcpClient tcp, byte[] raw, Stream steam = null, string source = "")
    {
        IDisposable link = (IDisposable)steam ?? tcp;
        int id = -1;
        bool server = raw == null;
        try
        {
            // Before the deadline starts, so the connection keeps all of its time.
            if (!server && password != null) DeriveKey(raw);
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(stop.Token);
            timeout.CancelAfter(10000);
            var ct = timeout.Token;
            if (!server && steam == null)
            {
                if (directHost != null) await tcp.ConnectAsync(directHost, directPort, ct);
                else if (endpoint == null) await tcp.ConnectAsync(IPAddress.Loopback, DirectAddress.DefaultPort, ct);
                else await Rendezvous(tcp, false, ct);
            }
            if (tcp != null) tcp.NoDelay = true;
            using var ssl = new SslStream(steam ?? tcp.GetStream(), false, server ? null :
                (_, cert, _, _) => cert != null && CryptographicOperations.FixedTimeEquals(
                    cert.GetCertHash(HashAlgorithmName.SHA256), raw.AsSpan(16, 32)));
            if (server)
            {
                await ssl.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                {
                    ServerCertificate = certificate,
                    EnabledSslProtocols = Protocols
                }, ct);
                byte[] auth = new byte[16];
                await Read(ssl, auth, ct);
                if (!CryptographicOperations.FixedTimeEquals(auth, ticket)) return;
                byte[] alias = new byte[Width]; await Read(ssl, alias, ct);
                string who = Decode(alias);
                if (passwordKey != null)
                {
                    byte[] challenge = RandomNumberGenerator.GetBytes(16);
                    await ssl.WriteAsync(challenge, ct);
                    byte[] response = new byte[32];
                    await Read(ssl, response, ct);
                    byte refusal = 0;
                    lock (gate)
                    {
                        stop.Token.ThrowIfCancellationRequested();
                        long now = Environment.TickCount64;
                        using var hmac = new HMACSHA256(passwordKey);
                        if (banned.Contains(source)) refusal = Removed;
                        else if (passwords.Blocked(source, now)) refusal = TooManyAttempts;
                        else if (CryptographicOperations.FixedTimeEquals(hmac.ComputeHash(challenge), response)) passwords.Succeeded(source);
                        else { passwords.Failed(source, now); refusal = WrongPassword; }
                    }
                    if (refusal != 0)
                    {
                        await ssl.WriteAsync(new byte[] { refusal }, ct);
                        return;
                    }
                }
                bool removed;
                lock (gate)
                {
                    // Only a caller that showed the ticket learns that it was removed.
                    removed = banned.Contains(source);
                    if (!removed && Accepting)
                        for (int i = 1; i < state.Capacity; i++)
                            if (((locked ? usedSlots : roster) & (1 << i)) == 0) { id = i; break; }
                    if (id > 0)
                    {
                        received.Clear(id);
                        if (locked)
                        {
                            usedSlots |= (ushort)(1 << id);
                            awaiting |= (ushort)(1 << id);
                            unplayed |= (ushort)(1 << id);
                            seated[id] = Environment.TickCount64;
                        }
                        doorway.Leave(link);
                        changeBudget[id] = new Budget(400, 1600); relayBudget[id] = new Budget(120, 600); voiceBudget[id] = new Budget(20, 24);
                        peers[id] = link; sources[id] = source; names[id] = UniqueName(who, id); roster |= (ushort)(1 << id);
                        state = state with { Active = roster };
                    }
                }
                // Zero is never assigned to a guest. Older clients already reject it.
                await ssl.WriteAsync(new byte[] { removed ? Removed : id < 0 ? (byte)0 : (byte)id }, ct);
                if (id < 0) return;
            }
            else
            {
                await ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions
                {
                    TargetHost = "orphans.local",
                    EnabledSslProtocols = Protocols
                }, ct);
                await ssl.WriteAsync(raw.AsMemory(48, 16), ct);
                await ssl.WriteAsync(Encode(local), ct);
                if (passwordKey != null)
                {
                    byte[] challenge = new byte[16];
                    await Read(ssl, challenge, ct);
                    using var hmac = new HMACSHA256(passwordKey);
                    await ssl.WriteAsync(hmac.ComputeHash(challenge), ct);
                }
                var ack = new byte[1]; await Read(ssl, ack, ct);
                if (ack[0] == WrongPassword) { Error = "Invalid password"; return; }
                if (ack[0] == TooManyAttempts) { Error = "Too many attempts"; return; }
                if (ack[0] == 0) { Error = "Room full"; return; }
                if (ack[0] == Removed) { Error = "Removed from the room"; return; }
                if (ack[0] < 1 || ack[0] >= Frame.MaxPlayers) throw new InvalidDataException();
                Slot = id = ack[0];
            }
            bool firstFrame = true;
            var incoming = new byte[server ? Pose.Size : Frame.Size];
            using var duplex = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var send = Pump(ssl, server, server ? id : 0, duplex.Token);
            try
            {
                while (!send.IsCompleted)
                {
                    timeout.CancelAfter(15000);
                    await Read(ssl, incoming, ct);
                    if (server)
                    {
                        using var reader = new BinaryReader(new MemoryStream(incoming));
                        var pose = Pose.Read(reader);
                        lock (gate)
                        {
                            if (((awaiting | leaving) & (1 << id)) == 0)
                            {
                                inputs[id] = pose;
                                if (pose.Ready) unplayed &= (ushort)~(1 << id);
                            }
                            if (Host && state.Stage == Phase.Lobby) state = state with { Players = (Pose[])inputs.Clone() };
                        }
                    }
                    else
                    {
                        var f = Frame.Parse(incoming);
                        if (!f.Has(id)) { Error = "Removed from the room"; return; }
                        if (f.Stage < state.Stage && !(state.Stage == Phase.Loading && state.Setup == 0 && f.Stage == Phase.Lobby) || f.Day < state.Day ||
                            f.Day > state.Day + 1 && !(firstFrame && f.Stage == Phase.Play)) throw new InvalidDataException();
                        if (firstFrame) JoinedLate = f.Stage == Phase.Play;
                        firstFrame = false;
                        state = f;
                    }
                    await ReceiveExtra(ssl, server, id, ct); await Task.Delay(15, ct);
                }
            }
            finally { duplex.Cancel(); try { await send; } catch { } }
            throw new IOException();
        }
        catch (Exception e)
        {
            if (!server) Fail(id >= 0 ? "Room closed" : e switch
            {
                AuthenticationException => "Invite expired",
                OperationCanceledException => "Connection timed out",
                SocketException when endpoint != null => "Relay unavailable",
                SocketException { SocketErrorCode: SocketError.ConnectionRefused } => "No room there",
                SocketException => "Host unreachable",
                EndOfStreamException when endpoint != null => "Relay room unavailable",
                _ => "Connection failed"
            }, e);
        }
        finally
        {
            lock (gate)
            {
                sockets.Remove(link);
                doorway.Leave(link);
                if (server && id > 0)
                {
                    peers[id] = null; inputs[id] = default; names[id] = ""; pending[id].Clear();
                    mail[id].Clear(); chatBudget[id] = new Budget(2, 4); looks[id] = default;
                    foreach (var q in mail)
                        for (int n = q.Count; n > 0; n--) { var m = q.Dequeue(); if (m.From != id) q.Enqueue(m); }
                    roster &= (ushort)~(1 << id);
                    // Only reusable seats lose their backlog. Keep a player's last releases in order.
                    if (!locked || (unplayed & (1 << id)) != 0)
                    {
                        received.Clear(id);
                        usedSlots &= (ushort)~(1 << id);
                    }
                    awaiting &= (ushort)~(1 << id);
                    unplayed &= (ushort)~(1 << id);
                    leaving &= (ushort)~(1 << id);
                    sources[id] = null;
                    state = state with { Active = roster,
                        Players = state.Stage == Phase.Lobby ? (Pose[])inputs.Clone() : state.Players };
                }
            }
            link.Dispose();
        }
    }
    async Task Pump(SslStream ssl, bool server, int dest, CancellationToken ct)
    {
        while (true)
        {
            byte[] packet;
            bool last = false;
            if (server)
            {
                lock (gate) last = (leaving & (1 << dest)) != 0;
                var f = state;
                packet = (last ? f with { Active = (ushort)(f.Active & ~(1 << dest)) } : f).Pack();
            }
            else
            {
                using var ms = new MemoryStream(Pose.Size);
                using var w = new BinaryWriter(ms);
                lock (gate) inputs[0].Write(w);
                packet = ms.ToArray();
            }
            using var msg = new MemoryStream();
            using var writer = new BinaryWriter(msg);
            writer.Write(packet);
            lock (gate)
            {
                if (server) foreach (var name in names) writer.Write(Encode(name));
                WriteMedia(writer,dest,server);
                var q = pending[dest];
                int size = server && packet[0] == 0 ? 0 : Math.Min(Batch, q.Count);
                writer.Write((byte)size);
                for (int j = 0; j < size; j++) q.Dequeue().Write(writer);
            }
            await ssl.WriteAsync(msg.ToArray(), ct);
            if (last) { await ssl.FlushAsync(ct); await ssl.ShutdownAsync(); return; }
            await Task.Delay(60, ct);
        }
    }
    public void SetLocal(Pose p)
    {
        lock (gate)
        {
            inputs[0] = p;
            if (Host && state.Stage == Phase.Lobby) state = state with { Players = (Pose[])inputs.Clone() };
        }
    }
    public bool LocalReady { get { lock (gate) return inputs[0].LobbyReady; } }
    public bool IsReady(Frame snapshot, int slot)
    {
        if (!snapshot.Has(slot)) return false;
        if (slot == 0) return true;
        if (slot == Slot) return LocalReady;
        return snapshot.Players[slot].LobbyReady;
    }
    public int ReadyCount
    {
        get
        {
            var snapshot = state;
            int count = 0;
            for (int i = 0; i < Frame.MaxPlayers; i++)
                if (IsReady(snapshot, i)) count++;
            return count;
        }
    }
    public void SetLobbyReady(bool ready)
    {
        lock (gate)
        {
            ushort prompt = ready ? (ushort)(inputs[0].Prompt | Pose.LobbyReadyMask) :
                (ushort)(inputs[0].Prompt & ~Pose.LobbyReadyMask);
            inputs[0] = inputs[0] with { Prompt = prompt };
            if (Host && state.Stage == Phase.Lobby) state = state with { Players = (Pose[])inputs.Clone() };
        }
    }
    public Pose[] Snapshot() { lock (gate) return (Pose[])inputs.Clone(); }
    public bool StartReady()
    {
        lock (gate)
        {
            if (!Host || locked || Invite == null && state.Capacity > 1) return false;
            if (state.Capacity > 1)
                for (int i = 1; i < state.Capacity; i++)
                    if ((roster & (1 << i)) != 0 && !inputs[i].LobbyReady) return false;
            return Start();
        }
    }
    public bool Start()
    {
        lock (gate)
        {
            if (!Host || locked || Invite == null && state.Capacity > 1) return false;
            usedSlots = roster;
            unplayed = (ushort)(roster & ~1);
            Array.Fill(seated, Environment.TickCount64);
            locked = true;
            state = state with { Stage = Phase.Loading, Active = roster };
            return true;
        }
    }
    public bool CancelSetup()
    {
        lock (gate)
        {
            if (!Host || state.Stage != Phase.Loading || state.Setup != 0) return false;
            locked = false;
            state = state with { Stage = Phase.Lobby, Preview = 0 };
            return true;
        }
    }
    public void Publish(Frame f)
    {
        lock (gate)
        {
            if (!Host) throw new InvalidOperationException();
            state = f with { Active = roster, Capacity = state.Capacity, NoSewerSpider = state.NoSewerSpider };
        }
    }
    void Fail(string reason, Exception e)
    {
        listenerActive = false;
        if (!stop.IsCancellationRequested) Error = reason + " (" + e.GetType().Name + ")";
    }
    public void Dispose()
    {
        listenerActive = false;
        // Cancel first: a handshake in progress must never see the cleared key.
        stop.Cancel();
        lock (gate)
        {
            if (passwordKey != null) System.Array.Clear(passwordKey, 0, passwordKey.Length);
        }
        listener?.Stop();
        IDisposable[] all;
        lock (gate) all = sockets.ToArray();
        foreach (var c in all) c.Dispose();
    }
}

internal static class FileConfig
{
    static string FilePath(string name)
    {
        string directory = Path.GetDirectoryName(typeof(Room).Assembly.Location);
        return Path.Combine(string.IsNullOrEmpty(directory) ? AppContext.BaseDirectory : directory, name);
    }

    public static string Read(string name)
    {
        try
        {
            string file = FilePath(name);
            if (new FileInfo(file) is { Exists: true, Length: < 512 }) return File.ReadAllText(file).Trim();
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        return "";
    }

    public static bool TryWrite(string name, string value)
    {
        try
        {
            File.WriteAllText(FilePath(name), value + Environment.NewLine);
            return true;
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }
}

// Writes the settings once, a moment after the last change. A file that is in use is tried again.
internal sealed class SaveLater
{
    readonly Action write;
    float due = -1;
    public SaveLater(Action write) => this.write = write;
    public void Changed(float now) => due = now + 1;
    public void Tick(float now, bool closing = false)
    {
        if (due < 0 || !closing && now < due) return;
        due = -1;
        try { write(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { due = now + 5; }
    }
}

internal static class ServiceAddress
{
    public const int DefaultPort = 38642;

    public static bool TryNormalize(string text, out string address)
    {
        address = "";
        if (string.IsNullOrWhiteSpace(text)) return false;
        string value = text.Trim();
        if (value.StartsWith("tcp://", StringComparison.OrdinalIgnoreCase)) value = value.Substring(6);
        if (value.Length == 0 || value.Length >= 260 || value.Any(char.IsWhiteSpace) ||
            value.IndexOfAny(new[] { '/', '\\', '@', '#', '?', '%' }) >= 0) return false;

        if (IPAddress.TryParse(value, out var ip) && ip.AddressFamily == AddressFamily.InterNetworkV6)
            value = "[" + ip + "]:" + DefaultPort;
        else if (value.EndsWith("]", StringComparison.Ordinal) || !value.Contains(':'))
            value += ":" + DefaultPort;

        if (!Room.RelayEndpoint(value, out var uri)) return false;
        address = uri.Host + ":" + uri.Port;
        return true;
    }
}

internal static class DirectAddress
{
    public const int DefaultPort = 38641;
    public static bool TryPort(string text, out int port) =>
        int.TryParse(text, out port) && port is >= 1 and <= 65535;
    public static int HostPort => TryPort(FileConfig.Read("direct-port.txt"), out int port) ? port : DefaultPort;

    public static bool TryParse(string text, out string host, out int port)
    {
        host = "";
        port = DefaultPort;
        if (string.IsNullOrWhiteSpace(text)) return false;
        string value = text.Trim();
        if (value.StartsWith("tcp://", StringComparison.OrdinalIgnoreCase)) value = value.Substring(6);
        if (value.Length == 0 || value.Length >= 260 || value.Any(char.IsWhiteSpace) ||
            value.IndexOfAny(new[] { '/', '\\', '@', '#', '?', '%' }) >= 0) return false;
        if (value.EndsWith(":", StringComparison.Ordinal) ||
            !Uri.TryCreate("tcp://" + value, UriKind.Absolute, out var uri) ||
            uri.HostNameType is not (UriHostNameType.Dns or UriHostNameType.IPv4) ||
            uri.UserInfo != "" || uri.Query != "" || uri.Fragment != "" || uri.AbsolutePath != "/") return false;
        if (uri.Port != -1) port = uri.Port;
        if (port is < 1 or > 65535) return false;
        host = uri.DnsSafeHost.Trim('[', ']');
        return host.Length > 0;
    }
}
