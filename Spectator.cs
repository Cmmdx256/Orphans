using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class Game
{
    ushort down;
    int watching = -1;
    bool observing, wasHero, wasCaught;
    Collider[] bodies = Array.Empty<Collider>();
    MonoBehaviour[] blocked = Array.Empty<MonoBehaviour>();

    insideCarButton vehicle;

    void InitializeLocalControls()
    {
        GuardCaught();
        vehicle = U.FindObjectsOfType<insideCarButton>(true).FirstOrDefault();
    }

    static bool caughtPatched;
    static void GuardCaught()
    {
        if (caughtPatched) return;
        caughtPatched = true;
        new HarmonyLib.Harmony("orphans.room.caught").Patch(HarmonyLib.AccessTools.Method(typeof(playerCaught), "Update"),
            prefix: new HarmonyLib.HarmonyMethod(typeof(Game), nameof(BeforeCaught)));
    }

    // Whoever an enemy catches, the game marks its one player, the host. The death scene of the host
    // then began for a guest's death whenever this script ran before the mark could be taken back.
    // In a room the host decides who was caught and StartReaction sets the mark.
    static bool BeforeCaught(playerCaught __instance)
    {
        if (active == null || !active.TryGetTarget(out var g) || __instance != g.caught || g.reaction != Hit.None) return true;
        if (!__instance.grannyTakePlayer && !__instance.spiderBitePlayer && !__instance.momSpiderEat) return true;
        __instance.grannyTakePlayer = __instance.spiderBitePlayer = __instance.momSpiderEat = false;
        if (!__instance.explodingPlayer && !__instance.playerFallDead) g.hero.playerCaught = false;
        return false;
    }

    HideGuard hides;
    void GuardHides() => (hides ??= new HideGuard()).Tick(hero, observing || reaction != Hit.None);

    Collider[] shelters;
    float nextShelter;

    // The same goes for being out of sight: it ends where the hiding place ends.
    void GuardShelter()
    {
        if (!brain.playerHiding && !brain.playerInHole || Now < nextShelter || !hero.gameObject.activeInHierarchy) return;
        nextShelter = Now + .25f;
        shelters ??= U.FindObjectsOfType<hideTrigger>(true).Select(t => t.GetComponent<Collider>())
            .Concat(U.FindObjectsOfType<gardeTrigger>(true).Select(t => t.GetComponent<Collider>()))
            .Concat(U.FindObjectsOfType<crawlHoleTrigger>(true).Select(t => t.GetComponent<Collider>()))
            .Concat(U.FindObjectsOfType<crawlVentilTrumma>(true).Select(t => t.GetComponent<Collider>()))
            .Concat(U.FindObjectsOfType<hidingSpotTrigger>(true).Select(t => t.GetComponent<Collider>()))
            .Where(c => c).ToArray();
        var body = hero.character;
        if (!body || !body.enabled) return;
        foreach (var zone in shelters)
            if (zone && zone.enabled && zone.gameObject.activeInHierarchy && HideGuard.Near(zone, body)) return;
        brain.playerHiding = brain.playerInHole = false;
    }

    ulong hits;
    int attackVictim = -1;
    float unlockAttack, endAfter, hitTime;
    Hit reaction;
    GameObject rag;
    Camera fallCamera;
    bool startedFall, faded, wasFade;
    Color originalFade;
    float oldMainFov;
    const float ReactionTime = 3.6f;

    void OnNativeEvent(int source, Change change)
    {
        if (change.Op == Op.EnemyRig) { ReceiveEnemy(change, source); return; }
        if (change.Op == Op.Doll) { ReceiveDoll(change); return; }
        if (change.Op == Op.Fall)
        {
            if (change.Id >> 8 == day && !Dark) ReceiveFall(change);
            return;
        }
        if (change.Id != day || days.daysCounter != day || requested) return;
        if (change.Op == Op.Strike) { ReceiveStrike(source, change); return; }
        if (change.Op == Op.Ride) { ReceiveWish(source, (CarWish)change.Data.Flags, change.Data.X); return; }
        if (change.Op == Op.Rout)
        {
            if (!observing && reaction == Hit.None && CoopState.SameHide(change.Data, Local(), vehicle && vehicle.PlayerHiding))
                LeaveHide();
            return;
        }
        // Whom Grandpa kills the host knows by itself; nobody may claim it.
        if (room.Host && change.Op == Op.Down && source is >= 1 and < Frame.MaxPlayers && room.State.Has(source) &&
            (Hit)change.Data.Flags != Hit.Grandpa)
            KnockDown(source, (Hit)change.Data.Flags);
        if (!room.Host && source == 0 && change.Op == Op.DayEnd) pending = true;
    }

    void KnockDown(int slot, Hit cause)
    {
        if ((down & (1 << slot)) != 0 || !room.State.Alive(slot) || cause is Hit.None or > Hit.Grandpa) return;
        down |= (ushort)(1 << slot);
        hits = (room.State with { Hits = hits }).WithHit(slot, cause).Hits;
        endAfter = Time.time + 2.8f;
        nextFrame = 0;
    }

    Hit LocalHit()
    {
        if (caught.momSpiderEat) return Hit.Mother;
        if (caught.grannyTakePlayer) return Hit.Granny;
        if (caught.spiderBitePlayer) return Hit.Spider;
        if (caught.explodingPlayer) return Hit.Explosion;
        if (caught.playerFallDead) return Hit.Fall;
        // EndDay can still be fading in on a slower machine even after
        // the day counter advanced. A transition alone is not a new hit.
        return hero.playerCaught ? Hit.Other : Hit.None;
    }

    void DayEvents(Frame f)
    {
        if (days.daysCounter > day)
        {
            day = (int)days.daysCounter;
            StopObserving();
            ResetFalls();
            ClearDoll();
            LeaveBed();
            wits?.Unzone();
            players?.Reset();
            ResetRig();
            requested = pending = false;
            down = 0;
            hits = 0;
            attackVictim = playing = -1;
            nextFrame = 0;
        }
        if (requested)
        {
            if (observing) hero.enabled = false;
            SendFall();
            return;
        }
        if (days.daysCounter != day || !room.Host && f.Day < day) return;
        if (!room.Host && (f.Day > day || pending)) { FinishDay(); return; }
        bool escaped = (f.Escaped & (1 << room.Slot)) != 0;
        if (escaped && !observing) ObserveEscape();
        if (room.Host)
        {
            if (attackVictim < 0 && (brain.playerGetCaught || players.SpiderCaught || players.AtticCaught) && players.TryGetVictim(out int victim))
            {
                attackVictim = victim;
                bool spider = players.SpiderCaught;
                if (f.Has(attackVictim)) KnockDown(attackVictim, players.AtticCaught ? Hit.Spider : spider ? Hit.Mother : Hit.Granny);
                // Leave the original attack clip and target intact through impact.
                var attack = clips.FirstOrDefault(c => c.name == "Hit");
                unlockAttack = Time.time + (spider || !attack ? 2.4f : Mathf.Clamp(attack.length / Mathf.Max(.1f, Mathf.Abs(attack.speed)), 1.1f, 3.2f));
            }
            if (attackVictim >= 0 && (Time.time >= unlockAttack || !f.Has(attackVictim)))
            {
                players.ReleaseVictim(attackVictim);
                attackVictim = -1;
            }
        }
        if (attackVictim > 0 && !observing && reaction == Hit.None && end.enDayStart && day == f.Day && f.Alive(0))
        {
            end.StopAllCoroutines();
            end.enDayStart = false;
            if (end.blackScreenTexture) end.blackScreenTexture.enabled = false;
        }
        if (!observing && reaction == Hit.None)
        {
            var cause = room.Host ? (Hit)(hits & 15) : f.HitFor(room.Slot);
            if (cause == Hit.None && (!room.Host || attackVictim <= 0))
            {
                cause = LocalHit();
                // Enemy contact belongs to the host's validated sensor target.
                // A local fall or explosion still originates on this machine.
                if ((cause is Hit.Granny or Hit.Spider or Hit.Mother or Hit.Grandpa) &&
                    (!room.Host || attackVictim != 0 || LocalHidden()))
                {
                    caught.grannyTakePlayer = caught.spiderBitePlayer = caught.momSpiderEat = false;
                    hero.playerCaught = false;
                    cause = Hit.None;
                }
            }
            if (cause != Hit.None)
            {
                if (room.Host) KnockDown(0, cause);
                else if (f.Alive(room.Slot)) room.Send(new Change(Op.Down, (uint)day, new Pose(0, 0, 0, 0, (byte)cause)));
                StartReaction(cause);
            }
        }
        if (room.Host && ((f.Active & ~(down | f.Escaped)) == 0 || room.SharedDay && (down & f.Active) != 0) && Time.time >= endAfter)
        {
            if ((f.Active & ~f.Escaped) == 0)
            {
                room.Publish(f with { Stage = Phase.Won });
                return;
            }
            if (day >= 5)
            {
                room.Publish(f with { Stage = Phase.Lost, Out = down, Hits = hits });
                return;
            }
            room.Send(new Change(Op.DayEnd, (uint)day));
            FinishDay();
            return;
        }

        if (reaction != Hit.None || observing)
        {
            if (end.enDayStart)
            {
                end.StopAllCoroutines();
                end.enDayStart = false;
                if (end.blackScreenTexture) { end.blackScreenTexture.enabled = false; faded = true; }
            }
            if (reaction != Hit.None) AdvanceReaction();
            foreach (var c in blocked) if (c && c.enabled) c.enabled = false;
            if (observing) hero.enabled = false;
        }
    }

    // The native end of a day empties the coffins and the car. A bed is emptied only by its own
    // death scene, so someone hiding there when a friend dies would stay hidden all next day.
    void LeaveBed()
    {
        bool left = false;
        void Reset(GameObject under, GameObject crouch, GameObject drop, GameObject shoot, GameObject button)
        {
            left = true;
            if (under) under.SetActive(false);
            if (crouch) crouch.SetActive(true);
            if (drop) drop.SetActive(true);
            if (shoot) shoot.SetActive(true);
            if (button) button.SetActive(false);
        }
        if (hideBed && hideBed.PlayerHiding)
        { hideBed.PlayerHiding = false; Reset(hideBed.underBed,hideBed.crouchButton,hideBed.dropButtonHolder,hideBed.shootGunButtonHolder,hideBed.gameObject); }
        if (hideBed2 && hideBed2.PlayerHiding)
        { hideBed2.PlayerHiding = false; Reset(hideBed2.underBed,hideBed2.crouchButton,hideBed2.dropButtonHolder,hideBed2.shootGunButtonHolder,hideBed2.gameObject); }
        if (hideBed3 && hideBed3.PlayerHiding)
        { hideBed3.PlayerHiding = false; Reset(hideBed3.underBed,hideBed3.crouchButton,hideBed3.dropButtonHolder,hideBed3.shootGunButtonHolder,hideBed3.gameObject); }
        // The wake-up scene that follows turns the player object back on.
        if (left) brain.playerHidingUnderBed = brain.playerHiding = false;
    }

    // Granny looked in and found this player. Same steps as the game's own way out, minus the key press.
    enum HideKind { Bed, Coffin, Car }
    void Out(GameObject cover, GameObject outside, GameObject view, GameObject crouch, GameObject drop, GameObject shoot, GameObject sounds, HideKind kind)
    {
        if (cover) cover.SetActive(false);
        hero.transform.position = outside.transform.position;
        hero.gameObject.SetActive(true);
        var turn = brain.transform.position - hero.transform.position;
        hero.transform.eulerAngles = new Vector3(0, Mathf.Atan2(turn.x, turn.z) * Mathf.Rad2Deg, 0);
        if (view) view.transform.localEulerAngles = Vector3.zero;
        hero.resetMouse();
        var legs = crouch ? crouch.GetComponent<playerCrawl>() : null;
        if (legs) legs.standUp();
        if (crouch) crouch.SetActive(true);
        if (drop) drop.SetActive(true);
        if (shoot) shoot.SetActive(true);
        var noise = sounds ? sounds.GetComponent<soundEffects>() : null;
        if (!noise) return;
        if (kind == HideKind.Bed) noise.fromBed(); else if (kind == HideKind.Coffin) noise.CoffinUt(); else noise.CarOut();
    }

    void LeaveHide()
    {
        if (vehicle && vehicle.PlayerHiding)
        {
            carLeaving = true;
            carBarred = Now + 4;
            LeaveCar(true);
        }
        if (hideBed && hideBed.PlayerHiding)
        {
            hideBed.PlayerHiding = brain.playerHidingUnderBed = brain.hidingUnderBed1 = false;
            Out(hideBed.underBed, hideBed.playerPosition, hideBed.playerCam, hideBed.crouchButton, hideBed.dropButtonHolder, hideBed.shootGunButtonHolder, hideBed.soundHolder, HideKind.Bed);
        }
        if (hideBed2 && hideBed2.PlayerHiding)
        {
            hideBed2.PlayerHiding = brain.playerHidingUnderBed = brain.hidingUnderBed2 = false;
            Out(hideBed2.underBed, hideBed2.playerPosition, hideBed2.playerCam, hideBed2.crouchButton, hideBed2.dropButtonHolder, hideBed2.shootGunButtonHolder, hideBed2.soundHolder, HideKind.Bed);
        }
        if (hideBed3 && hideBed3.PlayerHiding)
        {
            hideBed3.PlayerHiding = brain.playerHidingUnderBed = brain.hidingUnderBed3 = false;
            Out(hideBed3.underBed, hideBed3.playerPosition, hideBed3.playerCam, hideBed3.crouchButton, hideBed3.dropButtonHolder, hideBed3.shootGunButtonHolder, hideBed3.soundHolder, HideKind.Bed);
        }
        if (hideCoffin && hideCoffin.PlayerHiding)
        {
            hideCoffin.PlayerHiding = brain.playerHidingInCoffin = brain.hidingInCoffin4 = false;
            if (hideCoffin.coffinLock) hideCoffin.coffinLock.transform.localEulerAngles = new Vector3(hideCoffin.lockRotXUpp, 0, 0);
            Out(hideCoffin.inCoffin, hideCoffin.playerPosition, hideCoffin.playerCam, hideCoffin.crouchButton, hideCoffin.dropButtonHolder, hideCoffin.shootGunButtonHolder, hideCoffin.soundHolder, HideKind.Coffin);
        }
        if (hideBackyard && hideBackyard.PlayerHiding)
        {
            hideBackyard.PlayerHiding = brain.playerHidingInCoffinBackyard = brain.hidingInCoffinBY = false;
            if (hideBackyard.coffinLock) hideBackyard.coffinLock.transform.localEulerAngles = new Vector3(hideBackyard.lockRotXUpp, 0, 0);
            Out(hideBackyard.inCoffin, hideBackyard.playerPosition, hideBackyard.playerCam, hideBackyard.crouchButton, hideBackyard.dropButtonHolder, hideBackyard.shootGunButtonHolder, hideBackyard.soundHolder, HideKind.Coffin);
        }
    }

    // Everything the clever Granny may learn about the players of this room.
    GrannyWits wits;
    bool routed;
    void StartWits()
    {
        if (!room.Host || !room.State.Clever || players == null) return;
        var poses = new Pose[Frame.MaxPlayers];
        ushort riders = 0;
        wits = new GrannyWits(brain, GrannyWits.Nooks(brain, false), preys =>
        {
            poses = room.Snapshot();
            var f = room.State;
            riders = f.Riders;
            for (int i = 0; i < preys.Length; i++)
            {
                var p = poses[i];
                bool there = f.Alive(i) && (down & (1 << i)) == 0 && p.Ready && (p.LightFlags & Reacting) == 0;
                preys[i] = there
                    ? new GrannyWits.Prey { In = true, Concealed = players.Concealed(i, p) || (riders & (1 << i)) != 0, Quiet = (p.Flags & 4) != 0, At = Vec(p) }
                    : default;
            }
        }, () => players.Slot, slot =>
        {
            // Whoever is in a crawl space is still in his own body. She found him, he may yet get out.
            var p = poses[slot];
            bool riding = (riders & (1 << slot)) != 0;
            if (!p.Away && !riding) { players.Uncover(slot); return; }
            // Her own thinking still puts the hiding flags back after this.
            if (slot == 0) routed = true;
            else room.Send(new Change(Op.Rout, (uint)day, new Pose(p.X, p.Y, p.Z, 0, (byte)(riding ? 1 : 0))), slot);
        }, slot => players.Chase(slot)) { Players = players };
    }

    void FinishDay()
    {
        // Preserve the fallen view and spectator target during the game's
        // fade. Restoring them here puts the dead player back in control.
        TypeChat(false);
        CloseMenu();
        requested = true;
        if (room.State.Stage == Phase.Lost && ending)
        {

            switch (System.Security.Cryptography.RandomNumberGenerator.GetInt32(4))
            {
                case 0: ending.StartCoroutine(ending.startEndScene()); break;
                case 1: ending.StartCoroutine(ending.startEndScene2()); break;
                case 2: ending.StartCoroutine(ending.startEndScene3()); break;
                case 3: ending.startEndScene4(); break;
            }
            return;
        }
        if (!end.enDayStart) end.StartCoroutine(end.EndDay());
    }

    void ObserveEscape()
    {
        if (vehicle && vehicle.PlayerHiding) LeaveCar(false);
        StartReaction(Hit.None);
        observing = true;
        hero.playerCaught = false;
        hero.enabled = false;
        foreach (var body in bodies) if (body) body.enabled = false;
        LightUp();
    }

    void StartReaction(Hit cause)
    {
        TypeChat(false);
        CloseMenu();
        // He also reaches under beds and into coffins. The death scene needs the player outside.
        if (cause == Hit.Grandpa) LeaveHide();
        reaction = cause;
        hitTime = Time.time;
        wasHero = hero.enabled;
        wasCaught = caught.enabled;
        oldMainFov = cam.fieldOfView;
        BeginView();
        if (end.blackScreenTexture)
        {
            originalFade = end.blackScreenTexture.color;
            wasFade = end.blackScreenTexture.enabled;
        }
        house.ReleaseHeld();
        blocked = controls.Concat(hero.GetComponentsInChildren<MonoBehaviour>(true)
            .Where(c => c && (c.GetIl2CppType().Name is "pickupFlashlight" or "pickupLantern")))
            .Where(c => c && c.enabled).ToArray();
        bodies = hero.GetComponentsInChildren<Collider>(true).Where(c => c && c.enabled).ToArray();
        hero.playerCaught = true;
        grip = cause == Hit.Grandpa && Grandpa.Current is { AtHand: true } ? new CaughtLook(caught) : null;
        if (cause == Hit.Granny) caught.grannyTakePlayer = true;
        else if (cause == Hit.Mother) caught.momSpiderEat = true;
        else if (cause == Hit.Spider) caught.spiderBitePlayer = true;
    }

    CaughtLook grip;

    void ClearCaught()
    {
        caught.StopAllCoroutines();
        caught.enabled = false;
        caught.grannyTakePlayer = caught.spiderBitePlayer = caught.explodingPlayer = false;
        caught.playerFallDead = caught.momSpiderEat = false;
        caught.startFOV = caught.stopFOV = false;
    }

    void AdvanceReaction()
    {
        float elapsed = Time.time - hitTime;
        // On a guest's computer the word that he has him may be here before the sight of it.
        if (reaction == Hit.Grandpa && grip == null && !startedFall && elapsed < PipeRules.Shot && Grandpa.Current is { AtHand: true }) grip = new CaughtLook(caught);
        float impact = reaction == Hit.Granny ? Impact.Falls : reaction == Hit.Mother ? .85f : reaction == Hit.Spider ? .48f : grip != null ? CaughtLook.Time : reaction == Hit.Grandpa ? PipeRules.Shot : 0;
        bool due = reaction == Hit.Granny ? Impact.Reached(motion, elapsed, impact) : elapsed >= impact;
        if (grip != null && !startedFall) grip.Step(Grandpa.Current?.Eyes ?? view.transform.position + view.transform.forward, Time.deltaTime);
        // Stop only the single-player day transition. PlayerGetsCaught creates
        // the game's physical body, impact effects and PlayerEyes camera.
        if (elapsed >= Math.Min(.42f, impact * .5f) && caught.enabled) ClearCaught();
        if (!startedFall && (due || hero.ragdollIsHere))
        {
            startedFall = true;
            grip?.End();
            ClearCaught();
            if (!hero.ragdollIsHere)
            {
                if (reaction == Hit.Mother) hero.PlayerGetsCaughtSpider();
                else hero.PlayerGetsCaught();
            }
            rag = GameObject.Find("PlayerRagdoll(Clone)");
            if (rag) fallCamera = rag.GetComponentsInChildren<Camera>(true).FirstOrDefault(c => c.name == "PlayerEyes");
            foreach (var c in bodies) if (c) c.enabled = false;
            StartFall();
            if (reaction == Hit.Grandpa) CryOut();
        }
        SendFall();
        if (elapsed < ReactionTime || room.State.AllOut) return;
        RemoveFall();
        observing = true;
        reaction = Hit.None;
        hero.enabled = false;
        hero.playerCaught = false;
        LightUp();
        cam.fieldOfView = oldMainFov;
    }

    // Her attack brings the victim's cry with it, his does not. It sits on the game's fallen
    // body, which only the one who was hit has.
    void CryOut()
    {
        var effects = U.FindObjectsOfType<soundEffects>(true).FirstOrDefault();
        if (!rag || !effects || !effects.playerHit) return;
        var cry = rag.AddComponent<AudioSource>();
        cry.playOnAwake = false;
        cry.spatialBlend = 0;
        if (effects.audio) cry.outputAudioMixerGroup = effects.audio.outputAudioMixerGroup;
        cry.PlayOneShot(effects.playerHit);
    }

    void RemoveFall()
    {
        RemoveBody();
        if (rag) { rag.SetActive(false); U.Destroy(rag); }
        rag = null;
        fallCamera = null;
        hero.ragdollIsHere = startedFall = false;
    }

    void StopObserving()
    {
        if (!observing && reaction == Hit.None) return;
        RemoveFall();
        ClearCaught();
        if (!startedFall) grip?.End();
        grip = null;
        observing = false;
        reaction = Hit.None;
        watching = -1;
        hero.playerCaught = false;
        cam.fieldOfView = oldMainFov;
        EndView();
        if (faded && end.blackScreenTexture)
        {
            end.blackScreenTexture.color = originalFade;
            end.blackScreenTexture.enabled = wasFade;
        }
        faded = false;
        foreach (var c in bodies) if (c) c.enabled = true;
        foreach (var c in blocked) if (c) c.enabled = true;
        if (caught) caught.enabled = wasCaught;
        if (hero) hero.enabled = wasHero;
    }
}
