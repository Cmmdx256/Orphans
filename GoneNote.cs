using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using U = UnityEngine.Object;

namespace Orphans;

// "Grandpa is now gone for about 1 minute." The game has a picture of such a sentence for Granny at the top of
// the screen. This is a copy of hers with his words, one line lower so that both can be read at once.
internal sealed class GoneNote : IDisposable
{
    const float Shown = 5;
    readonly Image plate;
    Texture2D words;
    Sprite sprite;
    float until;

    internal GoneNote()
    {
        var hers = U.FindObjectsOfType<GrannyGoneText>(true).FirstOrDefault(t => t && t.name.StartsWith("GrannyIsGone", StringComparison.Ordinal));
        if (!hers) return;
        var copy = U.Instantiate(hers.gameObject, hers.transform.parent);
        copy.name = "OrphansGrandpaIsGone";
        U.DestroyImmediate(copy.GetComponent<GrannyGoneText>());
        plate = copy.GetComponent<Image>();
        if (!plate) { U.Destroy(copy); return; }
        plate.enabled = false;
        plate.raycastTarget = false;
        var box = plate.rectTransform;
        box.anchoredPosition += Vector2.down * box.rect.height * box.localScale.y * .9f;
        copy.SetActive(true);
    }

    internal void Show(int seconds)
    {
        if (!plate) return;
        Wipe();
        string text = GameLanguage.GrandpaGone(seconds, UI.Turkish);
        words = Localizer.Caption(new Picture { W = 1000, H = 100, Lines = new[] { new Line(text, Face.Script, text.Length > 44 ? 29 : 33, 60) } });
        if (!words) return;
        sprite = Sprite.Create(words, new Rect(0, 0, words.width, words.height), new Vector2(.5f, .5f));
        plate.overrideSprite = sprite;
        plate.enabled = true;
        until = Time.time + Shown;
    }

    internal void Tick() { if (plate && plate.enabled && Time.time >= until) Hide(); }

    internal void Hide()
    {
        if (plate) plate.enabled = false;
        Wipe();
    }

    void Wipe()
    {
        if (plate) plate.overrideSprite = null;
        if (sprite) U.Destroy(sprite);
        if (words) U.Destroy(words);
        sprite = null;
        words = null;
    }

    public void Dispose()
    {
        Wipe();
        if (plate) U.Destroy(plate.gameObject);
    }
}
