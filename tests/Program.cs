using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Threading.Tasks;
using Orphans;
if (args.Length == 2 && args[0] == "--abuse") { await AbuseTests.RunAsync(args[1]); return; }
if (args.Length == 2 && args[0] == "--security") { await SecurityTests.RunAsync(args[1]); return; }
if (args.Contains("--menus")) { LobbyTests.Parse(); InterfaceTests.Run(); LookTests.Run(); LanguageTests.Run(); OpeningTests.Run(); return; }
if (args.Contains("--gait")) { GaitTests.Run(); return; }
if (args.Contains("--ending")) { EndingTests.Run(); return; }
if (args.Contains("--rules")) { MindTests.Run(); RulesTests.Run(); EncounterTests.Run(); LyingTests.Run(); return; }
if (args.Contains("--grandpa")) { GrandpaTests.Run(); GrandpaMindTests.All(); GrandpaShowTests.Run(); GrandpaPerchTests.Run(); EndingTests.Run(); GrandpaWitsTests.Run(); GrandpaRifleTests.Run(); return; }
MotionTests.Run();
GaitTests.Run(); OpeningTests.Run();
MindTests.Run();
RulesTests.Run();
CoopTests.Run();
CarTests.Run();
EncounterTests.Run();
LyingTests.Run();
GrandpaTests.Run();
GrandpaMindTests.All(); GrandpaShowTests.Run(); GrandpaPerchTests.Run(); EndingTests.Run(); GrandpaWitsTests.Run(); GrandpaRifleTests.Run();
SoundTests.Run();
VoiceTests.Run();
LobbyTests.Parse();
InterfaceTests.Run();
LookTests.Run();
LanguageTests.Run();
AttemptThrottleTests.Run();
ChangeQueueTests.Run();
await StatusServerTests.RunAsync();
await PasswordReadyTests.RunAsync();
await AbuseTests.RunAsync();
SteamLobbyTests.Run();
await SteamLobbyTests.Transport();
await SecurityTests.RunAsync();
foreach (var (input, expectedHost, expectedPort) in new[]
{
    ("127.0.0.1", "127.0.0.1", 38641), ("tcp://game.example.org:24567", "game.example.org", 24567), ("192.0.2.10:40000", "192.0.2.10", 40000),
    (" example.org:12345 ", "example.org", 12345), ("localhost", "localhost", 38641)
})
    if (!DirectAddress.TryParse(input, out var parsedAddressHost, out var parsedAddressPort) || parsedAddressHost != expectedHost || parsedAddressPort != expectedPort)
        throw new Exception("Direct address parse failed: " + input);
foreach (string input in new[] { "", " ", "example.org:0", "example.org:65536", "example.org:", "example.org/path", "https://example.org", "tcp://", "::1", "x@host:2345", "example.org:2345?foo" })
    if (DirectAddress.TryParse(input, out _, out _)) throw new Exception("Unexpected direct address: " + input);
if (args.Contains("--address")) { Console.WriteLine("PASS direct address parsing"); return; }
static async Task Wait(string what, Func<bool> condition)
{
    for (int i = 0; i < 200; i++)
    {
        if (condition()) { Console.WriteLine("PASS " + what); return; }
        await Task.Delay(50);
    }
    throw new Exception("TIMEOUT " + what);
}
static void RejectFrame(byte[] data)
{
    try { Frame.Parse(data); }
    catch (InvalidDataException) { return; }
    throw new Exception("Invalid frame accepted");
}
static void RejectArgument(Action action)
{
    try { action(); }
    catch (ArgumentOutOfRangeException) { return; }
    throw new Exception("Invalid argument accepted");
}
var view = new Pose(4, 5, 6, 10, 3)
{
    Pitch = -47, HeadHeight = 91,
    ViewX = 4.125f, ViewY = 6.375f, ViewZ = -5.5f,
    ViewYaw = 243.25f, ViewPitch = 313.75f, ViewRoll = 17.5f, FieldOfView = 70.125f,
    LightFlags = 255, LampPower = 234, FlashPower = 137
};
var edge = view with
{
    ViewX = -160, ViewY = 120, ViewZ = 160, ViewYaw = 360, ViewPitch = 0,
    ViewRoll = 360, FieldOfView = 179, LampPower = 255, FlashPower = 255
};
var samples = new[] { view, edge, default, view with { FieldOfView = 0 } };
// Pad to MaxPlayers for the frame size check
var fullSamples = new Pose[Frame.MaxPlayers];
for (int i = 0; i < samples.Length; i++) fullSamples[i] = samples[i];
var packed = (Frame.Empty with { Players = fullSamples }).Pack();
if (Pose.Size != 60 || Frame.Size != 820 || Change.Size != 65 || packed.Length != Frame.Size)
    throw new Exception($"Unexpected v7 frame size: Pose={Pose.Size} Frame={Frame.Size} Change={Change.Size} Packed={packed.Length}");
var unpacked = Frame.Parse(packed);
for (int slot = 0; slot < 4; slot++)
    if (unpacked.Players[slot] != fullSamples[slot]) throw new Exception("Camera or light changed");
Console.WriteLine("PASS v7 camera and light samples");
RejectFrame(packed[..266]); // v6 frame size (old 4-player format)
RejectFrame(packed[..^1]);
RejectFrame(new byte[Frame.Size + 1]);
foreach (var invalid in new[]
{
    view with { ViewX = -161 }, view with { ViewY = 121 }, view with { ViewZ = 161 },
    view with { ViewYaw = -1 }, view with { ViewPitch = 361 }, view with { ViewRoll = -.1f },
    view with { FieldOfView = -1 }, view with { FieldOfView = 180 },
    view with { ViewX = float.NaN, FieldOfView = 0 }, view with { ViewY = float.NegativeInfinity },
    view with { ViewZ = float.NaN }, view with { ViewYaw = float.PositiveInfinity },
    view with { ViewPitch = float.NaN }, view with { ViewRoll = float.NaN }, view with { FieldOfView = float.NaN }
})
    RejectFrame((Frame.Empty with { Players = new Pose[] { default, default, default, invalid } }).Pack());
Console.WriteLine("PASS reject malformed v7 frames and out-of-range views");
var variant = Frame.Parse((Frame.Empty with { Stage = Phase.Won, Exit = 2, CarWithoutGranny = true, EnteredHouse = true, Out = 3 }).Pack());
if (variant.Out != 3 || !variant.EnteredHouse || !variant.CarWithoutGranny || variant.Exit != 2)
    throw new Exception("Car ending variant or life state lost");
Console.WriteLine("PASS car camera variant independent of players and scene");
var causes = (Frame.Empty with { Active = 15, Out = 15 }).WithHit(0, Hit.Granny)
    .WithHit(1, Hit.Spider).WithHit(2, Hit.Mother).WithHit(3, Hit.Fall);
if (causes.Hits != 0x4321) throw new Exception("Hit order");
for (int slot = 0; slot < 4; slot++)
{
    foreach (var cause in Enum.GetValues<Hit>())
    {
        var received = Frame.Parse(causes.WithHit(slot, cause).Pack());
        if (received.Out != 15) throw new Exception("Hit changed roster");
        for (int i = 0; i < 4; i++)
            if (received.HitFor(i) != (i == slot ? cause : causes.HitFor(i)))
                throw new Exception("Hit assigned to wrong player");
    }
    for (int value = 8; value < 16; value++)
        RejectFrame((Frame.Empty with { Hits = (ushort)(value << (4 * slot)) }).Pack());
}
RejectArgument(() => causes.HitFor(-1));
RejectArgument(() => causes.HitFor(Frame.MaxPlayers));
RejectArgument(() => causes.WithHit(-1, Hit.Granny));
RejectArgument(() => causes.WithHit(Frame.MaxPlayers, Hit.Granny));
RejectArgument(() => causes.WithHit(2, (Hit)8));
Console.WriteLine("PASS per-player hit causes and invalid hit rejection");
var setups = new System.Collections.Generic.HashSet<byte>();
for (int diff = 0; diff < 5; diff++)
for (int theme = 0; theme < 4; theme++)
for (int light = 0; light < 2; light++)
for (int bits = 0; bits < 4; bits++)
{
    var code5 = Frame.Options(diff, theme, light, (bits & 1) != 0, (bits & 2) != 0);
    var f = Frame.Parse((Frame.Empty with { Setup = code5, Preview = code5, EnteredHouse = true }).Pack());
    if (!setups.Add(code5) || code5 == 0 || f.Setup != code5 || !f.EnteredHouse ||
        Frame.ThemeIndex(f.Preview) != theme || Frame.ThemeIndex(f.Setup) != theme)
        throw new Exception("Invalid round choices");
}
RejectArgument(() => Frame.ThemeIndex(0));
RejectArgument(() => Frame.ThemeIndex(161));
Console.WriteLine("PASS all four preview and confirmed themes in 160 option sets");
for (byte roster = 1; roster < 16; roster += 2)
for (byte mask = 0; mask < 16; mask++)
{
    var f = Frame.Parse((Frame.Empty with { Active = roster, Out = mask }).Pack());
    bool survivor = false;
    for (int i = 0; i < 4; i++) survivor |= f.Alive(i);
    if (survivor == f.AllOut || f.Out != mask) throw new Exception("Live roster");
}Console.WriteLine("PASS all 128 death and disconnect combinations");
if (args.Contains("--relay"))
{
    if (!Room.Adapters().Contains(IPAddress.None)) throw new Exception("Missing relay.txt next to Tests.dll");
    using var server = new Room("relay-host");
    server.Create(IPAddress.None, 12, true);
    await Wait("relay registered", () => server.Invite != null);
    var guests = Enumerable.Range(1,11).Select(i => new Room("slot"+i)).ToList();
    try
    {
        foreach(var guest in guests)
        {
            var entry = new JoinDraft();
            if (entry.Paste(InviteText.Format(server.Invite, RoomKind.Relay, ""), FileConfig.Read("relay.txt")) != PasteResult.Invite
                || entry.Kind != RoomKind.Relay || !entry.Connect(guest)) throw new Exception("relay invitation");
        }
        await Wait("12 connections via relay", () => guests.All(x => x.State.Count == 12 && x.State.NoSewerSpider));
        if (guests.Select(g => g.Slot).Distinct().Count() != 11) throw new Exception("duplicate");
        if (!server.Start()) throw new Exception("start");
        server.Publish(server.State with { Preview=121 });
        await Wait("preview", () => guests.All(g => g.State.Preview == 121));
        if (!server.CancelSetup()) throw new Exception("cancel");
        await Wait("Back keeps all players", () => guests.All(g => g.State.Stage == Phase.Lobby && g.State.Count == 12));
        server.Start();
        server.Publish(server.State.WithHit(11,Hit.Spider) with {
            Setup=121, Stage=Phase.Play, Out=2048, Escaped=2, Routes=12, Car=default(CarState).Board(2,0).Board(3,1).Board(4,2).Board(5,3) });
        await Wait("high player bits", () => guests.All(g => !g.State.Alive(11) && !g.State.Alive(1) &&
            g.State.HitFor(11)==Hit.Spider && g.State.ExitFor(1)==3 && g.State.Riders==60 && g.State.Driver==2 && g.State.Alive(10)));
        foreach(var g in guests) g.SetLocal(view with { Held=1UL<<50, Prompt=7 });
        await Wait("11 spectator views", () => server.Snapshot().Skip(1).All(p => p.Held == 1UL<<50 && p.Prompt == 7));
        if (server.CancelSetup()) throw new Exception("rollback while playing");
    }
    finally { foreach(var g in guests) g.Dispose(); }
    return;
}
await LobbyTests.Connect(Wait);
using (var open = new Room("latehost"))
using (var extra = new Room("late"))
{
    open.Create(IPAddress.Loopback,2);
    open.Configure(false,0,0,true);
    await Wait("late invitation",()=>open.Invite!=null);
    if (!open.Start() || open.Accepting) throw new Exception("late join during setup");
    open.Publish(open.State with { Stage=Phase.Play, Setup=91, EnteredHouse=true, Day=4 });
    if (!open.Accepting) throw new Exception("closed during play");
    extra.Join(open.Invite);
    await Wait("late arrival on day 4",()=>extra.JoinedLate && extra.State.Day==4 && extra.AllowLateJoin);
    if(open.Accepting) throw new Exception("room over capacity");
    open.Send(new Change(Op.DayEnd,4));
    extra.Send(new Change(Op.RequestState,0));
    await Wait("late state request",()=>open.Next(out var entry) && entry.player==extra.Slot && entry.change.Op==Op.RequestState);
    if(!open.BeginCatchup(extra.Slot) || open.BeginCatchup(extra.Slot)) throw new Exception("snapshot gate");
    open.Send(new Change(Op.Synced,0),extra.Slot);
    await Wait("no events from before joining",()=>extra.Next(out var message) && message.change.Op==Op.Synced);
    // Only a seat that was played stays closed.
    extra.SetLocal(new Pose(0,0,0,0,1));
    await Wait("late arrival plays",()=>open.Snapshot()[extra.Slot].Ready);
    extra.Dispose();
    await Wait("late disconnect",()=>open.State.Count==1);
    if(open.Accepting) throw new Exception("slot reuse");
}

using (var one = new Room("solo"))
{
    one.Create(IPAddress.Loopback, 1);
    if (!one.Start() || one.State.Capacity != 1) throw new Exception("solo");
    Console.WriteLine("PASS solo");
}
using var host = new Room("Player_1");
host.Create(IPAddress.Loopback);
await Wait("invite", () => host.Invite != null);
var code = host.Invite;
if (!code.StartsWith("ORPHANS-R-",StringComparison.Ordinal) || code.Length!=98)
    throw new Exception("Invitation format");
Console.WriteLine("PASS Orphans invite");
var token=Convert.FromBase64String(code.Substring(10));
if (token.Length!=64 || token.Take(16).Any(v=>v!=0)) throw new Exception("expected local channel");
// Bad invites that must be rejected at parse time (FormatException)
var parseReject = new[]{"ORPHANS-9-"+code.Substring(10),"ORPHANS-A-"+code.Substring(10),"ORPHANS-7-"+code.Substring(10),"ORPHANS-8-"+code.Substring(10),"ORPHANS-6-"+code.Substring(10),"ORPHANS-5-"+code.Substring(10),"ORPHANS-"+code.Substring(10),"ORT2-"+code.Substring(10),code.Substring(1),new string('a',512)};
foreach (var bad in parseReject) {
    using var client=new Room();
    try { client.Join(bad); throw new Exception("Unexpected invite: " + bad.Substring(0, Math.Min(20, bad.Length))); }
    catch (FormatException) { }
}
Console.WriteLine("PASS legacy and malformed invites");
if(Room.Clean(" <Ada>\r\n_Ş ")!="Ada_Ş" || Room.Clean(new string('X',55)).Length!=16)
    throw new Exception("Nickname");
Console.WriteLine("PASS nickname validation");
foreach (int offset in new[] { 39, 84 })
{
    using var fake = new Room();
    var broken = code.ToCharArray(); broken[offset] = broken[offset] == 'A' ? 'B' : 'A';
    fake.Join(new string(broken));
    await Wait("reject " + offset, () => fake.Error != null && host.State.Count == 1);
}
using var b = new Room("Gökçe"); using var c = new Room(); using var d = new Room(); using var full = new Room();
b.Join(code); c.Join(code); d.Join(code);
await Wait("4 players", () => host.State.Count == 4 && b.State.Count == 4 && c.State.Count == 4 && d.State.Count == 4);
var dressed = default(Look).With(Part.Skin, 7).With(Part.Hair, 11).With(Part.Sleeve, 12).With(Part.Hat, 3).With(Part.Bag, 2);
var plain = default(Look).With(Part.Shirt, 4);
b.Wear(dressed);
host.Wear(plain);
await Wait("looks",()=> c.Look(b.Slot)==dressed && host.Look(b.Slot)==dressed && d.Look(0)==plain && b.Look(0)==plain);
b.Wear(default);
await Wait("reset look",()=> c.Look(b.Slot)==default && host.Look(b.Slot)==default);
Console.WriteLine("PASS everyone sees what the others wear");
host.Configure(true,80,10);
await Wait("host room rules",()=>b.SharedDay && c.LockedFov==80 && d.VoiceRange==10);
if(!b.Say("Hoş geldin!\n") || b.Say("flood")) throw new Exception("chat throttle");
foreach(var client in new[]{b,host,c,d})
    await Wait("authenticated guest chat " + client.Slot,()=>client.ReceiveMessage(out var msg) && msg.From==b.Slot && msg.Text=="Hoş geldin!");
if(!host.Say("Hello")) throw new Exception("host text");
foreach(var client in new[]{host,c,d,b})
    await Wait("host chat " + client.Slot,()=>client.ReceiveMessage(out var msg) && msg.From==0 && msg.Text=="Hello");
var sample = Enumerable.Range(0,Room.AudioSize).Select(i=>(byte)i).ToArray();
b.Speak(sample);
foreach(var client in new[]{host,c,d})
    await Wait("synthetic PCM " + client.Slot,()=>client.ReceiveMessage(out var msg) && msg.From==b.Slot && msg.Audio.SequenceEqual(sample));
if (b.ReceiveMessage(out _)) throw new Exception("voice loop");
Frame rangeFrame = Frame.Empty with { Stage=Phase.Play, Active=7, Out=4 };
rangeFrame.Players[1]=new Pose(0,0,11,0,1);
if(Room.Audible(rangeFrame,0,1,10) || !Room.Audible(rangeFrame,0,1,15) || Room.Audible(rangeFrame,2,0,15))
    throw new Exception("voice range");
host.Configure(false,0,0);
full.Join(code); await Wait("full", () => full.Error != null);
b.SetLocal(view);
await Wait("camera and light input", () => host.Snapshot()[b.Slot] == view);
if (!host.Start()) throw new Exception();
await Wait("start", () => d.State.Stage == Phase.Loading);
host.Publish(host.State with { Setup = Frame.Options(3, 2, 1, true, false), EnteredHouse = true });
await Wait("automatic guest setup", () => d.State.Setup == 74 && b.State.EnteredHouse);
host.Publish(new Frame(Phase.Play, 15, 0, 0, default, host.Snapshot()));
await Wait("camera and light snapshot", () => c.State.Stage == Phase.Play && d.State.Players[b.Slot] == view);
await Wait("aliases", () => d.Name(b.Slot) == "Gökçe" && host.Name(b.Slot) == "Gökçe" && c.Name(0) == "Player_1");
var door = new Change(Op.Flag, 651, new Pose(0, 0, 0, 0, 1));
b.Send(door);
await Wait("guest changes", () => host.Next(out var e) && e.player == b.Slot && e.change == door);
for (uint i = 0; i < 475; i++) host.Send(new Change(Op.Active, i), d.Slot);
host.Send(new Change(Op.Synced, 0), d.Slot);
uint seen = 0;
await Wait("ordered snapshot", () =>
{
    while (d.Next(out var entry))
    {
        if (entry.change.Op == Op.Synced) return seen == 475;
        if (entry.change.Id != seen++) throw new Exception("order");
    }
    return false;
});
var remote = new Pose(5, 4, 9, 75, 5) { HeadHeight = 84 };
c.SetLocal(remote);
await Wait("native head and crouch", () => host.Snapshot()[c.Slot] == remote);
var hinge = new Change(Op.Door, 38, new Pose(0, 1, 0, 0, 3) { HeadHeight = 33 });
host.Send(hinge, c.Slot);
await Wait("door orientation, tag and visibility", () => c.Next(out var angle) && angle.change == hinge);
var slider = new Change(Op.Slide, 38, new Pose(1, 2, 3, 0, 0));
host.Send(slider, c.Slot);
await Wait("drawer position", () => c.Next(out var offset) && offset.change == slider);
var visual = new Change(Op.Doll, 321, view);
host.Send(visual, c.Slot);
await Wait("host physics sample", () => c.Next(out var a) && a.change == visual);
for (int n = 0; n < BodyTrack.Parts; n++) b.Send(new Change(Op.Fall, (uint)(256 | b.Slot << 4 | n), view));
int pairs = 0;
await Wait("ordered player body samples", () =>
{
    while (host.Next(out var e))
    {
        if (e.player != b.Slot || e.change.Op != Op.Fall || e.change.Data != view ||
            e.change.Id != (uint)(256 | b.Slot << 4 | pairs++)) throw new Exception("Body sample order");
    }
    return pairs == BodyTrack.Parts;
});
var actor = new Change(Op.Actor, 501, new Pose(3, 2, -1, 15, 1));
host.Send(actor, c.Slot);
await Wait("native actor", () => c.Next(out var a) && a.change == actor);
host.Send(new Change(Op.DayEnd, 1), b.Slot);
await Wait("ordered day event", () => b.Next(out var h) && h.change == new Change(Op.DayEnd, 1));
if (c.Next(out _) || d.Next(out _)) throw new Exception("wrong event destination");
var fall = new Change(Op.Down, 1, default(Pose) with { Flags = (byte)Hit.Fall });
b.Send(fall);
await Wait("individual down", () => host.Next(out var e) && e.player == b.Slot && e.change == fall);
host.Publish(host.State.WithHit(b.Slot, Hit.Fall) with { Out = (byte)(1 << b.Slot) });
await Wait("one spectator", () => !b.State.Alive(b.Slot) && c.State.Alive(c.Slot) && c.State.Day == 1 && !c.State.AllOut);
await Wait("hit cause visible to other players", () => c.State.HitFor(b.Slot) == Hit.Fall &&
    d.State.HitFor(b.Slot) == Hit.Fall && d.State.HitFor(0) == Hit.None);
host.Publish(host.State.WithHit(b.Slot, Hit.None).WithHit(0, Hit.Granny) with { Out = 1 });
await Wait("host can spectate", () => !d.State.Alive(0) && d.State.Alive(d.Slot));
await Wait("host hit and guest recovery", () => b.State.HitFor(0) == Hit.Granny && b.State.HitFor(b.Slot) == Hit.None);
host.Publish(host.State with { Out = 15 });
await Wait("last death", () => b.State.AllOut);
host.Publish(host.State with { Out = 0, Hits = 0 });
var sound = new Change(Op.Sensor, 942, remote);
c.Send(sound);
await Wait("native trigger", () => host.Next(out var e) && e.player == c.Slot && e.change == sound);
var native = new Pose(12, 3, -10, 127, 9);
host.Publish(host.State with { Enemy = native, Clip = 4, ClipTime = .42f, ClipSpeed = 1.25f });
await Wait("native enemy and animation", () => b.State.Enemy == native && b.State.Clip == 4 &&
    b.State.ClipTime == .42f && b.State.ClipSpeed == 1.25f);
foreach (var frame in new[]{Frame.Empty with { Enemy = default(Pose) with { Pitch = -91 } }, Frame.Empty with { Setup = 161 }, Frame.Empty with { Active = 1, Out = (ushort)(1 << Frame.MaxPlayers) }, Frame.Empty with { Clip = 65 }, Frame.Empty with { ClipSpeed = float.NaN },
    Frame.Empty with { ClipTime = 1.1f }, Frame.Empty with { ClipSpeed = -999 }})
{
    try { Frame.Parse(frame.Pack()); throw new Exception("invalid animation accepted"); }
    catch (System.IO.InvalidDataException) { }
}
Console.WriteLine("PASS reject invalid animation values");
host.Publish(host.State with { Day = 2 });
await Wait("new day", () => b.State.Day == 2 && c.State.Day == 2 && d.State.Day == 2);
host.Publish(host.State with { Stage = Phase.Won, Exit = 3 });
await Wait("escape", () => c.State.Stage == Phase.Won && d.State.Exit == 3);
b.Dispose(); await Wait("disconnect", () => c.State.Count == 3);
using var late = new Room(); late.Join(code); await Wait("locked", () => late.Error != null);
host.Dispose(); await Wait("closed", () => c.Error != null && d.Error != null);
var bytes = Frame.Empty.Pack();
Array.Copy(BitConverter.GetBytes(float.NaN), 0, bytes, 5, 4);
try { Frame.Parse(bytes); throw new Exception("NaN"); } catch (System.IO.InvalidDataException) { Console.WriteLine("PASS invalid pose"); }
if (Environment.GetEnvironmentVariable("ORPHANS_VPN_TEST_ADDRESS") is string vpnAddress && vpnAddress.Length > 0)
    await VpnSocketTests.Run(Wait, vpnAddress);
