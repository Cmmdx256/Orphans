using System;
using System.Linq;
using UnityEngine;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class Game
{
    sealed class StepSounds
    {
        public readonly Il2CppReferenceArray<AudioClip> Concrete, Gravel, Water, Snow;
        public readonly AudioSource Source;
        public StepSounds(Footsteps local)
        {
            Concrete = local.footstepConcrete;
            Gravel = local.footstepGrus;
            Water = local.footstepWater;
            Snow = local.footstepSnow;
            Source = local.GetComponent<AudioSource>();
            if (!Source && local.soundPosition) Source = local.soundPosition.GetComponent<AudioSource>();
            if (!Source) Source = Above<AudioSource>(local);
        }

        public Il2CppReferenceArray<AudioClip> Surface(Collider floor)
        {
            string name = floor.name, tag = floor.tag;
            bool Match(string word) => name.Contains(word,StringComparison.OrdinalIgnoreCase) ||
                tag.Contains(word,StringComparison.OrdinalIgnoreCase);
            var clips = Match("snow") ? Snow : Match("water") || Match("puddle") ? Water :
                Match("grus") || Match("gravel") || Match("dirt") ? Gravel : Concrete;
            return clips == null || clips.Length == 0 ? Concrete : clips;
        }
    }

    // The singular GetComponentInParent and GetComponentInChildren generics throw
    // a VerificationException in the 1.3.5 interop assemblies.
    static T Above<T>(Component c) where T : Component
    {
        for (var t = c.transform; t; t = t.parent)
        {
            var found = t.GetComponent<T>();
            if (found) return found;
        }
        return null;
    }

    StepSounds steps;
    int worldMask;
    readonly Il2CppStructArray<RaycastHit> groundHits = new(16);
    void InitializeSteps()
    {
        int player = hero.gameObject.layer;
        worldMask = Physics.DefaultRaycastLayers & ~(1<<5);
        if (player != 0) worldMask &= ~(1<<player);
        var local = hero.GetComponentsInChildren<Footsteps>(true).FirstOrDefault();
        if (!local) local = U.FindObjectOfType<Footsteps>(true);
        if (local) steps = new StepSounds(local);
    }

    // The house floor itself carries a kinematic body, so only moving bodies count as loose.
    static bool Loose(Rigidbody body) => body && !body.isKinematic;
    bool Solid(Collider c) => c && !Loose(c.attachedRigidbody) && !c.transform.IsChildOf(hero.transform) &&
        !c.transform.IsChildOf(brain.transform) && !Above<CharacterController>(c) && c.transform.root.name != "OrphansGuest";

    bool Ground(Vector3 from,float length,out RaycastHit best) => Surface(from,Vector3.down,length,.5f,out best);

    static bool Door(Collider c) => Above<OpenCloseDoors>(c) || Above<prisonDoorOpenClose>(c) ||
        c.name.Contains("door",StringComparison.OrdinalIgnoreCase);

    // The nearest fixed part of the house. Players, enemies and loose items are ignored.
    bool Surface(Vector3 from,Vector3 along,float length,float level,out RaycastHit best,bool doors = true)
    {
        int count = Physics.RaycastNonAlloc(from,along,groundHits,length,worldMask,QueryTriggerInteraction.Ignore);
        best = default;
        bool found = false;
        for (int i=0;i<count;i++)
        {
            var hit = groundHits[i];
            if (hit.normal.y < level || !doors && Door(hit.collider) || found && hit.distance >= best.distance || !Solid(hit.collider)) continue;
            best = hit;
            found = true;
        }
        return found;
    }

    AudioSource watchedSoles;
    Vector3 watchedAt;
    float watchedGone;
    int watchedSlot = -1;

    // The figure of the watched player is not drawn, so its steps are counted here.
    void WatchedSteps(int slot, Pose pose)
    {
        if (steps == null || pose.Away) { watchedSlot = -1; return; }
        var at = new Vector3(pose.X, pose.Y + bootOffset, pose.Z);
        var moved = at - watchedAt;
        watchedAt = at;
        moved.y = 0;
        // Someone new to watch, or a jump across the house, is not a walk.
        if (slot != watchedSlot || moved.sqrMagnitude > 1) { watchedSlot = slot; watchedGone = 0; return; }
        watchedGone += moved.magnitude;
        // About one stride of a figure.
        if (watchedGone < 1.45f || !Ground(at + Vector3.up * .12f, 1.32f, out var hit)) return;
        watchedGone = 0;
        if (!watchedSoles) watchedSoles = Avatar.NewSteps(new GameObject("OrphansWatchedSteps") { layer = 2 }, steps);
        watchedSoles.transform.position = at;
        var clips = steps.Surface(hit.collider);
        if (clips == null || clips.Length == 0) return;
        var clip = clips[UnityEngine.Random.Range(0, clips.Length)];
        if (clip) watchedSoles.PlayOneShot(clip, pose.Low ? .3f : 1);
    }

    sealed partial class Avatar
    {
        readonly AudioSource soles;
        AudioClip lastStep;
        public static AudioSource NewSteps(GameObject parent,StepSounds sounds)
        {
            if (sounds == null) return null;
            var audio = parent.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 1;
            audio.minDistance = 2;
            audio.maxDistance = 22;
            audio.dopplerLevel = 0;
            audio.rolloffMode = AudioRolloffMode.Linear;
            if (sounds.Source) audio.outputAudioMixerGroup = sounds.Source.outputAudioMixerGroup;
            return audio;
        }

        void Step(StepSounds sounds,Collider floor,float volume)
        {
            if (!soles || !floor) return;
            var clips = sounds.Surface(floor);
            if (clips == null || clips.Length == 0) return;
            int first = UnityEngine.Random.Range(0,clips.Length);
            for (int i=0;i<clips.Length;i++)
            {
                var clip = clips[(first+i)%clips.Length];
                if (!clip || clip == lastStep) continue;
                soles.PlayOneShot(clip,volume);
                lastStep = clip;
                return;
            }
        }
    }
}
