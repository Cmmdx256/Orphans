using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using Hero = UnityStandardAssets.Characters.FirstPerson.FirstPersonController_Egen;
using U = UnityEngine.Object;
using Spot = System.Numerics.Vector3;

namespace Orphans;

internal sealed partial class House
{
    readonly Grandpa grandpa;
    internal Grandpa Grandpa => grandpa;
}

internal sealed partial class Session
{
    Grandpa soloGrandpa;
    bool soloGrandpaStarted;

    // The game for one player, where there is no room.
    void TickSoloGrandpa(int scene)
    {
        if (scene != 3 || room != null || loading)
        {
            soloGrandpa?.Dispose();
            soloGrandpa = null;
            soloGrandpaStarted = false;
            return;
        }
        if (!Compatibility.Supported || !UI.Grandpa.Value || !GrandpaPack.Present) return;
        if (!soloGrandpaStarted)
        {
            var hero = U.FindObjectsOfType<Hero>(true).FirstOrDefault();
            if (!hero) return;
            soloGrandpaStarted = true;
            soloGrandpa = new Grandpa(hero.transform);
        }
        soloGrandpa?.Tick();
    }
}

internal sealed class Grandpa : IDisposable
{
    internal static readonly uint ActorId = House.Key("orphans:grandpa");
    internal static bool IsMotion(Change change) => change.Op == Op.Actor && change.Id == ActorId;
    internal static uint Id(int day, GrandpaWord word, int number = 0) => (uint)day << 24 | (uint)word << 16 | (uint)(number & 0xffff);
    internal static GrandpaWord Word(uint id) => (GrandpaWord)(id >> 16 & 255);

    // The one in this round, on every computer that shows him.
    internal static Grandpa Current { get; private set; }

    // A player in one of these states is being shown his own end (Views.cs).
    const byte Reacting = 8;
    // Walls, and the planks over the hole in the attic floor.
    const int Walls = 1 | 1 << 17;

    struct Prey
    {
        public bool In, Hidden, Away, Riding, Seen;
        public Vector3 At, From, Speed; // From: where he was when the speed was last measured
        public float Head, SeenAt, Spared, HuntedAt;
    }

    readonly Room room;
    readonly House house;
    readonly NativePlayers players;
    readonly Hero hero;
    readonly playerCaught caught;
    readonly startNewDay days;
    readonly endDay ending;
    readonly grannyRestart restart;
    readonly EnemyAIGranny brain;
    readonly GrandpaLook look;
    readonly int difficulty;
    readonly bool clever;
    readonly System.Random random = new();
    readonly GrandpaMind mind;
    Quarry quarry = new();
    readonly Prey[] preys = new Prey[Frame.MaxPlayers];
    readonly Transform[] points;
    readonly System.Collections.Generic.List<GrannyWits.Nook> nooks;
    readonly bedButton bed1;
    readonly bedButton2 bed2;
    readonly bedButton3 bed3;
    readonly coffinButton coffin;
    readonly coffinButtonBackyard yard;
    readonly WalkWay way;
    IGrandpaBody body;
    NavMeshAgent agent;
    NavMeshPath route;
    GrandpaHand spare;
    // Where he last had his rifle, and whether he still wants to look for it there.
    const int Lost = -2;
    Vector3 lostAt;
    bool lookBack;
    GrandpaMotion sentMotion;
    Vector3 lastAt, bedAt, nookAt, spot, progressAt, head;
    // How high the eyes of whoever that was are above their middle.
    float lastHead = 1.4f;
    GrandpaGoal going = GrandpaGoal.Stay;
    Pose remote;
    int target = -1, point = -1, day;
    uint said;
    float remoteTime, silent, nextSend, nextSense, nextTrap, nextPath, stalled, offMesh, startWait, forcing, endFor;
    bool hasPose, failed, over, started, failedWay, rifleFound, bedNear, unseen, released, held, robbed;
    readonly List<GameObject> laid = new();
    float spin;

    internal Grandpa(Transform player, Room room = null, House house = null, NativePlayers players = null)
    {
        this.room = room;
        this.house = house;
        this.players = players;
        hero = player.GetComponent<Hero>();
        caught = player.GetComponent<playerCaught>();
        difficulty = PlayerPrefs.GetInt("DiffData");
        look = GrandpaPack.Theme;
        clever = room != null ? room.State.CleverGrandpa : UI.CleverGrandpa.Value;
        mind = new GrandpaMind(difficulty, random, clever);
        days = U.FindObjectsOfType<startNewDay>(true).FirstOrDefault();
        ending = U.FindObjectsOfType<endDay>(true).FirstOrDefault();
        restart = U.FindObjectsOfType<grannyRestart>(true).FirstOrDefault();
        brain = U.FindObjectsOfType<EnemyAIGranny>(true).FirstOrDefault();
        day = Day;
        spare = Spare();
        var inventory = U.FindObjectsOfType<InventoryController>(true).FirstOrDefault();
        Rifle = new GrandpaRifle(this, room, house, hero, inventory, brain, look);
        Current = this;
        // Practice has no enemy that walks.
        if (!GrannyRules.Plays(difficulty)) { failed = true; return; }
        GrandpaPack.Prepare(look);
        // The boxes give way on every screen.
        way = new WalkWay(brain ? brain.transform : player);
        if (!Authority) return;
        if (!brain || !restart)
        {
            failed = true;
            Plugin.Output.LogWarning("Grandpa stays away: the house has no Granny or no start places.");
            return;
        }
        points = new[] { brain.nav1, brain.nav2, brain.nav3, brain.nav4, brain.nav5, brain.nav6, brain.nav7, brain.nav8,
            brain.nav9, brain.nav10, brain.nav11, brain.nav12, brain.nav13, brain.nav14, brain.nav15, brain.nav16 };
        nooks = GrannyWits.Nooks(brain, false);
        caughtIn = new int[nooks.Count];
        been = new float[points.Length];
        refused = new float[points.Length];
        Array.Fill(been, -999);
        Array.Fill(refused, -999);
        bed1 = U.FindObjectOfType<bedButton>(true);
        bed2 = U.FindObjectOfType<bedButton2>(true);
        bed3 = U.FindObjectOfType<bedButton3>(true);
        coffin = U.FindObjectOfType<coffinButton>(true);
        yard = U.FindObjectOfType<coffinButtonBackyard>(true);
    }

    internal GrandpaRifle Rifle { get; private set; }
    // Where he stands on this screen, and what he sees with.
    internal Transform Body => body != null && body.Shown ? body.Root : null;
    internal Transform Eye => body != null && body.Shown ? body.Eye : null;
    internal bool Visible => body != null && body.Shown && Motion != GrandpaMotion.Gone;
    internal GrandpaMotion Motion => failed ? GrandpaMotion.Gone :
        Authority ? agent ? cross.Active && mind.Motion is GrandpaMotion.Roam or GrandpaMotion.Chase or GrandpaMotion.Search ? GrandpaMotion.Crawl : mind.Motion : GrandpaMotion.Gone :
        hasPose ? (GrandpaMotion)remote.LightFlags : GrandpaMotion.Gone;
    // The player he is after, or -1. Known on every computer.
    // For how long he has not been after this player.
    internal float SinceHunted(int slot) => failed || !Authority ? float.PositiveInfinity : Time.time - preys[slot].HuntedAt;
    internal int Hunted => failed ? -1 : Authority ? Chased : hasPose ? remote.FlashPower - 1 : -1;
    // Whoever hears the music of the chase. Behind somebody in a crawl space he still hunts them, although his eyes have
    // lost them. On his way to where he saw somebody last he only searches: the music used to play on long after.
    int Chased => !agent || mind.Out ? -1 : trail >= 0 && (cross.Active || mind.Hunting) ? trail :
        mind.Hunting && mind.Goal != GrandpaGoal.LastSeen ? target : -1;
    // Set by the round: he has killed this player.
    internal Action<int> Kills;
    internal void Unseen(bool on)
    {
        unseen = on;
        body?.Unseen(on);
    }

    bool Authority => room == null || room.Host;
    int Day => room?.State.Day ?? (days ? Mathf.Clamp((int)days.daysCounter, 1, 6) : 1);
    Vector3 Feet => agent.transform.position + Vector3.down * agent.baseOffset;
    GrandpaHand Spare() => random.Next(2) == 0 ? GrandpaHand.Bar : GrandpaHand.Empty;
    static Spot Pure(Vector3 v) => new(v.x, v.y, v.z);
    static Vector3 Unity(Spot v) => new(v.X, v.Y, v.Z);
    static float Flat(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;
    static bool Clear(Vector3 a, Vector3 b) => !Physics.Linecast(a, b, Walls, QueryTriggerInteraction.Ignore);

    // The host's own hits and those a guest reported go through here.
    internal void Struck(GrandpaHurt how, int by)
    {
        if (failed || !Authority || !agent) return;
        try
        {
            if (!mind.Struck(Time.time, how)) return;
            if (!mind.Out) return;
            target = -1;
            calm = true;
            gone = GrandpaMind.Absence(difficulty, how);
            if (mind.Motion == GrandpaMotion.Down) Rob();
        }
        catch (Exception e) { Stop(e); }
    }

    // Seconds he is out of the house for, from when it hit him.
    float gone;

    // What he held lies on the floor.
    void Rob()
    {
        if (Rifle.Owner != GrandpaRifle.His) return;
        var t = agent.transform;
        robbed = true;
        lostAt = Feet;
        Rifle.Drop(Feet + Vector3.up * 2.4f + t.forward * .6f + t.right * .5f, t.rotation * Quaternion.Euler(8, 0, 62), t.forward * 1.5f);
    }

    internal void Tick()
    {
        if (failed) return;
        try
        {
            // The day ends: everything starts afresh. Until the picture is black the last one he got still sees him.
            endFor = ending && ending.enDayStart ? endFor + Time.deltaTime : 0;
            bool ends = endFor > 0 && (endFor > 4 || HideGuard.Dark(ending));
            if (day != Day || ends && !over) Reset();
            over = ends;
            float dt = Time.deltaTime;
            if (!(dt > 0)) return;
            Grip(dt);
            Rifle.Tick(dt);
            if (over) return;
            if (body == null) MakeBody();
            if (!Authority)
            {
                if (!hasPose || body == null) return;
                // The host sends all the time he is there. Silence means he is not.
                if ((silent += dt) > 2) { hasPose = false; body.Hide(); return; }
                remoteTime = Mathf.Min(.1f, remoteTime + dt);
                var age = (ushort)Mathf.Min(60000, remote.Prompt + remoteTime * 1000);
                body.Draw(remote with { Prompt = age }, dt, false);
                Tell(remote with { Prompt = age });
                Push(remote);
                Snap(remote);
                return;
            }
            if (room == null && (!hero || hero.menuEnabled)) return;
            if (body == null || !agent && !Arrive(dt)) return;
            Think(dt);
            var pose = Sample();
            body.Draw(pose, dt, true);
            Tell(pose);
            Push(pose);
            var line = mind.TakeLine();
            if (line != GrandpaLine.None)
            {
                body.Say(line);
                room?.Send(new Change(Op.Grandpa, Id(day, GrandpaWord.Say, (int)++said), new Pose(0, 0, 0, 0, (byte)line)));
            }
            nextSend -= dt;
            if (room != null && (nextSend <= 0 || mind.Motion != sentMotion))
            {
                room.Send(new Change(Op.Actor, ActorId, pose));
                sentMotion = mind.Motion;
                nextSend = .08f;
            }
        }
        catch (Exception e) { Stop(e); }
    }

    void MakeBody()
    {
        // Nothing while his files are being read.
        body = GrandpaPack.Present ? GrandpaModel.Make(look, brain) : brain ? new GrandpaDouble(brain) : null;
        if (unseen) body?.Unseen(true);
    }

    void Reset()
    {
        day = Day;
        morning.Night();
        if (agent) lastDay = Feet;
        Leave();
        body?.Dispose();
        body = null;
        hasPose = started = held = robbed = told = enraged = false;
        note?.Hide();
        startWait = remoteTime = nextSend = nextSense = nextTrap = nextPath = 0;
        spare = Spare();
        Rifle.NewDay();
        // Overnight nobody brings it back to him.
        bool his = Rifle.Owner == GrandpaRifle.His;
        lookBack = !his;
        mind.Reset(his ? GrandpaHand.Rifle : spare);
        Array.Clear(preys);
        laid.Clear();
        Forget();
    }

    // Whoever and wherever he had in mind.
    void Forget()
    {
        target = -1;
        quarry = new Quarry();
        lastAt = bedAt = nookAt = head = default;
        going = GrandpaGoal.Stay;
        failedWay = rifleFound = bedNear = false;
        trail = -1;
        left = grab = grabbed = cold = 0;
    }

    readonly Morning morning = new();
    // Where he was when the day ended.
    Vector3? lastDay;

    void Leave()
    {
        if (agent) U.Destroy(agent.gameObject);
        agent = null;
    }

    // ---- Coming into the house ----

    bool StartPlace(out Vector3 at)
    {
        at = default;
        var found = new System.Collections.Generic.List<Spot>();
        foreach (var place in new[] { restart.GrannyStartPos1.transform, restart.GrannyStartPos2.transform,
            restart.GrannyStartPos3.transform, restart.GrannyStartPos4.transform })
            if (NavMesh.SamplePosition(place.position, out var hit, 4, -1)) found.Add(Pure(hit.position));
        var avoid = new System.Collections.Generic.List<Spot>();
        foreach (var p in preys) if (p.In) avoid.Add(Pure(p.At));
        if (!started)
        {
            // The first time of a day he keeps away from where the players wake and from her.
            if (ending) avoid.Add(Pure(ending.PlayerStartPos.transform.position));
            avoid.Add(Pure(brain.transform.position));
            // Nor does he begin where he was last seen: that looked as if the night had passed him by.
            if (lastDay is { } was) avoid.Add(Pure(was));
        }
        int best = started ? GrandpaMind.Farthest(found.ToArray(), avoid.ToArray()) : Morning.Place(found.ToArray(), avoid.ToArray(), random);
        if (best < 0) return false;
        at = Unity(found[best]);
        return true;
    }

    bool Arrive(float dt)
    {
        // Six seconds from when the players can move, on every day.
        if (!morning.Up(hero && hero.isActiveAndEnabled, day, dt)) return false;
        startWait += dt;
        if (startWait < GrandpaMind.Delay) return false;
        Gather(0);
        if (!StartPlace(out var at)) { startWait = GrandpaMind.Delay - 1; return false; }
        var hers = brain.navComponent;
        var root = new GameObject("Orphans Grandpa navigation") { layer = 2 };
        root.transform.SetPositionAndRotation(at, Quaternion.Euler(0, random.Next(360), 0));
        agent = root.AddComponent<NavMeshAgent>();
        agent.agentTypeID = hers.agentTypeID;
        agent.radius = hers.radius;
        agent.height = hers.height;
        agent.baseOffset = hers.baseOffset;
        agent.areaMask = hers.areaMask;
        agent.acceleration = 21;
        agent.angularSpeed = 450;
        agent.stoppingDistance = .4f;
        agent.updateRotation = false;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
        agent.avoidancePriority = 99; // She does not step round him either.
        route ??= new NavMeshPath();
        started = true;
        Forget();
        point = -1;
        stalled = offMesh = forcing = 0;
        progressAt = at;
        return true;
    }

    void Return()
    {
        Gather(0);
        if (!StartPlace(out var at)) return;
        cross.Forget();
        agent.Warp(at);
        spare = Spare();
        robbed = false;
        lookBack = Rifle.Owner != GrandpaRifle.His;
        mind.Returned(spare);
        Forget();
        progressAt = at;
    }

    // ---- What he notices ----

    void Gather(float dt)
    {
        var poses = room?.Snapshot();
        var frame = room?.State;
        float now = Time.time;
        for (int i = 0; i < preys.Length; i++)
        {
            ref var prey = ref preys[i];
            bool was = prey.In;
            prey.In = false;
            if (room != null)
            {
                var p = poses[i];
                if (!frame.Alive(i) || !p.Ready || (p.LightFlags & Reacting) != 0) continue;
                prey.At = new Vector3(p.X, p.Y, p.Z);
                prey.Riding = (frame.Riders & (1 << i)) != 0;
                prey.Hidden = players.Buried(i, p) || prey.Riding;
                prey.Away = p.Away;
                prey.Head = p.HeadHeight / 50f;
            }
            else
            {
                if (i != 0 || !hero || hero.playerCaught || hero.playerEscape || brain.PlayerDead || brain.PlayerEscaped) continue;
                prey.At = hero.transform.position;
                prey.Riding = brain.playerHidingInCar;
                // Beside a wardrobe or a table his eyes decide.
                prey.Hidden = brain.playerInHole || brain.playerHidingUnderBed ||
                    brain.playerHidingInCoffin || brain.playerHidingInCoffinBackyard || brain.playerHidingInCar;
                prey.Away = !hero.gameObject.activeInHierarchy;
                prey.Head = hero.mainCam ? hero.mainCam.transform.position.y - hero.transform.position.y : 1.4f;
            }
            prey.In = now >= prey.Spared;
            // A look between two senses leaves the measured speed alone.
            if (!was) prey.Speed = Vector3.zero;
            else if (dt > 0) prey.Speed = Unity(GrannyRules.Speed(Pure(prey.Speed), Pure(prey.At - prey.From), dt));
            if (!was || dt > 0) prey.From = prey.At;
        }
    }

    void Sense(float dt)
    {
        float now = Time.time;
        Gather(dt);
        var t = agent.transform;
        var feet = Feet;
        var eye = feet + Vector3.up * 4;
        var forward = t.rotation * Quaternion.Euler(0, head.y, 0) * Vector3.forward;
        // On the floor, gone, held or blinded he notices nobody.
        bool senseless = mind.Out || mind.Motion is GrandpaMotion.Hurt or GrandpaMotion.Dazed;
        for (int i = 0; i < preys.Length; i++)
        {
            ref var prey = ref preys[i];
            prey.Seen = false;
            if (!prey.In) continue;
            if (clever && !senseless) Scent(now, i);
            if (prey.Hidden)
            {
                // He saw somebody slip into it.
                if (trail != i && now - prey.SeenAt < 1.2f && !prey.Riding && Flat(feet, prey.At) < 12 && Mathf.Abs(prey.At.y - feet.y) < 4)
                {
                    var nook = Nook(prey.At, false);
                    nookAt = nook != null ? nook.Front : prey.At;
                    mind.SawHide();
                }
                prey.SeenAt = 0;
                continue;
            }
            var centre = prey.At + Vector3.up * .35f;
            var side = Vector3.Cross(Vector3.up, centre - eye).normalized * .5f;
            var top = prey.At + Vector3.up * Mathf.Clamp(prey.Head, .35f, 1.5f);
            // Whoever all but touches him he notices behind his back as well, like Granny.
            bool ahead = GrandpaMind.InSight(Pure(eye), Pure(forward), Pure(centre)) || Flat(feet, prey.At) < 2.4f && Mathf.Abs(prey.At.y - feet.y) < 3;
            prey.Seen = !senseless && ahead && (Clear(eye, centre) || Clear(eye, top) || Clear(eye, centre - side) || Clear(eye, centre + side));
            if (prey.Seen) prey.SeenAt = now;
        }
        Choose(now, feet);
        if (!senseless) { Rage(); Listen(feet); }

        rifleFound = false;
        if (Rifle.Owner == GrandpaRifle.Floor)
        {
            var at = Rifle.Position;
            // He has to see it. Right at his feet he need not even look down, but a drawer hides it from him.
            rifleFound = (Flat(feet, at) < 3 && Mathf.Abs(at.y - feet.y) < 3.5f || GrandpaMind.InSight(Pure(eye), Pure(forward), Pure(at)) &&
                Vector3.Distance(eye, at) < 15) && Rifle.InView(eye);
        }
        var bed = Nook(lastAt, true);
        bedNear = bed != null;
        if (bed != null && mind.Goal != GrandpaGoal.Bed && mind.Motion != GrandpaMotion.Bed) bedAt = bed.Front;
    }

    // The same that drives Granny wild: her teddy bear in somebody's arms, her spider dead. It is over for him once
    // he has been knocked out, until it happens anew.
    bool enraged, calm;
    void Rage()
    {
        // In a room her own flag is down while the thief hides or lies on the floor.
        int whom = room == null ? 0 : house.Holder("TeddyHand");
        bool cause = brain.playerHaveTeddy || room != null && whom >= 0;
        thief = -1;
        if (!cause) calm = false;
        enraged = false;
        if (!cause || calm || mind.Motion is GrandpaMotion.Aim or GrandpaMotion.Fire or GrandpaMotion.Strike) return;
        thief = whom;
        if (whom < 0)
        {
            // It was the spider. Whoever is nearest will do.
            float best = float.PositiveInfinity;
            for (int i = 0; i < preys.Length; i++)
                if (preys[i].In && !preys[i].Hidden && (preys[i].At - Feet).sqrMagnitude is var away && away < best) { best = away; whom = i; }
        }
        if (whom < 0 || !preys[whom].In || preys[whom].Hidden || target >= 0 && target != whom && preys[target].Seen) return;
        enraged = true;
        target = whom;
        lastAt = preys[whom].At;
        lastHead = preys[whom].Head;
        lastWay = preys[whom].Speed;
    }

    // Whatever falls over leaves a mark where it fell, on the host for all players. Granny goes there, and so does he
    // if it was close enough for his old ears.
    int heard;
    Vector3 noiseAt;
    void Listen(Vector3 feet)
    {
        var mark = GameObject.Find("TempNavObjects(Clone)");
        if (!mark) { heard = 0; return; }
        int id = mark.GetInstanceID();
        if (id == heard) return;
        heard = id;
        var at = mark.transform.position;
        // What he knocks over himself is no news to him.
        if (Flat(at, feet) < 3 || Vector3.Distance(at, feet) > GrandpaMind.Hearing(difficulty) || Mathf.Abs(at.y - feet.y) > 5 ||
            !NavMesh.SamplePosition(at, out var hit, 2.4f, agent.areaMask) || !way.Open(feet, hit.position, route)) return;
        noiseAt = hit.position;
        if (mind.Heard()) going = GrandpaGoal.Stay;
    }

    // The clever one: where they ran to, what he has looked at since, where he has found somebody before, and
    // when he was last at each place of his round.
    Vector3 lastWay, hunchAt;
    int hunch = -1;
    readonly HashSet<int> looked = new();
    readonly int[] caughtIn = Array.Empty<int>();
    readonly float[] been = Array.Empty<float>(), refused = Array.Empty<float>();

    int racket;
    float sheSaw;

    // The game's own Granny walks to everything that falls over, whoever did it. What he knocks down, or a player
    // who runs from him, tells her nothing. The clever Granny has the same rule among her own.
    void Hush(float now)
    {
        if (brain.seePlayer || brain.huntPlayer || brain.grannyIsFollow) { sheSaw = now; return; }
        if (!brain.grannyHearObject || Time.frameCount - GrannyWits.Thought < 3) { racket = 0; return; }
        var source = brain.target;
        if (!source || !source.name.StartsWith("TempNav", StringComparison.Ordinal)) return;
        int id = source.GetInstanceID();
        if (id == racket) return;
        racket = id;
        var at = source.position;
        bool his = Vector3.Distance(at, agent.transform.position) < 4.5f;
        for (int i = 0; i < preys.Length; i++)
        {
            if (!preys[i].In) continue;
            float away = Vector3.Distance(at, preys[i].At);
            if (!GrannyRules.HisAffair(now - preys[i].HuntedAt, now - sheSaw)) { if (away < 12) return; }
            else his |= away < 9;
        }
        if (!his) return;
        brain.grannyHearObject = brain.grannyHearPlayer = false;
        var legs = brain.navComponent;
        if (brain.isActiveAndEnabled && legs && legs.isActiveAndEnabled && legs.isOnNavMesh) brain.newNav();
    }

    void Choose(float now, Vector3 feet)
    {
        // Granny's prey is left to her when somebody else is as good.
        int hers = players != null ? CoopState.Hunted(players.Hunts, false) : -1;
        int other = -1;
        float best = float.PositiveInfinity, away = float.PositiveInfinity;
        for (int i = 0; i < preys.Length; i++)
        {
            if (i == target || !preys[i].In || !preys[i].Seen) continue;
            float appeal = GrandpaMind.Appeal((preys[i].At - feet).sqrMagnitude, i == hers);
            if (appeal >= best) continue;
            best = appeal;
            other = i;
            away = Vector3.Distance(preys[i].At, feet);
        }
        bool eligible = target >= 0 && preys[target].In && !preys[target].Hidden;
        float mine = eligible ? Vector3.Distance(preys[target].At, feet) : float.PositiveInfinity;
        int next = quarry.Next(now, target, eligible, mind.Hunting,
            mind.Motion is GrandpaMotion.Aim or GrandpaMotion.Fire or GrandpaMotion.Strike,
            eligible && preys[target].Seen, mine, other, other >= 0, away);
        // Once he has given up on somebody he has nobody in mind.
        if (next >= 0 && !preys[next].Seen && !mind.Hunting) next = -1;
        if (next >= 0 && next != target) mind.Changed();
        target = next;
        if (target < 0 || !preys[target].Seen && !mind.Knows) return;
        lastAt = preys[target].At;
        lastHead = preys[target].Head;
        lastWay = preys[target].Speed;
        looked.Clear();
    }

    // The bed or coffin nearest to a spot, if one is close.
    GrannyWits.Nook Nook(Vector3 at, bool bedsOnly)
    {
        GrannyWits.Nook best = null;
        float nearest = 6;
        foreach (var nook in nooks)
        {
            if (bedsOnly && !nook.Bed || Mathf.Abs(nook.Front.y - at.y) > 3) continue;
            float away = Flat(nook.Front, at);
            if (away >= nearest) continue;
            nearest = away;
            best = nook;
        }
        return best;
    }

    // He knows where his own traps are. Any other on the floor does not ask whose foot it is.
    void Traps()
    {
        laid.RemoveAll(t => !t || !t.CompareTag("beartrap"));
        var trap = Armed(Feet, 1.1f, laid);
        if (!trap || !mind.Trap()) return;
        target = -1;
        trap.beartrapDestroyed();
    }

    // Level floor in front of him, and no other trap close by.
    bool TrapSpot(out Vector3 at)
    {
        var feet = Feet;
        at = feet + agent.transform.forward * .9f;
        if (laid.Count >= GrandpaMind.MostTraps(difficulty) + (clever ? GrandpaWits.MoreTraps(difficulty) : 0) || !brain.bearTrap || !Clear(feet + Vector3.up, at + Vector3.up) ||
            !Physics.Raycast(at + Vector3.up, Vector3.down, out var floor, 2, 1, QueryTriggerInteraction.Ignore) ||
            Mathf.Abs(floor.point.y - feet.y) > .35f) return false;
        at = floor.point;
        foreach (var thing in GameObject.FindGameObjectsWithTag("beartrap"))
            if (thing && Vector3.Distance(thing.transform.position, at) < 4) return false;
        return true;
    }

    // The game's own trap, like the ones she lays. In a room the host's list of traps hands it to everybody.
    void Lay()
    {
        mind.Laid();
        if (!TrapSpot(out var at)) return;
        var kind = PlayerPrefs.GetInt("NightMareOnOff", 0) == 1 && brain.bearTrapOrganic ? brain.bearTrapOrganic : brain.bearTrap;
        laid.Add(U.Instantiate(kind, at + Vector3.up * .15f, Quaternion.Euler(0, agent.transform.eulerAngles.y, 0)));
    }

    static BearTrap Armed(Vector3 feet, float reach, List<GameObject> but = null)
    {
        foreach (var thing in GameObject.FindGameObjectsWithTag("beartrap"))
        {
            if (!thing || but != null && but.Contains(thing)) continue;
            var at = thing.transform.position;
            if (Mathf.Abs(at.y - feet.y) > 1.2f || Flat(at, feet) > reach) continue;
            var trap = thing.GetComponent<BearTrap>();
            if (trap && !trap.beartrapOn) return trap;
        }
        return null;
    }

    // On a guest's screen the trap under his foot shuts as well.
    void Snap(Pose p)
    {
        bool caughtNow = (GrandpaMotion)p.LightFlags == GrandpaMotion.Hurt;
        if (caughtNow && !held)
        {
            var trap = Armed(new Vector3(p.X, p.Y, p.Z), 1.6f);
            if (trap) trap.beartrapDestroyed();
        }
        held = caughtNow;
    }

    // ---- What he does about it ----

    void Think(float dt)
    {
        float now = Time.time;
        if (!agent.isOnNavMesh)
        {
            if ((offMesh += dt) >= 3 && NavMesh.SamplePosition(agent.transform.position, out var back, 20, agent.areaMask))
                agent.Warp(back.position);
        }
        else offMesh = 0;

        if ((nextSense -= dt) <= 0)
        {
            float passed = .1f - nextSense;
            nextSense = .1f;
            Sense(passed);
        }
        if (mind.Hunting && target >= 0) preys[target].HuntedAt = now;
        Hush(now);
        if ((nextTrap -= dt) <= 0)
        {
            nextTrap = .25f;
            Traps();
        }

        if (clever) Passages.Known(brain);
        if (cross.Active && mind.Motion is GrandpaMotion.Roam or GrandpaMotion.Chase or GrandpaMotion.Search) { Cross(now, dt); return; }

        mind.Hand = Rifle.Owner == GrandpaRifle.His ? GrandpaHand.Rifle : robbed ? GrandpaHand.Empty : spare;
        var feet = Feet;
        var prey = target >= 0 ? preys[target] : default;
        bool valid = target >= 0 && prey.In && !prey.Hidden;
        bool down = Rifle.Owner == GrandpaRifle.Floor;
        var rifle = down ? Rifle.Position : default;
        bool clear = valid && Clear(feet + Vector3.up * 3.3f, prey.At + Vector3.up * .35f);
        // Up or down the stairs counts as far, unless he has a shot from where he is.
        bool apart = valid && Mathf.Abs(prey.At.y - feet.y) > 3.5f && !(mind.Hand == GrandpaHand.Rifle && clear);
        var sense = new GrandpaSense
        {
            Target = valid,
            Seen = valid && prey.Seen,
            Distance = valid ? Flat(feet, prey.At) + (apart ? 100 : 0) : float.PositiveInfinity,
            Clear = clear,
            Off = valid ? GrandpaMind.Angle(Pure(agent.transform.forward), Pure(prey.At - agent.transform.position)) : 0,
            RifleDown = down,
            RifleFound = down && rifleFound,
            // Over the floor, so that one lying on a table is within reach as well.
            RifleDistance = down ? Flat(feet, rifle) + (Mathf.Abs(rifle.y - feet.y) > 3.5f ? 100 : 0) : float.PositiveInfinity,
            Arrived = Arrived(),
            Failed = failedWay,
            // Asked only where he stands and could set one.
            TrapFree = mind.Motion == GrandpaMotion.Roam && mind.Goal == GrandpaGoal.Stay && mind.WantsTrap && TrapSpot(out _),
            BedNear = bedNear,
            Enraged = enraged
        };
        failedWay = false;
        bool iced = mind.Motion == GrandpaMotion.Frozen;
        var act = mind.Think(now, dt, sense);
        // The ice breaks, and the rifle falls out of it.
        if (iced && mind.Motion == GrandpaMotion.Gone) Rob();

        if ((act & GrandpaAct.NewPoint) != 0) NewPoint(feet);
        if ((act & GrandpaAct.Shoot) != 0) Shoot(feet);
        if ((act & GrandpaAct.Grasp) != 0) Grasp(feet);
        if ((act & GrandpaAct.Blow) != 0) Blow();
        if ((act & GrandpaAct.Trap) != 0) Lay();
        // It may have been kicked away while he bent down.
        if ((act & GrandpaAct.Take) != 0) mind.Took(down && Flat(feet, rifle) < GrandpaMind.TakeReach + .6f && Mathf.Abs(rifle.y - feet.y) < 3.5f && Rifle.PickUp());
        if ((act & GrandpaAct.Hunch) != 0) NextHunch();
        if ((act & GrandpaAct.Look) != 0) LookInto();
        if ((act & GrandpaAct.Peek) != 0) Drag(bedAt);
        if ((act & GrandpaAct.Drag) != 0 && !CrawlIn()) Drag(nookAt);
        if ((act & GrandpaAct.Return) != 0) Return();
        Walk(dt);
    }

    // The spot of what he is heading for.
    bool TrySpot(out Vector3 at)
    {
        at = default;
        switch (mind.Goal)
        {
            case GrandpaGoal.Wander:
                if (point == Lost) { at = lostAt; return true; }
                if (point < 0) return false;
                at = points[point].position;
                return true;
            case GrandpaGoal.Chase:
                if (target < 0) return false;
                at = preys[target].At;
                // The clever one cuts them off, as long as he sees them run.
                if (clever && preys[target].Seen)
                {
                    var ahead = Unity(GrandpaWits.Ahead(Pure(at), Pure(preys[target].Speed), Flat(at, Feet), mind.Speed, difficulty));
                    if (Clear(at + Vector3.up * .5f, ahead + Vector3.up * .5f)) at = ahead;
                }
                return true;
            case GrandpaGoal.Hunch:
                if (hunch < 0) return false;
                at = hunchAt;
                return true;
            case GrandpaGoal.LastSeen: at = lastAt; return true;
            case GrandpaGoal.Noise: at = noiseAt; return true;
            case GrandpaGoal.Rifle: at = Rifle.Position; return true;
            case GrandpaGoal.Bed: at = bedAt; return true;
            case GrandpaGoal.Nook: at = nookAt; return true;
            default: return false;
        }
    }

    bool Arrived()
    {
        if (going != mind.Goal || going == GrandpaGoal.Stay || !agent.isOnNavMesh || agent.pathPending || !agent.hasPath && agent.velocity.sqrMagnitude > .01f) return false;
        var feet = Feet;
        // A round of the house needs no exact spot, only the walk to it.
        float near = going == GrandpaGoal.Wander ? 5 : 1.5f;
        return Mathf.Abs(spot.y - feet.y) < 2.5f && (Flat(spot, feet) < 1.2f || agent.hasPath && agent.remainingDistance <= near);
    }

    void NewPoint(Vector3 feet)
    {
        // Any of her places, never the one he has just been to.
        int from = random.Next(points.Length);
        int last = point;
        point = -1;
        if (last >= 0) been[last] = Time.time;
        // The first way of all leads him to where he lost his rifle. If it has been moved he can only come upon it.
        if (lookBack)
        {
            lookBack = false;
            if (Rifle.Owner != GrandpaRifle.His && NavMesh.SamplePosition(lostAt, out var there, 2.4f, agent.areaMask) && way.Open(feet, there.position, route))
            {
                point = Lost;
                going = GrandpaGoal.Stay;
                return;
            }
        }
        if (clever && Round(last, feet)) { going = GrandpaGoal.Stay; return; }
        for (int n = 0; n < points.Length && point < 0; n++)
        {
            int i = (from + n) % points.Length;
            if (i == last || !points[i] || Flat(points[i].position, feet) < 5 ||
                !NavMesh.SamplePosition(points[i].position, out var hit, 2.4f, agent.areaMask) || !way.Open(feet, hit.position, route)) continue;
            point = i;
        }
        going = GrandpaGoal.Stay;
    }

    // The clever one keeps to places he has not been to for long, and leaves Granny's end of the house to her.
    bool Round(int last, Vector3 feet)
    {
        var her = brain && brain.isActiveAndEnabled ? brain.transform.position : feet;
        for (int tries = 0; tries < 3; tries++)
        {
            float best = float.NegativeInfinity;
            int pick = -1;
            for (int i = 0; i < points.Length; i++)
            {
                if (i == last || !points[i] || Flat(points[i].position, feet) < 5 || Time.time - refused[i] < 20) continue;
                float score = GrandpaWits.Round(Time.time - been[i], Vector3.Distance(points[i].position, her), (float)random.NextDouble());
                if (score > best) { best = score; pick = i; }
            }
            if (pick < 0) return false;
            if (NavMesh.SamplePosition(points[pick].position, out var hit, 2.4f, agent.areaMask) && way.Open(feet, hit.position, route)) { point = pick; return true; }
            refused[pick] = Time.time;
        }
        return false;
    }

    // Where the one he lost may have gone: a hiding place or a room, the likeliest first. He guesses, he does not know.
    void NextHunch()
    {
        hunch = -1;
        going = GrandpaGoal.Stay;
        var feet = Feet;
        for (int tries = 0; tries < 4; tries++)
        {
            float best = 0;
            int pick = -1;
            int rooms = nooks.Count + points.Length;
            for (int i = 0; i < rooms + 2 * Passages.All.Count; i++)
            {
                bool nook = i < nooks.Count, mouth = i >= rooms;
                if (looked.Contains(i) || !nook && !mouth && !points[i - nooks.Count] || mouth && !Passages.Open(Passages.All[(i - rooms) / 2], (i - rooms) % 2)) continue;
                var place = Hunch(i);
                float likely = GrandpaWits.Hunch(Pure(lastAt), Pure(lastWay), Pure(place), nook || mouth, nook ? caughtIn[i] : 0) * (.6f + .8f * (float)random.NextDouble());
                // He saw him go in there.
                if (mouth && Passages.All[(i - rooms) / 2].Off(lastAt) < 2.4f) likely = (likely + 1) * 8 / (1 + Flat(place, lastAt));
                if (likely > best) { best = likely; pick = i; }
            }
            if (pick < 0) return;
            looked.Add(pick);
            var at = Hunch(pick);
            if (!NavMesh.SamplePosition(at, out var hit, 2.4f, agent.areaMask) || !way.Open(feet, hit.position, route)) continue;
            hunch = pick;
            hunchAt = at;
            return;
        }
    }

    // The hiding places, then the rooms, then both mouths of every way players crawl along.
    Vector3 Hunch(int i)
    {
        if (i < nooks.Count) return nooks[i].Front;
        i -= nooks.Count;
        if (i < points.Length) return points[i].position;
        i -= points.Length;
        return Passages.All[i / 2].Mouth(i % 2);
    }

    readonly Crossing cross = new();
    // Since when he has somebody down there, and until when. One blow is for one of them: the others used to fall
    // together with the first.
    const float BetweenGrabs = 2.6f;
    float grab, grabbed;
    Vector3 grabAt;

    // Whom he crawls after, where to, and since when that one is out of there again.
    Burrow den;
    int trail = -1, mouth, thief = -1;
    float left, cold, vain = -99;
    Vector3 fled, fledWay;

    // Somebody he runs after, or whom he saw a moment ago, has crawled where he cannot walk. He goes in behind him.
    void Scent(float now, int i)
    {
        ref var prey = ref preys[i];
        if (trail == i)
        {
            // On his way there he takes him for one who hides. Before he is in, the other may be out again.
            if (cross.Active || den.Inside(prey.At)) prey.Hidden = true;
            else { trail = -1; if (mind.Goal == GrandpaGoal.Nook) mind.Resume(); }
            return;
        }
        if (trail >= 0 || cross.Active || prey.Riding || now < cold ||
            !(now - prey.SeenAt < 2.5f || i == target && mind.Knows || i == thief)) return;
        var hole = Passages.Holding(prey.At);
        if (hole == null) return;
        int end = Passages.Nearest(hole, prey.At, Feet, way, route, GrandpaMind.ChaseSpeed(difficulty), GrandpaWits.Crawl(difficulty), out _);
        if (end < 0) { cold = now + .7f; return; }
        trail = i;
        den = hole;
        mouth = end;
        nookAt = hole.Ends[end].Spot;
        prey.Hidden = true;
        mind.SawHide();
        if (mind.Goal != GrandpaGoal.Nook) trail = -1;
    }

    // He stands before it.
    bool CrawlIn()
    {
        if (trail < 0 || !preys[trail].In || Flat(den.Ends[mouth].Spot, Feet) > 4) { trail = -1; return false; }
        cross.Hunt(agent, den, mouth, preys[trail].At);
        left = 0;
        return true;
    }

    // Along such a way he takes whoever is before him.
    void Cross(float now, float dt)
    {
        var feet = Feet;
        if (now < grab)
        {
            var way = grabAt - feet;
            way.y = 0;
            var body = agent.transform;
            if (way.sqrMagnitude > .01f) body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(way), 260 * dt);
            return;
        }
        grab = grabbed = 0;
        int near = -1;
        for (int i = 0; i < preys.Length; i++)
        {
            if (!preys[i].In || preys[i].Riding || now < preys[i].Spared || Flat(preys[i].At, feet) > 2.5f || !cross.Holds(preys[i].At) ||
                near >= 0 && Flat(preys[i].At, feet) > Flat(preys[near].At, feet) ||
                !Clear(feet + Vector3.up * .9f, preys[i].At + Vector3.up * .3f)) continue;
            near = i;
        }
        if (near >= 0)
        {
            // There is no getting away from under his hands either.
            grabbed = now;
            grab = now + BetweenGrabs;
            grabAt = preys[near].At;
            Kill(near, true);
            return;
        }
        Another(now, feet);
        bool after = trail >= 0 && preys[trail].In;
        if (after && cross.Holds(preys[trail].At)) left = 0;
        else if (left == 0) left = now;
        // Which way they run out there he still notices.
        if (after && (left == 0 || now - left < 2.5f)) { fled = preys[trail].At; fledWay = preys[trail].Speed; }
        if (!cross.Step(trail >= 0 ? GrandpaWits.Crawl(difficulty) : 2.1f, dt, after && left == 0 ? preys[trail].At : null)) return;
        going = GrandpaGoal.Stay;
        hunch = -1;
        progressAt = Feet;
        stalled = 0;
        // Out behind him: he is not lost yet. He used to turn round at the end of the tunnel and to go home.
        if (after && left > 0)
        {
            bool fresh = now - left < GrandpaWits.Trail(difficulty) && !preys[trail].Away && Passages.Holding(preys[trail].At) == null;
            looked.Clear();
            lastAt = fled;
            lastWay = fledWay;
            if (fresh)
            {
                preys[trail].Hidden = false;
                target = trail;
                lastAt = preys[trail].At;
            }
            mind.Resume(!fresh);
        }
        else failedWay = true;
        if (trail >= 0 && left == 0)
        {
            // Still in there, behind something that shuts this side: the other mouth is next.
            bool again = now - vain < 30;
            vain = now;
            cold = now + (again ? 12 : .5f);
            if (!again) preys[trail].SeenAt = now;
        }
        trail = -1;
    }

    // The one he came for lies there. Whoever else is down here with him has seen it, and he has seen them.
    void Another(float now, Vector3 feet)
    {
        if (!cross.Hunting || trail >= 0 && preys[trail].In) return;
        float nearest = 144;
        int next = -1;
        for (int i = 0; i < preys.Length; i++)
        {
            float away = (preys[i].At - feet).sqrMagnitude;
            if (!preys[i].In || preys[i].Riding || now < preys[i].Spared || away >= nearest || !cross.Holds(preys[i].At)) continue;
            nearest = away;
            next = i;
        }
        if (next < 0) return;
        trail = next;
        left = 0;
    }

    // He stands before it. Into a hiding place he looks, a room he only looks round.
    void LookInto()
    {
        int mouth = hunch - nooks.Count - points.Length;
        if (mouth >= 0 && mouth / 2 < Passages.All.Count && Passages.Open(Passages.All[mouth / 2], mouth % 2) && Flat(Passages.All[mouth / 2].Mouth(mouth % 2), Feet) < 4)
        {
            cross.Begin(agent, Passages.All[mouth / 2], mouth % 2);
            return;
        }
        if (hunch >= 0 && hunch < nooks.Count && Drag(nooks[hunch].Front)) caughtIn[hunch]++;
    }

    void Walk(float dt)
    {
        if (!agent.isOnNavMesh) return;
        var feet = Feet;
        var goal = mind.Goal;
        if (goal == GrandpaGoal.Stay)
        {
            if (going != goal) agent.ResetPath();
            going = goal;
            stalled = forcing = 0;
            agent.isStopped = true;
            // He comes to a halt over his last step, unless he has to be exactly here.
            if (mind.Motion == GrandpaMotion.Strike) StepIn(feet);
            else agent.velocity = mind.Motion is GrandpaMotion.Aim or GrandpaMotion.Roam or GrandpaMotion.Search
                ? Vector3.MoveTowards(agent.velocity, Vector3.zero, 20 * dt) : Vector3.zero;
            Face(dt);
            return;
        }
        bool fresh = going != goal;
        going = goal;
        nextPath -= dt;
        if (fresh) { stalled = 0; progressAt = feet; }
        if (!TrySpot(out var at))
        {
            // No open way anywhere for the moment: he looks again in a second.
            if (fresh) nextPath = 1;
            else if (nextPath <= 0) failedWay = true;
            agent.isStopped = true;
            return;
        }
        if ((fresh || nextPath <= 0 && ((at - spot).sqrMagnitude > .64f || !agent.hasPath && !agent.pathPending)) && !Head(at))
        {
            failedWay = true;
            agent.isStopped = true;
            return;
        }
        agent.speed = mind.Speed;
        agent.acceleration = 3 + 3.2f * mind.Speed;
        var direction = agent.steeringTarget - agent.transform.position;
        bool door = WaitForDoor(feet, direction, dt);
        agent.isStopped = door;
        Face(dt);
        if (forcing is > 0 and < 7) return;
        if ((feet - progressAt).sqrMagnitude > .09f) { progressAt = feet; stalled = 0; }
        else if ((stalled += dt) >= 2.5f)
        {
            stalled = 0;
            failedWay = true;
        }
    }

    bool Head(Vector3 at)
    {
        nextPath = .25f;
        spot = at;
        return NavMesh.SamplePosition(at, out var hit, 4, agent.areaMask) && agent.SetDestination(hit.position);
    }

    void Face(float dt)
    {
        var t = agent.transform;
        var motion = mind.Motion;
        Vector3 to = default;
        float rate = mind.Hunting ? 540 : 300;
        bool after = target >= 0 && mind.Hunting;
        // With the rifle up he follows them slowly, and goes on while he loads it again. He used to stand
        // still then and to spring round afterwards.
        if (motion is GrandpaMotion.Aim or GrandpaMotion.Fire)
        {
            to = lastAt - t.position;
            rate = GrandpaMind.AimTurn(difficulty);
        }
        else if (motion == GrandpaMotion.Strike) { to = lastAt - t.position; rate = 240; }
        else if (motion == GrandpaMotion.Bed)
        {
            var nook = Nook(bedAt, true);
            if (nook != null) to = nook.Inside - t.position;
        }
        else if (motion is GrandpaMotion.Roam or GrandpaMotion.Chase or GrandpaMotion.Search)
        {
            if (mind.Goal != GrandpaGoal.Stay) to = agent.steeringTarget - t.position;
            else if (after) { to = lastAt - t.position; rate = 340; }
        }
        to.y = 0;
        // A turn begins and ends softly.
        float off = to.sqrMagnitude > .001f ? Mathf.DeltaAngle(t.eulerAngles.y, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg) : 0;
        spin = Mathf.MoveTowards(spin, Mathf.Clamp(off * 9, -rate, rate), rate * 7 * dt);
        float by = Mathf.Abs(spin * dt) > Mathf.Abs(off) ? off : spin * dt;
        t.rotation = Quaternion.Euler(0, t.eulerAngles.y + by, 0);

        // His head stays on whoever he is after: on the eyes when he comes for them, on the chest over the rifle.
        float yaw = 0, pitch = 0;
        if (after && motion == GrandpaMotion.Chase || motion is GrandpaMotion.Strike or GrandpaMotion.Aim or GrandpaMotion.Fire)
        {
            bool over = motion is GrandpaMotion.Aim or GrandpaMotion.Fire;
            var gap = lastAt + Vector3.up * (over ? lastHead * .65f : lastHead) - (Feet + Vector3.up * (over ? 3.3f : 4));
            float flat = new Vector2(gap.x, gap.z).magnitude;
            if (flat > .1f)
            {
                yaw = Mathf.Clamp(Mathf.DeltaAngle(t.eulerAngles.y, Mathf.Atan2(gap.x, gap.z) * Mathf.Rad2Deg), -70, 70);
                pitch = Mathf.Clamp(-Mathf.Atan2(gap.y, flat) * Mathf.Rad2Deg, -35, 35);
            }
        }
        head = new Vector3(pitch, yaw, 0);
    }

    // Plays the clips Granny plays. The door reacts to them with its own sound, lock and
    // tag, and the clip reaches the other computers like every other door movement.
    bool WaitForDoor(Vector3 feet, Vector3 direction, float dt)
    {
        var work = DoorWork.None;
        direction.y = 0;
        if (direction.sqrMagnitude >= .001f && Physics.Raycast(feet + Vector3.up * 1.12f, direction.normalized,
                out var hit, 1.18f + Mathf.Max(0, agent.radius - .3f), Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) &&
            hit.collider.gameObject.layer != hero.gameObject.layer)
        {
            work = CoopState.AtDoor(hit.collider.tag, forcing);
            var hinge = hit.collider.GetComponent<Animation>();
            if (hinge && work is (DoorWork.Rattle or DoorWork.Open))
                hinge.Play(work == DoorWork.Rattle ? "InnerdoorLocked" :
                    hit.collider.tag == "smalldoorClosed" ? "SmallDoorOpen" : "InnerdoorOpen");
        }
        forcing = work > DoorWork.Shut ? forcing + dt : 0;
        if (work is DoorWork.Rattle or DoorWork.Wait) stalled = 0;
        return work != DoorWork.None;
    }

    void Shoot(Vector3 feet)
    {
        Gather(0);
        if (target < 0) return;
        var prey = preys[target];
        if (!prey.In || prey.Hidden) return;
        var at = prey.At + Vector3.up * .35f;
        var gap = at - (feet + Vector3.up * 3.3f);
        var line = new Vector3(gap.x, 0, gap.z).normalized;
        var run = new Vector3(prey.Speed.x, 0, prey.Speed.z);
        float sideways = (run - line * Vector3.Dot(run, line)).magnitude;
        if (clever) sideways = GrandpaWits.Across(sideways, difficulty);
        if (GrandpaMind.ShotHits((float)random.NextDouble(), GrandpaMind.Angle(Pure(agent.transform.forward), Pure(line)),
                Clear(feet + Vector3.up * 3.3f, at), gap.magnitude, sideways, GrandpaMind.Accuracy(difficulty))) Kill(target, false);
    }

    // With the first moment of the swing it is decided whom it will meet. From here on that one stands still and
    // sees it coming, as with Granny.
    void Grasp(Vector3 feet)
    {
        Gather(0);
        int victim = -1;
        float nearest = float.PositiveInfinity;
        for (int i = 0; i < preys.Length; i++)
        {
            if (!preys[i].In || preys[i].Hidden) continue;
            var gap = preys[i].At - feet;
            if (gap.sqrMagnitude >= nearest || !GrandpaMind.Reaches(mind.Hand, Pure(agent.transform.forward), Pure(gap)) ||
                !Clear(feet + Vector3.up * 2.5f, preys[i].At + Vector3.up * .35f)) continue;
            nearest = gap.sqrMagnitude;
            victim = i;
        }
        if (victim < 0) return;
        mind.Hold();
        victimAt = victim;
        lastAt = preys[victim].At;
        lastHead = preys[victim].Head;
        Kill(victim, true);
    }

    // Whom he has, until the blow lands.
    int victimAt = -1;

    // The last step towards them. On the host a guest's place is a moment old, so it goes on being looked at.
    void StepIn(Vector3 feet)
    {
        if (!mind.Holding || victimAt < 0 || mind.Age >= GrandpaPose.Blow) { agent.velocity = Vector3.zero; return; }
        Vector3 at = lastAt;
        if (room == null) at = hero.transform.position;
        else { var p = room.Snapshot()[victimAt]; if (p.Ready) at = new Vector3(p.X, p.Y, p.Z); }
        if ((at - lastAt).sqrMagnitude < 9) lastAt = at;
        var way = lastAt - feet;
        way.y = 0;
        agent.velocity = way.normalized * GrandpaMind.StepIn(mind.Hand, way.magnitude, mind.Age);
    }

    void Blow()
    {
        bool hit = mind.Holding;
        mind.Blew(hit);
        if (hit) mind.Killed(Time.time);
    }

    // near: he has them right before him. Then their view is drawn to him until he strikes.
    void Kill(int slot, bool near)
    {
        if (!mind.Holding) mind.Killed(Time.time);
        preys[slot].Spared = Time.time + 8;
        preys[slot].In = false;
        target = -1;
        if (room != null) { Kills?.Invoke(slot); return; }
        hero.playerCaught = true;
        if (near) { grip = new CaughtLook(caught); gripFor = 0; }
        // The game's own death by a fall. The bullet is heard as it meets him.
        else { caught.playerFallDead = true; Impact.Own(); }
    }

    CaughtLook grip;
    float gripFor;

    // Alone. In a room every computer shows its own player's end (Spectator.cs).
    void Grip(float dt)
    {
        if (grip == null) return;
        grip.Step(Eyes, dt);
        bool met = gripFor >= GrandpaPose.Meets;
        gripFor += dt;
        if (!met && gripFor >= GrandpaPose.Meets) Impact.Own();
        if (gripFor < CaughtLook.Time) return;
        grip.End();
        grip = null;
        caught.playerFallDead = true;
    }

    // Where somebody he holds has to look.
    internal Vector3 Eyes => Body ? body.Eye.position : hero.transform.position + hero.transform.forward;
    // Whether whoever he gets at this moment stands right before him.
    internal bool AtHand => Motion is GrandpaMotion.Strike or GrandpaMotion.Crawl;

    // Whoever hides in the bed or coffin he looks into comes out, the way Granny fetches them.
    bool Drag(Vector3 at)
    {
        bool any = false;
        Gather(0);
        for (int i = 0; i < preys.Length; i++)
        {
            var prey = preys[i];
            if (!prey.In || !prey.Hidden || !prey.Away || prey.Riding || Flat(prey.At, at) > 6 || Mathf.Abs(prey.At.y - at.y) > 4) continue;
            if (room == null || i == room.Slot) LeaveHide();
            else room.Send(new Change(Op.Rout, (uint)day, new Pose(prey.At.x, prey.At.y, prey.At.z, 0, 0)), i);
            any = true;
        }
        return any;
    }

    // The game's own way out of a bed or coffin, for the player of this computer.
    void LeaveHide()
    {
        if (bed1 && bed1.PlayerHiding)
        {
            bed1.PlayerHiding = brain.playerHidingUnderBed = brain.hidingUnderBed1 = false;
            Out(bed1.underBed, bed1.playerPosition, bed1.playerCam, bed1.crouchButton, bed1.dropButtonHolder, bed1.shootGunButtonHolder, bed1.soundHolder, true);
        }
        if (bed2 && bed2.PlayerHiding)
        {
            bed2.PlayerHiding = brain.playerHidingUnderBed = brain.hidingUnderBed2 = false;
            Out(bed2.underBed, bed2.playerPosition, bed2.playerCam, bed2.crouchButton, bed2.dropButtonHolder, bed2.shootGunButtonHolder, bed2.soundHolder, true);
        }
        if (bed3 && bed3.PlayerHiding)
        {
            bed3.PlayerHiding = brain.playerHidingUnderBed = brain.hidingUnderBed3 = false;
            Out(bed3.underBed, bed3.playerPosition, bed3.playerCam, bed3.crouchButton, bed3.dropButtonHolder, bed3.shootGunButtonHolder, bed3.soundHolder, true);
        }
        if (coffin && coffin.PlayerHiding)
        {
            coffin.PlayerHiding = brain.playerHidingInCoffin = brain.hidingInCoffin4 = false;
            if (coffin.coffinLock) coffin.coffinLock.transform.localEulerAngles = new Vector3(coffin.lockRotXUpp, 0, 0);
            Out(coffin.inCoffin, coffin.playerPosition, coffin.playerCam, coffin.crouchButton, coffin.dropButtonHolder, coffin.shootGunButtonHolder, coffin.soundHolder, false);
        }
        if (yard && yard.PlayerHiding)
        {
            yard.PlayerHiding = brain.playerHidingInCoffinBackyard = brain.hidingInCoffinBY = false;
            if (yard.coffinLock) yard.coffinLock.transform.localEulerAngles = new Vector3(yard.lockRotXUpp, 0, 0);
            Out(yard.inCoffin, yard.playerPosition, yard.playerCam, yard.crouchButton, yard.dropButtonHolder, yard.shootGunButtonHolder, yard.soundHolder, false);
        }
    }

    void Out(GameObject cover, GameObject outside, GameObject view, GameObject crouch, GameObject drop, GameObject shoot, GameObject sounds, bool bed)
    {
        if (cover) cover.SetActive(false);
        hero.transform.position = outside.transform.position;
        hero.gameObject.SetActive(true);
        var turn = agent.transform.position - hero.transform.position;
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
        if (bed) noise.fromBed(); else noise.CoffinUt();
    }

    // ---- The others ----

    GoneNote note;
    bool told;
    // As when Granny is hit: how long he will be gone for.
    void Tell(Pose p)
    {
        bool outNow = (GrandpaMotion)p.LightFlags is GrandpaMotion.Down or GrandpaMotion.Frozen;
        if (outNow && !told && p.Prompt < 5000 && p.LampPower > 0) (note ??= new GoneNote()).Show(p.LampPower);
        told = outNow;
        note?.Tick();
    }

    // He shoves the cardboard boxes away and pushes a player who stands in him to the side.
    void Push(Pose p)
    {
        if ((GrandpaMotion)p.LightFlags is GrandpaMotion.Down or GrandpaMotion.Gone) return;
        var at = new Vector3(p.X, p.Y, p.Z);
        if (way != null)
            foreach (var box in way.Boxes)
            {
                if (!box) continue;
                var off = box.worldCenterOfMass - at;
                float rise = off.y;
                off.y = 0;
                if (rise is < -.5f or > 4 || off.sqrMagnitude > 1.7f) continue;
                if (off.sqrMagnitude < .01f) off = Vector3.right;
                box.linearVelocity = off.normalized * 2.2f + Vector3.up * box.linearVelocity.y;
            }
        if (!hero || !hero.isActiveAndEnabled || hero.menuEnabled || hero.playerCaught || hero.playerEscape ||
            !hero.character || !hero.character.enabled) return;
        if (room != null)
        {
            var f = room.State;
            if (!f.Alive(room.Slot) || f.Players[room.Slot].Hidden || (f.Riders & (1 << room.Slot)) != 0) return;
        }
        var delta = hero.transform.position - at;
        float gap = delta.x * delta.x + delta.z * delta.z;
        if (!(delta.y >= -.5f && delta.y <= 2.5f && gap < .81f)) return;
        // Step sideways even on a head-on collision, without normalizing a zero offset.
        var side = Quaternion.Euler(0, p.Yaw, 0) * Vector3.right;
        if (Vector3.Dot(delta, side) < 0) side = -side;
        HideGuard.Nudge(hero, side * Mathf.Min(.9f - Mathf.Sqrt(gap), 2.8f * Time.deltaTime));
    }

    // ---- The wire ----

    Pose Sample()
    {
        var p = Feet;
        bool hunts = mind.Hunting && target >= 0;
        return new Pose(CoopState.Within(p.x, 160), CoopState.Within(p.y, 120), CoopState.Within(p.z, 160), agent.transform.eulerAngles.y,
            (byte)((int)mind.Hand | (hunts ? GrandpaModel.Hunting : 0)))
        {
            LightFlags = (byte)Motion,
            Prompt = (ushort)Mathf.Min((Motion != GrandpaMotion.Crawl ? mind.Age : grabbed > 0 ? GrandpaPose.Cuffs + Time.time - grabbed : 0) * 1000, 60000),
            // While he is out: for how long, for the words at the top of everybody's screen.
            LampPower = mind.Out ? (byte)Mathf.Clamp(gone, 0, 255) : (byte)Mathf.Clamp(Mathf.RoundToInt((Motion == GrandpaMotion.Crawl ? grab > 0 ? 0 : trail >= 0 ? GrandpaWits.Crawl(difficulty) : 2.1f : agent.velocity.magnitude) * GrandpaModel.SpeedUnit), 0, 255),
            ViewYaw = Mathf.Repeat(head.y, 360),
            ViewPitch = Mathf.Repeat(head.x, 360),
            FlashPower = (byte)(Chased + 1)
        };
    }

    internal void Receive(int source, Change change)
    {
        if (failed) return;
        try
        {
            var p = change.Data;
            if (IsMotion(change))
            {
                if (Authority || source != 0 || p.Flags > 7 || (p.Flags & GrandpaModel.HandMask) > (byte)GrandpaHand.Empty ||
                    p.LightFlags > (byte)GrandpaMotion.Frozen || p.FlashPower > Frame.MaxPlayers) return;
                remoteTime = silent = 0;
                remote = p;
                hasPose = true;
                return;
            }
            if (change.Op != Op.Grandpa || change.Id >> 24 != Day) return;
            var word = Word(change.Id);
            if (word == GrandpaWord.Say)
            {
                if (!Authority && source == 0 && p.Flags is >= (byte)GrandpaLine.See1 and <= (byte)GrandpaLine.Snore4)
                    body?.Say((GrandpaLine)p.Flags);
            }
            else if (word <= GrandpaWord.Load) Rifle.Receive(source, change);
        }
        catch (Exception e) { Stop(e); }
    }

    internal void CatchUp(int slot)
    {
        if (failed || room == null) return;
        try
        {
            if (agent && day == Day) room.Send(new Change(Op.Actor, ActorId, Sample()), slot);
            Rifle.CatchUp(slot);
        }
        catch (Exception e) { Stop(e); }
    }

    void Stop(Exception e)
    {
        failed = true;
        Plugin.Output.LogWarning("Grandpa disabled for this round. " + e);
        Release();
    }

    // Once only: after a failure everything is gone already.
    void Release()
    {
        if (released) return;
        released = true;
        // Whoever he held just then still falls.
        if (grip != null) { grip.End(); grip = null; caught.playerFallDead = true; }
        note?.Dispose();
        note = null;
        Leave();
        body?.Dispose();
        body = null;
        Rifle.Dispose();
    }

    public void Dispose()
    {
        if (Current == this) Current = null;
        failed = true;
        Release();
    }
}
