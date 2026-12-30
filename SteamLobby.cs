using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Linq;
using System.Security.Cryptography;

namespace Orphans;

internal sealed record SteamLobbyInfo(ulong Id, ulong Owner, string Host, string Name, string Version,
    string Session, int Members, int Limit, bool Password);

// Lobby metadata is public. The TLS invitation is only sent through owner member data.
internal sealed class SteamLobby : IDisposable
{
    const string Api = "steam_api64";
    internal const string CurrentVersion = "0.13.7";

    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SteamClient();
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern int SteamAPI_GetHSteamPipe();
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern int SteamAPI_GetHSteamUser();
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern void SteamAPI_RunCallbacks();
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SteamAPI_ISteamClient_GetISteamUser(IntPtr client, int user, int pipe, string version);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SteamAPI_ISteamClient_GetISteamMatchmaking(IntPtr client, int user, int pipe, string version);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SteamAPI_ISteamClient_GetISteamUtils(IntPtr client, int pipe, string version);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)][return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamUser_BLoggedOn(IntPtr self);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern ulong SteamAPI_ISteamUser_GetSteamID(IntPtr self);

    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern ulong SteamAPI_ISteamMatchmaking_CreateLobby(IntPtr self, int type, int maxMembers);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern ulong SteamAPI_ISteamMatchmaking_JoinLobby(IntPtr self, ulong lobby);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern ulong SteamAPI_ISteamMatchmaking_RequestLobbyList(IntPtr self);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern ulong SteamAPI_ISteamMatchmaking_GetLobbyByIndex(IntPtr self, int index);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern ulong SteamAPI_ISteamMatchmaking_GetLobbyOwner(IntPtr self, ulong lobby);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern int SteamAPI_ISteamMatchmaking_GetNumLobbyMembers(IntPtr self, ulong lobby);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern int SteamAPI_ISteamMatchmaking_GetLobbyMemberLimit(IntPtr self, ulong lobby);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern IntPtr SteamAPI_ISteamMatchmaking_GetLobbyData(IntPtr self, ulong lobby, string key);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)][return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamMatchmaking_SetLobbyData(IntPtr self, ulong lobby, string key, [MarshalAs(UnmanagedType.LPUTF8Str)] string value);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)][return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamMatchmaking_InviteUserToLobby(IntPtr self, ulong lobby, ulong friend);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern void SteamAPI_ISteamMatchmaking_LeaveLobby(IntPtr self, ulong lobby);
    [DllImport(Api)][return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamMatchmaking_RequestLobbyData(IntPtr self, ulong lobby);
    [DllImport(Api)][return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamNetworking_IsP2PPacketAvailable(IntPtr self, out uint length, int channel);
    [DllImport(Api)] static extern ulong SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex(IntPtr self, ulong lobby, int index);
    [DllImport(Api)] static extern void SteamAPI_ISteamMatchmaking_SetLobbyMemberData(IntPtr self, ulong lobby, string key, string value);
    [DllImport(Api)] static extern IntPtr SteamAPI_ISteamMatchmaking_GetLobbyMemberData(IntPtr self, ulong lobby, ulong user, string key);
    [DllImport(Api)] static extern void SteamAPI_ISteamMatchmaking_AddRequestLobbyListStringFilter(IntPtr self, string key, string value, int compare);
    [DllImport(Api)] static extern void SteamAPI_ISteamMatchmaking_AddRequestLobbyListDistanceFilter(IntPtr self, int distance);
    [DllImport(Api)][return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamMatchmaking_SetLobbyJoinable(IntPtr self, ulong lobby, [MarshalAs(UnmanagedType.I1)] bool joinable);
    [DllImport(Api)] static extern IntPtr SteamAPI_ISteamClient_GetISteamNetworking(IntPtr self, int user, int pipe, string version);
    [DllImport(Api)][return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamNetworking_SendP2PPacket(IntPtr self, ulong to, byte[] bytes, uint length, int reliability, int channel);
    [DllImport(Api)][return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamNetworking_ReadP2PPacket(IntPtr self, [Out] byte[] bytes, uint length, out uint received, out ulong from, int channel);
    [DllImport(Api)][return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamNetworking_AcceptP2PSessionWithUser(IntPtr self, ulong peer);
    [DllImport(Api)][return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamNetworking_CloseP2PChannelWithUser(IntPtr self, ulong peer, int channel);

    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)][return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamUtils_IsAPICallCompleted(IntPtr self, ulong call, [MarshalAs(UnmanagedType.I1)] out bool failed);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)][return: MarshalAs(UnmanagedType.I1)] static extern bool SteamAPI_ISteamUtils_GetAPICallResult(IntPtr self,
        ulong call, IntPtr buffer, int size, int expected, [MarshalAs(UnmanagedType.I1)] out bool failed);
    [DllImport(Api, CallingConvention = CallingConvention.Cdecl)] static extern int SteamAPI_ISteamUtils_GetAPICallFailureReason(IntPtr self, ulong call);

    [StructLayout(LayoutKind.Sequential)] struct LobbyCreatedResult { public int Result; public ulong Lobby; }
    [StructLayout(LayoutKind.Sequential)] struct LobbyEnterResult { public ulong Lobby; public uint Permissions; public byte Locked; public uint Response; }
    [StructLayout(LayoutKind.Sequential)] struct LobbyListResult { public uint Count; }

    enum Pending { None, Create, Join, List }
    IntPtr matchmaking, utils;
    ulong steamId, call, pendingLobby, ownerFilter;
    Pending pending;
    string invitePayload = "";
    const int Channel = 1468;
    readonly byte[] packet = new byte[1024 * 1024];
    readonly Dictionary<ulong, SteamLink> links = new();
    HashSet<ulong> members = new();
    IntPtr network;
    DateTime nextRoster, deadline;
    bool? joinable;
    bool cancelled;
    readonly Dictionary<ulong,DateTime> friendLobbies = new();
    DateTime nextFriend;
    public void IncludeFriend(ulong lobby)
    {
        if (lobby == 0 || !Connected || friendLobbies.ContainsKey(lobby) || friendLobbies.Count >= 50) return;
        if (SteamAPI_ISteamMatchmaking_RequestLobbyData(matchmaking,lobby))
            friendLobbies.Add(lobby,DateTime.UtcNow.AddSeconds(8));
    }
    void MergeFriends()
    {
        if (!Listed || friendLobbies.Count == 0 || DateTime.UtcNow < nextFriend) return;
        nextFriend = DateTime.UtcNow.AddMilliseconds(500);
        foreach (var entry in friendLobbies.ToArray())
        {
            if (entry.Value < DateTime.UtcNow || Lobbies.Any(l => l.Id == entry.Key))
            { friendLobbies.Remove(entry.Key); continue; }
            if (!ReadInfo(entry.Key,out var info)) continue;
            Lobbies.Insert(0,info);
            friendLobbies.Remove(entry.Key);
        }
    }

    public bool Connected => matchmaking != IntPtr.Zero && utils != IntPtr.Zero;
    public bool Busy => pending != Pending.None;
    public bool Created { get; private set; }
    public bool Joined { get; private set; }
    public bool Listed { get; private set; }
    public bool Host { get; private set; }
    public ulong LobbyId { get; private set; }
    public ulong SteamId => steamId;
    public ulong HostId { get; private set; }
    public string Error { get; private set; } = "";
    public string InvitePayload => invitePayload;
    public string Session { get; private set; } = "";
    public bool PasswordRequired { get; private set; }
    public string JoinPassword { get; set; } = "";
    public int Capacity { get; private set; } = 4;
    public List<SteamLobbyInfo> Lobbies { get; private set; } = new();

    public bool Connect()
    {
        if (Connected) return true;
        try
        {
            int user = SteamAPI_GetHSteamUser(), pipe = SteamAPI_GetHSteamPipe();
            if (user <= 0 || pipe <= 0) { Error = "Steam user/pipe unavailable"; return false; }
            IntPtr client = SteamClient();
            if (client == IntPtr.Zero) { Error = "Steam client unavailable"; return false; }
            IntPtr account = SteamAPI_ISteamClient_GetISteamUser(client, user, pipe, "SteamUser019");
            if (account == IntPtr.Zero || !SteamAPI_ISteamUser_BLoggedOn(account)) { Error = "Steam user not logged in"; return false; }
            steamId = SteamAPI_ISteamUser_GetSteamID(account);
            network = SteamAPI_ISteamClient_GetISteamNetworking(client, user, pipe, "SteamNetworking005");
            matchmaking = FirstInterface(client, user, pipe, "SteamMatchmaking009", "SteamMatchmaking008");
            utils = FirstInterface(client, user, pipe, "SteamUtils010", "SteamUtils009", "SteamUtils008");
            if (network == IntPtr.Zero || steamId == 0 || matchmaking == IntPtr.Zero || utils == IntPtr.Zero)
            {
                matchmaking = utils = IntPtr.Zero;
                Error = "Steam lobby/utils interfaces unavailable";
                return false;
            }
            Error = "";
            return true;
        }
        catch (Exception e) { matchmaking = utils = IntPtr.Zero; Error = e.GetType().Name; return false; }
    }

    static IntPtr FirstInterface(IntPtr client, int user, int pipe, params string[] versions)
    {
        foreach (string version in versions)
        {
            IntPtr result = version.StartsWith("SteamMatchmaking", StringComparison.Ordinal)
                ? SteamAPI_ISteamClient_GetISteamMatchmaking(client, user, pipe, version)
                : SteamAPI_ISteamClient_GetISteamUtils(client, pipe, version);
            if (result != IntPtr.Zero) return result;
        }
        return IntPtr.Zero;
    }

    public bool CreateLobby(int type, int maxMembers)
    {
        if (!Connect() || Busy || type is < 1 or > 2) return false;
        Created = Joined = Listed = false;
        Error = "";
        call = SteamAPI_ISteamMatchmaking_CreateLobby(matchmaking, type, Math.Clamp(maxMembers, 1, 12));
        if (call == 0) { Error = "Steam lobby call failed"; return false; }
        cancelled = false;
        pending = Pending.Create;
        return true;
    }

    public bool JoinLobby(ulong lobby)
    {
        if (!Connect() || Busy || lobby == 0) return false;
        Created = Joined = Listed = false;
        Error = "";
        pendingLobby = lobby;
        call = SteamAPI_ISteamMatchmaking_JoinLobby(matchmaking, lobby);
        if (call == 0) { Error = "Steam lobby call failed"; return false; }
        cancelled = false;
        pending = Pending.Join;
        return true;
    }

    public bool RequestList(ulong owner = 0)
    {
        if (!Connect() || Busy) return false;
        Created = Joined = Listed = false;
        Error = "";
        friendLobbies.Clear();
        ownerFilter = owner;
        cancelled = false;
        SteamAPI_ISteamMatchmaking_AddRequestLobbyListDistanceFilter(matchmaking, 3);
        SteamAPI_ISteamMatchmaking_AddRequestLobbyListStringFilter(matchmaking, "orphans.version", CurrentVersion, 0);
        if (owner != 0) SteamAPI_ISteamMatchmaking_AddRequestLobbyListStringFilter(matchmaking, "orphans.host", owner.ToString(), 0);
        call = SteamAPI_ISteamMatchmaking_RequestLobbyList(matchmaking);
        if (call == 0) { Error = "Steam lobby list failed"; return false; }
        pending = Pending.List;
        return true;
    }

    public void Tick(Room room)
    {
        if (!Connect()) return;
        try { SteamAPI_RunCallbacks(); } catch { }
        if (pending != Pending.None)
        {
            try
            {
                if (SteamAPI_ISteamUtils_IsAPICallCompleted(utils, call, out bool failed))
                {
                    FinishCall();
                    if (cancelled) Leave();
                }
            }
            catch (Exception e) { Error = e.GetType().Name; pending = Pending.None; call = 0; }
            return;
        }
        if (LobbyId == 0) { MergeFriends(); return; }
        if (Host && room?.Steam == true)
        {
            bool open = room.Accepting;
            if (joinable != open && SteamAPI_ISteamMatchmaking_SetLobbyJoinable(matchmaking, LobbyId, open)) joinable = open;
            if (invitePayload.Length == 0 && room.Invite != null)
            {
                SteamAPI_ISteamMatchmaking_SetLobbyMemberData(matchmaking, LobbyId, "orphans.ticket", room.Invite);
                invitePayload = room.Invite;
            }
        }
        if (DateTime.UtcNow >= nextRoster)
        {
            nextRoster = DateTime.UtcNow.AddMilliseconds(400);
            if (!Host && HostId == 0) ReadCurrent();
            if (HostId != 0 && SteamAPI_ISteamMatchmaking_GetLobbyOwner(matchmaking, LobbyId) != HostId)
            {
                Leave();
                Error = "Steam host left";
                if (room != null) room.Error = "Room closed";
                return;
            }
            if (!Host && invitePayload.Length == 0)
            {
                if (HostId != 0)
                {
                    var value = SteamAPI_ISteamMatchmaking_GetLobbyMemberData(matchmaking, LobbyId, HostId, "orphans.ticket");
                    var code = Marshal.PtrToStringUTF8(value);
                    if (InviteText.Decode(code, out var raw) && !raw.Take(16).Any(x => x != 0)
                        && InviteText.RequiresPassword(raw) == PasswordRequired) invitePayload = code;
                }
                if (DateTime.UtcNow > deadline && invitePayload.Length == 0)
                { Leave(); Error = "Incompatible or unavailable lobby"; return; }
            }
            RefreshMembers();
        }
        if (room?.Steam == true) ReadPackets(room);
    }

    void FinishCall()
    {
        Pending completed = pending;
        pending = Pending.None;
        ulong finishedCall = call;
        call = 0;
        switch (completed)
        {
            case Pending.Create:
                if (TryResult(finishedCall, 513, out LobbyCreatedResult created, out bool createFailed) &&
                    !createFailed && created.Result == 1 && created.Lobby != 0)
                {
                    LobbyId = created.Lobby;
                    Host = true;
                    Created = true;
                }
                else Error = createFailed ? "Steam lobby creation failed" : "Steam lobby was not created";
                break;
            case Pending.Join:
                if (TryResult(finishedCall, 504, out LobbyEnterResult entered, out bool joinFailed) &&
                    !joinFailed && entered.Response == 1 && entered.Lobby == pendingLobby)
                {
                    LobbyId = entered.Lobby;
                    Host = false;
                    Joined = true;
                    deadline = DateTime.UtcNow.AddSeconds(15);
                    ReadCurrent();
                }
                else Error = joinFailed ? "Steam lobby join failed" : "Steam lobby join was rejected";
                break;
            case Pending.List:
                if (TryResult(finishedCall, 510, out LobbyListResult list, out bool listFailed) && !listFailed)
                {
                    var found = new List<SteamLobbyInfo>();
                    int count = (int)Math.Min(list.Count, 50);
                    for (int i = 0; i < count; i++)
                    {
                        ulong id = SteamAPI_ISteamMatchmaking_GetLobbyByIndex(matchmaking, i);
                        if (id != 0 && ReadInfo(id, out var info)) found.Add(info);
                    }
                    Lobbies = found;
                    Listed = true;
                    if (!cancelled && ownerFilter != 0)
                    {
                        ulong wanted = ownerFilter;
                        ownerFilter = 0;
                        foreach (var info in found)
                            if (info.Host == wanted.ToString()) { JoinLobby(info.Id); return; }
                        Error = "No open lobby for this host";
                    }
                }
                else Error = listFailed ? "Steam lobby list failed" : "Steam lobby list was rejected";
                break;
        }
    }

    bool TryResult<T>(ulong finishedCall, int expected, out T value, out bool failed)
    {
        value = default;
        failed = true;
        int size = Marshal.SizeOf<T>();
        IntPtr buffer = Marshal.AllocHGlobal(size);
        try
        {
            if (!SteamAPI_ISteamUtils_GetAPICallResult(utils, finishedCall, buffer, size, expected, out failed))
            {
                Error = "Steam call result " + SteamAPI_ISteamUtils_GetAPICallFailureReason(utils, finishedCall);
                return false;
            }
            value = Marshal.PtrToStructure<T>(buffer);
            return true;
        }
        catch (Exception e) { Error = e.GetType().Name; return false; }
        finally { Marshal.FreeHGlobal(buffer); }
    }

    static string Data(IntPtr matchmaking, ulong lobby, string key)
    {
        IntPtr value = SteamAPI_ISteamMatchmaking_GetLobbyData(matchmaking, lobby, key);
        return value == IntPtr.Zero ? "" : Marshal.PtrToStringUTF8(value) ?? "";
    }

    bool ReadInfo(ulong lobby, out SteamLobbyInfo info)
    {
        info = null;
        try
        {
            if (Data(matchmaking, lobby, "orphans.game") != "1") return false;
            string version = Data(matchmaking, lobby, "orphans.version");
            if (version != CurrentVersion) return false;
            info = new SteamLobbyInfo(lobby, SteamAPI_ISteamMatchmaking_GetLobbyOwner(matchmaking, lobby),
                Data(matchmaking, lobby, "orphans.host"), Room.Clean(Data(matchmaking, lobby, "orphans.name")), version,
                Data(matchmaking, lobby, "orphans.session"),
                SteamAPI_ISteamMatchmaking_GetNumLobbyMembers(matchmaking, lobby),
                SteamAPI_ISteamMatchmaking_GetLobbyMemberLimit(matchmaking, lobby),
                Data(matchmaking, lobby, "orphans.password") == "1");
            return true;
        }
        catch (Exception) { return false; }
    }

    void ReadCurrent()
    {
        if (!ReadInfo(LobbyId, out var info)) return;
        if (!ulong.TryParse(info.Host, out ulong host) || host == 0 || info.Owner != host || host == steamId) return;
        HostId = host;
        Session = info.Session;
        PasswordRequired = info.Password;
        Capacity = info.Limit;
    }

    public bool SetMetadata(string name, bool password, int capacity, string session)
    {
        if (LobbyId == 0 || !Host) return false;
        try
        {
            bool ok = SteamAPI_ISteamMatchmaking_SetLobbyData(matchmaking, LobbyId, "orphans.game", "1") &&
                SteamAPI_ISteamMatchmaking_SetLobbyData(matchmaking, LobbyId, "orphans.version", CurrentVersion) &&
                SteamAPI_ISteamMatchmaking_SetLobbyData(matchmaking, LobbyId, "orphans.host", steamId.ToString()) &&
                SteamAPI_ISteamMatchmaking_SetLobbyData(matchmaking, LobbyId, "orphans.name", Room.Clean(name)) &&
                SteamAPI_ISteamMatchmaking_SetLobbyData(matchmaking, LobbyId, "orphans.password", password ? "1" : "0") &&
                SteamAPI_ISteamMatchmaking_SetLobbyData(matchmaking, LobbyId, "orphans.session", session) &&
                SteamAPI_ISteamMatchmaking_SetLobbyData(matchmaking, LobbyId, "orphans.capacity", capacity.ToString());
            if (!ok) return false;
            Session = session;
            HostId = steamId;
            PasswordRequired = password;
            Capacity = capacity;
            return true;
        }
        catch (Exception e) { Error = e.GetType().Name; return false; }
    }

    void RefreshMembers()
    {
        var valid = new HashSet<ulong>();
        int count = Math.Min(Frame.MaxPlayers, SteamAPI_ISteamMatchmaking_GetNumLobbyMembers(matchmaking, LobbyId));
        for (int i = 0; i < count; i++)
        {
            ulong id = SteamAPI_ISteamMatchmaking_GetLobbyMemberByIndex(matchmaking, LobbyId, i);
            if (id == 0 || id == steamId || !Host && id != HostId) continue;
            valid.Add(id);
            if (Host && (!links.TryGetValue(id, out var link) || link.Closed))
                SteamAPI_ISteamNetworking_AcceptP2PSessionWithUser(network, id);
        }
        foreach (ulong id in members)
        {
            if (valid.Contains(id)) continue;
            if (links.Remove(id, out var old)) old.Dispose();
            SteamAPI_ISteamNetworking_CloseP2PChannelWithUser(network, id, Channel);
        }
        members = valid;
    }

    SteamLink Link(ulong id, ulong epoch, bool outgoing)
    {
        if (links.Remove(id, out var old)) old.Dispose();
        return links[id] = new SteamLink(LobbyId, epoch, outgoing, bytes =>
            SteamAPI_ISteamNetworking_SendP2PPacket(network, id, bytes, (uint)bytes.Length, 2, Channel));
    }

    internal SteamLink OpenLink()
    {
        if (!Joined || !members.Contains(HostId) || invitePayload.Length == 0) return null;
        return Link(HostId, BitConverter.ToUInt64(RandomNumberGenerator.GetBytes(8)), true);
    }

    void ReadPackets(Room room)
    {
        for (int i = 0; i < 96; i++)
        {
            if (!SteamAPI_ISteamNetworking_IsP2PPacketAvailable(network,out _,Channel)) return;
            if (!SteamAPI_ISteamNetworking_ReadP2PPacket(network, packet, (uint)packet.Length, out uint n, out ulong id, Channel)) return;
            if (Host && !members.Contains(id) && n > SteamLink.Header && packet[16] == 1) RefreshMembers();
            if (n < SteamLink.Header || n > SteamLink.Limit + SteamLink.Header || !members.Contains(id)
                || BitConverter.ToUInt64(packet, 0) != LobbyId) continue;
            ulong epoch = BitConverter.ToUInt64(packet, 8);
            links.TryGetValue(id, out var link);
            if (Host && packet[16] == 1 && (link == null || link.Closed && link.Epoch != epoch))
            {
                link = Link(id, epoch, false);
                room.AcceptSteam(link, id.ToString());
            }
            if (link != null && link.Epoch == epoch) link.Receive(packet.AsSpan(0, (int)n));
        }
    }

    public bool InviteFriend(ulong friend)
    {
        if (LobbyId == 0 || friend == 0) return false;
        try { return SteamAPI_ISteamMatchmaking_InviteUserToLobby(matchmaking, LobbyId, friend); }
        catch (Exception e) { Error = e.GetType().Name; return false; }
    }

    public static bool TryParseLobbyId(string text, out ulong lobby)
    {
        lobby = 0;
        if (string.IsNullOrWhiteSpace(text)) return false;
        text = text.Trim();
        if (ulong.TryParse(text, out lobby) && lobby != 0) return true;
        const string join = "steam://joinlobby/962400/";
        const string invite = "steam://invite/962400/";
        string marker = text.Contains(join, StringComparison.OrdinalIgnoreCase) ? join : invite;
        int index = text.IndexOf(marker, StringComparison.OrdinalIgnoreCase);
        if (index < 0) return false;
        string value = text.Substring(index + marker.Length);
        int slash = value.IndexOf('/');
        if (slash >= 0) value = value.Substring(0, slash);
        return ulong.TryParse(value, out lobby) && lobby != 0;
    }

    internal static ulong LaunchLobby(string[] args)
    {
        for (int i=0;i+1<args.Length;i++)
            if (args[i]=="+connect_lobby" && ulong.TryParse(args[i+1],out ulong id) && id>0) return id;
        return 0;
    }

    public void Leave()
    {
        try { if (LobbyId != 0 && Connected) SteamAPI_ISteamMatchmaking_LeaveLobby(matchmaking, LobbyId); }
        catch { }
        foreach (var link in links.Values) link.Dispose();
        links.Clear();
        foreach (ulong peer in members) SteamAPI_ISteamNetworking_CloseP2PChannelWithUser(network, peer, Channel);
        members.Clear();
        nextRoster = default;
        joinable = null;
        cancelled = Busy;
        ownerFilter = 0;
        LobbyId = 0;
        HostId = 0;
        Host = Joined = Created = Listed = false;
        Session = invitePayload = JoinPassword = "";
        PasswordRequired = false;
        Error = "";
        friendLobbies.Clear();
        Lobbies = new();
    }

    public void Dispose() => Leave();
}
