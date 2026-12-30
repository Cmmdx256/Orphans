using System;
using UnityEngine;
using static Orphans.UI;

namespace Orphans;

// One window for the character and every setting. It opens from the menu, the lobby and
// the pause menu of the house, and everything in it is a button.
internal sealed partial class Session
{
    enum SettingsTab { Character, Display, Sound, Players, Rules, Keys }
    SettingsTab tab;
    // The page to go back to when the character was opened from here.
    SettingsTab? cameFrom;

    void OpenSettings(SettingsTab at)
    {
        tab = at;
        cameFrom = null;
        showSettings = true;
    }

    void CloseSettings()
    {
        if (gameSettings) SetGameSettings(false);
        else showSettings = false;
        if (room == null) StopAudio();
    }

    // Once the game has begun everybody stays who he is, and the rules of the room stay as they are.
    bool Offered(SettingsTab at) => at switch
    {
        SettingsTab.Character or SettingsTab.Rules => !gameSettings && (room == null || room.State.Stage != Phase.Play),
        SettingsTab.Players => room != null && room.Slot >= 0,
        _ => true
    };

    static string TabName(SettingsTab at) => at switch
    {
        SettingsTab.Character => Tr("CHARACTER", "KARAKTER"),
        SettingsTab.Display => Tr("SCREEN", "GÖRÜNTÜ"),
        SettingsTab.Sound => Tr("VOICE", "SES"),
        SettingsTab.Players => Tr("PLAYERS", "OYUNCULAR"),
        SettingsTab.Rules => Tr("ROOM RULES", "ODA KURALLARI"),
        _ => Tr("KEYS", "TUŞLAR")
    };

    void DrawSettings()
    {
        UI.Shade(gameSettings ? .5f : .66f);
        var page = Pages.Wide(Screen.width, Screen.height);
        UI.Panel(page, .82f);
        var inside = page.Inset(page.H * .03f);
        if (!Offered(tab)) tab = SettingsTab.Display;
        if (tab == SettingsTab.Character) { DrawCharacters(inside); return; }
        var menu = inside.Left(inside.W * .27f);
        var body = inside.Rest(menu.W, page.H * .04f);

        var tabs = new Stack(menu, 9.6f, page.H * .098f);
        UI.Title(tabs.Next(1.3f), Tr("SETTINGS", "AYARLAR"));
        if (UI.Button(tabs.Foot(1.1f), gameSettings ? Tr("RESUME", "OYUNA DÖN") : Tr("BACK", "GERİ"), main: true)) { CloseSettings(); return; }
        foreach (SettingsTab at in Enum.GetValues(typeof(SettingsTab)))
        {
            if (!Offered(at)) continue;
            if (!UI.Button(tabs.Next(), TabName(at), chosen: tab == at)) continue;
            cameFrom = tab;
            tab = at;
        }
        if (tab == SettingsTab.Character) return;
        var rows = new Stack(body, tab is SettingsTab.Players or SettingsTab.Keys ? 14 : 10.4f, page.H * .086f);
        UI.Title(rows.Next(1.25f), tab == SettingsTab.Keys ? Tr("KEYS IN THE HOUSE", "EVDEKİ TUŞLAR") : TabName(tab));
        rows.Skip(.25f);
        switch (tab)
        {
            case SettingsTab.Display: DrawDisplay(rows); break;
            case SettingsTab.Sound: DrawSound(rows); break;
            case SettingsTab.Players: DrawPlayers(rows); break;
            case SettingsTab.Rules: DrawRules(rows); break;
            default: DrawKeys(rows); break;
        }
    }

    static int Wrap(int value, int count) => (value % count + count) % count;

    void DrawDisplay(Stack rows)
    {
        if (UI.Option(rows.Next(), Tr("Language", "Dil"), Tr("ENGLISH", "TÜRKÇE"))) UI.SwitchLanguage();
        int step = UI.Stepper(rows.Next(), Tr("Text size", "Yazı boyutu"), UI.TextScale.Value + " / 100", part: .5f);
        if (step != 0) UI.TextScale.Value = Math.Clamp(UI.TextScale.Value + 5 * step, 75, 125);
        step = UI.Stepper(rows.Next(), Tr("Resolution", "Çözünürlük"), Screen.width + " x " + Screen.height, part: .5f);
        if (step != 0)
        {
            int[] widths = { 960, 1280, 1600, 1920 };
            int at = step > 0 ? Array.FindIndex(widths, w => w > Screen.width) : Array.FindLastIndex(widths, w => w < Screen.width);
            int width = widths[at >= 0 ? at : step > 0 ? 0 : widths.Length - 1];
            Screen.SetResolution(width, width * 9 / 16, Screen.fullScreen);
        }
        if (UI.Switch(rows.Next(), Tr("Fullscreen", "Tam ekran"), Screen.fullScreen)) Screen.fullScreen = !Screen.fullScreen;
        step = UI.Stepper(rows.Next(), Tr("Field of view", "Görüş açısı"), localFov == 0 ? Tr("Default", "Standart") : localFov.ToString(), part: .5f);
        if (step != 0)
        {
            // The game's own angle, then 55 to 110.
            int at = Wrap((localFov == 0 ? 0 : (localFov - 50) / 5) + step, 13);
            UI.Fov.Value = at == 0 ? 0 : 50 + at * 5;
            // A shared view angle is the host's own.
            if (room != null && optionsEditable && room.LockedFov > 0) ApplyRules();
        }
        if (UI.Switch(rows.Next(), Tr("Name tags", "Oyuncu adları"), UI.Tags.Value)) UI.Tags.Value = !UI.Tags.Value;
    }

    void DrawSound(Stack rows)
    {
        bool voice = UI.Volume.Value > 0;
        if (UI.Switch(rows.Next(), Tr("Voice chat", "Sesli sohbet"), voice))
        {
            UI.Volume.Value = voice ? 0 : 100;
            UI.Push.Value = !voice;
        }
        int step = UI.Stepper(rows.Next(), Tr("Volume", "Ses düzeyi"), Tr(UI.Volume.Value + " %", "%" + UI.Volume.Value), voice, .5f);
        if (step != 0) UI.Volume.Value = Math.Clamp(UI.Volume.Value + 25 * step, 25, 200);
        if (UI.Switch(rows.Next(), Tr("My microphone", "Mikrofonum"), voice && UI.Push.Value, voice)) UI.Push.Value = !UI.Push.Value;
        step = UI.Stepper(rows.Next(), Tr("Device", "Aygıt"), UI.Microphone.Value.Length == 0 ? Tr("Default", "Standart") : MicChoice.Label(UI.Microphone.Value), voice, .38f);
        if (step != 0) UI.Microphone.Value = Voice.NextInput(UI.Microphone.Value, step);
        DrawMicTest(rows);
        if (UI.Switch(rows.Next(), Tr("Voices come from the player", "Ses oyuncunun yönünden gelsin"), UI.Spatial.Value, voice)) UI.Spatial.Value = !UI.Spatial.Value;
        rows.Skip(.3f);
        UI.Text(rows.Next(.8f), Tr("In the house hold ", "Evde konuşmak için basılı tut: ") + KeyName(UI.TalkKey.Value) + Tr(" to talk", ""), UI.gold);
    }

    void DrawPlayers(Stack rows)
    {
        var f = room.State;
        for (int i = 0; i < Frame.MaxPlayers; i++)
        {
            if (!f.Has(i)) continue;
            var row = rows.Next();
            var name = row.Left(row.W * .5f);
            UI.Text(name, room.Name(i) + (i == room.Slot ? Tr("   you", "   sen") : i == 0 ? Tr("   host", "   kurucu") : ""),
                i == room.Slot ? UI.gold : Color.white, .74f, -1);
            if (i == room.Slot) continue;
            var side = row.Rest(name.W, 0);
            bool quiet = Silenced(i);
            if (UI.Button(side.Column(0, 2, row.H * .2f), quiet ? Tr("MUTED", "SUSTURULDU") : Tr("MUTE", "SUSTUR"), chosen: quiet)) Silence(i);
            if (!room.Host) continue;
            bool armed = RemoveArmed(i);
            if (UI.Button(side.Column(1, 2, row.H * .2f), RemoveLabel(armed), main: armed)) PressRemove(i);
        }
        if (f.Count == 1) UI.Text(rows.Next(), Tr("Nobody else is here yet", "Henüz başka kimse yok"), new Color(1, 1, 1, .6f));
    }

    void DrawRules(Stack rows)
    {
        bool edit = optionsEditable, changed = false;
        bool first = room?.SharedDay ?? sharedDay, late = room?.AllowLateJoin ?? allowLate;
        if (UI.Switch(rows.Next(), Tr("Day ends on the first death", "İlk ölümde gün bitsin"), first, edit)) { sharedDay = !first; changed = true; }
        if (UI.Switch(rows.Next(), Tr("Friends can join later", "Sonradan katılmak serbest"), late, edit)) { allowLate = !late; changed = true; }
        bool locked = room == null ? lockFov : room.LockedFov > 0;
        if (UI.Switch(rows.Next(), Tr("Same view angle for all", "Görüş açısı herkeste aynı") + (room?.LockedFov > 0 ? "   " + room.LockedFov : ""), locked, edit))
        {
            lockFov = !locked;
            changed = true;
        }
        int range = room?.VoiceRange ?? voiceRange;
        int step = UI.Stepper(rows.Next(), Tr("Voices reach", "Ses mesafesi"), range == 0 ? Tr("Everywhere", "Her yer") : range + " m", edit, .5f);
        if (step != 0) { voiceRange = Wrap(range / 5 + step, 8) * 5; changed = true; }
        if (changed && room != null) ApplyRules();
        rows.Skip(.3f);
        UI.Text(rows.Next(.8f), edit ? Tr("For the rooms you host", "Kurduğun odalar için geçerli")
            : Tr("Only the host, before the game starts", "Yalnız kurucu, oyun başlamadan değiştirir"), new Color(1, 1, 1, .6f));
    }

    static string KeyName(KeyCode key) => GameLanguage.KeyName(key.ToString(), UI.Turkish);

    void DrawKeys(Stack rows)
    {
        void Line(string what, string key)
        {
            var row = rows.Next(.86f);
            UI.Text(row.Left(row.W * .68f), what, Color.white, .8f, -1);
            UI.Text(row.Rest(row.W * .68f, 0), key, UI.gold, .8f, 1);
        }
        Line(Tr("Pause menu and settings", "Oyun menüsü ve ayarlar"), "Esc");
        Line(Tr("Leave the room", "Odadan ayrıl"), "F10");
        Line(Tr("Write a message", "Mesaj yaz"), KeyName(UI.ChatKey.Value));
        Line(Tr("Talk, hold", "Konuş, basılı tut"), KeyName(UI.TalkKey.Value));
        Line(Tr("Wave, call over", "El salla, çağır"), KeyName(UI.Wave.Value) + "   " + KeyName(UI.Come.Value));
        Line(Tr("Silence, point", "Sus, göster"), KeyName(UI.Hush.Value) + "   " + KeyName(UI.Point.Value));
        Line(Tr("See the team, hold", "Takımı gör, basılı tut"), "Tab");
        Line(Tr("Car: get in or out, change seat", "Araba: bin veya in, koltuk değiştir"), "R   " + KeyName(KeyCode.Space));
        Line(Tr("Car: start, back, forward", "Araba: çalıştır, geri, ileri"), "E   S   W");
        rows.Skip(.4f);
        string pair = KeyName(UI.ChatKey.Value) + "   " + KeyName(UI.TalkKey.Value);
        if (UI.Stepper(rows.Next(1.1f), Tr("Message and talk keys", "Mesaj ve konuşma tuşu"), pair, part: .58f) == 0) return;
        bool other = UI.TalkKey.Value == KeyCode.V;
        UI.TalkKey.Value = other ? KeyCode.X : KeyCode.V;
        UI.ChatKey.Value = other ? KeyCode.Y : KeyCode.T;
    }

    // ---- The character ----

    readonly Game.Portrait[] portraits = { new(false), new(true) };
    readonly System.Random surprise = new();
    float portraitSeen;
    bool portraitBroken;

    void DrawPortrait(Box b, bool male, bool alive)
    {
        if (portraitBroken) return;
        portraitSeen = Time.realtimeSinceStartup;
        UI.Lantern(b, alive);
        try { UI.Picture(b, portraits[male ? 1 : 0].Take(b, UI.Look, Math.Max(0, room?.Slot ?? 0), alive)); }
        catch (Exception e)
        {
            // The choice still works by name when this computer cannot draw the picture.
            portraitBroken = true;
            Plugin.Output.LogWarning("Character picture: " + e.GetType().Name);
        }
    }

    // The models are put away soon after the last picture was shown.
    void RestPortraits()
    {
        if (portraitSeen == 0 || Time.realtimeSinceStartup - portraitSeen < 2) return;
        portraitSeen = 0;
        foreach (var portrait in portraits) portrait.Dispose();
    }

    static string PartName(Part part) => part switch
    {
        Part.Skin => Tr("Skin", "Ten"),
        Part.Hair => Tr("Hair color", "Saç rengi"),
        Part.Style => Tr("Hair style", "Saç modeli"),
        Part.Shirt => Tr("Shirt", "Tişört"),
        Part.Sleeve => Tr("Sleeves, hat", "Kol ve şapka"),
        Part.Trousers => Tr("Trousers", "Pantolon"),
        Part.Shoes => Tr("Shoes", "Ayakkabı"),
        Part.Hat => Tr("Hat", "Şapka"),
        Part.Face => Tr("Face", "Yüz"),
        _ => Tr("Bag", "Çanta")
    };

    static string PartValue(Part part, int value, bool male) => (part, value) switch
    {
        (Part.Style, 0) => male ? Tr("Swept", "Taranmış") : Tr("Long", "Uzun"),
        (Part.Style, 1) => male ? Tr("Shaved", "Kazınmış") : Tr("Bob", "Küt"),
        (Part.Style, _) => male ? "Mohawk" : Tr("Ponytail", "At kuyruğu"),
        (Part.Hat, 1) => Tr("Beanie", "Bere"),
        (Part.Hat, 2) => Tr("Cap", "Kasket"),
        (Part.Hat, 3) => Tr("Paper bag", "Kese kağıdı"),
        (Part.Face, 1) => Tr("Glasses", "Gözlük"),
        (Part.Face, 2) => Tr("Sunglasses", "Güneş gözlüğü"),
        (Part.Face, 3) => Tr("Mask", "Maske"),
        (Part.Bag, 1) => Tr("Backpack", "Sırt çantası"),
        (Part.Bag, 2) => Tr("Camping pack", "Kamp çantası"),
        (Part.Sleeve, 0) => Tr("Automatic", "Otomatik"),
        _ => Tr("None", "Yok")
    };

    // Two living characters to choose from on the left, everything they wear on the right.
    void DrawCharacters(Box page)
    {
        bool male = UI.Male.Value;
        var chosenOne = portraits[male ? 1 : 0];
        var left = page.Left(page.W * .56f);
        var stage = new Stack(left, 11, page.H * .1f);
        UI.Title(stage.Next(), Tr("CHOOSE YOUR CHARACTER", "KARAKTERİNİ SEÇ"));
        var right = new Stack(page.Rest(left.W, page.H * .035f), 11, page.H * .1f);
        UI.Title(right.Next(), Tr("MAKE IT YOURS", "ÖZELLEŞTİR"));
        var turning = stage.Foot(.9f);
        var cards = stage.Middle;
        for (int i = 0; i < 2; i++)
        {
            bool him = i == 1, chosen = male == him;
            var card = cards.Column(i, 2, page.H * .03f);
            if (UI.Area(card, chosen, out bool over)) UI.Male.Value = him;
            var (picture, name) = Pages.Portrait(card);
            DrawPortrait(picture, him, over || chosen);
            UI.Text(name, him ? Tr("Male", "Erkek") : Tr("Female", "Kadın"),
                chosen || over ? UI.gold : Color.white, .86f, 0, true);
        }
        // Hold an arrow to turn the chosen one around.
        float arrow = turning.H * 1.5f;
        var back = new Box(turning.MidX - turning.H * 4, turning.Y, arrow, turning.H);
        var on = new Box(turning.MidX + turning.H * 4 - arrow, turning.Y, arrow, turning.H);
        bool spinBack = UI.Hold(back, UI.Button(back, "<")), spinOn = UI.Hold(on, UI.Button(on, ">"));
        UI.Text(new Box(back.Right, turning.Y, on.X - back.Right, turning.H).Inset(turning.H * .14f), Tr("Hold to turn", "Basılı tut, dön"), new Color(1, 1, 1, .75f), .72f);
        float spin = Math.Min(.1f, Time.unscaledDeltaTime) * 170;
        if (spinBack) chosenOne.Spin += spin;
        if (spinOn) chosenOne.Spin -= spin;

        var rows = new Stack(right.Middle, 12.4f, page.H * .08f);
        if (UI.Button(rows.Foot(1.25f), Tr("DONE", "TAMAM"), main: true)) { LeaveCharacters(); return; }
        var extra = rows.Foot(1.05f);
        if (UI.Button(extra.Column(0, 2, extra.H * .2f), Tr("SURPRISE ME", "RASTGELE"))) UI.Look = Look.Random(surprise);
        if (UI.Button(extra.Column(1, 2, extra.H * .2f), Tr("RESET", "SIFIRLA"))) UI.Look = default;
        for (int i = 0; i < Look.Parts; i++)
        {
            var part = (Part)i;
            var look = UI.Look;
            // Hair and face that nobody can see are not offered.
            bool open = part switch { Part.Style => !Wardrobe.Covers(look[Part.Hat], male), Part.Face => look[Part.Hat] != 3, _ => true };
            var row = rows.Next();
            bool named = !Look.Colored(part) || part == Part.Sleeve && look[part] == 0;
            const float share = .46f;
            int step = UI.Stepper(row, PartName(part), named ? PartValue(part, look[part], male) : "", open, share);
            if (!named)
            {
                float side = row.H * 1.25f, from = row.X + row.W * share + side;
                uint c = look.Shade(part, 0);
                if (UI.Swatch(new Box(from, row.Y + row.H * .12f, row.Right - side - from, row.H * .76f),
                    new Color((c >> 16 & 255) / 255f, (c >> 8 & 255) / 255f, (c & 255) / 255f), false)) step = 1;
            }
            if (step == 0) continue;
            UI.Look = look.Step(part, step);
            chosenOne.Show(part);
        }
    }

    void LeaveCharacters()
    {
        if (cameFrom is { } before) { tab = before; cameFrom = null; }
        else CloseSettings();
    }

    // The player's own character on the right side of the menu and the lobby.
    void DrawCharacterCard()
    {
        var card = Pages.Card(Screen.width, Screen.height);
        if (UI.Area(card, false, out bool over)) OpenSettings(SettingsTab.Character);
        float line = card.H * .1f;
        UI.Text(new Box(card.X + 6, card.Y + line * .15f, card.W - 12, line), Tr("Your character", "Karakterin"), Color.white, .8f);
        DrawPortrait(new Box(card.X + 4, card.Y + line * 1.1f, card.W - 8, card.H - line * 2.3f), UI.Male.Value, over);
        UI.Text(new Box(card.X + 6, card.Bottom - line * 1.15f, card.W - 12, line), Tr("CHANGE", "DEĞİŞTİR"), over ? UI.gold : new Color(1, .9f, .82f), .95f, 0, true);
    }

    // The game's own pause menu keeps its place, this one stands in the corner beside it.
    void DrawPauseButtons()
    {
        float h = Screen.height, w = h * .36f;
        if (!UI.Button(new Box(Screen.width - w - h * .04f, h * .04f, w, h * .075f), Tr("SETTINGS", "AYARLAR"), main: true)) return;
        game.LeavePause();
        SetGameSettings(true);
        OpenSettings(SettingsTab.Display);
    }
}
