using System;
using System.Net;
using System.Threading.Tasks;
using Orphans;

// Opt-in integration test: set ORPHANS_VPN_TEST_ADDRESS to a local non-loopback
// VPN IPv4 address. Use an isolated direct-port.txt when another host is running.
static class VpnSocketTests
{
    public static async Task Run(Func<string, Func<bool>, Task> wait, string address)
    {
        using var host = new Room("vpn-host");
        host.Create(IPAddress.Any, 2, password: "vpn-test");
        await wait("vpn invitation", () => host.Invite != null);
        using var guest = new Room("vpn-guest");
        var draft = new JoinDraft();
        string text = InviteText.Format(host.Invite, RoomKind.Direct,
            address + ":" + DirectAddress.HostPort);
        if (draft.Paste(text) != PasteResult.Invite || !draft.Connect(guest, "vpn-test"))
            throw new Exception("VPN join setup failed");
        await wait("non-loopback VPN socket", () => host.State.Count == 2 && guest.State.Count == 2);
        if (host.Slot != 0 || guest.Slot < 1) throw new Exception("VPN slots invalid");
        Console.WriteLine("PASS non-loopback VPN socket and password");
    }
}
