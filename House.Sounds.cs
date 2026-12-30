using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;
using UnityEngine.Audio;
using U = UnityEngine.Object;

namespace Orphans;

// The native game plays a sound only where the player pressed the button or walked. The
// computer that plays one of these reports the clip and the place; the others play it
// there with their own copy of the clip. A replay is only a sound, never a noise for her.
// Doors need none of this: they sound from their own animation, which is shared.
internal sealed partial class House
{
    sealed class Sounding
    {
        public AudioClip Clip;
        public bool Grouped;
    }

    // Heard without a play call: an object switched on with its sound (the elevator, a secret
    // door, a spray), or one that runs while a player keeps at it (pouring fuel, the winch).
    sealed class Watched
    {
        public AudioSource Source;
        public bool Held, On;
        public float Next;
    }

    readonly Dictionary<uint, Sounding> sounds = new();
    readonly SoundMemory heardSounds = new(), passedSounds = new();
    readonly Dictionary<int, (DropThud Thud, AudioSource Source, AudioClip Clip, Transform Item)> thuds = new();
    readonly Dictionary<int, float> itemThuds = new();
    readonly List<int> landed = new();
    readonly List<AudioSource> speakers = new();
    readonly Budget ownSounds = new(8, 16);
    readonly Budget[] guestSounds = Enumerable.Range(0, Frame.MaxPlayers).Select(_ => new Budget(8, 16)).ToArray();
    readonly HashSet<string> silentSources = new();
    readonly List<Watched> watched = new();
    readonly Dictionary<(int Slot, uint Clip), (AudioSource Speaker, float Until)> holding = new();
    readonly List<(int, uint)> released = new();
    AudioMixerGroup effectsMixer;
    float quietUntil;
    int soundDay, nextSpeaker;

    static uint ClipKey(AudioClip clip) => Key("clip:" + clip.name + ":" + clip.samples + ":" + clip.frequency);

    void RegisterClip(AudioClip clip, bool grouped)
    {
        if (clip) sounds.TryAdd(ClipKey(clip), new Sounding { Clip = clip, Grouped = grouped });
    }

    // The clips these scripts can play. Grouped scripts pick one of several at random.
    void Clips<T>(bool grouped = false, string skip = "", T extra = null) where T : MonoBehaviour
    {
        var left = skip.Split(' ');
        var fields = typeof(T).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(p => !left.Contains(p.Name) && (p.PropertyType == typeof(AudioClip) ||
                p.PropertyType == typeof(Il2CppReferenceArray<AudioClip>))).ToArray();
        // One script that cannot be read must not stop the round from starting.
        try
        {
            var scripts = U.FindObjectsOfType<T>(true).ToList();
            if (extra) scripts.Add(extra);
            foreach (var script in scripts)
                foreach (var field in fields)
                {
                    var value = field.GetValue(script);
                    if (value is AudioClip clip) RegisterClip(clip, grouped);
                    else if (value is Il2CppReferenceArray<AudioClip> list)
                        foreach (var one in list) RegisterClip(one, grouped);
                }
        }
        catch (Exception e) { Plugin.Output.LogWarning($"Sounds of {typeof(T).Name} are not shared: {e.Message}"); }
    }

    // The round goes on without the shared sounds rather than not at all.
    void InitSounds()
    {
        try { FindSounds(); }
        catch (Exception e)
        {
            watched.Clear();
            Plugin.Output.LogWarning("Sounds are not shared this round. " + e.GetType().Name + ": " + e.Message);
        }
    }

    void FindSounds()
    {
        // Left out: what only the player concerned hears, footsteps, and the car doors,
        // which the car code already plays for everyone.
        Clips<soundEffects>(skip: "PCaught PCaughtNightmare exitDoorOpen playerHit hukaSig stand landSound landBRSound landJumpSound manakin inCar outCar");
        Clips<PickUp>(); Clips<PickUpNew>(); Clips<openDoors>(); Clips<DeliverShotgunParts>(); Clips<seeBearTrap>();
        Clips<GrannyHear>(); Clips<freezeTrap>(); Clips<plaskLjudTrigger>(); Clips<plaskTriggerSpiderCellar>();
        // A trap someone lays later has these two clips too.
        var laid = trapSource && trapSource.bearTrap ? trapSource.bearTrap.GetComponent<BearTrap>() : null;
        Clips<BearTrap>(extra: laid);
        Clips<KartongMakeSound>(true); Clips<objectSoundAndDestroys>(true); Clips<PlanksMakesSound>(true);
        Clips<objectFallFloor>(); Clips<objectsFallFloorTavla>(true); Clips<ObjectFallFloorMultiple>(true);
        Clips<ObjectFallFloorDestroys>(); Clips<ljusstakeFallFloar>(); Clips<boxFall>(); Clips<onlySound>();
        Clips<disableKinematic>(); Clips<pushGaller>(); Clips<stopGranny>(); Clips<bomDestroyTrigger>();
        Clips<moveTunnellock>(); Clips<giljotinTrigger>(); Clips<arrowFalls>(); Clips<crowArrowShotEat>();
        Clips<CrowControl>(true); Clips<ratController>(); Clips<ratBite>(); Clips<shootSpiderButton>();
        Clips<SkjutplattaDoor>(); Clips<elevatorController>(); Clips<klockaRinger>(); Clips<spiderSoundEffects>();
        Clips<GrannyBreak>(); Clips<GrannyFreeze>(); Clips<playSkiva>(); Clips<deactivateIceBreakSound>();
        Clips<camLampBlink>(true); Clips<hideSound>(); Clips<GrannySounds>(); Clips<vevarBrunnLjud>();
        InitWatched();
        // The same mixer as the game's own effects, so its volume setting counts.
        var effects = U.FindObjectOfType<soundEffects>(true);
        if (effects && effects.audio) effectsMixer = effects.audio.outputAudioMixerGroup;
        // Things settle while the round or a new day starts.
        quietUntil = Time.realtimeSinceStartup + 5;
        soundDay = room.State.Day;
        Plugin.Output.LogInfo($"House sounds: {sounds.Count} shared clips");
    }

    // The generic GetComponentInParent throws in this game.
    static bool OnCamera(Transform t)
    {
        for (; t; t = t.parent) if (t.GetComponent<Camera>()) return true;
        return false;
    }

    void InitWatched()
    {
        watched.Clear();
        foreach (var source in U.FindObjectsOfType<AudioSource>(true))
        {
            if (!source || !source.playOnAwake || source.loop || source.spatialBlend <= 0 ||
                source.gameObject.activeInHierarchy || Personal(source.transform) || OnCamera(source.transform)) continue;
            // The car code switches the car's sounds for everyone, and an ending is one player's own.
            var path = Path(source.transform);
            if (!path.Contains("GameOver") && !path.Contains("/Car#") && !path.Contains("CarSensor")) Watch(source);
        }
        // What a player does with their own hands, which others near them hear too.
        var night = U.FindObjectOfType<endDay>(true);
        if (night) Watch(night.spraySoundHolder);
        var fuel = U.FindObjectOfType<fillingFuel>(true);
        if (fuel) Watch(fuel.fillingGasSoundHolder, true);
        foreach (var winch in U.FindObjectsOfType<vevarBrunnLjud>(true)) Watch(winch.audioSource, true);
    }

    void Watch(GameObject holder, bool held = false)
    {
        if (holder) foreach (var source in holder.GetComponentsInChildren<AudioSource>(true)) Watch(source, held);
    }

    void Watch(AudioSource source, bool held = false)
    {
        if (!source || !source.clip || watched.Any(w => w.Source == source)) return;
        RegisterClip(source.clip, false);
        watched.Add(new Watched { Source = source, Held = held, On = source.gameObject.activeInHierarchy });
    }

    static bool hearing, replaying;

    static void PatchSounds(Harmony harmony)
    {
        try
        {
            harmony.Patch(AccessTools.Method(typeof(AudioSource), nameof(AudioSource.PlayOneShot), new[] { typeof(AudioClip) }),
                prefix: new HarmonyMethod(typeof(House), nameof(BeforeSound)),
                finalizer: new HarmonyMethod(typeof(House), nameof(AfterSound)));
            harmony.Patch(AccessTools.Method(typeof(AudioSource), nameof(AudioSource.PlayOneShot), new[] { typeof(AudioClip), typeof(float) }),
                prefix: new HarmonyMethod(typeof(House), nameof(BeforeScaledSound)));
            // Her laugh, which only the computer that runs her plays.
            harmony.Patch(AccessTools.Method(typeof(GrannySounds), nameof(GrannySounds.grannySkrattar)),
                prefix: new HarmonyMethod(typeof(House), nameof(BeforeLaugh)));
        }
        catch (Exception e) { Plugin.Output.LogWarning("Sounds are not shared: " + e.Message); }
    }

    // One overload may call the other: decide once.
    static bool BeforeSound(AudioSource __instance, AudioClip __0)
    {
        bool play = Hear(__instance, __0, 1);
        hearing = true;
        return play;
    }
    static bool BeforeScaledSound(AudioSource __instance, AudioClip __0, float __1) => hearing || Hear(__instance, __0, __1);
    static void AfterSound() => hearing = false;
    static bool BeforeLaugh(GrannySounds __instance)
    {
        var h = PlayingHouse;
        if (h == null || !__instance || !__instance.skratt) return true;
        try { return h.Share(__instance.skratt, __instance.transform.position, 1, null, Time.realtimeSinceStartup); }
        catch (Exception e)
        {
            h.SoundFailed(e);
            return true;
        }
    }

    static bool Hear(AudioSource source, AudioClip clip, float scale)
    {
        var h = PlayingHouse;
        if (h == null || replaying || !source || !clip) return true;
        try { return h.Sounds(source, clip, scale); }
        catch (Exception e)
        {
            h.SoundFailed(e);
            return true;
        }
    }

    void SoundFailed(Exception e)
    {
        if (silentSources.Add("error")) Plugin.Output.LogWarning("Sound sharing failed: " + e.Message);
    }

    // Someone who joins later is shown what was done before, without hearing it all at once.
    bool CatchingUp => !synced && room.JoinedLate;

    // False keeps the game from playing what has just been heard.
    bool Sounds(AudioSource source, AudioClip clip, float scale)
    {
        if (!source.isActiveAndEnabled)
        {
            // Unity drops it with a warning that names nothing. Say once what it was.
            if (silentSources.Count < 24 && silentSources.Add(source.name + "/" + clip.name))
                Plugin.Output.LogInfo($"Silent source: {clip.name} on {source.name}");
            return true;
        }
        float now = Time.realtimeSinceStartup;
        // Every computer drops its own copy, so a thud needs no report.
        if (source.GetComponent<HandObjectFalls>()) return !CatchingUp && Thud(source.GetInstanceID(), now);
        return Share(clip, source.transform.position, source.volume * scale, source.transform, now);
    }

    // This computer's game plays a shared clip. False: another player's report of it has just
    // been played here.
    bool Share(AudioClip clip, Vector3 at, float volume, Transform source, float now)
    {
        uint key = ClipKey(clip);
        if (replaying || !sounds.TryGetValue(key, out var sound)) return true;
        if (CatchingUp) return false;
        uint group = sound.Grouped && source ? Key(Path(source)) : 0;
        if (!heardSounds.Own(key, group, at.x, at.y, at.z, now)) return false;
        Report(key, group, at, volume, now);
        return true;
    }

    void Report(uint key, uint group, Vector3 at, float volume, float now, bool held = false)
    {
        if (!synced || now < quietUntil || !InBounds(at) || volume <= .01f) return;
        // A guest only speaks for what happens around itself. The host runs everything else.
        if (!room.Host && (!room.State.Alive(room.Slot) || (at - player.position).sqrMagnitude > 100)) return;
        if (!ownSounds.TryTake(Environment.TickCount64)) return;
        byte percent = (byte)Math.Clamp((int)MathF.Round(volume * 100), 1, 200);
        room.Send(new Change(Op.Sound, key, new Pose(at.x, at.y, at.z, 0, (byte)room.Slot)
            { LampPower = percent, Held = group, HeadHeight = (byte)(held ? 1 : 0) }));
    }

    // True: the host passes it on to the other guests.
    bool ReadSound(int source, Change e)
    {
        var p = e.Data;
        if (!synced || !sounds.TryGetValue(e.Id, out var sound) || !InBounds(Point(p)) ||
            p.LampPower is 0 or > 200 || p.HeadHeight > 1 || p.Held > uint.MaxValue || p.Flags >= Frame.MaxPlayers) return false;
        float now = Time.realtimeSinceStartup;
        if (room.Host)
        {
            if (p.Flags != source || !Nearby(source, Point(p), 14) ||
                !guestSounds[source].TryTake(Environment.TickCount64)) return false;
        }
        else if (source != 0 || p.Flags == room.Slot) return false;
        if (p.HeadHeight == 1)
        {
            Hold(p.Flags, e.Id, sound.Clip, Point(p), p.LampPower / 100f, now);
            return room.Host;
        }
        if (heardSounds.Reported(e.Id, (uint)p.Held, p.X, p.Y, p.Z, now, p.Flags))
            Replay(sound.Clip, Point(p), p.LampPower / 100f);
        return room.Host && passedSounds.Reported(e.Id, (uint)p.Held, p.X, p.Y, p.Z, now, source);
    }

    void Replay(AudioClip clip, Vector3 at, float volume)
    {
        if (!clip) return;
        var speaker = speakers.FirstOrDefault(s => s && !s.isPlaying);
        if (!speaker && speakers.Count < 12) speakers.Add(speaker = NewSpeaker());
        else if (!speaker) speaker = speakers[nextSpeaker++ % speakers.Count];
        if (!speaker) return;
        speaker.transform.position = at;
        replaying = true;
        try { speaker.PlayOneShot(clip, volume); }
        finally { replaying = false; }
    }

    AudioSource NewSpeaker()
    {
        var speaker = new GameObject("OrphansSound") { layer = 2 }.AddComponent<AudioSource>();
        speaker.playOnAwake = false;
        speaker.spatialBlend = 1;
        speaker.dopplerLevel = 0;
        speaker.minDistance = 2;
        speaker.maxDistance = 60;
        if (effectsMixer) speaker.outputAudioMixerGroup = effectsMixer;
        return speaker;
    }

    // Another player keeps at it. It runs here for as long as they report it.
    void Hold(int slot, uint key, AudioClip clip, Vector3 at, float volume, float now)
    {
        // At the same winch this computer's own game plays it already.
        foreach (var w in watched)
            if (w.Held && w.On && w.Source && ClipKey(w.Source.clip) == key && (w.Source.transform.position - at).sqrMagnitude < 4) return;
        holding.TryGetValue((slot, key), out var h);
        var speaker = h.Speaker ? h.Speaker : NewSpeaker();
        speaker.transform.position = at;
        speaker.volume = volume;
        if (!speaker.isPlaying)
        {
            speaker.clip = clip;
            speaker.loop = true;
            speaker.Play();
        }
        holding[(slot, key)] = (speaker, now + HeldSound.Keep);
    }

    void WatchSounds(float now)
    {
        foreach (var w in watched)
        {
            var source = w.Source;
            if (!source) continue;
            bool on = source.isActiveAndEnabled && (!w.Held || source.isPlaying) && source.clip;
            if (on && w.Held && now >= w.Next)
            {
                w.Next = now + HeldSound.Every;
                if (!CatchingUp) Report(ClipKey(source.clip), 0, source.transform.position, source.volume, now, true);
            }
            else if (on && !w.Held && !w.On && !Share(source.clip, source.transform.position, source.volume, null, now)) source.Stop();
            w.On = on;
        }
        foreach (var (id, h) in holding)
            if (now > h.Until) released.Add(id);
        foreach (var id in released)
        {
            if (holding[id].Speaker) U.Destroy(holding[id].Speaker.gameObject);
            holding.Remove(id);
        }
        released.Clear();
    }

    // A dropped thing's own thud: true lets the game play it.
    bool Thud(int source, float now)
    {
        if (thuds.TryGetValue(source, out var t) && !t.Thud.Over(now)) return t.Thud.Allow();
        if (itemThuds.Count >= 256) itemThuds.Clear();
        itemThuds[source] = now;
        return true;
    }

    // Watches a thing that was just let go here or elsewhere. The game plays its thud only
    // when it meets a floor after it appeared, which a copy often does not do.
    void Dropped(Item item) => Dropped(item.Loose);

    internal void Dropped(Transform thing)
    {
        if (!synced || !thing) return;
        var fall = thing.GetComponentsInChildren<HandObjectFalls>(true).FirstOrDefault();
        if (!fall) return;
        var source = fall.GetComponent<AudioSource>();
        var clip = fall.ObjectLjud;
        if (!source || !clip) return;
        float now = Time.realtimeSinceStartup;
        int id = source.GetInstanceID();
        float before = itemThuds.TryGetValue(id, out float heard) ? heard : float.NegativeInfinity;
        thuds[id] = (new DropThud(now, Height(thing), before), source, clip, thing);
    }

    static float Height(Transform item)
    {
        const float above = .2f, none = 40;
        float low = none;
        foreach (var hit in Physics.RaycastAll(item.position + Vector3.up * above, Vector3.down, none, ~0, QueryTriggerInteraction.Ignore))
            if (hit.collider && !hit.collider.transform.IsChildOf(item) && hit.distance < low) low = hit.distance;
        return low < none ? MathF.Max(0, low - above) : 1;
    }

    void TickSounds(float now)
    {
        if (soundDay != room.State.Day)
        {
            soundDay = room.State.Day;
            quietUntil = now + 4;
            thuds.Clear();
        }
        WatchSounds(now);
        if (thuds.Count == 0) return;
        foreach (var (id, t) in thuds)
        {
            if (!t.Item || !t.Item.gameObject.activeInHierarchy) { landed.Add(id); continue; }
            if (!t.Thud.Heard && t.Source && t.Source.isPlaying) t.Thud.Allow();
            else if (t.Thud.Missing(now)) Replay(t.Clip, t.Item.position, 1);
            if (t.Thud.Over(now)) landed.Add(id);
        }
        foreach (var id in landed) thuds.Remove(id);
        landed.Clear();
    }

    internal void StopHeldSounds()
    {
        foreach (var (speaker, _) in holding.Values)
        {
            if (!speaker) continue;
            speaker.Stop();
            U.Destroy(speaker.gameObject);
        }
        holding.Clear();
        released.Clear();
    }

    void DetachSounds()
    {
        StopHeldSounds();
        foreach (var speaker in speakers) if (speaker) U.Destroy(speaker.gameObject);
        speakers.Clear();
        watched.Clear();
        thuds.Clear();
        hearing = replaying = false;
    }
}
