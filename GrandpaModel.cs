using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Bindings;
using U = UnityEngine.Object;
using Spot = System.Numerics.Vector3;
using Turn = System.Numerics.Quaternion;

namespace Orphans;

// Reads his files on another thread and keeps the engine's copies of one look.
internal static class GrandpaPack
{
    internal sealed class Kit
    {
        public GrandpaLook Look;
        public GrandpaFigure Figure;
        public Mesh Skin;
        public Mesh[] Parts;
        public Texture2D[] Pictures;
        public Material[] Dyes;
        public Material Glow, Shine;
        public int Users;
    }

    static bool? present;
    internal static bool Present => present ??= GrandpaFigure.Present();
    static readonly List<Kit> kits = new();
    static Task<GrandpaFigure> reading;
    static GrandpaLook readingLook;
    static Task<Dictionary<GrandpaLine, (float[] Samples, int Hz)>> hearing;
    static readonly Dictionary<GrandpaLine, AudioClip> lines = new();

    // The theme of this round. Guests have the host's theme in the same settings.
    internal static GrandpaLook Theme
    {
        get
        {
            if (PlayerPrefs.GetInt("NightMareOnOff", 0) == 1) return GrandpaLook.Nightmare;
            if (PlayerPrefs.GetInt("HalloweenOnOff", 0) == 1) return GrandpaLook.Halloween;
            return PlayerPrefs.GetInt("ChristmasOnOff", 0) == 1 ? GrandpaLook.Christmas : GrandpaLook.Normal;
        }
    }

    internal static void Prepare(GrandpaLook look)
    {
        if (!Present) return;
        hearing ??= Task.Run(Hear);
        if (reading != null && (readingLook == look || !reading.IsCompleted) || kits.Exists(k => k.Look == look)) return;
        readingLook = look;
        reading = Task.Run(() =>
        {
            using var file = GrandpaFigure.Open(GrandpaFigure.File(look));
            return GrandpaFigure.Read(file);
        });
    }

    static Dictionary<GrandpaLine, (float[], int)> Hear()
    {
        var all = new Dictionary<GrandpaLine, (float[], int)>();
        for (var line = GrandpaLine.See1; line <= GrandpaLine.Snore4; line++)
        {
            using var file = GrandpaFigure.Open(line.ToString().ToLowerInvariant() + ".wav");
            if (file == null) continue;
            try
            {
                all[line] = EncounterAudio.Read(file);
            }
            catch (Exception e) when (e is IOException or InvalidDataException) { }
        }
        return all;
    }

    // Nothing while the files are still being read. Broken files count as missing.
    internal static Kit Borrow(GrandpaLook look)
    {
        var kit = kits.Find(k => k.Look == look);
        if (kit == null)
        {
            Prepare(look);
            if (reading == null || !reading.IsCompleted) return null;
            var done = reading;
            reading = null;
            if (done.IsFaulted)
            {
                present = false;
                Plugin.Output.LogWarning("Grandpa's figure: " + done.Exception?.GetBaseException().Message);
                return null;
            }
            // Another look was asked for in the meantime.
            if (readingLook != look) return null;
            for (int i = kits.Count - 1; i >= 0; i--) if (kits[i].Users == 0) { Destroy(kits[i]); kits.RemoveAt(i); }
            kits.Add(kit = Build(look, done.Result));
        }
        kit.Users++;
        return kit;
    }
    internal static void Return(Kit kit) { if (kit != null) kit.Users--; }

    static void Destroy(Kit kit)
    {
        U.Destroy(kit.Skin);
        foreach (var m in kit.Parts) U.Destroy(m);
        foreach (var t in kit.Pictures) U.Destroy(t);
        foreach (var d in kit.Dyes) U.Destroy(d);
        U.Destroy(kit.Glow);
        U.Destroy(kit.Shine);
    }

    internal static Vector3 To(Spot v) => new(v.X, v.Y, v.Z);
    internal static Quaternion To(Turn q) => new(q.X, q.Y, q.Z, q.W);
    static T Keep<T>(T thing) where T : U { thing.hideFlags = HideFlags.DontUnloadUnusedAsset; return thing; }

    static unsafe Kit Build(GrandpaLook look, GrandpaFigure figure)
    {
        var kit = new Kit { Look = look, Figure = figure };
        int joints = figure.Names.Length, points = figure.Points.Length;
        kit.Skin = Keep(Surface("Grandpa", figure.Points, figure.Normals, figure.Uvs, figure.Faces));
        var bind = new Matrix4x4[joints];
        for (int i = 0; i < joints; i++) bind[i] = Matrix4x4.TRS(To(figure.Places[i]), To(figure.Turns[i]), Vector3.one).inverse;
        var weights = new BoneWeight[points];
        for (int i = 0; i < points; i++)
        {
            int k = i * 4;
            weights[i] = new BoneWeight
            {
                boneIndex0 = figure.Bones[k], boneIndex1 = figure.Bones[k + 1], boneIndex2 = figure.Bones[k + 2], boneIndex3 = figure.Bones[k + 3],
                weight0 = figure.Weights[k], weight1 = figure.Weights[k + 1], weight2 = figure.Weights[k + 2], weight3 = figure.Weights[k + 3]
            };
        }
        // The generated IL2CPP array wrapper for BoneWeight is stripped on 1.3.5.
        fixed (Matrix4x4* b = bind)
        fixed (BoneWeight* w = weights)
        {
            var poses = new ManagedSpanWrapper(b, bind.Length);
            var influences = new ManagedSpanWrapper(w, weights.Length);
            Mesh.set_bindposes_Injected(kit.Skin.m_CachedPtr, ref poses);
            Mesh.SetBoneWeightsImpl_Injected(kit.Skin.m_CachedPtr, ref influences);
        }
        kit.Parts = figure.Parts.Select(p => Keep(Surface("GrandpaPart", p.Points, p.Normals, p.Uvs, p.Faces))).ToArray();
        kit.Pictures = figure.Pictures.Select(p => Keep(Picture(p.Size, p.Rgb))).ToArray();
        kit.Dyes = kit.Pictures.Select(p => Keep(Dye(p))).ToArray();
        kit.Glow = Keep(Dye(null));
        kit.Glow.color = new Color(.9f, .05f, .02f);
        if (kit.Glow.HasProperty("_EmissionColor"))
        {
            kit.Glow.EnableKeyword("_EMISSION");
            kit.Glow.SetColor("_EmissionColor", new Color(3.2f, .12f, .05f));
        }
        var eyes = figure.Parts.FirstOrDefault(p => p.Kind == GrandpaFigure.Eyes);
        kit.Shine = Keep(Lit(eyes != null ? kit.Pictures[eyes.Picture] : null));
        // Only the skeleton and the motions are needed from here on.
        figure.Pictures = null;
        figure.Points = figure.Normals = null;
        figure.Uvs = null;
        figure.Weights = null;
        figure.Bones = null;
        figure.Faces = null;
        return kit;
    }

    static Mesh Surface(string name, Spot[] points, Spot[] normals, System.Numerics.Vector2[] uvs, int[] faces)
    {
        int n = points.Length;
        var pos = new Vector3[n];
        var normal = new Vector3[n];
        var uv = new Vector2[n];
        for (int i = 0; i < n; i++)
        {
            pos[i] = To(points[i]);
            normal[i] = To(normals[i]);
            uv[i] = new Vector2(uvs[i].X, uvs[i].Y);
        }
        var mesh = new Mesh { name = name, vertices = pos, triangles = faces, normals = normal, uv = uv };
        mesh.RecalculateBounds();
        return mesh;
    }

    static Texture2D Picture(int size, byte[] rgb)
    {
        var data = new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color32>(size * size);
        var span = data.AsSpan();
        for (int i = 0, k = 0; i < span.Length; i++, k += 3) span[i] = new Color32(rgb[k], rgb[k + 1], rgb[k + 2], 255);
        var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { anisoLevel = 4 };
        texture.SetPixels32(data);
        texture.Apply(true, true);
        return texture;
    }

    static Material Dye(Texture2D picture)
    {
        var standard = Shader.Find("Standard");
        var m = standard ? new Material(standard) : new Material(Resources.GetBuiltinResource<Material>("Default-Material.mat"));
        m.color = Color.white;
        if (picture) m.mainTexture = picture;
        if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", .06f);
        if (m.HasProperty("_SpecularHighlights")) m.SetFloat("_SpecularHighlights", 0);
        return m;
    }

    // His eyes give light of their own, like hers, and with the shader of hers.
    static Material Lit(Texture2D picture)
    {
        var own = Shader.Find("Legacy Shaders/Self-Illumin/Diffuse");
        var m = own ? new Material(own) { color = new Color(.85f, .85f, .85f) } : Dye(picture);
        if (picture) m.mainTexture = picture;
        if (own) { if (m.HasProperty("_Illum")) m.SetTexture("_Illum", Texture2D.whiteTexture); }
        else if (m.HasProperty("_EmissionColor"))
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", new Color(.8f, .8f, .8f));
        }
        return m;
    }

    // The black glasses came with one of his figures. In the menu every look has them.
    static Task<(GrandpaFigure.Part Part, (int Size, byte[] Rgb) Picture)> shades;
    static Mesh shadesShape;
    static Material shadesDye;
    internal static (Mesh Shape, Material Dye) Shades()
    {
        if (shadesShape && shadesDye) return (shadesShape, shadesDye);
        shades ??= Task.Run(() =>
        {
            using var file = GrandpaFigure.Open(GrandpaFigure.File(GrandpaLook.Halloween));
            return GrandpaFigure.Read(file).Glasses(GrandpaPose.Nose);
        });
        if (!shades.IsCompletedSuccessfully || shades.Result.Part == null) return default;
        var (part, picture) = shades.Result;
        shadesShape = Keep(Surface("GrandpaGlasses", part.Points, part.Normals, part.Uvs, part.Faces));
        shadesDye = Keep(Dye(Keep(Picture(picture.Size, picture.Rgb))));
        // A metal takes the lamp's shine in its own colour, so black glass stays black right under it.
        if (shadesDye.HasProperty("_Metallic")) shadesDye.SetFloat("_Metallic", 1);
        return (shadesShape, shadesDye);
    }

    internal static AudioClip Line(GrandpaLine line)
    {
        if (lines.TryGetValue(line, out var clip) && clip) return clip;
        if (hearing == null || !hearing.IsCompletedSuccessfully || !hearing.Result.TryGetValue(line, out var sound)) return null;
        clip = BenOEModel.Clip("Grandpa", sound.Samples, sound.Hz);
        if (clip) lines[line] = Keep(clip);
        return clip;
    }
}

// Grandpa on one screen. The host tells where he is and what he does, everything else is made here:
// the joints, his steps, the shot, his voice and the way he falls down.
internal sealed class GrandpaModel : IGrandpaBody
{
    // How the wire carries his speed, and the marks beside what is in his hand.
    internal const float SpeedUnit = 24;
    internal const byte HandMask = 3, Hunting = 4;

    readonly GameObject root = new("Orphans Grandpa") { layer = 2 };
    readonly GrandpaPack.Kit kit;
    readonly GrandpaPose pose;
    readonly Transform[] joints;
    readonly List<(GameObject Thing, int Kind)> things = new();
    readonly List<Renderer> skins = new();
    readonly AudioSource voice, soles;
    readonly GrannyFootstep feet;
    readonly AudioClip bang;
    // What the game's own shotgun is heard through.
    readonly AudioSource shotgun;
    readonly Light flash;
    readonly int hip = 1;
    GrandpaFall fall;
    GrandpaMotion motion = GrandpaMotion.Gone;
    int hand = -1;
    bool hunting, unseen, closed;
    // His eyes while he is after nobody.
    const int Calm = 99;
    float side, up, flashUntil, fadeFrom;
    Material[] fading, worn;

    // Where he looks from, and the bone that carries the rifle.
    public Transform Eye { get; }
    public Transform Head { get; }
    public Transform Muzzle { get; }
    public Transform Root => root.transform;
    public GrandpaLook Look => kit.Look;
    public bool Shown => root && root.activeSelf;

    // Nothing while his files are being read, or without them.
    internal static GrandpaModel Make(GrandpaLook look, EnemyAIGranny brain)
    {
        var kit = GrandpaPack.Borrow(look);
        if (kit == null) return null;
        try { return new GrandpaModel(kit, brain); }
        catch { GrandpaPack.Return(kit); throw; }
    }

    GrandpaModel(GrandpaPack.Kit kit, EnemyAIGranny brain)
    {
        this.kit = kit;
        root.SetActive(false);
        var figure = kit.Figure;
        pose = new GrandpaPose(figure);
        joints = new Transform[figure.Names.Length];
        for (int i = 0; i < joints.Length; i++)
        {
            int parent = figure.Parents[i];
            var t = joints[i] = new GameObject(figure.Names[i]) { layer = 2 }.transform;
            t.SetParent(parent < 0 ? root.transform : joints[parent], false);
        }
        Rest();
        var body = new GameObject("Skin") { layer = 2 };
        body.transform.SetParent(root.transform, false);
        var skin = body.AddComponent<SkinnedMeshRenderer>();
        skin.sharedMesh = kit.Skin;
        skin.sharedMaterial = kit.Dyes[0];
        skin.bones = joints;
        skin.rootBone = joints[hip];
        skin.localBounds = new Bounds(Vector3.zero, new Vector3(6, 7, 6));
        skin.quality = SkinQuality.Bone4;
        skins.Add(skin);
        for (int i = 0; i < figure.Parts.Length; i++)
        {
            var part = figure.Parts[i];
            var thing = new GameObject("Thing") { layer = 2 };
            thing.transform.SetParent(joints[part.Joint], false);
            thing.AddComponent<MeshFilter>().sharedMesh = kit.Parts[i];
            var r = thing.AddComponent<MeshRenderer>();
            r.sharedMaterial = part.Kind == GrandpaFigure.Eyes ? kit.Glow : kit.Dyes[part.Picture];
            skins.Add(r);
            things.Add((thing, part.Kind));
        }
        // Red while he is after somebody, and white in the dark the rest of the time.
        for (int i = 0; i < figure.Parts.Length; i++)
        {
            if (figure.Parts[i].Kind != GrandpaFigure.Eyes) continue;
            var calm = new GameObject("Shine") { layer = 2 };
            calm.transform.SetParent(joints[figure.Parts[i].Joint], false);
            calm.AddComponent<MeshFilter>().sharedMesh = kit.Parts[i];
            var r = calm.AddComponent<MeshRenderer>();
            r.sharedMaterial = kit.Shine;
            skins.Add(r);
            things.Add((calm, Calm));
        }
        int head = figure.Joint("granpaHead");
        Head = joints[head];
        if (kit.Look == GrandpaLook.Halloween) Dress(figure, head);
        Eye = new GameObject("Eye").transform;
        Eye.SetParent(Head, false);
        Eye.localRotation = Quaternion.Inverse(GrandpaPack.To(figure.Turns[head]));
        Eye.localPosition = Eye.localRotation * new Vector3(0, .28f, .32f);
        Muzzle = new GameObject("Muzzle").transform;
        Muzzle.SetParent(joints[figure.Joint("hand.R.001")], false);
        Muzzle.localPosition = GrandpaPack.To(figure.Muzzle);
        flash = Muzzle.gameObject.AddComponent<Light>();
        flash.type = LightType.Point;
        flash.range = 14;
        flash.intensity = 3.2f;
        flash.color = new Color(1, .78f, .45f);
        flash.shadows = LightShadows.None;
        flash.enabled = false;

        // His steps are Granny's, heavier. Everything goes through the same volume setting as hers.
        feet = brain ? brain.GetComponentsInChildren<GrannyFootstep>(true).FirstOrDefault() : null;
        var hers = feet ? feet.audioSource : null;
        AudioSource Speaker(Transform at, float near, float far)
        {
            var s = at.gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 1;
            s.dopplerLevel = 0;
            s.rolloffMode = AudioRolloffMode.Linear;
            s.minDistance = near;
            s.maxDistance = far;
            if (hers) s.outputAudioMixerGroup = hers.outputAudioMixerGroup;
            return s;
        }
        voice = Speaker(Eye, 5, 42);
        soles = Speaker(root.transform, 3, 26);
        var effects = U.FindObjectsOfType<soundEffects>(true).FirstOrDefault();
        bang = effects ? effects.gunShot : null;
        shotgun = effects ? effects.GetComponent<AudioSource>() : null;
    }

    // At Halloween he wears a hat like hers, taken from the figure that stands in this scene.
    void Dress(GrandpaFigure figure, int head)
    {
        var hers = U.FindObjectsOfType<MeshFilter>(true).FirstOrDefault(m => m && m.sharedMesh && m.name.StartsWith("Witch_Hat", StringComparison.OrdinalIgnoreCase));
        var look = hers ? hers.GetComponent<MeshRenderer>() : null;
        if (!look) return;
        var hat = new GameObject("Hat") { layer = 2 };
        hat.transform.SetParent(Head, false);
        // Hers is made for a head of the same size. It sits straight, over the middle of his skull, which is further
        // forward than the joint that turns it. The brim rests a hand below the top.
        const float size = 83;
        var upright = Quaternion.Inverse(GrandpaPack.To(figure.Turns[head]));
        var box = hers.sharedMesh.bounds;
        float crown = kit.Skin.bounds.max.y - figure.Places[head].Y;
        hat.transform.localRotation = upright * Quaternion.Euler(0, 180, 0);
        hat.transform.localScale = Vector3.one * size;
        hat.transform.localPosition = upright * new Vector3(-.015f, crown - .26f - box.min.y * size, .15f);
        hat.AddComponent<MeshFilter>().sharedMesh = hers.sharedMesh;
        var r = hat.AddComponent<MeshRenderer>();
        r.sharedMaterials = look.sharedMaterials;
        skins.Add(r);
    }

    void Rest()
    {
        var figure = kit.Figure;
        for (int i = 0; i < joints.Length; i++)
        {
            int parent = figure.Parents[i];
            joints[i].localPosition = GrandpaPack.To(figure.Offsets[i]);
            joints[i].localRotation = parent < 0 ? GrandpaPack.To(figure.Turns[i]) :
                Quaternion.Inverse(GrandpaPack.To(figure.Turns[parent])) * GrandpaPack.To(figure.Turns[i]);
        }
    }

    // Only the joints. The menu puts him somewhere itself.
    public void Move(GrandpaMotion what, float age, float speed, float yaw, float pitch, float dt, float turn, GrandpaChore chore, bool worn)
    {
        pose.Chore = chore;
        pose.ChoreAge = age;
        Move(what, age, speed, yaw, pitch, dt, turn);
        if (!glasses) glasses = Glasses();
        if (!glasses) return;
        bool seen = GrandpaPose.Seen(chore, age, worn);
        if (glasses.gameObject.activeSelf != seen) glasses.gameObject.SetActive(seen);
        if (!seen) return;
        var (place, facing) = pose.Glasses(worn);
        glasses.localPosition = GrandpaPack.To(place);
        glasses.localRotation = GrandpaPack.To(facing);
    }
    Transform glasses;
    Material[] dimmed;

    // In an ending: heard by whoever watches it, wherever he stands.
    public void Perform(GrandpaMotion what, float age, float yaw, float pitch, float dt, GrandpaChore chore, bool worn, GrandpaLine line, float speed = 0, float turn = 0)
    {
        float before = pose.Phase;
        Move(what, age, speed, yaw, pitch, dt, turn, chore, worn);
        if (speed > .3f && Passed(before, pose.Phase)) Tread(speed);
        if (line == GrandpaLine.None) return;
        voice.spatialBlend = 0;
        Say(line);
    }

    public void Sit(float seat) => pose.Seat = seat;
    public void Squat(float low) => pose.Squat = low;
    public void Bear(GrandpaPose.Bearing how) => pose.Posture = how;
    public void Narrow(bool room) => pose.Narrow = room ? 0 : 1;

    // The lamp of the menu hangs right in front of him. His colours are made darker so that he is not chalk white.
    public void Dim(float light)
    {
        if (dimmed != null)
        {
            foreach (var m in dimmed) m.color = new Color(light, light, light);
            return;
        }
        if (light >= 1) return;
        dimmed = kit.Dyes.Select(d => new Material(d) { color = new Color(light, light, light) }).ToArray();
        foreach (var skin in skins)
        {
            int i = Array.FindIndex(kit.Dyes, d => d == skin.sharedMaterial);
            if (i >= 0) skin.sharedMaterial = dimmed[i];
        }
    }

    Transform Glasses()
    {
        var (shape, dye) = GrandpaPack.Shades();
        if (!shape) return null;
        // The figure that always wears them gives its own pair up.
        for (int i = 0; i < kit.Figure.Parts.Length; i++)
            if (things[i].Kind == GrandpaFigure.Extra && kit.Look == GrandpaLook.Halloween && kit.Figure.Parts[i].Joint == kit.Figure.Joint("granpaHead")) things[i].Thing.SetActive(false);
        var pair = new GameObject("Glasses") { layer = 2 };
        pair.transform.SetParent(root.transform, false);
        pair.AddComponent<MeshFilter>().sharedMesh = shape;
        pair.AddComponent<MeshRenderer>().sharedMaterial = dye;
        return pair.transform;
    }

    public void Move(GrandpaMotion what, float age, float speed, float yaw, float pitch, float dt, float turn = 0)
    {
        pose.Held = hand < 0 ? GrandpaHand.Empty : (GrandpaHand)hand;
        pose.Step(what, age, speed, yaw, pitch, dt, turn);
        for (int i = 0; i < joints.Length; i++) joints[i].localRotation = GrandpaPack.To(pose.Turns[i]);
        joints[hip].localPosition = GrandpaPack.To(pose.Hip);
        if (!root.activeSelf) root.SetActive(true);
    }

    public void Carry(GrandpaHand what, bool angry)
    {
        // Whoever lies there senseless has them shut.
        bool shut = fall != null;
        if (hand == (int)what && hunting == angry && closed == shut) return;
        hand = (int)what;
        hunting = angry;
        closed = shut;
        foreach (var (thing, kind) in things)
        {
            bool on = kind switch
            {
                GrandpaFigure.Rifle => what == GrandpaHand.Rifle,
                GrandpaFigure.Bar => what == GrandpaHand.Bar,
                GrandpaFigure.Eyes => (angry || kit.Look == GrandpaLook.Nightmare) && !shut,
                Calm => !angry && kit.Look != GrandpaLook.Nightmare && !shut,
                _ => true
            };
            if (thing.activeSelf != on) thing.SetActive(on);
        }
    }

    // exact: this computer knows where he is. Others follow samples and smooth the time between them.
    public void Draw(Pose p, float dt, bool exact)
    {
        var next = (GrandpaMotion)p.LightFlags;
        // While he is out this says for how long, not how fast he goes.
        float age = p.Prompt * .001f, speed = next is GrandpaMotion.Down or GrandpaMotion.Gone or GrandpaMotion.Frozen ? 0 : p.LampPower / SpeedUnit;
        if (shards != null && shards.Step()) shards = null;
        if (next != motion)
        {
            if (next == GrandpaMotion.Fire && age < .6f) Shoot();
            if (motion == GrandpaMotion.Frozen) Thaw(next == GrandpaMotion.Gone && root.activeSelf);
            if (next == GrandpaMotion.Frozen) Freeze(p);
            if (next == GrandpaMotion.Down) Collapse(p);
            else if (fall != null) { if (next == GrandpaMotion.Gone) Fade(); else Rise(); }
            motion = next;
        }
        Carry((GrandpaHand)(p.Flags & HandMask), (p.Flags & Hunting) != 0);
        if (flash.enabled && Time.time >= flashUntil) flash.enabled = false;
        if (fall != null)
        {
            if (fading == null) { fall.Step(); return; }
            float left = 1 - (Time.time - fadeFrom) / 1.6f;
            if (left <= 0) { Rise(); Hide(); return; }
            foreach (var m in fading) m.color = new Color(1, 1, 1, left);
            return;
        }
        if (next == GrandpaMotion.Gone) { Hide(); return; }
        if (next == GrandpaMotion.Frozen)
        {
            // Stiff as he was, with a last shiver while it creeps up on him.
            float shiver = Mathf.Max(0, .5f - age) * .05f;
            root.transform.position = new Vector3(p.X, p.Y, p.Z) + new Vector3(Mathf.Sin(age * 95), 0, Mathf.Cos(age * 83)) * shiver;
            float cold = Mathf.Clamp01(age / .45f);
            foreach (var m in iced) m.color = Color.Lerp(Color.white, new Color(.62f, .9f, 1.25f), cold);
            return;
        }
        var t = root.transform;
        Vector3 point = new(p.X, p.Y, p.Z);
        var facing = Quaternion.Euler(0, p.Yaw, 0);
        bool jump = exact || !root.activeSelf || (t.position - point).sqrMagnitude > 25;
        if (!jump)
        {
            float k = 1 - Mathf.Exp(-16 * dt);
            // Samples are a little old. He is already on his way to the next one.
            point += facing * Vector3.forward * (speed * .05f);
            point = Vector3.Lerp(t.position, point, k);
            facing = Quaternion.Slerp(t.rotation, facing, k);
        }
        float turn = root.activeSelf && dt > 0 && next == motion ? Mathf.DeltaAngle(t.eulerAngles.y, facing.eulerAngles.y) / dt : 0;
        t.SetPositionAndRotation(point, facing);
        float yaw = Mathf.DeltaAngle(0, p.ViewYaw), pitch = Mathf.DeltaAngle(0, p.ViewPitch), ease = jump ? 1 : 1 - Mathf.Exp(-9 * dt);
        side = Mathf.Lerp(side, yaw, ease);
        up = Mathf.Lerp(up, pitch, ease);
        float before = pose.Phase;
        Move(next, age, speed, side, up, dt, turn);
        if (speed > .3f && Passed(before, pose.Phase)) Tread(speed);
    }

    // A heel meets the floor at a quarter and at three quarters of the round.
    static bool Passed(float before, float after)
    {
        static int Half(float phase) => phase is >= .25f and < .75f ? 1 : 0;
        return Half(before) != Half(after);
    }

    void Tread(float speed)
    {
        if (!feet || !soles) return;
        var clips = feet.footstepGranny;
        if (Physics.Raycast(root.transform.position + Vector3.up * .5f, Vector3.down, out var floor, 1.5f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
        {
            string name = floor.collider.name + " " + floor.collider.tag;
            bool On(string word) => name.Contains(word, StringComparison.OrdinalIgnoreCase);
            var other = On("snow") ? feet.footstepSnowGranny : On("grus") || On("gravel") || On("dirt") ? feet.footstepGrusGranny : null;
            if (other != null && other.Length > 0) clips = other;
        }
        if (clips == null || clips.Length == 0) return;
        var clip = clips[UnityEngine.Random.Range(0, clips.Length)];
        soles.pitch = UnityEngine.Random.Range(.84f, .93f);
        if (clip) soles.PlayOneShot(clip, Mathf.Clamp(.55f + speed * .07f, 0, 1));
    }

    void Shoot()
    {
        flash.enabled = true;
        flashUntil = Time.time + .07f;
        if (bang) AudioSourceAt(bang);
    }

    // On its own speaker: a shot is heard through the whole house, and he talks on.
    AudioSource gun;
    void AudioSourceAt(AudioClip clip)
    {
        if (!gun)
        {
            gun = Muzzle.gameObject.AddComponent<AudioSource>();
            gun.playOnAwake = false;
            // The report of the game's shotgun, as deep as in the player's own hands. A little less loud and not from one
            // side alone, or it is cut off at the top together with the scream and the fall of whoever it hits.
            gun.volume = .8f * (shotgun ? shotgun.volume : 1);
            gun.pitch = shotgun ? shotgun.pitch : 1;
            gun.priority = shotgun ? shotgun.priority : 128;
            gun.reverbZoneMix = shotgun ? shotgun.reverbZoneMix : 1;
            gun.spatialBlend = .85f;
            gun.dopplerLevel = 0;
            gun.rolloffMode = AudioRolloffMode.Linear;
            gun.minDistance = 6;
            gun.maxDistance = 90;
            gun.outputAudioMixerGroup = shotgun ? shotgun.outputAudioMixerGroup : soles.outputAudioMixerGroup;
        }
        gun.PlayOneShot(clip);
    }

    public void Say(GrandpaLine line)
    {
        var clip = GrandpaPack.Line(line);
        if (!clip || !voice || !voice.isActiveAndEnabled) return;
        voice.clip = clip;
        voice.Play();
    }
    public bool Talking => voice && voice.isPlaying;

    // Whoever looks through his eyes does not see his hat from the inside.
    public void Unseen(bool on)
    {
        if (unseen == on) return;
        unseen = on;
        foreach (var r in skins) if (r) r.forceRenderingOff = on;
    }

    void Collapse(Pose p)
    {
        if (!root.activeSelf)
        {
            // Somebody who came later finds him lying already.
            root.transform.SetPositionAndRotation(new Vector3(p.X, p.Y, p.Z), Quaternion.Euler(0, p.Yaw, 0));
            Move(GrandpaMotion.Roam, 0, 0, 0, 0, .02f);
        }
        if (voice) voice.Stop();
        Carry(GrandpaHand.Empty, false);
        try
        {
            var her = U.FindObjectsOfType<EnemyAIGranny>(true).FirstOrDefault(g => g && g.grannyRagdoll);
            if (!her) throw new InvalidOperationException("the game's falling figure is missing");
            fall = new GrandpaFall(root.transform, joints, kit.Figure, her.grannyRagdoll, Rest);
        }
        catch (Exception e) { fall = null; Plugin.Output.LogWarning("Grandpa's fall: " + e.Message); }
    }

    Material[] iced;
    Material[] bare;
    IceShards shards;

    void Freeze(Pose p)
    {
        if (!root.activeSelf)
        {
            root.transform.SetPositionAndRotation(new Vector3(p.X, p.Y, p.Z), Quaternion.Euler(0, p.Yaw, 0));
            Move(GrandpaMotion.Roam, 0, 0, 0, 0, .02f);
        }
        if (voice) voice.Stop();
        bare = skins.Select(r => r.sharedMaterial).ToArray();
        iced = bare.Select(m => new Material(m)).ToArray();
        for (int i = 0; i < iced.Length; i++) skins[i].sharedMaterial = iced[i];
    }

    void Thaw(bool broken)
    {
        if (iced == null) return;
        for (int i = 0; i < bare.Length; i++) if (skins[i]) skins[i].sharedMaterial = bare[i];
        foreach (var m in iced) U.Destroy(m);
        iced = null;
        if (!broken) return;
        shards?.Dispose();
        // The generic GetComponentInChildren throws in this game.
        var crash = U.FindObjectsOfType<EnemyAIGranny>(true).Where(g => g && g.grannyFreezedoll)
            .SelectMany(g => g.grannyFreezedoll.GetComponentsInChildren<GrannyBreak>(true)).FirstOrDefault(b => b);
        shards = new IceShards(root.transform.position, crash ? crash.crashLjud : null, soles ? soles.outputAudioMixerGroup : null);
    }

    void Fade()
    {
        var clear = Shader.Find("Transparent/Diffuse");
        if (!clear) { Rise(); return; }
        fadeFrom = Time.time;
        worn = skins.Select(r => r.sharedMaterial).ToArray();
        fading = skins.Select(r => new Material(clear) { mainTexture = r.sharedMaterial.mainTexture, color = Color.white }).ToArray();
        for (int i = 0; i < fading.Length; i++) skins[i].sharedMaterial = fading[i];
    }

    void Rise()
    {
        fall?.Destroy();
        fall = null;
        if (fading != null)
        {
            for (int i = 0; i < worn.Length; i++) skins[i].sharedMaterial = worn[i];
            foreach (var m in fading) U.Destroy(m);
            fading = null;
        }
        Rest();
    }

    public void Hide()
    {
        flash.enabled = false;
        if (voice) voice.Stop();
        if (root && root.activeSelf) root.SetActive(false);
    }

    public void Dispose()
    {
        fall?.Destroy();
        fall = null;
        Thaw(false);
        shards?.Dispose();
        shards = null;
        if (fading != null) foreach (var m in fading) U.Destroy(m);
        fading = null;
        if (dimmed != null) foreach (var m in dimmed) U.Destroy(m);
        dimmed = null;
        if (root) U.Destroy(root);
        GrandpaPack.Return(kit);
    }

    // His rifle alone, for the floor and for somebody's hands: the barrel along z, up along y, the middle at zero.
    // Without his files it is the game's own shotgun.
    internal static GameObject Rifle(GrandpaLook look, InventoryController inventory) => Rifle(look, inventory, out _);

    // size: of the thing itself, thick, high and long, with its middle at zero. Zero if it is the game's own shotgun.
    internal static GameObject Rifle(GrandpaLook look, InventoryController inventory, out Vector3 size)
    {
        size = default;
        var holder = new GameObject("Orphans rifle") { layer = 2 };
        var kit = GrandpaPack.Borrow(look);
        if (kit != null)
        {
            var figure = kit.Figure;
            // Held level in the shot, so that is where its upper side is.
            var aim = new GrandpaPose(figure);
            aim.Step(GrandpaMotion.Aim, GrandpaPose.Level, 0, 0, 0, 1);
            aim.Step(GrandpaMotion.Aim, GrandpaPose.Level, 0, 0, 0, 1);
            int hand = figure.Joint("hand.R.001");
            var rise = Quaternion.Inverse(GrandpaPack.To(aim.Joint(hand).Turn)) * Vector3.up;
            var along = GrandpaPack.To(figure.Muzzle - figure.Stock).normalized;
            var turn = Quaternion.Inverse(Quaternion.LookRotation(along, rise));
            Bounds all = default;
            bool any = false;
            var pieces = new List<Transform>();
            for (int i = 0; i < figure.Parts.Length; i++)
            {
                if (figure.Parts[i].Kind != GrandpaFigure.Rifle) continue;
                var piece = new GameObject("Rifle") { layer = 2 };
                piece.transform.SetParent(holder.transform, false);
                piece.transform.localRotation = turn;
                piece.AddComponent<MeshFilter>().sharedMesh = kit.Parts[i];
                piece.AddComponent<MeshRenderer>().sharedMaterial = kit.Dyes[figure.Parts[i].Picture];
                pieces.Add(piece.transform);
                foreach (var p in figure.Parts[i].Points)
                {
                    var at = turn * GrandpaPack.To(p);
                    if (!any) { all = new Bounds(at, Vector3.zero); any = true; }
                    else all.Encapsulate(at);
                }
            }
            foreach (var piece in pieces) piece.localPosition = -all.center;
            GrandpaPack.Return(kit);
            size = all.size;
            if (any) return holder;
        }
        var native = inventory ? inventory.newoldShotgun : null;
        if (!native) return holder;
        foreach (var filter in native.GetComponentsInChildren<MeshFilter>(true))
        {
            var r = filter.GetComponent<MeshRenderer>();
            if (!r || !filter.sharedMesh) continue;
            var piece = new GameObject("Rifle") { layer = 2 };
            piece.transform.SetParent(holder.transform, false);
            piece.transform.localPosition = native.InverseTransformPoint(filter.transform.position);
            piece.transform.localRotation = Quaternion.Inverse(native.rotation) * filter.transform.rotation;
            piece.transform.localScale = filter.transform.lossyScale;
            piece.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            piece.AddComponent<MeshRenderer>().sharedMaterials = r.sharedMaterials;
        }
        return holder;
    }
}

// The way he goes down is hers. The game's own falling figure of Granny, unseen, falls where he stood and he lies
// in whatever way it lies. Every computer lets him fall by itself.
internal sealed class GrandpaFall
{
    // His joint, hers, and for a limb where it ends in both.
    static readonly (string His, string Hers, string HisEnd, string HersEnd)[] plan =
    {
        ("Bone", "Bip01 Pelvis", null, null),
        ("Spine2", "Bip01 Spine", null, null),
        ("granpaHead", "Bip01 Head", null, null),
        ("upArm.L", "Bip01 L UpperArm", "lowArm.L", "Bip01 L Forearm"),
        ("upArm.R.001", "Bip01 R UpperArm", "lowArm.R.001", "Bip01 R Forearm"),
        ("lowArm.L", "Bip01 L Forearm", "hand.L", "Bip01 L Hand"),
        ("lowArm.R.001", "Bip01 R Forearm", "hand.R.001", "Bip01 R Hand"),
        ("upLeg.L", "Bip01 L Thigh", "lowLeg.L", "Bip01 L Calf"),
        ("upLeg.R.001", "Bip01 R Thigh", "lowLeg.R.001", "Bip01 R Calf"),
        ("lowLeg.L", "Bip01 L Calf", "foot.L", "Bip01 L Foot"),
        ("lowLeg.R.001", "Bip01 R Calf", "foot.R.001", "Bip01 R Foot")
    };
    const float Blend = .22f;
    readonly GameObject doll;
    readonly Rigidbody[] parts;
    readonly Collider[] shapes;
    readonly Transform[] joints, hers = new Transform[plan.Length], his = new Transform[plan.Length];
    // His turn in the axes of her bone, as both stand.
    readonly Quaternion[] fit = new Quaternion[plan.Length];
    readonly (Vector3 Place, Quaternion Turn)[] from, rest;
    readonly Vector3 seat;
    readonly Transform low, neck;
    readonly Quaternion lowFit, neckFit;
    readonly float start = Time.time, floor;
    Vector3 last;
    float still;
    bool done;

    public GrandpaFall(Transform root, Transform[] joints, GrandpaFigure figure, Transform prefab, Action stand)
    {
        this.joints = joints;
        floor = root.position.y;
        from = joints.Select(j => (j.localPosition, j.localRotation)).ToArray();
        stand();
        rest = joints.Select(j => (j.localPosition, j.localRotation)).ToArray();
        Transform His(string name) => joints[figure.Joint(name)];
        doll = U.Instantiate(prefab.gameObject, root.position, root.rotation);
        doll.name = "OrphansGrandpaFall";
        try
        {
            // Only the bones, the solid parts and the thud are wanted.
            foreach (var r in doll.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            foreach (var c in doll.GetComponentsInChildren<MonoBehaviour>(true)) if (c && c.GetIl2CppType().Name != "ragdollFallSound") c.enabled = false;
            doll.SetActive(true);
            var bones = doll.GetComponentsInChildren<Transform>(true);
            foreach (var bone in bones) bone.gameObject.layer = 2;
            Transform Hers(string name) => bones.First(b => b.name == name);
            for (int i = 0; i < plan.Length; i++)
            {
                hers[i] = Hers(plan[i].Hers);
                his[i] = His(plan[i].His);
                var turn = his[i].rotation;
                if (plan[i].HisEnd != null)
                    turn = Quaternion.FromToRotation(His(plan[i].HisEnd).position - his[i].position, Hers(plan[i].HersEnd).position - hers[i].position) * turn;
                fit[i] = Quaternion.Inverse(hers[i].rotation) * turn;
            }
            low = His("Spine1");
            neck = His("Neck");
            lowFit = Quaternion.Inverse(hers[1].rotation) * low.rotation;
            neckFit = Quaternion.Inverse(hers[2].rotation) * neck.rotation;
            seat = hers[0].InverseTransformPoint(his[0].position);
            parts = doll.GetComponentsInChildren<Rigidbody>(true).ToArray();
            shapes = doll.GetComponentsInChildren<Collider>(true).Where(c => c && !c.isTrigger).ToArray();
            // He lands on the house and passes through everyone and everything that moves by itself.
            foreach (var other in Physics.OverlapSphere(hers[0].position, 16, -1, QueryTriggerInteraction.Collide))
                if (other && other.transform.root != doll.transform && !House(other))
                    foreach (var shape in shapes) Physics.IgnoreCollision(shape, other, true);
            var push = -root.forward * 3.4f + root.right * UnityEngine.Random.Range(-.5f, .5f);
            foreach (var part in parts)
            {
                part.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                part.maxDepenetrationVelocity = 3;
                part.AddForce(push * Mathf.Clamp((part.position.y - floor - 1) / 2.4f, .1f, 1.3f), ForceMode.VelocityChange);
            }
        }
        catch { U.Destroy(doll); throw; }
        for (int i = 0; i < joints.Length; i++) { joints[i].localPosition = from[i].Place; joints[i].localRotation = from[i].Turn; }
    }

    static bool House(Collider c)
    {
        if (c.isTrigger || c.attachedRigidbody && !c.attachedRigidbody.isKinematic) return false;
        for (var t = c.transform; t; t = t.parent)
            if (t.GetComponent<CharacterController>() || t.GetComponent<EnemyAIGranny>()) return false;
        return true;
    }

    public void Step()
    {
        if (done || !doll) return;
        for (int i = 0; i < joints.Length; i++) { joints[i].localPosition = rest[i].Place; joints[i].localRotation = rest[i].Turn; }
        his[0].SetPositionAndRotation(hers[0].TransformPoint(seat), hers[0].rotation * fit[0]);
        low.rotation = Quaternion.Slerp(low.rotation, hers[1].rotation * lowFit, .5f);
        his[1].rotation = hers[1].rotation * fit[1];
        neck.rotation = Quaternion.Slerp(neck.rotation, hers[2].rotation * neckFit, .5f);
        for (int i = 2; i < plan.Length; i++) his[i].rotation = hers[i].rotation * fit[i];
        // Out of the pose he was hit in.
        float k = Mathf.SmoothStep(0, 1, (Time.time - start) / Blend);
        if (k < 1)
            for (int i = 0; i < joints.Length; i++)
            {
                joints[i].localPosition = Vector3.Lerp(from[i].Place, joints[i].localPosition, k);
                joints[i].localRotation = Quaternion.Slerp(from[i].Turn, joints[i].localRotation, k);
            }
        var at = hers[2].position;
        still = (at - last).sqrMagnitude > .0004f ? 0 : still + Time.deltaTime;
        last = at;
        // Pressed through a floor he stays on it. Once he lies still he costs nothing more.
        if (still > 1 && Time.time - start > 2 || Time.time - start > 9 || hers[0].position.y < floor - 4) Freeze();
    }

    void Freeze()
    {
        done = true;
        if (doll) doll.SetActive(false);
    }

    public void Destroy()
    {
        done = true;
        if (doll) U.Destroy(doll);
    }
}
