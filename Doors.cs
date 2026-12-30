using System;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class House
{
    // A drawer's final transform, click target, collision mask and native
    // switches describe one state. Never apply one half during a native clip.
    sealed class DoorState
    {
        public Transform Root;
        public MonoBehaviour Control;
        public PropertyInfo[] Switches;
        public PropertyInfo Busy;
        public Renderer Mesh;
        public Collider[] Bodies;
        public NavMeshObstacle Obstacle;
        public string[] Tags;
        public Pose Last;
        public Pose? Pending;
        public float Refresh, SettleAfter, BusyUntil, WaitUntil;
        public bool Played, Local;
        public int Operator = -1;

        public bool Moving => Busy != null && (bool)Busy.GetValue(Control);
        public Pose Capture()
        {
            byte bits = (byte)((Root.gameObject.activeSelf ? 1 : 0) | (Mesh && Mesh.enabled ? 2 : 0) |
                (Obstacle && Obstacle.enabled ? 4 : 0));
            int mask = 0, state = 0;
            for (int i = 0; i < Bodies.Length; i++)
                if (Bodies[i] && Bodies[i].enabled) mask |= 1 << i;
            for (int i = 0; i < Switches.Length; i++)
                if ((bool)Switches[i].GetValue(Control)) state |= 1 << i;
            // Local translation is essential for drawers, especially on a moving parent.
            var point = Root.localPosition;
            if (!InBounds(point)) { bits |= 8; point = Root.position; }
            return WorldPose(point, Root.localRotation, bits) with
            {
                HeadHeight = (byte)mask,
                LightFlags = (byte)state,
                LampPower = (byte)(Tags == null ? 0 : Array.IndexOf(Tags, Root.tag) + 1)
            };
        }

        public void Apply(Pose p, bool host)
        {
            var t = Root;
            if (!host)
            {
                if (t.gameObject.activeSelf != p.Ready) t.gameObject.SetActive(p.Ready);
                var position = Point(p);
                if ((p.Flags & 8) != 0 && t.parent) position = t.parent.InverseTransformPoint(position);
                if ((t.localPosition - position).sqrMagnitude > .000001f) t.localPosition = position;
                var q = Rotation(p);
                if (Quaternion.Angle(t.localRotation, q) > .05f) t.localRotation = q;
                if (Mesh && Mesh.enabled != p.Hidden) Mesh.enabled = p.Hidden;
                for (int i = 0; i < Bodies.Length; i++)
                {
                    bool enabled = (p.HeadHeight & (1 << i)) != 0;
                    if (Bodies[i] && Bodies[i].enabled != enabled) Bodies[i].enabled = enabled;
                }
            }
            if (Obstacle && Obstacle.enabled != p.Low) Obstacle.enabled = p.Low;
            for (int i = 0; i < Switches.Length; i++)
            {
                bool value = (p.LightFlags & (1 << i)) != 0;
                if ((bool)Switches[i].GetValue(Control) != value) Switches[i].SetValue(Control, value);
            }
            if (Moving) Busy.SetValue(Control, false);
            int index = p.LampPower - 1;
            if (Tags != null && index >= 0 && index < Tags.Length && t.tag != Tags[index])
                t.tag = Tags[index];
        }
    }

    readonly Dictionary<uint, DoorState> doors = new();
    readonly Dictionary<int, DoorState> doorByRoot = new();

    void Door<T>() where T : MonoBehaviour
    {
        var fields = new[] { "DoorOpen", "doorOpen", "doorLocked", "doorFree", "sprint1Bort", "sprint2Bort", "DoorBlocked", "doorOpenAgain" }
            .Select(n => typeof(T).GetProperty(n)).Where(p => p?.PropertyType == typeof(bool) && p.CanWrite).ToArray();
        var busy = typeof(T).GetProperty("DoorMoving") ?? typeof(T).GetProperty("LodaMoving");
        foreach (var control in U.FindObjectsOfType<T>(true))
        {
            var t = control.transform;
            var tags = tagGroups.FirstOrDefault(group => Array.IndexOf(group, t.tag) >= 0);
            if (typeof(T) == typeof(prisonDoorOpenClose) || typeof(T) == typeof(OpenCloseDoors))
                tags = tagGroups[0];
            var door = new DoorState
            {
                Root = t, Mesh = t.GetComponent<Renderer>(), Control = control, Switches = fields, Busy = busy,
                Bodies = t.GetComponents<Collider>().Take(8).ToArray(),
                Obstacle = t.GetComponent<NavMeshObstacle>(), Tags = tags
            };
            if (!doors.TryAdd(Key("hinge:" + Path(t)), door)) continue;
            door.Last = door.Capture();
            doorByRoot.Add(t.GetInstanceID(), door);
        }
    }

    bool BeginDoorClip(int aid, int source, float now)
    {
        if (!doorByRoot.TryGetValue(aid, out var d)) return true;
        if (room.Host && source != room.Slot &&
            (!Nearby(source, d.Root.position, 10) || d.Played && d.Operator != source)) return false;
        d.Operator = source;
        d.Local = source == room.Slot;
        d.Played = true;
        d.Pending = null;
        d.WaitUntil = 0;
        d.BusyUntil = now + 4;
        return true;
    }

    void ReadDoor(int source, Change e)
    {
        if (room.Host != (e.Op == Op.DoorRepair) || !doors.TryGetValue(e.Id, out var d) || !d.Root || !d.Control)
            return;
        if (room.Host)
        {
            // Guests report the native post-animation flags and click tag only.
            // No guest can move a hinge or disable its physical barriers.
            if ((d.Operator >= 0 && d.Operator != source) || !Nearby(source, d.Root.position, 12) ||
                e.Data.LightFlags >= (1 << d.Switches.Length) || e.Data.LampPower > (d.Tags?.Length ?? 0)) return;
        }
        else if (d.Local && d.Played) return;
        d.Pending = e.Data;
    }

    void WriteDoors(float now, bool initial = false)
    {
        foreach (var (id, d) in doors)
        {
            if (!d.Root || !d.Control) continue;
            if (!initial)
            {
                if (playing.ContainsKey(d.Root.GetInstanceID()))
                {
                    d.SettleAfter = now + .12f;
                    continue;
                }
                if (now < d.SettleAfter) continue;
                if (d.Moving)
                {
                    if (d.BusyUntil == 0) d.BusyUntil = now + 4;
                    if (now < d.BusyUntil) continue;
                    d.Busy.SetValue(d.Control, false);
                }
                d.BusyUntil = 0;
                if (d.Played && !d.Local && !d.Pending.HasValue)
                {
                    if (d.WaitUntil == 0) d.WaitUntil = now + .9f;
                    if (now < d.WaitUntil) continue;
                }
            }
            bool received = d.Pending.HasValue;
            if (received)
            {
                d.Apply(d.Pending.Value, room.Host);
                d.Pending = null;
            }
            var current = d.Capture();
            bool changed = d.Last.Flags != current.Flags || d.Last.HeadHeight != current.HeadHeight ||
                d.Last.LampPower != current.LampPower || d.Last.LightFlags != current.LightFlags ||
                (Point(d.Last) - Point(current)).sqrMagnitude > .000001f ||
                Quaternion.Angle(Rotation(d.Last), Rotation(current)) > .05f;
            // Track switch-state changes (e.g. DoorOpen false→true and true→false)
            // separately so closing a door also triggers a broadcast.
            bool stateChange = d.Last.LightFlags != current.LightFlags;
            if (room.Host)
            {
                if (initial || received || changed || stateChange || d.Played || now >= d.Refresh)
                {
                    d.Refresh = now + 2.5f + id % 100 * .01f;
                    if (InBounds(Point(current))) room.Send(new Change(Op.Door, id, current));
                }
            }
            else if (!received && (d.Played ? d.Local : changed || stateChange) && room.State.Alive(room.Slot) &&
                Vector3.Distance(d.Root.position, player.position) < 10 && InBounds(Point(current)))
                room.Send(new Change(Op.DoorRepair, id, current));
            d.Played = d.Local = false;
            d.Operator = -1;
            d.WaitUntil = 0;
            d.Last = current;
        }
    }
}
