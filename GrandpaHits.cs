using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Hero = UnityStandardAssets.Characters.FirstPerson.FirstPersonController_Egen;
using U = UnityEngine.Object;

namespace Orphans;

// What hits him. Every computer watches its own shots, arrows and spray; the car only the host. The host,
// or the game for one player, lets him feel it, a guest asks the host.
internal sealed class GrandpaHits : IDisposable
{
    const float Cadence = .28f, PlaceReach = 5, ShotReach = 65, SprayReach = 8;

    readonly Grandpa him;
    readonly GrandpaRifle rifle;
    readonly Room room;
    readonly House house;
    readonly Hero hero;
    readonly GameObject spray;
    readonly Collider[] bumpers;
    readonly bool[] bumped;
    // What the house does when she steps into it and he should set off as well: rats run, the planks in the attic
    // give way, the prison is opened and closed.
    readonly List<Step> steps = new();
    sealed class Step
    {
        public Collider Zone;
        public Action<Collider> Enter;
        public bool In;
    }
    readonly Collider hers;
    // Every blast and every cloud of frost there is or has been in this scene.
    static readonly List<(MonoBehaviour What, Collider Zone)> dangers = new();
    readonly HashSet<int> felt = new();
    float nextSteps;
    readonly float[] next = new float[Frame.MaxPlayers];
    sealed class Flight
    {
        public arrowHit Arrow;
        public Rigidbody Body;
        public Vector3 Last;
        public float Until;
    }
    readonly List<Flight> flying = new();
    readonly List<(arrowHit Arrow, float At)> stuck = new();
    bool sprayed, failed;

    static GrandpaHits live;
    static bool patched;

    internal GrandpaHits(Grandpa him, GrandpaRifle rifle, Room room, House house, Hero hero)
    {
        this.him = him;
        this.rifle = rifle;
        this.room = room;
        this.house = house;
        this.hero = hero;
        var pepper = U.FindObjectsOfType<PepperSprayHit>(true).FirstOrDefault();
        spray = pepper ? pepper.gameObject : null;
        bumpers = U.FindObjectsOfType<carHitGranny>(true).Select(c => c.GetComponent<Collider>()).Where(c => c).ToArray();
        bumped = new bool[bumpers.Length];
        var brain = U.FindObjectOfType<EnemyAIGranny>(true);
        hers = brain ? brain.GetComponentsInChildren<Collider>(true).FirstOrDefault(c => c && c.CompareTag("granny")) : null;
        if (hers)
        {
            foreach (var z in U.FindObjectsOfType<ratBite>(true)) Add(z, z.OnTriggerEnter);
            foreach (var z in U.FindObjectsOfType<stopGranny>(true)) Add(z, z.OnTriggerEnter);
            foreach (var z in U.FindObjectsOfType<grannyClosePrisondoor>(true)) Add(z, z.OnTriggerEnter);
            foreach (var z in U.FindObjectsOfType<prisonDoorOpenClose>(true)) Add(z, z.OnTriggerEnter);
        }
        void Add(MonoBehaviour script, Action<Collider> enter)
        {
            foreach (var zone in script.GetComponents<Collider>())
                if (zone && zone.isTrigger) { steps.Add(new Step { Zone = zone, Enter = enter }); break; }
        }
        dangers.RemoveAll(d => !d.What || !d.Zone);
        Patch();
        live = this;
    }

    // Everything only while he stands there.
    bool Open => him != null && him.Visible && him.Motion is not (GrandpaMotion.Down or GrandpaMotion.Gone or GrandpaMotion.Frozen) && him.Body;
    static System.Numerics.Vector3 Spot(Vector3 v) => new(v.x, v.y, v.z);
    // Nothing of the house between.
    static bool Clear(Vector3 from, Vector3 to) => !Physics.Linecast(from, to, 1, QueryTriggerInteraction.Ignore);

    void Hit(GrandpaHurt how)
    {
        if (room == null) { him.Struck(how, 0); return; }
        if (room.Host)
        {
            int by = how == GrandpaHurt.Car && room.State.Driver < Frame.MaxPlayers ? room.State.Driver : room.Slot;
            him.Struck(how, by);
            return;
        }
        var at = him.Body.position;
        room.Send(new Change(Op.Grandpa, Grandpa.Id(room.State.Day, GrandpaWord.Strike), new Pose(
            CoopState.Within(at.x, 160), CoopState.Within(at.y, 120), CoopState.Within(at.z, 160), 0, (byte)how)));
    }

    // A guest's request. The sender may make it up, so only what the host can see counts.
    internal void Receive(int source, Pose p)
    {
        var f = room.State;
        var who = f.Players[source];
        var how = (GrandpaHurt)p.Flags;
        if (!who.Ready || who.Away || Time.time < next[source] || !Open) return;
        bool armed = how switch
        {
            GrandpaHurt.Gun => house.OwnsWeapon(source, "OldShotgunHand") || rifle.Armed(source),
            GrandpaHurt.Arrow => house.OwnsWeapon(source, "ArmborstHand"),
            GrandpaHurt.Pepper => house.OwnsWeapon(source, "PepperSprayHand"),
            _ => false
        };
        var body = him.Body.position;
        if (!armed || !(Vector3.Distance(new Vector3(p.X, p.Y, p.Z), body) <= PlaceReach) ||
            !(Vector3.Distance(new Vector3(who.X, who.Y, who.Z), body) <= (how == GrandpaHurt.Pepper ? SprayReach : ShotReach))) return;
        next[source] = Time.time + Cadence;
        him.Struck(how, source);
    }

    // A shot of the game's gun on this computer, along the ray the game has just used.
    internal void Shot(Transform eye)
    {
        if (!eye || !Open) return;
        var from = eye.position;
        float far = GrandpaReach.Ray(Spot(from), Spot(eye.forward), 100, Spot(him.Body.position));
        if (far < 0 || far > 0 && Physics.Raycast(from, eye.forward, far, 1, QueryTriggerInteraction.Ignore)) return;
        Hit(GrandpaHurt.Gun);
    }

    internal void Tick()
    {
        if (failed) return;
        try
        {
            Arrows();
            Spray();
            if (room != null && !room.Host) return;
            Car();
            Dangers();
            Steps();
        }
        catch (Exception e) { Stop(e); }
    }

    // The crossbow has just shot. Its arrow is the one that flies.
    void Loosed()
    {
        foreach (var arrow in U.FindObjectsOfType<arrowHit>())
        {
            if (!arrow || !arrow.enabled || flying.Any(f => f.Arrow == arrow)) continue;
            var body = arrow.GetComponent<Rigidbody>();
            if (!body || body.isKinematic || body.linearVelocity.sqrMagnitude < 9) continue;
            flying.Add(new Flight { Arrow = arrow, Body = body, Last = arrow.transform.position, Until = Time.time + 5 });
        }
    }

    void Arrows()
    {
        for (int i = flying.Count - 1; i >= 0; i--)
        {
            var flight = flying[i];
            if (!flight.Arrow || !flight.Arrow.enabled || !flight.Body || Time.time > flight.Until) { flying.RemoveAt(i); continue; }
            var at = flight.Arrow.transform.position;
            float far = Open ? GrandpaReach.Segment(Spot(flight.Last), Spot(at), Spot(him.Body.position)) : -1;
            if (far >= 0 && Clear(flight.Last, Vector3.MoveTowards(flight.Last, at, far)))
            {
                flying.RemoveAt(i);
                Stick(flight, Vector3.MoveTowards(flight.Last, at, far));
                Hit(GrandpaHurt.Arrow);
                continue;
            }
            flight.Last = at;
            if (flight.Body.isKinematic || flight.Body.linearVelocity.sqrMagnitude < 9) flying.RemoveAt(i);
        }
        // As on her: it stays in him for a moment and is then a dart to pick up again.
        for (int i = stuck.Count - 1; i >= 0; i--)
        {
            var (arrow, when) = stuck[i];
            if (arrow && Time.time < when) continue;
            stuck.RemoveAt(i);
            Dart(arrow);
        }
    }

    static void Dart(arrowHit arrow)
    {
        if (!arrow) return;
        var t = arrow.transform;
        if (arrow.arrow) U.Instantiate(arrow.arrow, t.position, t.rotation);
        U.Destroy(arrow.gameObject);
    }

    // No arrow stays in him over night.
    internal void NewDay()
    {
        foreach (var (arrow, _) in stuck) Dart(arrow);
        felt.Clear();
        Clear();
    }

    void Stick(Flight flight, Vector3 at)
    {
        flight.Arrow.enabled = false;
        flight.Body.isKinematic = true;
        foreach (var shape in flight.Arrow.GetComponentsInChildren<Collider>()) shape.enabled = false;
        flight.Arrow.transform.position = at;
        flight.Arrow.transform.SetParent(him.Body, true);
        stuck.Add((flight.Arrow, Time.time + 2));
    }

    void Spray()
    {
        if (!spray || !spray.activeInHierarchy) { sprayed = false; return; }
        var eye = rifle.Eye;
        if (sprayed || !eye || !Open) return;
        var feet = Spot(him.Body.position);
        var from = eye.position;
        if (!GrandpaReach.Sprayed(Spot(from), Spot(eye.forward), feet)) return;
        var point = GrandpaReach.SprayPoint(Spot(from), feet);
        if (!Clear(from, new Vector3(point.X, point.Y, point.Z))) return;
        // Once for each burst.
        sprayed = true;
        Hit(GrandpaHurt.Pepper);
    }

    // The game's own two zones that run her over, live only while the car drives.
    void Car()
    {
        for (int i = 0; i < bumpers.Length; i++)
        {
            var zone = bumpers[i];
            if (!zone || !zone.enabled || !zone.gameObject.activeInHierarchy) { bumped[i] = false; continue; }
            if (bumped[i] || !Open || !Touches(zone, him.Body.position)) continue;
            bumped[i] = true;
            Hit(GrandpaHurt.Car);
        }
    }

    // Blasts, the freezing trap and the snow out of a Christmas ball reach for her tag, and he has not got it.
    void Dangers()
    {
        for (int i = dangers.Count - 1; i >= 0; i--)
        {
            var (what, zone) = dangers[i];
            if (!what || !zone) { dangers.RemoveAt(i); continue; }
            if (!zone.enabled || !zone.gameObject.activeInHierarchy || !what.enabled) continue;
            int id = what.GetInstanceID();
            if (what.TryCast<freezeTrap>() is { } trap)
            {
                // Lying open on the floor, wherever a player threw it.
                if (!trap.trapActivated || !trap.CompareTag("freezetrap") || !Open || !Touches(zone, him.Body.position)) continue;
                House.Spring(trap, true);
                Hit(GrandpaHurt.Freeze);
                continue;
            }
            bool snow = what.TryCast<GrannyFreeze>() is not null;
            bool over = !snow && (what.TryCast<explodeTrigger>()?.grannyHit ?? what.TryCast<explodeTriggerChristmas>()?.grannyHit ?? false);
            if (over || felt.Contains(id) || !Open || !Touches(zone, him.Body.position)) continue;
            felt.Add(id);
            if (snow && what.TryCast<GrannyFreeze>() is { freezeSound: { } crack } cloud && cloud.GetComponent<AudioSource>() is { } voice && voice) voice.PlayOneShot(crack);
            Hit(snow ? GrandpaHurt.Freeze : GrandpaHurt.Blast);
        }
    }

    void Steps()
    {
        if (Time.time < nextSteps) return;
        nextSteps = Time.time + .1f;
        foreach (var step in steps)
        {
            if (!step.Zone || !hers) continue;
            bool now = Open && step.Zone.enabled && step.Zone.gameObject.activeInHierarchy && Touches(step.Zone, him.Body.position);
            if (now && !step.In)
                try { step.Enter(hers); }
                catch (Exception e)
                {
                    // One rat less must not keep the arrows from hitting him.
                    Plugin.Output.LogWarning("Something in the house does not notice Grandpa: " + e.Message);
                    step.Zone = null;
                }
            step.In = now;
        }
    }

    static void Danger(MonoBehaviour __instance)
    {
        if (!__instance) return;
        foreach (var zone in __instance.GetComponents<Collider>())
        {
            if (!zone || !zone.isTrigger || dangers.Any(d => d.Zone == zone)) continue;
            dangers.Add((__instance, zone));
            return;
        }
    }

    static bool Touches(Collider zone, Vector3 feet)
    {
        const float radius = GrandpaReach.Radius, top = GrandpaReach.Height - radius;
        for (int i = 0; i < 4; i++)
        {
            var at = feet + Vector3.up * (radius + (top - radius) * i / 3);
            if ((zone.ClosestPoint(at) - at).sqrMagnitude <= radius * radius) return true;
        }
        return false;
    }

    static void Patch()
    {
        if (patched) return;
        try
        {
            var harmony = new Harmony("orphans.grandpa.hits");
            foreach (var type in new[] { typeof(explodeTrigger), typeof(explodeTriggerChristmas), typeof(freezeTrap), typeof(GrannyFreeze) })
                harmony.Patch(AccessTools.Method(type, "Start"), prefix: new HarmonyMethod(typeof(GrandpaHits), nameof(Danger)));
            harmony.Patch(AccessTools.Method(typeof(ShootArrow), "Update"),
                prefix: new HarmonyMethod(typeof(GrandpaHits), nameof(BeforeBow)),
                postfix: new HarmonyMethod(typeof(GrandpaHits), nameof(AfterBow)));
            patched = true;
        }
        catch (Exception e) { Plugin.Output.LogWarning("Arrows cannot hit Grandpa: " + e); }
    }

    static void BeforeBow(ShootArrow __instance, out bool __state) =>
        __state = live != null && !live.failed && __instance.laddad && __instance.laddad.activeSelf;

    static void AfterBow(ShootArrow __instance, bool __state)
    {
        var hits = live;
        if (!__state || hits == null || !__instance.laddad || __instance.laddad.activeSelf) return;
        try { hits.Loosed(); }
        catch (Exception e) { hits.Stop(e); }
    }

    void Clear()
    {
        flying.Clear();
        stuck.Clear();
        sprayed = false;
    }

    void Stop(Exception e)
    {
        failed = true;
        Plugin.Output.LogWarning("Arrows, spray and car no longer hit Grandpa this round. " + e);
        Clear();
    }

    public void Dispose()
    {
        if (live == this) live = null;
        Clear();
    }
}
