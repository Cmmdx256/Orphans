using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;
using Orphans;

// A modified guest does not follow the pacing of the normal client. These rooms
// run on loopback and speak the real protocol, so the host's own limits are tested.
internal static class AbuseTests
{
    static void Check(bool ok, string label) { if (!ok) throw new Exception(label); }

    static async Task Wait(string what, Func<bool> condition, int seconds = 10)
    {
        for (int i = 0; i < seconds * 20; i++) { if (condition()) return; await Task.Delay(50); }
        throw new TimeoutException(what);
    }

    sealed class Flooder : IDisposable
    {
        readonly TcpClient tcp = new();
        readonly CancellationTokenSource stop = new();
        SslStream ssl;
        public volatile bool Cut;

        public async Task Join(string code)
        {
            Check(InviteText.Decode(code, out var raw), "flooder invite");
            await tcp.ConnectAsync(IPAddress.Loopback, 38641);
            ssl = new SslStream(tcp.GetStream(), false, (_, _, _, _) => true);
            await ssl.AuthenticateAsClientAsync("orphans.local");
            await ssl.WriteAsync(raw.AsMemory(48, 16));
            var name = new byte[48];
            "flooder"u8.CopyTo(name);
            await ssl.WriteAsync(name);
            var ack = new byte[1];
            await ssl.ReadExactlyAsync(ack);
            Check(ack[0] is > 0 and < Frame.MaxPlayers, "flooder slot");
            Slot = ack[0];
            _ = Task.Run(async () =>
            {
                var sink = new byte[65536];
                try { while (await ssl.ReadAsync(sink, stop.Token) > 0) { } } catch { }
                Cut = true;
            });
        }
        public int Slot { get; private set; }

        public void Start(byte[] message) => _ = Task.Run(async () =>
        {
            try { while (!stop.IsCancellationRequested) await ssl.WriteAsync(message, stop.Token); } catch { }
            Cut = true;
        });
        public void Dispose() { stop.Cancel(); tcp.Dispose(); }
    }

    static byte[] Packet(int from, int audio, int changes, Op op = Op.Flag)
    {
        using var ms = new MemoryStream();
        using var w = new BinaryWriter(ms);
        new Pose(1, 1, 1, 0, 1).Write(w);
        w.Write(new byte[Look.Size]);
        w.Write((byte)audio);
        for (int i = 0; i < audio; i++) { w.Write((byte)from); w.Write((byte)0); w.Write(new byte[Room.AudioSize]); }
        w.Write((byte)changes);
        for (int i = 0; i < changes; i++) new Change(op, 7, new Pose(0, 0, 0, 0, 1)).Write(w);
        return ms.ToArray();
    }

    static async Task<(Room host, Room victim, Flooder flooder)> Playing()
    {
        var host = new Room("host");
        host.Create(IPAddress.Loopback, 3);
        await Wait("abuse invite", () => host.Invite != null);
        var victim = new Room("victim");
        victim.Join(host.Invite);
        await Wait("victim joins", () => victim.Slot > 0);
        var flooder = new Flooder();
        await flooder.Join(host.Invite);
        await Wait("both joined", () => host.State.Count == 3);
        Check(host.Start(), "abuse start");
        host.Publish(host.State with { Stage = Phase.Play, Setup = 1, Day = 1 });
        await Wait("victim plays", () => victim.State.Stage == Phase.Play);
        return (host, victim, flooder);
    }

    // House.Tick on the host: apply each change, then relay it to everyone else.
    static async Task Relay(Room host, Room victim, Func<bool> until, int seconds)
    {
        var end = DateTime.UtcNow.AddSeconds(seconds);
        while (DateTime.UtcNow < end && !until())
        {
            for (int n = 0; n < 1024 && host.Next(out var e); n++)
                for (int i = 1; i < Frame.MaxPlayers; i++) if (i != e.player && host.State.Has(i)) host.Send(e.change, i);
            while (victim.Next(out _)) { }
            await Task.Delay(8);
        }
    }

    static async Task ChangeFlood()
    {
        var (host, victim, flooder) = await Playing();
        using (host) using (victim) using (flooder)
        {
            int slot = victim.Slot;
            flooder.Start(Packet(flooder.Slot, 0, 40));
            await Relay(host, victim, () => !host.State.Has(slot) || victim.Error != null, 7);
            Check(host.State.Has(slot) && victim.Error == null, "a change flood disconnected an innocent guest");
        }
        Console.WriteLine("PASS change flood leaves other guests connected");
    }

    // Every change of this kind goes on to all other guests, so two floods add up there.
    static async Task RelayedFlood()
    {
        var (host, victim, flooder) = await Playing();
        using (host) using (victim) using (flooder)
        {
            flooder.Start(Packet(flooder.Slot, 0, 40, Op.Drop));
            int seen = 0;
            for (int i = 0; i < 60; i++) { while (host.Next(out _)) seen++; await Task.Delay(50); }
            Check(seen is > 300 and < 1300, "one guest had " + seen + " changes passed on in three seconds");
        }
        Console.WriteLine("PASS one guest cannot fill the queues of the others");
    }

    static async Task NormalBurst()
    {
        var (host, victim, flooder) = await Playing();
        using (host) using (victim) using (flooder)
        {
            // The first sync after loading can hold hundreds of changes.
            for (int i = 0; i < 480; i++) victim.Send(new Change(Op.Flag, (uint)i));
            int seen = 0;
            for (int i = 0; i < 100 && seen < 480; i++) { while (host.Next(out _)) seen++; await Task.Delay(50); }
            Check(seen == 480 && host.State.Has(victim.Slot), "an ordinary burst lost changes: " + seen);
        }
        Console.WriteLine("PASS ordinary change burst arrives complete");
    }

    static async Task VoiceFlood()
    {
        var (host, victim, flooder) = await Playing();
        using (host) using (victim) using (flooder)
        {
            flooder.Start(Packet(flooder.Slot, 2, 0));
            int heard = 0;
            var end = DateTime.UtcNow.AddSeconds(4);
            while (DateTime.UtcNow < end) { while (victim.ReceiveMessage(out var m)) if (m.Audio != null) heard++; await Task.Delay(8); }
            // Real time is 16.7 blocks a second.
            Check(heard is > 40 and < 140, "voice flood relayed " + heard + " blocks in four seconds");
        }
        Console.WriteLine("PASS voice flood is held near real time");
    }

    static async Task IdleConnections()
    {
        using var host = new Room("host");
        host.Create(IPAddress.Loopback, 2);
        await Wait("idle invite", () => host.Invite != null);
        var idle = new List<TcpClient>();
        try
        {
            for (int i = 0; i < 30; i++) { var c = new TcpClient(); await c.ConnectAsync(IPAddress.Loopback, 38641); idle.Add(c); }
            await Task.Delay(300);
            using var guest = new Room("guest");
            guest.Join(host.Invite);
            await Wait("guest joins beside idle connections", () => guest.Slot > 0, 6);
        }
        finally { foreach (var c in idle) c.Dispose(); }
        Console.WriteLine("PASS idle strangers cannot occupy every connection");
    }

    static async Task ResetConnections()
    {
        using var host = new Room("host");
        host.Create(IPAddress.Loopback, 2);
        await Wait("reset invite", () => host.Invite != null);
        for (int i = 0; i < 400 && host.Error == null; i++)
        {
            using var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            s.LingerState = new LingerOption(true, 0);
            try { s.Connect(IPAddress.Loopback, 38641); } catch (SocketException) { }
        }
        await Task.Delay(300);
        Check(host.Error == null, "aborted connections closed the room: " + host.Error);
        using var guest = new Room("guest");
        guest.Join(host.Invite);
        await Wait("guest joins after aborted connections", () => guest.Slot > 0, 6);
        Console.WriteLine("PASS aborted connections leave the room open");
    }

    static async Task PasswordGuessing()
    {
        using var host = new Room("host");
        host.Create(IPAddress.Loopback, 2, password: "secret");
        await Wait("password invite", () => host.Invite != null);
        async Task<string> Try(string password)
        {
            using var guest = new Room("guess");
            guest.Join(host.Invite, password: password);
            await Wait("password answer", () => guest.Error != null || guest.Slot > 0);
            return guest.Error;
        }
        Check(await Try("typo") == "Invalid password", "first typo");
        Check(await Try("secret") == null, "one typo must not lock the owner of the password out");
        await Wait("slot free", () => host.State.Count == 1);
        string answer = null;
        for (int i = 0; i < 20 && answer is null or "Invalid password"; i++) answer = await Try("guess " + i);
        Check(answer == "Too many attempts", "unlimited password guesses: " + answer);
        Check(await Try("secret") == "Too many attempts", "a blocked source must wait even with the right password");
        Console.WriteLine("PASS repeated password guesses are blocked");
    }

    static async Task DuplicateNames()
    {
        using var host = new Room("Ada");
        host.Create(IPAddress.Loopback, 3);
        await Wait("name invite", () => host.Invite != null);
        using var first = new Room("Ada");
        first.Join(host.Invite);
        await Wait("first name", () => first.Slot > 0);
        using var second = new Room("ada");
        second.Join(host.Invite);
        await Wait("second name", () => second.Slot > 0 && host.State.Count == 3);
        var names = new[] { host.Name(0), host.Name(1), host.Name(2) };
        Check(names.Distinct(StringComparer.OrdinalIgnoreCase).Count() == 3, "two players share a name: " + string.Join(", ", names));
        Check(names[0] == "Ada" && names.All(n => n.Length <= 16), "name format: " + string.Join(", ", names));
        Console.WriteLine("PASS a guest cannot copy another player's name");
    }

    static async Task ForeignHostHeader()
    {
        using var room = new Room("status");
        room.Create(IPAddress.Loopback, 1);
        var probe = new TcpListener(IPAddress.Loopback, 0); probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port; probe.Stop();
        using var server = new StatusServer(room, port);
        server.Start();
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, port);
        await tcp.GetStream().WriteAsync(System.Text.Encoding.ASCII.GetBytes($"GET /api/status HTTP/1.1\r\nHost: attacker.example:{port}\r\nConnection: close\r\n\r\n"));
        string reply = await new StreamReader(tcp.GetStream()).ReadToEndAsync();
        Check(!reply.Contains(" 200 ") && !reply.Contains("players"), "status page answered a foreign host name");
        Console.WriteLine("PASS status page ignores foreign host names");
    }

    // The address answers but nobody has opened a room there: a different problem
    // from a VPN or firewall that swallows the connection.
    static async Task NoRoomOnPort()
    {
        var spare = new TcpListener(IPAddress.Loopback, 0);
        spare.Start();
        int port = ((IPEndPoint)spare.LocalEndpoint).Port;
        using var host = new Room("host");
        host.Create(IPAddress.Loopback, 2);
        await Wait("room", () => host.Invite != null);
        spare.Stop();
        using var guest = new Room("guest");
        guest.Join(host.Invite, "127.0.0.1", port);
        await Wait("refusal", () => guest.Error != null, 15);
        Check(guest.Error.StartsWith("No room there", StringComparison.Ordinal), "Closed port reported as: " + guest.Error);
        Console.WriteLine("PASS a closed port is told apart from an unreachable host");
    }

    internal static async Task RunAsync(string only = null)
    {
        foreach (var (name, test) in new (string, Func<Task>)[] {
            ("change", ChangeFlood), ("relay", RelayedFlood), ("burst", NormalBurst), ("voice", VoiceFlood), ("idle", IdleConnections), ("reset", ResetConnections),
            ("password", PasswordGuessing), ("names", DuplicateNames), ("host", ForeignHostHeader), ("closed", NoRoomOnPort) })
            if (only == null || only == name) await test();
    }
}
