using System;
using System.Net;
using System.Security.Cryptography;
using UnityEngine;
using static Orphans.UI;

namespace Orphans;

internal sealed partial class Session
{
    ulong launchLobby = SteamLobby.LaunchLobby(Environment.GetCommandLineArgs());
    int scannedFriends;
    string steamError = "", previousSteamInput = "";
    void ListSteam()
    {
        steamError = "";
        if (!steamLobby.RequestList()) return;
        scannedFriends = 0;
        if (social.Connect()) social.Refresh();
    }
    bool SteamRoom => room?.Steam == true;

    void OpenSteam(bool host, bool list = true)
    {
        steamHostMode = host;
        steamInput = "";
        steamSelection = 0;
        steamJoinHandled = false;
        steamEditing = false;
        steamError = "";
        joinPassword = "";
        Go(ScreenMode.Steam);
        expanded = true;
        if (steamLobby.Connect() && list && !host && steamLobby.LobbyId == 0) ListSteam();
    }

    void JoinSteam(ulong lobby)
    {
        steamJoinHandled = false;
        steamLobby.JoinPassword = passwordDraft = "";
        steamHostMode = false;
        steamError = "";
        if (((lobby >> 52) & 15) == 1)
        {
            ulong friendLobby = social.LobbyOf(lobby);
            if (friendLobby != 0) steamLobby.JoinLobby(friendLobby);
            else steamLobby.RequestList(lobby);
            return;
        }
        if (!steamLobby.JoinLobby(lobby)) note = Tr("Could not join Steam lobby", "Steam lobisine katılınamadı");
        else note = Tr("Joining Steam lobby...", "Steam lobisine katılınıyor...");
    }

    void ConfigureSteamMetadata()
    {
        if (room == null || !room.Host || steamLobby.LobbyId == 0) return;
        string session = Convert.ToHexString(RandomNumberGenerator.GetBytes(8)).ToLowerInvariant();
        if (!steamLobby.SetMetadata(alias, roomPassword.Length > 0, capacity, session))
        {
            Quit(Tr("Could not publish Steam lobby", "Steam lobisi yayınlanamadı"));
            return;
        }
        Go();
    }

    void ConnectSteam()
    {
        if (alias.Length == 0) { EditName(); return; }
        if (steamLobby.PasswordRequired && steamLobby.JoinPassword.Length == 0) { EditPassword(); return; }
        var link = steamLobby.OpenLink();
        if (link == null) { note = Tr("Waiting for the host", "Kurucu bekleniyor"); return; }
        var guest = new Room(alias);
        guest.Join(steamLobby.InvitePayload, password: steamLobby.PasswordRequired ? steamLobby.JoinPassword : null, steam: link);
        steamLobby.JoinPassword = passwordDraft = "";
        room = guest;
        Go();
    }

    void PasteSteamId()
    {
        if (!SteamLobby.TryParseLobbyId(GameClipboard.Read(), out ulong id))
        {
            note = Tr("Copy a Steam invite or ID", "Steam daveti veya kimliği kopyala");
            return;
        }
        steamInput = id.ToString();
        steamEditing = false;
        note = "";
    }

    void SteamMenu()
    {
        if (!steamHostMode && steamLobby.LobbyId == 0 && steamLobby.Connected)
        {
            social.Tick();
            if (steamLobby.Listed)
            {
                for (int i=0; i<12 && scannedFriends<social.Online.Count; i++)
                {
                    var friend = social.Online[scannedFriends++];
                    if (friend.granny) steamLobby.IncludeFriend(social.LobbyOf(friend.id));
                }
            }
        }
        if (steamCreatePending && steamLobby.Created)
        {
            steamCreatePending = false;
            if (room == null) CreateRoom(IPAddress.Loopback, true);
            ConfigureSteamMetadata();
            return;
        }
        if (steamLobby.Joined && room == null)
        {
            if (steamLobby.InvitePayload.Length == 0) { note = ""; return; }
            if (!steamJoinHandled && steamLobby.PasswordRequired) ConfirmSteam();
            return;
        }
        // Show an error once, so later messages such as "Lobby ID copied" stay visible.
        if (steamLobby.Error != steamError)
        {
            steamError = steamLobby.Error;
            if (steamError.Length > 0)
            {
                var (english, turkish) = InterfaceText.SteamError(steamError);
                note = Tr(english, turkish);
            }
        }
        if (steamLobby.Listed) steamSelection = Math.Clamp(steamSelection, 0, Math.Max(0, steamLobby.Lobbies.Count - 1));

        if (steamHostMode || steamLobby.LobbyId != 0 || !steamLobby.Connected) return;
        if (PasteKey()) { PasteSteamId(); return; }
        if (!steamEditing) return;
        if (Input.GetKeyDown(KeyCode.Escape)) { steamInput = previousSteamInput; steamEditing = false; return; }
        if (EnterKey()) { steamEditing = false; return; }
        TypeValue(ref steamInput, ref replaceSteam);
    }

    void ConfirmSteam()
    {
        steamJoinHandled = true;
        ConnectSteam();
    }

    void CopySteamId()
    {
        note = GameClipboard.Write(steamLobby.LobbyId.ToString()) ? Tr("Lobby ID copied", "Lobi kimliği kopyalandı") :
            Tr("Copy failed", "Kopyalanamadı");
    }

    void CreateSteam()
    {
        if (alias.Length == 0) { EditName(); return; }
        steamCreatePending = true;
        steamError = "";
        if (!steamLobby.CreateLobby(steamPublic ? 2 : 1, capacity))
        {
            steamCreatePending = false;
            note = Tr("Could not create Steam lobby", "Steam lobisi oluşturulamadı");
        }
    }

    void SubmitSteam(bool findHost)
    {
        steamEditing = false;
        if (findHost)
        {
            if (ulong.TryParse(steamInput, out ulong owner) && owner != 0) JoinSteam(owner);
            else note = Tr("Enter a host SteamID", "Kurucunun SteamID'sini gir");
        }
        else if (steamInput.Length > 0 && SteamLobby.TryParseLobbyId(steamInput, out ulong lobby)) JoinSteam(lobby);
        else if (steamInput.Length == 0 && (uint)steamSelection < steamLobby.Lobbies.Count) JoinSteam(steamLobby.Lobbies[steamSelection].Id);
        else note = Tr("Enter a Lobby ID or Steam invite", "Lobi kimliği veya Steam daveti gir");
    }

    void DrawSteam(Stack stack)
    {
        string warning = Tr("Steam P2P may reveal your IP", "Steam P2P IP adresini gösterebilir");
        bool available = !steamLobby.Busy;
        if (!steamLobby.Connected)
        {
            UI.Text(stack.Next(), Tr("Steam is offline", "Steam çevrimdışı"));
            UI.Text(stack.Next(), Tr("For Tailscale use Direct IP", "TAILSCALE için Doğrudan IP seç"));
        }
        else if (steamLobby.Joined && room == null)
        {
            UI.Text(stack.Next(), Tr("ID", "Kimlik") + "   " + steamLobby.LobbyId);
            UI.Text(stack.Next(), warning, UI.gold);
            if (steamLobby.InvitePayload.Length == 0) UI.Text(stack.Next(), Tr("Waiting for the host", "Kurucu bekleniyor"));
            else if (UI.Button(stack.Next(1.2f), Tr("CONNECT", "BAĞLAN"), main: true)) chosen = ConfirmSteam;
        }
        else if (steamLobby.LobbyId != 0)
        {
            UI.Text(stack.Next(), steamPublic ? Tr("Public", "Herkese açık") : Tr("Friends only", "Yalnızca arkadaşlar"));
            UI.Text(stack.Next(), Tr("ID", "Kimlik") + "   " + steamLobby.LobbyId);
            stack.Skip(.5f);
            if (UI.Button(stack.Next(1.1f), Tr("COPY ID", "KİMLİĞİ KOPYALA"), enabled: available)) chosen = CopySteamId;
            if (UI.Button(stack.Next(1.1f), Tr("INVITE FRIENDS", "ARKADAŞ DAVET ET"), enabled: available))
                chosen = () => OpenFriends(true);
            if (room?.Invite == null) UI.Text(stack.Next(), Tr("Publishing invite...", "Davet hazırlanıyor..."));
        }
        else if (steamHostMode)
        {
            stack.Skip(.5f);
            if (UI.Switch(stack.Next(), Tr("Open to everyone", "Herkese açık"), steamPublic, enabled: available))
                chosen = () => steamPublic = !steamPublic;
            DrawCapacity(stack, available);
            DrawPassword(stack, available);
            UI.Text(stack.Next(), warning, UI.gold);
            stack.Skip(.4f);
            if (UI.Button(stack.Next(1.2f), Tr("CREATE LOBBY", "LOBİ KUR"), main: true, enabled: available)) chosen = CreateSteam;
        }
        else
        {
            var lobbies = steamLobby.Lobbies;
            int start = steamSelection / 5 * 5;
            if (lobbies.Count == 0) UI.Text(stack.Next(), available ? Tr("No lobbies found", "Lobi bulunamadı") : Tr("Searching...", "Aranıyor..."));
            for (int i = start; i < start + 5 && i < lobbies.Count; i++)
            {
                var info = lobbies[i];
                string name = string.IsNullOrEmpty(info.Name) ? Tr("Lobby", "Lobi") : info.Name;
                string label = name + "   " + info.Members + "/" + info.Limit + (info.Password ? Tr("   Locked", "   Şifreli") : "");
                if (UI.Button(stack.Next(.85f), label, chosen: i == steamSelection && steamInput.Length == 0, enabled: available))
                {
                    int index = i;
                    chosen = () =>
                    {
                        steamInput = "";
                        steamEditing = false;
                        steamSelection = index;
                        JoinSteam(info.Id);
                    };
                }
            }
            if (UI.Button(stack.Next(.85f), Tr("REFRESH", "YENİLE"), enabled: available)) chosen = ListSteam;
            if (lobbies.Count > 5)
            {
                int delta = PageButtons(stack.Next(.85f), start / 5, lobbies.Count);
                if (delta != 0) chosen = () => steamSelection = start + delta * 5;
            }
            stack.Skip(.15f);
            var row = stack.Next();
            float w = row.W * .7f;
            if (UI.Field(row.Left(w), steamInput, Tr("Lobby ID or host SteamID", "Lobi veya kurucu kimliği"), steamEditing))
                chosen = () =>
                {
                    if (!steamEditing) previousSteamInput = steamInput;
                    steamEditing = replaceSteam = true;
                    note = "";
                };
            if (UI.Button(row.Rest(w, stack.Space), Tr("PASTE", "YAPIŞTIR"))) chosen = PasteSteamId;
            var submit = stack.Next();
            if (steamEditing)
            {
                if (UI.Button(submit.Column(0, 2, submit.H * .25f), Tr("DONE", "TAMAM"), main: true)) chosen = () => steamEditing = false;
                submit = submit.Column(1, 2, submit.H * .25f);
            }
            if (UI.Button(submit, Tr("JOIN", "KATIL"), main: true, enabled: available)) chosen = () => SubmitSteam(false);
            if (steamInput.Length > 0 && UI.Button(stack.Next(.9f), Tr("FIND HOST", "KURUCUYU BUL"), enabled: available))
                chosen = () => SubmitSteam(true);
            if (UI.Button(stack.Next(.95f), Tr("HOST A LOBBY", "LOBİ KUR"), enabled: available)) chosen = () => OpenSteam(true);
            UI.Text(stack.Next(.7f), warning, UI.gold);
        }
    }
}
