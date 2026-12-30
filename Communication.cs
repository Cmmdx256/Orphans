using System;
using System.Collections.Generic;
using UnityEngine;
using static Orphans.UI;

namespace Orphans;

internal sealed partial class Session
{
    bool sharedDay, writing, allowLate;
    int voiceRange;
    string draftChat = "";
    float chatUntil, voiceErrorUntil;
    readonly Queue<string> conversation = new();
    Voice voice;
    // Until when each player counts as talking, so their voice follows them meanwhile.
    readonly float[] voiceUntil = new float[Frame.MaxPlayers];
    // Players silenced on this computer only. The name is kept, so leaving and
    // coming back does not undo it.
    readonly HashSet<string> silenced = new(StringComparer.OrdinalIgnoreCase);
    bool Silenced(int slot) => slot != room.Slot && silenced.Contains(room.Name(slot));
    void Silence(int slot) { if (!silenced.Remove(room.Name(slot))) silenced.Add(room.Name(slot)); }
    bool showSettings, gameSettings;
    // Asked for with the buttons of the lobby.
    bool askChat, sendChat, holdTalk;
    readonly RemoveConfirm removal = new();
    Look dressed;
    Room dressedFor;
    void SetGameSettings(bool active)
    {
        gameSettings = showSettings = active;
        game?.TypeChat(active);
        if (active) ReleaseCursor();
        else
        {
            Cursor.visible = false;
            Cursor.lockState = CursorLockMode.Locked;
        }
    }
    int localFov => UI.Fov.Value;
    bool lockFov;
    bool optionsEditable => room == null || room.Host && room.State.Stage == Phase.Lobby;
    void ApplyRules()
    {
        room.Configure(sharedDay, lockFov ? (localFov == 0 ? 70 : localFov) : 0, voiceRange, allowLate);
    }

    void StopAudio()
    {
        voice?.Dispose();
        voice = null;
        Array.Clear(voiceUntil);
    }
    void ResetChat()
    {
        StopAudio();
        gameSettings = showSettings = writing = askChat = sendChat = holdTalk = false;
        conversation.Clear();
        draftChat = "";
        chatUntil = voiceErrorUntil = 0;
        silenced.Clear();
        removal.Clear();
        game?.TypeChat(false);
    }
    bool RemoveArmed(int slot) => removal.Armed(slot, room.Name(slot), room.State.Active, Time.realtimeSinceStartup);
    void PressRemove(int slot)
    {
        if (!room.Host || slot == room.Slot || !room.State.Has(slot)) return;
        if (removal.Press(slot, room.Name(slot), room.State.Active, Time.realtimeSinceStartup)) room.Remove(slot, name: room.Name(slot));
    }
    static string RemoveLabel(bool armed) => armed ? Tr("SURE?","EMİN MİSİN?") : Tr("REMOVE","ÇIKAR");

    void Talk(bool active)
    {
        float now = Time.realtimeSinceStartup;
        try
        {
            // The others stay audible while a settings page is open.
            bool hear = UI.Volume.Value > 0 && room.Slot >= 0 && now >= voiceErrorUntil;
            bool audio = active && hear;
            bool talk = room.State.Stage == Phase.Lobby ? holdTalk : Input.GetKey(UI.TalkKey.Value);
            if (hear) voice ??= new Voice();
            voice?.Set(hear, audio && !writing && Application.isFocused && UI.Push.Value && talk, UI.Volume.Value, UI.Microphone.Value);
            while (voice != null && voice.Take(out var block)) room.Speak(block);
            bool playing = game != null && room.State.Stage == Phase.Play;
            while (room.ReceiveMessage(out var msg))
            {
                if (!room.State.Has(msg.From)) continue;
                bool mute = Silenced(msg.From);
                if (msg.Audio != null)
                {
                    if (playing) game.Speaking(msg.From,now+.23f);
                    if (hear && !mute)
                    {
                        voiceUntil[msg.From] = now + 1;
                        Place(msg.From, playing);
                        voice.Receive(msg.From, msg.Audio);
                    }
                    continue;
                }
                if (mute) continue;
                if (conversation.Count == 5) conversation.Dequeue();
                conversation.Enqueue(room.Name(msg.From) + "  -  " + msg.Text);
                chatUntil = now + 7;
            }
            for (int i = 0; voice != null && i < voiceUntil.Length; i++)
            {
                if (!room.State.Has(i) || Silenced(i)) voice.Forget(i);
                else if (now < voiceUntil[i]) Place(i, playing);
            }
        }
        catch (Exception e)
        {
            Plugin.Output.LogWarning("Voice: " + e.GetType().Name);
            StopAudio();
            voiceErrorUntil = now + 6;
        }
    }
    // Where a speaker is heard from. In the lobby and for spectators it is straight ahead.
    void Place(int slot, bool playing)
    {
        float left = 1, right = 1, muffle = 0;
        if (playing && UI.Spatial.Value) (left, right, muffle) = game.VoiceAt(room.State, slot);
        voice.Place(slot, left, right, muffle);
    }
    bool Communications(int scene)
    {
        if (scene != 3) game?.ClearMarks();
        bool lobby = room.State.Stage == Phase.Lobby && mode == ScreenMode.Home && expanded;
        bool play = scene == 3 && room.State.Stage == Phase.Play && game != null && game.CanChat;
        // What he wears when the game begins, or when he joins one, he wears until it is over.
        if (room.State.Stage != Phase.Play || dressedFor != room) { dressed = UI.Look; dressedFor = room; }
        room.Wear(dressed);
        if (gameSettings)
        {
            if (play && Application.isFocused)
            {
                ReleaseCursor();
                if (Input.GetKeyDown(KeyCode.Escape)) showSettings = false;
            }
            else showSettings = false;
            if (!showSettings) SetGameSettings(false);
            Talk(false);
            return true;
        }
        bool available = room.Slot >= 0 && (lobby || play) && !showSettings;
        if (writing && (!available || !Application.isFocused))
        {
            writing = false;
            draftChat = "";
            game?.TypeChat(false);
        }
        // Pressing any other button in the lobby puts the message away.
        if (writing && lobby && chosen != null)
        {
            writing = false;
            draftChat = "";
        }
        bool closedNow = false, open = askChat || play && Application.isFocused && Input.GetKeyDown(UI.ChatKey.Value), send = EnterKey() || sendChat;
        askChat = sendChat = false;
        if (available && !writing && open)
        {
            writing = true;
            game?.TypeChat(true);
        }
        else if (writing)
        {
            if (Input.GetKeyDown(KeyCode.Escape) || send)
            {
                if (send && !room.Say(draftChat) && draftChat.Trim().Length > 0) return true;
                writing = false;
                game?.TypeChat(false);
                draftChat = "";
                closedNow = true;
            }
            else foreach (char c in Input.inputString)
            {
                if (c == '\b' && draftChat.Length > 0) draftChat = draftChat.Substring(0,draftChat.Length-1);
                else if (Room.ChatLetter(c) && draftChat.Length < 48) draftChat += c;
            }
        }
        Talk(available);
        // The key that closed chat is still down: the lobby must not read it again.
        return writing || closedNow;
    }
    static string MicText(MicTrouble trouble) => trouble switch
    {
        MicTrouble.Missing => Tr("No microphone found","Mikrofon bulunamadı"),
        MicTrouble.Busy => Tr("Another program holds the microphone","Mikrofonu başka bir program kullanıyor"),
        MicTrouble.Failed => Tr("The microphone cannot be opened","Mikrofon açılamıyor"),
        MicTrouble.Silent => Tr("Only silence: check mute and Windows microphone privacy",
            "Hiç ses gelmiyor: sessize almayı ve Windows mikrofon iznini kontrol et"),
        _ => ""
    };
    string AudioNote()
    {
        if (voice == null) return Time.realtimeSinceStartup < voiceErrorUntil ? Tr("Audio device unavailable","Ses aygıtı kullanılamıyor") : "";
        if (voice.Trouble != MicTrouble.None && UI.Push.Value) return MicText(voice.Trouble);
        if (voice.NoOutput) return Tr("No sound output device","Ses çıkış aygıtı yok");
        return voice.Recording ? Tr("Microphone on","Mikrofon açık") : "";
    }
    // Hold to try the microphone: a level bar and what is wrong, if anything. Nothing is sent.
    void DrawMicTest(Stack rows)
    {
        var row = rows.Next();
        var button = row.Left(row.W * .5f);
        bool on = UI.Volume.Value > 0;
        if (on && UI.Hold(button, UI.Button(button, Tr("HOLD TO TEST MICROPHONE","BASILI TUT, MİKROFONU DENE"),
            chosen: voice?.Recording == true)))
            (voice ??= new Voice()).Test(UI.Microphone.Value);
        var rest = row.Rest(button.W, row.H * .5f);
        UI.Meter(new Box(rest.X, rest.Y + rest.H * .35f, rest.W, rest.H * .3f), voice?.Level ?? 0);
        string note = voice == null || !on ? "" : voice.Trouble != MicTrouble.None ? MicText(voice.Trouble) :
            voice.UsingDefault ? Tr("Chosen microphone missing, using the default","Seçili mikrofon yok, varsayılan kullanılıyor") : "";
        UI.Text(rows.Next(.8f), note, UI.gold);
    }

    void DrawChat()
    {
        holdTalk = false;
        if (room == null || showSettings || game?.WaitingForHouse == true || mode != ScreenMode.Home) return;
        if (room.State.Stage == Phase.Lobby) { if (room.Slot >= 0 && expanded && play) DrawLobbyChat(); return; }
        if (room.State.Stage != Phase.Play) return;
        float h = Screen.height, w = Screen.width, x = w * .025f, y = h * .84f;
        if (writing || Time.realtimeSinceStartup < chatUntil)
        {
            float row = y - conversation.Count * h * .037f;
            foreach (var line in conversation)
            {
                UI.Label(x,row,w*.435f,h*.033f,line,Color.white);
                row += h * .037f;
            }
        }
        if (writing) UI.Label(x,y,w*.435f,h*.036f,"> " + draftChat + "_",UI.gold);
        UI.Label(x,y+h*.045f,w*.4f,h*.031f,AudioNote(),UI.gold);
    }

    void DrawLobbyChat()
    {
        var rows = new Stack(Pages.Chat(Screen.width,Screen.height,play.transform.position.x),6.6f,Screen.height*.06f);
        var buttons = rows.Foot(1.3f);
        if (writing)
        {
            float w = buttons.W * .3f;
            UI.Field(new Box(buttons.X,buttons.Y,buttons.W-w-buttons.H*.15f,buttons.H),draftChat,"",true);
            if (UI.Button(new Box(buttons.Right-w,buttons.Y,w,buttons.H),Tr("SEND","GÖNDER"),main:true)) sendChat = true;
        }
        else
        {
            if (UI.Button(buttons.Column(0,2,buttons.H*.2f),Tr("WRITE A MESSAGE","MESAJ YAZ"))) askChat = true;
            var talkKey = buttons.Column(1,2,buttons.H*.2f);
            if (UI.Volume.Value > 0 && UI.Push.Value)
            {
                holdTalk = UI.Hold(talkKey,UI.Button(talkKey,Tr("HOLD TO TALK","BASILI TUT, KONUŞ"),chosen:voice?.Recording == true));
            }
            else if (UI.Button(talkKey,Tr("VOICE CHAT","SESLİ SOHBET"))) OpenSettings(SettingsTab.Sound);
        }
        string audio = AudioNote();
        if (audio.Length > 0) UI.Text(rows.Foot(.8f),audio,UI.gold,.86f);
        // The newest message is always just above the buttons.
        var lines = conversation.ToArray();
        for (int i = lines.Length - 1; i >= 0 && rows.Middle.H > Screen.height * .036f; i--) UI.Text(rows.Foot(.75f),lines[i],Color.white,.9f,-1);
    }
}
