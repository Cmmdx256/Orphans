using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Hero = UnityStandardAssets.Characters.FirstPerson.FirstPersonController_Egen;
using U = UnityEngine.Object;

namespace Orphans;

// The sound of the moment in which her bat, his fist or the bullet of his rifle meets somebody. Whoever falls from the
// roof or is taken by a spider does not hear it. The recording lies inside the plugin, and without
// one nothing is heard and nothing goes wrong.
internal static class Impact
{
    internal const string Sound = "Orphans.Impact.wav";
    // So far into the game's own clip her hand is at the head of whoever she strikes, and so far he goes down.
    internal const float Meets = .665f, Falls = .75f;
    static AudioClip clip;
    static bool looked, patched;
    static playerCaught caught;

    static AudioClip Clip
    {
        get
        {
            if (clip || looked && clip is null) return clip;
            looked = true;
            clip = null;
            using var file = typeof(Impact).Assembly.GetManifestResourceStream(Sound);
            if (file == null) return null;
            var (samples, hz) = EncounterAudio.Read(file);
            clip = BenOEModel.Clip("Impact", samples, hz);
            if (clip) clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
            return clip;
        }
    }

    // To the player of this computer: at the ear.
    internal static void Own() => Play(default, false);
    // To somebody else, where he stands.
    internal static void At(Vector3 place) => Play(place, true);

    static void Play(Vector3 place, bool far)
    {
        try
        {
            if (!Clip) return;
            var speaker = new GameObject("Orphans impact") { layer = 2 };
            speaker.transform.position = place;
            var source = speaker.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = far ? 1 : 0;
            source.dopplerLevel = 0;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.minDistance = 4;
            source.maxDistance = 45;
            var effects = U.FindObjectsOfType<soundEffects>(true).FirstOrDefault();
            if (effects && effects.audio) source.outputAudioMixerGroup = effects.audio.outputAudioMixerGroup;
            source.PlayOneShot(clip);
            U.Destroy(speaker, clip.length + .5f);
        }
        catch (Exception e) { Plugin.Output.LogWarning("The sound of the blow is missing. " + e); }
    }

    // Whether the blow somebody gets has come that far on this screen. Her clip is the clock: it starts a little later
    // on a guest's computer. since: how long this computer knows of the blow.
    internal static bool Reached(Animation hers, float since, float mark)
    {
        if (since < .3f) return false;
        var hit = hers ? hers["Hit"] : null;
        return hit && hit.enabled && hit.weight > .3f ? hit.time >= mark || since >= mark + .5f : since >= mark;
    }

    static EnemyAIGranny granny;
    static Animation hers;
    static float since;
    static bool heard;

    // Alone Granny's blow is the game's own from beginning to end. In a room and for Grandpa the mod knows the moment.
    internal static void Tick(float dt)
    {
        if (InRoom) return;
        if (!caught) caught = U.FindObjectsOfType<playerCaught>(true).FirstOrDefault();
        if (!caught || !caught.grannyTakePlayer) { since = 0; if (caught && !caught.playerFallDead) heard = false; return; }
        if (!granny) { granny = U.FindObjectsOfType<EnemyAIGranny>(true).FirstOrDefault(); hers = granny ? granny.animationHolder.GetComponent<Animation>() : null; }
        since += dt;
        if (heard || !Reached(hers, since, Meets)) return;
        heard = true;
        Own();
    }

    internal static void Watch()
    {
        if (patched) return;
        patched = true;
        try
        {
            new Harmony("orphans.impact").Patch(AccessTools.Method(typeof(Hero), nameof(Hero.PlayerGetsCaught)),
                prefix: new HarmonyMethod(typeof(Impact), nameof(Falling)));
        }
        catch (Exception e) { Plugin.Output.LogWarning("The sound of her blow is missing. " + e); }
    }

    internal static bool InRoom;

    // The game calls this once in every frame of a blow, and only the first call throws the body. All of them turn the
    // player's camera off. One that came while the day was ending already, from a second blow, left it off: the next
    // morning began with a picture that stood still.
    static bool Falling(Hero __instance)
    {
        if (InRoom) return true;
        if (__instance.ragdollIsHere) return false;
        if (!heard && caught && caught.grannyTakePlayer) { heard = true; Own(); }
        return true;
    }
}
