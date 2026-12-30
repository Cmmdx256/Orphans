using System;
using System.Collections.Generic;
using UnityEngine;
using Hero = UnityStandardAssets.Characters.FirstPerson.FirstPersonController_Egen;
using U = UnityEngine.Object;
using BoneController = com.ootii.Actors.BoneControllers.BoneController;
using LookAtMotor = com.ootii.Actors.BoneControllers.LookAtMotor;

namespace Orphans;

// One target per native sensor. Only native code can detect, chase and attack.
// A target change must not carry the old player's sight or proximity flags.
internal sealed class NativePlayers
{
    readonly Room room;
    internal Il2CppSystem.Collections.IEnumerator CaptureSequence;
    readonly EnemyAIGranny granny;
    readonly EnemyEye eye;
    readonly Transform player, head, center, left, right;
    readonly GameObject crouch, playerObject;
    readonly Replica[] guests = new Replica[Frame.MaxPlayers];
    readonly Hero local;
    readonly playerCaught localHit;
    readonly MomSpiderHead spider;
    readonly MomSpiderEyes spiderEye;
    readonly Transform spiderPlayer, spiderHead, spiderCenter, spiderLeft, spiderRight;
    readonly spiderControll attic;
    readonly spiderHitPlayer bite;
    readonly Transform atticPos, atticAim;
    float touchedAt = -1;
    readonly GameObject atticPlayer, bitePlayer;
    readonly Collider atticStart, atticZone;
    readonly Collider[] grannyBody, spiderBody, atticBody, localBody, privateZones;
    readonly bool[] available = new bool[Frame.MaxPlayers];
    int slot, spiderSlot, atticSlot;
    float next, nextSpider;
    int rememberedSlot = -1;
    float rememberUntil, nextSearch;
    Vector3 lastSeen;

    // Whom she crawls after. They hear that she is after them, although her eyes have lost them.
    internal int Pursued = -1;
    // She has come out of the crawl space right behind him.
    internal void Chase(int index)
    {
        if (!Eligible(index) || GrannyStunned) return;
        ForgetGranny(false);
        Bind(index);
        granny.target = granny.player;
        granny.timerSee = granny.timerBed = 0;
        granny.huntPlayer = granny.grannyIsFollow = true;
    }

    // The clever Granny keeps her own memory.
    internal bool Clever;
    internal int Slot => slot;
    readonly Collider[] burrows;
    readonly Dictionary<int, (int Slot, Bounds Area)> opened = new();

    // A disabled trigger has empty bounds. The other players still need its old extent.
    internal void OpenZone(int index, Collider zone) => opened[zone.GetInstanceID()] = (index, zone.bounds);

    internal void Cover()
    {
        opened.Clear();
        bareSlot = -1;
    }

    // Behind a curtain, under a table or beside a wardrobe the game counts a player as hiding, although anybody
    // looking that way sees them. The eyes decide there. Beds, coffins and crawl spaces do hide. The game's own
    // Granny gives up on somebody at such a place as soon as she has lost sight of them.
    internal bool Concealed(int index, Pose pose)
    {
        if (Bare(index) && !pose.Away) return false;
        return Buried(index, pose) || pose.Hidden && !Clever && index == slot &&
            (granny.huntPlayer || granny.grannyIsFollow) && Time.time - sightAt > 1.5f;
    }

    float sightAt;

    internal bool Buried(int index, Pose pose)
    {
        if (!pose.Hidden || pose.Away || index == 0 && granny.playerInHole && !Bare(index)) return pose.Hidden;
        foreach (var zone in burrows)
        {
            if (!zone || !zone.gameObject.activeInHierarchy) continue;
            bool open = opened.TryGetValue(zone.GetInstanceID(), out var found);
            if (open ? found.Slot == index : !zone.enabled) continue;
            var area = open ? found.Area : zone.bounds;
            if (pose.X > area.min.x-.7f && pose.X < area.max.x+.7f && pose.Z > area.min.z-.7f && pose.Z < area.max.z+.7f &&
                pose.Y > area.min.y-1 && pose.Y < area.max.y+2.4f) return true;
        }
        return false;
    }

    bool Investigate(bool seeing, bool striking)
    {
        if (Clever) { rememberedSlot = -1; return false; }
        if (!Eligible(slot) || GrannyStunned || !granny.isActiveAndEnabled ||
            granny.playerGetCaught || granny.PlayerDead || striking)
        {
            rememberedSlot = -1;
            return false;
        }
        var sensor = eye.myTransform ? eye.myTransform : eye.transform;
        var root = TargetRoot(slot);
        var aim = slot == 0 ? center : guests[slot].Center;
        if (seeing && ClearRay(sensor.position, aim, root, eye.layerMask.value))
        {
            rememberedSlot = slot;
            lastSeen = root.position;
            rememberUntil = Time.time + 4.5f;
            nextSearch = Time.time + .18f;
            return true;
        }
        if (rememberedSlot != slot || Time.time >= rememberUntil) return false;
        // Investigate a fixed point. Never feed a concealed player's live
        // position to navigation or manufacture a sight / attack flag.
        var nav = granny.navComponent;
        if (!nav || !nav.isActiveAndEnabled || !nav.isOnNavMesh || nav.isStopped ||
            granny.grannyLookUnderBed || granny.huntPlayer || granny.grannyIsFollow) return true;
        var delta = lastSeen - nav.transform.position;
        delta.y = 0;
        if (delta.sqrMagnitude < 1.44f)
        {
            rememberedSlot = -1;
            return false;
        }
        if (Time.time >= nextSearch && !nav.pathPending)
        {
            nextSearch = Time.time + .35f;
            if (UnityEngine.AI.NavMesh.SamplePosition(lastSeen, out var goal, 2.4f, nav.areaMask))
                nav.SetDestination(goal.position);
        }
        return true;
    }
    public ushort Hunts
    {
        get
        {
            int g = slot >= 0 && available[slot] && granny.isActiveAndEnabled && !GrannyStunned &&
                !granny.playerGetCaught && (granny.huntPlayer || granny.grannyIsFollow) ? slot : -1;
            int s = spider && spiderSlot >= 0 && available[spiderSlot] && spider.isActiveAndEnabled &&
                !spider.getShot && !SpiderCaught && spider.Hunting ? spiderSlot : -1;
            return CoopState.Hunts(g >= 0 ? g : Pursued,s);
        }
    }
    int contactTargets = -1, contactBodies;
    float nextContacts;
    bool suspendedEye, suspendedMom;
    static WeakReference<NativePlayers> active;
    public bool SpiderCaught => spider && spider.playerCaught;
    bool GrannyStunned => granny.hitByGun || granny.hitByArrow || granny.hitByPepper || granny.hitByPepperStart ||
        granny.grannyPepperReact || granny.hitByCar || granny.freeze || granny.ragdollSpawn || granny.bastuKilled;
    // The attic controller also holds playerCaught while another enemy
    // attacks. Never interpret that shared pause signal as a bite.
    public bool AtticCaught => attic && !attic.spiderDead && (attic.SpiderBitePlayer ||
        attic.playerCaught && attic.huntPlayer && !granny.playerGetCaught && !SpiderCaught);

    // Zones that belong to whoever plays on this computer: hiding places and their buttons, what
    // is in their hand, their screen and what they hear.
    static readonly Type[] personal =
    {
        typeof(ratBite), typeof(bedTrigger), typeof(hideTrigger), typeof(crawlHoleTrigger), typeof(resetPlayerInHole),
        typeof(crawlVentilTrumma), typeof(gardeTrigger), typeof(BastuTrigger), typeof(closePrisonDoorSimple), typeof(hidingSpotTrigger),
        typeof(startMomSpiderTrigger), typeof(startMomSpiderTrigger2), typeof(escapeSpiderCellarTrigger), typeof(GrannyHear),
        typeof(hideCrouchButton), typeof(inactivateButtons), typeof(CanJumpIn), typeof(CanJumpOut), typeof(remoteLocktrigger),
        typeof(placePlanka), typeof(tavelbitTrigger), typeof(DeliverShotgunParts), typeof(NeedToGetOuttrigger),
        typeof(TriggerNightSoundHigh), typeof(TriggerNightSoundLow), typeof(fadeBGsounds), typeof(fadeBGsoundsBR),
        typeof(triggerForestSound), typeof(changeMusicFromSpidercellar), typeof(playerLandBR),
        typeof(stratFallTimer)
    };
    static readonly HashSet<int> standIns = new();
    static bool guarded;

    // The bodies that stand in for the guests carry the Player tag, the enemies look for it. To these
    // zones they looked like the host: the button of a bed far away lit up and carried them there, and
    // a guest in a wardrobe hid the host as well. Ignored collision pairs did not last.
    static void GuardZones()
    {
        if (guarded) return;
        guarded = true;
        var harmony = new HarmonyLib.Harmony("orphans.zones");
        var own = new HarmonyLib.HarmonyMethod(typeof(NativePlayers), nameof(FromThisPlayer));
        harmony.Patch(HarmonyLib.AccessTools.Method(typeof(EnemyAIGranny), "OnTriggerStay"), prefix: new HarmonyLib.HarmonyMethod(typeof(NativePlayers), nameof(OnlyWatched)));
        harmony.Patch(HarmonyLib.AccessTools.Method(typeof(EnemyAIGranny), "OnTriggerExit"), prefix: new HarmonyLib.HarmonyMethod(typeof(NativePlayers), nameof(OnlyWatchedLeaves)));
        foreach (var type in personal)
            foreach (var name in new[] { "OnTriggerEnter", "OnTriggerStay", "OnTriggerExit" })
                if (type.GetMethod(name, new[] { typeof(Collider) }) is { } method && method.DeclaringType == type) harmony.Patch(method, prefix: own);
    }

    static bool OnlyWatched(EnemyAIGranny __instance, Collider __0)
    {
        if (active == null || !active.TryGetTarget(out var instance) || __instance != instance.granny) return true;
        return !__0 || !__0.CompareTag("Player") || instance.Touch(__0, true);
    }
    static bool OnlyWatchedLeaves(EnemyAIGranny __instance, Collider __0)
    {
        if (active == null || !active.TryGetTarget(out var instance) || __instance != instance.granny) return true;
        return !__0 || !__0.CompareTag("Player") || instance.Touch(__0, false);
    }

    bool Touch(Collider body, bool stays)
    {
        int who = 0;
        if (standIns.Contains(body.GetInstanceID()))
        {
            who = -1;
            for (int i = 1; i < guests.Length && who < 0; i++)
                if (guests[i] != null && guests[i].Root && body.transform.IsChildOf(guests[i].Root)) who = i;
        }
        // Two players at her side would otherwise turn her from one to the other at every step.
        if (stays && who == slot && Eligible(who)) touchedAt = Time.time;
        bool busy = !stays || Time.time - touchedAt < .5f || granny.GrannyGonnaSmack || granny.seePlayer || granny.huntPlayer || granny.grannyIsFollow || granny.attackingPlayer || granny.startAttack ||
            granny.playerGetCaught || granny.grannyLookUnderBed || GrannyStunned;
        var touched = CoopState.Touch(who, slot, Eligible(who), busy);
        if (touched != Touched.Turn) return touched == Touched.Native && (Eligible(who) || !stays);
        ForgetGranny(false);
        Bind(who);
        return true;
    }

    // The game forgets that a touch is over when the body vanishes, into a bed for example. She would
    // wander off and never look for whoever has just hidden beside her.
    internal static void LetGo(EnemyAIGranny granny)
    {
        if (!granny.GrannyGonnaSmack || granny.attackingPlayer || granny.startAttack || !granny.player) return;
        float reach = Mathf.Max(1, granny.attackDistance) + 2;
        if (!granny.player.gameObject.activeInHierarchy || (granny.player.position - granny.transform.position).sqrMagnitude > reach * reach)
            granny.GrannyGonnaSmack = false;
    }

    static bool FromThisPlayer(Collider __0) => standIns.Count == 0 || !__0 || !standIns.Contains(__0.GetInstanceID());

    static void AddZones<T>(List<Collider> zones) where T : MonoBehaviour
    {
        foreach (var script in U.FindObjectsOfType<T>(true))
            zones.AddRange(script.GetComponents<Collider>());
    }

    public NativePlayers(EnemyAIGranny granny, EnemyEye eye, Hero hero, Room room)
    {
        this.room = room;
        this.granny = granny;
        this.eye = eye;
        local = hero;
        localHit = hero.GetComponent<playerCaught>();
        player = granny.player;
        playerObject = granny.Player;
        head = granny.playerPos;
        center = eye.target;
        left = eye.targetL;
        right = eye.targetR;
        crouch = eye.playerCrouch;
        var zones = new List<Collider>();
        // Replicas supply native sight and contact targets, never local UI or hiding input.
        AddZones<ratBite>(zones);
        AddZones<bedTrigger>(zones);
        AddZones<hideTrigger>(zones);
        AddZones<crawlHoleTrigger>(zones);
        AddZones<resetPlayerInHole>(zones);
        AddZones<crawlVentilTrumma>(zones);
        AddZones<gardeTrigger>(zones);
        AddZones<BastuTrigger>(zones);
        AddZones<closePrisonDoorSimple>(zones);
        AddZones<hidingSpotTrigger>(zones);
        AddZones<startMomSpiderTrigger>(zones);
        AddZones<startMomSpiderTrigger2>(zones);
        AddZones<escapeSpiderCellarTrigger>(zones);
        AddZones<GrannyHear>(zones);
        privateZones = zones.ToArray();
        standIns.Clear();
        GuardZones();
        zones.Clear();
        AddZones<hideTrigger>(zones);
        AddZones<crawlHoleTrigger>(zones);
        AddZones<crawlVentilTrumma>(zones);
        AddZones<hidingSpotTrigger>(zones);
        burrows = zones.ToArray();
        zoneLive = new bool[privateZones.Length];
        localBody = new Collider[] { center.GetComponent<CharacterController>(),
            left.GetComponent<SphereCollider>(), right.GetComponent<SphereCollider>() };
        gaze = Gaze(granny.boneController);
        grannyBody = granny.GetComponents<Collider>();
        if (granny.grannyCloseTrigger)
        {
            var bodies = new List<Collider>(grannyBody);
            bodies.AddRange(granny.grannyCloseTrigger.GetComponents<Collider>());
            grannyBody = bodies.ToArray();
        }
        spider = room.State.NoSewerSpider ? null : U.FindObjectOfType<MomSpiderHead>(true);
        if (spider && spider.spiderMomEye)
        {
            spiderEye = spider.spiderMomEye.GetComponent<MomSpiderEyes>();
            spiderPlayer = spider.player;
            motherGaze = Gaze(spider.boneController);
            spiderHead = spider.playerHead;
            spiderCenter = spiderEye.target;
            spiderLeft = spiderEye.targetL;
            spiderRight = spiderEye.targetR;
            spiderBody = spider.GetComponents<Collider>();
        }
        attic = U.FindObjectOfType<spiderControll>(true);
        if (attic)
        {
            atticPlayer = attic.Player;
            atticPos = attic.PlayerPos;
            atticAim = attic.spiderPlayerPosition;
            bite = attic.playerCollider ? attic.playerCollider.GetComponent<spiderHitPlayer>() : null;
            bitePlayer = bite ? bite.Player : null;
            atticStart = attic.inactivateSpiderTrigger ? attic.inactivateSpiderTrigger.GetComponent<Collider>() : null;
            atticZone = attic.spiderTrigger2 ? attic.spiderTrigger2.GetComponent<Collider>() : null;
            zones.Clear();
            AddZones<spiderHitPlayer>(zones);
            AddZones<spiderTrigger>(zones);
            AddZones<spiderHuntPlayer>(zones);
            AddZones<playerLeaveSpider>(zones);
            atticBody = zones.ToArray();
        }
        active = new WeakReference<NativePlayers>(this);
    }

    // A guest's trap is evaluated on that player's machine. Ghost contacts
    // must never immobilize the host or consume a trap on their behalf.
    public static void IgnoreGuests(Collider trap)
    {
        if (!trap || active == null || !active.TryGetTarget(out var instance)) return;
        foreach (var guest in instance.guests)
            if (guest != null && guest.Root && guest.Root.gameObject.activeInHierarchy)
                foreach (var body in guest.Bodies) Ignore(body, trap, true);
    }

    static void Ignore(Collider a, Collider b, bool ignore)
    {
        if (a && b && a.enabled && b.enabled && a.gameObject.activeInHierarchy && b.gameObject.activeInHierarchy &&
            Physics.GetIgnoreCollision(a, b) != ignore)
            Physics.IgnoreCollision(a, b, ignore);
    }

    // Players walk through each other. The game finds the controller its own player walks with only after all this has
    // been set up, so it is not in the list above: the host stood before every guest as before a wall. Unity also
    // forgets the pair whenever one of the two was switched off, for a bed, a window or a jump somewhere else, but
    // goes on saying yes when it is asked. So it is told again and never asked.
    bool walks;
    float nextPass;
    void PassPlayers()
    {
        var me = local.character;
        bool on = me && me.enabled && me.gameObject.activeInHierarchy;
        if (on == walks && Time.time < nextPass) return;
        walks = on;
        nextPass = Time.time + .1f;
        if (!on) return;
        for (int i = 1; i < guests.Length; i++)
            if (available[i] && guests[i] != null)
                foreach (var body in guests[i].Bodies)
                    if (body && body.enabled && body.gameObject.activeInHierarchy) Physics.IgnoreCollision(body, me, true);
    }

    void FilterContacts(int i, Collider[] bodies)
    {
        foreach (var body in bodies)
        {
            foreach (var other in grannyBody) Ignore(body, other, slot != i);
            if (spiderBody != null)
                foreach (var other in spiderBody) Ignore(body, other, spiderSlot != i);
            if (atticBody != null)
                foreach (var other in atticBody) Ignore(body, other, atticSlot != i);
        }
    }

    static int ActiveColliders(Collider[] group)
    {
        int bits = 0;
        if (group != null)
            for (int i = 0; i < group.Length; i++)
                if (group[i] && group[i].enabled && group[i].gameObject.activeInHierarchy) bits |= 1 << i;
        return bits;
    }

    // A trigger that wakes later, or comes back, has forgotten which bodies to ignore.
    readonly bool[] zoneLive;
    void RefreshZones()
    {
        for (int z = 0; z < privateZones.Length; z++)
        {
            var zone = privateZones[z];
            bool live = zone && zone.enabled && zone.gameObject.activeInHierarchy;
            if (live && !zoneLive[z])
                for (int i = 1; i < guests.Length; i++)
                    if (available[i] && guests[i] != null)
                        foreach (var body in guests[i].Bodies) Ignore(body, zone, true);
            zoneLive[z] = live;
        }
    }

    void RefreshContacts()
    {
        // IgnoreCollision is lost on deactivation. Reapply when a player or
        // contact volume returns, without polling every collider pair each tick.
        int targets = slot + 1 | (spiderSlot + 1) << 4 | (atticSlot + 1) << 8;
        for (int i = 0; i < available.Length; i++) if (available[i]) targets |= 1 << (i + 12);
        int bodies = ActiveColliders(grannyBody) | ActiveColliders(spiderBody) << 8 |
            ActiveColliders(atticBody) << 16 | ActiveColliders(localBody) << 24;
        if (contactTargets == targets && contactBodies == bodies && Time.time < nextContacts) return;
        bool restored = (bodies & ~contactBodies & unchecked((int)0xff000000)) != 0;
        contactTargets = targets;
        contactBodies = bodies;
        nextContacts = Time.time + 1;
        FilterContacts(0, localBody);
        for (int i = 1; i < guests.Length; i++)
            if (available[i])
            {
                var guest = guests[i];
                FilterContacts(i, guest.Bodies);
                // Unity forgets an ignored pair if the local controller was
                // disabled for a window animation, hiding or spectator mode.
                if (restored)
                    foreach (var body in guest.Bodies)
                        foreach (var other in localBody) Ignore(body, other, true);
            }
    }

    // Whom the strike that is under way was meant for, also after the next one has caught her eye.
    internal int StruckSlot = -1;
    public int Victim => AtticCaught ? atticSlot : SpiderCaught ? spiderSlot : granny.playerGetCaught ? slot : -1;

    public bool TryGetVictim(out int victim)
    {
        victim = Victim;
        ClearProxyImpact(victim);
        var frame = room.State;
        var poses = room.Snapshot();
        bool stunned = AtticCaught ? attic.spiderDead : SpiderCaught ? spider.getShot : GrannyStunned;
        // A player in a bed, a coffin or a crawl space must never be counted as a valid attack target.
        bool victimHidden = victim >= 0 && Concealed(victim, poses[victim]);
        if (!stunned && victim >= 0 && frame.Alive(victim) && available[victim] && poses[victim].Ready &&
            !victimHidden)
        {
            var target = victim == 0 ? player : guests[victim]?.Root;
            if (target && (victim == 0 || target.gameObject.activeInHierarchy))
            {
                // Ignore stale callbacks from a different floor or a previous
                // target. Include the native swing's reach and one network tick.
                var source = AtticCaught ? attic.transform : SpiderCaught ? spider.transform : granny.transform;
                float reach = AtticCaught ? 5 : SpiderCaught ? 6 : Mathf.Max(1, granny.attackDistance) + 2;
                if (Vector3.Distance(source.position, target.position) <= reach) return true;
            }
        }
        ReleaseAttack(victim);
        victim = -1;
        return false;
    }

    public void ReleaseVictim(int index)
    {
        if (index < 0 || index >= guests.Length) return;
        ClearProxyImpact(index);
        guests[index]?.Hide();
        available[index] = false;
        ReleaseAttack(index);
    }

    public void ClearProxyImpact(int index)
    {
        if (index <= 0 || !localHit || !room.State.Alive(0)) return;
        // Some original hit callbacks write to the scene's fixed Player
        // object, even though the sensor and attack targeted a guest.
        bool redirected = false;
        if (slot == index && localHit.grannyTakePlayer)
        {
            localHit.grannyTakePlayer = false;
            redirected = true;
        }
        if (spiderSlot == index && localHit.momSpiderEat)
        {
            localHit.momSpiderEat = false;
            redirected = true;
        }
        if (atticSlot == index && localHit.spiderBitePlayer)
        {
            localHit.spiderBitePlayer = false;
            redirected = true;
        }
        if (redirected && !localHit.grannyTakePlayer && !localHit.momSpiderEat && !localHit.spiderBitePlayer &&
            !localHit.explodingPlayer && !localHit.playerFallDead)
            local.playerCaught = false;
    }

    void ReleaseAttack(int index)
    {
        if (AtticCaught && atticSlot == index)
        {
            attic.playerCaught = attic.SpiderBitePlayer = false;
            if (attic.isActiveAndEnabled && !attic.spiderDead) attic.spiderToStartPos();
        }
        if (SpiderCaught && spiderSlot == index)
        {
            if (!spider.getShot) spider.StopAllCoroutines();
            spider.playerCaught = false;
            ForgetSpider(true);
        }
        if (!granny.playerGetCaught || slot != index) return;
        // Her spider is avenged. In the game the day ends here; in a room she went on after everybody else until the next.
        granny.spiderIsDead = false;
        if (teddy < 0) granny.playerHaveTeddy = false;
        // End only the capture that was redirected to a player. Preserve
        // native trap placement, door checks and weapon recovery routines.
        if (CaptureSequence != null) granny.StopCoroutine(CaptureSequence);
        CaptureSequence = null;
        granny.playerGetCaught = granny.PlayerDead = false;
        if (attic && attic.playerCaught && !attic.SpiderBitePlayer) attic.grannyCaughtPlayerReset();
        ForgetGranny(true);
    }

    // The game sets once, at the start, whom her head turns to: its only player. In a room she stared
    // at the host for the whole game, dead or alive.
    readonly LookAtMotor gaze, motherGaze;
    readonly Quarry quarry = new(), motherQuarry = new(), atticQuarry = new();
    static LookAtMotor Gaze(GameObject owner)
    {
        var motors = owner ? owner.GetComponent<BoneController>()?.Motors : null;
        if (motors != null)
            for (int i = 0; i < motors.Count; i++)
                if (motors[i]?.TryCast<LookAtMotor>() is { } motor) return motor;
        return null;
    }

    void ForgetGranny(bool reset)
    {
        rememberedSlot = -1;
        granny.seePlayer = granny.seePlayerTimer = granny.playerNearGranny = false;
        eye.seePlayer = eye.seePlayerL = eye.seePlayerR = false;
        if (!reset) return;
        granny.attackingPlayer = granny.startAttack = granny.GrannyGonnaSmack = false;
        granny.huntPlayer = granny.grannyIsFollow = granny.turnFacePlayer = granny.grannyLookUnderBed = false;
        granny.beforeHitTimer = 0;
        if (granny.isActiveAndEnabled && !GrannyStunned && granny.navComponent &&
            granny.navComponent.isActiveAndEnabled && granny.navComponent.isOnNavMesh) granny.newNav();
    }

    void ForgetSpider(bool reset)
    {
        spider.seePlayer = spider.playerClose = false;
        spider.seePlayerTimer = 0;
        spiderEye.seePlayer = spiderEye.seePlayerL = spiderEye.seePlayerR = false;
        if (!reset) return;
        spider.Hunting = spider.LookingAtPlayer = false;
        if (spider.isActiveAndEnabled && !spider.getShot && spider.agent &&
            spider.agent.isActiveAndEnabled && spider.agent.isOnNavMesh) spider.newNav();
    }

    void Bind(int index)
    {
        if (slot != index) sightAt = Time.time;
        slot = index;
        var guest = index > 0 ? guests[index] : null;
        granny.player = guest?.Root ?? player;
        if (playerObject == player.gameObject) granny.Player = guest?.Root.gameObject ?? playerObject;
        granny.playerPos = guest?.Center ?? head;
        eye.target = guest?.Center ?? center;
        eye.targetL = guest?.Left ?? left;
        eye.targetR = guest?.Right ?? right;
        eye.playerCrouch = guest?.Crouch.gameObject ?? crouch;
        if (gaze != null) gaze.TargetTransform = granny.playerPos;
        if (index < 0 && eye.enabled) { suspendedEye = true; eye.enabled = false; }
        if (index >= 0 && suspendedEye) { eye.enabled = true; suspendedEye = false; }
    }

    void BindSpider(int index)
    {
        spiderSlot = index;
        var guest = index > 0 ? guests[index] : null;
        spider.player = guest?.Root ?? spiderPlayer;
        spider.playerHead = guest?.Center ?? spiderHead;
        if (motherGaze != null) motherGaze.TargetTransform = spider.playerHead;
        spiderEye.target = guest?.Center ?? spiderCenter;
        spiderEye.targetL = guest?.Left ?? spiderLeft;
        spiderEye.targetR = guest?.Right ?? spiderRight;
        if (index < 0 && spiderEye.enabled) { suspendedMom = true; spiderEye.enabled = false; }
        if (index >= 0 && suspendedMom) { spiderEye.enabled = true; suspendedMom = false; }
    }

    void BindAttic(int index)
    {
        atticSlot = index;
        var guest = index > 0 ? guests[index] : null;
        attic.Player = guest?.Root.gameObject ?? atticPlayer;
        attic.PlayerPos = guest?.Feet ?? atticPos;
        attic.spiderPlayerPosition = guest?.SpiderAim ?? atticAim;
        if (bite) bite.Player = guest?.Root.gameObject ?? bitePlayer;
    }

    public void Reset()
    {
        if (slot != 0) Bind(0);
        if (spiderSlot != 0 && spider && spiderEye) BindSpider(0);
        if (atticSlot != 0 && attic) BindAttic(0);
        next = nextSpider = 0;
        CaptureSequence = null;
        contactTargets = -1;
        Array.Clear(available);
        foreach (var replica in guests) replica?.Hide();
        FilterContacts(0, localBody);
    }

    public void Detach()
    {
        if (active != null && active.TryGetTarget(out var instance) && ReferenceEquals(instance,this)) { active=null; standIns.Clear(); }
        if (granny && eye && player && local) Reset();
        foreach (var guest in guests)
            if (guest != null && guest.Root)
            {
                guest.Root.gameObject.SetActive(false);
                U.Destroy(guest.Root.gameObject);
            }
    }

    internal bool TrackingGuest(EnemyAIGranny instance) => instance == granny &&
        (slot > 0 && Eligible(slot) || slot == 0 && Bare(0));

    // Only the player she caught becomes a native target.
    int bareSlot = -1;
    float bareUntil;
    bool Bare(int index) => index == bareSlot && Time.time < bareUntil;
    internal void Uncover(int index)
    {
        bareSlot = index;
        bareUntil = Time.time + 4;
        available[index] = true;
        ForgetGranny(false);
        Bind(index);
        granny.target = granny.player;
        granny.timerSee = granny.timerBed = 0;
        granny.huntPlayer = granny.grannyIsFollow = true;
    }
    internal Transform TargetRoot(int index) => index == 0 ? player : guests[index]?.Root;
    internal bool Eligible(int index) => (uint)index < available.Length && available[index];

    // Only rank candidates here. The native eyes still apply the actual
    // angle, distance, crouch and detection rules, then FixedUpdate drives AI.
    static bool ClearRay(Vector3 origin, Transform point, Transform root, int mask)
    {
        var delta = point.position - origin;
        float length = delta.magnitude;
        if (length < .01f) return true;
        if (!Physics.Raycast(origin, delta / length, out RaycastHit hit, length, mask, QueryTriggerInteraction.Ignore))
            return true;
        return hit.collider && hit.collider.transform.IsChildOf(root);
    }

    // Clear, ahead of her and no farther than her eyes reach.
    const float SeeRange = 550;
    static bool InView((int visibility, float distance) rank, float range = SeeRange) => rank.visibility == 0 && rank.distance <= range;

    // The best of the others, and how well she sees him and the one she is after now.
    int Candidate(Transform sensor, int mask, int current, out (int visibility, float distance) mine, out (int visibility, float distance) score)
    {
        int best = -1;
        var origin = sensor.position;
        var forward = sensor.forward;
        mine = score = (int.MaxValue, float.PositiveInfinity);
        for (int i=0; i<available.Length; i++)
        {
            if (!available[i]) continue;
            var target = i == 0 ? center : guests[i].Center;
            var delta = target.position - origin;
            var root = TargetRoot(i);
            bool ahead = Vector3.Dot(forward,delta) >= 0;
            bool clear = ClearRay(origin,target,root,mask) ||
                ClearRay(origin,i == 0 ? left : guests[i].Left,root,mask) ||
                ClearRay(origin,i == 0 ? right : guests[i].Right,root,mask);
            var cost = CoopState.SightRank(clear,ahead,delta.sqrMagnitude,false);
            if (i == current) { mine = cost; continue; }
            if (cost.CompareTo(score) >= 0) continue;
            best = i;
            score = cost;
        }
        return best;
    }

    void UpdateAttic()
    {
        if (!attic || AtticCaught || attic.spiderDead || attic.foodTime || attic.spiderStartEat) return;
        // The same steady choice as Granny's: it stays with the one it hunts, and takes another who is in
        // its attic when that one has left or is out. It no longer runs home first to change its mind.
        int other = -1;
        bool mineIn = false, otherIn = false;
        float mine = float.PositiveInfinity, nearest = float.PositiveInfinity;
        var zone = atticZone && atticZone.gameObject.activeInHierarchy ? atticZone : atticStart;
        bool marked = zone && zone.enabled && zone.gameObject.activeInHierarchy;
        var origin = attic.transform.position;
        for (int i = 0; i < available.Length; i++)
        {
            if (!available[i]) continue;
            var point = (i == 0 ? player : guests[i].Root).position;
            float distance = Vector3.Distance(origin, point);
            bool inside = marked && zone.bounds.SqrDistance(point) < 4;
            if (i == atticSlot) { mine = distance; mineIn = inside; continue; }
            if (otherIn && !inside || inside == otherIn && distance >= nearest) continue;
            nearest = distance;
            otherIn = inside;
            other = i;
        }
        bool there = atticSlot >= 0 && available[atticSlot];
        int candidate = atticQuarry.Next(Time.time, atticSlot, there, attic.huntPlayer, false, mineIn, mine,
            other, CoopState.Tempts(there && mineIn, mine, otherIn, nearest), nearest);
        if (atticSlot == candidate) return;
        if (attic.huntPlayer && !otherIn && !attic.foodTime && !attic.spiderDead)
        {
            attic.huntPlayer = false;
            attic.spiderRunToNest = true;
        }
        BindAttic(candidate);
    }

    public void MoveReplicas(Frame frame, Pose[] poses, int anchoredVictim)
    {
        for (int i = 0; i < guests.Length; i++)
        {
            // Keep the actual impact target in place until the original
            // attack clip ends. Every other player can still move and hide.
            if (i == anchoredVictim) continue;
            available[i] = frame.Alive(i) && poses[i].Ready && !Concealed(i, poses[i]);
            if (i == 0) continue;
            if (!available[i]) { guests[i]?.Hide(); continue; }
            var guest = guests[i] ??= new Replica(local, center, left, right, atticPos, atticAim);
            if (guest.Move(poses[i]))
            {
                nextPass = 0;
                foreach (var body in guest.Bodies)
                {
                    foreach (var other in localBody) Ignore(body, other, true);
                    foreach (var trigger in privateZones) Ignore(body, trigger, true);
                    for (int j = 1; j < guests.Length; j++)
                        if (i != j && available[j] && guests[j] != null)
                            foreach (var other in guests[j].Bodies) Ignore(body, other, true);
                }
            }
        }
        PassPlayers();
        if (anchoredVictim >= 0) RefreshContacts();
        RefreshZones();
    }

    // Whoever takes her teddy bear is the one she is after, wherever he goes. The game knows only its own player.
    int teddy = -1;
    internal int Thief => teddy;
    internal void Teddy(int holder)
    {
        if (holder == teddy) return;
        if (holder < 0) granny.playerHaveTeddy = false;
        teddy = holder;
    }

    public void Update(Frame frame, Pose[] poses)
    {
        MoveReplicas(frame, poses, -1);
        if (spider && spiderEye && !SpiderCaught && !spider.getShot)
        {
            bool sight = spiderEye.seePlayer || spiderEye.seePlayerL || spiderEye.seePlayerR;
            bool locked = spider.Hunting || spider.seePlayer || spider.playerClose || sight;
            bool lost = spiderSlot < 0 || !available[spiderSlot];
            if (lost || spider.isActiveAndEnabled && Time.time >= nextSpider)
            {
                nextSpider = Time.time + .16f;
                int other = Candidate(spider.spiderMomEye, spiderEye.layerMask.value, spiderSlot, out var mine, out var best);
                int candidate = motherQuarry.Next(Time.time, spiderSlot, !lost, locked, spider.playerClose, InView(mine, spiderEye.seeRange),
                    Mathf.Sqrt(mine.distance), other, InView(best, spiderEye.seeRange), Mathf.Sqrt(best.distance));
                if (candidate != spiderSlot || lost && locked)
                {
                    ForgetSpider(lost && locked);
                    BindSpider(candidate);
                }
            }
            if (spiderSlot > 0) spider.playerInHidingSpot = false;
        }
        LetGo(granny);
        bool seeing = eye.seePlayer || eye.seePlayerL || eye.seePlayerR;
        if (seeing || granny.seePlayer) sightAt = Time.time;
        bool striking = granny.attackingPlayer || granny.startAttack || granny.GrannyGonnaSmack;
        bool near = granny.playerNearGranny && Eligible(slot) &&
            (TargetRoot(slot).position-granny.transform.position).sqrMagnitude <=
                (granny.attackDistance+2)*(granny.attackDistance+2);
        bool investigating = Investigate(seeing, striking);
        bool focused = investigating || granny.seePlayer || granny.huntPlayer || granny.grannyIsFollow || striking ||
            near || granny.grannyLookUnderBed || seeing;
        bool unavailable = slot < 0 || !available[slot];
        bool chasing = granny.huntPlayer || granny.grannyIsFollow || granny.seePlayer || seeing;
        bool settled = investigating || striking || near || granny.grannyLookUnderBed;
        if (!GrannyStunned && (unavailable || !settled && granny.isActiveAndEnabled && Time.time >= next))
        {
            next = Time.time + .09f;
            int other = Candidate(eye.myTransform ? eye.myTransform : eye.transform, eye.layerMask.value, slot, out var mine, out var best);
            int wanted = quarry.Next(Time.time, slot, !unavailable, chasing, false, InView(mine), Mathf.Sqrt(mine.distance),
                other, InView(best), Mathf.Sqrt(best.distance));
            if (Eligible(teddy)) wanted = teddy;
            if (wanted != slot || unavailable && focused)
            {
                ForgetGranny(unavailable && focused);
                Bind(wanted);
            }
        }
        // Her game hunts whoever she is bound to for the teddy bear. With the thief caught that was somebody at the
        // other end of the house, who had never touched it.
        if (teddy >= 0) granny.playerHaveTeddy = teddy == slot && Eligible(teddy);
        // The head follows the player she is after. One who is out or hidden is looked at no longer.
        if (gaze != null && gaze.IsEnabled && !granny.playerGetCaught && !Eligible(slot)) gaze.IsEnabled = false;
        if (motherGaze != null && motherGaze.IsEnabled && !SpiderCaught && !Eligible(spiderSlot)) motherGaze.IsEnabled = false;
        UpdateAttic();
        RefreshContacts();
    }

    sealed class Replica
    {
        public readonly Transform Root, Center, Left, Right, Feet, SpiderAim;
        public readonly playerCrawl Crouch;
        public readonly Collider[] Bodies;
        public readonly Hero Hero;
        public readonly playerCaught Caught;
        readonly float height;
        readonly Vector3 scale;

        public Replica(Hero local, Transform center, Transform left, Transform right, Transform feet, Transform aim)
        {
            var obj = new GameObject("OrphansGuest");
            obj.SetActive(false);
            obj.layer = local.gameObject.layer;
            obj.tag = local.gameObject.tag;
            Root = obj.transform;
            // The scene player and the three eye colliders have different scale
            // hierarchies. Keep controller dimensions in player-local units.
            scale = local.transform.lossyScale;
            Root.localScale = scale;
            var body = obj.AddComponent<CharacterController>();
            var original = local.character;
            body.height = original.height;
            body.radius = original.radius;
            body.center = original.center;
            Kinematic(obj);
            // Both are read by the original hit routine. Do not run input or a
            // second local camera on the host.
            Hero = obj.AddComponent<Hero>();
            Hero.enabled = false;
            Caught = obj.AddComponent<playerCaught>();
            Caught.enabled = false;
            Crouch = obj.AddComponent<playerCrawl>();
            Crouch.enabled = false;
            Crouch.player = obj;
            height = center.position.y - local.transform.position.y;
            Center = Target(center, local.transform);
            Left = Target(left, local.transform);
            Right = Target(right, local.transform);
            Hero.character = body;
            Hero.mainCam = Center.gameObject;
            Hero.Player = obj;
            Hero.thisTransform = Root;
            Crouch.playerHead = Center.gameObject;
            Feet = Anchor(feet);
            SpiderAim = Anchor(aim);
            Bodies = obj.GetComponentsInChildren<Collider>(true);
            foreach (var part in Bodies) standIns.Add(part.GetInstanceID());
        }

        Transform Anchor(Transform original)
        {
            if (!original) return Root;
            var t = new GameObject("OrphansAim").transform;
            t.SetParent(Root, false);
            t.localPosition = original.localPosition;
            return t;
        }

        static void Kinematic(GameObject obj)
        {
            var rb = obj.AddComponent<Rigidbody>();
            rb.isKinematic = true;
            rb.useGravity = false;
        }
        Transform Target(Transform original, Transform localRoot)
        {
            var target = new GameObject("OrphansSight");
            target.layer = original.gameObject.layer;
            target.tag = original.gameObject.tag;
            var t = target.transform;
            t.SetParent(Root, false);
            t.localPosition = localRoot.InverseTransformPoint(original.position);
            var world = original.lossyScale;
            t.localScale = new Vector3(world.x / scale.x,world.y / scale.y,world.z / scale.z);
            var sphere = original.GetComponent<SphereCollider>();
            if (sphere)
            {
                var copy = target.AddComponent<SphereCollider>();
                copy.radius = sphere.radius;
                copy.center = sphere.center;
            }
            else
            {
                var source = original.GetComponent<CharacterController>();
                var copy = target.AddComponent<CapsuleCollider>();
                copy.radius = source.radius;
                copy.height = source.height;
                copy.center = source.center;
            }
            Kinematic(target);
            return t;
        }
        public void Hide()
        {
            if (!Root || !Root.gameObject.activeSelf) return;
            Hero.playerCaught = Caught.grannyTakePlayer = Caught.momSpiderEat = Caught.spiderBitePlayer = false;
            Root.gameObject.SetActive(false);
        }
        public bool Move(Pose p)
        {
            Root.SetPositionAndRotation(new Vector3(p.X, p.Y, p.Z), Quaternion.Euler(0, p.Yaw, 0));
            bool activated = !Root.gameObject.activeSelf;
            if (activated) Root.gameObject.SetActive(true);
            Crouch.PlayerHukarSig = Hero.playerCrouch = p.Low;
            float y = p.HeadHeight == 0 ? height : p.HeadHeight / 50f;
            Root.localScale = new Vector3(scale.x, scale.y * Mathf.Clamp(y / Mathf.Max(.1f, height), .38f, 1.12f), scale.z);
            return activated;
        }
    }
}
