using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.UI;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class Session
{
    Opening opening;
    bool openingSeen;

    // The title of the game's maker, before the main menu.
    void DrawOpening(int scene)
    {
        if (scene != 0)
        {
            opening?.Close();
            opening = null;
            return;
        }
        if (openingSeen && opening == null) return;
        try
        {
            openingSeen = true;
            opening ??= new Opening();
            if (opening.Draw(Time.deltaTime)) return;
            Plugin.Output.LogInfo("Opening: another title than expected.");
        }
        catch (Exception e) { Plugin.Output.LogWarning("Opening: " + e.Message); }
        // The game's own opening goes on alone.
        opening?.Close();
        opening = null;
    }
}

// Plays along with the game's own opening. Its title stays the title: it comes out of a drop of blood instead of from
// nowhere, stays in full view instead of fading at once, and somebody writes a line under it.
internal sealed class Opening
{
    // The title in the measure of OpeningInk: what of its two pictures is really painted on.
    const float FirstLeft = .079f, FirstTop = .145f, LastRight = .925f, FootX = .093f, FootY = .775f, BowlX = .497f, BowlY = .545f, BowlSize = .92f;

    readonly RectTransform holder, first, last, ring;
    readonly Image firstInk, lastInk, ringInk;
    readonly AudioSource music;
    readonly GameObject root;
    readonly RectTransform frame;
    readonly RawImage line, drop;
    readonly Image[] glass = new Image[2];
    readonly RawImage[] eyes = new RawImage[2];
    readonly List<Texture2D> pictures = new();
    readonly List<AudioClip> clips = new();
    readonly List<(RawImage Image, Vector2 At, Vector2 Speed, float Size, float Start)> specks = new();
    readonly System.Random random = new(256);
    readonly Texture2D speck;

    readonly Task<(OpeningInk Ink, (float[] Samples, int Hz) Sound, (float[] Samples, int Hz) Laugh)> making;
    readonly float fine;
    OpeningInk ink;
    Texture2D written;
    Il2CppStructArray<Color32> data;
    AudioSource sound, laugh;
    float clock, painted, pixel;
    Vector3 shownScale, shownAt, trueScale, trueAt, restScale, restAt;
    (float X, float Top, float Width) before, from, pace;
    float faded = 1;
    bool burst, still, landed, laughed;

    public Opening()
    {
        var canvas = GameObject.Find("SplashScreen (1)");
        holder = canvas ? canvas.transform.Find("TextHolder")?.TryCast<RectTransform>() : null;
        if (!holder) return;
        first = holder.Find("DV text Holder/DVText")?.TryCast<RectTransform>();
        last = holder.Find("loper text Holder/loperText")?.TryCast<RectTransform>();
        ring = last ? last.Find("OetHolder/Oet")?.TryCast<RectTransform>() : null;
        if (!first || !last || !ring) { holder = null; return; }
        (firstInk, lastInk, ringInk) = (first.GetComponent<Image>(), last.GetComponent<Image>(), ring.GetComponent<Image>());
        if (!firstInk || !lastInk || !ringInk) { holder = null; return; }
        var ear = Camera.main;
        music = ear ? ear.GetComponent<AudioSource>() : null;

        root = new GameObject("OrphansOpening");
        var own = root.AddComponent<Canvas>();
        own.renderMode = RenderMode.ScreenSpaceOverlay;
        own.sortingOrder = 5;
        frame = new GameObject("Frame").AddComponent<RectTransform>();
        frame.SetParent(root.transform, false);
        Measure();
        // As sharp as the screen, within reason.
        fine = Mathf.Clamp(pixel, 1, 2);
        line = Paper("Line", null);
        speck = Texture(OpeningInk.SpeckPicture(), OpeningInk.Speck, OpeningInk.Speck);
        drop = Paper("Drop", Texture(OpeningInk.DropPicture(), OpeningInk.DropW, OpeningInk.DropH));
        var eye = Texture(OpeningInk.EyePicture(), OpeningInk.EyeW, OpeningInk.EyeH);
        for (int i = 0; i < 2; i++)
        {
            eyes[i] = Paper("Eye", eye);
            var copy = new GameObject("Ring").AddComponent<RectTransform>();
            copy.SetParent(frame, false);
            glass[i] = copy.gameObject.AddComponent<Image>();
            glass[i].sprite = ringInk.sprite;
            glass[i].raycastTarget = false;
            glass[i].enabled = false;
        }
        float detail = fine;
        making = Task.Run(() =>
        {
            var ink = new OpeningInk(detail);
            return (ink, Recording(typeof(Opening).Assembly.GetManifestResourceStream(OpeningInk.Sound)), Recording(GrandpaFigure.Open("laugh2.wav")));
        });
    }

    // The picture goes on without its sound.
    static (float[] Samples, int Hz) Recording(System.IO.Stream file)
    {
        if (file == null) return default;
        using (file)
            try { return EncounterAudio.Read(file); }
            catch (Exception e) when (e is System.IO.IOException or System.IO.InvalidDataException) { return default; }
    }

    void Measure()
    {
        pixel = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
        frame.localScale = Vector3.one * (pixel * OpeningInk.Creep(clock));
    }

    Texture2D Texture(byte[] pixels, int w, int h)
    {
        var texture = new Texture2D(w, h, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
        pictures.Add(texture);
        var colors = new Il2CppStructArray<Color32>(w * h);
        Fill(texture, colors, pixels);
        return texture;
    }

    // Four bytes make a colour, so that the whole picture is copied at once.
    static unsafe void Fill(Texture2D texture, Il2CppStructArray<Color32> colors, byte[] pixels)
    {
        if (colors.Length * 4 != pixels.Length) throw new InvalidOperationException("Picture size");
        fixed (byte* start = pixels)
            Buffer.MemoryCopy(start, (byte*)colors.Pointer + 4 * IntPtr.Size, pixels.Length, pixels.Length);
        texture.SetPixels32(colors);
        texture.Apply();
    }

    RawImage Paper(string name, Texture2D texture)
    {
        var at = new GameObject(name).AddComponent<RectTransform>();
        at.SetParent(frame, false);
        var image = at.gameObject.AddComponent<RawImage>();
        image.texture = texture;
        image.raycastTarget = false;
        image.enabled = false;
        return image;
    }

    // From the measure, counted from the top left corner, to the frame, counted from the middle.
    static Vector3 Spot(float x, float y) => new(x - 640, 360 - y, 0);
    static void Lay(Graphic image, float x, float y, float w, float h, float light, bool on = true)
    {
        image.enabled = on && light > .004f;
        if (!image.enabled) return;
        image.rectTransform.localPosition = Spot(x, y);
        image.rectTransform.sizeDelta = new(w, h);
        image.color = new Color(1, 1, 1, light);
    }

    static Vector3 Point(RectTransform t, float x, float y)
    {
        var r = t.rect;
        return t.TransformPoint(new Vector3(r.xMin + r.width * x, r.yMax - r.height * y, 0));
    }
    Vector3 ToFrame(Vector3 world)
    {
        var p = frame.InverseTransformPoint(world);
        return new(p.x + 640, 360 - p.y, 0);
    }

    // Where the painted part of the title is on the screen: its middle, its upper edge and its width.
    (float X, float Top, float Width) Word()
    {
        var a = Point(first, FirstLeft, FirstTop);
        var b = Point(last, LastRight, 0);
        return ((a.x + b.x) / 2, a.y, b.x - a.x);
    }

    // False when this is not the opening it knows.
    public bool Draw(float dt)
    {
        if (!holder) return false;
        float was = clock;
        clock += dt;
        // The picture follows the music, which does not wait for a slow computer.
        if (music && music.isPlaying && music.time > .3f)
        {
            float late = music.time + .14f - clock;
            if (Mathf.Abs(late) < 1.5f) clock += late * Mathf.Min(1, dt * 3);
        }
        Measure();
        Hear();
        if (clock < OpeningInk.Hit + OpeningInk.Burst + .1f) Begin();
        else if (!still) Show(true);
        Splash(dt);
        if (clock >= OpeningInk.Settle) Stay(dt); else if (holder.gameObject.activeInHierarchy) before = Pace(was);
        Write();
        Watch();
        return true;
    }

    (float X, float Top, float Width) Pace(float was)
    {
        var word = Word();
        float dt = Mathf.Max(.001f, clock - was);
        if (from.Width > 0) pace = ((word.X - from.X) / dt, (word.Top - from.Top) / dt, (word.Width - from.Width) / dt);
        return from = word;
    }

    void Show(bool letters)
    {
        if (firstInk.enabled != letters) firstInk.enabled = letters;
        if (lastInk.enabled != letters) lastInk.enabled = letters;
    }

    // ---- A drop falls, and the ring jumps out of where it lands ----

    void Begin()
    {
        if (OpeningInk.Drop(clock) is { } at)
        {
            float wide = 44 * at.Size, tall = wide * 1.55f * at.Long, edge = Screen.height / (2 * pixel);
            // It hangs from the edge of the screen, however tall that is. Its lower end is what falls.
            Lay(drop, 640, 360 - at.Up * edge - tall * .2f, wide, tall, 1);
        }
        else if (clock >= OpeningInk.Hit && !burst)
        {
            burst = true;
            drop.enabled = false;
            for (int i = 0; i < 46; i++)
            {
                float turn = (float)random.NextDouble() * Mathf.PI * 2, hard = Mathf.Pow((float)random.NextDouble(), 1.5f);
                Throw(new(640, 360), new Vector2(Mathf.Cos(turn) * 1.25f, Mathf.Sin(turn) - .35f) * (300 + 1250 * hard), 5 + 24 * (1 - hard) * (float)random.NextDouble());
            }
        }
        if (!holder.gameObject.activeInHierarchy) return;
        // The letters are outside the picture by now, and small ones would give everything away.
        Show(clock >= OpeningInk.Hit + OpeningInk.Burst);
        ringInk.enabled = clock >= OpeningInk.Hit;
        float open = OpeningInk.Ring(clock);
        // The game moves the title every frame. What it did not touch since is still ours.
        if (holder.localScale != shownScale) trueScale = holder.localScale;
        if (holder.position != shownAt) trueAt = holder.position;
        holder.localScale = trueScale;
        holder.position = trueAt;
        if (clock >= OpeningInk.Hit && open != 1)
        {
            float k = Mathf.Max(.01f, open), t = Mathf.Clamp01((clock - OpeningInk.Hit) / OpeningInk.Burst);
            var middle = ring.position;
            var target = Vector3.Lerp(new Vector3(Screen.width * .5f, Screen.height * .5f, middle.z), middle, t);
            holder.localScale = trueScale * k;
            holder.position = target + (trueAt - middle) * k;
        }
        shownScale = holder.localScale;
        shownAt = holder.position;
    }

    void Throw(Vector2 at, Vector2 speed, float size)
    {
        // Not one of them is needed for anything, so they are simply dropped when there are too many.
        if (specks.Count > 70) return;
        specks.Add((Paper("Speck", speck), at, speed, size, clock));
    }

    void Splash(float dt)
    {
        for (int i = specks.Count - 1; i >= 0; i--)
        {
            var s = specks[i];
            float age = clock - s.Start, left = 1 - age / .75f;
            if (left <= 0)
            {
                U.Destroy(s.Image.gameObject);
                specks.RemoveAt(i);
                continue;
            }
            s.Speed += new Vector2(0, 1500 * dt);
            s.Speed *= Mathf.Exp(-1.6f * dt);
            s.At += s.Speed * dt;
            specks[i] = s;
            // Drawn out along its way.
            float fast = s.Speed.magnitude;
            Lay(s.Image, s.At.x, s.At.y, s.Size * (1 + fast / 700), s.Size * Mathf.Min(1, left * 2.2f), Mathf.Min(1, left * 3));
            s.Image.rectTransform.localEulerAngles = new(0, 0, -Mathf.Atan2(s.Speed.y, s.Speed.x) * Mathf.Rad2Deg);
        }
    }

    // ---- The title comes to rest and stays ----

    void Stay(float dt)
    {
        if (!still)
        {
            if (before.Width <= 0) before = Word();
            still = true;
            foreach (var motion in holder.GetComponentsInChildren<Animation>(true).ToArray()) motion.enabled = false;
            (restScale, restAt) = (holder.localScale, holder.position);
            from = Word();
            Show(true);
        }
        float k = pixel * OpeningInk.Creep(clock), midX = Screen.width * .5f, midY = Screen.height * .5f;
        float x = OpeningInk.Ease(from.X, midX + (OpeningInk.Middle - 640) * k, pace.X, clock);
        float top = OpeningInk.Ease(from.Top, midY + (360 - OpeningInk.TitleTop) * k, pace.Top, clock);
        float wide = OpeningInk.Ease(from.Width, OpeningInk.TitleWidth * k, pace.Width, clock) / from.Width;
        holder.localScale = restScale * wide;
        holder.position = new(x + (restAt.x - from.X) * wide, top + (restAt.y - from.Top) * wide, restAt.z);
        // The game had begun to let it fade.
        faded = Mathf.MoveTowards(faded, 0, dt * 2.5f);
        float light = OpeningInk.Bulb(clock);
        Tint(firstInk, light);
        Tint(lastInk, light);
        Tint(ringInk, light);
        ringInk.enabled = clock < OpeningInk.Leave;
    }
    void Tint(Image image, float light)
    {
        var c = image.color;
        image.color = new Color(1, 1, 1, light * Mathf.Lerp(1, Mathf.Clamp01(c.a), faded));
    }

    void Write()
    {
        // The foot of the first letter lets go of a drop, and that is the ink.
        if (still && OpeningInk.Second(clock) is { } at)
        {
            var foot = ToFrame(Point(first, FootX, FootY));
            float wide = 13 * at.Size, tall = wide * (1.7f + .7f * at.Fallen);
            Lay(drop, foot.x, Mathf.Lerp(foot.y + tall * .45f, OpeningInk.Start.Y, at.Fallen), wide, tall, 1);
        }
        else if (clock >= OpeningInk.Write && !landed)
        {
            landed = true;
            drop.enabled = false;
            for (int i = 0; i < 9; i++) Throw(new(OpeningInk.Start.X, OpeningInk.Start.Y), new Vector2(((float)random.NextDouble() - .5f) * 330, -60 - 210 * (float)random.NextDouble()), 2 + 3 * (float)random.NextDouble());
        }
        if (clock < OpeningInk.Write || !making.IsCompleted) return;
        if (ink == null)
        {
            ink = making.Result.Ink;
            written = new Texture2D(ink.Columns, ink.Rows, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
            pictures.Add(written);
            data = new Il2CppStructArray<Color32>(ink.Columns * ink.Rows);
            line.texture = written;
            painted = -1;
        }
        // Forty pictures a second are enough for a finger.
        if (clock - painted >= .025f && OpeningInk.Moves(clock))
        {
            painted = clock;
            ink.Paint(clock);
            Fill(written, data, ink.Pixels);
        }
        Lay(line, OpeningInk.X + OpeningInk.W / 2, OpeningInk.Y + OpeningInk.H / 2, OpeningInk.W, OpeningInk.H, OpeningInk.Bulb(clock));
    }

    // ---- What was behind it all the time ----

    void Watch()
    {
        float light = OpeningInk.Rings(clock);
        if (light <= 0)
        {
            for (int i = 0; i < 2; i++) glass[i].enabled = eyes[i].enabled = false;
            return;
        }
        float t = OpeningInk.Together(clock), k = frame.localScale.x;
        var (open, side, down) = OpeningInk.Look(clock);
        float size = ring.rect.width * Mathf.Abs(ring.lossyScale.x) / k, turn = ring.eulerAngles.z;
        for (int i = 0; i < 2; i++)
        {
            var at = ToFrame(i == 0 ? ring.position : Point(last, BowlX, BowlY));
            float x = Mathf.Lerp(at.x, 640 + (i == 0 ? -74 : 74), t), y = Mathf.Lerp(at.y, 330, t), wide = Mathf.Lerp(size * (i == 0 ? 1 : BowlSize), 158, t);
            Lay(glass[i], x, y, wide, wide, light);
            // The right one is the left one in a mirror.
            glass[i].rectTransform.localScale = new(i == 0 ? 1 : -1, 1, 1);
            glass[i].rectTransform.localEulerAngles = new(0, 0, i == 0 ? turn : -turn);
            Lay(eyes[i], x + 10 * side, y + 6 * down, 66, 34 * open, light, open > .02f);
        }
        if (open <= 0 || laughed) return;
        laughed = true;
        if (laugh) laugh.Play();
    }

    void Hear()
    {
        if (sound)
        {
            // The pen moves with the line it writes. Where nothing is heard the recording is brought back to the picture.
            if (ink != null) sound.panStereo = .6f * ink.Side(clock);
            if (sound.isPlaying && clock is > .5f and < 2 or > 6 and < 8 && Mathf.Abs(sound.time - clock) > .03f) sound.time = clock;
            return;
        }
        if (!making.IsCompleted || clock > OpeningInk.Shut) return;
        var made = making.Result;
        if (made.Sound.Samples == null) return;
        sound = Speaker("Orphans opening", made.Sound.Samples, made.Sound.Hz, .8f);
        if (sound.clip)
        {
            sound.Play();
            sound.time = Mathf.Min(clock, sound.clip.length - .1f);
        }
        if (made.Laugh.Samples != null) laugh = Speaker("Orphans laugh", made.Laugh.Samples, made.Laugh.Hz, .4f);
    }
    AudioSource Speaker(string name, float[] samples, int hz, float loud)
    {
        var speaker = root.AddComponent<AudioSource>();
        speaker.playOnAwake = false;
        speaker.spatialBlend = 0;
        speaker.volume = loud;
        var clip = BenOEModel.Clip(name, samples, hz);
        if (clip) clips.Add(clip);
        speaker.clip = clip;
        return speaker;
    }

    public void Close()
    {
        if (root) U.Destroy(root);
        foreach (var clip in clips) if (clip) U.Destroy(clip);
        clips.Clear();
        foreach (var picture in pictures) if (picture) U.Destroy(picture);
        pictures.Clear();
        specks.Clear();
        if (!holder) return;
        // Whatever was on its way is left to the game.
        if (firstInk) firstInk.enabled = true;
        if (lastInk) lastInk.enabled = true;
        if (ringInk) ringInk.enabled = true;
        if (still) foreach (var motion in holder.GetComponentsInChildren<Animation>(true).ToArray()) motion.enabled = true;
    }
}
