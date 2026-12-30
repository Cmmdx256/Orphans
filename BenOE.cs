using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using Hero = UnityStandardAssets.Characters.FirstPerson.FirstPersonController_Egen;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class Session
{
    BenOE soloEncounter;
    bool soloStarted;

    void TickSoloEncounter(int scene)
    {
        if (scene != 3 || room != null || loading)
        {
            soloEncounter?.Dispose();
            soloEncounter = null;
            soloStarted = false;
            return;
        }
        if (!Compatibility.Supported || !UI.BenOE.Value) return;
        if (!soloStarted)
        {
            var hero = U.FindObjectsOfType<Hero>(true).FirstOrDefault();
            if (!hero) return;
            soloStarted = true;
            soloEncounter = new BenOE(hero.transform);
        }
        soloEncounter?.Tick();
    }
}

internal sealed partial class House
{
    readonly BenOE encounter;
    float releasedAt = -9;
    // The host may land a hit just before it learns about this player's own drop.
    internal bool JustReleased => Time.realtimeSinceStartup - releasedAt < 1;
    internal bool HoldingItem(int slot)
    {
        foreach (var item in items.Values)
            if (item.Owner == slot && !item.Pending && item.ReleaseAt == 0) return true;
        return grandpa?.Rifle?.Owner == slot;
    }
}

internal enum BenMotion : byte { Roam, Pursue, Windup, Recover }

internal sealed class BenOE : IDisposable
{
    readonly Room room;
    readonly House house;
    readonly Hero hero;
    readonly InventoryController inventory;
    readonly startNewDay days;
    readonly endDay ending;
    readonly EnemyAIGranny brain;
    static readonly uint ActorId = House.Key("orphans:ben-oe");
    readonly System.Random random = new();
    readonly Transform[] waypoints;
    readonly WalkWay way;
    Vector3[] places;
    HouseWalk walk;
    readonly GameObject[] hands;
    readonly DropWatch falling = new();
    BenHunt hunt = new();
    // He goes on after a swing. Somebody who stays in his way is not hammered to the spot.
    readonly float[] spared = new float[Frame.MaxPlayers];
    BenOEModel model;
    NavMeshAgent agent;
    NavMeshPath route;
    BenMotion motion;
    float remoteTime;
    float phaseTime, idle, stalled, nextSend;
    Vector3 progressAt;
    int target = -1, destination = -1, day;
    float forcing, nextWay;
    bool open;
    uint sequence, last;
    Pose remote;
    bool failed, hasPose;
    internal const float Windup = .28f;
    // Where he walks on this computer, if he does. Granny knows the racket he makes.
    internal static Transform Body;
    internal static bool IsMotion(Change change) => change.Op == Op.Actor && change.Id == ActorId;
    bool Authority => room == null || room.Host;
    Vector3 Feet => agent.transform.position;

    internal BenOE(Transform player, Room room = null, House house = null)
    {
        this.room = room;
        this.house = house;
        hero = player.GetComponent<Hero>();
        inventory = U.FindObjectsOfType<InventoryController>(true).FirstOrDefault();
        hands = room == null ? House.Hands(inventory) : Array.Empty<GameObject>();
        days = U.FindObjectsOfType<startNewDay>(true).FirstOrDefault();
        ending = U.FindObjectsOfType<endDay>(true).FirstOrDefault();
        brain = U.FindObjectsOfType<EnemyAIGranny>(true).FirstOrDefault();
        if (Authority && brain)
        {
            // Every native patrol point, garden and outbuildings included. The rest of
            // the map is added when the day starts.
            waypoints = new[] { brain.nav3,brain.nav1,brain.nav2,brain.nav4,brain.nav5,brain.nav6,
                brain.nav7,brain.nav8,brain.nav9,brain.nav10,brain.nav11,brain.nav12,
                brain.nav13,brain.nav14,brain.nav15,brain.nav16 };
        }
        way = new WalkWay(brain ? brain.transform : player);
        day = Day;
    }

    int Day => room?.State.Day ?? (days ? Mathf.Clamp((int)days.daysCounter,1,6) : 1);
    bool Hidden => brain && (brain.playerHiding || brain.playerInHole || brain.playerHidingUnderBed ||
        brain.playerHidingInCoffin || brain.playerHidingInCoffinBackyard || brain.playerHidingInCar);
    bool CanDrop => (inventory && inventory.dropObjectButton && inventory.dropObjectButton.activeSelf ||
        Grandpa.Current?.Rifle?.Held == true) &&
        hero && hero.isActiveAndEnabled && !hero.playerEscape && !hero.playerCaught && !Hidden;
    bool Holding(int slot)
    {
        if (room != null) return house.HoldingItem(slot);
        foreach (var hand in hands) if (hand && hand.activeSelf) return true;
        return Grandpa.Current?.Rifle?.Owner == slot;
    }

    internal void Tick()
    {
        if (failed) return;
        try
        {
            if (day != Day || ending && ending.enDayStart && HideGuard.Dark(ending))
            {
                if (agent) { lastDay = Feet; U.Destroy(agent.gameObject); }
                agent = null;
                morning.Night();
                model?.Hide();
                hasPose = false;
                falling.Hit(-1,false,0);
                hunt = new BenHunt();
                day = Day;
                return;
            }
            float dt = Time.deltaTime;
            if (!(dt>0)) return;
            if (falling.Slot >= 0 && falling.Dropped(Holding(falling.Slot),Time.realtimeSinceStartup)) model?.Shout();
            if (!Authority)
            {
                // The host sends all the time he is there. Silence means he is not.
                if (hasPose && (silent += dt) > 2) { hasPose = false; model.Hide(); }
                if (hasPose)
                {
                    // Smooth the time between host samples. Only an actual hit
                    // event may drop an item or start the voice.
                    remoteTime = Mathf.Min(.1f,remoteTime+dt);
                    var age = (ushort)Mathf.Min(60000,remote.Prompt+remoteTime*1000);
                    var now = Ahead(remote,remoteTime);
                    model.Draw(now with { Prompt=age },dt,false);
                    Push(now);
                }
                return;
            }
            if (room == null && (!hero || hero.menuEnabled)) return;
            if (!agent && !(morning.Up(hero && hero.isActiveAndEnabled,day,dt) && Spawn())) return;
            if (!agent.isOnNavMesh) return;
            phaseTime += dt;
            nextSend -= dt;
            Think(dt);
            var pose = Sample();
            model.Draw(pose,dt,true);
            Push(pose);
            if (room != null && nextSend <= 0)
            {
                room.Send(new Change(Op.Actor,ActorId,pose));
                nextSend = .08f;
            }
        }
        catch (Exception e) { Stop(e); }
    }

    // A sample is a moment old. At a run that is two steps, so he is drawn where he has got to by now.
    static Pose Ahead(Pose p,float age)
    {
        if ((BenMotion)p.LightFlags is not (BenMotion.Pursue or BenMotion.Windup)) return p;
        var way = Quaternion.Euler(0,p.Yaw,0)*Vector3.forward*(p.LampPower/32f*(age+.05f));
        return p with { X=p.X+way.x, Z=p.Z+way.z };
    }

    void Push(Pose p)
    {
        var point = new Vector3(p.X,p.Y,p.Z);
        foreach (var box in way.Boxes)
        {
            if (!box) continue;
            var away = box.worldCenterOfMass-point;
            float rise = away.y;
            away.y = 0;
            if (rise is < -.5f or > 3.5f || away.sqrMagnitude > 1.44f) continue;
            if (away.sqrMagnitude < .01f) away = Vector3.right;
            box.linearVelocity = away.normalized*2.2f+Vector3.up*box.linearVelocity.y;
        }
        if (!hero || !hero.isActiveAndEnabled || hero.menuEnabled || hero.playerCaught || hero.playerEscape ||
            !hero.character || !hero.character.enabled || Hidden) return;
        if (room != null)
        {
            var f = room.State;
            int slot = room.Slot;
            if (!f.Alive(slot) || f.Players[slot].Hidden || (f.Riders & (1<<slot))!=0) return;
        }
        var delta = hero.transform.position-point;
        float gap = delta.x*delta.x+delta.z*delta.z;
        if (!(delta.y>=-.5f && delta.y<=2.2f && gap<.72f*.72f && float.IsFinite(p.Yaw))) return;
        // Step sideways even on a head-on collision, without normalizing a zero offset.
        var side = Quaternion.Euler(0,p.Yaw,0)*Vector3.right;
        if (Vector3.Dot(delta,side)<0) side = -side;
        HideGuard.Nudge(hero,side*Mathf.Min(.72f-Mathf.Sqrt(gap),2.8f*Time.deltaTime));
    }

    bool Spawn()
    {
        if (waypoints == null || !waypoints[0] ||
            !NavMesh.SamplePosition(waypoints[0].position,out var start,2,-1)) return false;
        var root = new GameObject("ben OE navigation") { layer = 2 };
        root.transform.position = start.position;
        agent = root.AddComponent<NavMeshAgent>();
        Body = root.transform;
        agent.radius = .3f;
        agent.height = 2.15f;
        agent.speed = BenHunt.Walking;
        agent.stoppingDistance = .42f;
        agent.acceleration = 21;
        agent.angularSpeed = 450;
        agent.updateRotation = false;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.NoObstacleAvoidance;
        route ??= new NavMeshPath();
        model ??= new BenOEModel();
        motion = BenMotion.Roam;
        target = destination = -1;
        Map(start.position);
        progressAt = Begin(start.position);
        phaseTime = nextSend = idle = stalled = forcing = 0;
        return true;
    }

    readonly Morning morning = new();
    // Where he was when the day ended.
    Vector3? lastDay;
    float silent;

    // He begins anywhere in the house, but neither beside a bed nor where he was the evening before.
    Vector3 Begin(Vector3 start)
    {
        var free = new List<System.Numerics.Vector3>();
        foreach (var t in waypoints)
            if (t && NavMesh.SamplePosition(t.position,out var hit,2,-1) && NavMesh.CalculatePath(start,hit.position,-1,route) &&
                route.status==NavMeshPathStatus.PathComplete) free.Add(new(hit.position.x,hit.position.y,hit.position.z));
        var avoid = new List<System.Numerics.Vector3>();
        void Away(Vector3 v) => avoid.Add(new(v.x,v.y,v.z));
        if (ending && ending.PlayerStartPos) Away(ending.PlayerStartPos.transform.position);
        if (hero) Away(hero.transform.position);
        if (lastDay is { } was) Away(was);
        int place = Morning.Place(free.ToArray(),avoid.ToArray(),random);
        if (place<0) return start;
        var at = new Vector3(free[place].X,free[place].Y,free[place].Z);
        return agent.Warp(at) ? at : start;
    }

    // The rooms, cellars, garden and outbuildings he can walk to, taken from the
    // game's own walkable floor. Blocked ones count: players may open them later.
    void Map(Vector3 start)
    {
        var found = new List<Vector3>();
        var spread = new PatrolSpread();
        var area = new Bounds(start,Vector3.zero);
        // A spot he can walk to comes before one next to it that he cannot reach today.
        var cutOff = new List<Vector3>();
        void Place(Vector3 near,float reach)
        {
            if (!NavMesh.SamplePosition(near,out var hit,reach,-1)) return;
            var p = hit.position;
            if (!spread.Free(p.x,p.y,p.z)) return;
            if (!NavMesh.CalculatePath(start,p,-1,route) || route.status!=NavMeshPathStatus.PathComplete) cutOff.Add(p);
            else if (spread.Add(p.x,p.y,p.z)) found.Add(p);
        }
        foreach (var t in waypoints) if (t)
        {
            area.Encapsulate(t.position);
            Place(t.position,2.4f);
        }
        foreach (var d in U.FindObjectsOfType<OpenCloseDoors>(true)) area.Encapsulate(d.transform.position);
        area.Expand(new Vector3(10,2,10));
        for (float y=area.min.y;y<=area.max.y;y+=2.2f)
            for (float x=area.min.x;x<=area.max.x;x+=4)
                for (float z=area.min.z;z<=area.max.z;z+=4) Place(new Vector3(x,y,z),1.6f);
        foreach (var p in cutOff) if (spread.Add(p.x,p.y,p.z)) found.Add(p);
        places = found.ToArray();
        walk = new HouseWalk(Array.ConvertAll(places,p=>(p.x,p.y,p.z)));
    }

    Pose Sample()
    {
        var p = Feet;
        return new Pose(p.x,p.y,p.z,agent.transform.eulerAngles.y,1) {
            LightFlags=(byte)motion, Prompt=(ushort)Mathf.Min(phaseTime*1000,60000),
            LampPower=(byte)Mathf.Clamp(Mathf.RoundToInt(agent.velocity.magnitude*32),0,255)
        };
    }

    void SetMotion(BenMotion value)
    {
        motion = value;
        phaseTime = nextSend = 0;
    }

    // The run lasts through the swing. His feet do not stop for it.
    void Pace(bool run)
    {
        agent.speed = run ? BenHunt.Running : BenHunt.Walking;
        agent.acceleration = run ? 60 : 21;
        agent.autoBraking = !run;
    }

    void Resume()
    {
        target = -1;
        Pace(false);
        agent.isStopped = forcing>0;
        SetMotion(BenMotion.Roam);
    }

    void Patrol(Vector3 here)
    {
        int next = walk.Next(random,(here.x,here.y,here.z),i=>way.Open(here,places[i],route) ? GrannyWits.Length(route) : -1);
        progressAt = here;
        stalled = forcing = 0;
        destination = -1;
        if (next<0 || (places[next]-here).sqrMagnitude<.36f ||
            !way.Open(here,places[next],route) || !agent.SetPath(route))
        {
            agent.ResetPath();
            // Among many closed rooms the search takes a few frames. He does not stand still for it.
            idle = walk.Searching ? 0 : .25f;
            return;
        }
        destination = next;
        agent.isStopped = false;
    }

    bool TargetPosition(int slot,out Vector3 body)
    {
        body = default;
        if (room == null)
        {
            if (slot != 0 || !CanDrop || !Holding(0)) return false;
            body = hero.transform.position;
            return true;
        }
        var f = room.State;
        if (!CoopState.EncounterTarget(f,slot) || !house.HoldingItem(slot) || slot == 0 && !CanDrop) return false;
        var p = f.Players[slot];
        body = new Vector3(p.X,p.Y,p.Z);
        return true;
    }

    void Face(Vector3 direction,float dt)
    {
        direction.y = 0;
        if (direction.sqrMagnitude < .001f) return;
        var t = agent.transform;
        float turn = motion is BenMotion.Windup or BenMotion.Pursue ? 900 : 480;
        t.rotation = Quaternion.RotateTowards(t.rotation,Quaternion.LookRotation(direction),dt*turn);
    }

    // No wall and no shut door between the hammer and somebody.
    bool Clear(Vector3 here,Vector3 body) => !Physics.Linecast(here+Vector3.up*1.22f,body+Vector3.up*.35f,
        Physics.DefaultRaycastLayers & ~(1<<hero.gameObject.layer),QueryTriggerInteraction.Ignore);

    bool Contact(Vector3 here,float dt)
    {
        float nearest = float.MaxValue;
        Vector3 direction = default;
        for (int slot=0;slot<(room==null?1:Frame.MaxPlayers);slot++)
        {
            if (Time.time<spared[slot] || !TargetPosition(slot,out var body)) continue;
            var d = body-here;
            float distance = d.x*d.x+d.z*d.z;
            if (distance>=nearest || !CoopState.Touches(d.x,d.y,d.z,room!=null && slot!=room.Slot)) continue;
            if (!Clear(here,body)) continue;
            nearest = distance;
            direction = d;
            target = slot;
        }
        if (target<0) return false;
        // Stopping preserves the current path through the swing and recovery.
        agent.isStopped = !hunt.Chasing;
        SetMotion(BenMotion.Windup);
        Face(direction,dt);
        return true;
    }

    // Straight to where somebody stands, or as near as the floor lets him.
    bool WayTo(Vector3 body) =>
        NavMesh.SamplePosition(body+Vector3.down*.9f,out var floor,2.4f,-1) && way.Open(Feet,floor.position,route);

    bool Notice(Vector3 here)
    {
        if (!hunt.Ready || Time.time<nextWay) return false;
        nextWay = Time.time+.2f;
        if (!hunt.Look(room==null ? 1 : Frame.MaxPlayers,slot =>
            {
                bool fair = TargetPosition(slot,out var body) && Time.time>=spared[slot];
                var d = fair ? body-here : default;
                return (fair,d.x,d.y,d.z);
            },slot => TargetPosition(slot,out var body) && WayTo(body) ? GrannyWits.Length(route) : -1)) return false;
        agent.ResetPath();
        agent.isStopped = false;
        Pace(true);
        stalled = forcing = idle = nextWay = 0;
        open = true;
        SetMotion(BenMotion.Pursue);
        return true;
    }

    // Whoever he has noticed he runs down. The way is worked out anew as the player moves.
    void Chase(Vector3 here,float dt)
    {
        bool fair = TargetPosition(hunt.Target,out var body);
        var d = fair ? body-here : default;
        if (Time.time>=nextWay && fair)
        {
            nextWay = Time.time+.12f;
            open = WayTo(body) && agent.SetPath(route);
        }
        if (!hunt.Keep(fair,d.x,d.y,d.z,open,dt)) { GiveUp(here); return; }
        if (Contact(here,dt)) return;
        bool arrived = open && !agent.pathPending && agent.hasPath && agent.remainingDistance<=agent.stoppingDistance+.12f;
        if (hunt.Stuck(arrived,dt) && CoopState.InSwing(d.x,d.y,d.z) && Clear(here,body))
        {
            target = hunt.Target;
            SetMotion(BenMotion.Windup);
            return;
        }
        var direction = agent.hasPath && !arrived ? agent.steeringTarget-here : d;
        Face(direction,dt);
        agent.isStopped = WaitForDoor(direction,dt);
        if (forcing is >0 and <7) return;
        if ((here-progressAt).sqrMagnitude>.09f) { progressAt=here; stalled=0; }
        else if ((stalled+=dt)>=BenHunt.Patience) { hunt.Drop(); GiveUp(here); }
    }

    void GiveUp(Vector3 here)
    {
        Resume();
        agent.isStopped = false;
        Patrol(here);
    }

    // Plays the clips Granny plays. The door reacts to them with its own sound, lock and
    // tag, and the clip reaches the other computers like every other door movement.
    bool WaitForDoor(Vector3 direction,float dt)
    {
        var work = DoorWork.None;
        if (direction.sqrMagnitude >= .001f && Physics.Raycast(Feet+Vector3.up*1.12f,direction.normalized,
                out var hit,1.18f,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
            hit.collider.gameObject.layer!=hero.gameObject.layer)
        {
            work = CoopState.AtDoor(hit.collider.tag,forcing);
            var hinge = hit.collider.GetComponent<Animation>();
            if (hinge && work is (DoorWork.Rattle or DoorWork.Open))
                hinge.Play(work==DoorWork.Rattle ? "InnerdoorLocked" :
                    hit.collider.tag=="smalldoorClosed" ? "SmallDoorOpen" : "InnerdoorOpen");
        }
        forcing = work > DoorWork.Shut ? forcing+dt : 0;
        if (work is DoorWork.Rattle or DoorWork.Wait) stalled = 0;
        return work != DoorWork.None;
    }

    void Think(float dt)
    {
        hunt.Tick(dt);
        if (motion == BenMotion.Recover)
        {
            if (phaseTime >= .83f) Resume();
            return;
        }
        var here = Feet;
        if (motion == BenMotion.Windup)
        {
            bool valid = TargetPosition(target,out var body);
            var d = body-here;
            if (valid) Face(d,dt);
            if (hunt.Chasing)
            {
                // He keeps up with somebody who runs, and does not run into him.
                agent.isStopped = !valid || d.x*d.x+d.z*d.z<.8f;
                if (valid && Time.time>=nextWay)
                {
                    nextWay = Time.time+.12f;
                    if (WayTo(body)) agent.SetPath(route);
                }
            }
            if (phaseTime<Windup) return;
            var blow = hunt.Swing(target,valid,valid && CoopState.InSwing(d.x,d.y,d.z) && Clear(here,body));
            if (blow == Blow.Misses)
            {
                target = -1;
                agent.isStopped = false;
                SetMotion(BenMotion.Pursue);
                return;
            }
            spared[target] = Time.time+3;
            if (blow == Blow.Ends)
            {
                bool chased = hunt.Chasing;
                hunt.Drop(0);
                Resume();
                if (chased) GiveUp(here);
                return;
            }
            bool ran = hunt.Chasing;
            hunt.Struck();
            Pace(false);
            agent.isStopped = true;
            if (ran) agent.ResetPath();
            SetMotion(BenMotion.Recover);
            var hit = new Change(Op.BenOE,(uint)day<<24 | ++sequence,Sample() with { Flags=(byte)target });
            room?.Send(hit);
            Receive(hit);
            return;
        }

        walk.Pass(here.x,here.y,here.z);
        if (motion == BenMotion.Pursue)
        {
            Chase(here,dt);
            return;
        }
        if (Notice(here)) return;
        if (Contact(here,dt) || (idle-=dt)>0 || agent.pathPending) return;
        if (!agent.hasPath || agent.remainingDistance<=agent.stoppingDistance+.09f)
        {
            Patrol(here);
            return;
        }
        var direction = agent.steeringTarget-here;
        Face(direction,dt);
        agent.isStopped = WaitForDoor(direction,dt);
        if (forcing is >0 and <7) return;
        if ((here-progressAt).sqrMagnitude>.09f) { progressAt=here; stalled=0; }
        else if ((stalled+=dt)>=2.5f)
        {
            if (destination>=0) walk.Skip(destination);
            Patrol(here);
        }
    }

    internal void Receive(Change change)
    {
        if (failed || room != null && (!room.State.BenOE || room.State.Stage != Phase.Play)) return;
        try
        {
            if (IsMotion(change))
            {
                if (Authority || change.Data.Flags!=1 || change.Data.LightFlags>(byte)BenMotion.Recover) return;
                day = Day;
                model ??= new BenOEModel();
                remoteTime = silent = 0;
                remote = change.Data;
                hasPose = true;
                return;
            }
            if (change.Op!=Op.BenOE || change.Id<=last || change.Id>>24!=Day ||
                change.Data.Flags>=Frame.MaxPlayers || change.Data.Prompt!=0) return;
            last = change.Id;
            model ??= new BenOEModel();
            if (!Authority)
            {
                remoteTime = silent = 0;
                remote = change.Data with {Flags=1};
                hasPose = true;
            }
            model.Draw(change.Data,0,true);
            int victim = change.Data.Flags;
            bool mine = victim == (room?.Slot ?? 0);
            // Tick starts the recording when the item has really left the hand.
            falling.Hit(victim,Holding(victim) || mine && room != null && house.JustReleased,Time.realtimeSinceStartup);
            if (mine && CanDrop && Holding(victim) &&
                (room == null || CoopState.EncounterTarget(room.State,room.Slot)))
            {
                if (inventory) inventory.CheckInventory();
                Grandpa.Current?.Rifle?.Release();
            }
        }
        catch (Exception e) { Stop(e); }
    }

    internal void CatchUp(int slot)
    {
        // A late spectator receives the walking pose, never a past hit or recording.
        if (agent && !failed && day==Day) room.Send(new Change(Op.Actor,ActorId,Sample()),slot);
    }

    void Stop(Exception e)
    {
        failed = true;
        Plugin.Output.LogWarning("ben OE disabled for this round. " + e);
        Dispose();
    }
    public void Dispose()
    {
        if (agent) U.Destroy(agent.gameObject);
        model?.Dispose();
        model = null;
        hasPose = false;
    }
}
