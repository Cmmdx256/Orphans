using System;
using System.Linq;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

// What a screen shows of him.
internal interface IGrandpaBody : IDisposable
{
    Transform Eye { get; }
    Transform Root { get; }
    bool Shown { get; }
    void Draw(Pose pose, float dt, bool exact);
    void Say(GrandpaLine line);
    void Unseen(bool on);
    void Hide();
}

// For somebody whose host has the figure files and who has not got them: a grey copy of Granny's own
// figure stands in for him, so that nobody is killed by something invisible.
internal sealed class GrandpaDouble : IGrandpaBody
{
    readonly GameObject root = new("Orphans Grandpa stand-in") { layer = 2 };
    readonly Animation moves;
    readonly Renderer[] skins;
    readonly Material[] dyes;
    readonly AudioSource gun;
    readonly AudioClip bang;
    GrandpaMotion motion = GrandpaMotion.Gone;
    public Transform Eye { get; }
    public Transform Root => root.transform;
    public bool Shown => root && root.activeSelf;

    internal GrandpaDouble(EnemyAIGranny brain)
    {
        root.SetActive(false);
        // Copied under a parent that is off, so that none of her scripts wakes up.
        var copy = U.Instantiate(brain.animationHolder, root.transform);
        copy.transform.localPosition = Vector3.zero;
        copy.transform.localRotation = Quaternion.identity;
        foreach (var joint in copy.GetComponentsInChildren<Joint>(true)) U.DestroyImmediate(joint);
        foreach (var part in copy.GetComponentsInChildren<Component>(true))
            if (part && part.TryCast<Transform>() == null && part.TryCast<Renderer>() == null && part.TryCast<Animation>() == null && part.TryCast<MeshFilter>() == null)
                U.DestroyImmediate(part);
        foreach (var t in copy.GetComponentsInChildren<Transform>(true)) { t.gameObject.layer = 2; t.gameObject.tag = "Untagged"; }
        if (!copy.activeSelf) copy.SetActive(true);
        moves = copy.GetComponent<Animation>();
        if (moves) moves.cullingType = AnimationCullingType.AlwaysAnimate;
        skins = copy.GetComponentsInChildren<Renderer>(true).ToArray();
        dyes = skins.Select(r => { var m = new Material(r.sharedMaterial); if (m.HasProperty("_Color")) m.color = new Color(.55f, .58f, .62f); r.sharedMaterial = m; return m; }).ToArray();
        var head = copy.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Bip01 Head");
        Eye = new GameObject("Eye").transform;
        Eye.SetParent(root.transform, false);
        Eye.localPosition = new Vector3(0, 4.2f, .5f);
        if (head) Eye.localPosition = new Vector3(0, Mathf.Clamp(root.transform.InverseTransformPoint(head.position).y + .2f, 3, 5), .5f);
        gun = Eye.gameObject.AddComponent<AudioSource>();
        gun.playOnAwake = false;
        gun.spatialBlend = .85f;
        gun.dopplerLevel = 0;
        gun.rolloffMode = AudioRolloffMode.Linear;
        gun.minDistance = 6;
        gun.maxDistance = 90;
        var effects = U.FindObjectsOfType<soundEffects>(true).FirstOrDefault();
        bang = effects ? effects.gunShot : null;
    }

    public void Draw(Pose p, float dt, bool exact)
    {
        var next = (GrandpaMotion)p.LightFlags;
        bool changed = next != motion;
        motion = next;
        if (next is GrandpaMotion.Gone or GrandpaMotion.Down) { Hide(); return; }
        var t = root.transform;
        var point = new Vector3(p.X, p.Y, p.Z);
        var facing = Quaternion.Euler(0, p.Yaw, 0);
        if (!exact && root.activeSelf && (t.position - point).sqrMagnitude < 25)
        {
            float k = 1 - Mathf.Exp(-14 * dt);
            point = Vector3.Lerp(t.position, point, k);
            facing = Quaternion.Slerp(t.rotation, facing, k);
        }
        t.SetPositionAndRotation(point, facing);
        if (!root.activeSelf) root.SetActive(true);
        if (changed && next == GrandpaMotion.Fire && bang) gun.PlayOneShot(bang);
        float speed = next == GrandpaMotion.Frozen ? 0 : p.LampPower / GrandpaModel.SpeedUnit;
        string clip = next switch
        {
            GrandpaMotion.Search or GrandpaMotion.Aim or GrandpaMotion.Fire or GrandpaMotion.Take => "idle",
            GrandpaMotion.Strike => "Hit",
            GrandpaMotion.Bed => "lookBed",
            GrandpaMotion.Hurt or GrandpaMotion.Dazed => "pepperHit",
            GrandpaMotion.Frozen => "freezeTrap",
            _ => speed > .3f ? "Walk" : "idle"
        };
        if (!moves || !moves.GetClip(clip)) return;
        if (clip == "Walk") moves["Walk"].speed = Mathf.Clamp(speed / 2.5f, .5f, 4);
        if (changed || !moves.IsPlaying(clip) && clip is "Walk" or "idle") moves.CrossFade(clip, .2f);
    }

    public void Say(GrandpaLine line) { }
    public void Unseen(bool on) { foreach (var r in skins) if (r) r.forceRenderingOff = on; }
    public void Hide() { if (root && root.activeSelf) root.SetActive(false); }
    public void Dispose()
    {
        foreach (var m in dyes) if (m) U.Destroy(m);
        if (root) U.Destroy(root);
    }
}
