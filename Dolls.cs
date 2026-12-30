using System;
using System.Linq;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class Game
{
    // Native ragdolls are separate scene objects, outside animationHolder.
    // Keep physics, damage and despawn decisions on the host.
    GameObject doll;
    Transform[] dollParts;
    readonly Pose[] dollPoses = new Pose[32];
    readonly bool[] sampleReady = new bool[32];
    int dollKind;
    float nextDoll, dollRefresh;
    Transform DollPrefab(int kind) => kind switch
    {
        1 => brain.grannyRagdoll,
        2 => brain.grannyForceRagdoll,
        3 => brain.grannyFreezedoll,
        _ => null
    };

    static Transform[] Parts(GameObject root) => new[] { root.transform }.Concat(
        root.GetComponentsInChildren<Rigidbody>(true).Where(body => body && body.transform != root.transform)
            .Select(body => body.transform)).Take(31).ToArray();

    void ClearDoll()
    {
        if (doll && !room.Host) { doll.SetActive(false); U.Destroy(doll); }
        doll = null;
        dollParts = null;
        dollKind = 0;
        Array.Clear(sampleReady, 0, sampleReady.Length);
    }

    void SyncDoll()
    {
        if (!room.Host)
        {
            if (!doll || dollParts == null) return;
            float k = 1 - Mathf.Exp(-24 * Time.unscaledDeltaTime);
            for (int i = 0; i < dollParts.Length; i++)
            {
                if (!sampleReady[i] || !dollParts[i]) continue;
                var t = dollParts[i];
                var p = dollPoses[i];
                t.SetPositionAndRotation(Vector3.Lerp(t.position, Vec(p), k),
                    Quaternion.Slerp(t.rotation, EyeDirection(p), k));
            }
            return;
        }
        if (Now < nextDoll) return;
        nextDoll = Now + .08f;
        if (dollKind != 0 && (!doll || !doll.activeInHierarchy || brain.animationHolder.activeInHierarchy))
        {
            room.Send(new Change(Op.Doll, (uint)(day << 8)));
            ClearDoll();
        }
        if (!doll)
        {
            if (brain.animationHolder.activeInHierarchy || Dark) return;
            for (int kind = 1; kind <= 3; kind++)
            {
                var prefab = DollPrefab(kind);
                if (!prefab) continue;
                var found = GameObject.Find(prefab.name + "(Clone)");
                if (!found) continue;
                doll = found;
                dollKind = kind;
                dollParts = Parts(doll);
                break;
            }
        }
        if (!doll) return;
        // A body that lies still would never reach someone who joins later.
        if (Now >= dollRefresh)
        {
            Array.Clear(sampleReady, 0, sampleReady.Length);
            dollRefresh = Now + 1.5f;
        }
        for (int i = 0; i < dollParts.Length; i++)
        {
            var t = dollParts[i];
            if (!t) continue;
            var p = t.position;
            if (!(Math.Abs(p.x) <= 160 && Math.Abs(p.y) <= 120 && Math.Abs(p.z) <= 160)) continue;
            var a = t.eulerAngles;
            var sample = new Pose(p.x, p.y, p.z, 0, 0)
                { FieldOfView = 1, ViewPitch = Degrees(a.x), ViewYaw = Degrees(a.y), ViewRoll = Degrees(a.z) };
            if (sampleReady[i] && (Vec(dollPoses[i]) - p).sqrMagnitude < .00001f &&
                Quaternion.Angle(EyeDirection(dollPoses[i]), t.rotation) < .3f) continue;
            dollPoses[i] = sample;
            sampleReady[i] = true;
            room.Send(new Change(Op.Doll, (uint)((day << 8) | (dollKind << 5) | i), sample));
        }
    }

    void ReceiveDoll(Change e)
    {
        if (room.Host || (e.Id >> 8) != day || (e.Id & 128) != 0) return;
        int kind = (int)(e.Id >> 5) & 3, index = (int)e.Id & 31;
        if (kind == 0) { ClearDoll(); return; }
        if (index == 0 && dollKind != kind)
        {
            var prefab = DollPrefab(kind);
            if (!prefab) return;
            ClearDoll();
            var root = U.Instantiate(prefab, Vec(e.Data), EyeDirection(e.Data));
            doll = root.gameObject;
            dollKind = kind;
            dollParts = Parts(doll);
            foreach (var c in root.GetComponentsInChildren<Collider>(true)) if (c) c.enabled = false;
            foreach (var c in root.GetComponentsInChildren<MonoBehaviour>(true))
                if (c && (c.GetIl2CppType().Name is "adForceToBody" or "RagdollFade" or "RagdollShotFade"))
                    c.enabled = false;
            foreach (var body in root.GetComponentsInChildren<Rigidbody>(true))
                if (body) { body.isKinematic = true; body.detectCollisions = false; }
        }
        if (!doll || dollKind != kind || index >= dollParts.Length || !dollParts[index]) return;
        if (!sampleReady[index]) dollParts[index].SetPositionAndRotation(Vec(e.Data), EyeDirection(e.Data));
        sampleReady[index] = true;
        dollPoses[index] = e.Data;
    }
}
