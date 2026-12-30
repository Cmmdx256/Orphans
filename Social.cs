using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
namespace Orphans;

// Read only the game's existing Steamworks session. No Steam initialization, login or chat sending.
internal sealed class Social
{
    const string Api = "steam_api64";
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SteamClient();
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern int SteamAPI_GetHSteamPipe();
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern int SteamAPI_GetHSteamUser();
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SteamAPI_ISteamClient_GetISteamFriends(IntPtr client, int user, int pipe, string version);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SteamAPI_ISteamFriends_GetPersonaName(IntPtr self);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern int SteamAPI_ISteamFriends_GetFriendCount(IntPtr self, int flags);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern ulong SteamAPI_ISteamFriends_GetFriendByIndex(IntPtr self, int index, int flags);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern int SteamAPI_ISteamFriends_GetFriendPersonaState(IntPtr self, ulong id);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SteamAPI_ISteamFriends_GetFriendPersonaName(IntPtr self, ulong id);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)][return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamFriends_GetFriendGamePlayed(IntPtr self, ulong id, out Info info);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern void SteamAPI_ISteamFriends_ActivateGameOverlayToUser(IntPtr self, string dialog, ulong id);
    [StructLayout(LayoutKind.Sequential)] struct Info { public ulong Game; public uint Address; public ushort Port, Query; public ulong Lobby; }
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SteamAPI_ISteamClient_GetISteamUser(IntPtr client, int user, int pipe, string version);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)][return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamUser_BLoggedOn(IntPtr self);
    IntPtr friends;
    public string Persona = "";
    public List<(string name, ulong id, bool granny)> Online { get; private set; } = new();
    List<(string name, ulong id, bool granny)> pending = new();
    const int Immediate = 4;
    int index, count;
    public bool Connect()
    {
        try
        {
            int user = SteamAPI_GetHSteamUser(), pipe = SteamAPI_GetHSteamPipe();
            if (user <= 0 || pipe <= 0) return false;
            var client = SteamClient(); if (client == IntPtr.Zero) return false;
            var account = SteamAPI_ISteamClient_GetISteamUser(client, user, pipe, "SteamUser019"); if (account == IntPtr.Zero || !SteamAPI_ISteamUser_BLoggedOn(account)) return false; friends = SteamAPI_ISteamClient_GetISteamFriends(client, user, pipe, "SteamFriends015");
            if (friends == IntPtr.Zero) return false;
            Persona = Named(Marshal.PtrToStringUTF8(SteamAPI_ISteamFriends_GetPersonaName(friends)));
            return true;
        }
        catch (Exception) { friends = IntPtr.Zero; Persona = ""; return false; }
    }
    // A name made only of symbols or emoji cleans to nothing.
    internal static string Named(string raw)
    {
        var name = Room.Clean(raw);
        return name.Length > 0 ? name : "Steam";
    }
    public void Refresh()
    {
        if (friends == IntPtr.Zero || index < count) return;
        index = count = 0;
        pending.Clear();
        try { count = Math.Clamp(SteamAPI_ISteamFriends_GetFriendCount(friends, Immediate), 0, 2000); }
        catch (Exception) { count = 0; }
        if (count == 0) Online.Clear();
    }

    // Stay on the Steam thread, but avoid walking thousands of entries during
    // the button click. Swap in a complete page so names don't jump each frame.
    public void Tick()
    {
        if (friends == IntPtr.Zero || index >= count) return;
        try
        {
            int end = Math.Min(count, index + 16);
            for (; index < end; index++)
            {
                ulong id = SteamAPI_ISteamFriends_GetFriendByIndex(friends, index, Immediate);
                if (id == 0 || SteamAPI_ISteamFriends_GetFriendPersonaState(friends, id) == 0) continue;
                bool playing = SteamAPI_ISteamFriends_GetFriendGamePlayed(friends, id, out var info) && (uint)info.Game == 962400;
                pending.Add((Named(Marshal.PtrToStringUTF8(SteamAPI_ISteamFriends_GetFriendPersonaName(friends, id))), id, playing));
            }
            if (index < count) return;
            pending.Sort((a, b) => a.granny == b.granny ? string.CompareOrdinal(a.name, b.name) : b.granny.CompareTo(a.granny));
            (Online, pending) = (pending, Online);
        }
        catch (Exception) { index = count = 0; Online.Clear(); }
    }
    internal ulong LobbyOf(ulong id)
    {
        if (friends == IntPtr.Zero || id == 0) return 0;
        try
        {
            if (SteamAPI_ISteamFriends_GetFriendGamePlayed(friends,id,out var info) && (uint)info.Game == 962400)
                return info.Lobby;
        }
        catch (Exception) { }
        return 0;
    }
    public void OpenChat(int row)
    {
        if (friends == IntPtr.Zero || row < 0 || row >= Online.Count) return;
        try { SteamAPI_ISteamFriends_ActivateGameOverlayToUser(friends, "chat", Online[row].id); }
        catch (Exception) { Online.Clear(); }
    }
}

// Screen logic that needs no Unity, so the tests can run it.
internal static class InterfaceText
{
    // Half the height that reacts to the mouse around a line of text.
    public static float Reach(float height, float pitch) =>
        Math.Min(Math.Max(11, height * .54f), pitch > 0 ? pitch / 2 : float.MaxValue);

    // Keep both ends: the end of a long address says where it really leads.
    internal static string Elide(string text, int limit) => text.Length <= limit ? text :
        text[..((limit - 3) / 2)] + "..." + text[^(limit - 3 - (limit - 3) / 2)..];

    // Typed input rejects control characters, so pasted input drops them too.
    internal static string SingleLine(string text) => new string(text.Where(c => !char.IsControl(c)).ToArray());

    internal static (string English, string Turkish) RoomError(string reason)
    {
        bool Is(string start) => reason.StartsWith(start, StringComparison.Ordinal);
        if (Is("Cannot open room")) return ("Cannot open room", "Oda açılamadı");
        if (Is("Room closed")) return ("Room closed", "Oda kapandı");
        if (Is("Removed from the room")) return ("Removed from the room", "Kurucu seni odadan çıkardı");
        if (Is("Relay unavailable")) return ("Relay unavailable", "Aktarıcıya ulaşılamadı");
        if (Is("Sync queue full")) return ("Sync queue full", "Eşitleme kuyruğu doldu");
        if (Is("Room full")) return ("Room full", "Oda dolu");
        if (Is("Password required")) return ("Password required", "Şifre gerekli");
        if (Is("Invalid password")) return ("Invalid password", "Şifre hatalı");
        if (Is("Too many attempts")) return ("Too many tries. Wait a while", "Çok fazla deneme. Biraz bekle");
        if (Is("Invite does not require a password")) return ("Invite does not require a password", "Davet şifre gerektirmiyor");
        if (Is("Host unreachable")) return ("Check host and port", "Adresi ve portu kontrol et");
        if (Is("No room there")) return ("No open room on that port", "O portta açık oda yok");
        if (Is("Connection timed out")) return ("No answer. Check VPN and firewall", "Yanıt yok. VPN ve güvenlik duvarına bak");
        if (Is("Invite expired")) return ("Ask for a fresh invite", "Yeni bir davet iste");
        if (Is("Relay room unavailable")) return ("Check relay and room", "Aktarıcıyı ve odayı kontrol et");
        return ("Check room and invite", "Odayı ve daveti kontrol et");
    }

    // Exception names and Steam result numbers mean nothing to a player.
    internal static (string English, string Turkish) SteamError(string error) => error switch
    {
        "Steam user/pipe unavailable" or "Steam client unavailable" or "Steam lobby/utils interfaces unavailable" =>
            ("Steam is unavailable", "Steam kullanılamıyor"),
        "Steam user not logged in" => ("Sign in to Steam", "Steam oturumu aç"),
        "Steam lobby call failed" => ("Steam request failed", "Steam isteği başarısız"),
        "Steam lobby creation failed" or "Steam lobby was not created" =>
            ("Could not create Steam lobby", "Steam lobisi oluşturulamadı"),
        "Steam lobby join failed" or "Steam lobby join was rejected" =>
            ("Could not join Steam lobby", "Steam lobisine katılınamadı"),
        "Steam lobby list failed" or "Steam lobby list was rejected" =>
            ("Could not list Steam lobbies", "Steam lobileri alınamadı"),
        "Steam host left" => ("Steam host left", "Steam kurucusu ayrıldı"),
        "Incompatible or unavailable lobby" => ("Incompatible or unavailable lobby", "Lobi uyumsuz ya da kapalı"),
        "No open lobby for this host" => ("No open lobby for this host", "Bu kurucunun açık lobisi yok"),
        _ => ("Steam error", "Steam hatası")
    };
}

// Removing a player takes a second press on the same seat and name within three seconds.
internal sealed class RemoveConfirm
{
    int seat = -1, players;
    string name;
    float until;
    public bool Armed(int slot, string who, int roster, float now)
    {
        // A changed list, another person in the seat or a late answer forgets the request.
        if (roster != players || now >= until || slot == seat && who != name) seat = -1;
        return slot >= 0 && slot == seat;
    }
    public bool Press(int slot, string who, int roster, float now)
    {
        if (Armed(slot, who, roster, now)) { seat = -1; return true; }
        (seat, name, players, until) = (slot, who, roster, now + 3);
        return false;
    }
    public void Clear() => seat = -1;
}
