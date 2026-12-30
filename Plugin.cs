using System;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using System.Linq;
using System.Net;
using BepInEx;
using BepInEx.Unity.IL2CPP;
using UnityEngine;
using UnityEngine.SceneManagement;
using static Orphans.UI;
using Hero = UnityStandardAssets.Characters.FirstPerson.FirstPersonController_Egen;

namespace Orphans;

[BepInPlugin("tr.cmmdx256.coop", "Orphans", SteamLobby.CurrentVersion)]
public sealed class Plugin : BasePlugin
{
    internal static BepInEx.Logging.ManualLogSource Output;
    public override void Load()
    {
        Native.Register();
        Output = Log;
        try { MenuHook.Register(); } catch (System.Exception e) { Output.LogWarning("Menu hook: " + e.GetType().Name); }
        Room.Warning = message => Output.LogWarning(message);
        // The menu saves by itself. Writing on every change would touch the disk with each
        // click, and a file that another program has open would stop the menu.
        Config.SaveOnConfigSet = false;
        UI.Configure(Config);
        UI.Saving = new SaveLater(Config.Save);
        UI.Saving.Changed(0);
        Config.SettingChanged += (_, _) => UI.Saving.Changed(Time.realtimeSinceStartup);
        Compatibility.Begin();
        AddComponent<Controller>();
    }
}
public sealed class Controller : MonoBehaviour
{
    readonly Session session = new();
    public Controller(IntPtr p) : base(p) { }
    public void Start() => StartCoroutine(session.AfterAnimation().WrapToIl2Cpp());
    public void Update()
    {
        session.Update();
        UI.Saving.Tick(Time.realtimeSinceStartup);
    }
    public void LateUpdate()
    {
        session.LateUpdate();
        Localizer.Tick();
    }
    public void OnApplicationQuit() => session.OnApplicationQuit();
}
internal sealed partial class Session
{
    Room room;
    Game game;
    StatusServer statusServer;
    int statusPort = 38640;
    bool expanded, loading, oldBackground, guiError;
    string note = "";
    int adapter, capacity = 4;
    int hostPort = DirectAddress.HostPort;
    bool noSewerSpider;
    IPAddress[] addresses = Array.Empty<IPAddress>();
    float loadedAt;
    bool inOptions, sawOptions, applied, continued;
    (CursorLockMode mode, bool visible)? loadingCursor;
    RoundMenu setup;
    byte selectionCode;
    float continueAt;
    Action chosen;

    readonly Social social = new();
    readonly SteamLobby steamLobby = new();
    bool steamHostMode, steamPublic, steamCreatePending, steamJoinHandled, steamInviteMode;
    bool steamEditing, replaceSteam;
    string steamInput = "";
    int steamSelection;
    UnityEngine.UI.Image play, quit;
    bool hidden, ended, checkedSteam;
    clickSkipButton guestSkip;
    int page;
    string alias = "", draft = "";
    bool replaceName, signingIn;
    string roomPassword = "", joinPassword = "", passwordDraft = "";
    ScreenMode passwordReturn;
    bool replacePassword;
    float refreshAt;
    enum ScreenMode { Home, HostOptions, Accounts, Nickname, Friends, Address, Join, Port, Share, Password, Steam }
    ScreenMode mode;
    void Go(ScreenMode target = ScreenMode.Home)
    {
        if (signingIn) Accounts.Cancel();
        mode = target;
        note = "";
        signingIn = false;
    }

    void ResetSetup()
    {
        if (!loading) return;
        loading = inOptions = sawOptions = applied = continued = false;
        loadingCursor = null;
        setup?.Detach();
        setup = null;
        selectionCode = 0;
        Time.timeScale = 1;
        Application.runInBackground = oldBackground;
        ReleaseCursor();
    }

    static void ReleaseCursor()
    {
        if (Cursor.lockState != CursorLockMode.None) Cursor.lockState = CursorLockMode.None;
        if (!Cursor.visible) Cursor.visible = true;
    }

    void Quit(string s)
    {
        chosen = null;
        Detach();
        shareAddress = "";
        join.Reset();
        roomPassword = joinPassword = passwordDraft = "";
        statusServer?.Dispose();
        statusServer = null;
        room?.Dispose();
        room = null; game = null;
        steamLobby.Leave();
        steamJoinHandled = steamCreatePending = steamInviteMode = false;
        Go();
        note = s; expanded = true; ended = false;
        if (loading)
        {
            ResetSetup();
            SceneManager.LoadScene(1);
        }
    }

    void Detach()
    {
        try
        {
            if (room != null && !room.Host && inOptions && !applied) setup?.CancelPreview();
            ResetChat();
            game?.Detach();
        }
        catch (Exception e) { Plugin.Output.LogWarning("Session cleanup: " + e.GetType().Name); }
    }

    void ReturnToLobby()
    {
        chosen = null;
        // Native Back has already run on the host. Replay it on peers, including
        // slower clients that can still be partway through the menu transition.
        // Only trigger a full reload when the host chose to end setup; guests
        // cannot force everyone back to the lobby by pressing Back themselves.
        bool reload = !room.Host && (setup == null || !setup.Back());
        ResetSetup();
        Go();
        expanded = true;
        if (reload) SceneManager.LoadScene(1);
        else ToggleNative(true);
    }

    void ToggleNative(bool hide)
    {
        if (!play || !quit || hidden == hide) return;
        play.enabled = quit.enabled = !hide;
        play.GetComponent<UnityEngine.UI.Button>().interactable = !hide;
        quit.GetComponent<UnityEngine.UI.Button>().interactable = !hide;
        hidden = hide;
    }
    bool FindMenu()
    {
        if (!play || !quit)
        {
            play = GameObject.Find("MenuButtonsHolder/PlayButton")?.GetComponent<UnityEngine.UI.Image>();
            quit = GameObject.Find("MenuButtonsHolder/ExitGameButton")?.GetComponent<UnityEngine.UI.Image>();
            hidden = false;
        }
        return play && quit && play.gameObject.activeInHierarchy && quit.gameObject.activeInHierarchy;
    }

    ScreenMode nameReturn;
    void EditName()
    {
        nameReturn = mode == ScreenMode.Accounts ? ScreenMode.Home : mode;
        draft = alias;
        replaceName = false;
        Go(ScreenMode.Nickname);
    }

    void FinishIdentity(string name)
    {
        name = Room.Clean(name);
        if (name.Length == 0) { note = Tr("Enter a nickname", "Bir takma ad gir"); return; }
        alias = name;
        Go(mode == ScreenMode.Nickname ? nameReturn : ScreenMode.Home);
    }

    void SignIn(string provider)
    {
        signingIn = true;
        Accounts.Start(provider);
        note = Tr("Continue in your browser", "Tarayıcıda devam et");
    }

    void Profile()
    {
        if (!signingIn) return;
        var name = Accounts.TakeName();
        if (name != null) { FinishIdentity(name); return; }
        switch (Accounts.Status)
        {
            case "unavailable": note = Tr("Sign-in unavailable", "Giriş kullanılamıyor"); break;
            case "failed": note = Tr("Sign-in failed", "Giriş başarısız"); break;
            default: return;
        }
        signingIn = false;
    }

    void ToggleMenu()
    {
        expanded = !expanded;
        Go();
        if (expanded) { addresses = Array.Empty<IPAddress>(); shareAddress = ""; }
        ToggleNative(expanded);
    }

    void OpenFriends(bool invite)
    {
        if (invite) social.Connect();
        steamInviteMode = invite;
        page = 0;
        refreshAt = 0;
        Go(ScreenMode.Friends);
    }

    void Back()
    {
        switch (mode)
        {
            case ScreenMode.Home:
                if (room == null) ToggleMenu();
                else Quit(Tr("Left the lobby", "Lobiden ayrıldın"));
                return;
            case ScreenMode.Nickname: Go(nameReturn); return;
            case ScreenMode.Password: Go(passwordReturn); return;
            case ScreenMode.Address or ScreenMode.Port or ScreenMode.Share: Go(addressReturn); return;
            case ScreenMode.Join:
                join.Reset();
                typedInvite = joinPassword = "";
                break;
            case ScreenMode.Friends when steamInviteMode:
                steamInviteMode = false;
                Go(ScreenMode.Steam);
                return;
            case ScreenMode.Steam:
                bool joined = steamLobby.Joined && room == null;
                if (room == null) steamLobby.Leave();
                steamCreatePending = false;
                if (joined) { OpenSteam(false); return; }
                break;
        }
        Go();
    }

    void Menu()
    {
        if (!FindMenu()) return;
        if (launchLobby != 0 && room == null && Compatibility.Supported)
        {
            addresses = Room.Adapters();
            adapter = 0;
            if (social.Connect() && alias.Length == 0) FinishIdentity(social.Persona);
            OpenSteam(false,false);
            steamInput = launchLobby.ToString();
            launchLobby = 0;
        }
        if (expanded) ToggleNative(true);
        if (!Application.isFocused) return;
        var act = chosen;
        chosen = null;
        act?.Invoke();
        if (showSettings) return;
        if (!expanded || !Compatibility.Supported) return;
        if (room == null && addresses.Length == 0)
        {
            addresses = Room.Adapters();
            adapter = 0;
            if (!checkedSteam)
            {
                checkedSteam = true;
                if (social.Connect()) FinishIdentity(social.Persona);
            }
        }
        if (act != null) return;
        switch (mode)
        {
            case ScreenMode.Join: JoinEditor(); break;
            case ScreenMode.Password or ScreenMode.Address or ScreenMode.Share or ScreenMode.Port or ScreenMode.Nickname:
                FieldEditor();
                break;
            case ScreenMode.Steam: SteamMenu(); break;
            case ScreenMode.Accounts: Profile(); break;
            case ScreenMode.Friends:
                if (Time.realtimeSinceStartup >= refreshAt) { social.Refresh(); refreshAt = Time.realtimeSinceStartup + 10; }
                social.Tick();
                page = Math.Min(page, Math.Max(0, (social.Online.Count - 1) / 5));
                break;
        }
    }

    void Language()
    {
        UI.SwitchLanguage();
        note = "";
    }

    void DrawMenu()
    {
        if (!play || !quit || !play.gameObject.activeInHierarchy || !quit.gameObject.activeInHierarchy) return;
        float x = play.transform.position.x;
        float h = Screen.height;
        float width = Math.Min(x * 1.88f, Math.Min(Screen.width * .38f, h * .55f));
        string language = Tr("TÜRKÇE", "ENGLISH");
        if (!expanded)
        {
            if (!play.enabled || !quit.enabled) return;
            float y = h - (play.transform.position.y + quit.transform.position.y) / 2;
            if (UI.Word(x, y, h * .066f, width, Tr("MULTIPLAYER", "ÇOK OYUNCULU"))) chosen = ToggleMenu;
            float center = Math.Min(h * .94f, h - quit.transform.position.y + h * .115f);
            float w = Math.Min(width, h * .23f);
            if (UI.Button(new Box(x - w / 2, center - h * .025f, w, h * .05f), language, size: .68f)) chosen = Language;
            return;
        }

        if (showSettings) { DrawSettings(); return; }

        var side = Pages.Side(Screen.width, Screen.height, play.transform.position.x);
        UI.Panel(side);
        bool lobby = mode == ScreenMode.Home && room != null;
        float units = mode switch
        {
            ScreenMode.HostOptions => 13.5f,
            ScreenMode.Steam => 14,
            ScreenMode.Join => 12,
            _ when lobby => 14,
            _ => 11
        };
        var stack = new Stack(side.Inset(side.H * .02f), units, h * .072f);
        string heading = mode switch
        {
            ScreenMode.Steam => Tr("STEAM LOBBIES", "STEAM LOBİLERİ"),
            ScreenMode.HostOptions => Tr("HOST GAME", "ODA KUR"),
            ScreenMode.Join => Tr("JOIN GAME", "ODAYA KATIL"),
            ScreenMode.Share => Tr("INVITE ADDRESS", "DAVET ADRESİ"),
            ScreenMode.Password => Tr("ROOM PASSWORD", "ODA ŞİFRESİ"),
            ScreenMode.Port => Tr("HOST PORT", "KURUCU PORTU"),
            ScreenMode.Address => Tr("RELAY ADDRESS", "AKTARICI ADRESİ"),
            ScreenMode.Accounts => Tr("PLAY AS", "OYUNCU ADI"),
            ScreenMode.Nickname => Tr("NICKNAME", "TAKMA AD"),
            ScreenMode.Friends => Tr("STEAM FRIENDS", "STEAM ARKADAŞLARI"),
            _ when lobby => Tr("LOBBY", "LOBİ"),
            _ => "ORPHANS"
        };
        UI.Title(stack.Next(1.3f), heading);
        string back = !lobby ? Tr("BACK", "GERİ") : room.Host ? Tr("CLOSE ROOM", "ODAYI KAPAT") : Tr("LEAVE", "AYRIL");
        if (UI.Button(stack.Foot(), back)) chosen = Back;
        UI.Text(stack.Foot(.8f), note, UI.gold);
        if (!Compatibility.Supported)
        {
            stack.Skip(1);
            UI.Text(stack.Next(), Compatibility.Checking ? Tr("Checking game files", "Dosyalar denetleniyor") :
                Tr("Requires Granny 1.3.5", "Granny 1.3.5 gerekli"));
            if (!Compatibility.Checking) UI.Text(stack.Next(), Tr("Unsupported game build", "Bu sürüm desteklenmiyor"));
            return;
        }
        switch (mode)
        {
            case ScreenMode.Join: DrawJoin(stack); break;
            case ScreenMode.Steam: DrawSteam(stack); break;
            case ScreenMode.HostOptions: DrawHost(stack); break;
            case ScreenMode.Friends: DrawFriends(stack); break;
            case ScreenMode.Accounts:
                stack.Skip(.6f);
                if (UI.Button(stack.Next(1.2f), Tr("NICKNAME", "TAKMA AD"))) chosen = EditName;
                if (UI.Button(stack.Next(1.2f), "STEAM")) chosen = () =>
                {
                    if (social.Persona.Length > 0 || social.Connect()) FinishIdentity(social.Persona);
                    else note = Tr("Steam is offline", "Steam çevrimdışı");
                };
                if (UI.Button(stack.Next(1.2f), "EPIC GAMES")) chosen = () => SignIn("Epic");
                if (UI.Button(stack.Next(1.2f), "GAME JOLT")) chosen = () => SignIn("GameJolt");
                break;
            case ScreenMode.Home:
                if (lobby) DrawLobby(stack);
                else DrawHome(stack, language);
                DrawCharacterCard();
                break;
            default: DrawField(stack); break;
        }
    }

    void DrawHome(Stack stack, string language)
    {
        if (UI.Option(stack.Next(), Tr("Name", "Adın"), alias.Length > 0 ? alias : Tr("Choose", "Seç"), part: .32f))
            chosen = () => Go(ScreenMode.Accounts);
        stack.Skip(.45f);
        if (UI.Button(stack.Next(1.3f), Tr("HOST GAME", "ODA KUR"), main: true)) chosen = () => Go(ScreenMode.HostOptions);
        if (UI.Button(stack.Next(1.3f), Tr("JOIN GAME", "ODAYA KATIL"))) chosen = OpenJoin;
        stack.Skip(.3f);
        if (UI.Button(stack.Next(), Tr("STEAM LOBBIES", "STEAM LOBİLERİ"))) chosen = () => OpenSteam(false);
        if (social.Persona.Length > 0 && UI.Button(stack.Next(), Tr("STEAM FRIENDS", "STEAM ARKADAŞLARI")))
            chosen = () => OpenFriends(false);
        stack.Skip(.25f);
        var row = stack.Next();
        if (UI.Button(row.Column(0, 2, row.H * .25f), Tr("SETTINGS", "AYARLAR"))) chosen = () => OpenSettings(SettingsTab.Display);
        if (UI.Button(row.Column(1, 2, row.H * .25f), language)) chosen = Language;
    }

    static int PageButtons(Box row, int current, int count)
    {
        if (UI.Button(row.Column(0, 2, row.H * .25f), Tr("< PREV", "< ÖNCEKİ"), enabled: current > 0)) return -1;
        if (UI.Button(row.Column(1, 2, row.H * .25f), Tr("NEXT >", "SONRAKİ >"), enabled: (current + 1) * 5 < count)) return 1;
        return 0;
    }

    void DrawFriends(Stack stack)
    {
        if (social.Online.Count == 0) UI.Text(stack.Next(), Tr("No Steam friends online", "Çevrimiçi arkadaş yok"));
        for (int j = 0; j < 5 && j + page * 5 < social.Online.Count; j++)
        {
            int index = j + page * 5;
            var friend = social.Online[index];
            if (UI.Button(stack.Next(), friend.name + (friend.granny ? "   ·   Granny" : ""))) chosen = () =>
            {
                if (!steamInviteMode) { social.OpenChat(index); return; }
                bool sent = steamLobby.InviteFriend(friend.id);
                Back();
                note = sent ? Tr("Steam lobby invite sent", "Steam lobi daveti gönderildi") : Tr("Could not send invite", "Davet gönderilemedi");
            };
        }
        if (social.Online.Count <= 5) return;
        int delta = PageButtons(stack.Next(), page, social.Online.Count);
        if (delta != 0) chosen = () => page += delta;
    }

    static string RoomError(string reason)
    {
        var (english, turkish) = InterfaceText.RoomError(reason);
        return Tr(english, turkish);
    }

    public void Update()
    {
        try
        {
            if (mode == ScreenMode.Steam || steamLobby.Busy || steamLobby.LobbyId != 0) steamLobby.Tick(room);
            int scene = SceneManager.GetActiveScene().buildIndex;
            TickSoloEncounter(scene);
            TickSoloHides(scene);
            TickSoloGrandpa(scene);
            TickGrandpaMenu(scene);
            TickGrannyMenu(scene);
            TickSoloWits(scene);
            TickSoloChase(scene);
            TickStanding(scene);
            // Prevent the main menu from freezing when timeScale gets stuck at 0.
            if (scene == 1 && room == null && Application.isFocused && Time.timeScale == 0)
                Time.timeScale = 1;
            if (room != null)
            {
                bool hasChat = Communications(scene);
                if (room.Error != null)
                {
                    chosen = null;
                    string problem = RoomError(room.Error);
                    if (room.Slot < 0 && !loading)
                    {
                        bool steam = SteamRoom;
                        ResetChat();
                        room.Dispose();
                        room = null;
                        if (steam) joinPassword = "";
                        Go(steam ? ScreenMode.Steam : ScreenMode.Join);
                        note = problem;
                    }
                    else Quit(problem);
                    return;
                }
                if (room.State.Stage != Phase.Lobby && Application.isFocused &&
                    (chosen == LeaveSession || !hasChat && !(inOptions && scene == 1) && Input.GetKeyDown(KeyCode.F10)))
                {
                    LeaveSession();
                    return;
                }
                // In the lobby already, for the figure in everybody's main menu.
                if (room.Host && room.State.Stage == Phase.Lobby && (room.State.Grandpa != GrandpaWanted || room.State.CleverGrandpa != GrandpaCleverWanted))
                    room.Publish(room.State with { Grandpa = GrandpaWanted, CleverGrandpa = GrandpaCleverWanted });
                if (room.State.Stage == Phase.Lobby && hasChat) return;
                // Settings opened in the lobby do not follow into the house.
                if (room.State.Stage != Phase.Lobby && (room.State.Stage != Phase.Play || !gameSettings)) showSettings = false;
                // The round is over: let go of the controls, or they catch the pointer before it reaches the button.
                if (room.State.Stage == Phase.Lost && scene == 3) game?.TypeChat(true);
                if (room.State.Stage == Phase.Lobby && loading && inOptions)
                {
                    ReturnToLobby();
                    return;
                }
                if (room.State.Stage != Phase.Lobby)
                {
                    if (!loading)
                    {
                        if (!FindMenu()) return;
                        Go();
                        loading = true;
                        loadedAt = Time.realtimeSinceStartup;
                        oldBackground = Application.runInBackground;
                        Application.runInBackground = true;
                        Time.timeScale = 1;
                        // Enter the same native setup as Play. The game itself
                        // owns difficulty, locks, lighting, theme and intro.
                        ToggleNative(false);
                        var nativePlay = play.GetComponent<ClickPlayButton>();
                        if (!nativePlay) nativePlay = UnityEngine.Object.FindObjectOfType<ClickPlayButton>(true);
                        inOptions = true;
                        setup = new RoundMenu();
                        if (!room.Host) setup.LockSharedOptions();
                        nativePlay.TaskOnClick();
                        return;
                    }
                    if (inOptions)
                    {
                        if (scene == 1)
                        {
                            if (play && !play.gameObject.activeInHierarchy) sawOptions = true;
                            if (room.Host)
                            {
                                if (sawOptions && play && play.gameObject.activeInHierarchy)
                                {
                                    room.CancelSetup();
                                    ReturnToLobby();
                                    return;
                                }
                                if (setup.Ready)
                                {
                                    selectionCode = setup.Read();
                                    if (room.State.Preview != selectionCode || room.State.BenOE != UI.BenOE.Value || room.State.Clever != UI.Clever.Value || room.State.Grandpa != GrandpaWanted || room.State.CleverGrandpa != GrandpaCleverWanted || room.State.Limping != setup.Limping)
                                        room.Publish(room.State with { Preview = selectionCode, Limping = setup.Limping, BenOE = UI.BenOE.Value, Clever = UI.Clever.Value, Grandpa = GrandpaWanted, CleverGrandpa = GrandpaCleverWanted });
                                }
                            }
                            else if (!continued && room.State.Setup == 0 && setup.Ready)
                            {
                                byte preview = room.State.Preview;
                                if (preview != 0 && (preview != setup.Read() || setup.Limping != room.State.Limping)) setup.Preview(preview, room.State.Limping);
                            }
                            else if (!continued && room.State.Setup != 0 && setup.Ready && Time.realtimeSinceStartup - loadedAt > 2)
                            {
                                if (!applied)
                                {
                                    setup.Apply(room.State.Setup, room.State.Limping);
                                    applied = true;
                                    continueAt = Time.realtimeSinceStartup + .2f;
                                }
                                else if (Time.realtimeSinceStartup >= continueAt)
                                {
                                    setup.Continue(room.State.Setup, room.State.Limping);
                                    continued = true;
                                }
                            }
                            if (!room.Host && room.State.Setup != 0 && Time.realtimeSinceStartup - loadedAt > 15 && !applied && !setup.Ready)
                                Quit(Tr("Cannot load settings", "Ayarlar yüklenemedi"));
                            return;
                        }
                        if (room.Host && room.State.Setup == 0)
                        {
                            if (setup.Committed != 0) selectionCode = setup.Committed;
                            if (selectionCode == 0) { Quit(Tr("Cannot read settings", "Ayarlar okunamadı")); return; }
                            room.Publish(room.State with { Setup = selectionCode, Preview = selectionCode, Limping = setup.Committed != 0 ? setup.CommittedLimp : room.State.Limping, BenOE = UI.BenOE.Value, Clever = UI.Clever.Value, Grandpa = GrandpaWanted, CleverGrandpa = GrandpaCleverWanted });
                        }
                        if (scene == 2)
                        {
                            if (!room.Host)
                            {
                                if (!guestSkip) guestSkip = UnityEngine.Object.FindObjectOfType<clickSkipButton>(true);
                                if (guestSkip && guestSkip.enabled) guestSkip.enabled = false;
                                if (room.State.EnteredHouse) SceneManager.LoadScene(3);
                            }
                            return;
                        }
                        if (room.Host && scene == 3) room.Publish(room.State with { EnteredHouse = true });
                        setup.Detach();
                        setup = null;
                        inOptions = false;
                        loadedAt = Time.realtimeSinceStartup;
                    }
                    if (scene == 4)
                    {
                        if (!ended && game != null) { game.Escape(1); ended = true; }
                        return;
                    }
                    if (room.State.Stage >= Phase.Won && room.State.ExitFor(room.Slot) == 1 && scene == 3 && !ended)
                    {
                        ended = true; SceneManager.LoadScene(4); return;
                    }
                    if (scene != 3)
                    {
                        if (Time.realtimeSinceStartup - loadedAt > 4) Quit(Tr("Game over", "Oyun bitti"));
                        return;
                    }
                    // Once this house is ready only the slowest player is missing, and the host lets
                    // that one go (Game.Tick).
                    if ((room.State.Stage == Phase.Loading || room.JoinedLate && (game == null || game.WaitingForHouse)) &&
                        Time.realtimeSinceStartup - loadedAt > (game?.LoadedHouse != true ? 150 : room.Host ? float.MaxValue : 300))
                    {
                        Quit(Tr("Loading timed out", "Yükleme süresi doldu")); return;
                    }
                    if (game == null)
                    {
                        var h = UnityEngine.Object.FindObjectsOfType<Hero>(true).FirstOrDefault();
                        var b = UnityEngine.Object.FindObjectsOfType<EnemyAIGranny>(true).FirstOrDefault();
                        if (h && b)
                        {
                            game = new Game(room, h, b);
                            game.MainMenuRequested += () => Quit(Tr("Left the session", "Oturumdan çıktın"));
                        }
                    }
                    game?.Tick();
                    return;
                }
                if (scene != 1) { Quit(Tr("Join from the main menu", "Ana menüden katıl")); return; }
            }
            if (scene == 1) Menu();
        }
        catch (FormatException) { Quit(Tr("Copy an Orphans invite", "Orphans davetini kopyala")); }
        catch (Exception e)
        {
            Plugin.Output.LogError(e);
            string reason = e is System.Net.Sockets.SocketException
                ? Tr("Local port is busy", "Yerel bağlantı noktası kullanımda")
                : !loading ? Tr("Cannot open lobby", "Lobi açılamadı")
                : inOptions ? Tr("Could not load settings", "Ayarlar yüklenemedi")
                : Tr("House sync error", "Ev eşitleme hatası");
            Quit(reason);
        }
        finally { chosen = null; }
    }
    // Host look controllers run in LateUpdate, possibly after our own.
    internal System.Collections.IEnumerator AfterAnimation()
    {
        var end = new WaitForEndOfFrame();
        while (true)
        {
            yield return end;
            if (room == null || !room.Host || game == null) continue;
            try { game.LateEnemies(room.State); }
            catch (Exception e) { Plugin.Output.LogError(e); }
        }
    }

    void LeaveSession()
    {
        if (room != null && room.State.Stage != Phase.Lobby) Quit(Tr("Left the lobby", "Lobiden ayrıldın"));
    }

    void DrawLeave(float x, float y, string text = null)
    {
        if (Application.isFocused)
        {
            // Only the loading screen gives the pointer back to the house afterwards.
            if (text == null && !inOptions && (Cursor.lockState != CursorLockMode.None || !Cursor.visible))
                loadingCursor = (Cursor.lockState, Cursor.visible);
            ReleaseCursor();
        }
        float h = Screen.height * .055f, w = h * 5;
        if (UI.Button(new Box(Screen.width * x - w / 2, Screen.height * y - h / 2, w, h),
            text ?? Tr("Leave   F10", "Ayrıl   F10"))) chosen = LeaveSession;
    }

    (ScreenMode, bool, bool, bool, bool) lastPage;
    public void LateUpdate()
    {
        TickGrandpaStage(SceneManager.GetActiveScene().buildIndex);
        grannyMenu?.Late();
        DrawOpening(SceneManager.GetActiveScene().buildIndex);
        UI.Begin();
        soloWits?.Late(Time.deltaTime);
        var shown = (mode, expanded, showSettings, tab == SettingsTab.Character, room != null);
        if (shown != lastPage) { lastPage = shown; UI.Settle(); }
        try
        {
            grandpaStage?.Draw();
            if (room != null || SceneManager.GetActiveScene().buildIndex == 1)
                UI.VersionLabel();
            DrawEncounterSetting();
            if (loading && room != null)
            {
                var f = room.State;
                if (inOptions)
                {
                    if (!room.Host && SceneManager.GetActiveScene().buildIndex == 1)
                    {
                        setup?.LockSharedOptions();
                        string text = f.Setup == 0 ? Tr("Waiting for the host", "Kurucu bekleniyor") :
                            Tr("Joining the game...", "Oyuna katılıyor...");
                        UI.Caption(Screen.width * .5f, Screen.height * .962f, Screen.width * .4f, text);
                        if (f.Stage != Phase.Lobby) DrawLeave(.8f, .902f, Tr("Leave", "Ayrıl"));
                    }
                    return;
                }
                bool over = false;
                if (room.JoinedLate && f.Stage == Phase.Play && (game == null || game.WaitingForHouse))
                {
                    UI.Banner(Tr("Joining","Katılınıyor"),Tr("Updating the house","Ev güncelleniyor"));
                    DrawLeave(.5f, .78f);
                    return;
                }
                if (f.Stage != Phase.Loading && loadingCursor is { } cursor)
                {
                    loadingCursor = null;
                    Cursor.lockState = cursor.mode;
                    Cursor.visible = cursor.visible;
                }
                if (f.Stage == Phase.Loading)
                {
                    int ready = 0;
                    for (int i = 0; i < Frame.MaxPlayers; i++) if (f.Has(i) && f.Players[i].Ready) ready++;
                    UI.Banner("Orphans", Tr("Preparing the house", "Ev hazırlanıyor") + "    " + ready + " / " + f.Count);
                    DrawLeave(.5f, .78f);
                }
                else if (f.Stage >= Phase.Won && f.ExitFor(room.Slot) != 0 && !ended)
                {
                    over = true;
                    UI.Banner(f.ExitFor(room.Slot) == 2 ? Tr("Escaped by car", "Arabayla kaçtın") : Tr("Escaped through the tunnels", "Tünellerden kaçtın"), "");
                }
                else if (f.Stage == Phase.Lost)
                {
                    over = true;
                    if (EndingShown()) UI.Banner(Tr("Game over", "Oyun bitti"), "");
                }
                else if (!ended)
                {
                    game?.Hud(f);
                    if (showSettings && f.Stage == Phase.Play) DrawSettings();
                    else if (game?.PauseShown == true) DrawPauseButtons();
                }
                if (over) DrawLeave(.5f, .78f, Tr("Main menu   F10", "Ana menü   F10"));
            }
            else if (SceneManager.GetActiveScene().buildIndex == 3) Grandpa.Current?.Rifle?.Hud();
            else if (SceneManager.GetActiveScene().buildIndex == 1)
            {
                if (Application.isFocused && play && quit && play.gameObject.activeInHierarchy && quit.gameObject.activeInHierarchy)
                {
                    ReleaseCursor();
                    if (expanded && Time.timeScale == 0) Time.timeScale = 1;
                }
                DrawMenu();
            }
        }
        catch (Exception e) { if (!guiError) Plugin.Output.LogError(e); guiError = true; ToggleNative(false); }
        finally { try { DrawChat(); RestPortraits(); } finally { UI.End(); } }
    }
    public void OnApplicationQuit()
    {
        UI.Saving.Tick(Time.realtimeSinceStartup, true);
        if (signingIn) Accounts.Cancel();
        Detach();
        statusServer?.Dispose();
        statusServer = null;
        room?.Dispose();
        steamLobby.Dispose();
        Chalk.Clear();
    }
}
