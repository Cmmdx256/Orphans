using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Hero = UnityStandardAssets.Characters.FirstPerson.FirstPersonController_Egen;
using U = UnityEngine.Object;

namespace Orphans;

// Gives Granny a memory and a plan. She knows only what she sees and hears: GrannyMind keeps
// the odds of where everybody could be, this class feeds it and walks her there. Sight, doors,
// attacks, traps and the capture itself stay the game's own. Runs where her AI runs: on the host,
// or on this computer in normal Play.
internal sealed partial class GrannyWits
{
    // Quiet means crouched. Concealed is a place she has to look into: a bed, a coffin, a crawl space.
    internal struct Prey { public bool In, Concealed, Quiet; public Vector3 At; }

    internal sealed class Nook
    {
        public Vector3 Front, Inside;
        public bool Bed;
        public Func<bool> Occupied; // by the player of this computer
        public int Place = -1;
    }

    sealed class Door { public Func<bool> Open; public Vector3 At; public bool Last; public float Moved = -99; }
    enum Stage : byte { Walk, Glance, Turn, Look, Wait, Behind, Lurk, Crawl, Cross, Rise }

    readonly Wake ownWake = new(), otherWake = new(), hisWake = new();

    const int Solid = 1, Sight = 1 | 1 << 17; // Walls, and the planks over the hole in the attic floor.
    const float SightSquared = 550;
    static GrannyWits active;
    static bool patched;

    readonly EnemyAIGranny granny;
    readonly EnemyEye eye;
    readonly NavMeshAgent nav;
    readonly Animation motion;
    readonly startNewDay days;
    readonly Transform goal;
    readonly WalkWay way;
    readonly NavMeshPath route = new();
    readonly Action<Prey[]> look;
    readonly Func<int> bound;
    readonly Action<int> rout, chase;
    readonly List<Nook> nooks;
    readonly List<Vector3> holes = new();
    readonly List<Door> doors = new();
    readonly System.Random random = new();
    readonly int difficulty;

    readonly Prey[] preys = new Prey[Frame.MaxPlayers];
    readonly Vector3[] lastAt = new Vector3[Frame.MaxPlayers], speeds = new Vector3[Frame.MaxPlayers];
    readonly float[] lastSeen = new float[Frame.MaxPlayers], nextStep = new float[Frame.MaxPlayers], routed = new float[Frame.MaxPlayers];
    readonly bool[] wasIn = new bool[Frame.MaxPlayers], wasConcealed = new bool[Frame.MaxPlayers];

    IEnumerator<bool> survey;
    GrannyMap map;
    GrannyMind mind;
    int[] nookAt;
    float[] fame, closedUntil, toRunner, toHer;
    bool[] closed;

    Plan plan = new(-1, false, 0, Mood.Patrol);
    Stage stage;
    float stageUntil, nextPlan, pending, nextSweep, nextDoors, heldSince, stuckSince, lastGlance, noiseUntil, nextCut, cutUntil, trust, worth, decided, settled, asleep, doorSince, stoodSince, strayUntil, trapSince, sighted;
    Vector3 stuckAt, cutTo, cradle, trapped;
    int noise, racket, day = -1;
    bool searching, afterNoise, combNoise, chased, failed, dawn, posed;
    float trappedAt = -99;

    internal GrannyWits(EnemyAIGranny granny, List<Nook> nooks, Action<Prey[]> look, Func<int> bound, Action<int> rout, Action<int> chase = null)
    {
        this.granny = granny;
        this.nooks = nooks;
        this.look = look;
        this.bound = bound;
        this.rout = rout;
        this.chase = chase;
        eye = granny.grannyEye.GetComponent<EnemyEye>();
        nav = granny.navComponent;
        motion = granny.animationHolder.GetComponent<Animation>();
        days = U.FindObjectOfType<startNewDay>(true);
        difficulty = PlayerPrefs.GetInt("DiffData");
        skill = GrannySkill.For(difficulty);
        stoop = new Stoop(granny);
        way = new WalkWay(granny.transform);
        goal = new GameObject("OrphansGoal").transform;
        goal.position = granny.transform.position;
        Array.Fill(lastSeen, -99);
        void Hole<T>() where T : MonoBehaviour
        {
            foreach (var t in U.FindObjectsOfType<T>(true))
            {
                var area = t.GetComponent<Collider>();
                if (area && area.enabled && t.gameObject.activeInHierarchy) holes.Add(area.bounds.center);
            }
        }
        Hole<hideTrigger>(); Hole<crawlHoleTrigger>(); Hole<crawlVentilTrumma>();
        void Leaf(Component c, Func<bool> open) => doors.Add(new Door { Open = open, At = c.transform.position, Last = open() });
        foreach (var d in U.FindObjectsOfType<OpenCloseDoors>(true)) Leaf(d, () => d && d.DoorOpen);
        foreach (var d in U.FindObjectsOfType<OpenCloseSmallDoors>(true)) Leaf(d, () => d && d.DoorOpen);
        foreach (var d in U.FindObjectsOfType<OpenCloseDoorVind>(true)) Leaf(d, () => d && d.DoorOpen);
        foreach (var d in U.FindObjectsOfType<OpenCloseGarde1>(true)) Leaf(d, () => d && d.DoorOpen);
        if (!GrannyRules.Plays(difficulty)) { failed = true; return; }
        survey = Survey();
        if (!patched)
        {
            new Harmony("orphans.granny.wits").Patch(AccessTools.Method(typeof(EnemyAIGranny), "FixedUpdate"),
                prefix: new HarmonyMethod(typeof(GrannyWits), nameof(BeforeThinking)), postfix: new HarmonyMethod(typeof(GrannyWits), nameof(AfterThinking)));
            patched = true;
        }
        active = this;
    }

    internal bool Working => !failed;
    // The frame in which a clever Granny last thought anything.
    internal static int Thought { get; private set; } = -99;

    // The places she can look into. The ones the player of this computer uses say so themselves.
    internal static List<Nook> Nooks(EnemyAIGranny granny, bool car)
    {
        var list = new List<Nook>();
        void Add(GameObject outside, Transform inside, bool bed, Func<bool> occupied)
        {
            if (outside && inside) list.Add(new Nook { Front = outside.transform.position, Inside = inside.position, Bed = bed, Occupied = occupied });
        }
        var a = U.FindObjectOfType<bedButton>(true);
        var b = U.FindObjectOfType<bedButton2>(true);
        var c = U.FindObjectOfType<bedButton3>(true);
        var d = U.FindObjectOfType<coffinButton>(true);
        var e = U.FindObjectOfType<coffinButtonBackyard>(true);
        var f = car ? U.FindObjectOfType<insideCarButton>(true) : null;
        if (a) Add(a.playerPosition, granny.bedtargetTemp1, true, () => a.PlayerHiding);
        if (b) Add(b.playerPosition, granny.bedtargetTemp2, true, () => b.PlayerHiding);
        if (c) Add(c.playerPosition, granny.bedtargetTemp3, true, () => c.PlayerHiding);
        if (d) Add(d.playerPosition, granny.coffintargetTemp4, false, () => d.PlayerHiding);
        if (e) Add(e.playerPosition, granny.coffintargetTempBY, false, () => e.PlayerHiding);
        if (f) Add(f.playerPosition, granny.cartargetTemp, false, () => f.PlayerHiding);
        return list;
    }

    internal void Dispose()
    {
        if (active == this) active = null;
        Release();
        if (goal) U.Destroy(goal.gameObject);
    }

    void Release()
    {
        if (!granny) return;
        Unzone();
        grip = 0;
        Lose(0, 0);
        kneeling = false;
        if (nav && !nav.updatePosition) nav.updatePosition = true;
        if (Present && !Busy && stage != Stage.Walk) Step();
        stage = Stage.Walk;
        if (granny.target == goal) granny.target = granny.nav1;
    }

    static void AfterThinking(EnemyAIGranny __instance)
    {
        var wits = active;
        if (wits == null || __instance != wits.granny) return;
        if (wits.feigned) wits.feigned = __instance.huntPlayer = __instance.grannyIsFollow = false;
        if (wits.failed) return;
        try { wits.Drive(); }
        catch (Exception e) { wits.Fail(e); }
    }

    // Whatever goes wrong here, she goes back to being the original Granny.
    void Fail(Exception e)
    {
        failed = true;
        Plugin.Output.LogError("Granny's plan stopped: " + e);
        Release();
    }

    // Once a frame.
    internal void Tick()
    {
        if (failed || !granny) return;
        try
        {
            Thought = Time.frameCount;
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            if (nav) Return(dt);
            if (survey != null)
            {
                var clock = Stopwatch.StartNew();
                while (clock.Elapsed.TotalMilliseconds < 1.5)
                    if (!survey.MoveNext()) { survey = null; break; }
                return;
            }
            look(preys);
            int today = days ? (int)days.daysCounter : 1;
            if (today != day) { day = today; Wake(); }
            Roster();
            pending += dt;
            if (pending < .05f) return;
            float passed = Mathf.Min(pending, 2);
            pending = 0;
            mind.Advance(passed);
            if (Present) Sense(passed);
            else for (int i = 0; i < preys.Length; i++) { lastAt[i] = preys[i].At; wasConcealed[i] = preys[i].Concealed; }
        }
        catch (Exception e) { Fail(e); }
    }

    // ---- The house as she knows it ----

    // The rooms, stairs, cellars and garden from the game's own walkable floor, a little each frame.
    IEnumerator<bool> Survey()
    {
        var places = new List<Place>();
        var spread = new PatrolSpread();
        if (!granny.nav3 || !NavMesh.SamplePosition(granny.nav3.position, out var start, 2, -1)) throw new InvalidOperationException("No floor to walk on");
        bool Reached(Vector3 p) => NavMesh.CalculatePath(start.position, p, -1, route) && route.status == NavMeshPathStatus.PathComplete;
        bool Add(Vector3 near, float reach)
        {
            if (!NavMesh.SamplePosition(near, out var hit, reach, -1)) return false;
            var p = hit.position;
            if (!Reached(p) || !spread.Add(p.x, p.y, p.z)) return false;
            places.Add(new Place(Pure(p), PlaceKind.Open));
            return true;
        }
        var area = new Bounds(start.position, Vector3.zero);
        foreach (var t in new[] { granny.nav1, granny.nav2, granny.nav3, granny.nav4, granny.nav5, granny.nav6, granny.nav7, granny.nav8,
            granny.nav9, granny.nav10, granny.nav11, granny.nav12, granny.nav13, granny.nav14, granny.nav15, granny.nav16 }) if (t)
        {
            area.Encapsulate(t.position);
            Add(t.position, 2.4f);
        }
        foreach (var d in doors) area.Encapsulate(d.At);
        area.Expand(new Vector3(10, 2, 10));
        for (float y = area.min.y; y <= area.max.y; y += 2.2f)
            for (float x = area.min.x; x <= area.max.x; x += 4)
            {
                for (float z = area.min.z; z <= area.max.z; z += 4) Add(new Vector3(x, y, z), 1.6f);
                yield return true;
            }

        int open = places.Count;
        if (open == 0) throw new InvalidOperationException("No rooms to search");
        foreach (var nook in nooks)
        {
            if (!NavMesh.SamplePosition(nook.Front, out var hit, 3, -1) || !Reached(hit.position)) continue;
            nook.Front = hit.position;
            nook.Place = places.Count;
            places.Add(new Place(Pure(hit.position), PlaceKind.Hide));
        }
        foreach (var hole in holes)
        {
            // Some of these zones hang above a floor she cannot reach them from.
            // The nearest floor may be behind a wall. She needs the side the opening is on, best of all
            // one where no chair stands in her way when she bends down and goes in.
            float near = float.PositiveInfinity;
            var mouth = hole;
            bool opens = false;
            for (int side = -1; side < 24; side++)
            {
                var probe = side < 0 ? hole : hole + Quaternion.Euler(0, side % 12 * 30, 0) * Vector3.forward * (side < 12 ? 2.2f : 4);
                if (!NavMesh.SamplePosition(probe, out var spot, side < 0 ? 5 : 1.6f, -1) || Mathf.Abs(spot.position.y - hole.y) > 2.5f) continue;
                float away = Vector3.Distance(spot.position, hole);
                bool through = Deep(spot.position, hole) > away - 1.2f;
                float worse = through ? 0 : Physics.Linecast(spot.position + Vector3.up * .6f, hole, Solid, QueryTriggerInteraction.Ignore) ? 40 : 15;
                if (away + worse >= near || away > 6 || !Reached(spot.position)) continue;
                near = away + worse;
                opens = through;
                mouth = spot.position;
            }
            yield return true;
            if (float.IsPositiveInfinity(near)) continue;
            var p = Pure(mouth);
            if (places.Skip(open).Any(q => (q.At - p).Length() < 2)) continue;
            if (opens) holeAt[places.Count] = hole;
            places.Add(new Place(p, PlaceKind.Hole));
        }
        yield return true;
        // The mouths of the ways players crawl along.
        while (!Passages.Known(granny)) yield return true;
        foreach (var passage in Passages.All)
            for (int end = 0; end < 2; end++)
            {
                if (!Reached(passage.Mouth(end))) continue;
                tunnels[places.Count] = (passage, end);
                places.Add(new Place(Pure(passage.Mouth(end)), PlaceKind.Hole));
            }
        yield return true;

        var ways = new List<Way>();
        for (int i = 0; i < places.Count; i++)
        {
            var near = new List<(float, int)>();
            for (int j = 0; j < open; j++)
            {
                if (j == i || i < open && j < i) continue;
                var d = places[j].At - places[i].At;
                if (Math.Abs(d.Y) < 5 && d.X * d.X + d.Z * d.Z < 90) near.Add((d.Length(), j));
            }
            near.Sort();
            int joined = 0;
            foreach (var (straight, j) in near)
            {
                if (!NavMesh.CalculatePath(Unity(places[i].At), Unity(places[j].At), -1, route) || route.status != NavMeshPathStatus.PathComplete) continue;
                float length = Length(route);
                if (length > straight * 1.6f + 2) continue;
                ways.Add(new Way(i, j, Mathf.Max(.5f, length)));
                if (++joined == 3 && i >= open) break;
            }
            yield return true;
        }
        // The old house and the garden hang together by longer walks than two rooms do.
        var part = new int[places.Count];
        for (int joins = 0; joins < 24; joins++)
        {
            Parts(part, ways);
            int lost = Array.FindIndex(part, 0, open, p => p != part[0]);
            if (lost < 0) break;
            var links = new List<(float, int, int)>();
            for (int i = 0; i < open; i++)
                for (int j = 0; j < open; j++)
                    if (part[i] == part[lost] && part[j] != part[lost]) links.Add(((places[i].At - places[j].At).LengthSquared(), i, j));
            links.Sort();
            var link = new Way(-1, -1, float.PositiveInfinity);
            foreach (var (_, i, j) in links.Take(16))
                if (NavMesh.CalculatePath(Unity(places[i].At), Unity(places[j].At), -1, route) && route.status == NavMeshPathStatus.PathComplete && Length(route) is var far && far < link.Length)
                    link = new Way(i, j, far);
            if (link.A < 0) break;
            ways.Add(link);
            yield return true;
        }

        var sees = new int[places.Count][];
        for (int i = 0; i < places.Count; i++)
        {
            var view = new List<int>();
            var from = Unity(places[i].At) + Vector3.up * 3;
            for (int j = 0; j < open; j++)
            {
                var d = places[j].At - places[i].At;
                if (d.LengthSquared() < SightSquared && !Physics.Linecast(from, Unity(places[j].At) + Vector3.up * 1.8f, Solid, QueryTriggerInteraction.Ignore)) view.Add(j);
            }
            sees[i] = view.ToArray();
            yield return true;
        }

        int n = places.Count;
        nookAt = new int[n];
        Array.Fill(nookAt, -1);
        for (int k = 0; k < nooks.Count; k++) if (nooks[k].Place >= 0) nookAt[nooks[k].Place] = k;
        fame = new float[n];
        closedUntil = new float[n];
        closed = new bool[n];
        toRunner = new float[n];
        toHer = new float[n];
        map = new GrannyMap(places.ToArray(), ways.ToArray(), sees);
        mind = new GrannyMind(map, skill);
        // Whoever wants out has to come to the ways out.
        foreach (var exit in U.FindObjectsOfType<CheckExitDoor>(true)) Tempt(exit.transform.position, .8f);
        foreach (var exit in U.FindObjectsOfType<checkIronDoors>(true)) Tempt(exit.transform.position, .8f);
        foreach (var exit in U.FindObjectsOfType<insideCarButton>(true)) Tempt(exit.transform.position, .8f);
    }

    static void Parts(int[] part, List<Way> ways)
    {
        for (int i = 0; i < part.Length; i++) part[i] = i;
        for (bool changed = true; changed;)
        {
            changed = false;
            foreach (var w in ways)
            {
                if (part[w.A] == part[w.B]) continue;
                part[w.A] = part[w.B] = Math.Min(part[w.A], part[w.B]);
                changed = true;
            }
        }
    }

    internal static float Length(NavMeshPath path)
    {
        var corners = path.corners;
        float sum = 0;
        for (int i = 1; i < corners.Length; i++) sum += Vector3.Distance(corners[i - 1], corners[i]);
        return sum;
    }

    static System.Numerics.Vector3 Pure(Vector3 v) => new(v.x, v.y, v.z);
    static Vector3 Unity(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

    // The place of the map somebody is really at. The nearest one can be behind a wall.
    int Stop(Vector3 at)
    {
        int best = -1;
        if (NavMesh.SamplePosition(at, out var feet, 3, -1))
        {
            float nearest = 81;
            for (int i = 0; i < map.Count; i++)
            {
                if (map[i].Kind != PlaceKind.Open) continue;
                var to = Unity(map[i].At);
                float away = (to - feet.position).sqrMagnitude;
                if (away >= nearest || Mathf.Abs(to.y - feet.position.y) > 3 || NavMesh.Raycast(feet.position, to, out _, -1)) continue;
                nearest = away;
                best = i;
            }
        }
        return best >= 0 ? best : map.Nearest(Pure(at), true);
    }

    // Places where players keep turning up are worth a look on a quiet round, also on later days.
    void Tempt(Vector3 at, float by)
    {
        int place = Stop(at);
        if (place < 0) return;
        fame[place] = Mathf.Min(3, fame[place] + by);
        mind.Interest(place, 1 + fame[place]);
    }

    // ---- What she notices ----

    internal static bool Dazed(EnemyAIGranny granny) => granny.hitByGun || granny.hitByArrow || granny.hitByPepper || granny.hitByPepperStart ||
        granny.grannyPepperReact || granny.hitByCar || granny.freeze || granny.ragdollSpawn || granny.bastuKilled;
    internal static bool Hunts(EnemyAIGranny granny, GrannyWits wits) =>
        granny.isActiveAndEnabled && !Dazed(granny) && (granny.huntPlayer || wits?.Pursued >= 0);
    bool Stunned => Dazed(granny);
    bool Present => granny.isActiveAndEnabled && !Stunned && !granny.playerGetCaught && nav && nav.isActiveAndEnabled && nav.isOnNavMesh;

    void Wake()
    {
        mind.Begin(0);
        plan = plan with { Place = -1 };
        stage = Stage.Walk;
        // The game puts her somewhere else for the new day. A way she was crawling along is over.
        if (cross.Active) cross.Forget();
        if (nav && !nav.updatePosition) nav.updatePosition = true;
        Unzone();
        grip = 0;
        Lose(0, 0);
        kneeling = false;
        rush = cold = 0;
        round.Clear();
        nextWhim = nextBehind = 0;
        dawn = true;
        settled = Time.time + 5; // Things drop into place while the day starts.
        Array.Clear(wasIn);
        Array.Clear(closedUntil);
        Array.Fill(lastSeen, -99);
        Array.Clear(routed);
        foreach (var door in doors) { door.Last = door.Open(); door.Moved = -99; }
    }

    void Roster()
    {
        for (int i = 0; i < preys.Length; i++)
        {
            if (preys[i].In == wasIn[i]) continue;
            wasIn[i] = preys[i].In;
            if (!wasIn[i]) { mind.Leave(i); continue; }
            mind.Join(i);
            lastAt[i] = preys[i].At;
            speeds[i] = Vector3.zero;
            wasConcealed[i] = preys[i].Concealed;
            // Everybody wakes up in the same room. She does not wait beside the bed.
            if (dawn)
            {
                cradle = preys[i].At;
                asleep = Time.time + 35;
            }
        }
        if (dawn && Array.IndexOf(wasIn, true) >= 0) dawn = false;
    }

    void Sense(float dt)
    {
        float now = Time.time;
        var sensor = eye.myTransform ? eye.myTransform : eye.transform;
        Vector3 from = sensor.position, ahead = sensor.forward, here = nav.transform.position;
        if (now >= nextSweep) { nextSweep = now + .2f; Sweep(from, ahead); }
        if (now >= nextDoors) { nextDoors = now + .25f; Listen(now, here); }
        int hunted = granny.grannyIsFollow ? bound() : -1;
        // Whoever carries her teddy bear about she knows of, wherever they are.
        int thief = Players != null ? Players.Thief : granny.playerHaveTeddy ? 0 : -1;
        for (int i = 0; i < preys.Length; i++)
        {
            if (!preys[i].In) continue;
            var at = preys[i].At;
            if (i == thief) lastSeen[i] = now;
            speeds[i] = Unity(GrannyRules.Speed(Pure(speeds[i]), Pure(at - lastAt[i]), dt));
            lastAt[i] = at;
            if (i == hunted || now - lastSeen[i] < 2.5f) Scent(now, i);
            if (preys[i].Concealed)
            {
                if (!wasConcealed[i] && now - lastSeen[i] < 1.2f)
                {
                    int place = HidingPlace(i);
                    if (place >= 0)
                    {
                        mind.Hid(i, place);
                        // Before her eyes. She does not stop to look round first, and she runs.
                        rush = now + 9;
                        nextPlan = 0;
                    }
                }
                wasConcealed[i] = true;
                continue;
            }
            wasConcealed[i] = false;
            var gap = at - from;
            bool seen = gap.sqrMagnitude < SightSquared && Vector3.Dot(gap, ahead) > 0 &&
                (Clear(from, at + Vector3.up * .8f) || Clear(from, at));
            // The game itself runs straight after the player it hunts for a while, around corners too.
            if (seen || i == hunted)
            {
                if (now - lastSeen[i] > 12) Tempt(at, .5f);
                lastSeen[i] = now;
                mind.Seen(i, map[Stop(at)].At, Pure(new Vector3(speeds[i].x, 0, speeds[i].z)));
                continue;
            }
            if (now < nextStep[i]) continue;
            var pace = speeds[i];
            pace.y = 0;
            float surely = GrannyRules.Hears(Pure(at - here), pace.magnitude, preys[i].Quiet, skill.Ears);
            if (surely <= 0 || His(i, now)) continue;
            nextStep[i] = now + .7f;
            mind.Heard(Pure(at), 2 + Vector3.Distance(at, here) * .22f, surely);
        }
    }

    static bool Clear(Vector3 a, Vector3 b) => !Physics.Linecast(a, b, Sight, QueryTriggerInteraction.Ignore);

    // Rooms she can look into and finds empty.
    void Sweep(Vector3 from, Vector3 ahead)
    {
        for (int i = 0; i < map.Count; i++)
        {
            if (map[i].Kind != PlaceKind.Open) continue;
            var to = Unity(map[i].At) + Vector3.up * 1.8f;
            var gap = to - from;
            float away = gap.sqrMagnitude;
            if (away > SightSquared || Vector3.Dot(gap, ahead) < .3f * Mathf.Sqrt(away) || !Clear(from, to)) continue;
            mind.Empty(i, away < 100 ? .8f : .5f);
        }
    }

    // Doors: she hears one move nearby, and one that stands differently tells her how long ago.
    void Listen(float now, Vector3 here)
    {
        foreach (var door in doors)
        {
            bool open = door.Open();
            if (open != door.Last)
            {
                door.Last = open;
                bool hers = Household(door.At, 5);
                bool theirs = false;
                for (int i = 0; i < preys.Length && !theirs; i++) theirs = preys[i].In && !His(i, now) && Vector3.Distance(door.At, preys[i].At) < 6.5f;
                if (hers || !theirs) continue;
                var gap = door.At - here;
                if (new Vector2(gap.x, gap.z).magnitude + Mathf.Abs(gap.y) * 1.6f < 24) mind.Heard(Pure(door.At), 3, .75f);
                else door.Moved = now;
            }
            else if (now - door.Moved < 60 && Vector3.Distance(door.At, here) < 14 && Mathf.Abs(door.At.y - here.y) < 4)
            {
                mind.Trace(Pure(door.At), now - door.Moved);
                door.Moved = -99;
            }
        }
    }

    // The bed, coffin or crawl space a hidden player went into.
    int HidingPlace(int slot)
    {
        if (slot == 0)
            foreach (var nook in nooks) if (nook.Place >= 0 && nook.Occupied()) return nook.Place;
        int best = -1;
        float nearest = 6;
        for (int i = 0; i < map.Count; i++)
        {
            if (map[i].Kind == PlaceKind.Open) continue;
            var gap = Unity(map[i].At) - preys[slot].At;
            float away = new Vector2(gap.x, gap.z).magnitude + Mathf.Abs(gap.y) * .5f;
            if (away < nearest) { nearest = away; best = i; }
        }
        // Somewhere on a way under the house: the mouth on her side.
        foreach (var (place, tunnel) in tunnels)
        {
            if (tunnel.Way.Off(preys[slot].At) > 2.4f) continue;
            float away = Vector3.Distance(Unity(map[place].At), nav.transform.position) * .01f;
            if (away < nearest) { nearest = away; best = place; }
        }
        return best;
    }

    // ---- What she does about it ----

    void Drive()
    {
        if (mind == null) return;
        float now = Time.time;
        if (grip > 0) { Strike(now); return; }
        NativePlayers.LetGo(granny);
        ownWake.Mark(now, Pure(nav.transform.position));
        if (BenOE.Body) otherWake.Mark(now, Pure(BenOE.Body.position));
        if (Grandpa.Current?.Body is { } his && his) hisWake.Mark(now, Pure(his.position));
        Whole(now);
        // The game's own scenes: a capture, a look under the bed, a trap being set, a stun.
        if ((!Present || granny.PlayerDead || granny.PlayerEscaped || granny.attackingPlayer || granny.startAttack) && Kneels(now)) return;
        if (!Present || granny.PlayerDead || granny.PlayerEscaped || granny.grannyLookUnderBed || granny.attackingPlayer || granny.startAttack ||
            granny.grannyInBastu || granny.playerStartCar || granny.prisondoorClosed)
        { Lose(now, 4); Drop(); return; }
        Rises(now);
        // Bent down she comes out first and stands up, before she does anything else.
        if (Down) { Examine(now); return; }
        // Somebody touched her. She needs her legs, even when she was just looking around.
        if (granny.GrannyGonnaSmack) { Interrupt(); return; }
        if (Hot(now)) return;
        if (granny.seePlayer || granny.huntPlayer || granny.grannyIsFollow)
        {
            searching = afterNoise = false;
            chased = true;
            round.Clear();
            Interrupt();
            if (Reaches(now)) return;
            if (granny.grannyIsFollow) Intercept(now);
            return;
        }
        if (now < rush)
        {
            // The game ends the look round by itself, with everything that belongs to it.
            searching = afterNoise = combNoise = chased = false;
            if (granny.startTimerSearch) { granny.timerSearch = 99; return; }
        }
        if (granny.startTimerSearch)
        {
            // She used to stand and look around for eight seconds while the player walked off.
            if (!searching) { searching = true; granny.timerSearch = Mathf.Max(granny.timerSearch, afterNoise ? 5 : 6.4f); }
            // Whatever she heard or saw before is what she is looking through this room for.
            combNoise |= afterNoise;
            Drop();
            return;
        }
        if (searching)
        {
            searching = false;
            if (combNoise || chased) Comb(nav.transform.position, chased && Rolls(.3f + skill.Comb));
            combNoise = chased = false;
        }
        // She bends down for five seconds to set a trap and goes on afterwards.
        if (!granny.droppingBeartrap) trapSince = 0;
        else if (trapSince == 0) trapSince = now;
        if (trapSince > 0 && now - trapSince < 8)
        {
            if (stage != Stage.Walk) Drop();
            Hold();
            stuckSince = heldSince = 0;
            return;
        }
        if (Noise(now)) { Interrupt(); return; }
        if (stage != Stage.Walk) { Examine(now); return; }
        Walk(now);
    }

    void Drop()
    {
        plan = plan with { Place = -1 };
        stage = Stage.Walk;
        nextPlan = stuckSince = doorSince = heldSince = cutUntil = 0;
    }

    // A door she waits at and a trap she sets keep her still. Her legs are the game's until it is done.
    bool Busy => granny.grannySeeDoor || granny.grannySeeLockedDoor || granny.droppingBeartrap && Time.time - trapSince < 8;

    // She stood still to look at something. Now she needs her legs again.
    void Interrupt()
    {
        if (stage != Stage.Walk && nav.speed < .05f && !Busy) Step();
        Drop();
    }

    void Step()
    {
        Move(granny.walkSpeed);
        motion.CrossFade("Walk", .25f);
    }

    // Boxes she walks into herself, or that ben OE knocks over on his rounds, tell her nothing.
    bool Household(Vector3 at, float reach) =>
        Vector3.Distance(at, nav.transform.position) < reach || BenOE.Body && Vector3.Distance(at, BenOE.Body.position) < 4.5f ||
        Grandpa.Current?.Body is { } his && his && Vector3.Distance(at, his.position) < 4.5f;

    // A box tumbles on and falls when they are already some way further. She used to turn round for it.
    // With a player close enough to have thrown something she goes and looks.
    bool Leftover(float now, Vector3 at)
    {
        for (int i = 0; i < preys.Length; i++) if (preys[i].In && !preys[i].Concealed && Vector3.Distance(at, preys[i].At) < 12) return false;
        return ownWake.Near(now, Pure(at), 3.2f) || otherWake.Near(now, Pure(at), 4.5f) || hisWake.Near(now, Pure(at), 4.5f);
    }

    // Grandpa is after this player and she has not seen them herself.
    bool His(int i, float now) => Grandpa.Current is { } he && GrannyRules.HisAffair(he.SinceHunted(i), now - lastSeen[i]);

    // Made by the player he is after, with nobody else near it.
    bool HisRacket(float now, Vector3 at)
    {
        bool his = false;
        for (int i = 0; i < preys.Length; i++)
        {
            if (!preys[i].In) continue;
            float away = Vector3.Distance(at, preys[i].At);
            if (!His(i, now)) { if (away < 12) return false; }
            else his |= away < 9;
        }
        return his;
    }

    // Something fell. The game walks her to it, she only remembers why.
    bool Noise(float now)
    {
        afterNoise = false;
        if (!granny.grannyHearObject) { noise = 0; return false; }
        var source = granny.target;
        if (!source || source == goal || !source.name.StartsWith("TempNav", StringComparison.Ordinal)) return false;
        int id = source.GetInstanceID();
        if (id != noise && id != racket)
        {
            if (now < settled || Household(source.position, 3.2f) || Leftover(now, source.position) || HisRacket(now, source.position)) racket = id;
            else
            {
                noise = id;
                noiseUntil = now + 24;
                mind.Heard(Pure(source.position), 3, 1);
            }
        }
        if (id == racket)
        {
            granny.grannyHearObject = granny.grannyHearPlayer = false;
            return false;
        }
        afterNoise = true;
        if (now < noiseUntil) return true;
        // She cannot get there.
        granny.grannyHearObject = granny.grannyHearPlayer = false;
        return afterNoise = false;
    }

    void Walk(float now)
    {
        var here = nav.transform.position;
        // Shut in between things that stop her, the game's own wandering finds the way out.
        if (now < strayUntil) return;
        if (now >= nextPlan) { Whim(now, here); Choose(now, here); }
        else if (plan.Place < 0)
        {
            // A breath after a visit. Without a place to go the game moves her, and that is not held up.
            if (granny.target == goal) Hold();
            return;
        }
        if (plan.Place < 0)
        {
            // Nowhere to go from here. The game's own wandering gets her out.
            if (granny.target == goal) granny.newNav();
            return;
        }
        if (granny.target != goal) granny.target = goal;
        Hold();
        Pace(now);
        if (LooksBehind(now)) return;
        var gap = goal.position - here;
        if (Mathf.Abs(gap.y) < 2.5f && gap.x * gap.x + gap.z * gap.z < (plan.Look ? 3.2f : 5) && Reached(here)) { Arrive(now); return; }

        if (stuckSince == 0 || (here - stuckAt).sqrMagnitude > .5f) { stuckAt = here; stuckSince = now; doorSince = 0; return; }
        if (Busy || nav.speed < .05f)
        {
            // Breaking a lock takes her four seconds. What still holds her after nine will not open.
            stuckSince = now;
            if (doorSince == 0) doorSince = now;
            if (now - doorSince < 9) return;
        }
        else if (now - stuckSince < 3.5f) return;
        closedUntil[plan.Place] = now + 30;
        bool again = now - trappedAt < 25 && (here - trapped).sqrMagnitude < 9;
        trapped = here;
        trappedAt = now;
        Drop();
        if (!again) return;
        strayUntil = now + 6;
        granny.newNav();
    }

    // Near is not there: the place can be behind a wall or a railing. On stairs the straight line
    // fails as well, but then only a step or two of her way is left.
    bool Reached(Vector3 here) => !NavMesh.Raycast(here, goal.position, out _, -1) ||
        !nav.pathPending && nav.pathStatus == NavMeshPathStatus.PathComplete &&
        (nav.destination - goal.position).sqrMagnitude < 4 && nav.remainingDistance < 2.4f;

    // Keeps the game's own waiting and wandering from interrupting a plan.
    void Hold()
    {
        granny.waypointStart = true;
        granny.waypointStop = false;
        granny.timer = granny.safeTimer = granny.safeTimerStandStill = 0;
    }

    void Choose(float now, Vector3 here)
    {
        nextPlan = now + .5f;
        // Once decided she goes through with it, unless she learns something or sees that nobody is there.
        bool news = mind.Freshness > trust + .01f;
        trust = mind.Freshness;
        if (news) round.Clear();
        else if (Round(now, here)) return;
        if (plan.Place >= 0 && !news && now < decided + 14 && now >= closedUntil[plan.Place] && Worth(plan.Place) > .55f * worth) return;
        int from = Stop(here);
        Bar(now, here, from);
        for (int tries = 0; tries < 6; tries++)
        {
            var next = mind.Next(from, closed);
            if (next.Place < 0) { plan = next; return; }
            var to = Unity(map[next.Place].At);
            // The room next door is no better guess. Turning round for it only looks lost.
            if (plan.Place >= 0 && next.Place != plan.Place && !next.Look && now < decided + 6 && now >= closedUntil[plan.Place] &&
                (to - goal.position).sqrMagnitude < 36 && Mathf.Abs(to.y - goal.position.y) < 2.5f) { mind.Keep(plan.Place); return; }
            if (next.Place == plan.Place || way.Open(here, to, route))
            {
                if (next.Place != plan.Place) stuckSince = 0;
                plan = next;
                worth = Worth(next.Place);
                decided = now;
                goal.position = to;
                return;
            }
            closedUntil[next.Place] = now + 25;
            closed[next.Place] = true;
        }
        plan = plan with { Place = -1 };
    }

    void Bar(float now, Vector3 here, int from)
    {
        bool polite = now < asleep && mind.Freshness == 0 && Vector3.Distance(here, cradle) > 14;
        for (int i = 0; i < closed.Length; i++)
            closed[i] = i != from && (now < closedUntil[i] || polite && Vector3.Distance(Unity(map[i].At), cradle) < 11);
    }

    float Worth(int place)
    {
        if (map[place].Kind != PlaceKind.Open) return mind.Chance(place);
        float sum = 0;
        foreach (int i in map.Sees(place)) sum += mind.Chance(i);
        return sum;
    }

    // The animation follows the feet. A speed of zero belongs to a door, a trap or a scene of the game.
    void Pace(float now)
    {
        float pace = now < rush ? granny.grannysFollowSpeed : granny.walkSpeed;
        if (nav.speed > .05f) { heldSince = 0; if (Mathf.Abs(nav.speed - pace) > .01f) Move(pace); return; }
        if (Busy || heldSince == 0) heldSince = now;
        else if (now - heldSince > 1.5f) { heldSince = 0; Step(); }
    }

    void Move(float pace)
    {
        nav.speed = pace;
        var walk = motion["Walk"];
        if (walk) walk.speed = pace * .5f;
    }

    void Arrive(float now)
    {
        int place = plan.Place;
        if (Lurking) { Lurk(now); return; }
        if (plan.Look)
        {
            Stand(Stage.Turn, now + .5f);
            return;
        }
        mind.Empty(place, .97f);
        bool eager = plan.Mood != Mood.Patrol;
        nextPlan = Mathf.Max(now, decided + .4f);
        plan = plan with { Place = -1 };
        if (now - lastGlance < (eager ? 8 : 12) || random.NextDouble() > .4) return;
        lastGlance = now;
        Stand(Stage.Glance, now + (eager ? 1.8f : 2.9f));
    }

    void Stand(Stage next, float until)
    {
        stage = next;
        stageUntil = until;
        posed = false;
        stoodSince = 0;
        nav.speed = 0;
    }

    // The game lets her arms down once when her feet stop. A look that starts before that is cut off.
    void Pose(float now, string clip)
    {
        if (posed) return;
        if (nav.velocity.sqrMagnitude > .01f) stoodSince = 0;
        else if (stoodSince == 0) stoodSince = now;
        if (stoodSince > 0 && now - stoodSince > .1f || now > stageUntil + 1.5f) { posed = true; motion.CrossFade(clip, .3f); }
    }

    void Examine(float now)
    {
        // A door or a trap comes first.
        if (Busy && !Down) { Drop(); return; }
        Hold();
        nav.speed = 0;
        if (Special(now)) return;
        if (stage == Stage.Glance) Pose(now, "Look");
        int place = plan.Place;
        int nook = place >= 0 ? nookAt[place] : -1;
        if (stage == Stage.Turn || stage == Stage.Look || stage == Stage.Wait)
        {
            var inside = nook >= 0 ? nooks[nook].Inside : goal.position;
            var face = inside - nav.transform.position;
            face.y = 0;
            if (nook >= 0 && face.sqrMagnitude > .1f)
                nav.transform.rotation = Quaternion.RotateTowards(nav.transform.rotation, Quaternion.LookRotation(face), 260 * Time.fixedDeltaTime);
        }
        if (now < stageUntil) return;
        switch (stage)
        {
            case Stage.Turn:
                // In normal Play the game has its own scene for a player found under a bed.
                if (nook >= 0 && rout == null && nooks[nook].Occupied()) { Catch(); return; }
                if (nook < 0 && place >= 0 && (Enters(now, place) || Crawls(now, place))) return;
                bool bed = nook >= 0 && nooks[nook].Bed;
                Pose(now, bed ? "lookBed" : "Look");
                if (!posed) return;
                stage = Stage.Look;
                stageUntil = now + (bed ? 1.7f : nook >= 0 ? 1.4f : 3.6f);
                return;
            case Stage.Look when nook >= 0:
                bool found = false;
                for (int i = 0; i < preys.Length; i++)
                {
                    if (!preys[i].In || !preys[i].Concealed || HidingPlace(i) != place || now - routed[i] < 4) continue;
                    found = true;
                    routed[i] = now;
                    lastSeen[i] = now;
                    rout?.Invoke(i);
                }
                if (found) { stage = Stage.Wait; stageUntil = now + 1.5f; return; }
                mind.Looked(place, true);
                break;
            case Stage.Look:
                mind.Looked(place, false);
                break;
            case Stage.Wait:
                mind.Looked(place, true);
                break;
        }
        stage = Stage.Walk;
        if (place >= 0) Rounded(place);
        plan = plan with { Place = -1 };
        nextPlan = 0;
        Step();
    }

    void Catch()
    {
        stage = Stage.Walk;
        plan = plan with { Place = -1 };
        Step();
        granny.target = granny.player;
        granny.timerSee = granny.timerBed = 0;
        granny.huntPlayer = granny.grannyIsFollow = true;
    }

    // Runs to where the player will be, not to where they were. Around a loop she takes the other side.
    void Intercept(float now)
    {
        int slot = bound();
        if ((uint)slot >= preys.Length || !preys[slot].In || preys[slot].Concealed || granny.target != granny.player ||
            Busy || nav.speed < .05f) { cutUntil = 0; return; }
        var here = nav.transform.position;
        var at = preys[slot].At;
        var run = speeds[slot];
        run.y = 0;
        float gap = Vector3.Distance(at, here);
        // Whoever is in sight or close by is run down, not headed off. Every change of mind costs her
        // the speed she has, so a glimpse is not enough for one, and a corner is kept for a while.
        if (gap < 8 || !skill.Cuts) { cutUntil = 0; sighted = now; }
        else if (granny.seePlayer) sighted = now;
        else if (now >= nextCut && now - sighted > 1)
        {
            nextCut = now + .4f;
            int runner = Stop(at);
            map.Distances(runner, toRunner);
            map.Distances(Stop(here), toHer);
            int corner = GrannyRules.CutOff(map, Pure(at), Pure(run), 5, toRunner, toHer, nav.speed, Pure(here), toHer[runner]);
            if (corner >= 0 && way.Open(here, Unity(map[corner].At), route)) { cutTo = Unity(map[corner].At); cutUntil = now + 1.5f; }
        }
        if (now < cutUntil) { nav.SetDestination(cutTo); return; }
        float lead = Vector3.Dot(run, here - at) > 0 ? 0 : GrannyRules.Lead(gap, nav.speed, run.magnitude);
        if (lead <= 0 || !NavMesh.SamplePosition(at, out var feet, 3, -1)) return;
        var to = feet.position + run * lead;
        if (NavMesh.Raycast(feet.position, to, out var wall, -1)) to = wall.position;
        nav.SetDestination(to);
    }
}

internal sealed partial class Session
{
    GrannyWits soloWits;
    bool soloWitsStarted;
    float nextSoloWits;

    void TickSoloWits(int scene)
    {
        if (scene != 3 || room != null || loading || !UI.Clever.Value)
        {
            soloWits?.Dispose();
            soloWits = null;
            soloWitsStarted = false;
            return;
        }
        if (!Compatibility.Supported) return;
        if (!soloWitsStarted)
        {
            if (Time.unscaledTime < nextSoloWits) return;
            nextSoloWits = Time.unscaledTime + .5f;
            var hero = U.FindObjectsOfType<Hero>(true).FirstOrDefault();
            var granny = U.FindObjectsOfType<EnemyAIGranny>(true).FirstOrDefault();
            if (!hero || !granny || !granny.isActiveAndEnabled) return;
            soloWitsStarted = true;
            soloWits = new GrannyWits(granny, GrannyWits.Nooks(granny, true), preys =>
            {
                bool there = hero && !hero.playerCaught && !hero.playerEscape && !granny.PlayerDead && !granny.PlayerEscaped;
                preys[0] = there ? new GrannyWits.Prey
                {
                    In = true, Quiet = hero.playerCrouch, At = hero.transform.position,
                    Concealed = granny.playerInHole || granny.playerHidingUnderBed || granny.playerHidingInCoffin ||
                        granny.playerHidingInCoffinBackyard || granny.playerHidingInCar
                } : default;
            }, () => 0, null);
        }
        soloWits?.Tick();
    }
}

// Whether somebody Granny's size gets through. The walkable floor runs on under steel doors,
// planks and closed bookshelves.
internal sealed class WalkWay
{
    const int Solid = 1;
    readonly Transform self;
    internal readonly Rigidbody[] Boxes;

    internal WalkWay(Transform self)
    {
        this.self = self;
        Boxes = U.FindObjectsOfType<Rigidbody>(true).Where(b => b.transform.parent && b.transform.parent.name == "AllaKartonger").ToArray();
    }

    internal bool Open(Vector3 from, Vector3 to, NavMeshPath route) =>
        NavMesh.CalculatePath(from, to, -1, route) && route.status == NavMeshPathStatus.PathComplete && !Barred(route);

    internal bool Barred(NavMeshPath route)
    {
        var corners = route.corners;
        for (int i = 1; i < corners.Length; i++)
        {
            Vector3 a = corners[i - 1] + Vector3.up * 1.12f, b = corners[i] + Vector3.up * 1.12f;
            if (!Physics.Linecast(a, b, Solid, QueryTriggerInteraction.Ignore)) continue;
            foreach (var hit in Physics.RaycastAll(a, (b - a).normalized, (b - a).magnitude, Solid, QueryTriggerInteraction.Ignore))
                if (Blocks(hit.collider)) return true;
        }
        return false;
    }

    // Doors they can open or force and cardboard boxes stop neither ben OE nor Granny.
    // The house and its floors are what the walkable area was made from. Stairs cross the line.
    internal bool Blocks(Collider c)
    {
        var work = CoopState.AtDoor(c.tag, 0);
        if (work != DoorWork.None) return work == DoorWork.Shut;
        if (c.name == "HouseNy" || c.tag == "golv" || c.GetComponent<OpenCloseDoors>() || c.GetComponent<OpenCloseSmallDoors>() || c.GetComponent<OpenCloseDoorVind>()) return false;
        // What a player can push away stands in nobody's way: a wooden box beside the tunnel used to send them all
        // round the house to its other end.
        var body = c.attachedRigidbody;
        if (body && (!body.isKinematic || body.transform.root.name == "AllaMoveObject")) return false;
        return !Array.Exists(Boxes, box => box && body == box) && !c.transform.IsChildOf(self);
    }
}
