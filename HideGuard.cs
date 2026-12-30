using System;
using System.Collections.Generic;
using UnityEngine;
using Hero = UnityStandardAssets.Characters.FirstPerson.FirstPersonController_Egen;
using U = UnityEngine.Object;

namespace Orphans;

// What the player of this computer sees from a hiding place, and which hiding places are within reach.
internal sealed class HideGuard
{
    readonly List<(GameObject button, Collider zone, Func<bool> inside)> hides = new();

    // Everybody the mod adds stands on a layer of its own. The cameras under the beds, in the coffins
    // and in the car were made for one player and leave it out, and so do the eyes of the fallen body,
    // which is made anew for every death.
    internal static void OpenEyes(Hero hero)
    {
        foreach (var eye in U.FindObjectsOfType<Camera>(true)) Open(eye);
        foreach (var fallen in new[] { hero.playerRagdoll ? hero.playerRagdoll.gameObject : null, hero.playerRagdollSP })
            if (fallen) foreach (var eye in fallen.GetComponentsInChildren<Camera>(true)) Open(eye);
    }

    static void Open(Camera eye)
    {
        if ((eye.cullingMask & 1) != 0) eye.cullingMask |= 1 << 2;
    }

    internal HideGuard()
    {
        var bed = U.FindObjectOfType<bedButton>(true);
        var bed2 = U.FindObjectOfType<bedButton2>(true);
        var bed3 = U.FindObjectOfType<bedButton3>(true);
        var coffin = U.FindObjectOfType<coffinButton>(true);
        var yard = U.FindObjectOfType<coffinButtonBackyard>(true);
        foreach (var t in U.FindObjectsOfType<bedTrigger>(true))
        {
            var button = t.button;
            var zone = t.GetComponent<Collider>();
            if (!button || !zone) continue;
            Func<bool> inside = bed && button == bed.gameObject ? () => bed.PlayerHiding
                : bed2 && button == bed2.gameObject ? () => bed2.PlayerHiding
                : bed3 && button == bed3.gameObject ? () => bed3.PlayerHiding
                : coffin && button == coffin.gameObject ? () => coffin.PlayerHiding
                : yard && button == yard.gameObject ? () => yard.PlayerHiding
                : null;
            if (inside != null) hides.Add((button, zone, inside));
        }
    }

    // The game takes the button of a bed or a coffin away when the player walks off. Whoever is put
    // somewhere else while standing there, a dead player for one, would keep it and could hide from
    // anywhere in the house.
    internal void Tick(Hero hero, bool gone)
    {
        var body = hero.character;
        foreach (var (button, zone, inside) in hides)
        {
            if (!button || !button.activeSelf || inside()) continue;
            if (!gone && body && body.enabled && hero.gameObject.activeInHierarchy && zone && Near(zone, body)) continue;
            button.SetActive(false);
        }
    }

    // The end of a day takes a while to fade. Whoever the mod added stays in the picture until it is black.
    internal static bool Dark(endDay end) => end && end.blackScreenTexture && end.blackScreenTexture.isActiveAndEnabled &&
        end.blackScreenTexture.canvasRenderer.GetAlpha() > .98f;

    // A little wider than the zone itself, so that the edge of it does not flicker.
    internal static bool Near(Collider zone, Collider body)
    {
        var area = zone.bounds;
        area.Expand(.6f);
        return area.Intersects(body.bounds);
    }

    // The game asks the controller whether the player stands, and the controller answers for its last
    // move alone. A push to the side and nothing else counted as falling, and a second of it as a
    // deadly fall. It also carried the player up onto whatever stood in the way.
    internal static void Nudge(Hero hero, Vector3 side)
    {
        var body = hero.character;
        bool stood = body.isGrounded;
        float step = body.stepOffset;
        body.stepOffset = 0;
        body.Move(stood ? side + Vector3.down * .3f : side);
        body.stepOffset = step;
    }
}

// Alone the day belongs to the game. What the evening left behind must not reach the player in his bed: a blow that
// came too late struck him as he got up, and one that came while the day was ending left him without a picture.
internal sealed class Dawn
{
    readonly Hero hero;
    readonly playerCaught caught;
    readonly endDay ending;
    readonly startNewDay days;
    int day;
    bool waking;
    float unseen;

    internal Dawn(Hero hero)
    {
        this.hero = hero;
        caught = hero.GetComponent<playerCaught>();
        ending = U.FindObjectOfType<endDay>(true);
        days = U.FindObjectOfType<startNewDay>(true);
        day = days ? (int)days.daysCounter : 0;
    }

    internal void Tick()
    {
        if (!caught || !ending || !days) return;
        int today = (int)days.daysCounter;
        if (today != day) { day = today; waking = true; }
        if (waking)
        {
            caught.grannyTakePlayer = caught.spiderBitePlayer = caught.momSpiderEat = caught.playerFallDead = false;
            waking = !hero.gameObject.activeInHierarchy || ending.enDayStart;
        }
        if (Camera.allCamerasCount > 0 || !hero.gameObject.activeInHierarchy || hero.playerCaught || hero.ragdollIsHere ||
            hero.playerEscape || ending.enDayStart) { unseen = 0; return; }
        if ((unseen += Time.unscaledDeltaTime) < .3f) return;
        unseen = 0;
        Plugin.Output.LogWarning("The player's camera was off. Turning it on.");
        if (hero.footstepScriptHolder) hero.footstepScriptHolder.SetActive(true);
    }
}

internal sealed partial class Session
{
    HideGuard soloHides;

    // Alone the mod only looks on, but its figures must be seen from under a bed too, and the
    // hiding place someone died in must not follow into the next day.
    void TickSoloHides(int scene)
    {
        if (scene != 3 || room != null || loading)
        {
            soloHides = null;
            soloHero = null;
            soloDawn = null;
            return;
        }
        if (!Compatibility.Supported) return;
        if (soloHides == null)
        {
            soloHero = U.FindObjectOfType<Hero>(true);
            if (!soloHero) return;
            soloHides = new HideGuard();
            HideGuard.OpenEyes(soloHero);
        }
        if (!soloHero) return;
        soloHides.Tick(soloHero, soloHero.playerCaught);
        (soloDawn ??= new Dawn(soloHero)).Tick();
    }

    Hero soloHero;
    Dawn soloDawn;
}
