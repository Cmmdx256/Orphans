using System;
using Orphans;

static class InterfaceTests
{
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
    }

    static void LongText()
    {
        string address = "trusted.example." + new string('a', 200) + ".attacker.test:38641";
        string shown = InterfaceText.Elide(address, 72);
        Check(shown.Length == 72 && shown.StartsWith(address[..34] + "...", StringComparison.Ordinal) &&
            shown.EndsWith(".attacker.test:38641", StringComparison.Ordinal), "long address hides its end");
        string exact = new string('x', 72);
        Check(InterfaceText.Elide(exact, 72) == exact && InterfaceText.Elide("short", 72) == "short", "short text changed");
        Console.WriteLine("PASS long text keeps its start and end");
    }

    static void ClickAreas()
    {
        Check(InterfaceText.Reach(40, 0) > 20 && InterfaceText.Reach(9, 0) == 11, "a lone line keeps its generous click area");
        foreach (float height in new[] { 7f, 9f, 14f, 30f })
            foreach (float pitch in new[] { 9f, 14.6f, 22f })
                Check(InterfaceText.Reach(height, pitch) <= pitch / 2, "one click reaches two rows " + pitch + " apart");
        Console.WriteLine("PASS neighbouring rows never share a click");
    }

    // The window shapes the game can have, from a small 4:3 window to an ultrawide screen.
    static readonly (int W, int H)[] windows = { (640, 480), (960, 540), (1024, 768), (1280, 720), (1280, 1024), (1920, 1080), (2560, 1080), (3840, 2160) };

    // A settings file that is open elsewhere must not break the menu.
    static void LateSaving()
    {
        int saved = 0;
        bool busy = false;
        var later = new SaveLater(() => { if (busy) throw new System.IO.IOException("in use"); saved++; });
        later.Tick(0);
        later.Changed(1);
        later.Tick(1.5f);
        later.Changed(1.8f);
        later.Tick(2.5f);
        if (saved != 0) throw new Exception("saved during changes");
        later.Tick(3);
        later.Tick(9);
        if (saved != 1) throw new Exception("saved " + saved);
        busy = true;
        later.Changed(10);
        later.Tick(12);
        busy = false;
        later.Tick(12.5f);
        if (saved != 1) throw new Exception("busy file tried again at once");
        later.Tick(20);
        if (saved != 2) throw new Exception("busy file forgotten");
        later.Changed(21);
        later.Tick(21, true);
        if (saved != 3) throw new Exception("closing lost a setting");
        Console.WriteLine("PASS settings are saved together and a busy file is tried again");
    }

    static void MenuBoxes()
    {
        static bool Inside(Box a, Box b) => a.X >= b.X - .01f && a.Y >= b.Y - .01f && a.Right <= b.Right + .01f && a.Bottom <= b.Bottom + .01f;
        static bool Apart(Box a, Box b) => a.Right <= b.X + .01f || b.Right <= a.X + .01f || a.Bottom <= b.Y + .01f || b.Bottom <= a.Y + .01f;
        foreach (var (w, h) in windows)
        {
            var screen = new Box(0, 0, w, h);
            var side = Pages.Side(w, h, w * .21f);
            var card = Pages.Card(w, h);
            var chat = Pages.Chat(w, h, w * .21f);
            var wide = Pages.Wide(w, h);
            Check(Inside(side, screen) && Inside(card, screen) && Inside(chat, screen) && Inside(wide, screen), $"a page leaves the {w}x{h} window");
            Check(Apart(side, card) && Apart(side, chat) && Apart(card, chat), $"menu parts overlap at {w}x{h}");
            Check(chat.W > h * .2f && side.W > h * .5f, $"a page is too narrow at {w}x{h}");

            foreach (float units in new[] { 5f, 9.5f, 14f })
            {
                var stack = new Stack(side, units, h * .07f);
                var foot = stack.Foot(1);
                var before = default(Box);
                for (float used = 1; used + 1 <= units; used++)
                {
                    var row = stack.Next();
                    Check(Inside(row, side) && Apart(row, foot) && (before == default || Apart(row, before)), $"rows overlap at {w}x{h}, {units}");
                    before = row;
                }
            }
        }
        var line = new Box(10, 20, 100, 30);
        var (left, right) = (line.Column(0, 2, 10), line.Column(1, 2, 10));
        Check(left == new Box(10, 20, 45, 30) && right == new Box(65, 20, 45, 30), "columns");
        Check(left.Contains(54.9f, 49.9f) && !left.Contains(55, 30) && !left.Contains(20, 50) && !right.Contains(64.9f, 30), "one click reaches two buttons");
        Check(line.Left(30) == new Box(10, 20, 30, 30) && line.Rest(30, 5) == new Box(45, 20, 65, 30) && line.Inset(5) == new Box(15, 25, 90, 20), "splitting a row");
        Console.WriteLine("PASS menu pages and buttons fit every window without touching");
    }

    static void Paste()
    {
        Check(InterfaceText.SingleLine("open sesame\r\n") == "open sesame" &&
            InterfaceText.SingleLine("\ta\0b\u007f ") == "ab ", "pasted password keeps control characters");
        Check(InterfaceText.SingleLine("Şifre@#$[]") == "Şifre@#$[]", "pasted password lost a printable character");
        Console.WriteLine("PASS pasted password drops line breaks and tabs");
    }

    static void Removal()
    {
        var removal = new RemoveConfirm();
        Check(!removal.Armed(2, "Ada", 7, 1), "armed before any press");
        Check(!removal.Press(2, "Ada", 7, 10) && removal.Armed(2, "Ada", 7, 12.9f) &&
            !removal.Armed(1, "Bora", 7, 12.9f), "first press only arms one seat");
        Check(removal.Press(2, "Ada", 7, 12.9f) && !removal.Armed(2, "Ada", 7, 12.9f), "second press confirms once");
        Check(!removal.Press(2, "Ada", 7, 20) && !removal.Armed(2, "Ada", 7, 23) &&
            !removal.Press(2, "Ada", 7, 23), "expired request confirmed");
        Check(!removal.Press(1, "Bora", 7, 23.5f) && !removal.Press(2, "Ada", 7, 24), "another seat confirmed");
        Check(!removal.Press(2, "Cem", 7, 24.5f), "another person in the seat confirmed");
        removal.Press(2, "Ada", 7, 30);
        Check(!removal.Armed(1, "Bora", 15, 31) && !removal.Armed(2, "Ada", 7, 31) &&
            !removal.Press(2, "Ada", 7, 31), "list change kept the request");
        removal.Clear();
        Check(!removal.Armed(2, "Ada", 7, 31), "cleared request still armed");
        Console.WriteLine("PASS removal needs a second press on the same player in time");
    }

    static void Errors()
    {
        Check(InterfaceText.RoomError("Removed from the room") == ("Removed from the room", "Kurucu seni odadan çıkardı"),
            "removal is not explained");
        Check(InterfaceText.RoomError("Room full") == ("Room full", "Oda dolu") &&
            InterfaceText.RoomError("Relay unavailable (SocketException)").Turkish == "Aktarıcıya ulaşılamadı" &&
            InterfaceText.RoomError("anything else").English == "Check room and invite", "room error text");
        foreach (string known in new[]
        {
            "Steam user/pipe unavailable", "Steam client unavailable", "Steam user not logged in",
            "Steam lobby/utils interfaces unavailable", "Steam lobby call failed", "Steam lobby list failed",
            "Steam lobby list was rejected", "Steam lobby creation failed", "Steam lobby was not created",
            "Steam lobby join failed", "Steam lobby join was rejected", "Steam host left",
            "Incompatible or unavailable lobby", "No open lobby for this host"
        })
        {
            var (english, turkish) = InterfaceText.SteamError(known);
            Check(english != "Steam error" && turkish != "Steam hatası" && turkish != known, "untranslated: " + known);
        }
        foreach (string unknown in new[] { "Steam call result 2", "EntryPointNotFoundException" })
            Check(InterfaceText.SteamError(unknown) == ("Steam error", "Steam hatası"), "internal text shown: " + unknown);
        Console.WriteLine("PASS room and Steam errors are translated");
    }

    public static void Run()
    {
        LongText();
        ClickAreas();
        MenuBoxes();
        LateSaving();
        Paste();
        Removal();
        Errors();
        Check(Social.Named("\u263a\u2728") == "Steam" && Social.Named(null) == "Steam" && Social.Named(" Ada ") == "Ada",
            "symbol-only Steam name is empty");
        Console.WriteLine("PASS symbol-only Steam name has a placeholder");
    }
}
