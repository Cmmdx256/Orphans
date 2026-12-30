using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class Game
{
    ChaseMusic chase;
    Image[] overlays;
    float[] savedAlpha;
    bool[] blockedBlood;
    bool wounded, foreignHit, foreignBite;

    void InitializeEffects()
    {
        chase = new ChaseMusic(brain, mother);
        overlays = U.FindObjectsOfType<Image>(true).Where(i => i && i.transform.parent &&
            i.transform.parent.name.StartsWith("BloodScreens", System.StringComparison.Ordinal) &&
            i.name is "BloodScreen" or "BloodScreenDay4" or "BloodScreenPlayerHit" or "BloodScreenBiten").ToArray();
        blockedBlood = new bool[overlays.Length];
        savedAlpha = new float[overlays.Length];
    }

    // On her feet and running somebody down, or behind them in a crawl space. Shot or frozen she hunts nobody.
    bool Chasing => GrannyWits.Hunts(brain, wits);

    // The two nibbles in Enemy.Prompt identify the hunted slots, zero means idle. LightFlags tells
    // whether Granny is running somebody down: she goes on looking for a while after the music ends.
    Pose EnemyPose(int flags)
    {
        ushort targets = players.Hunts;
        return At(brain.transform,flags) with { Prompt = targets, LightFlags = (byte)(Chasing ? 1 : 0), HeadHeight = (byte)(wits?.Bent > 0 ? 1 : 0) };
    }

    void LocalEffects(Frame f)
    {
        if (chase == null) return;
        int listener = observing ? watching : room.Slot;
        int targets = room.Host ? players.Hunts : f.Enemy.Prompt;
        bool running = !requested && !end.enDayStart && f.Day == day && f.Stage == Phase.Play;
        if (!running) targets = 0;
        if (!f.Alive(listener)) listener = -1;
        bool chasing = room.Host ? Chasing : f.Enemy.LightFlags != 0;
        chase.Tick(HuntMusic.Hears(listener, CoopState.Hunted(targets, false), chasing, running ? Grandpa.Current?.Hunted ?? -1 : -1),
            listener >= 0 && CoopState.Hunted(targets, true) == listener, reaction != Hit.None);
        // A new shared day is not evidence that this player was injured.
        if (reaction != Hit.None || f.HitFor(room.Slot) != Hit.None) wounded = true;
        bool mine = reaction != Hit.None, others = attackVictim > 0 && !mine;
        for (int i=0;i<overlays.Length;i++)
        {
            var image = overlays[i];
            if (!image) continue;
            bool local = image.name switch
            {
                "BloodScreenDay4" => wounded,
                // The game's own marks only stand for the time these pictures fade.
                "BloodScreenPlayerHit" => CoopState.OwnEffect(image.gameObject.activeSelf, mine, others, ref foreignHit),
                "BloodScreenBiten" => CoopState.OwnEffect(image.gameObject.activeSelf, mine, others, ref foreignBite),
                _ => true // A trap closes only on the player of this computer.
            };
            SetBloodBlocked(i, observing || !local);
        }
    }

    void SetBloodBlocked(int i, bool block)
    {
        if (!overlays[i] || !block && !blockedBlood[i]) return;
        var canvas = overlays[i].canvasRenderer;
        if (!blockedBlood[i]) savedAlpha[i] = canvas.GetAlpha();
        canvas.SetAlpha(block ? 0 : savedAlpha[i]);
        blockedBlood[i] = block;
    }

    void RestoreEffects()
    {
        if (overlays != null)
            for (int i=0;i<overlays.Length;i++) SetBloodBlocked(i,false);
        chase?.Dispose();
        chase = null;
    }
}

// The game starts its music from Granny's mind for the only player it knows. With others in the
// house, a mind of the mod's own or Grandpa, its fading rests and this does the same for whoever
// is hunted on this screen. The holders are always on in the game: switching one off ends it for good.
internal sealed class ChaseMusic : System.IDisposable
{
    readonly fadeUpDownGrannyHunt[] fades;
    readonly fadeUpDownGrannyHunt fade;
    readonly AudioSource hunt, house, crawl;
    readonly momSpiderSounds spider;

    internal ChaseMusic(EnemyAIGranny brain, MomSpiderHead mother)
    {
        var holders = new[] { brain.GrannyHuntMusicHolder, brain.GrannyHuntMusicHolderNightmare,
            brain.GrannyHuntMusicHolderHalloween, brain.GrannyHuntMusicHolderChristmas };
        fades = holders.Select(h => h ? h.GetComponent<fadeUpDownGrannyHunt>() : null).ToArray();
        fade = fades[GrandpaPack.Theme switch { GrandpaLook.Nightmare => 1, GrandpaLook.Halloween => 2, GrandpaLook.Christmas => 3, _ => 0 }];
        if (fade)
        {
            hunt = fade.GetComponent<AudioSource>();
            if (fade.MusicHolder) house = fade.MusicHolder.GetComponent<AudioSource>();
        }
        var web = mother ? mother.momSpiderHuntingMusic : null;
        if (web)
        {
            crawl = web.GetComponent<AudioSource>();
            spider = web.GetComponent<momSpiderSounds>();
        }
        Rest(true);
    }

    void Rest(bool rest)
    {
        foreach (var f in fades) if (f) f.enabled = !rest;
        if (spider) spider.enabled = !rest;
    }

    internal void Tick(bool hunted, bool crawled, bool caught)
    {
        float dt = Time.deltaTime;
        if (hunt)
        {
            // Under the house the game plays something else.
            bool music = house && !fade.playerSpiderCellar && PlayerPrefs.GetInt("musikOnOff") == 0;
            float under = house ? house.volume : 0;
            var (loud, rest) = HuntMusic.Step(hunt.volume, under, hunted, caught, music, fade.MaxVolumeHunt, dt);
            Play(hunt, loud);
            if (music && rest != under) house.volume = rest;
        }
        if (crawl) Play(crawl, Mathf.MoveTowards(crawl.volume, crawled ? .7f : 0, .2f * dt));
    }

    static void Play(AudioSource source, float volume)
    {
        if (source.volume != volume) source.volume = volume;
        if (volume > 0) { if (!source.isPlaying && source.isActiveAndEnabled) source.Play(); }
        else if (source.isPlaying) source.Stop();
    }

    public void Dispose() => Rest(false);
}

internal sealed partial class Session
{
    ChaseMusic soloChase;
    EnemyAIGranny soloHunter;

    // The game for one player keeps its own music until a mind of the mod's or Grandpa hunts there as well.
    void TickSoloChase(int scene)
    {
        if (scene != 3 || room != null || loading || soloWits == null && soloGrandpa == null)
        {
            soloChase?.Dispose();
            soloChase = null;
            return;
        }
        if (soloChase == null)
        {
            soloHunter = U.FindObjectsOfType<EnemyAIGranny>(true).FirstOrDefault();
            if (!soloHunter) return;
            soloChase = new ChaseMusic(soloHunter, null);
        }
        if (!soloHunter) return;
        bool over = soloHunter.playerGetCaught || soloHunter.PlayerDead || soloHunter.PlayerEscaped;
        soloChase.Tick(!over && (GrannyWits.Hunts(soloHunter, soloWits) || soloGrandpa?.Hunted == 0), false, over);
    }
}
