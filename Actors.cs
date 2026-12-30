using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class House
{
    // Only locally discovered actors are addressable. AI and animation choices
    // originate in the game's components on the host.
    sealed class Actor
    {
        public Transform Root;
        public uint Id;
        public int Focus = -1;
        public bool Seasonal;
        public SkeletonWanderer Skeleton;
        public LittleSantaController Santa;
        public PumpkinRotator Pumpkin;
        public ratController Rat;
        public MonoBehaviour Brain, Eye;
        public NavMeshAgent Agent;
        public Animation Motion;
        public Animator Animator;
        public AnimationState[] Clips;
        public Pose Last, Clip;
        public bool Received, PendingClip, Snap = true;
        public int Playing = -1;
    }

    readonly Dictionary<uint, Actor> actors = new();
    float nextActors;
    void RegisterActors()
    {
        foreach (var spider in U.FindObjectsOfType<MomSpiderHead>(true))
        {
            if (room.State.NoSewerSpider) continue;
            var motion = spider.animations ? spider.animations.GetComponent<Animation>() : null;
            if (motion) motion.cullingType = AnimationCullingType.AlwaysAnimate;
            actors.TryAdd(Key("mom:" + Path(spider.transform)), new Actor
            {
                Root = spider.transform, Brain = spider,
                Eye = spider.spiderMomEye ? spider.spiderMomEye.GetComponent<MomSpiderEyes>() : null,
                Agent = spider.GetComponent<NavMeshAgent>(), Motion = motion,
                // The engine can reorder the active clip when it starts playing.
                Clips = motion ? Enumerable.Range(0, motion.GetStateCount())
                    .Select(i => motion.GetStateAtIndex(i)).Where(st => st)
                    .OrderBy(st => st.name, StringComparer.Ordinal).Take(64).ToArray() : Array.Empty<AnimationState>()
            });
        }
    }

    void ReadActor(Change e)
    {
        if (room.Host || !actors.TryGetValue(e.Id, out var actor) || !actor.Root) return;
        if (e.Op == Op.Actor)
        {
            if (e.Data.Flags > 3) return;
            if (!e.Data.Ready)
            {
                actor.Snap = true;
                actor.PendingClip = false;
                actor.Playing = -1;
            }
            if (actor.Seasonal && actor.Received && actor.Last.Ready && e.Data.Ready)
                PlayThemeCues(actor, actor.Last.LightFlags, e.Data.LightFlags);
            actor.Last = e.Data;
            actor.Received = true;
            return;
        }
        if (actor.Seasonal) { ReceiveEffect(actor,e.Data); return; }
        // Zero stops motion. Apply the final validated command only after all
        // activation and position changes in this batch have been processed.
        var clip = e.Data;
        if (!actor.Motion || clip.X < 0 || clip.X > actor.Clips.Length || (int)clip.X != clip.X ||
            clip.Y < 0 || clip.Y > 1 || Math.Abs(clip.Z) > 16) return;
        actor.Clip = clip;
        actor.PendingClip = true;
    }

    static void PlayActor(Actor actor)
    {
        var motion = actor.Motion;
        if (!actor.PendingClip || !motion || !motion.isActiveAndEnabled) return;
        var sample = actor.Clip;
        actor.PendingClip = false;
        int number = (int)sample.X;
        if (number == 0)
        {
            foreach (var state in actor.Clips)
                if (state && motion.IsPlaying(state.name)) motion.Stop(state.name);
            actor.Playing = 0;
            return;
        }
        var clip = actor.Clips[number - 1];
        if (!clip) return;
        bool start = actor.Playing != number || !motion.IsPlaying(clip.name);
        if (start)
        {
            if (actor.Playing <= 0 || sample.Z == 0) motion.Play(clip.name);
            else motion.CrossFade(clip.name, .1f);
            actor.Playing = number;
        }
        float drift = Mathf.DeltaAngle(clip.normalizedTime * 360, sample.Y * 360);
        if (start || sample.Z == 0 || clip.speed == 0 || Math.Abs(drift) > 36)
            clip.normalizedTime = sample.Y;
        clip.speed = sample.Z;
    }

    void SendActor(uint id, Actor actor)
    {
        var t = actor.Root;
        var p = t ? t.position : Vector3.zero;
        var angles = t ? t.eulerAngles : Vector3.zero;
        // Hide destroyed or out-of-scene actors instead of retaining the last
        // visible pose or sending a coordinate the receiver must reject.
        if (!t || !t.gameObject.activeSelf ||
            !(Math.Abs(p.x) <= 160 && Math.Abs(p.y) <= 120 && Math.Abs(p.z) <= 160 &&
              float.IsFinite(angles.x) && float.IsFinite(angles.y) && float.IsFinite(angles.z)))
        {
            if (!actor.Received || actor.Last.Ready) room.Send(new Change(Op.Actor, id));
            actor.Last = default;
            actor.Received = true;
            actor.Playing = -1;
            return;
        }
        bool visible = actor.Motion && actor.Motion.gameObject.activeSelf ||
            actor.Seasonal && actor.Animator && actor.Animator.enabled;
        var pose = new Pose(p.x, p.y, p.z, Mathf.Repeat(angles.y, 360), (byte)(visible ? 3 : 1))
        {
            ViewPitch = Mathf.Repeat(angles.x, 360), ViewRoll = Mathf.Repeat(angles.z, 360)
        };
        var animator = actor.Animator;
        if (animator && animator.isActiveAndEnabled && animator.isInitialized)
        {
            var state = animator.GetCurrentAnimatorStateInfo(0);
            float phase = float.IsFinite(state.normalizedTime) ? state.normalizedTime : 0;
            pose = pose with { Held = unchecked((uint)state.fullPathHash),
                ViewYaw = (state.loop ? Mathf.Repeat(phase,1) : Mathf.Clamp01(phase)) * 360,
                FlashPower = (byte)Math.Clamp(Mathf.RoundToInt(animator.speed * 32),0,255) };
        }
        if (actor.Seasonal) pose = pose with { LightFlags = ThemeCues(actor) };
        if (!actor.Received || pose != actor.Last)
        {
            room.Send(new Change(Op.Actor, id, pose));
            actor.Last = pose;
            actor.Received = true;
        }
        if (!actor.Motion || !t.gameObject.activeInHierarchy || !visible)
        {
            actor.Playing = -1;
            return;
        }
        int number = 0;
        if (actor.Motion.isActiveAndEnabled)
        {
            for (int i = 0; i < actor.Clips.Length; i++)
            {
                var state = actor.Clips[i];
                if (!state || !actor.Motion.IsPlaying(state.name) || !float.IsFinite(state.normalizedTime) ||
                    !float.IsFinite(state.speed)) continue;
                if (number == 0 || state.weight > actor.Clips[number - 1].weight) number = i + 1;
            }
        }
        if (number == 0 && actor.Playing == 0) return;
        actor.Playing = number;
        var sample = default(Pose);
        if (number != 0)
        {
            var state = actor.Clips[number - 1];
            float phase = state.normalizedTime;
            if (phase < 0 || phase > 1) phase -= MathF.Floor(phase);
            sample = new Pose(number, phase, Math.Clamp(state.speed, -16, 16), 0, 0);
        }
        room.Send(new Change(Op.ActorClip, id, sample));
    }

    void SyncActors(float now)
    {
        if (room.Host && now < nextActors) return;
        nextActors = now + .08f;
        foreach (var (id, actor) in actors)
        {
            if (room.Host)
            {
                if (actor.Seasonal) AimSeasonal(actor);
                SendActor(id, actor);
                continue;
            }
            var t = actor.Root;
            if (!t) continue;
            // Avoid running a second OnEnable or navigation tick on activation.
            SilenceReplica(actor);
            if (!actor.Received) continue;
            var target = actor.Last;
            if (t.gameObject.activeSelf != target.Ready) t.gameObject.SetActive(target.Ready);
            if (!target.Ready) continue;
            if (actor.Motion && actor.Motion.transform != t && actor.Motion.transform.IsChildOf(t))
            {
                bool visible = (target.Flags & 2) != 0;
                if (actor.Motion.gameObject.activeSelf != visible) actor.Motion.gameObject.SetActive(visible);
                if (visible && actor.PendingClip && !actor.Motion.enabled) actor.Motion.enabled = true;
            }
            var point = Point(target);
            float k = actor.Snap || Vector3.Distance(t.position, point) > 6 ? 1 : 1 - Mathf.Exp(-16 * Time.unscaledDeltaTime);
            actor.Snap = false;
            t.SetPositionAndRotation(Vector3.Lerp(t.position, point, k),
                Quaternion.Slerp(t.rotation, Quaternion.Euler(target.ViewPitch, target.Yaw, target.ViewRoll), k));
            if (actor.Seasonal && actor.Animator)
            {
                bool enabled = (target.Flags & 2) != 0;
                if (actor.Animator.enabled != enabled) actor.Animator.enabled = enabled;
                if (enabled && target.Held != 0) actor.Animator.speed = target.FlashPower / 32f;
            }
            if (actor.Rat && actor.Rat.boxCol && actor.Rat.boxCol.enabled != ((target.LightFlags & RatSolid) != 0))
                actor.Rat.boxCol.enabled = (target.LightFlags & RatSolid) != 0;
            if (actor.Skeleton && actor.Skeleton.vomitParticles && t.gameObject.activeInHierarchy)
            {
                var effect = actor.Skeleton.vomitParticles;
                bool playing = (target.LightFlags & Vomiting) != 0;
                if (playing && !effect.isPlaying) effect.Play();
                if (!playing && effect.isPlaying) effect.Stop();
            }
            if (actor.Animator && actor.Animator.isActiveAndEnabled && actor.Animator.isInitialized &&
                target.Held is > 0 and <= uint.MaxValue)
            {
                int hash = unchecked((int)target.Held);
                var current = actor.Animator.GetCurrentAnimatorStateInfo(0);
                float delta = current.loop ? Mathf.DeltaAngle(current.normalizedTime*360,target.ViewYaw)
                    : Mathf.Clamp01(current.normalizedTime)*360 - target.ViewYaw;
                if ((current.fullPathHash != hash || Mathf.Abs(delta) > 50)
                    && actor.Animator.HasState(0, hash)) actor.Animator.Play(hash,0,target.ViewYaw/360);
            }
            PlayActor(actor);
        }
    }
}
