using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Orphans;

// Hostile guests and strangers against the real room, relay and Steam link, all on loopback.
internal static class SecurityTests
{
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }

    static async Task Wait(string what, Func<bool> condition, int seconds = 10)
    {
        for (int i = 0; i < seconds * 40; i++) { if (condition()) return; await Task.Delay(25); }
        throw new TimeoutException(what);
    }

    static int Port(TcpListener listener) => ((IPEndPoint)listener.LocalEndpoint).Port;

    static async Task<string> Invite(Room host)
    {
        await Wait("security invite", () => host.Invite != null);
        return host.Invite;
    }

    static ulong epochs;

    // A guest on a simulated Steam connection from the given account.
    static async Task<Room> SteamGuest(Room host, string source, string password)
    {
        ulong epoch = ++epochs;
        SteamLink far = null;
        var near = new SteamLink(1, epoch, true, b => far.Receive(b));
        far = new SteamLink(1, epoch, false, b => near.Receive(b));
        host.AcceptSteam(far, source);
        var guest = new Room("guest");
        guest.Join(host.Invite, password: password, steam: near);
        await Wait("answer for " + source, () => guest.Slot > 0 || guest.Error != null);
        return guest;
    }

    static async Task RemovedPlayers()
    {
        foreach (string password in new[] { null, "secret" })
        {
            using var host = new Room("host");
            host.Create(IPAddress.Loopback, 2, password: password, steam: true);
            await Invite(host);
            var guests = new List<Room>();
            async Task<Room> Enter(string source)
            {
                var guest = await SteamGuest(host, source, password);
                guests.Add(guest);
                return guest;
            }
            async Task Kick(Room guest, bool ban)
            {
                int slot = guest.Slot;
                Check(host.Remove(slot, ban), "remove refused");
                await Wait("removed guest leaves", () => !host.State.Has(slot) && guest.Error != null);
                Check(guest.Error == "Removed from the room", "a removed guest was told: " + guest.Error);
            }
            try
            {
                Check(!host.Remove(0) && !host.Remove(1) && !host.Remove(Frame.MaxPlayers), "removed nobody");
                var asked = await Enter("1000");
                Check(!host.Remove(asked.Slot, name: "somebody else") && host.State.Has(asked.Slot), "removed another player in the seat");
                await Kick(asked, false);
                var first = await Enter("1001");
                Check(first.Slot == 1 && !first.Remove(1), "only the host removes");
                await Kick(first, true);
                var back = await Enter("1001");
                Check(back.Error == "Removed from the room", "banned account was answered: " + (back.Error ?? "joined"));
                var other = await Enter("1002");
                Check(other.Error == null, "another account: " + other.Error);
                await Kick(other, false);
                var again = await Enter("1002");
                Check(again.Error == null, "a plain removal must not ban: " + again.Error);
                await Kick(again, false);
                foreach (string source in new[] { "", "127.0.0.1", "::1" })
                {
                    var local = await Enter(source);
                    Check(local.Error == null, "local join: " + local.Error);
                    await Kick(local, true);
                    var returns = await Enter(source);
                    Check(returns.Error == null, "'" + source + "' must not be banned: " + returns.Error);
                    await Kick(returns, false);
                }
            }
            finally { foreach (var guest in guests) guest.Dispose(); }
        }
        Console.WriteLine("PASS a removed Steam player stays out, with and without a password");
    }

    static async Task UnplayedSeats()
    {
        using var host = new Room("host");
        host.Create(IPAddress.Loopback, 2);
        host.Configure(false, 0, 0, true);
        await Wait("seat invite", () => host.Invite != null || host.Error != null);
        Check(host.Error == null, "seat invite: " + host.Error);
        Check(host.Start(), "seat start");
        host.Publish(host.State with { Stage = Phase.Play, Setup = 91, Day = 1, EnteredHouse = true });

        async Task<Room> Late()
        {
            var guest = new Room("late");
            guest.Join(host.Invite);
            await Wait("late join", () => guest.JoinedLate);
            Check(!host.Next(out _) && !host.BeginCatchup(guest.Slot), "the previous occupant opened catch-up");
            guest.Send(new Change(Op.RequestState, 0));
            await Wait("state request", () => host.Next(out var e) && e.change.Op == Op.RequestState);
            Check(host.BeginCatchup(guest.Slot), "catch-up");
            return guest;
        }
        async Task Leave(Room guest)
        {
            guest.Dispose();
            await Wait("late leave", () => host.State.Count == 1);
        }

        using (var pending = new Room("pending"))
        {
            pending.Join(host.Invite);
            await Wait("pending join", () => pending.JoinedLate);
            pending.Send(new Change(Op.RequestState, 0));
            pending.Send(new Change(Op.RequestState, 0));
            await Wait("dequeued before disconnect", () => host.Next(out var e) && e.change.Op == Op.RequestState);
            await Leave(pending);
        }
        using (var ghost = await Late()) await Leave(ghost);
        Check(host.Accepting, "a guest who never played kept the seat");
        using (var player = await Late())
        {
            int slot = player.Slot;
            player.SetLocal(new Pose(1, 1, 1, 0, 1));
            await Wait("ready pose", () => host.Snapshot()[slot].Ready);
            player.Send(new Change(Op.Drop, 7));
            player.Send(new Change(Op.Used, 8));
            await Wait("final drop", () => host.Next(out var e) && e.change == new Change(Op.Drop, 7));
            player.SetLocal(new Pose(2, 1, 1, 0, 1));
            await Wait("final packet received", () => host.Snapshot()[slot].X == 2);
            await Leave(player);
            Check(host.Next(out var last) && last.player == slot && last.change == new Change(Op.Used, 8),
                "a played seat lost its final release");
        }
        Check(!host.Accepting, "a played seat was handed out again");
        host.Dispose();

        using var second = new Room("host");
        second.Create(IPAddress.Loopback, 2);
        second.Configure(false, 0, 0, true);
        await Invite(second);
        using (var stuck = new Room("stuck"))
        {
            stuck.Join(second.Invite);
            await Wait("early join", () => stuck.Slot > 0);
            Check(second.Start(), "start with a guest");
            await Task.Delay(30);
            Check(second.Waiting(stuck.Slot) > 0 && second.Waiting(0) == 0, "a guest who is still loading counts as played");
            second.Remove(stuck.Slot, false);
            // Too late: the seat is already given up.
            stuck.SetLocal(new Pose(1, 1, 1, 0, 1));
            await Wait("stuck guest leaves", () => second.State.Count == 1);
        }
        second.Publish(second.State with { Stage = Phase.Play, Setup = 91, Day = 1, EnteredHouse = true });
        Check(second.Accepting, "a guest who never finished loading kept the seat");
        Console.WriteLine("PASS an unplayed late seat reopens and a played one stays closed");
    }

    // The real relay, with relay.txt beside the tests pointing at it while it runs.
    sealed class TestRelay : IDisposable
    {
        readonly TcpListener listener = new(IPAddress.Loopback, 0);
        readonly CancellationTokenSource stop = new();
        readonly List<IDisposable> open = new();
        readonly string previous = FileConfig.Read("relay.txt");
        public int Port { get; }

        public TestRelay()
        {
            listener.Start(512);
            Port = SecurityTests.Port(listener);
            _ = new RelayServer().RunAsync(listener, stop.Token);
            Check(FileConfig.TryWrite("relay.txt", "127.0.0.1:" + Port), "relay.txt");
        }

        // A bare connection from a chosen loopback address.
        public async Task<NetworkStream> Open(string from, int role = 0, byte[] value = null)
        {
            var tcp = new TcpClient(new IPEndPoint(IPAddress.Parse(from), 0));
            open.Add(tcp);
            await tcp.ConnectAsync(IPAddress.Loopback, Port);
            var stream = tcp.GetStream();
            if (value == null) return stream;
            var hello = new byte[33];
            hello[0] = (byte)role;
            value.CopyTo(hello, 1);
            await stream.WriteAsync(hello);
            return stream;
        }

        // Room guests connect from 127.0.0.1; this lets one arrive from elsewhere.
        public string From(string address)
        {
            var near = new TcpListener(IPAddress.Loopback, 0);
            near.Start();
            open.Add(new Stopper(near));
            _ = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        var guest = await near.AcceptTcpClientAsync();
                        var far = new TcpClient(new IPEndPoint(IPAddress.Parse(address), 0));
                        lock (open) { open.Add(guest); open.Add(far); }
                        await far.ConnectAsync(IPAddress.Loopback, Port);
                        _ = Forward(guest, far);
                        _ = Forward(far, guest);
                    }
                }
                catch (Exception e) when (e is SocketException or ObjectDisposedException or InvalidOperationException) { }
            });
            return "127.0.0.1:" + SecurityTests.Port(near);
        }

        static async Task Forward(TcpClient source, TcpClient dest)
        {
            try
            {
                await source.GetStream().CopyToAsync(dest.GetStream());
                dest.Client.Shutdown(SocketShutdown.Send);
            }
            catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or InvalidOperationException) { }
        }

        sealed class Stopper : IDisposable
        {
            readonly TcpListener listener;
            public Stopper(TcpListener listener) => this.listener = listener;
            public void Dispose() => listener.Stop();
        }

        public void Dispose()
        {
            stop.Cancel();
            listener.Stop();
            lock (open) foreach (var item in open) item.Dispose();
            FileConfig.TryWrite("relay.txt", previous);
        }
    }

    static async Task<byte[]> Answer(Stream stream, int count)
    {
        var data = new byte[count];
        using var limit = new CancellationTokenSource(3000);
        try { await stream.ReadExactlyAsync(data, limit.Token); return data; }
        catch (Exception e) when (e is IOException or OperationCanceledException) { return null; }
    }

    static async Task RelayRegistration()
    {
        using var relay = new TestRelay();
        byte[] secret = RandomNumberGenerator.GetBytes(32);
        byte[] key = SHA256.HashData(SHA256.HashData(secret)[..16]);
        var squatter = await relay.Open("127.0.0.2", 1, key);
        Check(await Answer(squatter, 1) == null, "the relay still registers a host that only knows the invite");

        async Task<byte[]> Tag(string from)
        {
            var host = await relay.Open("127.0.0.1", 3, secret);
            Check((await Answer(host, 1))?[0] == 1, "registration with the secret");
            var guest = await relay.Open(from, 2, key);
            var paired = await Answer(host, 9);
            Check(paired?[0] == 2 && (await Answer(guest, 1))?[0] == 2, "pairing");
            return paired[1..];
        }
        byte[] first = await Tag("127.0.0.2"), same = await Tag("127.0.0.2"), different = await Tag("127.0.0.3");
        Check(first.SequenceEqual(same), "one source, two tags");
        Check(!first.SequenceEqual(different), "two sources, one tag");

        // A host whose line dropped comes back before the relay has noticed.
        var gone = await relay.Open("127.0.0.1", 3, secret);
        Check((await Answer(gone, 1))?[0] == 1, "first registration");
        gone.Dispose();
        var returned = await relay.Open("127.0.0.1", 3, secret);
        Check((await Answer(returned, 1))?[0] == 1, "a returning host was shut out by its own old registration");
        var visitor = await relay.Open("127.0.0.2", 2, key);
        Check((await Answer(returned, 9))?[0] == 2 && (await Answer(visitor, 1))?[0] == 2, "pairing after a return");
        Console.WriteLine("PASS only the holder of the secret registers a relay room");
    }

    static async Task RelayGuests()
    {
        using var relay = new TestRelay();
        using var host = new Room("host");
        host.Create(IPAddress.None, 4, password: "secret");
        await Invite(host);
        var guests = new List<Room>();
        async Task<Room> Enter(string address, string password)
        {
            var guest = new Room("guest");
            guests.Add(guest);
            guest.Join(host.Invite, relayAddress: relay.From(address), password: password);
            await Wait("relay answer", () => guest.Slot > 0 || guest.Error != null);
            return guest;
        }
        try
        {
            for (int i = 0; i < 5; i++)
                Check((await Enter("127.0.0.2", "guess " + i)).Error == "Invalid password", "wrong guess " + i);
            Check((await Enter("127.0.0.2", "secret")).Error == "Too many attempts", "the guesser must wait");
            var other = await Enter("127.0.0.3", "secret");
            Check(other.Error == null, "one guest's guesses locked another out: " + other.Error);
            int slot = other.Slot;
            Check(host.Remove(slot), "relay remove");
            await Wait("removed relay guest leaves", () => !host.State.Has(slot));
            var back = await Enter("127.0.0.3", "secret");
            Check(back.Error == "Removed from the room", "banned relay guest was answered: " + (back.Error ?? "joined"));
            var next = await Enter("127.0.0.4", "secret");
            Check(next.Error == null, "another relay guest: " + next.Error);
        }
        finally { foreach (var guest in guests) guest.Dispose(); }
        Console.WriteLine("PASS relay guests are counted and banned apart");
    }

    // Sockets the relay has not closed a moment after the last of them arrived.
    static async Task<int> StillOpen(List<Task<int>> reads)
    {
        await Task.Delay(500);
        return reads.Count(x => !x.IsCompleted);
    }

    static async Task RelaySources()
    {
        static string Source(string ip) => RelayServer.SourceKey(IPAddress.Parse(ip));
        Check(Source("192.0.2.7") == "192.0.2.7" && Source("::ffff:192.0.2.7") == "192.0.2.7", "IPv4 source");
        Check(Source("2001:db8:1:2::1") == Source("2001:db8:1:2:ffff:ffff:ffff:ffff") &&
            Source("2001:db8:1:2::1") != Source("2001:db8:1:3::1"), "an IPv6 source is its /64");

        async Task<bool> Pairs(TestRelay relay, string hostAt, string guestAt)
        {
            byte[] secret = RandomNumberGenerator.GetBytes(32);
            var host = await relay.Open(hostAt, 3, secret);
            if ((await Answer(host, 1))?[0] != 1) return false;
            var guest = await relay.Open(guestAt, 2, SHA256.HashData(SHA256.HashData(secret)[..16]));
            return (await Answer(guest, 1))?[0] == 2 && (await Answer(host, 9))?[0] == 2;
        }
        async Task<Task<int>> Register(TestRelay relay, string from)
        {
            var host = await relay.Open(from, 3, RandomNumberGenerator.GetBytes(32));
            Check((await Answer(host, 1))?[0] == 1, "registration from " + from);
            return host.ReadAsync(new byte[1]).AsTask();
        }

        using (var relay = new TestRelay())
        {
            var silent = new List<Task<int>>();
            for (int source = 2; source < 12; source++)
                for (int i = 0; i < 32; i++)
                    silent.Add((await relay.Open("127.0.0." + source)).ReadAsync(new byte[1]).AsTask());
            Check(await Pairs(relay, "127.0.0.1", "127.0.0.1"), "silent connections shut a new room out");
            Check(await StillOpen(silent) <= 64, "unlimited silent connections");
        }
        using (var relay = new TestRelay())
        {
            var mine = new List<Task<int>>();
            for (int i = 0; i < 6; i++) mine.Add(await Register(relay, "127.0.0.2"));
            Check(await StillOpen(mine) == 4 && mine[0].IsCompleted && mine[1].IsCompleted, "four rooms for one source");
            var all = new List<Task<int>>(mine);
            for (int source = 3; source < 23; source++)
                for (int i = 0; i < 4; i++) all.Add(await Register(relay, "127.0.0." + source));
            Check(await StillOpen(all) == 64, "64 waiting rooms in total");
            Check(await Pairs(relay, "127.0.0.1", "127.0.0.1"), "waiting rooms shut a new room out");
        }
        using (var relay = new TestRelay())
        {
            var waiting = new List<Task<int>>();
            var nowhere = RandomNumberGenerator.GetBytes(32);
            for (int i = 0; i < 40; i++)
                waiting.Add((await relay.Open("127.0.0.2", 2, nowhere)).ReadAsync(new byte[1]).AsTask());
            Check(await StillOpen(waiting) is >= 12 and <= 16, "waiting guests of one source");

            // A full house behind one router waits for the host at the same moment.
            byte[] secret = RandomNumberGenerator.GetBytes(32);
            var guests = new List<NetworkStream>();
            for (int i = 0; i < 12; i++)
                guests.Add(await relay.Open("127.0.0.3", 2, SHA256.HashData(SHA256.HashData(secret)[..16])));
            for (int i = 0; i < 12; i++)
            {
                var host = await relay.Open("127.0.0.4", 3, secret);
                Check((await Answer(host, 1))?[0] == 1 && (await Answer(host, 9))?[0] == 2, "waiting guest " + i);
            }
            foreach (var guest in guests) Check((await Answer(guest, 1))?[0] == 2, "waiting guest was not paired");
        }
        using (var relay = new TestRelay())
        {
            for (int group = 0; group < 4; group++)
            {
                for (int i = 0; i < 32; i++)
                    Check(await Pairs(relay, "127.0.0." + (10 + group), "127.0.0." + (20 + group)), "pair " + group + "/" + i);
                if (group == 0) Check(!await Pairs(relay, "127.0.0.10", "127.0.0.20"), "33 pairs for one source");
            }
            Check(!await Pairs(relay, "127.0.0.30", "127.0.0.31"), "more than 256 paired connections");
        }
        Console.WriteLine("PASS relay shares its waiting and paired places between sources");
    }

    static void SteamQueue()
    {
        var sent = new List<byte[]>();
        SteamLink Open() => new(1, 2, false, b => { sent.Add(b); return true; });
        static byte[] Packet(byte kind, int size)
        {
            var packet = new byte[SteamLink.Header + size];
            BitConverter.TryWriteBytes(packet.AsSpan(), 1UL);
            BitConverter.TryWriteBytes(packet.AsSpan(8), 2UL);
            packet[16] = kind;
            return packet;
        }
        using (var link = Open())
        {
            var frame = Packet(0, 1000);
            for (int i = 0; i < 1000; i++) Check(link.Receive(frame), "a stall closed the link at packet " + i);
            var buffer = new byte[SteamLink.Limit];
            for (int i = 0; i < 1000; i++) Check(link.Read(buffer, 0, buffer.Length) == 1000, "queued data");
            var big = Packet(0, SteamLink.Limit);
            for (int i = 0; i < 8 * 1024 * 1024 / SteamLink.Limit; i++) Check(link.Receive(big), "within eight megabytes");
            Check(link.Read(buffer, 0, buffer.Length) == buffer.Length && link.Receive(big), "read data still counted");
            Check(sent.Count == 0, "early packet");
            Check(!link.Receive(big) && link.Closed, "byte bound");
            Check(sent.Count == 1 && sent[0][16] == 2 && sent[0].Length == SteamLink.Header, "the peer was not told");
        }
        Check(sent.Count == 1, "closed twice");
        sent.Clear();
        using (var link = Open())
        {
            var tiny = Packet(0, 1);
            for (int i = 0; i < 8192; i++) Check(link.Receive(tiny), "packet bound too low at " + i);
            Check(!link.Receive(tiny) && link.Closed && sent.Count == 1, "packet bound");
        }
        sent.Clear();
        using (var link = Open()) Check(!link.Receive(Packet(2, 0)) && link.Closed, "close packet");
        Check(sent.Count == 0, "a close packet was answered");
        Console.WriteLine("PASS Steam queue holds a stall and tells the peer when it overflows");
    }

    static void SyncQuota()
    {
        var queue = new ReceivedChangeQueue();
        for (uint i = 0; i < 100; i++) queue.TryEnqueue(2, new Change(Op.Position, i), 8192, 512);
        for (uint i = 0; i < 512; i++) queue.TryEnqueue(1, new Change(Op.Flag, i), 8192, 512);
        Check(!queue.TryEnqueue(1, new Change(Op.Flag, 999), 8192, 512), "over the quota");
        int left = 0;
        while (queue.TryDequeue(out var entry)) if (entry.Player == 2) left++;
        Check(left == 100, "one sender's quota dropped another's samples: " + left + " of 100 left");
        queue.TryEnqueue(1, new Change(Op.RequestState, 0), 4, 2);
        Check(queue.TryDequeue(out _) && queue.Requested(1), "missing catch-up request");
        queue.TryEnqueue(1, new Change(Op.RequestState, 0), 4, 2);
        queue.TryEnqueue(2, new Change(Op.Drop, 5), 4, 2);
        queue.TryEnqueue(1, new Change(Op.Flag, 1), 4, 2);
        queue.TryEnqueue(2, new Change(Op.Used, 6), 4, 2);
        queue.Clear(1);
        Check(!queue.Requested(1) && queue.TryEnqueue(1, new Change(Op.RequestState, 7), 4, 2) &&
            queue.TryDequeue(out var drop) && drop == (2, new Change(Op.Drop, 5)) &&
            queue.TryDequeue(out var used) && used == (2, new Change(Op.Used, 6)) &&
            queue.TryDequeue(out var fresh) && fresh == (1, new Change(Op.RequestState, 7)) &&
            queue.Requested(1) && queue.Count == 0, "seat reuse mixed requests or lost another player's releases");
        Console.WriteLine("PASS seat reuse clears queued and dequeued requests but preserves other releases");
        var full = new ReceivedChangeQueue();
        full.TryEnqueue(2, new Change(Op.Position, 1), 2, 2);
        full.TryEnqueue(2, new Change(Op.Flag, 1), 2, 2);
        Check(full.TryEnqueue(1, new Change(Op.Flag, 2), 2, 2) && full.Count == 2, "a full queue drops an old sample");
        Console.WriteLine("PASS a sender over its quota loses only its own samples");
    }

    // Speaks the guest side of the real protocol.
    sealed class RawGuest : IDisposable
    {
        readonly TcpClient tcp = new();
        public SslStream Ssl { get; private set; }
        public byte Slot { get; private set; }

        public async Task Join(string code, string password = null)
        {
            Check(InviteText.Decode(code, out var raw), "raw invite");
            await tcp.ConnectAsync(IPAddress.Loopback, 38641);
            Ssl = new SslStream(tcp.GetStream(), false, (_, _, _, _) => true);
            await Ssl.AuthenticateAsClientAsync("orphans.local");
            await Ssl.WriteAsync(raw.AsMemory(48, 16));
            var name = new byte[48];
            "raw"u8.CopyTo(name);
            await Ssl.WriteAsync(name);
            if (password != null)
            {
                var challenge = new byte[16];
                await Ssl.ReadExactlyAsync(challenge);
                await Ssl.WriteAsync(HMACSHA256.HashData(Key(password, raw), challenge));
            }
            var ack = new byte[1];
            await Ssl.ReadExactlyAsync(ack);
            Slot = ack[0];
            _ = Task.Run(async () =>
            {
                var sink = new byte[65536];
                try { while (await Ssl.ReadAsync(sink) > 0) { } } catch { }
            });
        }
        public void Dispose() => tcp.Dispose();
    }

    static byte[] Key(string password, byte[] invite) =>
        Rfc2898DeriveBytes.Pbkdf2(password, invite[..64], 210000, HashAlgorithmName.SHA256, 32);

    static async Task PasswordKey()
    {
        using (var host = new Room("host"))
        {
            host.Create(IPAddress.Loopback, 2, password: "secret");
            using var guest = new RawGuest();
            await guest.Join(await Invite(host), "secret");
            Check(guest.Slot is > 0 and < Frame.MaxPlayers, "the host does not use the salted, slow key: " + guest.Slot);
        }

        // A stand-in host reads what a real guest answers.
        using var rsa = RSA.Create(2048);
        var request = new CertificateRequest("CN=orphans.local", rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var temp = request.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-5), DateTimeOffset.UtcNow.AddDays(1));
        using var cert = X509CertificateLoader.LoadPkcs12(temp.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.UserKeySet);
        var raw = new byte[65];
        cert.GetCertHash(HashAlgorithmName.SHA256).CopyTo(raw, 16);
        RandomNumberGenerator.GetBytes(16).CopyTo(raw, 48);
        raw[64] = 1;
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try
        {
            using var guest = new Room("guest");
            guest.Join(InviteText.PasswordPrefix + Convert.ToBase64String(raw), "127.0.0.1", Port(listener), password: "secret");
            using var tcp = await listener.AcceptTcpClientAsync();
            using var ssl = new SslStream(tcp.GetStream());
            await ssl.AuthenticateAsServerAsync(cert);
            await ssl.ReadExactlyAsync(new byte[16 + 48]);
            var challenge = RandomNumberGenerator.GetBytes(16);
            await ssl.WriteAsync(challenge);
            var response = new byte[32];
            await ssl.ReadExactlyAsync(response);
            Check(response.SequenceEqual(HMACSHA256.HashData(Key("secret", raw), challenge)), "the guest does not use the salted, slow key");
        }
        finally { listener.Stop(); }
        Console.WriteLine("PASS password key is salted with the invite and slow to guess");
    }

    // A relay ends every registration after a while. Only one that cannot be reached is lost.
    static async Task RelayHealth()
    {
        string previous = FileConfig.Read("relay.txt");
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int served = 0, retry = Room.RelayRetry;
        Room.RelayRetry = 20;
        using var host = new Room("host");
        try
        {
            Check(FileConfig.TryWrite("relay.txt", "127.0.0.1:" + Port(listener)), "relay.txt");
            _ = Task.Run(async () =>
            {
                try
                {
                    while (true)
                    {
                        using var tcp = await listener.AcceptTcpClientAsync();
                        await tcp.GetStream().ReadExactlyAsync(new byte[33]);
                        await tcp.GetStream().WriteAsync(new byte[] { 1 });
                        served++;
                    }
                }
                catch (Exception e) when (e is IOException or SocketException or ObjectDisposedException or InvalidOperationException) { }
            });
            host.Create(IPAddress.None, 2);
            await Wait("eight registrations that ran out", () => served >= 8);
            Check(host.GetStatus().Healthy, "a relay that answers was reported as lost");
            listener.Stop();
            await Wait("a lost relay", () => !host.GetStatus().Healthy, 15);
        }
        finally
        {
            Room.RelayRetry = retry;
            listener.Stop();
            FileConfig.TryWrite("relay.txt", previous);
        }
        Console.WriteLine("PASS an idle relay stays healthy and a lost one is reported");
    }

    static async Task InvitePrefixes()
    {
        foreach (var (password, prefix) in new[] { (null, "ORPHANS-R-"), ("secret", "ORPHANS-S-") })
        {
            using var host = new Room("host");
            host.Create(IPAddress.Loopback, 2, password: password);
            string code = await Invite(host);
            Check(code.StartsWith(prefix, StringComparison.Ordinal) && code.Length == 98, "invite format " + code[..10]);
        }
        var locked = new byte[65];
        locked[64] = 1;
        foreach (string old in new[] { "ORPHANS-D-" + Convert.ToBase64String(new byte[64]), "ORPHANS-E-" + Convert.ToBase64String(locked), "ORPHANS-F-" + Convert.ToBase64String(new byte[64]), "ORPHANS-G-" + Convert.ToBase64String(locked),
            "ORPHANS-H-" + Convert.ToBase64String(new byte[64]), "ORPHANS-I-" + Convert.ToBase64String(locked), "ORPHANS-L-" + Convert.ToBase64String(new byte[64]), "ORPHANS-M-" + Convert.ToBase64String(locked),
            "ORPHANS-P-" + Convert.ToBase64String(new byte[64]), "ORPHANS-Q-" + Convert.ToBase64String(locked) })
            Check(!InviteText.Decode(old, out _) && InviteText.Read(old, out _, out _, out _) == PasteResult.OtherVersion,
                "an old invite was not recognized: " + old[..10]);
        Check(InviteText.Read(InviteText.Prefix + "short", out _, out _, out _) == PasteResult.InvalidInvite, "a cut invite");
        Console.WriteLine("PASS invitations from other versions are recognized and refused");
    }

    static async Task DrawnNames()
    {
        using var host = new Room("Ali");
        host.Create(IPAddress.Loopback, 12);
        await Invite(host);
        var guests = new List<Room>();
        async Task Join(string wanted, string expected)
        {
            var guest = new Room(wanted);
            guests.Add(guest);
            guest.Join(host.Invite);
            await Wait("named guest joins", () => guest.Slot > 0);
            Check(host.Name(guest.Slot) == expected, "two names drawn alike: " + wanted + " became " + host.Name(guest.Slot));
        }
        try
        {
            await Join("Al\u0131", "Al\u0131 2");
            await Join("\u0417\u043e\u044f", "\u0417\u043e\u044f");
            await Join("\u042f\u043d\u0430", "\u042f\u043d\u0430 2");
            await Join("Ada  L", "Ada  L");
            await Join("Ada L", "Ada L 2");
            await Join("Zo\u00e9", "Zo\u00e9");
            await Join("Zo\u00eb", "Zo\u00eb 2");
            await Join(new string('\u0436', 16), new string('\u0436', 16));
            await Join(new string('\u0434', 16), new string('\u0434', 14) + " 2");
        }
        finally { foreach (var guest in guests) guest.Dispose(); }
        Console.WriteLine("PASS names that are drawn alike get a number");
    }

    static byte[] Says(int from, params string[] texts)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        new Pose(1, 1, 1, 0, 1).Write(w);
        w.Write(new byte[Look.Size]);
        w.Write((byte)texts.Length);
        foreach (string text in texts)
        {
            var bytes = Encoding.UTF8.GetBytes(text);
            w.Write((byte)from);
            w.Write((byte)bytes.Length);
            w.Write(bytes);
        }
        w.Write((byte)0);
        return ms.ToArray();
    }

    static async Task BunchedChat()
    {
        using var host = new Room("host");
        host.Create(IPAddress.Loopback, 2);
        await Invite(host);
        var heard = new List<string>();
        int Heard()
        {
            while (host.ReceiveMessage(out var m)) if (m.Text != null) heard.Add(m.Text);
            return heard.Count;
        }
        Check(host.Say("meet 5:30") && !host.Say("at once"), "local chat pacing");
        var allowance = new Budget(2, 4);
        for (int i = 0; i < 200; i++) Check(allowance.TryTake(1000 + i * Room.ChatGap), "the host dropped message " + i + " of someone typing steadily");
        Check(Heard() == 1 && heard[0] == "meet 5:30", "typed characters were dropped: " + string.Join("|", heard));
        heard.Clear();
        using (var guest = new RawGuest())
        {
            await guest.Join(host.Invite);
            await guest.Ssl.WriteAsync(Says(guest.Slot, "one", "two"));
            await Wait("two messages in one packet", () => Heard() >= 2, 3);
            foreach (var pair in new[] { ("three", "four"), ("five", "six"), ("seven", "eight") })
                await guest.Ssl.WriteAsync(Says(guest.Slot, pair.Item1, pair.Item2));
            await Task.Delay(300);
            Check(Heard() is >= 4 and <= 5, "chat burst let through " + heard.Count);
        }
        await Wait("chat slot free", () => host.State.Count == 1);
        heard.Clear();
        using (var guest = new RawGuest())
        {
            await guest.Join(host.Invite);
            await guest.Ssl.WriteAsync(Says(guest.Slot, "one", "two"));
            await Wait("the next player of a slot starts fresh", () => Heard() >= 2, 3);
        }
        Console.WriteLine("PASS bunched chat arrives and a chat flood is held back");
    }

    internal static async Task RunAsync(string only = null)
    {
        foreach (var (name, test) in new (string, Func<Task>)[] {
            ("remove", RemovedPlayers), ("seat", UnplayedSeats), ("register", RelayRegistration), ("health", RelayHealth), ("relay", RelayGuests),
            ("sources", RelaySources), ("link", () => { SteamQueue(); return Task.CompletedTask; }),
            ("queue", () => { SyncQuota(); return Task.CompletedTask; }), ("key", PasswordKey), ("invite", InvitePrefixes),
            ("names", DrawnNames), ("chat", BunchedChat) })
            if (only == null || only == name) await test();
    }
}
