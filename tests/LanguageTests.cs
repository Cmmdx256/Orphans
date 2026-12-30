using System;
using System.Collections.Generic;
using System.Linq;
using Orphans;

static class LanguageTests
{
    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
    }

    public static void Run()
    {
        Words();
        Keys();
        Pictures();
        if (!OperatingSystem.IsWindows()) return;
        Letters();
        Drawing();
        Originals();
    }

    static void Words()
    {
        var words = GameLanguage.Words;
        Check(words.All(w => w.Key.Length > 0 && !string.IsNullOrWhiteSpace(w.Value)), "empty game word");
        Check(words.Values.Distinct(StringComparer.Ordinal).Count() == words.Count, "two English words share one Turkish word");
        // A Turkish word that is also another English word would be translated twice.
        Check(words.All(w => w.Key == w.Value || !words.ContainsKey(w.Value)), "a Turkish word is also an English one");
        foreach (var english in words.Keys.Concat(new[] { "Day 1", "Day 5", "DAY 12", "Day 5 (the last day)" }))
        {
            Check(GameLanguage.TryTurkish(english, out var turkish), "no Turkish for " + english);
            Check(GameLanguage.TryEnglish(turkish, out var back) && back == english, "no way back for " + english);
        }
        Check(GameLanguage.GrandpaGone(60, true) == "Dede yaklaşık 1 dakikalığına gitti." && GameLanguage.GrandpaGone(90, true) == "Dede yaklaşık 1 dakika 30 saniyeliğine gitti." &&
            GameLanguage.GrandpaGone(15, true) == "Dede yaklaşık 15 saniyeliğine gitti." && GameLanguage.GrandpaGone(150, false) == "Grandpa is now gone for about 2 minutes and 30 seconds.",
            "how long Grandpa is gone");
        Check(GameLanguage.TryTurkish("Day 4", out var day) && day == "4. Gün", "the day number is lost");
        Check(GameLanguage.TryTurkish("Day 2 (the last day)", out var last) && last == "2. Gün (son gün)", "the last day");
        foreach (var other in new[] { null, "", "600 x 400", "Day ", "Day x", "Day 4a", "day 4", "Option", "normal", "Granny" })
            Check(!GameLanguage.TryTurkish(other, out _), "translated: " + other);
        Console.WriteLine("PASS game words go to Turkish and back unchanged");
    }

    static void Keys()
    {
        Check(GameLanguage.KeyName("Alpha1", true) == "1" && GameLanguage.KeyName("Alpha4", false) == "4", "number keys");
        Check(GameLanguage.KeyName("Space", true) == "Boşluk" && GameLanguage.KeyName("Space", false) == "Space", "space bar");
        // The menu letters turn a small i into a dotted capital, which no key has.
        foreach (var key in new[] { "Minus", "Insert", "LeftShift", "RightControl", "Mouse0", "PageDown", "Period" })
            Check(!GameLanguage.KeyName(key, true).Contains('İ') && !GameLanguage.KeyName(key, true).Replace("Geri silme", "").Contains('i'), "dotted I on the key " + key);
        Console.WriteLine("PASS key names follow the language");
    }

    static void Pictures()
    {
        var pictures = GameLanguage.Pictures;
        foreach (var (name, picture) in pictures.Append(new("caption", GameLanguage.CleverCaption)).Append(new("Grandpa caption", GameLanguage.GrandpaCaption)).Append(new("clever Grandpa caption", GameLanguage.GrandpaWitsCaption)))
        {
            Check(picture.W > 0 && picture.H > 0 && picture.Lines.Length > 0, "empty picture " + name);
            foreach (var line in picture.Lines)
            {
                Check(!string.IsNullOrWhiteSpace(line.Text) && line.Cap > 0 && line.Baseline > 0 && line.Baseline < picture.H, "bad line in " + name);
                Check(line.Text.Count(c => c == '~') % 2 == 0, "italics left open in " + name);
                if (line.Face is Face.Scratch or Face.Paint or Face.Sticks)
                    Check(line.Text.All(Strokes.Has), "no stroke letter for " + name + ": " + line.Text);
            }
            var (x, y, w, h) = picture.Keep;
            Check(x >= 0 && y >= 0 && x + w <= picture.W && y + h <= picture.H, "kept part outside " + name);
        }
        Check(GameLanguage.Scenery.All(pictures.ContainsKey), "a wall picture is missing");
        foreach (var name in new[] { "PlayButton", "QuitText", "Day1", "Day5TheLastDay", "GameOverText", "NeedHammerText", "DiffTextNormal", "TipText", "ResumeButtonText", "LoadingText" })
            Check(pictures.ContainsKey(name), "no picture for " + name);
        Console.WriteLine("PASS every game picture has its Turkish words and place");
    }

    // A font without a Turkish letter would draw a box or the plain letter.
    static void Letters()
    {
        foreach (var face in Enum.GetValues<Face>())
        {
            bool drawn = face is Face.Scratch or Face.Paint or Face.Sticks;
            Mask Of(char c) => drawn ? Strokes.Words(c.ToString(), face, 80) : Fonts.Words(c.ToString(), face, 80, false);
            var pairs = drawn ? new[] { ('Ğ', 'G'), ('Ü', 'U'), ('Ş', 'S'), ('Ö', 'O') }
                : new[] { ('ğ', 'g'), ('ü', 'u'), ('ş', 's'), ('ö', 'o'), ('ç', 'c'), ('İ', 'I'), ('i', 'ı'), ('Ğ', 'G'), ('Ş', 'S'), ('Ç', 'C') };
            foreach (var (turkish, plain) in pairs)
            {
                Mask a = Of(turkish), b = Of(plain);
                Check(a.W > 0 && b.W > 0, "nothing drawn for " + turkish + " in " + face);
                Check(a.W != b.W || a.H != b.H || !a.A.SequenceEqual(b.A), turkish + " looks like " + plain + " in " + face);
            }
        }
        Check(Fonts.Capitals("iı ğş") == "İI ĞŞ", "Turkish capitals");
        Console.WriteLine("PASS every face draws the Turkish letters");
    }

    // The size the mod draws a picture at (see Localizer.Draw).
    static (int w, int h) Size(Picture picture)
    {
        float longest = Math.Max(picture.W, picture.H), scale = longest > 1280 ? 1280 / longest : longest < 200 ? 2 : 1;
        return ((int)MathF.Round(picture.W * scale), (int)MathF.Round(picture.H * scale));
    }

    static void Drawing()
    {
        foreach (var (name, picture) in GameLanguage.Pictures.Append(new("caption", GameLanguage.CleverCaption)).Append(new("Grandpa caption", GameLanguage.GrandpaCaption)).Append(new("clever Grandpa caption", GameLanguage.GrandpaWitsCaption)))
        {
            var (w, h) = Size(picture);
            var placed = Lettering.Place(picture, w, h);
            foreach (var (line, mask) in placed)
                Check(mask.W > 0 && mask.X >= 0 && mask.Y >= 0 && mask.X + mask.W <= w + 1 && mask.Y + mask.H <= h + 1,
                    "cut off in " + name + ": " + line.Text + " " + mask.X + "," + mask.Y + " " + mask.W + "x" + mask.H + " of " + w + "x" + h);
            var ink = new byte[w * h];
            int shared = 0, total = 0;
            foreach (var (_, mask) in placed)
                for (int y = 0; y < mask.H; y++) for (int x = 0; x < mask.W; x++)
                {
                    if (mask.A[y * mask.W + x] < 160 || mask.Y + y >= h || mask.X + x >= w) continue;
                    int i = (mask.Y + y) * w + mask.X + x;
                    total++;
                    if (ink[i]++ > 0) shared++;
                }
            Check(total > 0 && shared * 100 <= total, "lines run into each other in " + name + ": " + shared + " of " + total);
        }
        var first = Lettering.Draw(GameLanguage.Pictures["Day1"], 1200, 480);
        Check(first.Rgba.Where((_, i) => i % 4 == 3).Count(a => a > 128) > 2000, "the day screen is empty");
        Check(first.Rgba.SequenceEqual(Lettering.Draw(GameLanguage.Pictures["Day1"], 1200, 480).Rgba), "a picture changes between draws");
        Console.WriteLine("PASS all pictures fit their place");
    }

    // Parts of the game's own pictures that stay: icons, and the paper under the writing.
    static void Originals()
    {
        var shoot = GameLanguage.Pictures["ShootText"];
        var original = new byte[shoot.W * shoot.H * 4];
        for (int i = 0; i < original.Length; i += 4) { original[i] = 10; original[i + 1] = 200; original[i + 2] = 30; original[i + 3] = 255; }
        var plate = Lettering.Draw(shoot, shoot.W, shoot.H, original);
        Check(plate.Rgba[(240 * shoot.W + 100) * 4 + 1] == 200, "the mouse picture was not kept");
        Check(plate.Alpha(shoot.W - 1, 1) == 0, "the English word came back with the icon");

        var sign = GameLanguage.Pictures["IllBeBackSoonSign"];
        var paper = new byte[256 * 256 * 4];
        for (int i = 0; i < paper.Length; i += 4) { paper[i] = 200; paper[i + 1] = 198; paper[i + 2] = 190; paper[i + 3] = 255; }
        // Red writing in a corner the Turkish words do not reach.
        for (int y = 4; y < 14; y++) for (int x = 4; x < 60; x++) { int i = (y * 256 + x) * 4; paper[i] = 125; paper[i + 1] = 70; paper[i + 2] = 65; }
        var wiped = Lettering.Draw(sign, 256, 256, paper).Rgba;
        for (int y = 4; y < 14; y++) for (int x = 4; x < 60; x++)
            Check(Math.Abs(wiped[(y * 256 + x) * 4] - 200) < 8 && Math.Abs(wiped[(y * 256 + x) * 4 + 1] - 198) < 8, "the English ink is still on the sign");

        var note = GameLanguage.Pictures["TextMessage"];
        var wood = new byte[1024 * 1024 * 4];
        for (int y = 0; y < 1024; y++) for (int x = 0; x < 1024; x++)
        {
            int i = (y * 1024 + x) * 4;
            wood[i] = y < 500 ? (byte)60 : (byte)210; wood[i + 1] = 150; wood[i + 2] = 80; wood[i + 3] = 255;
        }
        var page = Lettering.Draw(note, 1024, 1024, wood).Rgba;
        Check(page[(10 * 1024 + 1010) * 4] == 210 && page[(495 * 1024 + 700) * 4] == 210, "the English page was not covered");
        Console.WriteLine("PASS icons and paper come from the game's own pictures");
    }
}
