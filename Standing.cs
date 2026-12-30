using System.Linq;
using UnityEngine;
using U = UnityEngine.Object;
using Hero = UnityStandardAssets.Characters.FirstPerson.FirstPersonController_Egen;

namespace Orphans;

internal sealed partial class Game
{
    // The player of this computer walks by themselves: not hit, not spectating, not on the way to the next day.
    internal bool Upright => !observing && reaction == Hit.None && !requested;
    // A host who has escaped never wakes again, but the others still play in this house.
    internal bool Overseeing => room.Host && observing && !requested && !end.enDayStart;
}

// The game stands its player up when he is struck. Under a table or in a tunnel there is no room for that: the roof
// pushed him onto the table, or a step to the side and out from under her hands. He stays down until he is on his
// feet again.
internal static class LowRoof
{
    static bool patched;
    static Hero hero;
    static playerCrawl owed;

    internal static void Watch(Hero of)
    {
        hero = of;
        if (patched) return;
        patched = true;
        try
        {
            new HarmonyLib.Harmony("orphans.lowroof").Patch(HarmonyLib.AccessTools.Method(typeof(playerCrawl), nameof(playerCrawl.standUp)),
                prefix: new HarmonyLib.HarmonyMethod(typeof(LowRoof), nameof(Stands)));
        }
        catch (System.Exception e) { Plugin.Output.LogWarning("Somebody struck under a low roof is stood up there. " + e); }
    }

    static bool Stands(playerCrawl __instance)
    {
        var body = hero ? hero.character : null;
        if (!body || !body.enabled || !hero.gameObject.activeInHierarchy || !__instance.PlayerHukarSig || __instance.player != hero.gameObject) return true;
        // Two players' heights of air above the middle of somebody who crouches are enough to stand.
        var from = hero.transform.position;
        if (!Physics.SphereCast(from, body.radius * hero.transform.lossyScale.x * .8f, Vector3.up, out _, 1.9f, 1 | 1 << 17, QueryTriggerInteraction.Ignore)) return true;
        owed = __instance;
        return false;
    }

    // free: he walks by himself again.
    internal static void Tick(bool free)
    {
        if (!owed || !free) return;
        var legs = owed;
        if (!legs.PlayerHukarSig) { owed = null; return; }
        if (!Stands(legs)) return;
        owed = null;
        legs.standUp();
        // In his bed he has been standing all night: no getting up from the knees in front of his eyes.
        var motion = legs.player.GetComponent<Animation>();
        var rise = motion ? motion["PlayerReserSig"] : null;
        if (rise) rise.normalizedTime = 1;
    }
}

internal sealed partial class Session
{
    LyingWatch lying;
    Hero lyingHero;
    coffinButton lyingCoffin;
    EnemyAIGranny lyingGranny;
    startNewDay lyingDays;
    float nextLying, lyingDawn;
    int lyingDay;
    bool lyingAway;

    // Every player looks after their own body, alone and in a room.
    void TickStanding(int scene)
    {
        Impact.InRoom = room != null;
        if (scene == 3) { Impact.Watch(); Impact.Tick(Time.deltaTime); }
        if (scene != 3 || room != null && game == null) { lying = null; return; }
        if (lying == null || !lyingHero)
        {
            if (Time.unscaledTime < nextLying) return;
            nextLying = Time.unscaledTime + .5f;
            lyingHero = U.FindObjectsOfType<Hero>(true).FirstOrDefault();
            lyingCoffin = U.FindObjectsOfType<coffinButton>(true).FirstOrDefault();
            lyingGranny = U.FindObjectsOfType<EnemyAIGranny>(true).FirstOrDefault();
            lyingDays = U.FindObjectsOfType<startNewDay>(true).FirstOrDefault();
            if (!lyingHero || !lyingDays) return;
            lying = new LyingWatch();
            LowRoof.Watch(lyingHero);
            lyingDay = (int)lyingDays.daysCounter;
            lyingAway = false;
        }
        var body = lyingHero.character;
        if (!body) return;
        bool up = lyingHero.gameObject.activeInHierarchy && !lyingHero.playerCaught && !lyingHero.playerEscape && (game == null || game.Upright);
        LowRoof.Tick(up && !lyingHero.ragdollIsHere);
        if (lying.Stuck(Time.time, up, lyingHero.playerLandHard, body.enabled)) GetUp(lyingHero);
        int today = (int)lyingDays.daysCounter;
        if (today == lyingDay || game?.Overseeing != true) lyingDawn = Time.time;
        // Her fallen body is cleared as the day begins, so an escaped host gives that a moment.
        if (today != lyingDay && (up || Time.time - lyingDawn > 5))
        {
            lyingDay = today;
            if (room == null || room.Host) Revive(lyingGranny);
        }
        if (!up) lyingAway = true;
        else if (lyingAway && body.enabled && !(lyingCoffin && lyingCoffin.PlayerHiding))
        {
            lyingAway = false;
            // A day that ends in a coffin took crouching, dropping and shooting away for good.
            if (!lyingCoffin) return;
            if (lyingCoffin.crouchButton) lyingCoffin.crouchButton.SetActive(true);
            if (lyingCoffin.dropButtonHolder) lyingCoffin.dropButtonHolder.SetActive(true);
            if (lyingCoffin.shootGunButtonHolder) lyingCoffin.shootGunButtonHolder.SetActive(true);
        }
    }

    // Shot late in the evening she lay there, or was gone, for up to two minutes of the next day.
    static void Revive(EnemyAIGranny granny)
    {
        if (!granny || !(granny.hitByGun || granny.hitByArrow || granny.hitByCar || granny.freeze)) return;
        var back = U.FindObjectsOfType<grannyRestart>(true).FirstOrDefault();
        if (!back) return;
        // Her fallen body would send her away once more when it is cleared.
        foreach (var fallen in new[] { granny.grannyRagdoll, granny.grannyForceRagdoll, granny.grannyFreezedoll })
            if (fallen && GameObject.Find(fallen.name + "(Clone)") is { } left && left) U.Destroy(left);
        back.startTimer2 = false;
        back.timerCount = 0;
        back.startTimer = true;
    }

    // What the game does itself three and a half seconds after a hard landing.
    static void GetUp(Hero hero)
    {
        hero.resetPlayerMovement();
        hero.playerLandHard = hero.resetSwipeToZero = false;
        hero.character.enabled = true;
        hero.m_WalkSpeed = 6;
        if (hero.landHardSound) hero.landHardSound.SetActive(false);
        var fall = hero.playerLandAnim ? hero.playerLandAnim.GetComponent<Animation>() : null;
        var clip = fall ? fall["playerLandBad"] : null;
        if (clip == null) return;
        // Its last picture is the player on their feet.
        fall.Play("playerLandBad");
        clip.time = clip.length;
        fall.Sample();
        fall.Stop();
    }
}
