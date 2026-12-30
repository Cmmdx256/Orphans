using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

// Things the single-player game settles on the one computer it runs on and tells nobody about.
internal sealed partial class House
{
    sealed class Lid
    {
        public moveTunnellock Native;
        public Collider Body;
        public bool Lifted => !Native || Native.LockMoved;
    }

    readonly List<Lid> lids = new();
    readonly HashSet<int> reveals = new();
    explode[] cans = Array.Empty<explode>();
    Collider[] ownBodies = Array.Empty<Collider>();
    DeliverShotgunParts bench;
    bool assembled;
    static bool echo;

    // What a player uncovers rather than what the day puts out: the finished shotgun and the
    // crossbow in its locker. A guest may show them; everything else that can be picked up is
    // laid out by the host alone.
    void FindReveals()
    {
        bench = U.FindObjectOfType<DeliverShotgunParts>(true);
        assembled = Complete;
        var hands = U.FindObjectOfType<PickUp>(true);
        foreach (var o in new[] { bench ? bench.Shotgun : null, hands ? hands.CrossBowLocker : null })
            if (o) reveals.Add(o.GetInstanceID());
    }

    bool Complete => bench && bench.shotgunPart1 && bench.shotgunPart2 && bench.shotgunPart3;

    void RegisterShared()
    {
        ownBodies = player.GetComponentsInChildren<Collider>(true).Where(c => !c.isTrigger).ToArray();
        foreach (var native in U.FindObjectsOfType<moveTunnellock>(true))
        {
            var lid = new Lid { Native = native, Body = native.GetComponent<Collider>() };
            lids.Add(lid);
            Bind("lid:" + Path(native.transform), Op.Flag, () => lid.Lifted, open => { if (open) Lift(lid); });
        }
        // The bolt of the door that the remote control opens.
        Flags<UseRemote>("doorLockOpen doorLockClosed doorLockCollider", true);
        foreach (var remote in U.FindObjectsOfType<UseRemote>(true))
            Bind("remote:" + Path(remote.transform), Op.Flag, () => remote && remote.doorUnlocked, open =>
            {
                if (!remote) return;
                remote.doorUnlocked = open;
                var lamp = open && remote.lamp ? remote.lamp.GetComponent<Renderer>() : null;
                if (lamp) lamp.material.SetColor("_Color", Color.green);
            });
        // One of the two coffins in the cellar blows up and the other holds something. Every
        // computer rolls its own dice for that, and for where the number on the wall hangs.
        var coffins = U.FindObjectOfType<CoffinsController>(true);
        if (coffins)
        {
            int Read() => coffins ? Math.Clamp((int)coffins.randomNR, 0, 3) * 16 + Math.Clamp((int)coffins.randomPlace, 0, 15) : 0;
            values.TryAdd(Key("coffins"), new Value
            {
                Read = Read, Set = n => LayCoffins(coffins, n / 16, n % 16), Last = Read(), Limit = 63,
                Kind = Op.Counter, InitialOnly = !room.Host
            });
        }
        cans = U.FindObjectsOfType<explode>(true).Where(c => c && c.gameObject.scene.IsValid()).ToArray();
        Bind("boom:gascan", Op.Flag, () => Cans().Any(Burning), on => { if (on) Blow(); });
        Bind("sprung:freezetrap", Op.Flag, () => LooseTrap() is { } trap && trap.gameObject.tag == "Untagged",
            on => { if (on && LooseTrap() is { } trap && trap.gameObject.tag != "Untagged") Spring(trap); });
    }

    // The lid at the garden end of the tunnel swings away for whoever pushes against it, once.
    void Lift(Lid lid)
    {
        if (lid.Lifted) return;
        lid.Native.LockMoved = true;
        var o = lid.Native.gameObject;
        if (!synced)
        {
            o.SetActive(false);
            U.Destroy(o);
            return;
        }
        var motion = o.GetComponent<Animation>();
        if (motion) motion.Play("TunnelLock");
        U.Destroy(o, 20);
    }

    static void LayCoffins(CoffinsController c, int which, int place)
    {
        if (!c || which is < 1 or > 2 || place is < 1 or > 10) return;
        c.randomNR = which;
        c.randomPlace = place;
        c.BombCoff1 = which == 1;
        c.BombCoff2 = which == 2;
        var number = which == 1 ? c.tavla_2 : c.tavla_1;
        var other = which == 1 ? c.tavla_1 : c.tavla_2;
        var wall = new[] { c.place_1, c.place_2, c.place_3, c.place_4, c.place_5, c.place_6, c.place_7, c.place_8, c.place_9, c.place_10 }[place - 1];
        if (other) other.SetActive(false);
        if (number) number.SetActive(true);
        Put(number, wall);
        Put(c.Obj_PL1, which == 1 ? c.ObjCoff2_PL1 : c.ObjCoff1_PL1);
        Put(c.Obj_PL2, which == 1 ? c.ObjCoff2_PL2 : c.ObjCoff1_PL2);
        Put(c.Obj_PL3, which == 1 ? c.ObjCoff2_PL3 : c.ObjCoff1_PL3);
        Put(c.Obj_PL4, which == 1 ? c.ObjCoff2_PL4 : c.ObjCoff1_PL4);
        Put(c.Obj_PL5, which == 1 ? c.ObjCoff2_PL5 : c.ObjCoff1_PL5);
        static void Put(GameObject o, Transform at)
        {
            if (o && at) o.transform.SetPositionAndRotation(at.position, at.rotation);
        }
    }

    IEnumerable<explode> Cans()
    {
        foreach (var can in cans) if (can) yield return can;
        if (items.TryGetValue(Key("item:gascan"), out var it) && it.Loose && it.Loose.GetComponent<explode>() is { } loose && loose) yield return loose;
    }

    static bool Burning(explode can) => can && can.explosion && can.explosion.activeSelf;

    void Blow()
    {
        foreach (var can in Cans())
        {
            if (!can.gameObject.activeInHierarchy || Burning(can)) continue;
            echo = true;
            try { can.explodeNow(); }
            finally { echo = false; }
            return;
        }
    }

    freezeTrap LooseTrap()
    {
        var trap = items.TryGetValue(Key("item:freezetrap"), out var it) && it.Loose ? it.Loose.GetComponent<freezeTrap>() : null;
        return trap ? trap : null;
    }

    // Closed by somebody else: the trap shows it here and freezes nobody a second time.
    internal static void Spring(freezeTrap trap, bool here = false)
    {
        if (here)
        {
            if (trap.GetComponent<Rigidbody>() is { } body && body) body.isKinematic = true;
            if (trap.GetComponent<AudioSource>() is { } voice && voice && trap.freezeSound) voice.PlayOneShot(trap.freezeSound);
        }
        trap.gameObject.tag = "Untagged";
        trap.trapActivated = false;
        if (trap.steam) trap.steam.enableEmission = true;
        if (trap.rend) trap.rend.material.mainTexture = trap.red;
        trap.StartCoroutine(trap.timer());
    }

    // The three parts can come from three players, two of them in the same moment. The game only
    // looks for the finished gun while it takes a part out of the hand of its own player.
    void SettleShared()
    {
        foreach (var lid in lids)
            if (lid.Native && lid.Native.LockMoved && lid.Body && lid.Body.enabled)
                foreach (var body in ownBodies)
                    if (body && body.enabled && body.gameObject.activeInHierarchy)
                        Physics.IgnoreCollision(lid.Body, body);
        if (!room.Host || assembled || !Complete) return;
        assembled = true;
        if (bench.Shotgun) bench.Shotgun.SetActive(true);
        if (bench.moreAmmo) bench.moreAmmo.SetActive(true);
        foreach (var part in new[] { bench.shotgunPart1Table, bench.shotgunPart2Table, bench.shotgunPart3Table })
            if (part) part.SetActive(false);
    }

    static void PatchShared(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(explode), nameof(explode.explodeNow)),
            postfix: new HarmonyMethod(typeof(House), nameof(AfterBlast)));
        foreach (var type in new[] { typeof(explodeTrigger), typeof(explodeTriggerChristmas), typeof(freezeTrap) })
            harmony.Patch(AccessTools.Method(type, "OnTriggerEnter"),
                prefix: new HarmonyMethod(typeof(House), nameof(BeforeEffect)));
    }

    // Sent at once: the one who shot the can may be lying beside it.
    static void AfterBlast()
    {
        var h = PlayingHouse;
        if (h == null || echo || !h.synced) return;
        uint id = Key("boom:gascan");
        if (!h.switches.TryGetValue(id, out var b) || b.Last) return;
        b.Last = true;
        if (h.room.Host || h.room.State.Alive(h.room.Slot)) h.room.Send(Bit(b.Kind, id, true));
    }

    // Blasts and the freezing trap reach for the one player they know. The bodies that stand in for
    // the guests are answered on the guests' own computers, and she and the others on the host's.
    static bool BeforeEffect(Collider __0)
    {
        var h = PlayingHouse;
        if (h == null || !__0) return true;
        if (__0.transform.root.name == "OrphansGuest") return false;
        return h.room.Host || !(__0.CompareTag("granny") || __0.CompareTag("spiderMom") || __0.CompareTag("Santa"));
    }
}
