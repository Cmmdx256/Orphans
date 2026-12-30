using System;
using Orphans;
using System.Net;
using System.Threading.Tasks;

internal static class SteamLobbyTests
{
    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static async Task Transport()
    {
        using var host = new Room("Host");
        host.Create(IPAddress.Loopback, 2, password:"alpha", steam:true);
        async Task Until(Func<bool> check)
        {
            for (int i=0;i<200 && !check();i++) await Task.Delay(25);
            Check(check(),"Steam transport timeout");
        }
        await Until(()=>host.Invite != null);
        Check(!host.GetStatus().Listening && host.GetStatus().Transport=="Steam","Steam opened TCP");
        foreach (ulong trial in new ulong[]{1,2})
        {
            using var guest = new Room("Guest");
            SteamLink other=null;
            using var link = new SteamLink(21,trial,true,b=>other.Receive(b));
            using var remote = other = new SteamLink(21,trial,false,b=>link.Receive(b));
            Check(!link.Receive(new byte[20]),"Unrelated lobby packet");
            host.AcceptSteam(remote);
            guest.Join(host.Invite, password:trial==1?"bad":"alpha",steam:link);
            await Until(()=>guest.Slot>0 || guest.Error!=null);
            if (trial==1) { Check(guest.Error=="Invalid password","password rejection"); continue; }
            Check(guest.Slot==1 && host.State.Count==2 && !host.StartReady(),"Steam ready guard");
            guest.SetLobbyReady(true);
            await Until(()=>host.ReadyCount==2);
            Check(host.StartReady(),"Steam start");
            await Until(()=>guest.State.Stage==Phase.Loading && guest.Name(0)=="Host");
        }
        await Until(()=>host.State.Count==1);
        Console.WriteLine("PASS simulated Steam reliable packets with real TLS, retry, ready, start and close");
    }
    internal static void Run()
    {
        Check(SteamLobby.TryParseLobbyId("123456789", out ulong id) && id == 123456789, "numeric lobby ID");
        Check(SteamLobby.TryParseLobbyId("steam://invite/962400/123456789", out id) && id == 123456789, "Steam invite URL");
        Check(SteamLobby.TryParseLobbyId("invite steam://invite/962400/123456789/extra", out id) && id == 123456789, "Steam invite URL suffix");
        foreach (string invalid in new[] { "", "0", "abc", "steam://invite/123/456" })
            Check(!SteamLobby.TryParseLobbyId(invalid, out _), "invalid lobby ID accepted: " + invalid);
        Check(SteamLobby.TryParseLobbyId("steam://joinlobby/962400/123456789/77", out id) && id == 123456789, "Steam join URL");
        Check(SteamLobby.LaunchLobby(new[]{"game","+connect_lobby","123456789"})==123456789,"launch ID");
        Check(SteamLobby.LaunchLobby(new[]{"game","+connect_lobby"})==0,"incomplete launch ID");
        Console.WriteLine("PASS Steam Lobby ID and join links");
    }
}
