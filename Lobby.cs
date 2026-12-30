using System;
using System.Net;
using UnityEngine;
using static Orphans.UI;

namespace Orphans;

internal sealed partial class Session
{
    readonly JoinDraft join = new();
    ScreenMode addressReturn;
    string addressDraft = "", shareAddress = "", typedInvite = "";
    bool replaceAddress, editingInvite, replaceInvite;
    RoomKind HostKind => InviteText.KindFor(addresses[adapter]);
    static string KindLabel(RoomKind kind) => kind switch
    {
        RoomKind.Relay => Tr("Relay", "Aktarıcı"),
        RoomKind.Direct => Tr("Direct IP", "Doğrudan IP"),
        _ => Tr("This computer", "Bu bilgisayar")
    };

    string ShareLabel() => shareAddress.Length == 0
        ? Tr("ADD ADDRESS TO INVITE", "DAVETE ADRES EKLE")
        : Tr("EDIT INVITE ADDRESS", "DAVET ADRESİNİ DÜZENLE");

    string CopyNotice() => HostKind switch
    {
        RoomKind.Local => Tr("Copied for this PC only", "Bu bilgisayar için kopyalandı"),
        _ when shareAddress.Length > 0 => Tr("Invite and address copied", "Adresli davet kopyalandı"),
        RoomKind.Direct => Tr("Copied. Send the address too", "Kopyalandı. Adresi de gönder"),
        _ => Tr("Copied. Use the same relay", "Kopyalandı. Aynı aktarıcıyı seçin")
    };

    void DrawCapacity(Stack stack, bool enabled = true)
    {
        int step = UI.Stepper(stack.Next(), Tr("Players", "Oyuncu"), capacity.ToString(), enabled);
        if (step != 0) chosen = () => capacity = (capacity - 1 + step + Frame.MaxPlayers) % Frame.MaxPlayers + 1;
    }

    void DrawPassword(Stack stack, bool enabled = true)
    {
        if (UI.Option(stack.Next(), Tr("Password", "Şifre"), roomPassword.Length == 0 ? Tr("None", "Yok") : Tr("Set", "Var"), enabled))
            chosen = EditPassword;
    }

    void DrawHost(Stack stack)
    {
        int step = UI.Stepper(stack.Next(), Tr("Connection", "Bağlantı"), KindLabel(HostKind), enabled: addresses.Length > 1, part: .34f);
        if (step != 0) chosen = () =>
        {
            adapter = (adapter + step + addresses.Length) % addresses.Length;
            shareAddress = note = "";
        };
        UI.Text(stack.Next(.75f), HostKind switch
        {
            RoomKind.Direct => Tr("Radmin VPN, Hamachi, Tailscale or LAN", "RADMIN VPN, HAMACHI, TAILSCALE veya yerel ağ"),
            RoomKind.Relay => Tr("Relay server", "Aktarıcı sunucu"),
            _ => Tr("For testing on this computer", "Yalnız bu bilgisayarda deneme")
        }, new Color(1, 1, 1, .65f));
        stack.Skip(.15f);
        DrawCapacity(stack);
        if (UI.Switch(stack.Next(), Tr("Sewer spider", "Kanalizasyon örümceği"), !noSewerSpider))
            chosen = () => noSewerSpider = !noSewerSpider;
        DrawPassword(stack);
        if (HostKind == RoomKind.Direct && UI.Option(stack.Next(), "Port", hostPort.ToString()))
            chosen = () => EditField(ScreenMode.Port);
        if (HostKind != RoomKind.Local && UI.Option(stack.Next(), Tr("Address in invite", "Davetteki adres"),
            shareAddress.Length == 0 ? Tr("Add", "Ekle") : Tr("Edit", "Düzenle")))
            chosen = () => EditField(ScreenMode.Share);
        if (UI.Option(stack.Next(), Tr("Relay server", "Aktarıcı"), Tr("Set address", "Adres gir")))
            chosen = () => EditField(ScreenMode.Address);
        stack.Skip(.25f);
        if (UI.Button(stack.Next(1.15f), Tr("CREATE", "OLUŞTUR"), main: true)) chosen = () => CreateRoom(addresses[adapter]);
        if (UI.Button(stack.Next(), Tr("HOST WITH STEAM", "STEAM İLE KUR"))) chosen = () => OpenSteam(true);
    }

    void CopyInvite()
    {
        if (room.Invite == null) note = Tr("Try again shortly", "Birazdan tekrar dene");
        else if (SteamRoom) CopySteamId();
        else note = GameClipboard.Write(InviteText.Format(room.Invite, HostKind, shareAddress, hostPort))
            ? CopyNotice() : Tr("Could not copy invite. Try again.", "Davet kopyalanamadı. Tekrar dene.");
    }

    void StartRoom()
    {
        note = "";
        if (!room.StartReady() && room.Invite == null) note = Tr("Preparing room...", "Oda hazırlanıyor...");
    }

    void DrawLobby(Stack stack)
    {
        var settings = stack.Foot(.95f);
        if (social.Persona.Length > 0)
        {
            if (UI.Button(settings.Column(1, 2, settings.H * .25f), Tr("STEAM FRIENDS", "STEAM ARKADAŞLARI")))
                chosen = () => OpenFriends(false);
            settings = settings.Column(0, 2, settings.H * .25f);
        }
        if (UI.Button(settings, Tr("SETTINGS", "AYARLAR"))) chosen = () => OpenSettings(SettingsTab.Display);
        if (room.Slot < 0) { UI.Text(stack.Next(), Tr("Connecting...", "Bağlanıyor...")); return; }
        var f = room.State;
        string kind = SteamRoom ? "Steam" : KindLabel(room.Host ? HostKind : join.Kind);
        UI.Text(stack.Next(.75f), kind + "   ·   " + f.Count + " / " + f.Capacity);
        bool split = f.Count > 6;
        Box row = default;
        for (int i = 0, j = 0; i < Frame.MaxPlayers; i++)
        {
            if (!f.Has(i)) continue;
            if (!split || j % 2 == 0) row = stack.Next(.85f);
            var cell = split ? row.Column(j % 2, 2, row.H * .25f) : row;
            j++;
            bool ready = room.IsReady(f, i);
            string status = i == 0 ? Tr("Host", "Kurucu") : ready ? Tr("Ready", "Hazır") : Tr("Waiting", "Bekliyor");
            string label = split ? (i == 0 ? "* " : ready ? "+ " : "- ") + room.Name(i) : room.Name(i) + "   ·   " + status;
            if (room.Host && i != room.Slot)
            {
                float nameWidth = cell.W * (split ? .61f : .72f);
                bool armed = RemoveArmed(i);
                if (UI.Button(cell.Rest(nameWidth, stack.Space), RemoveLabel(armed), chosen: armed))
                {
                    int slot = i;
                    chosen = () => PressRemove(slot);
                }
                cell = cell.Left(nameWidth);
            }
            UI.Text(cell, label, i == room.Slot ? UI.gold : Color.white, align: -1);
        }
        int count = room.ReadyCount;
        UI.Text(stack.Next(.75f), (split ? "+ " : "") + Tr("Ready", "Hazır") + "   " + count + " / " + f.Count);
        stack.Skip(.15f);
        if (!room.Host)
        {
            if (UI.Button(stack.Next(1.1f), room.LocalReady ? Tr("UNDO READY", "HAZIRLIĞI GERİ AL") : Tr("READY", "HAZIRIM"),
                main: !room.LocalReady)) chosen = () => room.SetLobbyReady(!room.LocalReady);
            UI.Text(stack.Next(), Tr("Waiting for the host", "Kurucu bekleniyor"));
            return;
        }
        if (f.Capacity > 1)
        {
            if (room.Invite == null) UI.Text(stack.Next(), Tr("Preparing invite...", "Davet hazırlanıyor..."));
            else if (UI.Button(stack.Next(), SteamRoom ? Tr("COPY LOBBY ID", "LOBİ KİMLİĞİNİ KOPYALA") :
                Tr("COPY INVITE", "DAVETİ KOPYALA"))) chosen = CopyInvite;
            if (SteamRoom)
            {
                if (UI.Button(stack.Next(), Tr("INVITE FRIENDS", "ARKADAŞ DAVET ET"))) chosen = () => OpenSteam(true);
            }
            else if (HostKind != RoomKind.Local && UI.Button(stack.Next(), ShareLabel())) chosen = () => EditField(ScreenMode.Share);
        }
        bool allReady = count == f.Count;
        if (UI.Button(stack.Next(1.1f), allReady ? Tr("START GAME", "BAŞLAT") : Tr("WAITING FOR PLAYERS", "OYUNCULAR BEKLENİYOR"),
            main: allReady, enabled: allReady)) chosen = StartRoom;
    }

    void CreateRoom(IPAddress adapter, bool keepSteam = false)
    {
        if (alias.Length == 0) { EditName(); return; }
        int next = Array.IndexOf(addresses, adapter);
        if (next < 0) { note = Tr("Choose a network", "Ağ seç"); return; }
        if (next != this.adapter) shareAddress = "";
        this.adapter = next;
        Go(keepSteam ? ScreenMode.Steam : ScreenMode.Home);
        expanded = true;
        room = new Room(alias);
        room.Create(adapter, capacity, noSewerSpider, roomPassword.Length == 0 ? null : roomPassword, keepSteam);
        ApplyRules();
        statusServer?.Dispose();
        try
        {
            statusPort = 38640;
            if (int.TryParse(Environment.GetEnvironmentVariable("ORPHANS_STATUS_PORT"), out int configured) && configured is >= 1 and <= 65535)
                statusPort = configured;
            statusServer = new StatusServer(room, statusPort);
            statusServer.Start();
        }
        catch (Exception e)
        {
            Plugin.Output.LogWarning("Status server: " + e.GetType().Name);
            statusServer?.Dispose();
            statusServer = null;
        }
    }

    void EditField(ScreenMode target)
    {
        addressReturn = mode;
        vpnLabel = "";
        addressDraft = target switch
        {
            ScreenMode.Port => hostPort.ToString(),
            ScreenMode.Share => shareAddress,
            _ => FileConfig.Read("relay.txt")
        };
        replaceAddress = true;
        Go(target);
    }

    bool HostPassword => passwordReturn == ScreenMode.HostOptions || passwordReturn == ScreenMode.Steam && steamHostMode;

    void EditPassword()
    {
        passwordReturn = mode;
        passwordDraft = HostPassword ? roomPassword : mode == ScreenMode.Steam ? steamLobby.JoinPassword : joinPassword;
        replacePassword = true;
        Go(ScreenMode.Password);
    }

    // Windows reports AltGr as Control plus right Alt. It types characters such as @ and [.
    static bool Control => (Input.GetKey(KeyCode.LeftControl) || Input.GetKey(KeyCode.RightControl)) &&
        !Input.GetKey(KeyCode.RightAlt) && !Input.GetKey(KeyCode.AltGr);
    static bool PasteKey() => Control && Input.GetKeyDown(KeyCode.V);
    static bool EnterKey() => Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter);

    void TypeValue(ref string field, ref bool replace, bool invite = false)
    {
        if (Control)
        {
            if (Input.GetKeyDown(KeyCode.A)) replace = true;
            return;
        }
        if (Input.GetKeyDown(KeyCode.Delete)) { field = ""; replace = false; note = ""; return; }
        int limit = mode switch { ScreenMode.Nickname => 16, ScreenMode.Password => 64, _ => invite ? InviteText.Length : 259 };
        string input = Input.inputString;
        if (Input.GetKeyDown(KeyCode.Backspace) && !input.Contains('\b')) input = "\b" + input;
        foreach (char c in input)
        {
            if (c == '\b')
            {
                if (replace) field = "";
                else if (field.Length > 0) field = field[..^1];
            }
            else
            {
                bool valid = mode switch
                {
                    ScreenMode.Password => !char.IsControl(c),
                    ScreenMode.Nickname => char.IsLetterOrDigit(c) || " ._-".Contains(c),
                    ScreenMode.Port => char.IsDigit(c),
                    _ => char.IsLetterOrDigit(c) || (invite ? "-+/=" : ".:-[]/").Contains(c)
                };
                if (!valid) continue;
                if (replace) field = "";
                if (field.Length < limit) field += c;
            }
            replace = false;
            note = "";
        }
    }

    void FieldEditor()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) { Back(); return; }
        if (PasteKey()) { PasteField(); return; }
        if (EnterKey()) { SaveField(); return; }
        if (mode == ScreenMode.Nickname) TypeValue(ref draft, ref replaceName);
        else if (mode == ScreenMode.Password) TypeValue(ref passwordDraft, ref replacePassword);
        else
        {
            string previous = addressDraft;
            TypeValue(ref addressDraft, ref replaceAddress);
            if (addressDraft != previous) vpnLabel = "";
        }
    }

    void ClearField()
    {
        if (mode == ScreenMode.Password) { passwordDraft = ""; replacePassword = false; }
        else { addressDraft = vpnLabel = ""; replaceAddress = false; }
        note = "";
    }

    void PasteField()
    {
        string text = GameClipboard.Read();
        if (mode == ScreenMode.Nickname)
        {
            draft = Room.Clean(text);
            replaceName = false;
        }
        else if (mode == ScreenMode.Password)
        {
            text = InterfaceText.SingleLine(text);
            if (text.Length > 64) { note = Tr("Password is too long", "Şifre çok uzun"); return; }
            passwordDraft = text;
            replacePassword = false;
        }
        else
        {
            text = text.Trim();
            bool valid = mode == ScreenMode.Port ? DirectAddress.TryPort(text, out _) :
                mode == ScreenMode.Share ? InviteText.TryShare(HostKind, text, out _) :
                ServiceAddress.TryNormalize(text, out _);
            if (!valid) { note = FieldHint(); return; }
            vpnLabel = "";
            addressDraft = text;
            replaceAddress = false;
        }
        note = "";
    }

    string vpnLabel = "";

    void ChooseVpn()
    {
        var choices = VpnAddress.Available();
        int index = VpnAddress.Next(choices, addressDraft);
        if (index < 0)
        {
            vpnLabel = "";
            note = Tr("No VPN detected. Enter IP manually", "VPN bulunamadı. IP adresini elle gir");
            return;
        }
        var selected = choices[index];
        addressDraft = selected.Address;
        replaceAddress = true;
        vpnLabel = selected.Provider + (choices.Length > 1 ? "   " + (index + 1) + " / " + choices.Length : "");
        note = choices.Length > 1 ? Tr("Press again for the next VPN", "Sonraki VPN için yeniden bas") :
            Tr("Check address before saving", "Kaydetmeden önce adresi kontrol et");
    }

    void SaveField()
    {
        if (mode == ScreenMode.Nickname) { FinishIdentity(draft); return; }
        if (mode == ScreenMode.Password)
        {
            if (HostPassword) roomPassword = passwordDraft;
            else if (passwordReturn == ScreenMode.Steam)
            {
                if (!steamLobby.Joined) { passwordDraft = ""; Go(passwordReturn); return; }
                steamLobby.JoinPassword = passwordDraft;
            }
            else joinPassword = passwordDraft;
            Go(passwordReturn);
            note = passwordDraft.Length == 0 ? Tr("Password removed", "Şifre kaldırıldı") : Tr("Password saved", "Şifre kaydedildi");
            return;
        }
        if (mode == ScreenMode.Share)
        {
            string address = "";
            if (addressDraft.Length != 0 && !InviteText.TryShare(HostKind, addressDraft, out address, hostPort))
            { note = FieldHint(); return; }
            shareAddress = address;
            Go(addressReturn);
            note = address.Length == 0 ? Tr("Address removed", "Adres kaldırıldı") :
                Tr("Address added to invite", "Adres davete eklendi");
            return;
        }
        if (mode == ScreenMode.Port)
        {
            if (!DirectAddress.TryPort(addressDraft, out int port)) { note = FieldHint(); return; }
            if (!FileConfig.TryWrite("direct-port.txt", port.ToString())) { note = SaveError(); return; }
            if (hostPort != port && DirectAddress.TryParse(shareAddress, out var sharedHost, out int sharedPort) && sharedPort == hostPort)
                shareAddress = sharedHost + ":" + port;
            hostPort = port;
        }
        else
        {
            if (!ServiceAddress.TryNormalize(addressDraft, out var relay)) { note = FieldHint(); return; }
            if (!FileConfig.TryWrite("relay.txt", relay)) { note = SaveError(); return; }
            addresses = Room.Adapters();
            adapter = 0;
            shareAddress = "";
        }
        Go(addressReturn);
        note = Tr("Saved", "Kaydedildi");
    }

    string FieldHint() => mode switch
    {
        ScreenMode.Port => Tr("Port must be 1 to 65535", "Port 1 ile 65535 arasında olmalı"),
        ScreenMode.Share => Tr("Enter a reachable host and port", "Erişilebilir adres ve port gir"),
        _ => Tr("Check relay address and port", "Aktarıcı adresini ve portu kontrol et")
    };
    static string SaveError() => Tr("Could not save settings", "Ayar kaydedilemedi");

    void OpenJoin()
    {
        join.Reset(FileConfig.Read("direct.txt"));
        joinPassword = "";
        typedInvite = "";
        editingInvite = false;
        replaceAddress = replaceInvite = true;
        Go(ScreenMode.Join);
    }

    void PasteJoin(string value)
    {
        if (SteamLobby.TryParseLobbyId(value, out ulong lobby) && lobby > uint.MaxValue)
        {
            OpenSteam(false, false);
            steamInput = lobby.ToString();
            return;
        }
        var result = join.Paste(value, FileConfig.Read("relay.txt"));
        switch (result)
        {
            case PasteResult.Invite:
                typedInvite = "";
                joinPassword = "";
                replaceAddress = replaceInvite = true;
                editingInvite = join.Kind == RoomKind.Local;
                note = "";
                break;
            case PasteResult.Address:
                replaceAddress = true;
                editingInvite = !join.Ready;
                note = "";
                break;
            case PasteResult.Empty:
                note = Tr("Clipboard is empty", "Pano boş");
                break;
            case PasteResult.Multiple:
                join.ClearInvite();
                typedInvite = "";
                note = Tr("Copy a single invite", "Tek bir davet kopyala");
                break;
            case PasteResult.OtherVersion:
                join.ClearInvite();
                typedInvite = "";
                note = Tr("This invite is from another Orphans version", "Bu davet başka bir Orphans sürümünden");
                break;
            case PasteResult.InvalidInvite:
                join.ClearInvite();
                typedInvite = "";
                note = Tr("Copy the full invite", "Daveti eksiksiz kopyala");
                break;
            default:
                if (value.Contains("ORPHANS-", StringComparison.OrdinalIgnoreCase)) join.ClearInvite();
                note = Tr("Check the address and port", "Adresi ve portu kontrol et");
                break;
        }
    }

    void RememberAddress()
    {
        if (!InviteText.TryAddress(join.Kind, join.Address, out string address))
        { note = Tr("Check host and port", "Adresi ve portu kontrol et"); return; }
        note = FileConfig.TryWrite("direct.txt", address) ? Tr("Saved", "Kaydedildi") : SaveError();
    }

    void JoinEditor()
    {
        if (Input.GetKeyDown(KeyCode.Escape)) { Back(); return; }
        if (PasteKey()) { PasteJoin(GameClipboard.Read()); return; }
        if (EnterKey()) { ConnectJoin(); return; }
        if (!editingInvite) { TypeValue(ref join.Address, ref replaceAddress); return; }
        string prior = typedInvite;
        TypeValue(ref typedInvite, ref replaceInvite, true);
        if (prior != typedInvite || Input.GetKeyDown(KeyCode.Delete) || Input.GetKeyDown(KeyCode.Backspace))
        {
            join.ClearInvite();
            if (typedInvite.Length == InviteText.Length) PasteJoin(typedInvite);
        }
    }

    void ConnectJoin()
    {
        if (!join.Ready)
        {
            editingInvite = true;
            note = Tr("Paste the invite first", "Önce daveti yapıştır");
            return;
        }
        if (alias.Length == 0) { EditName(); return; }
        if (join.PasswordRequired && joinPassword.Length == 0) { EditPassword(); return; }
        var guest = new Room(alias);
        if (!join.Connect(guest, join.PasswordRequired ? joinPassword : null))
        {
            guest.Dispose();
            editingInvite = false;
            note = Tr("Check address and port", "Adresi ve portu kontrol et");
            return;
        }
        Go();
        room = guest;
    }

    void DrawJoin(Stack stack)
    {
        UI.Text(stack.Next(.8f), Tr("1. Invite", "1. Davet"), Color.white, align: -1);
        string status = join.Ready ? Tr("Invite received", "Davet alındı") + "   ·   " + KindLabel(join.Kind)
            : typedInvite.Length > 0 ? typedInvite.Length + " / " + InviteText.Length : Tr("No invite yet", "Henüz davet yok");
        if (UI.Field(stack.Next(), status, "", editingInvite))
            chosen = () => { editingInvite = replaceInvite = true; note = ""; };
        if (UI.Button(stack.Next(1.2f), Tr("PASTE INVITE", "DAVETİ YAPIŞTIR"), main: !join.Ready))
            chosen = () => PasteJoin(GameClipboard.Read());
        stack.Skip(.3f);
        var address = stack.Next(.8f);
        if (join.Kind != RoomKind.Local)
        {
            float w = address.W * .68f;
            if (UI.Button(address.Rest(w, stack.Space), Tr("PASTE", "YAPIŞTIR"))) chosen = () => PasteJoin(GameClipboard.Read());
            address = address.Left(w);
        }
        UI.Text(address, Tr("2. Host address", "2. Kurucu adresi"), Color.white, align: -1);
        if (join.Kind == RoomKind.Local) UI.Text(stack.Next(), Tr("This computer only", "Yalnızca bu bilgisayar"));
        else
        {
            var row = stack.Next();
            if (join.Kind == RoomKind.Direct)
            {
                float w = row.W * .68f;
                if (UI.Button(row.Rest(w, stack.Space), Tr("REMEMBER", "HATIRLA"))) chosen = RememberAddress;
                row = row.Left(w);
            }
            if (UI.Field(row, join.Address, Tr("Enter address", "Adres gir"), !editingInvite))
                chosen = () => { editingInvite = false; replaceAddress = true; note = ""; };
        }
        if (join.PasswordRequired && UI.Option(stack.Next(), Tr("3. Password", "3. Şifre"),
            joinPassword.Length == 0 ? Tr("Enter", "Gir") : Tr("Change", "Değiştir")))
            chosen = EditPassword;
        stack.Skip(.4f);
        bool ready = join.Ready && (join.Kind == RoomKind.Local || join.Address.Length > 0);
        if (UI.Button(stack.Next(1.2f), Tr("CONNECT", "BAĞLAN"), main: ready, enabled: ready)) chosen = ConnectJoin;
    }

    void DrawField(Stack stack)
    {
        stack.Skip(.5f);
        string hint = mode switch
        {
            ScreenMode.Nickname => Tr("Enter a nickname", "Bir takma ad gir"),
            ScreenMode.Password when !HostPassword => Tr("Enter the host's password", "Kurucunun şifresini gir"),
            ScreenMode.Password => Tr("Optional. Share separately", "İsteğe bağlı. Ayrı paylaş"),
            ScreenMode.Share when HostKind == RoomKind.Direct => vpnLabel.Length > 0 ? vpnLabel : Tr("VPN or LAN address", "VPN veya yerel ağ adresi"),
            ScreenMode.Share => Tr("Address for your friends", "Arkadaşların için adres"),
            ScreenMode.Port => Tr("Default   38641", "Varsayılan   38641"),
            _ => Tr("Default port   38642", "Varsayılan port   38642")
        };
        UI.Text(stack.Next(.85f), hint);
        string value = mode switch
        {
            ScreenMode.Nickname => draft,
            ScreenMode.Password => new string('*', passwordDraft.Length),
            _ => addressDraft
        };
        UI.Field(stack.Next(1.15f), value, Tr("Type or paste", "Yaz veya yapıştır"), true);
        if (mode != ScreenMode.Nickname)
        {
            var row = stack.Next();
            if (UI.Button(row.Column(0, 2, row.H * .25f), Tr("PASTE", "YAPIŞTIR"))) chosen = PasteField;
            if (UI.Button(row.Column(1, 2, row.H * .25f), Tr("CLEAR", "TEMİZLE"))) chosen = ClearField;
        }
        if (mode == ScreenMode.Share)
        {
            UI.Text(stack.Next(.85f), Tr("Visible to invitees", "Davet alanlar görür") +
                (HostKind == RoomKind.Direct && !addressDraft.Contains(':') ? "   ·   " + hostPort : ""), UI.gold);
            if (HostKind == RoomKind.Direct && UI.Button(stack.Next(), Tr("FIND MY VPN ADDRESS", "VPN ADRESİMİ BUL"))) chosen = ChooseVpn;
        }
        stack.Skip(.4f);
        if (UI.Button(stack.Next(1.2f), Tr("SAVE", "KAYDET"), main: true)) chosen = SaveField;
    }
}
