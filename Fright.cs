using System;
using System.Linq;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

// What somebody hears of himself when he gets a fright: his own heart for a while. It is worked
// out here and not a recording.
internal static class Fright
{
    static readonly AudioClip[] clips = new AudioClip[FrightSound.Kinds];
    static readonly bool[] looked = new bool[FrightSound.Kinds];
    static int kind = -1;

    internal static void Play(float strength)
    {
        try
        {
            kind = kind < 0 ? UnityEngine.Random.Range(0, FrightSound.Kinds) : (kind + UnityEngine.Random.Range(1, FrightSound.Kinds)) % FrightSound.Kinds;
            ref var clip = ref clips[kind];
            if (!clip)
            {
                if (looked[kind] && clip is null) return;
                looked[kind] = true;
                clip = BenOEModel.Clip("Fright", FrightSound.Make(kind), FrightSound.Hz);
                if (!clip) { clip = null; return; }
                clip.hideFlags = HideFlags.DontUnloadUnusedAsset;
            }
            var speaker = new GameObject("Orphans fright") { layer = 2 };
            var source = speaker.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            var effects = U.FindObjectsOfType<soundEffects>(true).FirstOrDefault();
            if (effects && effects.audio) source.outputAudioMixerGroup = effects.audio.outputAudioMixerGroup;
            source.PlayOneShot(clip, Mathf.Clamp01(.22f + .44f * strength));
            U.Destroy(speaker, clip.length + .5f);
        }
        catch (Exception e) { Plugin.Output.LogWarning("The sound of a fright is missing. " + e); }
    }
}
