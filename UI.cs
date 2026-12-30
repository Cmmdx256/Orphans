using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using UnityEngine;
using UnityEngine.UI;
namespace Orphans;

internal static class UI
{
    static ConfigEntry<bool> turkish;
    internal static ConfigEntry<bool> Tags, Push, BenOE, Clever, Grandpa, CleverGrandpa, Male, Spatial;
    internal static ConfigEntry<int> Volume, Fov, TextScale;
    internal static ConfigEntry<string> Microphone;
    static ConfigEntry<string> wear;
    static Look look;
    internal static Look Look
    {
        get => look;
        set { look = value; wear.Value = value.Text; }
    }
    internal static ConfigEntry<KeyCode> ChatKey, TalkKey, Wave, Come, Hush, Point;
    internal static SaveLater Saving;
    internal static void Configure(ConfigFile config)
    {
        BenOE = config.Bind("Game", "BenOE", true, "Enable ben OE in normal Play and rooms you host.");
        Clever = config.Bind("Game", "CleverGranny", true, "Granny searches, listens and cuts you off, in normal Play and rooms you host.");
        Grandpa = config.Bind("Game", "Grandpa", true, "Granny's husband walks the house as well, in normal Play and rooms you host.");
        CleverGrandpa = config.Bind("Game", "CleverGrandpa", true, "Grandpa cuts you off, leads his shots and searches the hiding places near where he lost you. He is still hard of hearing.");
        // A new player gets the language of Windows; a choice already made stays.
        turkish = config.Bind("Menu", "Turkish", Application.systemLanguage == SystemLanguage.Turkish, "Use Turkish for Orphans and the game.");
        Tags = config.Bind("Menu","NameTags",true,"Show player names.");
        Male = config.Bind("Menu","MaleModel",false,"Use the male player model.");
        wear = config.Bind("Menu","Look",default(Look).Text,"What your character wears. Change it on the character screen.");
        Look.TryParse(wear.Value,out look);
        TextScale = config.Bind("Menu","TextScale",100,new ConfigDescription("Menu text size.",new AcceptableValueRange<int>(75,125)));
        Spatial = config.Bind("Voice","Spatial",true,"Directional voices and muffling behind walls.");
        Wave = config.Bind("Keys","Wave",KeyCode.Alpha1,"Wave");
        Come = config.Bind("Keys","Come",KeyCode.Alpha2,"Beckon");
        Hush = config.Bind("Keys","Hush",KeyCode.Alpha3,"Ask for silence");
        Point = config.Bind("Keys","Point",KeyCode.Alpha4,"Point and mark");
        Push = config.Bind("Voice","PushToTalk",false,"Allow recording only while Talk is held.");
        Volume = config.Bind("Voice","Volume",0,new ConfigDescription("Voice playback. Zero disables voice.",new AcceptableValueRange<int>(0,200)));
        Microphone = config.Bind("Voice","Microphone","","Recording device by name. Empty follows the Windows default.");
        Fov = config.Bind("Menu","FieldOfView",0,"0 follows the game. Valid values are 55 to 110 in steps of 5.");
        if (Fov.Value % 5 != 0 || Fov.Value != 0 && (Fov.Value < 55 || Fov.Value > 110)) Fov.Value = 0;
        ChatKey = config.Bind("Keys","Chat",KeyCode.T,"Text chat");
        TalkKey = config.Bind("Keys","Talk",KeyCode.V,"Hold to speak");
    }
    internal static void SwitchLanguage() => turkish.Value = !turkish.Value;
    internal static bool Turkish => turkish?.Value == true;
    internal static string Tr(string english, string tr) => Turkish ? tr : english;

    internal static readonly Color gold = new(1, .78f, .69f);
    static readonly Color Shadow = new(0, 0, 0, .9f);
    static Canvas canvas;
    static readonly List<RawImage> pool = new();
    static int used;
    static int visible;
    internal static void Begin()
    {
        used = 0;
        taken = false;
        if (!Input.GetMouseButton(0)) held = null;
    }
    internal static void End()
    {
        for (int i = used; i < visible; i++) if (pool[i]) pool[i].gameObject.SetActive(false);
        visible = used;
    }

    static void Ink(Texture texture, float x, float y, float w, float h, Color color)
    {
        if (!canvas)
        {
            pool.Clear();
            visible = 0;
            canvas = new GameObject("OrphansCanvas").AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 31000;
        }
        if (used == pool.Count)
        {
            var o = new GameObject("OrphansUI");
            o.AddComponent<RectTransform>();
            o.transform.SetParent(canvas.transform, false);
            o.AddComponent<CanvasRenderer>();
            var graphic = o.AddComponent<RawImage>();
            graphic.raycastTarget = false;
            var rect = graphic.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = new Vector2(0, 1);
            pool.Add(graphic);
        }
        var item = pool[used++];
        if (used > visible) item.gameObject.SetActive(true);
        if (item.texture != texture) item.texture = texture;
        item.color = color;
        var r = item.rectTransform;
        r.anchoredPosition = new Vector2(x, -y);
        r.sizeDelta = new Vector2(w, h);
    }

    static bool Draw(float x, float y, float width, float height, string text, Color color,
        bool title = false, bool middle = true, bool button = false, bool selected = false, bool shadow = true,
        bool bottomRight = false, float pitch = 0)
    {
        if (string.IsNullOrEmpty(text) || width < 1 || height < 1) return false;
        height *= (TextScale?.Value ?? 100) / 100f;
        var texture = Chalk.Word(text, title, turkish?.Value == true);
        float ratio = (float)texture.width / texture.height;
        float w = Math.Min(width, height * ratio), h = w / ratio;
        float center = bottomRight ? x - w / 2 : middle ? x : x + w / 2;
        if (bottomRight) y -= h / 2;
        bool hover = false;
        if (button && Application.isFocused)
        {
            var p = Input.mousePosition;
            hover = Math.Abs(p.x - center) < Math.Max(20, w / 2 + 7) &&
                Math.Abs(Screen.height - p.y - y) < InterfaceText.Reach(height, pitch);
        }
        if (hover || selected) { color = gold; w *= 1.035f; h *= 1.035f; }
        float left = center - w / 2, top = y - h / 2;
        if (shadow) Ink(texture, left + 1, top + Math.Max(1.2f, h * .045f), w, h, Shadow);
        Ink(texture, left, top, w, h, color);
        return hover && Input.GetMouseButtonDown(0);
    }

    internal static void Strike(float x,float y,float width,float height,string label,bool middle = false)
    {
        var texture = Chalk.Word(label,false,turkish?.Value == true);
        float w = Math.Min(width,height*.9f*TextScale.Value*.01f*texture.width/texture.height);
        if (middle) x -= w/2;
        Ink(Chalk.Word("-",false,false),x-2,y-height*.43f,(w+5)*1.4f,height,Color.white);
    }

    internal static void VersionLabel()
    {
        float margin = Math.Max(8, Screen.height * .021f);
        Draw(Screen.width - margin, Screen.height - margin, Screen.width * .24f,
            Math.Clamp(Screen.height * .029f, 17, 44), "Orphans " + SteamLobby.CurrentVersion,
            new Color(1f, .98f, .94f, .88f), title: true, bottomRight: true);
    }

    internal static void Label(float x, float y, float w, float h, string s, Color c, bool middle = false) =>
        Draw(x + (middle ? w / 2 : 0), y + h / 2, w, h * .9f, s, c, middle: middle, shadow: c != Color.black);

    internal static bool Word(float x, float y, float height, float maxWidth, string text, bool selected = false) =>
        Draw(x, y, maxWidth, height, text, Color.white, title: true, button: true, selected: selected);

    internal static bool Caption(float x, float y, float width, string s, bool button = false,
        float height = 0, bool selected = false, float pitch = 0) =>
        Draw(x, y, width, height > 0 ? height : Math.Clamp(Screen.height * .031f, 14, 36), s,
            Color.white, button: button, selected: selected, pitch: pitch);

    internal static void Heading(float x, float y, float width, float height, string s) =>
        Draw(x, y, width, height, s, Color.white, title: true);

    // ---- Pages and buttons ----

    static readonly Color Fill = new(.035f, .03f, .025f, .72f), Blood = new(.33f, .045f, .035f, .82f),
        Glow = new(.46f, .33f, .24f, .62f), Faint = new(1, 1, 1, .4f), Edge = new(.86f, .82f, .76f, .62f);

    // One click never reaches two buttons, even where they would meet.
    static bool taken;
    static bool Over(Box b)
    {
        var p = Input.mousePosition;
        return Application.isFocused && b.Contains(p.x, Screen.height - p.y);
    }
    static bool Click(Box b) => !taken && Input.GetMouseButtonDown(0) && Time.realtimeSinceStartup >= settled && Over(b) && (taken = true);
    // The second half of a double click must not press what the new page has in the same place.
    static float settled;
    internal static void Settle() => settled = Time.realtimeSinceStartup + .3f;
    // Held down for as long as the press that began on this button lasts.
    static Box? held;
    internal static bool Hold(Box b, bool began)
    {
        if (began) held = b;
        return held == b && Input.GetMouseButton(0) && Over(b);
    }

    static void Ink(Texture texture, Box b, Color color) => Ink(texture, b.X, b.Y, b.W, b.H, color);

    static void Outline(Box b, Color color, float weight = 1)
    {
        float t = Math.Max(2, Screen.height * .0042f) * weight;
        Ink(Chalk.Line(false), b.X, b.Y, b.W, t, color);
        Ink(Chalk.Line(false), b.X, b.Bottom - t, b.W, t, color);
        Ink(Chalk.Line(true), b.X, b.Y, t, b.H, color);
        Ink(Chalk.Line(true), b.Right - t, b.Y, t, b.H, color);
    }

    // Plain text that fits its box. Align is -1 for left, 0 for the middle and 1 for right.
    internal static void Text(Box b, string text, Color color, float size = .8f, int align = 0, bool title = false)
    {
        if (string.IsNullOrEmpty(text) || b.W < 1 || b.H < 1) return;
        float height = Math.Min(b.H * size, b.H * .98f / (TextScale.Value * .01f));
        // Letters sit below the middle of their picture.
        float y = b.MidY - (title ? 0 : height * TextScale.Value * .01f * .07f);
        if (align == 0) { Draw(b.MidX, y, b.W, height, text, color, title); return; }
        var word = Chalk.Word(text, title, turkish.Value);
        float w = Math.Min(b.W, height * TextScale.Value * .01f * word.width / word.height);
        Draw(align < 0 ? b.X : b.Right - w, y, b.W, height, text, color, title, middle: false);
    }
    internal static void Text(Box b, string text) => Text(b, text, Color.white);
    internal static void Title(Box b, string text) => Text(b, text, Color.white, .95f, 0, true);

    internal static void Shade(float alpha) => Ink(Chalk.Blank, 0, 0, Screen.width, Screen.height, new Color(0, 0, 0, alpha));

    internal static void Panel(Box b, float alpha = .58f)
    {
        Ink(Chalk.Blank, b, new Color(.02f, .017f, .015f, alpha));
        Outline(b, new Color(1, .96f, .9f, .2f));
    }

    // A level meter: a dark strip filled from the left.
    internal static void Meter(Box b, float part)
    {
        Panel(b);
        Ink(Chalk.Blank, new Box(b.X, b.Y, b.W * Math.Clamp(part, 0, 1), b.H), gold);
    }

    // Lantern light behind someone and on the floor below.
    internal static void Lantern(Box b, bool bright)
    {
        var warm = new Color(1, .66f, .38f, bright ? .34f : .2f);
        Ink(Chalk.Glow, new Box(b.X, b.Y + b.H * .02f, b.W, b.H * .9f), warm);
        warm.a *= .9f;
        Ink(Chalk.Glow, new Box(b.X + b.W * .08f, b.Y + b.H * .86f, b.W * .84f, b.H * .14f), warm);
    }

    internal static void Picture(Box b, Texture texture) => Picture(b, texture, Color.white);
    internal static void Picture(Box b, Texture texture, Color color)
    {
        if (texture) Ink(texture, b, color);
    }

    static bool Frame(Box b, bool main, bool chosen, bool enabled)
    {
        bool over = enabled && Over(b);
        Ink(Chalk.Blank, b, !enabled ? new Color(0, 0, 0, .35f) : over ? Glow : main ? Blood : Fill);
        Outline(b, !enabled ? new Color(1, 1, 1, .16f) : over || chosen ? gold : Edge, chosen ? 1.5f : 1);
        return over;
    }

    internal static bool Button(Box b, string text, bool main = false, bool chosen = false, bool enabled = true, float size = .84f)
    {
        bool over = Frame(b, main, chosen, enabled);
        Text(new Box(b.X + b.H * .22f, b.Y, b.W - b.H * .44f, b.H), text, !enabled ? Faint : over || chosen ? gold : Color.white, size, 0, true);
        return enabled && Click(b);
    }

    // A button without a caption of its own, for cards and lists.
    internal static bool Area(Box b, bool chosen, out bool over)
    {
        over = Over(b);
        Ink(Chalk.Blank, b, over ? new Color(.20f, .13f, .09f, .72f) : Fill);
        Outline(b, over || chosen ? gold : Edge, chosen ? 1.8f : 1);
        return Click(b);
    }

    static Box Label(Box b, string label, float part, bool enabled)
    {
        Text(new Box(b.X + b.H * .25f, b.Y, b.W * part - b.H * .4f, b.H), label, enabled ? Color.white : Faint, .74f, -1);
        return b.Rest(b.W * part, 0);
    }

    // An on or off choice. The whole row can be clicked and the state is written on its button.
    internal static bool Switch(Box b, string label, bool on, bool enabled = true)
    {
        Label(b, label, .7f, enabled);
        float w = Math.Min(b.W * .29f, b.H * 3.2f);
        var state = new Box(b.Right - w, b.Y, w, b.H);
        bool over = enabled && Over(b);
        Ink(Chalk.Blank, state, on && enabled ? new Color(.47f, .29f, .17f, .85f) : new Color(0, 0, 0, .5f));
        Outline(state, !enabled ? new Color(1, 1, 1, .16f) : over || on ? gold : Edge);
        Text(state.Inset(b.H * .06f), on ? Tr("On", "Açık") : Tr("Off", "Kapalı"), enabled ? Color.white : Faint, .8f);
        return enabled && Click(b);
    }

    // A value between two arrows. Returns -1, 0 or 1.
    internal static int Stepper(Box b, string label, string value, bool enabled = true, float part = .44f)
    {
        var right = Label(b, label, part, enabled);
        var less = right.Left(b.H * 1.1f);
        var more = new Box(right.Right - b.H * 1.1f, b.Y, b.H * 1.1f, b.H);
        int step = Button(less, "<", enabled: enabled) ? -1 : 0;
        if (Button(more, ">", enabled: enabled)) step = 1;
        Text(new Box(less.Right + b.H * .1f, b.Y, more.X - less.Right - b.H * .2f, b.H), value, enabled ? gold : Faint, .74f);
        return step;
    }

    // A label with a button that opens or changes something.
    internal static bool Option(Box b, string label, string action, bool enabled = true, float part = .5f) =>
        Button(Label(b, label, part, enabled), action, enabled: enabled);

    // A place to type. The caret shows where the letters go.
    internal static bool Field(Box b, string text, string empty, bool focus)
    {
        Ink(Chalk.Blank, b, new Color(0, 0, 0, focus ? .82f : .55f));
        Outline(b, focus || Over(b) ? gold : Edge, focus ? 1.4f : 1);
        string caret = focus && Time.realtimeSinceStartup % 1 < .55f ? "_" : "";
        var inside = new Box(b.X + b.H * .25f, b.Y, b.W - b.H * .5f, b.H);
        if (text.Length == 0 && caret.Length == 0) Text(inside, empty, Faint, .7f);
        else Text(inside, text + caret, focus ? gold : Color.white, .74f);
        return Click(b);
    }

    internal static bool Swatch(Box b, Color color, bool chosen)
    {
        bool over = Over(b);
        Ink(Chalk.Blank, chosen || over ? b : b.Inset(b.H * .08f), color);
        Outline(b, chosen || over ? gold : Edge, chosen ? 2 : 1);
        return Click(b);
    }

    internal static void Banner(string a, string b)
    {
        float x = Screen.width * .5f, y = Screen.height * .62f;
        float scale = Math.Min(Screen.width / 1100f, Screen.height / 720f);
        Heading(x, y, 820 * scale, 51 * scale, a);
        Caption(x, y + 52 * scale, 995 * scale, b, height: 30 * scale);
    }
}
