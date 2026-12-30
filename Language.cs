using System;
using System.Collections.Generic;
using System.Linq;
namespace Orphans;

// Turkish for the original game. Very little of it is real text (dropdowns and switch captions):
// almost every word is a picture, so each picture has its Turkish lines and the place, in the
// picture's own pixels, where the English words sit.
internal static class GameLanguage
{
    // Text components and dropdown options. The Turkish values stay unique so that they map back.
    internal static readonly Dictionary<string, string> Words = new(StringComparer.Ordinal)
    {
        ["EXTREME"] = "AŞIRI ZOR", ["HARD"] = "ZOR", ["NORMAL"] = "NORMAL", ["EASY"] = "KOLAY", ["PRACTICE"] = "ALIŞTIRMA",
        ["A lantern"] = "Fener", ["A flashlight"] = "El feneri",
        ["Default"] = "Varsayılan", ["Halloween"] = "Cadılar Bayramı", ["Christmas"] = "Noel", ["Nightmare"] = "Kabus",
        ["LOW"] = "DÜŞÜK", ["MEDIUM"] = "ORTA", ["HIGH"] = "YÜKSEK",
        ["Toggle"] = "Aç/Kapat", ["Option A"] = "Seçenek A", ["Option B"] = "Seçenek B", ["Option C"] = "Seçenek C"
    };

    // Texts that carry a number. {0} stands for digits.
    static readonly (string english, string turkish)[] Numbered =
    {
        ("Day {0}", "{0}. Gün"), ("DAY {0}", "{0}. GÜN"), ("Day {0} (the last day)", "{0}. Gün (son gün)")
    };

    static readonly Dictionary<string, string> Back = Words.ToDictionary(pair => pair.Value, pair => pair.Key, StringComparer.Ordinal);

    internal static bool TryTurkish(string english, out string turkish) => Try(english, Words, false, out turkish);
    internal static bool TryEnglish(string turkish, out string english) => Try(turkish, Back, true, out english);

    static bool Try(string text, Dictionary<string, string> exact, bool back, out string other)
    {
        other = null;
        if (string.IsNullOrEmpty(text)) return false;
        if (exact.TryGetValue(text, out other)) return true;
        foreach (var (english, turkish) in Numbered)
        {
            string from = back ? turkish : english, to = back ? english : turkish;
            int at = from.IndexOf("{0}", StringComparison.Ordinal);
            string head = from[..at], tail = from[(at + 3)..];
            if (text.Length <= head.Length + tail.Length || !text.StartsWith(head, StringComparison.Ordinal) || !text.EndsWith(tail, StringComparison.Ordinal)) continue;
            string number = text[head.Length..(text.Length - tail.Length)];
            if (!number.All(c => c >= '0' && c <= '9')) continue;
            other = to.Replace("{0}", number);
            return true;
        }
        return false;
    }

    // The words for Grandpa that the game has as pictures for Granny.
    internal static string GrandpaGone(int seconds, bool turkish)
    {
        int minutes = seconds / 60, rest = seconds % 60;
        if (turkish)
            return "Dede yaklaşık " + (minutes == 0 ? $"{rest} saniyeliğine" : rest == 0 ? $"{minutes} dakikalığına" : $"{minutes} dakika {rest} saniyeliğine") + " gitti.";
        string m = minutes == 1 ? "1 minute" : $"{minutes} minutes", s = $"{rest} seconds";
        return "Grandpa is now gone for about " + (minutes == 0 ? s : rest == 0 ? m : m + " and " + s) + ".";
    }

    // Unity key names as they are written on a Turkish keyboard's menus.
    internal static string KeyName(string key, bool turkish)
    {
        if (key.StartsWith("Alpha", StringComparison.Ordinal)) return key[5..];
        if (!turkish) return key;
        return key switch
        {
            "Space" => "Boşluk", "LeftShift" => "Sol SHIFT", "RightShift" => "Sağ SHIFT", "LeftControl" => "Sol CTRL", "RightControl" => "Sağ CTRL",
            "LeftAlt" => "Sol ALT", "RightAlt" => "Sağ ALT", "Return" => "ENTER", "Backspace" => "Geri silme", "Escape" => "ESC",
            "UpArrow" => "Yukarı ok", "DownArrow" => "Aşağı ok", "LeftArrow" => "Sol ok", "RightArrow" => "Sağ ok",
            "Mouse0" => "Sol tık", "Mouse1" => "Sağ tık", "Mouse2" => "Orta tık", "Mouse3" => "Fare 4", "Mouse4" => "Fare 5",
            // Invariant capitals keep the dotless I that is printed on the keys.
            _ => key.ToUpperInvariant()
        };
    }

    // Pictures that hang on 3D objects, matched by the texture of their material.
    internal static readonly string[] Scenery = { "HelpText", "LeaveHouseText", "FiveDaysText", "IllBeBackSoonSign", "TextMessage", "TheEndText", "MerryChristmasText" };

    // The Turkish caption of the Clever Granny switch, shaped like Models/Granny.label.
    internal static readonly Picture CleverCaption = new() { W = 768, H = 128, Lines = new[] { new Line("~Zeki Granny~", Face.Times, 72, 98) { Centre = 388 } } };
    // The same for the Grandpa switch, shaped like Models/Grandpa.label.
    internal static readonly Picture GrandpaCaption = new() { W = 768, H = 128, Lines = new[] { new Line("~Dede~", Face.Times, 72, 98) { Centre = 388 } } };

    // And for the Clever Grandpa switch, shaped like Models/GrandpaWits.label.
    internal static readonly Picture GrandpaWitsCaption = new() { W = 768, H = 128, Lines = new[] { new Line("~Zeki Dede~", Face.Times, 72, 98) { Centre = 388 } } };

    // By sprite name (the same as the texture name).
    internal static readonly Dictionary<string, Picture> Pictures = Build();

    static Dictionary<string, Picture> Build()
    {
        var all = new Dictionary<string, Picture>(StringComparer.Ordinal);
        void Add(string name, Picture picture) => all.Add(name, picture);
        Picture Of(int w, int h, params Line[] lines) => new() { W = w, H = h, Lines = lines };

        // Item names and hints, in the game's handwriting.
        foreach (var (name, w, h, cap, baseline, text) in new (string, int, int, int, int, string)[]
        {
            ("ALanternText", 2048, 185, 121, 143, "Bir fener"), ("AmmoText", 1000, 200, 135, 162, "Mermi"), ("BatteryText", 1000, 200, 126, 139, "Pil"),
            ("BirdSeedText", 1000, 200, 112, 130, "Kuş yemi"), ("BookText", 512, 102, 80, 90, "Kitap"), ("CarBatteryText", 512, 102, 66, 72, "Akü"),
            ("CarKeyText", 1000, 200, 132, 145, "Araba anahtarı"), ("ChainCutter", 2048, 185, 121, 143, "Zincir makası"), ("CrossbowText", 1000, 200, 131, 158, "Arbalet"),
            ("CuttingPliersText", 1000, 200, 123, 144, "Yan keski"), ("DeadRatText", 2048, 185, 121, 143, "Ölü bir fare"), ("EnginePartText", 512, 102, 61, 71, "Motor parçası"),
            ("FlashlightText 1", 1000, 200, 99, 145, "El feneri"), ("FreezeTrapText", 1000, 200, 134, 140, "Dondurma tuzağı"), ("GasolineCanText", 512, 102, 86, 91, "Benzin bidonu"),
            ("HammerText", 1000, 200, 140, 160, "Çekiç"), ("MasterKeyText", 1000, 200, 123, 141, "Ana anahtar"), ("MeatText", 512, 102, 61, 75, "Et"),
            ("MelonText", 1000, 200, 142, 165, "Karpuz"), ("PadlockCodeText", 1000, 200, 141, 169, "Kilit şifresi"), ("PadlockKeyText", 1000, 200, 123, 141, "Asma kilit anahtarı"),
            ("PartOfaShotgun", 1000, 200, 95, 136, "Tüfeğin bir parçası"), ("PepperSprayText", 1000, 200, 128, 139, "Biber gazı"), ("PieceOfPaintingText", 1000, 200, 78, 124, "Bir tablo parçası."),
            ("PlankText", 1000, 200, 159, 176, "Tahta"), ("PlayhouseKeyText", 1000, 200, 120, 141, "Oyun evi anahtarı"), ("RemoteControlText", 1000, 200, 134, 152, "Uzaktan kumanda"),
            ("SafeKeyText", 1000, 200, 123, 141, "Kasa anahtarı"), ("ScrewdriverText", 1000, 200, 140, 163, "Tornavida"), ("ShotgunText", 1000, 200, 125, 141, "Tüfek"),
            ("SparkPlugText", 512, 102, 67, 73, "Buji"), ("SpecialKeyText", 512, 102, 54, 69, "Özel anahtar"), ("SpiderKey", 2048, 185, 110, 132, "Örümcek anahtarı"),
            ("TeddyText", 1000, 200, 111, 139, "Oyuncak ayı"), ("TranquilizerDartText", 1000, 200, 99, 144, "Uyuşturucu ok"), ("WeaponKeyText", 1000, 200, 136, 144, "Silah anahtarı"),
            ("WinchHandleText", 1000, 200, 112, 150, "Vinç kolu"), ("WrenchText", 512, 102, 66, 81, "İngiliz anahtarı"), ("aRustyPadlockKey", 2048, 185, 110, 132, "Paslı bir kilit anahtarı"),
            ("aWheelCrank", 2048, 185, 132, 155, "Çark kolu"), ("aWoodenStick", 2048, 185, 132, 155, "Tahta bir sopa"), ("cogwheelText", 1000, 200, 112, 138, "Dişli çark"),
            ("NeedAshotgun", 1000, 200, 110, 144, "Bir tüfek lazım"), ("NeedBatteryText", 1000, 200, 88, 141, "Bir pil lazım"), ("NeedCarBattery", 512, 102, 48, 70, "Bir akü lazım"),
            ("NeedCarKeyText2", 1000, 200, 103, 138, "Araba anahtarı lazım"), ("NeedChainCutter", 1500, 200, 76, 132, "Zincir makası lazım"), ("IneedAcrossbowText", 1000, 200, 76, 131, "Bir arbalet lazım"),
            ("NeedCuttingpliersText", 1000, 200, 79, 131, "Yan keski lazım"), ("NeedEnginePart", 512, 102, 48, 71, "Motor parçası lazım"), ("NeedFindSwitch", 1000, 200, 78, 128, "Bir şalter bulmalıyım."),
            ("NeedGasoline", 512, 102, 52, 74, "Benzin lazım"), ("NeedHammerText", 1000, 200, 75, 134, "Bir çekiç lazım"), ("NeedKindOfLever", 1500, 200, 80, 136, "Kaldıraç gibi bir şey lazım"),
            ("NeedMasterKeyText", 1000, 200, 89, 136, "Ana anahtar lazım"), ("NeedPadlockCodeText", 1000, 200, 77, 133, "Kilidin şifresi lazım"), ("NeedPadlockKeyText", 1000, 200, 77, 125, "Asma kilit anahtarı lazım"),
            ("NeedPlayhouseKeyText", 1000, 200, 77, 129, "Oyun evi anahtarı lazım"), ("NeedRemoteControlText", 1000, 200, 76, 132, "Uzaktan kumanda lazım"), ("NeedRustyPadlockKey", 1500, 200, 81, 136, "Paslı bir kilit anahtarı lazım"),
            ("NeedSafeKeyText", 1000, 200, 78, 124, "Kasa anahtarı lazım"), ("NeedScrewdriver", 1000, 200, 76, 131, "Bir tornavida lazım"), ("NeedSparkPlug", 512, 102, 48, 72, "Bir buji lazım"),
            ("NeedSpecialKeyText", 512, 102, 45, 69, "Özel bir anahtar lazım"), ("NeedSpiderKey", 1500, 200, 81, 136, "Örümcek anahtarı lazım"), ("NeedToGetCloser", 1000, 200, 57, 118, "Daha yakına gitmeliyim."),
            ("NeedWeaponKeyText", 1000, 200, 78, 133, "Silah anahtarı lazım"), ("NeedWheelCrank", 1500, 200, 96, 152, "Bir çark kolu lazım"), ("NeedWinchHandle", 1000, 200, 76, 135, "Vinç kolu lazım"),
            ("NeedWrenchText", 512, 102, 51, 73, "İngiliz anahtarı lazım"), ("CantOpenDoorYet", 1000, 200, 65, 125, "Bu kapıyı henüz açamıyorum"), ("DangerousCuttinToolText", 1000, 200, 55, 118, "Bu tehlikeli bir kesici alet."),
            ("DoorLockedText", 512, 102, 60, 83, "Bu kapı kilitli"), ("EmptyBowlText", 1000, 200, 77, 127, "Boş bir kase"), ("EmptyPlateText", 512, 102, 39, 64, "Boş bir tabak"),
            ("ExtraDayText2", 1000, 100, 32, 62, "Granny seni evde fazladan bir günle ödüllendirdi."), ("ItsEmptyText", 1000, 200, 50, 119, "İçi boş."), ("LostItemRespawnedInSpiderCellarText", 2000, 200, 68, 125, "Kaybolan bir eşya örümcek mahzeninde yeniden belirdi."),
            ("LostItemRespawnedNearWellText", 1500, 200, 68, 127, "Kaybolan bir eşya kuyunun yanında yeniden belirdi."), ("MaybePutSomethingHere", 512, 102, 27, 59, "Belki buraya bir şey koyabilirim."), ("MaybeUsePlanksText", 1000, 100, 56, 67, "Belki tahtalardan birini kullanabilirim."),
            ("NotStartCarYet", 512, 102, 37, 66, "Arabayı henüz çalıştıramıyorum."), ("ShotgunLoaded", 1000, 200, 86, 134, "Tüfek dolu"), ("ShouldopenGarageDoorFirst", 512, 102, 22, 58, "Önce garaj kapısını açsam iyi olur."),
            ("SomethingInsideMelonText2", 1000, 200, 56, 119, "Bu karpuzun içinde bir şey var."), ("SomethingMissingHereText", 1000, 200, 54, 118, "Burada bir şey eksik."), ("SaknasBitarAvTavlan", 1000, 200, 73, 126, "Eksik parçalar var."),
            ("iHaveToLeaveThisHouseText", 1000, 200, 65, 122, "Bu evden çıkmalıyım"), ("GrannyIsGoneText1", 1000, 100, 33, 62, "Granny yaklaşık 1 dakikalığına gitti."), ("GrannyIsGoneText2", 1000, 100, 33, 62, "Granny yaklaşık 2 dakikalığına gitti."),
            ("GrannyIsGoneText3", 1000, 100, 34, 62, "Granny yaklaşık 30 saniyeliğine gitti."), ("GrannyIsGoneText4", 1000, 100, 34, 60, "Granny yaklaşık 15 saniyeliğine gitti."), ("GrannyIsGoneText_Easy_Shot", 1000, 100, 29, 59, "Granny yaklaşık 2 dakika 30 saniyeliğine gitti."),
            ("GrannyIsGoneText_Normal_Shot", 1000, 100, 29, 59, "Granny yaklaşık 1 dakika 30 saniyeliğine gitti.")
        }) Add(name, Of(w, h, new Line(text, Face.Script, cap, baseline)));

        Add("PlacedExtraLockOnDoor2", Of(1000, 100, new Line("Fazla iyisin.", Face.Script, 29, 37),
            new Line("Granny ana kapıya fazladan bir kilit taktı.", Face.Script, 29, 83)));
        Add("TheEndText", Of(1000, 500, new Line("Son", Face.Script, 170, 314)));
        Add("ControlsText2", new Picture { W = 1200, H = 480, Lines = new[] { new Line("Kontroller", Face.Script, 230, 350) { Under = 364, Thick = 14 } } });

        // The five difficulty descriptions, in their white frames.
        foreach (var (name, title, rows, baselines) in new[]
        {
            ("DiffEasyText4", "Kolay", new[] { "*Granny biraz daha yavaş.", "*Gıcırdayan döşeme yok.", "*Bonus gün kazanabilirsin." }, new[] { 136, 194, 250 }),
            ("DiffTextNormal", "Normal", new[] { "*Bonus gün kazanabilirsin." }, new[] { 136 }),
            ("DiffHardText3", "Zor", new[] { "*Granny biraz daha hızlı.", "*Ana kapıda bir kilit daha." }, new[] { 136, 194 }),
            ("DiffExtremeText3", "Aşırı Zor", new[] { "*Granny senden hızlı.", "*Ana kapıda iki kilit daha." }, new[] { 136, 194 }),
            ("DiffPractiseText2", "Alıştırma", new[] { "*Granny evde değil.", "*Artık evi keşfedebilirsin.", "*Ama tehlikeler bitmiş değil." }, new[] { 130, 189, 252 })
        })
            Add(name, new Picture
            {
                W = 600, H = 300, Shapes = new[] { new Shape(Kind.Box, 0, 0, 600, 300, 7, 0xFFFFFF) },
                Lines = rows.Select((row, i) => new Line(row, Face.Script, 30, baselines[i]))
                    .Prepend(new Line("Zorluk: " + title, Face.Script, 38, 58) { Under = 73, Thick = 4 }).ToArray()
            });

        Add("AreYouSureMenu", new Picture
        {
            W = 1300, H = 500,
            Shapes = new[] { new Shape(Kind.Fill, 0, 0, 0, 0, 0, 0), new Shape(Kind.Box, 0, 0, 1300, 500, 11, 0xFFFFFF) },
            Lines = new[] { new Line("Oyunu bitirmek istediğine emin misin?", Face.Serif, 47, 125), new Line("Oyundaki ilerlemen kaybolacak.", Face.Serif, 47, 202) }
        });

        Add("ControlsText4", Of(1200, 600, new[]
        {
            "(W,A,S,D) = Hareket et", "(E) = Al / Kullan", "(Boşluk) = Bırak", "(F) = Ayı kapanını sök / Kullan",
            "(C) = Çömel", "(R) = Saklan", "(Sol fare tuşu) = Ateş et"
        }.Select((row, i) => new Line(row, Face.Serif, 43, 106 + 71 * i) { Left = 94 }).ToArray()));

        Add("TipText", new Picture
        {
            W = 1000, H = 600,
            Shapes = new[] { new Shape(Kind.Box, 149, 5, 722, 240, 9, 0xFFFFFF), new Shape(Kind.Box, 158, 14, 704, 222, 2, 0x9A9A9A) },
            Lines = new[] { new Line("~İpucu.~", Face.Palatino, 18, 44) { Left = 176, Under = 47, Thick = 2 } }
                .Concat(new[]
                {
                    "*Sessiz ol. O her şeyi duyar.", "*Unutma: yere eşya bırakırsan ses çıkar.", "*Ayı kapanından kurtulmak için (~F~) tuşunu basılı tut.",
                    "*Yatakların altına ya da dolaplara saklan.", "*Beş günün var.", "*En iyi deneyim için kulaklık kullan."
                }.Select((row, i) => new Line(row, Face.Palatino, 15, 83 + 24 * i) { Left = 181, Width = 665 }))
                .Concat(new[]
                {
                    ("- Çık oradan! Sadece beş günün var!", 328), ("İhtiyacın olan her şey evde... ve sessiz ol.", 369),
                    ("O her şeyi duyar ve Granny delirmiş...", 410), ("... Bol şans.", 492)
                }.Select(row => new Line(row.Item1, Face.Trebuchet, 25, row.Item2) { Left = 161, Width = 830 })).ToArray()
        });

        Add("PracticeSignText", new Picture
        {
            W = 1920, H = 1080, Shapes = new[] { new Shape(Kind.Fill, 0, 0, 0, 0, 0, 0) },
            Lines = new[] { new Line("Alıştırma Modu", Face.Palatino, 40, 312) { SmallCaps = true, Under = 321, Thick = 5, Centre = 940 } }
                .Concat(new[]
                {
                    "Aferin!", "Granny'nin evinden kaçmayı başardın.", "Kendini hazır hissediyorsan yeniden dene.", "Ama bu sefer Granny evde olacak."
                }.Select((row, i) => new Line(row, Face.Script, 32, 450 + 60 * i) { Centre = 940 })).ToArray()
        });

        // Headings of the options panel and the pause menu.
        Picture Heading(string text, int cap, int baseline, int under = 0) => new()
        {
            W = 1200, H = 480, Finish = Finish.Bevel,
            Lines = new[] { new Line(text, Face.Serif, cap, baseline) { Under = under, Thick = under > 0 ? 14 : 0 } }
        };
        Add("OptionsText", Heading("Seçenekler", 219, 318, 355));
        Add("DifficultyText", Heading("Zorluk", 184, 325));
        Add("ExtraLocksText", Heading("Ek kilitler", 158, 311));
        Add("LightSourcesText", Heading("Işık kaynağı", 117, 291));
        Add("LimpingOnOffText", Heading("Topallama Açık/Kapalı", 118, 290));
        Add("MusicText", Heading("Müzik", 260, 362));
        Add("VolumeText", Heading("Ses", 219, 336));
        Add("GraphicsText", Heading("Grafikler", 188, 292, 322));
        Add("QualityText", Heading("Kalite", 228, 338));
        Add("ImageEffectsText", Heading("Görüntü efektleri", 127, 288));
        Add("VSyncText", Heading("Dikey eşitleme", 127, 287));
        Add("ResolutionText", Heading("Çözünürlük", 156, 308));
        Add("ESCtoSkipText", Heading("Geçmek için (ESC)", 132, 293));
        Add("MouseSensitivityText", Heading("Fare hassasiyeti", 100, 274));
        Add("GameThemeText", new Picture
        {
            W = 800, H = 200, Color = 0xFFA500, Finish = Finish.Shadow,
            Lines = new[] { new Line("Oyun Teması", Face.Script, 135, 160) { Centre = 410, Width = 725 } }
        });
        Add("IntroText 1", new Picture { W = 872, H = 256, Finish = Finish.Worn, Lines = new[] { new Line("Giriş videosu", Face.SerifBold, 97, 181) { Centre = 434 } } });
        Add("LoadingText", Of(800, 200, new Line("Yükleniyor...", Face.Sans, 101, 151) { Width = 720 }));
        Picture Answer(string text, int cap, int baseline) => Of(800, 500, new Line(text, Face.Serif, cap, baseline) { Width = 690 });
        Add("YesButton", Answer("Evet", 320, 408));
        Add("NoButton", Answer("Hayır", 320, 401));

        // Stone buttons with their large slanted initials.
        Picture Stone(int w, int h, string text, int cap, int baseline, uint colour, float centre = 0) => new()
        {
            W = w, H = h, Color = colour, Finish = Finish.Stone,
            Lines = new[] { new Line(text, Face.Sans, cap, baseline) { SmallCaps = true, Centre = centre } }
        };
        Add("PlayButton", Stone(1920, 1100, "~O~yna", 540, 800, 0xC6C5C4, 955));
        Add("QuitText", Stone(1920, 600, "~Ç~ıkış", 320, 420, 0xB0AFAE, 935));
        Add("ResumeButtonText", Stone(1920, 600, "~D~evam", 370, 475, 0xB0AFAE, 936));
        Add("MainMenuButtonText", Stone(1920, 600, "~A~na ~M~enü", 276, 429, 0xB0AFAE, 965));
        Picture Worn(string text, int cap) => new()
        {
            W = 800, H = 458, Finish = Finish.Worn,
            Lines = new[] { new Line(text, Face.Palatino, cap, 284) { SmallCaps = true, Centre = 401 } }
        };
        Add("BackText", Worn("Geri", 113));
        Add("ContinueText", Worn("Devam", 115));

        // Hints with a key.
        Picture Key(int w, int h, string text, Face face, int cap, int baseline) => Of(w, h, new Line(text, face, cap, baseline));
        Add("DriveBackwardText", Key(800, 200, "~(S)~ tuşuna bas", Face.Sans, 110, 151));
        Add("DriveForwardText", Key(800, 200, "~(W)~ tuşuna bas", Face.Sans, 110, 151));
        Add("StartCarText", Key(1024, 160, "Arabayı çalıştırmak için (~E~)", Face.Arial, 63, 112));
        Add("PlaceplankaText2", Key(1200, 480, "Yerleştirmek için ~(F)~", Face.Sans, 140, 313));
        Add("SpaceToDropText2", Key(1000, 300, "Bırakmak için ~(Boşluk)~", Face.Sans, 100, 192));
        Picture Icon(int w, int h, string text, Face face, int cap, int baseline, int left, int width, (int, int, int, int) keep) => new()
        {
            W = w, H = h, Keep = keep, Lines = new[] { new Line(text, face, cap, baseline) { Left = left, Width = width } }
        };
        Add("FillFuelText", Icon(1000, 500, "~(F)~ basılı tut", Face.Sans, 85, 286, 30, 565, (600, 0, 400, 500)));
        Add("VevaBrunnText 2", Icon(1000, 500, "~(F)~ basılı tut", Face.Sans, 85, 286, 30, 565, (600, 0, 400, 500)));
        Add("ShootText", Icon(1200, 480, "Ateş et", Face.Serif, 165, 315, 563, 630, (0, 0, 530, 480)));
        Add("SprayText", Icon(1200, 480, "Sık", Face.Serif, 164, 315, 564, 630, (0, 0, 530, 480)));
        Add("UseText", Icon(1200, 480, "Kullan", Face.Script, 179, 304, 563, 630, (0, 0, 530, 480)));
        Add("RemoveBeartrapText", new Picture
        {
            W = 500, H = 500,
            Shapes = new[] { new Shape(Kind.Disc, 250, 250, 248, 0, 0, 0), new Shape(Kind.Ring, 250, 250, 250, 0, 23, 0xFF0505) },
            Lines = new[]
            {
                new Line("Basılı tut (~F~)", Face.Palatino, 56, 230) { SmallCaps = true, Width = 410 },
                new Line("kapanı sök", Face.Palatino, 56, 312) { SmallCaps = true, Width = 410 }
            }
        });

        Add("GameOverText", new Picture { W = 900, H = 400, Finish = Finish.Bevel, Lines = new[] { new Line("Oyun Bitti", Face.Times, 219, 301) { Squeeze = .55f } } });

        // The scratched day screens.
        for (int day = 1; day <= 5; day++)
            Add("Day" + day, new Picture { W = 1200, H = 480, Finish = Finish.Worn, Lines = new[] { new Line(day + ". GÜN", Face.Scratch, 290, 385) { Centre = 570 } } });
        Picture Last(string first, int cap, int centre) => new()
        {
            W = 1900, H = 900, Finish = Finish.Worn,
            Lines = new[] { new Line(first, Face.Scratch, cap, 410) { Centre = centre }, new Line("(SON GÜN)", Face.Scratch, 230, 750) { Centre = 950 } }
        };
        Add("Day5TheLastDay", Last("5. GÜN", 290, 875));
        Add("Day6TheLastDay", Last("6. GÜN", 290, 890));
        Add("BonusDayTheLastDay", Last("BONUS GÜN", 260, 930));

        Add("MerryChristmasText", new Picture
        {
            W = 1212, H = 515, Finish = Finish.Glossy,
            Shapes = new[]
            {
                new Shape(Kind.Holly, 270, 140, 190, 200, 0, 0), new Shape(Kind.Holly, 960, 170, 190, -10, 0, 0),
                new Shape(Kind.Holly, 120, 400, 140, 170, 0, 0)
            },
            Lines = new[] { new Line("Mutlu", Face.Glossy, 172, 215), new Line("Noeller!", Face.Glossy, 172, 440) }
        });

        // The writing on the walls, the sign and the diary page.
        Add("HelpText", new Picture { W = 512, H = 256, Color = 0xCE4A4A, Finish = Finish.Paint, Lines = new[] { new Line("İMDAT", Face.Paint, 140, 210) } });
        Add("FiveDaysText", new Picture { W = 2048, H = 840, Color = 0x94948C, Finish = Finish.Stone, Lines = new[] { new Line("BEŞ GÜN", Face.Sticks, 420, 635) } });
        Add("LeaveHouseText", new Picture
        {
            W = 800, H = 600, Color = 0x760400, Finish = Finish.Paint,
            Lines = new[]
            {
                new Line("Bu evden", Face.Hand, 92, 230) { Centre = 300, Angle = -14, Grow = .07f }, new Line("hemen", Face.Hand, 92, 370) { Centre = 400, Angle = -14, Grow = .07f },
                new Line("çık!", Face.Hand, 92, 505) { Centre = 500, Angle = -14, Grow = .07f }
            }
        });
        Add("IllBeBackSoonSign", new Picture
        {
            W = 128, H = 128, Color = 0x7B4542, Paper = Paper.Sign,
            Lines = new[] { new Line("Birazdan", Face.Hand, 17, 66) { Width = 118 }, new Line("döneceğim", Face.Hand, 17, 100) { Width = 118 } }
        });
        Add("TextMessage", new Picture
        {
            W = 1024, H = 1024, Color = 0x6A1C10, Paper = Paper.Note,
            Lines = new[]
            {
                "Bu evdeki beşinci günüm. Nereye gitsem peşimde.", "Epey yaralıyım, her yerim ağrıyor.",
                "Burada uyanmadan önce hatırladığım tek şey,", "araba sürerken arabamın birden bozulduğu.",
                "Sorun neymiş diye bakmaya indim, o sırada", "biri aniden kafama vurdu.",
                "Ön kapıdaki birkaç kilidi açmayı başardım,", "ama hepsi bu. Bunu neden yapıyor?",
                "Umarım kimse benim yaşadıklarımı yaşamaz.", "Sağ çıkamazsam ve bu notu bulan olursa:",
                "fark ettim ki bazen eşyaları", "meyvelerin içine saklıyor."
            }.Select((row, i) => new Line(row, Face.Hand, 24, 41 + 40 * i) { Left = 26, Width = 975, Grow = .03f }).ToArray()
        });
        return all;
    }
}
