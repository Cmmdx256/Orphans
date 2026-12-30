using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Orphans;

// What makes her feel like somebody is playing her: she looks through a room where something fell,
// now and then through all hiding places of the house, pretends to leave and comes back, turns round
// to see who follows her, and bends down to get in where she could never go.
internal sealed partial class GrannyWits
{
    readonly GrannySkill skill;
    readonly List<int> round = new(); // Places still to look into. ~place means: wait there out of sight.
    readonly Dictionary<int, Vector3> holeAt = new();
    readonly Stoop stoop;
    float nextBehind, nextWhim, turnTo, crawlUntil;
    int crawling; // 1 in, 2 looking, 3 out

    internal float Bent => stage is Stage.Crawl or Stage.Cross || grip > 0 ? 1 : 0;
    // On her knees, or on the way up. The game must not let her strike from there.
    bool Down => stage is Stage.Crawl or Stage.Cross or Stage.Rise;
    internal void Late(float dt) => stoop?.Apply(Bent, dt);

    float Chancy(float from, float to) => from + (to - from) * (float)random.NextDouble();
    bool Rolls(float chance) => random.NextDouble() < chance;

    // Nobody to be seen where it fell, or where she lost somebody. The places to hide close by are next.
    void Comb(Vector3 here, bool sure)
    {
        round.Clear();
        if (!sure && !Rolls(skill.Comb)) return;
        int from = Stop(here);
        Bar(Time.time, here, from);
        mind.Comb(from, 18, skill.Most, round, closed);
        if (round.Count == 0 || !Rolls(skill.Feint)) return;
        // One look, a walk out of the door, and back again when everybody thinks she is gone.
        int hideout = mind.Lurk(from, closed);
        if (hideout < 0) return;
        round.Insert(round.Count > 1 ? 1 : 0, ~hideout);
        if (round.Count == 2 && round[1] == ~hideout) round.Add(round[0]);
    }

    void Whim(float now, Vector3 here)
    {
        if (nextWhim == 0) nextWhim = now + Chancy(70, 160);
        if (now < nextWhim || round.Count > 0 || mind.Freshness > 0 || now < asleep) return;
        nextWhim = now + Chancy(120, 260) / (.6f + skill.Comb);
        int from = Stop(here);
        Bar(now, here, from);
        mind.Comb(from, Rolls(.35f) ? 400 : 40, Rolls(.35f) ? 24 : skill.Most + 2, round, closed);
    }

    // The next place of a round, or false when there is none left.
    bool Round(float now, Vector3 here)
    {
        while (round.Count > 0)
        {
            int place = round[0] < 0 ? ~round[0] : round[0];
            if (plan.Place == place && now >= closedUntil[place]) return true;
            var to = Unity(map[place].At);
            if (now < closedUntil[place] || !way.Open(here, to, route)) { round.RemoveAt(0); continue; }
            plan = new Plan(place, round[0] >= 0, mind.Chance(place), Mood.Search);
            mind.Keep(place);
            goal.position = to;
            decided = now;
            stuckSince = 0;
            worth = 0;
            return true;
        }
        return false;
    }

    void Rounded(int place) { if (round.Count > 0 && (round[0] == place || round[0] == ~place)) round.RemoveAt(0); }
    bool Lurking => round.Count > 0 && round[0] < 0 && ~round[0] == plan.Place;

    // Somebody who walks behind her all the time is found out sooner or later.
    bool LooksBehind(float now)
    {
        if (nextBehind == 0) nextBehind = now + Chancy(12, 30);
        if (now < nextBehind || plan.Mood == Mood.Certain || Busy || nav.velocity.sqrMagnitude < 1) return false;
        nextBehind = now + Chancy(14, 34) / (.5f + skill.Behind);
        if (!Rolls(skill.Behind)) return false;
        turnTo = nav.transform.eulerAngles.y + 180 + Chancy(-25, 25);
        Stand(Stage.Behind, now + 1.7f);
        return true;
    }

    // True while one of the new ways of standing still is under way.
    bool Special(float now)
    {
        if (stage == Stage.Crawl) { Creep(now); return true; }
        if (stage == Stage.Cross) { Cross(now); return true; }
        if (stage == Stage.Rise)
        {
            if (now < stageUntil) return true;
            stage = Stage.Walk;
            int him = hot;
            bool fresh = him >= 0 && left > 0 && preys[him].In && now - left < Mathf.Max(granny.howLongFollow, 9);
            bool below = fresh && Passages.Holding(preys[him].At) != null;
            Lose(now, 0);
            plan = plan with { Place = -1 };
            Step();
            if (fresh && !below && !preys[him].Concealed) { After(him); return true; }
            nextPlan = 0;
            // Down there again, behind her back: she heard that.
            if (below) lastSeen[him] = now;
            // She has only just lost him. He cannot be far, and she looks for him where he ran to.
            else if (him >= 0 && left > 0) Comb(fled, true);
            return true;
        }
        if (stage != Stage.Behind && stage != Stage.Lurk) return false;
        var body = nav.transform;
        body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.Euler(0, turnTo, 0), (stage == Stage.Behind ? 330 : 160) * Time.fixedDeltaTime);
        Pose(now, "idle");
        bool news = mind.Freshness > trust + .01f;
        if (now < stageUntil && !news) return true;
        bool lurked = stage == Stage.Lurk;
        stage = Stage.Walk;
        if (lurked) { Rounded(plan.Place); plan = plan with { Place = -1 }; nextPlan = 0; }
        Step();
        return true;
    }

    void Lurk(float now)
    {
        // With the face to the way she came from.
        var back = round.Count > 1 && round[1] >= 0 ? Unity(map[round[1]].At) - nav.transform.position : -nav.transform.forward;
        turnTo = Mathf.Atan2(back.x, back.z) * Mathf.Rad2Deg;
        Stand(Stage.Lurk, now + Chancy(2.5f, 5.5f));
    }

    // ---- Into a crawl space ----

    // How far she gets towards the middle of a crawl space when she is bent down, at most.
    static float Deep(Vector3 from, Vector3 middle)
    {
        var way = middle - from;
        way.y = 0;
        float far = way.magnitude;
        if (far < .05f) return 0;
        return Physics.SphereCast(from + Vector3.up * .95f, .35f, way / far, out var wall, far + .3f, Solid, QueryTriggerInteraction.Ignore) ? Mathf.Max(0, wall.distance - .2f) : far;
    }

    readonly List<Vector3> legs = new();

    // ---- Along a way players crawl ----

    readonly Dictionary<int, (Passage Way, int End)> tunnels = new();
    readonly Crossing cross = new();

    bool Enters(float now, int place)
    {
        if (!tunnels.TryGetValue(place, out var tunnel) || !(mind.Chance(place) > .12f || Rolls(.3f + .5f * skill.Crouch)) || !Passages.Open(tunnel.Way, tunnel.End)) return false;
        var gap = tunnel.Way.Mouth(tunnel.End) - nav.transform.position;
        if (gap.sqrMagnitude > 16) return false;
        cross.Begin(nav, tunnel.Way, tunnel.End);
        Stand(Stage.Cross, now + 60);
        motion.CrossFade("Walk", .3f);
        return true;
    }

    // ---- After somebody who crawls away ----

    int hot = -1, denMouth;
    Burrow den;
    Vector3 fled;
    float hotUntil, left, cold, rush;
    bool feigned;
    internal int Pursued => hot >= 0 && Present ? hot : -1;

    // She is after him no longer. The game's own hunt is begun and ended by two marks. With one of them left behind
    // she would never begin another one: not for whoever stands before her, not for the teddy bear.
    void Lose(float now, float wait)
    {
        if (hot < 0) return;
        hot = -1;
        cold = now + wait;
        granny.huntPlayer = granny.grannyIsFollow = granny.seePlayerTimer = false;
        granny.timerSee = 0;
    }

    float halfSince;
    // Whatever else may leave half a hunt behind, it lasts no longer than a moment.
    void Whole(float now)
    {
        if (!granny.huntPlayer || granny.grannyIsFollow || hot >= 0 || Stunned) halfSince = 0;
        else if (halfSince == 0) halfSince = now;
        else if (now - halfSince > .6f) { halfSince = 0; granny.huntPlayer = false; }
    }

    bool kneeling;
    float knelt;
    Vector3 kneltAt;
    // Frozen, shot or sprayed on her knees she stays there: the roof is too low to stand up under. She used to
    // stand at the mouth all of a sudden. Whoever is gone for a while comes back somewhere else, on her feet.
    bool Kneels(float now)
    {
        if (!cross.Active && stage != Stage.Crawl) return false;
        if (!kneeling) { kneeling = true; knelt = now; kneltAt = nav.transform.position; }
        if (!Stunned && now - knelt > 12) return false;
        if (granny.freeze && cross.Active) Shatter();
        stageUntil += Time.fixedDeltaTime;
        crawlUntil += Time.fixedDeltaTime;
        return true;
    }

    // The game's block of ice is as tall as she stands. Under the low roof it stood with its head through the boards;
    // there it falls to pieces at once.
    void Shatter()
    {
        var kind = granny.grannyFreezedoll;
        if (!kind || GameObject.Find(kind.name + "(Clone)") is not { } ice || !ice || (ice.transform.position - kneltAt).sqrMagnitude > 25) return;
        foreach (var block in ice.GetComponentsInChildren<GrannyBreak>(true)) if (block && !block.haveBreaked) block.startBrake();
    }

    void Rises(float now)
    {
        if (!kneeling) return;
        kneeling = false;
        if ((nav.transform.position - kneltAt).sqrMagnitude < 1) return;
        Lose(now, 8);
        cross.Forget();
        nav.updatePosition = true;
        Drop();
    }

    // Somebody she hunts, or whom she saw a moment ago, has crawled where she cannot walk. She used to lose
    // them there, or to run round the house for the other end.
    void Scent(float now, int i)
    {
        if (hot >= 0 || cross.Active || now < cold) return;
        var hole = Passages.Holding(preys[i].At);
        if (hole == null) return;
        float run = Mathf.Max(1, granny.grannysFollowSpeed);
        int mouth = Passages.Nearest(hole, preys[i].At, nav.transform.position, way, route, run, skill.Crawl, out float walk);
        if (mouth < 0) { cold = now + .7f; return; }
        hot = i;
        den = hole;
        denMouth = mouth;
        left = 0;
        fled = preys[i].At;
        hotUntil = now + walk / run + 7;
        patience = 12;
        anew = true;
    }

    // Seconds a door may still cost her on the way, whether she may think again when it takes too long, and when she
    // last came out of such a place with him still in it.
    float patience, vain = -99, bends;
    bool anew;

    // True while she is on her way to the mouth he went in at.
    bool Hot(float now)
    {
        if (hot < 0) return false;
        int him = hot;
        if (!preys[him].In) { Lose(now, 8); return false; }
        // Behind a door that opens slowly her time used to run out, and she turned round and went away.
        if (Busy && patience > 0) { patience -= Time.fixedDeltaTime; hotUntil += Time.fixedDeltaTime; }
        if (now > hotUntil)
        {
            float run = Mathf.Max(1, granny.grannysFollowSpeed), walk = 0;
            int other = anew && den.Inside(preys[him].At) ? Passages.Nearest(den, preys[him].At, nav.transform.position, way, route, run, skill.Crawl, out walk) : -1;
            if (other < 0) { Lose(now, 8); return false; }
            anew = false;
            denMouth = other;
            hotUntil = now + walk / run + 7;
        }
        if (!den.Inside(preys[him].At))
        {
            // Out again before she was there.
            Lose(now, 0);
            if (!preys[him].Concealed) After(him);
            else Comb(den.Ends[denMouth].Spot, true);
            return false;
        }
        searching = afterNoise = combNoise = false;
        round.Clear();
        if (stage != Stage.Walk) Interrupt();
        if (granny.startTimerSearch) { granny.timerSearch = 99; return true; }
        var mouth = den.Ends[denMouth].Spot;
        goal.position = mouth;
        granny.target = goal;
        Hold();
        if (Busy) return true;
        var gap = mouth - nav.transform.position;
        if (Mathf.Abs(gap.y) < 2.5f && gap.x * gap.x + gap.z * gap.z < 2.6f)
        {
            granny.seePlayer = false;
            eye.seePlayer = eye.seePlayerL = eye.seePlayerR = false;
            granny.target = goal;
            cross.Hunt(nav, den, denMouth, preys[him].At);
            bends = now + .26f;
            Stand(Stage.Cross, now + 60);
            motion.CrossFade("Walk", .2f);
            return true;
        }
        Move(granny.grannysFollowSpeed);
        // Asked for anew in every step, beside the game's own wish, no way is ever found and she stands still.
        if (!nav.pathPending && (nav.destination - mouth).sqrMagnitude > .3f) nav.SetDestination(mouth);
        return true;
    }

    // A box before the mouth of the tunnel, a table between them: she runs against it and gets no closer, with him in
    // sight and within her arms. She stood there for as long as he did. The same with somebody who sits in the very
    // mouth: the game counts him as hidden and does not strike, while she can see him and has nowhere to go in.
    float nearSince;
    Vector3 nearAt;
    bool Reaches(float now)
    {
        var here = nav.transform.position;
        int him = granny.grannyIsFollow ? bound() : -1;
        bool near = granny.seePlayer && (uint)him < preys.Length && preys[him].In && !(preys[him].Concealed && Nested(him)) && !Busy && Mathf.Abs(preys[him].At.y - here.y) < 3 &&
            new Vector2(preys[him].At.x - here.x, preys[him].At.z - here.z).sqrMagnitude < 6.3f && (here - nearAt).sqrMagnitude < .04f;
        if (!near) { nearSince = now; nearAt = here; return false; }
        if (now - nearSince < .9f) return false;
        nearSince = now;
        Grab(now, him);
        return true;
    }

    // In a bed or a coffin. There the game has its own way of finding him.
    bool Nested(int him)
    {
        foreach (var nook in nooks) if (him == 0 && nook.Occupied() || (nook.Inside - preys[him].At).sqrMagnitude < 2.6f) return true;
        return false;
    }

    // Right behind him: the game's own hunt goes on.
    void After(int him)
    {
        if (chase != null) { chase(him); return; }
        granny.target = granny.player;
        granny.timerSee = granny.timerBed = 0;
        granny.huntPlayer = granny.grannyIsFollow = true;
    }

    void Cross(float now)
    {
        if (!cross.Active) { stage = Stage.Walk; Lose(now, 0); return; }
        nav.speed = 0;
        // Down first, then in: she used to walk into the edge of the table while she was still bending.
        if (now < bends) return;
        bool hunts = cross.Hunting;
        float pace = hunts ? skill.Crawl : 2.2f;
        var walk = motion["Walk"];
        if (walk) walk.speed = .45f * pace;
        var body = nav.transform;
        for (int i = 0; i < preys.Length; i++)
        {
            if (!preys[i].In || !cross.Holds(preys[i].At) || !Within(body, preys[i].At, 2.3f)) continue;
            Grab(now, i);
            return;
        }
        if (hunts)
        {
            Another(body);
            bool there = hot >= 0 && preys[hot].In && cross.Holds(preys[hot].At);
            if (there) { left = 0; lastSeen[hot] = now; }
            else if (left == 0) left = now;
            // Which way he runs out there she can still hear.
            if (hot >= 0 && preys[hot].In && now - left < 2.5f) fled = preys[hot].At;
            if (!cross.Step(pace, Time.fixedDeltaTime, there ? preys[hot].At : null)) return;
            // He is still in there, behind something that shuts this side. The other mouth is next.
            if (left == 0) { Lose(now, now - vain < 30 ? 12 : .5f); vain = now; }
            Rise(now);
            return;
        }
        var way = cross.Way;
        if (!cross.Step(pace, Time.fixedDeltaTime)) return;
        foreach (var (place, tunnel) in tunnels) if (tunnel.Way == way) { mind.Looked(place, true); Rounded(place); }
        Rise(now);
    }

    // The one she came for lies there. Whoever else is down here with her has seen it, and she has seen them. She used
    // to turn her back on them and to go away.
    void Another(Transform body)
    {
        if (hot >= 0 && preys[hot].In) return;
        float nearest = 144;
        int next = -1;
        for (int i = 0; i < preys.Length; i++)
        {
            float away = (preys[i].At - body.position).sqrMagnitude;
            if (!preys[i].In || away >= nearest || !cross.Holds(preys[i].At)) continue;
            nearest = away;
            next = i;
        }
        if (next < 0) return;
        hot = next;
        left = 0;
    }

    void Rise(float now)
    {
        Stand(Stage.Rise, now + .65f);
        motion.CrossFade("idle", .35f);
    }

    // In front of her, within reach, and nothing between.
    static bool Within(Transform body, Vector3 at, float reach)
    {
        var gap = at - body.position;
        if (Mathf.Abs(gap.y) > 3) return false;
        gap.y = 0;
        return gap.sqrMagnitude < reach * reach && Vector3.Dot(gap, body.forward) > 0 &&
            !Physics.Linecast(body.position + Vector3.up * .9f, at + Vector3.up * .3f, Solid, QueryTriggerInteraction.Ignore);
    }

    bool Crawls(float now, int place)
    {
        if (!holeAt.TryGetValue(place, out var middle) || !(mind.Chance(place) > .3f || Rolls(skill.Crouch))) return false;
        var mouth = Unity(map[place].At);
        var from = nav.transform.position;
        mouth.y = from.y;
        if ((mouth - from).sqrMagnitude > 9) return false;
        var way = middle - mouth;
        way.y = 0;
        float far = Mathf.Min(Deep(mouth, middle), 3.4f);
        if (far < .4f) return false;
        // Bent down she is longer than she is wide. Her head must not come out on the other side.
        far = Mathf.Max(.4f, far - 1.3f);
        legs.Clear();
        legs.Add(mouth);
        legs.Add(mouth + way.normalized * far);
        back.Clear();
        back.Add(mouth);
        back.Add(from);
        Stand(Stage.Crawl, now + 14);
        crawling = 1;
        crawlUntil = now + 5;
        nav.updatePosition = false;
        motion.CrossFade("Walk", .3f);
        return true;
    }

    readonly List<Vector3> back = new();

    void Creep(float now)
    {
        var body = nav.transform;
        // Whoever leaves the place is not struck from there. She has to come out first.
        if (crawling < 3 && (granny.seePlayer || granny.huntPlayer || granny.grannyIsFollow))
        {
            crawling = 3;
            crawlUntil = now + 3;
            motion.CrossFade("Walk", .2f);
        }
        var path = crawling == 3 ? back : legs;
        if (crawling != 2 && path.Count > 0)
        {
            var ahead = (crawling == 1 ? path.Count > 1 ? path[0] : holeAt[plan.Place] : body.position) - body.position;
            ahead.y = 0;
            if (path.Count > 1 && crawling == 1 && ahead.sqrMagnitude < .3f) ahead = Vector3.Scale(holeAt[plan.Place] - body.position, new Vector3(1, 0, 1));
            if (ahead.sqrMagnitude > .1f) body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(ahead), 200 * Time.fixedDeltaTime);
            body.position = Vector3.MoveTowards(body.position, path[0], (crawling == 3 ? 2.4f : 1.7f) * Time.fixedDeltaTime);
            if ((body.position - path[0]).sqrMagnitude < .01f) path.RemoveAt(0);
            var walk = motion["Walk"];
            if (walk) walk.speed = .85f;
        }
        for (int i = 0; crawling < 3 && i < preys.Length; i++)
        {
            if (!preys[i].In || !preys[i].Concealed || HidingPlace(i) != plan.Place) continue;
            // She has to see who is there. A look takes her a moment, and nobody is caught through a wall.
            if (crawling != 2 || now < crawlUntil - .7f || !Within(body, preys[i].At, 2.9f)) continue;
            Grab(now, i);
            return;
        }
        bool there = path.Count == 0 || now >= crawlUntil;
        if (!there && crawling != 2 || crawling == 2 && now < crawlUntil) return;
        crawling++;
        crawlUntil = now + (crawling == 2 ? 1.3f : 5);
        if (crawling == 2) { motion.CrossFade("idle", .3f); return; }
        if (crawling == 3) { motion.CrossFade("Walk", .25f); return; }
        mind.Looked(plan.Place, true);
        Rounded(plan.Place);
        Rise(now);
    }

    // She has him. The crawl space hides him no longer, and from here on it is the game's own strike.
    float grip, struck;
    int gripped;
    internal NativePlayers Players { private get; init; }
    readonly List<Collider> zones = new();

    void Grab(float now, int slot)
    {
        lastSeen[slot] = routed[slot] = now;
        round.Clear();
        grip = now;
        struck = 0;
        heldAt = preys[slot].At;
        gripped = slot;
        foreach (var zone in Physics.OverlapSphere(preys[slot].At, .6f, -1, QueryTriggerInteraction.Collide))
        {
            if (!zone || !zone.isTrigger || !zone.enabled || !(zone.GetComponent<hideTrigger>() || zone.GetComponent<crawlHoleTrigger>())) continue;
            Players?.OpenZone(slot, zone);
            if (slot != 0) continue;
            zone.enabled = false;
            zones.Add(zone);
        }
        if (slot == 0) granny.playerInHole = granny.playerHiding = false;
        rout?.Invoke(slot);
        motion.CrossFade("idle", .2f);
    }

    internal void Unzone()
    {
        foreach (var zone in zones) if (zone) zone.enabled = true;
        zones.Clear();
        Players?.Cover();
    }

    static bool Taken(Transform whom) => whom && whom.GetComponent<playerCaught>() is { } hit && hit && hit.grannyTakePlayer;

    // How far away she still gets hold of somebody, and how close she comes for the blow.
    const float Arm = 3.1f, Close = 1.75f;
    Vector3 heldAt;

    void Strike(float now)
    {
        var body = nav.transform;
        if (preys[gripped].In) heldAt = preys[gripped].At;
        var face = heldAt - body.position;
        face.y = 0;
        if (face.sqrMagnitude > .01f) body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(face), 260 * Time.fixedDeltaTime);
        nav.speed = 0;
        if (granny.playerGetCaught && struck == 0) struck = now;
        if (struck == 0 && preys[gripped].In && face.sqrMagnitude < Arm * Arm && now < grip + 1.5f)
        {
            if (granny.target != granny.player) granny.target = granny.player;
            if (now < grip + .15f || granny.PlayerDead) return;
            // The strike asks where the player of this computer hides, who may be somebody else.
            House.BeforeGrannyTick(granny, out int own);
            granny.StartCoroutine(granny.Playercaught());
            House.AfterGrannyTick(granny, own);
            // From this moment on the game takes him for caught when she stands before him. Without that mark she walked
            // on while he fell, and struck him once more at the end of the day. Who falls is still decided by the usual checks.
            if (!Taken(granny.player) && !Taken(granny.Player ? granny.Player.transform : null)) return;
            granny.playerGetCaught = true;
            struck = now;
            return;
        }
        // With him in her hands she goes on until he lies there, alone until the next day.
        if (struck > 0)
        {
            if (now < struck + .6f && !nav.updatePosition && face.magnitude is var gap && gap > Close)
                body.position += face / gap * Mathf.Min(gap - Close, 2.6f * Time.fixedDeltaTime);
            if (now < struck + 2.6f || Players == null && granny.playerGetCaught) return;
        }
        grip = 0;
        Unzone();
        if (cross.Active) { stage = Stage.Cross; motion.CrossFade("Walk", .3f); return; }
        if (!nav.updatePosition && back.Count > 0)
        {
            // Out again the way she came in.
            Stand(Stage.Crawl, now + 14);
            crawling = 3;
            crawlUntil = now + 4;
            motion.CrossFade("Walk", .3f);
            return;
        }
        Drop();
        Step();
    }

    // Out of a crawl space her legs carry her back to the floor she walks on. She does not jump there.
    void Return(float dt)
    {
        if (stage is Stage.Crawl or Stage.Cross || grip > 0) return;
        if (cross.Active) { cross.Leave(); return; }
        if (nav.updatePosition) return;
        if (nav.isActiveAndEnabled && nav.isOnNavMesh)
        {
            var body = nav.transform;
            body.position = Vector3.MoveTowards(body.position, nav.nextPosition, 3 * dt);
            if ((body.position - nav.nextPosition).sqrMagnitude > .001f) return;
        }
        nav.updatePosition = true;
    }

    // The game takes her for somebody who hunts already and begins nothing of its own, neither for what she sees nor
    // for her teddy bear. Only while it thinks: AfterThinking takes it back.
    void Feign()
    {
        granny.seePlayer = granny.grannyIsFollow = false;
        granny.timerSee = 0;
        granny.huntPlayer = feigned = true;
    }

    static void BeforeThinking(EnemyAIGranny __instance)
    {
        var wits = active;
        // On her way to where he crawled in. The game would send her to the spot on the floor above or beside him.
        if (wits != null && __instance == wits.granny && wits.hot >= 0 && wits.stage == Stage.Walk && !__instance.GrannyGonnaSmack && !wits.Busy && !__instance.startTimerSearch && !wits.Stunned)
        {
            wits.eye.seePlayer = wits.eye.seePlayerL = wits.eye.seePlayerR = false;
            wits.Feign();
            __instance.target = wits.goal;
        }
        if (wits != null && __instance == wits.granny && wits.Down && wits.grip == 0)
        {
            __instance.GrannyGonnaSmack = __instance.playerNearGranny = false;
            // Behind him in the crawl space her own hunt would pull her out to the floor again.
            if (wits.stage == Stage.Cross && wits.hot >= 0 && !wits.Stunned) wits.Feign();
        }
        if (wits == null || __instance != wits.granny || wits.grip == 0 || wits.gripped != 0) return;
        __instance.playerInHole = __instance.playerHiding = false;
    }
}
