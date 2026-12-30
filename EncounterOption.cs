using System;
using System.Linq;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class Session
{
    // A switch of the mod on the game's own Options panel, below Music.
    sealed class OptionRow
    {
        public string Name, Label;
        public Vector2 Place;
        public BepInEx.Configuration.ConfigEntry<bool> Setting;
        public Func<Frame, bool> InRoom;
        public Toggle Box;
        public Texture2D Caption, Translated;
        public Picture TurkishCaption;
        // Without this the switch is shown off and cannot be turned on.
        public Func<bool> Available;
        public RawImage Title;
        public bool Editable;
    }

    Toggle musicOption;
    OptionRow[] optionRows;

    // What the host puts into the room: in a build without his figure he does not come.
    static bool GrandpaWanted => UI.Grandpa.Value && GrandpaPack.Present;
    static bool GrandpaCleverWanted => GrandpaWanted && UI.CleverGrandpa.Value;

    void DrawEncounterSetting()
    {
        if (!Compatibility.Supported || SceneManager.GetActiveScene().buildIndex != 1) return;
        if (!musicOption)
            musicOption = U.FindObjectsOfType<Toggle>(true).FirstOrDefault(t => t && t.name == "ToggleMusicOnOff");
        optionRows ??= new[]
        {
            new OptionRow { Name = "OrphansBenOE", Label = "BenOE", Place = new(0, -196), Setting = UI.BenOE, InRoom = f => f.BenOE },
            new OptionRow { Name = "OrphansGranny", Label = "Granny", Place = new(286, -196), Setting = UI.Clever, InRoom = f => f.Clever,
                TurkishCaption = GameLanguage.CleverCaption },
            new OptionRow { Name = "OrphansGrandpa", Label = "Grandpa", Place = new(572, -196), Setting = UI.Grandpa, InRoom = f => f.Grandpa,
                TurkishCaption = GameLanguage.GrandpaCaption, Available = () => GrandpaPack.Present },
            new OptionRow { Name = "OrphansGrandpaWits", Label = "GrandpaWits", Place = new(858, -196), Setting = UI.CleverGrandpa, InRoom = f => f.CleverGrandpa,
                TurkishCaption = GameLanguage.GrandpaWitsCaption, Available = () => GrandpaWanted }
        };

        // The Music row belongs to the pre-game Options panel. The Continue
        // handler can remain enabled even when that panel is closed.
        bool shown = musicOption && musicOption.isActiveAndEnabled && (inOptions || room == null && !expanded);
        foreach (var row in optionRows) DrawOption(row, shown);
    }

    void DrawOption(OptionRow row, bool shown)
    {
        if (!shown)
        {
            if (row.Box && row.Box.gameObject.activeSelf) row.Box.gameObject.SetActive(false);
            row.Editable = false;
            return;
        }

        if (!row.Box)
        {
            row.Box = CreateOption(row, musicOption);
            row.Editable = false;
        }
        bool edit = room == null || room.Host;
        bool available = row.Available?.Invoke() ?? true, change = edit && available;
        if (change && row.Editable && row.Box.isOn != row.Setting.Value) row.Setting.Value = row.Box.isOn;

        row.Box.interactable = change;
        row.Box.SetIsOnWithoutNotify(edit ? available && row.Setting.Value : row.InRoom(room.State));
        row.Editable = change;
        if (!row.Box.gameObject.activeSelf) row.Box.gameObject.SetActive(true);

        // "ben OE" is a name; the others have a Turkish caption.
        var words = row.Caption;
        if (UI.Turkish && row.TurkishCaption != null)
        {
            if (!row.Translated) row.Translated = Localizer.Caption(row.TurkishCaption);
            words = row.Translated;
        }
        if (words && row.Title.texture != words) row.Title.texture = words;
    }

    static Toggle CreateOption(OptionRow option, Toggle music)
    {
        var source = music.GetComponent<RectTransform>();
        var row = new GameObject(option.Name);
        row.SetActive(false);
        row.layer = music.gameObject.layer;
        var rect = row.AddComponent<RectTransform>();
        rect.SetParent(source.parent, false);
        rect.anchorMin = source.anchorMin;
        rect.anchorMax = source.anchorMax;
        rect.pivot = source.pivot;
        rect.sizeDelta = source.sizeDelta;
        rect.localScale = source.localScale;
        // In MusicText units a row of the native panel is 196 high and a column 286 wide.
        rect.anchoredPosition = source.anchoredPosition + option.Place;

        // Only copy the two images. The original Toggle carries a music
        // controller and persistent callbacks that must stay on its own row.
        var box = row.AddComponent<Toggle>();
        var background = U.Instantiate(music.targetGraphic.gameObject, rect, false);
        box.targetGraphic = background.GetComponent<Image>();
        box.graphic = background.transform.Find("Checkmark").GetComponent<Image>();
        box.toggleTransition = Toggle.ToggleTransition.None;

        var label = new GameObject("Label");
        label.layer = row.layer;
        var title = label.AddComponent<RectTransform>();
        title.SetParent(rect, false);
        if (!option.Caption) option.Caption = CreateCaption(option.Label);
        title.sizeDelta = new Vector2(82 * option.Caption.width / 384f, 30);
        title.anchoredPosition = new Vector2(0, 29);
        label.AddComponent<CanvasRenderer>();
        var caption = label.AddComponent<RawImage>();
        caption.texture = option.Caption;
        caption.raycastTarget = true;
        option.Title = caption;
        return box;
    }

    // Like the other labels on this panel, the caption is a pre-rendered image.
    static Texture2D CreateCaption(string name)
    {
        const int height = 128;
        using var stream = typeof(Session).Assembly.GetManifestResourceStream($"Orphans.{name}.label");
        int width = (int)stream.Length / height;
        var data = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color32>(width * height);
        var pixels = data.AsSpan();
        for (int i = 0; i < pixels.Length; i++)
            pixels[i] = new Color32(255, 255, 255, (byte)stream.ReadByte());
        var texture = new Texture2D(width, height, TextureFormat.RGBA32, false);
        texture.SetPixels32(data);
        texture.Apply(false, true);
        return texture;
    }
}
