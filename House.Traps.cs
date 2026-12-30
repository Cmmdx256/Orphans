using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class House
{
    sealed class Trap
    {
        public BearTrap Native;
        public Collider[] Shapes;
        public Collider[] Arming;
        public bool Organic, Announced, PendingRemoval;
        public int Victim = -1;
        public Pose Last;
        public float Refresh;
    }
    readonly Dictionary<uint, Trap> traps = new();
    readonly List<uint> expired = new();
    uint nextTrapId;
    float scanTraps;
    EnemyAIGranny trapSource;
    seeBearTrap trapRay;
    removeBeartrap trapButton;

    static bool BeforeTrap(BearTrap __instance, Collider __0)
    {
        var h = PlayingHouse;
        if (h == null || !__0) return true;
        if (__0.transform.root.name == "OrphansGuest") return false;
        if (!__0.transform.IsChildOf(h.player)) return true;
        if (!h.room.State.Alive(h.room.Slot) || __instance.playerStuck) return false;
        foreach (var trap in h.traps.Values)
            if (trap.Native == __instance && trap.Victim >= 0 && trap.Victim != h.room.Slot) return false;
        return true;
    }

    static Trap NewTrap(BearTrap native) => new()
    {
        Native = native, Shapes = native.GetComponents<Collider>(),
        Organic = native.GetComponent<organicBeartrap>()
    };

    void InitTraps()
    {
        trapSource = U.FindObjectsOfType<EnemyAIGranny>(true).FirstOrDefault();
        trapRay = player.GetComponentsInChildren<seeBearTrap>(true).FirstOrDefault();
        trapButton = U.FindObjectsOfType<removeBeartrap>(true).FirstOrDefault();
    }

    void SendTraps(float now)
    {
        if (room.Host && now >= scanTraps)
        {
            scanTraps = now + .35f;
            foreach (var native in U.FindObjectsOfType<BearTrap>())
            {
                if (!native || !native.name.EndsWith("(Clone)", System.StringComparison.Ordinal) ||
                    traps.Values.Any(t => t.Native == native)) continue;
                traps.Add(++nextTrapId, NewTrap(native));
            }
        }
        foreach (var (id, t) in traps)
        {
            var trap = t.Native;
            if (!trap || !trap.gameObject.activeInHierarchy)
            {
                if (!t.PendingRemoval && (room.Host || room.State.Alive(room.Slot)))
                    room.Send(new Change(Op.Trap, id));
                t.PendingRemoval = true;
                if (room.Host) expired.Add(id);
                continue;
            }
            if (room.Host)
            {
                foreach (var c in t.Shapes) if (c && c.enabled) NativePlayers.IgnoreGuests(c);
                if (t.Victim >= 0 && !room.State.Alive(t.Victim)) t.Victim = -1;
            }
            if (t.Arming != null && trap.player && trap.gameController)
            {
                foreach (var shape in t.Arming) if (shape) shape.enabled = true;
                t.Arming = null;
            }
            if (trap.playerStuck && room.State.Alive(room.Slot))
            {
                // A remote kill must never leave either native release control
                // blocked on the surviving player's client.
                if (trapRay && trapRay.playerTaken) trapRay.playerTaken = false;
                if (trapButton && trapButton.playerTaken) trapButton.playerTaken = false;
                if (t.Victim < 0)
                {
                    t.Victim = room.Slot;
                    if (!room.Host) room.Send(Bit(Op.Trap, id, true));
                }
            }
            if (!room.Host) continue;
            if (trap.beartrapShot && !t.PendingRemoval)
            {
                room.Send(new Change(Op.Trap, id));
                t.PendingRemoval = true;
            }
            if (t.PendingRemoval || !InBounds(trap.transform.position)) continue;
            var p = WorldPose(trap.transform.position, trap.transform.rotation, (byte)(t.Organic ? 3 : 1))
                with { HeadHeight = (byte)(t.Victim + 1) };
            if (t.Announced && !Moved(t.Last, p) && now < t.Refresh) continue;
            t.Last = p; t.Announced = true; t.Refresh = now + 3;
            room.Send(new Change(Op.Trap, id, p));
        }
        foreach (var id in expired) traps.Remove(id);
        expired.Clear();
    }

    static void RemoveTrap(Trap trap)
    {
        if (!trap.Native) return;
        if (trap.Native.playerStuck) trap.Native.beartrapDestroyed();
        if (trap.Native) U.Destroy(trap.Native.gameObject);
    }

    void ReadTrap(int source, Change change)
    {
        var p = change.Data;
        traps.TryGetValue(change.Id, out var t);
        if (room.Host)
        {
            // Only the host creates traps. A guest may step on or disarm an
            // existing trap in reach. Never run a guest's grab on the host.
            if (t == null || !t.Native || t.PendingRemoval || p.Flags > 1 ||
                !Nearby(source, t.Native.transform.position, 6) || t.Victim >= 0 && source != t.Victim) return;
            if (!p.Ready)
            {
                RemoveTrap(t);
                room.Send(new Change(Op.Trap, change.Id));
                traps.Remove(change.Id);
                return;
            }
            if (t.Victim == source) return;
            t.Victim = source;
            t.Refresh = 0;
            Spring(t);
            return;
        }
        if (source != 0 || p.HeadHeight > Frame.MaxPlayers || p.Flags is not (0 or 1 or 3)) return;
        if (!p.Ready)
        {
            if (t != null) RemoveTrap(t);
            traps.Remove(change.Id);
            return;
        }
        if (t == null || !t.Native)
        {
            if (!trapSource || traps.Count >= 128) return;
            var prefab = p.Hidden ? trapSource.bearTrapOrganic : trapSource.bearTrap;
            if (!prefab) return;
            var clone = U.Instantiate(prefab, Point(p), Rotation(p));
            var native = clone.GetComponent<BearTrap>();
            if (!native) { U.Destroy(clone); return; }
            traps[change.Id] = t = NewTrap(native);
            // A replica may spawn directly under a player. Do not enter the
            // native trigger until Start has resolved the local Player.
            t.Arming = t.Shapes.Where(c => c && c.enabled && c.isTrigger).ToArray();
            foreach (var shape in t.Arming) shape.enabled = false;
        }
        if (!t.Native.playerStuck) t.Native.transform.SetPositionAndRotation(Point(p), Rotation(p));
        int victim = p.HeadHeight - 1;
        if (victim >= 0 && victim != room.Slot && t.Victim != victim) Spring(t);
        if (!t.Native.playerStuck || victim >= 0) t.Victim = victim;
    }

    static void Spring(Trap trap)
    {
        var motion = trap.Native.GetComponent<Animation>();
        if (motion && motion.GetClip("Beartrap")) motion.Play("Beartrap");
    }
}
