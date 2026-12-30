using System;
using System.Net;
using System.Threading.Tasks;
using Orphans;

static class LobbyTests
{
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
    }

    static void VpnChoices()
    {
        static VpnAddress.Adapter Card(string name, string description, string ip, bool up=true)
            => new(name, description, up, IPAddress.Parse(ip));
        var choices = VpnAddress.Available(new[] {
            Card("Games","Famatech Radmin VPN Ethernet Adapter","26.0.0.11"),
            Card("Hamachi","LogMeIn Hamachi Virtual Ethernet Adapter","25.0.0.11"),
            Card("Ethernet 4","ZeroTier One Virtual Port","10.10.10.10"),
            Card("Tailscale","Tailscale Tunnel","100.64.0.10"),
            Card("Hamachi 2","","25.0.0.11"),
            Card("radminvpn","","26.0.0.12",false),
            Card("Hamachi","","169.254.40.1"),
            Card("Hamachi","","::1"),
            Card("Radmin VPN","","127.0.0.1"),
            Card("Tailscale","","192.0.2.12"),
            Card("Ethernet","physical","26.0.0.30"),
            Card("Wi-Fi","physical","192.0.2.21")
        });
        Check(choices.Length == 4 && choices[0].Provider == "Tailscale" &&
            choices[1].Provider == "Hamachi" && choices[2].Provider == "Radmin VPN" &&
            choices[3].Provider == "ZeroTier", "VPN adapter filtering");
        Check(VpnAddress.Next(Array.Empty<VpnAddress>(), "") == -1, "no fallback to public IP");
        var draft = new JoinDraft();
        string current = "";
        string code = InviteText.Prefix + Convert.ToBase64String(new byte[64]);
        for (int i=0; i<choices.Length; i++)
        {
            Check(VpnAddress.Next(choices, current) == i, "next address");
            var entry = choices[i];
            Check(InviteText.TryShare(RoomKind.Direct, entry.Address, out current, 42777), "VPN IP");
            var invite = InviteText.Format(code, RoomKind.Direct, current);
            Check(draft.Paste(invite)==PasteResult.Invite && draft.Kind==RoomKind.Direct &&
                draft.Address==entry.Address+":42777" && draft.Code==code, "VPN invite round trip");
        }
        Check(VpnAddress.Next(choices, current)==0, "VPN selector wraps");
        Console.WriteLine("PASS VPN selection, Radmin VPN, Hamachi, ZeroTier, Tailscale and invite port");
    }

    public static void Parse()
    {
        VpnChoices();
        using var steam = new SteamLobby { JoinPassword = "first" };
        steam.Leave();
        Check(steam.JoinPassword == "", "Steam password survived the host leaving");
        var editor = new JoinDraft();
        Check(InviteText.TryShare(RoomKind.Direct, "100.64.0.10", out string endpoint, 41500) &&
            endpoint == "100.64.0.10:41500", "custom direct host port");
        Check(InviteText.TryShare(RoomKind.Direct, "26.0.0.11", out endpoint, 42777) &&
            endpoint == "26.0.0.11:42777", "Radmin VPN custom port");
        Check(InviteText.TryShare(RoomKind.Direct, "25.0.0.11", out endpoint, 42778) &&
            endpoint == "25.0.0.11:42778", "Hamachi custom port");
        string portInvite = InviteText.Format(code: InviteText.Prefix + new string('A', 86) + "==",
            kind: RoomKind.Direct, shared: "26.0.0.11", hostPort: 42777);
        Check(portInvite.EndsWith("[DIRECT 26.0.0.11:42777]", StringComparison.Ordinal),
            "format uses selected host port");
        Check(InviteText.TryShare(RoomKind.Direct, "tcp://game.example.org:48712", out endpoint, 41500) &&
            endpoint == "game.example.org:48712", "explicit port precedence");
        string code = InviteText.Prefix + new string('A', 86) + "==";
        Check(editor.Paste("  \n" + code + "\n ") == PasteResult.Invite &&
            editor.Ready && editor.Kind == RoomKind.Direct && editor.Address == "", "plain 0.9.3 invite");
        Check(editor.Paste("ORPHANS-B-" + new string('A',86) + "==") == PasteResult.OtherVersion,
            "previous build blocked before connection");
        Check(editor.Paste("ORPHANS-old") == PasteResult.InvalidInvite &&
            editor.Paste(InviteText.Prefix + "short") == PasteResult.InvalidInvite &&
            editor.Paste(code + " " + code) == PasteResult.Multiple, "bad invite");
        string locked = InviteText.PasswordPrefix + Convert.ToBase64String(new byte[65]);
        string named = InviteText.Format(code, RoomKind.Direct, "orphans-ev.example");
        Check(editor.Paste(named) == PasteResult.Invite && editor.Address == "orphans-ev.example:38641" &&
            editor.Paste("orphans-ev.example") == PasteResult.Address, "invite prefix inside a hostname");
        Check(editor.Paste(named + " " + locked) == PasteResult.Multiple &&
            editor.Paste(locked + " " + code) == PasteResult.Multiple &&
            editor.Paste(code + " ORPHANS-R-short") == PasteResult.Invite, "only complete invites count twice");
        var gameLink = InviteText.Format(code, RoomKind.Direct, "tcp://a.example.org:25123");
        Check(editor.Paste("Join us! " + gameLink + "\n") == PasteResult.Invite &&
            editor.Code == code && editor.Address == "a.example.org:25123", "combined address");
        Check(editor.Paste(code) == PasteResult.Invite && editor.Address == "", "forget imported address");
        Check(editor.Paste("tcp://a.example.org:25123") == PasteResult.Address &&
            editor.Paste(code) == PasteResult.Invite && editor.Address == "a.example.org:25123", "address then invite");
        Check(editor.Paste(code + " [RELAY]") == PasteResult.InvalidInvite &&
            editor.Paste(code + " [LOCAL example.org]") == PasteResult.InvalidAddress &&
            editor.Paste(code + " [DIRECT 127.0.0.1:38641]") == PasteResult.InvalidAddress &&
            editor.Paste(code + " [DIRECT example.org:8888") == PasteResult.InvalidInvite, "invalid or conflicting destination");
        var relayBytes = new byte[64];
        relayBytes[0] = 1;
        string relayToken = InviteText.Prefix + Convert.ToBase64String(relayBytes);
        Check(editor.Paste(InviteText.Format(relayToken, RoomKind.Relay, "tcp://relay.example.org:23456")) == PasteResult.Invite &&
            editor.Kind == RoomKind.Relay && editor.Address == "relay.example.org:23456", "relay override");
        Check(editor.Paste(InviteText.Format(relayToken, RoomKind.Relay, "[2001:db8::5]:38642")) == PasteResult.Invite &&
            editor.Address == "[2001:db8::5]:38642", "IPv6 relay");
        Check(editor.Paste(InviteText.Format(relayToken, RoomKind.Relay, ""), "localhost:38642") == PasteResult.Invite &&
            editor.Address == "localhost:38642", "relay default");
        Check(editor.Paste(InviteText.Format(code, RoomKind.Local, "")) == PasteResult.Invite &&
            editor.Kind == RoomKind.Local && editor.Address == "", "local invite");
        editor.Reset();
        Check(!editor.Ready && editor.Address == "", "discard invite");
        Console.WriteLine("PASS invitation mode, clipboard and destination selection");
    }

    public static async Task Connect(Func<string,Func<bool>,Task> wait)
    {
        // Isolated loopback host, exercising the direct guest handshake.
        using var direct = new Room("owner");
        direct.Create(IPAddress.Loopback, 3);
        await wait("direct test lobby", () => direct.Invite != null);
        var entry = new JoinDraft();
        string directText = InviteText.Format(direct.Invite, RoomKind.Direct, "");
        Check(entry.Paste(directText) == PasteResult.Invite, "direct mode");
        using (var first = new Room("first"))
        {
            Check(!entry.Connect(first), "missing address must not route to loopback");
            Check(entry.Paste("tcp://127.0.0.1:38641") == PasteResult.Address && entry.Connect(first), "connect by IP");
            await wait("direct guest", () => first.State.Count == 2 && direct.State.Count == 2);
            using var other = new Room("second");
            var local = new JoinDraft();
            Check(local.Paste(InviteText.Format(direct.Invite, RoomKind.Local, "")) == PasteResult.Invite && local.Connect(other), "local");
            await wait("local guest and direct guest", () => first.State.Count == 3 && other.State.Count == 3);
            using var overflow = new Room("overflow");
            Check(entry.Connect(overflow), "try full room");
            await wait("full room response", () => overflow.Error == "Room full" && direct.State.Count == 3);
        }
        await wait("disconnect before retry", () => direct.State.Count == 1);
        using var retry = new Room("retry");
        Check(entry.Connect(retry), "retry");
        await wait("same invite retry", () => retry.State.Count == 2 && direct.Name(retry.Slot) == "retry");
        Check(direct.Start(), "start");
        await wait("direct start", () => retry.State.Stage == Phase.Loading);
        Check(direct.CancelSetup(), "back");
        await wait("direct back", () => retry.State.Stage == Phase.Lobby && retry.State.Count == 2);
    }
}
