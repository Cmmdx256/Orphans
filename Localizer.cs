using System;
using System.Collections.Generic;
using System.Linq;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using U = UnityEngine.Object;

namespace Orphans;

// Shows the game's own words in Turkish while the mod is set to Turkish, and puts the originals back
// for English, without a restart. Pictures are laid over the game's (Image.overrideSprite), so its
// sprites never change; every player sees their own language.
internal static class Localizer
{
    sealed class Shown
    {
        public Image Image;
        public Sprite Original, Turkish;
    }

    static readonly Dictionary<int, Shown> images = new();
    static readonly Dictionary<int, (Text text, string english)> texts = new();
    static readonly Dictionary<int, (Dropdown list, string[] english)> lists = new();
    static readonly Dictionary<int, (Material material, Texture original, Texture bump)> walls = new();
    // By name, so that a scene that is loaded again draws nothing twice.
    static readonly Dictionary<string, Sprite> sprites = new();
    static readonly Dictionary<string, Texture2D> surfaces = new();
    static readonly HashSet<string> failed = new();
    static bool turkish;
    static int scene = -1, scans, faults;
    static float scanAt, checkAt;

    internal static void Tick()
    {
        if (faults > 20) return;
        try
        {
            int current = SceneManager.GetActiveScene().handle;
            bool moved = current != scene;
            scene = current;
            if (UI.Turkish != turkish)
            {
                turkish = UI.Turkish;
                if (turkish) moved = true;
                else Restore();
            }
            if (!turkish) return;
            // Once now, and twice more for what a scene creates while it starts.
            if (moved) { scans = 3; scanAt = Time.unscaledTime; }
            if (scans > 0 && Time.unscaledTime >= scanAt)
            {
                Scan();
                scanAt = Time.unscaledTime + (--scans == 2 ? .5f : 3);
            }
            Cover();
            if (Time.unscaledTime < checkAt) return;
            checkAt = Time.unscaledTime + .5f;
            Recheck();
        }
        catch (Exception e)
        {
            // A scene that changes under our feet may fail once. A lasting fault gives up and shows English.
            if (faults++ == 0) Plugin.Output.LogWarning("Turkish game texts: " + e.GetType().Name + ": " + e.Message);
            if (faults <= 20) return;
            try { Restore(); }
            catch (Exception again) { Plugin.Output.LogWarning("Turkish game texts not restored: " + again.GetType().Name); }
        }
    }

    static void Scan()
    {
        foreach (int id in texts.Where(t => !t.Value.text).Select(t => t.Key).ToArray()) texts.Remove(id);
        foreach (int id in lists.Where(l => !l.Value.list).Select(l => l.Key).ToArray()) lists.Remove(id);
        foreach (int id in walls.Where(w => !w.Value.material).Select(w => w.Key).ToArray()) walls.Remove(id);
        foreach (var image in U.FindObjectsOfType<Image>(true))
            if (image && image.sprite && GameLanguage.Pictures.ContainsKey(image.sprite.name))
                images.TryAdd(image.GetInstanceID(), new Shown { Image = image });
        foreach (var text in U.FindObjectsOfType<Text>(true)) Translate(text);
        foreach (var list in U.FindObjectsOfType<Dropdown>(true)) Translate(list);
        foreach (var renderer in U.FindObjectsOfType<Renderer>(true))
            if (renderer)
                foreach (var material in renderer.sharedMaterials) Hang(material);
    }

    // Only what is on screen is drawn, so a scene does not pay for a hundred hints at once.
    static void Cover()
    {
        List<int> gone = null;
        foreach (var (id, shown) in images)
        {
            if (!shown.Image) { (gone ??= new()).Add(id); continue; }
            if (!shown.Image.isActiveAndEnabled) continue;
            var sprite = shown.Image.sprite;
            if (shown.Original && sprite == shown.Original && (!shown.Turkish || shown.Image.overrideSprite == shown.Turkish)) continue;
            shown.Original = sprite;
            shown.Turkish = sprite ? Picture(sprite) : null;
            shown.Image.overrideSprite = shown.Turkish;
        }
        if (gone != null) foreach (int id in gone) images.Remove(id);
    }

    static void Recheck()
    {
        foreach (var (text, _) in texts.Values.ToArray()) if (text && text.isActiveAndEnabled) Translate(text);
        foreach (var (list, _) in lists.Values.ToArray()) if (list && list.isActiveAndEnabled) Translate(list);
    }

    static void Translate(Text text)
    {
        if (!text) return;
        string english = text.text;
        if (!GameLanguage.TryTurkish(english, out var other)) return;
        // Words that are the same in both languages stay as they are.
        if (other == english) return;
        texts[text.GetInstanceID()] = (text, english);
        text.text = other;
    }

    static void Translate(Dropdown list)
    {
        if (!list) return;
        var options = list.options;
        string[] english = null;
        for (int i = 0; i < options.Count; i++)
        {
            string word = options[i].text;
            if (!GameLanguage.TryTurkish(word, out var other) || other == word) continue;
            english ??= Enumerable.Range(0, options.Count).Select(n => GameLanguage.TryEnglish(options[n].text, out var was) ? was : options[n].text).ToArray();
            options[i].text = other;
        }
        if (english == null) return;
        lists[list.GetInstanceID()] = (list, english);
        list.RefreshShownValue();
    }

    static void Hang(Material material)
    {
        if (!material || !material.HasProperty("_MainTex")) return;
        var original = material.mainTexture;
        if (!original) return;
        // A wall that already shows our picture has another name.
        string name = original.name;
        if (Array.IndexOf(GameLanguage.Scenery, name) < 0) return;
        if (!surfaces.TryGetValue(name, out var surface) || !surface)
        {
            surface = Draw(name, GameLanguage.Pictures[name], original.width, original.height, original, new Rect(0, 0, original.width, original.height));
            if (!surface) return;
            surface.wrapMode = original.wrapMode;
            surfaces[name] = surface;
        }
        // The diary's bumps are the shapes of the English letters.
        var bump = name == "TextMessage" && material.HasProperty("_BumpMap") ? material.GetTexture("_BumpMap") : null;
        walls[material.GetInstanceID()] = (material, original, bump);
        material.mainTexture = surface;
        if (bump) material.SetTexture("_BumpMap", null);
    }

    static void Restore()
    {
        foreach (var shown in images.Values) if (shown.Image) shown.Image.overrideSprite = null;
        foreach (var (text, english) in texts.Values) if (text) text.text = english;
        // Entries of an opened list are copies and were never recorded.
        foreach (var text in U.FindObjectsOfType<Text>(true))
            if (text && GameLanguage.TryEnglish(text.text, out var english) && english != text.text) text.text = english;
        foreach (var (list, english) in lists.Values)
        {
            if (!list) continue;
            var options = list.options;
            for (int i = 0; i < options.Count && i < english.Length; i++)
                if (GameLanguage.TryEnglish(options[i].text, out _)) options[i].text = english[i];
            list.RefreshShownValue();
        }
        foreach (var (material, original, bump) in walls.Values)
        {
            if (!material) continue;
            material.mainTexture = original;
            if (bump) material.SetTexture("_BumpMap", bump);
        }
        images.Clear(); texts.Clear(); lists.Clear(); walls.Clear();
        scans = 0;
    }

    static Sprite Picture(Sprite original)
    {
        string name = original.name;
        if (sprites.TryGetValue(name, out var made) && made) return made;
        if (!GameLanguage.Pictures.TryGetValue(name, out var picture)) return null;
        var size = original.rect;
        var texture = Draw(name, picture, size.width, size.height, original.texture, picture.NeedsOriginal ? original.textureRect : default);
        if (!texture) return null;
        made = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height),
            new Vector2(original.pivot.x / size.width, original.pivot.y / size.height),
            original.pixelsPerUnit * texture.width / size.width, 0, SpriteMeshType.FullRect);
        made.hideFlags = HideFlags.HideAndDontSave;
        return sprites[name] = made;
    }

    // A caption of the mod's own, drawn like the game's pictures.
    internal static Texture2D Caption(Picture picture) => Draw("caption", picture, picture.W, picture.H, null, default);

    static Texture2D Draw(string name, Picture picture, float width, float height, Texture source, Rect area)
    {
        if (failed.Contains(name)) return null;
        try
        {
            // Screens need no more than 1280 pixels across; the small sign on the wall gets twice its own.
            float longest = Math.Max(width, height), scale = longest > 1280 ? 1280 / longest : longest < 200 ? 2 : 1;
            int w = Math.Max(1, (int)MathF.Round(width * scale)), h = Math.Max(1, (int)MathF.Round(height * scale));
            var plate = Lettering.Draw(picture, w, h, picture.NeedsOriginal ? Read(source, area, w, h) : null);
            var data = new Il2CppStructArray<Color32>(w * h);
            var pixels = data.AsSpan();
            var clear = new Color32((byte)(picture.Color >> 16), (byte)(picture.Color >> 8), (byte)picture.Color, 0);
            var rgba = plate.Rgba;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            {
                int i = (y * w + x) * 4;
                // Clear pixels keep the letter colour, so filtering leaves no dark rim.
                pixels[(h - 1 - y) * w + x] = rgba[i + 3] == 0 ? clear : new Color32(rgba[i], rgba[i + 1], rgba[i + 2], rgba[i + 3]);
            }
            var texture = new Texture2D(w, h, TextureFormat.RGBA32, true)
            {
                name = "Orphans " + name, hideFlags = HideFlags.HideAndDontSave, wrapMode = TextureWrapMode.Clamp
            };
            texture.SetPixels32(data);
            texture.Apply(true, true);
            return texture;
        }
        catch (Exception e)
        {
            failed.Add(name);
            Plugin.Output.LogWarning("Turkish picture " + name + ": " + e.GetType().Name + ": " + e.Message);
            return null;
        }
    }

    // The game's textures are not readable, so the graphics card copies the part that is needed.
    static byte[] Read(Texture source, Rect area, int width, int height)
    {
        float sx = width / area.width, sy = height / area.height;
        var target = RenderTexture.GetTemporary((int)MathF.Round(source.width * sx), (int)MathF.Round(source.height * sy), 0, RenderTextureFormat.ARGB32);
        var before = RenderTexture.active;
        var copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
        try
        {
            Graphics.Blit(source, target);
            RenderTexture.active = target;
            copy.ReadPixels(new Rect(area.x * sx, area.y * sy, width, height), 0, 0);
            var data = copy.GetPixels32();
            var rgba = new byte[width * height * 4];
            for (int y = 0; y < height; y++) for (int x = 0; x < width; x++)
            {
                var c = data[(height - 1 - y) * width + x];
                int i = (y * width + x) * 4;
                rgba[i] = c.r; rgba[i + 1] = c.g; rgba[i + 2] = c.b; rgba[i + 3] = c.a;
            }
            return rgba;
        }
        finally
        {
            RenderTexture.active = before;
            RenderTexture.ReleaseTemporary(target);
            U.Destroy(copy);
        }
    }
}
