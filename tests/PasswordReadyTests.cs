using System;
using System.Net;
using System.Threading.Tasks;
using Orphans;

internal static class PasswordReadyTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    private static async Task Wait(string what, Func<bool> condition)
    {
        for (int i = 0; i < 80; i++)
        {
            if (condition()) return;
            await Task.Delay(100);
        }
        throw new TimeoutException(what);
    }

    private static async Task<string> Invite(Room host)
    {
        await Wait("password invite", () => host.Invite != null);
        return host.Invite;
    }

    internal static async Task RunAsync()
    {
        using (var host = new Room("password-host"))
        {
            host.Create(IPAddress.Loopback, 2, password: "correct horse");
            string code = await Invite(host);
            Check(code.StartsWith(InviteText.PasswordPrefix, StringComparison.Ordinal), "password invite prefix");
            Check(InviteText.Decode(code, out byte[] raw) && raw.Length == 65 && InviteText.RequiresPassword(raw), "password invite payload");
            Check(InviteText.Read(code, out _, out _, out _, out bool required) == PasteResult.Invite && required, "password invite parser");
            var draft = new JoinDraft();
            Check(draft.Paste(code) == PasteResult.Invite && draft.PasswordRequired, "password on invite");
            Check(draft.Paste("127.0.0.1") == PasteResult.Address && draft.PasswordRequired, "address paste reset password");
            using (var guest = new Room("password-guest"))
            {
                guest.Join(code, password: "correct horse");
                await Wait("password connection", () => guest.State.Count == 2 && host.State.Count == 2);
            }
        }
        Console.WriteLine("PASS password invite and correct password");

        using (var host = new Room("wrong-host"))
        {
            host.Create(IPAddress.Loopback, 2, password: "secret");
            string code = await Invite(host);
            using (var guest = new Room("wrong-guest"))
            {
                guest.Join(code, password: "wrong");
                await Wait("wrong password rejection", () => guest.Error == "Invalid password");
                Check(host.State.Count == 1, "wrong password occupied a room slot");
            }
            using (var guest = new Room("missing-guest"))
            {
                guest.Join(code);
                Check(guest.Error == "Password required", "missing password was not rejected locally");
            }
        }
        Console.WriteLine("PASS wrong and missing password rejection");

        using (var host = new Room("ready-host"))
        using (var guest = new Room("ready-guest"))
        {
            host.Create(IPAddress.Loopback, 2);
            string code = await Invite(host);
            guest.Join(code);
            await Wait("ready roster", () => host.State.Count == 2 && guest.State.Count == 2);
            Check(!host.StartReady(), "host started before guest ready");
            guest.SetLobbyReady(true);
            await Wait("ready propagation", () => host.ReadyCount == 2 && host.State.Players[guest.Slot].LobbyReady);
            await Wait("guest sees roster", () => guest.ReadyCount == 2 && guest.State.Players[guest.Slot].LobbyReady);
            guest.SetLobbyReady(false);
            await Wait("undo ready", () => host.ReadyCount == 1 && guest.ReadyCount == 1 && !host.StartReady());
            guest.SetLobbyReady(true);
            await Wait("ready again", () => host.ReadyCount == 2 && guest.ReadyCount == 2);
            Check(host.StartReady(), "host could not start after guest ready");
            Check(host.State.Stage == Phase.Loading, "ready start did not enter loading");
        }
        Console.WriteLine("PASS ready gate and synchronized start");
    }
}
