using System;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class House
{
    sealed class Prop
    {
        public Transform Root;
        public Rigidbody Body;
        public Collider[] Colliders;
        public Pose Last;
        public float Refresh, EchoUntil;
        public bool HostOnly;
        public Pose Capture()
        {
            var t = Root;
            bool kinetic = Body && !Body.isKinematic;
            var velocity = kinetic ? Vector3.ClampMagnitude(Body.linearVelocity, 50) : Vector3.zero;
            int bits = (t.gameObject.activeSelf ? 1 : 0) | (kinetic ? 2 : 0) |
                (Body && Body.useGravity ? 4 : 0) | (kinetic && Body.IsSleeping() ? 8 : 0);
            int mask = 0;
            for (int i = 0; i < Colliders.Length; i++)
                if (Colliders[i] && Colliders[i].enabled) mask |= 1 << i;
            return WorldPose(t.position, t.rotation, (byte)bits) with
            {
                ViewX = velocity.x, ViewY = velocity.y, ViewZ = velocity.z, HeadHeight = (byte)mask
            };
        }
        public void Apply(Pose p, bool host)
        {
            var t = Root;
            if (!host)
            {
                if (t.gameObject.activeSelf != p.Ready) t.gameObject.SetActive(p.Ready);
                for (int i = 0; i < Colliders.Length; i++)
                {
                    bool enabled = (p.HeadHeight & (1 << i)) != 0;
                    if (Colliders[i] && Colliders[i].enabled != enabled) Colliders[i].enabled = enabled;
                }
            }
            var q = Rotation(p);
            if (Body)
            {
                if (Body.isKinematic == p.Hidden) Body.isKinematic = !p.Hidden;
                if (Body.useGravity != p.Low) Body.useGravity = p.Low;
                Body.position = Point(p);
                Body.rotation = q;
                if (p.Hidden)
                {
                    Body.linearVelocity = new Vector3(p.ViewX, p.ViewY, p.ViewZ);
                    if ((p.Flags & 8) != 0)
                    {
                        Body.angularVelocity = Vector3.zero;
                        Body.Sleep();
                    }
                }
            }
            else t.SetPositionAndRotation(Point(p), q);
        }
    }
    readonly Dictionary<uint, Prop> props = new();
    readonly HashSet<int> bookAnimations = new();
    float nextProps;
    void RegisterProps()
    {
        var loot = items.Values.Where(i => !i.Ball).Select(i => i.Prefab.gameObject.tag).ToHashSet();
        void Add(GameObject o, bool hostOnly = false, bool allowTransform = false)
        {
            if (!o || !o.scene.IsValid() || Personal(o.transform) || loot.Contains(o.tag) ||
                doorByRoot.ContainsKey(o.transform.GetInstanceID())) return;
            var body = o.GetComponent<Rigidbody>();
            if (!body && !allowTransform) return;
            uint id = Key("prop:" + Path(o.transform));
            if (props.ContainsKey(id)) return;
            var p = new Prop
            {
                Root = o.transform, Body = body, HostOnly = hostOnly,
                Colliders = o.GetComponents<Collider>().Take(8).ToArray()
            };
            p.Last = p.Capture();
            p.Refresh = Time.realtimeSinceStartup + 2 + id % 500 * .01f;
            props.Add(id, p);
        }
        // Reference the actual objects restored by furnitureControlls.cleanUp().
        foreach (var furniture in U.FindObjectsOfType<furnitureControlls>(true))
            foreach (var property in typeof(furnitureControlls).GetProperties(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
                if (property.PropertyType == typeof(GameObject) && property.Name != "gameController")
                    Add((GameObject)property.GetValue(furniture));
        foreach (var trigger in U.FindObjectsOfType<skullTrigger>(true))
            Add(trigger.skull, allowTransform:true);
        Flags<skullTrigger>("skullFallen", hostOnly:true);
        foreach (var t in U.FindObjectsOfType<rivNerTavla>(true)) Add(t.gameObject);
        foreach (var t in U.FindObjectsOfType<activateRigidbody>(true)) Add(t.parent);
        foreach (var t in U.FindObjectsOfType<objectFallFloor>(true)) Add(t.ParentObject);
        foreach (var t in U.FindObjectsOfType<objectsFallFloorTavla>(true)) Add(t.ParentObject);
        foreach (var t in U.FindObjectsOfType<ObjectFallFloorMultiple>(true)) Add(t.ParentObject);
        foreach (var t in U.FindObjectsOfType<ObjectFallFloorDestroys>(true)) Add(t.ParentObject);

        // Book placement releases a hanging ragdoll, later replaced by the
        // original crawling character. Neither is the sewer spider.
        Flags<PickUp>("oldMomRigidbody MomSound StartCrawlMomTrigger", true);
        Flags<furnitureControlls>("SlendrinaMomWall", true);
        Flags<momStartCrawl>("momHang momCrawl", true);
        Flags<momCrawl>("momDead sound carve", true, true);
        Flags<MomHead>("momFaceScare faceReady faceNot ljudHolder", true, true);
        foreach (var pick in U.FindObjectsOfType<PickUp>(true))
        {
            if (!pick.oldMomRigidbody) continue;
            foreach (var b in pick.oldMomRigidbody.GetComponentsInChildren<Rigidbody>(true))
                Add(b.gameObject);
        }
        foreach (var trigger in U.FindObjectsOfType<momStartCrawl>(true))
        {
            if (!trigger.momCrawl) continue;
            Add(trigger.momCrawl, true, true);
            bookAnimations.Add(trigger.momCrawl.transform.GetInstanceID());
        }
        foreach (var crawl in U.FindObjectsOfType<momCrawl>(true))
        {
            Add(crawl.gameObject, true, true);
            if (!room.Host) crawl.enabled = false;
            if (!crawl.animationHolder) continue;
            foreach (var a in crawl.animationHolder.GetComponentsInChildren<Animation>(true))
                bookAnimations.Add(a.transform.GetInstanceID());
        }
    }

    static bool Moved(Pose from, Pose to) => from.Flags != to.Flags || from.HeadHeight != to.HeadHeight ||
        (Point(from) - Point(to)).sqrMagnitude > .0004f || Quaternion.Angle(Rotation(from), Rotation(to)) > 1;
    void SendProps(float now)
    {
        if (now < nextProps) return;
        nextProps = now + .1f;
        foreach (var (id, p) in props)
        {
            if (!p.Root || !p.Root.gameObject.activeInHierarchy && !p.Last.Ready) continue;
            var current = p.Capture();
            if (!InBounds(Point(current))) continue;
            bool changed = Moved(p.Last, current);
            if (!changed && (!room.Host || now < p.Refresh)) continue;
            p.Last = current;
            if (!room.Host && (p.HostOnly || !current.Ready || now < p.EchoUntil ||
                !room.State.Alive(room.Slot) || Vector3.Distance(player.position, p.Root.position) > 6)) continue;
            p.Refresh = now + 5 + id % 300 * .01f;
            room.Send(new Change(Op.Prop, id, current));
        }
    }

    void ReadProp(int source, Change change)
    {
        if (!props.TryGetValue(change.Id, out var p) || !p.Root) return;
        var pose = change.Data;
        if (room.Host)
        {
            // A nearby collision may impart motion. Clients cannot remove
            // furniture, override a reset, move the NPC, or edit colliders.
            if (p.HostOnly || !p.Body || !pose.Ready || !p.Root.gameObject.activeInHierarchy ||
                !Nearby(source, p.Root.position, 7) || !Nearby(source, Point(pose), 8) ||
                (p.Root.position - Point(pose)).sqrMagnitude > 16 ||
                new Vector3(pose.ViewX, pose.ViewY, pose.ViewZ).sqrMagnitude > 2501 ||
                !pose.Hidden && !p.Body.isKinematic || !pose.Low && p.Body.useGravity) return;
            p.Apply(pose, true);
            p.Refresh = 0; // republish the host's physics result to everyone
        }
        else
        {
            if (Moved(p.Capture(), pose)) p.Apply(pose, false);
            p.Last = pose;
            p.EchoUntil = Time.realtimeSinceStartup + .15f;
        }
    }
}
