using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class House
{
    sealed class Sensor
    {
        public Func<float> Read;
        public Action<Collider> Enter;
        public Collider Area, Contact;
        public ParticleTrigger Cauldron;
        public float Previous;
    }

    readonly Dictionary<uint, Sensor> sensors = new();
    void RegisterSensors()
    {
        var floor = player.GetComponentsInChildren<Collider>(true).FirstOrDefault(c => c.name == "CheckResetFloor");
        void Register(Component obj, Func<float> signal, Action<Collider> action, Collider contact)
        {
            var collider = obj.GetComponent<Collider>();
            if (!collider || !contact) return;
            sensors.TryAdd(Key("trigger:" + Path(obj.transform)), new Sensor
                { Area = collider, Contact = contact, Read = signal, Enter = action, Previous = signal() });
        }
        if (!room.State.NoSewerSpider)
        {
            foreach (var t in U.FindObjectsOfType<startMomSpiderTrigger>(true))
                Register(t, () => Inside(t, floor), _ => WakeSpider(t.momSpider), floor);
            foreach (var t in U.FindObjectsOfType<startMomSpiderTrigger2>(true))
                Register(t, () => Inside(t, floor), _ => WakeSpider(t.momSpider), floor);
            // The way down wakes her too, long before anybody stands in front of her.
            foreach (var t in U.FindObjectsOfType<changeMusicSpidercellar>(true))
                Register(t, () => Inside(t, floor), _ => WakeSpider(t.momSpider), floor);
        }
        foreach (var t in U.FindObjectsOfType<momStartCrawl>(true))
            Register(t, () => Live(t.momCrawl) ? 1 : 0, t.OnTriggerEnter, floor);
        foreach (var t in U.FindObjectsOfType<skullTrigger>(true))
            Register(t, () => t && t.skullFallen ? 1 : 0, t.OnTriggerEnter, floor);
        foreach (var t in U.FindObjectsOfType<ParticleTrigger>(true))
        {
            if (t.targetTag == "deadrat")
            {
                var area = t.GetComponent<Collider>();
                if (area) sensors.TryAdd(Key("pot:" + Path(t.transform)), new Sensor
                {
                    Area = area, Cauldron = t, Previous = t.isTriggered ? 1 : 0,
                    Read = () => t && t.isTriggered ? 1 : 0
                });
                continue;
            }
            var contact = player.GetComponentsInChildren<Collider>(true)
                .FirstOrDefault(c => c.gameObject.tag == t.targetTag);
            Register(t, () => t && t.isTriggered ? 1 : 0, t.OnTriggerEnter, contact);
        }
        foreach (var t in U.FindObjectsOfType<GrannyHear>(true))
            Register(t, () => t.nextTriggerTime, t.OnTriggerEnter, player.GetComponent<CharacterController>());
    }

    // She sleeps again each morning and wakes on every visit. The scare sound the native
    // trigger remembers plays only once, so it cannot tell a second visit.
    static float Inside(Component trigger, Collider body)
    {
        var area = trigger ? trigger.GetComponent<Collider>() : null;
        return area && area.enabled && area.gameObject.activeInHierarchy && body &&
            area.bounds.Intersects(body.bounds) ? 1 : 0;
    }

    // The rest of the native entry is the visitor's own: its music and its scare.
    static void WakeSpider(GameObject spider)
    {
        if (spider && PlayerPrefs.GetInt("DiffData") != 4) spider.SetActive(true);
    }

    void SampleSensors()
    {
        if (room.Host) return;
        foreach (var (id, s) in sensors)
        {
            if (!s.Area) continue;
            var current = s.Read();
            if (current > s.Previous) room.Send(new Change(Op.Sensor, id, DropPose(player.position, room.Slot)));
            s.Previous = current;
        }
    }

    void ReceiveSensor(int source, Change change)
    {
        if (!room.Host || change.Data.Flags != source) return;
        if (actors.TryGetValue(change.Id, out var actor) && actor.Rat)
        {
            ReceiveRatHit(source, actor, change.Data);
            return;
        }
        if (!sensors.TryGetValue(change.Id, out var s) ||
            !s.Area || !s.Area.enabled || !s.Area.gameObject.activeInHierarchy) return;
        var point = Point(change.Data);
        var previousPose = room.Snapshot()[source];
        if (!previousPose.Ready || Vector3.Distance(Point(previousPose), point) > 12 ||
            s.Area.bounds.SqrDistance(point) > 16) return;
        if (s.Cauldron)
        {
            // The native collision can precede the delayed drop packet. Run
            // the original effect only when this peer held or dropped the rat.
            var pot = s.Cauldron;
            if (pot.isTriggered || !pot.isActiveAndEnabled ||
                !items.TryGetValue(Key("item:deadrat"), out var rat) ||
                rat.Owner != source && (rat.Owner >= 0 || rat.Dropper != source || !rat.Loose ||
                s.Area.bounds.SqrDistance(rat.Loose.position) > 16)) return;
            // The native entry also activates the ghost. Calling only its
            // particle coroutine skips that part of the interaction.
            var loose = rat.Loose;
            bool temporary = !loose;
            if (temporary)
            {
                if (!rat.Prefab) return;
                loose = U.Instantiate(rat.Prefab, s.Area.bounds.center, Quaternion.identity);
            }
            try
            {
                var contact = loose.GetComponentsInChildren<Collider>(true)
                    .FirstOrDefault(c => c && c.gameObject.tag == pot.targetTag);
                if (contact) pot.OnTriggerEnter(contact);
            }
            finally
            {
                if (temporary && loose) U.Destroy(loose.gameObject);
            }
            return;
        }
        // These original triggers take a player collider as their event argument.
        // The sensor itself owns the sound, cooldown and any enemy activation.
        if (s.Contact) s.Enter(s.Contact);
    }
}
