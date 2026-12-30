using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class House
{
    readonly NativePlayers players;
    Actor skeleton, santa;
    playerInBeartrap localBite;

    void RegisterThemes(startNewDay day)
    {
        // Scene props follow the host. Never mirror player cameras, audio
        // settings, or a victim's overlay as ordinary scene visibility.
        Active(day.Halloween, hostOnly:true);
        Active(day.Christmas, hostOnly:true);
        Active(day.MoonLightNightmare, hostOnly:true);
        Active(day.MoonLight, hostOnly:true);
        Active(day.rats, hostOnly:true);
        Active(day.bloodHanging, hostOnly:true);
        Flags<changeTextureNightmareGranny>("WitchHat WitchBroom WitchNose GrannyBat SantaMask", true, true);
        Flags<MomSpiderHead>("WitchHat WitchNose Reindeer_horns1 Reindeer_horns2", true, true);
        Flags<ParticleTrigger>("effectObjectToEnable ghostObjectToEnable isTriggered", true, true);
        Flags<batsTrigger>("bats nextTrigger", true, true);
        Flags<TriggerBats>("bats triggerHolder", true, true);
        Flags<resetFloorTrigger>("bats", true, true);
        Flags<RandomKeyPlace>("keyPlace1 keyPlace2 keyPlace3", true, true);
        Flags<RandomKofotPlace>("kofotPlace1 kofotPlace2 kofotPlace3", true, true);
        Flags<RandomDunkPlace>("dunkPlace1 dunkPlace2 dunkPlace3 dunkPlace4", true, true);
        localBite = U.FindObjectOfType<playerInBeartrap>(true);

        Actor Add(string kind, MonoBehaviour script, Animator animator = null)
        {
            uint id = Key(kind + ":" + Path(script.transform));
            var actor = new Actor
            {
                Id = id, Root = script.transform, Brain = script, Seasonal = true,
                Agent = script.GetComponent<UnityEngine.AI.NavMeshAgent>(),
                Animator = animator ? animator : script.GetComponent<Animator>(),
                Clips = Array.Empty<AnimationState>()
            };
            if (actor.Animator) actor.Animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            actors.Add(id,actor);
            if (!room.Host) SilenceReplica(actor);
            return actor;
        }

        foreach (var rat in U.FindObjectsOfType<ratController>(true))
        {
            var actor = Add("rat",rat,rat.ratAnim ? rat.ratAnim : rat.GetComponentsInChildren<Animator>(true).FirstOrDefault());
            actor.Rat = rat;
        }
        foreach (var s in U.FindObjectsOfType<SkeletonWanderer>(true))
        {
            skeleton = Add("skeleton",s,s.animator);
            skeleton.Skeleton = s;
        }
        foreach (var s in U.FindObjectsOfType<LittleSantaController>(true))
        {
            santa = Add("santa",s,s.animator);
            santa.Santa = s;
        }
        foreach (var g in U.FindObjectsOfType<GhostFlight>(true)) Add("ghost",g);
        foreach (var b in U.FindObjectsOfType<RandomBatFlight>(true)) Add("bat",b);
        foreach (var p in U.FindObjectsOfType<PumpkinRotator>(true)) Add("pumpkin",p).Pumpkin = p;
    }

    // These bits are scoped to Op.Actor. Only the native scene supplies clips.
    const byte Detected = 1, Vomiting = 2, Biting = 4, RatSolid = 8;
    static byte ThemeCues(Actor a)
    {
        byte flags = 0;
        if (a.Pumpkin && a.Pumpkin.isPlayerInRange ||
            a.Skeleton && a.Skeleton.currentState == SkeletonWanderer.AIState.Following ||
            a.Santa && a.Santa.currentState == LittleSantaController.AIState.Following) flags |= Detected;
        if (a.Skeleton && a.Skeleton.vomitParticles && a.Skeleton.vomitParticles.isPlaying) flags |= Vomiting;
        if (a.Santa && a.Santa.currentState == LittleSantaController.AIState.Attacking) flags |= Biting;
        if (a.Rat && a.Rat.boxCol && a.Rat.boxCol.enabled) flags |= RatSolid;
        return flags;
    }

    static void PlayThemeCues(Actor a, byte previous, byte current)
    {
        if (previous == current || !a.Root.gameObject.activeInHierarchy) return;
        static void Play(AudioSource speaker, AudioClip clip, float volume = 1)
        {
            if (speaker && speaker.isActiveAndEnabled && clip) speaker.PlayOneShot(clip, volume);
        }
        int started = current & ~previous;
        if ((started & Detected) != 0)
        {
            if (a.Pumpkin) Play(a.Pumpkin.audioSource, a.Pumpkin.detectionSound);
            if (a.Skeleton) Play(a.Skeleton.footstepSource, a.Skeleton.detectionSound, a.Skeleton.detectionVolume);
            if (a.Santa) Play(a.Santa.footstepSource, a.Santa.detectionSound, a.Santa.detectionVolume);
        }
        if (a.Skeleton && (started & Vomiting) != 0) Play(a.Skeleton.footstepSource, a.Skeleton.vomitSound);
        if (a.Santa && (started & Biting) != 0) Play(a.Santa.footstepSource, a.Santa.biteSound);
        if (a.Santa && (previous & Biting) != 0 && (current & Biting) == 0)
            Play(a.Santa.footstepSource, a.Santa.afterBiteSound);
    }

    static void SilenceReplica(Actor a)
    {
        // Setting enabled=false alone leaves native wander/flight coroutines running.
        if (a.Brain && a.Brain.enabled)
        {
            if (a.Seasonal && a.Brain.gameObject.activeInHierarchy) a.Brain.StopAllCoroutines();
            a.Brain.enabled = false;
        }
        if (a.Eye && a.Eye.enabled) a.Eye.enabled = false;
        if (a.Agent && a.Agent.enabled) a.Agent.enabled = false;
    }

    void AimSeasonal(Actor a)
    {
        if (players == null || !a.Root || !a.Root.gameObject.activeInHierarchy ||
            !a.Skeleton && !a.Santa && !a.Pumpkin) return;
        bool attack = a.Skeleton && a.Skeleton.currentState == SkeletonWanderer.AIState.Attacking ||
            a.Santa && a.Santa.currentState == LittleSantaController.AIState.Attacking;
        if (attack) return;
        if (a.Santa && (!a.Animator || !a.Animator.isActiveAndEnabled)) return;
        if (players.Eligible(a.Focus) &&
            (a.Skeleton && a.Skeleton.currentState == SkeletonWanderer.AIState.Following ||
             a.Santa && a.Santa.currentState == LittleSantaController.AIState.Following)) return;

        float best = float.PositiveInfinity;
        int candidate = -1;
        for (int i=0;i<Frame.MaxPlayers;i++)
        {
            if (!players.Eligible(i)) continue;
            var target = players.TargetRoot(i);
            if (!target) continue;
            float d = (a.Root.position-target.position).sqrMagnitude;
            if (a.Focus == i) d *= .85f;
            if (d >= best) continue;
            if (a.Skeleton)
            {
                a.Skeleton.playerTarget = target;
                if (!a.Skeleton.CanSeePlayer()) d += 100000;
            }
            if (a.Santa)
            {
                a.Santa.playerTarget = target;
                if (!a.Santa.CanSeePlayer()) d += 100000;
            }
            if (d >= best) continue;
            best = d;
            candidate = i;
        }
        a.Focus = candidate;
        if (candidate < 0) return;
        var chosen = players.TargetRoot(candidate);
        if (a.Skeleton) a.Skeleton.playerTarget = chosen;
        if (a.Santa) a.Santa.playerTarget = chosen;
        if (a.Pumpkin) a.Pumpkin.playerTarget = chosen;
    }

    static void PatchThemeEffects(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(ratController), nameof(ratController.getShoot)),
            prefix:new HarmonyMethod(typeof(House),nameof(BeforeRatHit)));
        harmony.Patch(AccessTools.Method(typeof(VomitEffectUI), "ShowVomitOverlay"),
            prefix:new HarmonyMethod(typeof(House),nameof(BeforeVomit)));
        harmony.Patch(AccessTools.Method(typeof(playerInBeartrap), "playerBiten"),
            prefix:new HarmonyMethod(typeof(House),nameof(BeforeBite)));
    }

    static bool BeforeRatHit(ratController __instance)
    {
        var h = PlayingHouse;
        if (h == null || h.room.Host) return true;
        foreach (var actor in h.actors.Values)
        {
            if (actor.Rat != __instance) continue;
            if (h.room.State.Alive(h.room.Slot))
                h.room.Send(new Change(Op.Sensor, actor.Id, DropPose(actor.Root.position, h.room.Slot)));
            return false;
        }
        return true;
    }

    readonly float[] nextRatHit = new float[Frame.MaxPlayers];
    void ReceiveRatHit(int source, Actor rat, Pose hit)
    {
        var shooter = room.Snapshot()[source];
        if (!shooter.Ready || shooter.Away || !rat.Rat.isActiveAndEnabled ||
            Time.realtimeSinceStartup < nextRatHit[source] ||
            Vector3.Distance(Point(hit), rat.Root.position) > 5 ||
            Vector3.Distance(Point(shooter), rat.Root.position) > 65 ||
            !(OwnsWeapon(source, "OldShotgunHand") || OwnsWeapon(source, "ArmborstHand") || grandpa?.Rifle?.Armed(source) == true)) return;
        nextRatHit[source] = Time.realtimeSinceStartup + .28f;
        rat.Rat.getShoot();
    }

    static bool BeforeVomit()
    {
        var h = PlayingHouse;
        return h == null || h.RouteEffect(h.skeleton);
    }
    static bool BeforeBite()
    {
        var h = PlayingHouse;
        if (h?.santa == null || !h.santa.Santa || !h.santa.Santa.isActiveAndEnabled ||
            h.santa.Santa.currentState != LittleSantaController.AIState.Attacking) return true;
        return h.RouteEffect(h.santa);
    }

    bool RouteEffect(Actor actor)
    {
        if (!room.Host || actor == null) return true;
        if (!players.Eligible(actor.Focus) || !room.State.Alive(actor.Focus)) return false;
        if (actor.Focus == 0) return true;
        // These two actors have Animator state on Op.Actor, not legacy
        // Animation clips. Send their impact once and only to the victim.
        room.Send(new Change(Op.ActorClip,actor.Id,DropPose(Vector3.zero,actor.Focus)),actor.Focus);
        return false;
    }

    void ReceiveEffect(Actor a, Pose impact)
    {
        if (impact.Flags != room.Slot || !room.State.Alive(room.Slot) || !a.Root.gameObject.activeInHierarchy) return;
        if (a.Skeleton && a.Skeleton.vomitEffectUI) a.Skeleton.vomitEffectUI.ShowVomitOverlay();
        if (a.Santa && localBite) localBite.playerBiten();
    }
}
