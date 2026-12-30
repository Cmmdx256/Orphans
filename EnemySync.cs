using System;
using System.Linq;
using UnityEngine;
using U = UnityEngine.Object;
using BoneController = com.ootii.Actors.BoneControllers.BoneController;

namespace Orphans;

internal sealed partial class Game
{
    // Only these locally resolved bones are writable. Root movement and the
    // native animation still carry the rest of the skeleton.
    enum Rig : byte { Neck, Head, Mother, MotherBody, Attic, AtticClip, Count }
    readonly Transform[] bones = new Transform[(int)Rig.Attic];
    readonly Pose[] rigSamples = new Pose[(int)Rig.Count];
    readonly Quaternion[] rigRotation = new Quaternion[(int)Rig.Attic];
    readonly bool[] rigValid = new bool[(int)Rig.Count];
    int rigDay;
    float nextRig, rigRefresh;
    bool newAtticClip, movedAttic;
    MomSpiderHead mother;
    spiderControll atticSpider;
    Animator atticMotion;
    Collider[] atticContacts;
    bedButton hideBed;
    bedButton2 hideBed2;
    bedButton3 hideBed3;
    coffinButton hideCoffin;
    coffinButtonBackyard hideBackyard;
    // A coffin's camera stands at its front edge. This points from there to the middle.
    Vector3 atticCoffin, yardCoffin, intoAttic, intoYard;
    Collider[] sewerHides;

    bool LocalHidden()
    {
        if (hideBed && hideBed.PlayerHiding || hideBed2 && hideBed2.PlayerHiding ||
            hideBed3 && hideBed3.PlayerHiding || hideCoffin && hideCoffin.PlayerHiding ||
            hideBackyard && hideBackyard.PlayerHiding || vehicle && vehicle.PlayerHiding ||
            brain.playerHiding || brain.playerInHole || brain.playerHidingUnderBed ||
            brain.playerHidingInCoffin || brain.playerHidingInCoffinBackyard || brain.playerHidingInCar)
            return true;
        // Mom's playerInHidingSpot is shared by her single-player AI. Test the
        // local hiding volume even if her target is currently somebody else.
        if (sewerHides == null || !hero.character || !hero.character.enabled) return false;
        var bounds = hero.character.bounds;
        foreach (var zone in sewerHides)
            if (zone && zone.enabled && zone.gameObject.activeInHierarchy && zone.bounds.Intersects(bounds))
                return true;
        return false;
    }

    void InitializeEnemies()
    {
        hideBed = U.FindObjectOfType<bedButton>(true);
        hideBed2 = U.FindObjectOfType<bedButton2>(true);
        hideBed3 = U.FindObjectOfType<bedButton3>(true);
        hideCoffin = U.FindObjectOfType<coffinButton>(true);
        hideBackyard = U.FindObjectOfType<coffinButtonBackyard>(true);
        if (hideCoffin && hideCoffin.inCoffin)
        { var t = hideCoffin.inCoffin.transform; atticCoffin = t.position; intoAttic = -t.forward; }
        if (hideBackyard && hideBackyard.inCoffin)
        { var t = hideBackyard.inCoffin.transform; yardCoffin = t.position; intoYard = -t.forward; }
        mother = U.FindObjectOfType<MomSpiderHead>(true);
        if (mother && room.State.NoSewerSpider)
        {
            foreach (var t in U.FindObjectsOfType<startMomSpiderTrigger>(true)) DeactivateSensor(t);
            foreach (var t in U.FindObjectsOfType<startMomSpiderTrigger2>(true)) DeactivateSensor(t);
            mother.playerCaught = false;
            mother.enabled = false;
            mother.gameObject.SetActive(false);
        }
        else if (mother && mother.spiderMomEye)
        {
            sewerHides = U.FindObjectsOfType<hidingSpotTrigger>(true)
                .Select(t => t.GetComponent<Collider>()).Where(c => c).ToArray();
            bones[(int)Rig.Mother] = mother.spiderMomEye.parent;
            if (mother.animations)
            {
                bones[(int)Rig.MotherBody] = mother.animations.transform;
                var tilt = mother.animations.GetComponent<MomSpiderHeadTilt>();
                if (!room.Host && tilt) tilt.enabled = false;
            }
        }
        // Native BoneController runs after Animation. A second, local look-at
        // controller would otherwise turn every head towards the observer.
        motion.cullingType = AnimationCullingType.AlwaysAnimate;
        bones[(int)Rig.Head] = brain.grannyEye.parent;
        if (brain.grannyEye.parent) bones[(int)Rig.Neck] = brain.grannyEye.parent.parent;
        for (int i = 0; i < bones.Length; i++)
            if (bones[i]) rigRotation[i] = ReadRig(i, bones[i]);
        if (!room.Host)
        {
            DisableLook(brain.boneController);
            if (mother) DisableLook(mother.boneController);
        }
        atticSpider = U.FindObjectOfType<spiderControll>(true);
        if (!atticSpider) return;
        atticMotion = atticSpider.spider2AnimHolder;
        if (atticMotion) atticMotion.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        if (!room.Host)
        {
            atticSpider.enabled = false;
            // Unity can still deliver trigger events to a disabled component.
            // Disable the corresponding player contact volumes as well.
            atticContacts = new[] { atticSpider.playerCollider, atticSpider.inactivateSpiderTrigger,
                atticSpider.spiderTrigger2, atticSpider.leavetrigger }.Where(go => go)
                .SelectMany(go => go.GetComponents<Collider>().ToArray()).ToArray();
            foreach (var contact in atticContacts) if (contact) contact.enabled = false;
        }
    }

    static void DisableLook(GameObject owner)
    {
        var controller = owner ? owner.GetComponent<BoneController>() : null;
        if (controller) controller.enabled = false;
    }

    static void DeactivateSensor(MonoBehaviour sensor)
    {
        sensor.enabled = false;
        foreach (var trigger in sensor.GetComponents<Collider>()) if (trigger.isTrigger) trigger.enabled = false;
    }

    void ResetRig()
    {
        if (rigDay == day) return;
        rigDay = day;
        Array.Clear(rigValid);
        movedAttic = newAtticClip = false;
        nextRig = 0;
    }

    void ReceiveEnemy(Change change, int source)
    {
        if (room.Host || source != 0 || change.Op != Op.EnemyRig || change.Id >> 8 != day || Dark) return;
        int part = (int)(change.Id & 255);
        if (part >= (int)Rig.Count) return;
        var pose = change.Data;
        if (part == (int)Rig.AtticClip)
        {
            if (pose.Flags != 1 || pose.X < 0 || pose.X > 1 || pose.Y < 0 || pose.Y > 16 || pose.Held > uint.MaxValue) return;
        }
        else if (part == (int)Rig.Attic)
        {
            if (pose.Flags > 3) return;
        }
        else if (!bones[part] || pose.Flags != 1) return;
        ResetRig();
        if (!rigValid[part] && part < bones.Length) rigRotation[part] = Rotation(pose);
        rigSamples[part] = pose;
        rigValid[part] = true;
        if (part == (int)Rig.AtticClip) newAtticClip = true;
    }

    void SyncEnemies(Frame f)
    {
        ResetRig();
        if (room.State.NoSewerSpider && mother && mother.gameObject.activeSelf)
            mother.gameObject.SetActive(false);
        if (room.Host && attackVictim >= 0 && !end.enDayStart && !requested)
        {
            players.MoveReplicas(f with { Out = down }, room.Snapshot(), attackVictim);
            if (reaction == Hit.None && !observing) players.ClearProxyImpact(attackVictim);
        }
        if (room.Host || Dark || f.Day != day) return;
        if (f.Enemy.Ready && (f.Enemy.Flags & 2) != 0 && f.Clip > 0 && f.Clip <= clips.Length &&
            motion.gameObject.activeInHierarchy)
        {
            if (!motion.enabled) motion.enabled = true;
            var stateClip = clips[f.Clip - 1];
            if (stateClip && !motion.IsPlaying(stateClip.name))
            {
                motion.Play(stateClip.name);
                stateClip.normalizedTime = f.ClipTime;
            }
            // She changes pace without changing the clip. Old steps under a new pace look like sliding.
            if (stateClip) stateClip.speed = f.ClipSpeed;
        }
        if (!atticSpider) return;
        if (atticSpider.enabled) atticSpider.enabled = false;
        foreach (var contact in atticContacts) if (contact && contact.enabled) contact.enabled = false;
        if (!rigValid[(int)Rig.Attic]) return;
        var pose = rigSamples[(int)Rig.Attic];
        var root = atticSpider.transform;
        if (root.gameObject.activeSelf != pose.Ready) root.gameObject.SetActive(pose.Ready);
        if (!pose.Ready)
        {
            movedAttic = newAtticClip = false;
            return;
        }
        float k = !movedAttic || Dist(root.position, Vec(pose)) > 6 ? 1 : 1 - Mathf.Exp(-20 * Time.unscaledDeltaTime);
        root.SetPositionAndRotation(Vector3.Lerp(root.position, Vec(pose), k),
            Quaternion.Slerp(root.rotation, Rotation(pose), k));
        movedAttic = true;
        if (!atticMotion) return;
        bool visible = (pose.Flags & 2) != 0;
        if (atticMotion.transform != root && atticMotion.gameObject.activeSelf != visible)
            atticMotion.gameObject.SetActive(visible);
        if (!visible || !newAtticClip || !atticMotion.isActiveAndEnabled || !atticMotion.isInitialized) return;
        newAtticClip = false;
        var clip = rigSamples[(int)Rig.AtticClip];
        int hash = unchecked((int)clip.Held);
        if (hash == 0 || !atticMotion.HasState(0, hash)) return;
        var state = atticMotion.GetCurrentAnimatorStateInfo(0);
        if (state.fullPathHash != hash || Math.Abs(Mathf.DeltaAngle(state.normalizedTime * 360, clip.X * 360)) > 40)
            atticMotion.Play(hash, 0, clip.X);
        atticMotion.speed = clip.Y;
    }

    static Quaternion Rotation(Pose p) => Quaternion.Euler(p.ViewPitch, p.Yaw, p.ViewRoll);
    static Pose PartPose(Vector3 pos, Vector3 angles, byte flags) =>
        new(pos.x, pos.y, pos.z, Degrees(angles.y), flags)
        {
            ViewPitch = Degrees(angles.x), ViewRoll = Degrees(angles.z)
        };

    void SendPart(Rig rig, Pose data)
    {
        int part = (int)rig;
        if (rigValid[part] && rigSamples[part] == data) return;
        rigValid[part] = true;
        rigSamples[part] = data;
        room.Send(new Change(Op.EnemyRig, ((uint)day << 8) | (uint)part, data));
    }

    void SampleAttic()
    {
        if (!atticSpider || !atticSpider.gameObject.activeInHierarchy)
        {
            SendPart(Rig.Attic, default);
            rigValid[(int)Rig.AtticClip] = false;
            return;
        }
        var t = atticSpider.transform;
        var pos = t.position;
        if (!(Math.Abs(pos.x) <= 160 && Math.Abs(pos.y) <= 120 && Math.Abs(pos.z) <= 160))
        {
            SendPart(Rig.Attic, default);
            return;
        }
        bool visible = atticMotion && atticMotion.gameObject.activeSelf;
        SendPart(Rig.Attic, PartPose(pos, t.eulerAngles, (byte)(visible ? 3 : 1)));
        if (!visible || !atticMotion.isActiveAndEnabled || !atticMotion.isInitialized) return;
        var state = atticMotion.IsInTransition(0) ? atticMotion.GetNextAnimatorStateInfo(0) :
            atticMotion.GetCurrentAnimatorStateInfo(0);
        int hash = state.fullPathHash;
        if (hash == 0 || !float.IsFinite(state.normalizedTime) || !float.IsFinite(atticMotion.speed)) return;
        float phase = state.loop ? Mathf.Repeat(state.normalizedTime, 1) : Mathf.Clamp01(state.normalizedTime);
        // Preserve all 32 hash bits without treating them as an untrusted float.
        SendPart(Rig.AtticClip, new Pose(phase, Mathf.Clamp(atticMotion.speed, 0, 16), 0, 0, 1)
            { Held = unchecked((uint)hash) });
    }

    // Carry the final head and neck orientation relative to Granny's root.
    // Local bone angles alone lose twist contributed by the animated spine.
    Quaternion ReadRig(int part, Transform bone) => part <= (int)Rig.Head
        ? Quaternion.Inverse(brain.transform.rotation) * bone.rotation : bone.localRotation;

    internal void LateEnemies(Frame f)
    {
        if (house == null || f.Stage != Phase.Play || Dark || f.Day != day) return;
        ResetRig();
        if (room.Host)
        {
            if (Now < nextRig) return;
            nextRig = Now + .04f;
            if (Now >= rigRefresh)
            {
                // Late joiners also need stationary bones and the current spider pose.
                Array.Clear(rigValid);
                rigRefresh = Now + 1f;
            }
            for (int i = 0; i < bones.Length; i++)
            {
                var t = bones[i];
                if (!t || !t.gameObject.activeInHierarchy) continue;
                var rotation = ReadRig(i,t);
                if (rigValid[i] && Quaternion.Angle(rotation, Rotation(rigSamples[i])) < .25f) continue;
                SendPart((Rig)i, PartPose(Vector3.zero, rotation.eulerAngles, 1));
            }
            SampleAttic();
            return;
        }
        for (int i = 0; i < bones.Length; i++)
        {
            var t = bones[i];
            if (!t || !rigValid[i] || !t.gameObject.activeInHierarchy) continue;
            // Clamp the interpolation factor so low-FPS clients don't overshoot.
            float k = Mathf.Min(1f, 28 * Time.unscaledDeltaTime);
            rigRotation[i] = Quaternion.Slerp(rigRotation[i], Rotation(rigSamples[i]), k);
            if (i <= (int)Rig.Head) t.rotation = brain.transform.rotation * rigRotation[i];
            else t.localRotation = rigRotation[i];
        }
    }
}
