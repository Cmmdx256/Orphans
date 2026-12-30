global using Orphans;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Diagnostics;
using System.Numerics;

namespace Orphans;

internal static class MindTests
{
    static void Check(bool valid, string message)
    {
        if (!valid) throw new Exception(message);
    }

    static GrannyMap Line(int n, params PlaceKind[] ends)
    {
        var places = new Place[n];
        var ways = new Way[n-1];
        var sees = new int[n][];
        for (int i=0; i<n; i++)
        {
            int k = i-(n-ends.Length);
            places[i] = new(new Vector3(4*i,0,0), k<0 ? PlaceKind.Open : ends[k]);
            if (i>0) ways[i-1] = new(i-1,i,4);
            sees[i] = i%2==0 && k<0 ? new[]{i} : Array.Empty<int>();
        }
        return new GrannyMap(places,ways,sees);
    }

    static void Map()
    {
        var map = new GrannyMap(new Place[] {
            new(default,PlaceKind.Open), new(new(0,6.8f,0),PlaceKind.Open),
            new(new(10,0,0),PlaceKind.Open), new(new(9,0,0),PlaceKind.Hide)
        }, new Way[] { new(0,1,8), new(0,2,30), new(2,1,14), new(2,3,1) },
            new int[][] { new[]{0,2}, new[]{1}, new[]{0}, Array.Empty<int>() });
        var d = new float[4];
        map.Distances(3,d);
        Check(d[0]==23 && d[1]==15 && d[3]==0,"A shorter detour was missed");
        map.Distances(0,d,new[]{false,true,false,false});
        Check(d[3]==31 && float.IsPositiveInfinity(d[1]),"Closed shortcut");
        Check(map.Nearest(new(4,2,0))==0 && map.Nearest(new(9,0,0),true)==2 &&
            map.Nearest(new(9,0,0))==3 && map.Nearest(new(9,4,0),true)==1,"Nearest place");
        var mind = new GrannyMind(map);
        mind.Interest(0,9);
        mind.Interest(2,0);
        mind.Begin(1);
        Check(Math.Abs(mind.Chance(0)/mind.Chance(2)-30)<.001,"Interest bounds");
        mind.Begin(1);
        Check(Math.Abs(mind.Next(0).Chance-(mind.Chance(0)+mind.Chance(2)))<.001,"View double counted");
        mind.Heard(map[1].At,5,1);
        Check(mind.Chance(1)>.99f,"A sound crossed floors too easily");
        mind.Begin(0);
        Check(mind.Next(0).Place==-1,"Nobody to look for");
        var empty = new GrannyMap(Array.Empty<Place>(),Array.Empty<Way>(),Array.Empty<int[]>());
        mind = new GrannyMind(empty);
        mind.Begin(1);
        mind.Advance(2);
        Check(empty.Nearest(default)==-1 && mind.Next(0).Place==-1,"Empty house");
        Console.WriteLine("PASS map, interest and empty house");
    }

    static void Flow()
    {
        var map = new GrannyMap(new Place[] {
            new(default,PlaceKind.Open), new(new(-2,0,0),PlaceKind.Open),
            new(new(4,0,0),PlaceKind.Open), new(new(4.01f,0,0),PlaceKind.Hide)
        }, new Way[] { new(0,1,2), new(0,2,4), new(2,3,.01f) }, new int[4][]);
        var mind = new GrannyMind(map);
        mind.Begin(1);
        mind.Interest(2,3);
        mind.Seen(0,default,default);
        mind.Advance(0);
        Check(mind.Chance(0)==1,"Moved without time passing");
        mind.Advance(.1f);
        Check(Math.Abs(mind.Chance(1)-.075f)<.0001 && Math.Abs(mind.Chance(2)-.1125f)<.0001 &&
            mind.Chance(3)==0,"Flow ignored lengths, interest or simultaneous updates");
        mind.Advance(2);
        float sum = 0;
        for (int i=0; i<map.Count; i++)
        {
            Check(mind.Chance(i)>=0,"Negative share at a short door");
            sum += mind.Chance(i);
        }
        Check(Math.Abs(sum-1)<.001,"Short door created mass");
        Console.WriteLine("PASS weighted flow and short doors");
    }

    static void Conservation()
    {
        var random = new Random(173);
        var map = Line(20,PlaceKind.Hide,PlaceKind.Hide,PlaceKind.Hole);
        var mind = new GrannyMind(map);
        int live = 4095;
        mind.Begin(live);
        Check(mind.Chance(19)==0,"Players started in a hole");
        for (int step=0; step<2000; step++)
        {
            int s = random.Next(12), i = random.Next(17);
            var at = map[i].At;
            float f = random.NextSingle();
            switch (random.Next(12))
            {
                case 0: mind.Seen(s,at,new(8*f-4,0,0)); break;
                case 1: mind.Hid(s,random.Next(17,20)); break;
                case 2: mind.Heard(at,4*f,f); break;
                case 3: mind.Trace(at,80*f); break;
                case 4: mind.Empty(i,1); break;
                case 5: mind.Looked(17+step%2,true); break;
                case 6: mind.Looked(19,false); break;
                case 7: mind.Interest(i,f*8); break;
                case 8: mind.Leave(s); live &= ~(1<<s); break;
                case 9: mind.Join(s); live |= 1<<s; break;
                default: mind.Advance(2*f); break;
            }
            for (int slot=0; slot<12; slot++)
            {
                float sum = 0;
                for (int p=0; p<map.Count; p++)
                {
                    float chance = mind.Chance(slot,p);
                    Check(chance>=0 && chance<=1.001f,"Invalid probability");
                    sum += chance;
                }
                Check(Math.Abs(sum-((live>>slot)&1))<.001f,"Lost or invented a player");
            }
        }
        Console.WriteLine("PASS 2000 mixed observations and moves, 12 players");
    }

    static void Flight()
    {
        var map = Line(15);
        var mind = new GrannyMind(map,new GrannySkill { Memory=6 });
        mind.Begin(1);
        mind.Seen(0,map[7].At,new(4,0,0));
        mind.Advance(2);
        mind.Advance(1);
        float left=0, right=0;
        for (int i=0; i<7; i++) { left+=mind.Chance(i); right+=mind.Chance(14-i); }
        Check(right>.5f && right>=3*left,"Forgot which way the player ran");
        Check(Math.Abs(mind.Freshness-.5f)<.001 && mind.Next(7).Mood==Mood.Search,"Search memory");
        mind.Advance(2);
        mind.Advance(1);
        Check(mind.Freshness==0 && mind.Next(7).Mood==Mood.Patrol,"Evidence never fades");
        Console.WriteLine("PASS direction of flight and memory");
    }

    static void Hiding()
    {
        var mind = new GrannyMind(Line(5,PlaceKind.Hide,PlaceKind.Hole));
        mind.Begin(1);
        mind.Hid(0,3);
        Check(mind.Next(0)==new Plan(3,true,1,Mood.Certain),"Watched a player hide");
        mind.Looked(3,true);
        Check(mind.Next(3).Place!=3 && mind.Next(3).Mood!=Mood.Certain,"Rechecked an empty hiding place");
        mind.Hid(0,4);
        Check(mind.Next(0) is { Place:4, Look:true, Mood:Mood.Search },"Cannot inspect a hole");
        mind.Advance(1);
        float before = mind.Chance(4);
        mind.Looked(4,false);
        Check(mind.Chance(4)>0 && mind.Chance(4)<before,"Waiting cannot rule out a hole");
        Console.WriteLine("PASS witnessed hiding, inspection and waiting");
    }

    static void Rooms()
    {
        var mind = new GrannyMind(Line(2));
        mind.Begin(1);
        Check(mind.Next(0).Place==0,"Near room");
        mind.Empty(0);
        Check(mind.Next(0).Place==1,"Stayed in an empty room");
        Console.WriteLine("PASS empty room");

        mind = new GrannyMind(Line(5,PlaceKind.Hide));
        mind.Begin(1);
        mind.Hid(0,4);
        bool[] shut = {false,false,true,false,false};
        Check(mind.Next(0,shut).Place<2,"Walked through a locked door");
        mind.Join(1);
        Check(mind.Next(0,shut) is { Place:0 or 1, Mood:Mood.Search },"Ignored reachable rooms");
        Check(mind.Next(0).Place==4,"Missed an unlocked door");
        Console.WriteLine("PASS closed passage");

        mind = new GrannyMind(Line(3));
        mind.Begin(1);
        mind.Empty(1,1);
        int target = mind.Next(1).Place;
        Check(target==0 || target==2,"No target");
        mind.Empty(target,.1f);
        for (int i=0; i<20; i++) Check(mind.Next(1).Place==target,"Plan flickers");
        mind.Empty(target,.5f);
        Check(mind.Next(1).Place==2-target,"Kept an inferior plan");
        Console.WriteLine("PASS stable plans and threshold for switching");
    }

    static void Sound()
    {
        var map = Line(10);
        var mind = new GrannyMind(map);
        var far = map[9].At;
        mind.Begin(1);
        mind.Heard(far,2,.1f);
        float weak = mind.Chance(9);
        Check(weak>.1f && weak<.15f && mind.Next(0).Place==0,"Weak sound");
        mind.Begin(3);
        mind.Seen(1,default,default);
        mind.Heard(far,2,1);
        Check(mind.Chance(0,9)>weak*3 && mind.Chance(1,0)==1,"Ignored a sighting");
        mind.Leave(1);
        Check(mind.Next(0).Place==9,"Ignored a distant sound");
        mind.Seen(0,default,default);
        mind.Advance(1.2f);
        mind.Heard(far,1,.9f);
        Check(mind.Chance(9)>.45f,"A surprising sound was impossible");
        mind.Begin(3);
        mind.Seen(0,default,default);
        mind.Seen(1,far,default);
        mind.Advance(1.2f);
        float near = mind.Chance(1,9);
        mind.Heard(far,1,.95f);
        Check(mind.Chance(1,9)>near && mind.Chance(0,9)<.01f,"Wrong player made the sound");
        var tiny = new GrannyMind(Line(3,PlaceKind.Hide,PlaceKind.Hide));
        tiny.Begin(3);
        tiny.Hid(0,1);
        tiny.Hid(1,2);
        tiny.Heard(new(8,0,0),.1045f,1);
        Check(tiny.Chance(0,1)==1 && tiny.Chance(0,2)==0,"Tiny likelihood overflow");
        Console.WriteLine("PASS sound strength, attribution and recent sighting");

        mind.Begin(1);
        mind.Trace(far,60);
        Check(mind.Next(6).Place==6 && mind.Freshness==0,"Old trace");
        mind.Trace(far,0);
        Check(mind.Next(6).Place==9 && mind.Freshness==1,"Fresh trace");
        Console.WriteLine("PASS fresh and stale traces");
    }

    // Three 5 by 4 floors. Stairs at opposite corners leave two routes between floors.
    sealed class House
    {
        public readonly GrannyMap Map;
        const int Rooms = 60;
        readonly int[] patrol = { 1,3,10,12,14, 21,23,30,32,34,37, 41,43,50,52,54 };
        readonly int[] doors = { 2,5,14,17, 22,25,34,37, 42,45,54,57 };
        readonly int[,] step;
        readonly float[][] distance;

        public House()
        {
            int n = Rooms+doors.Length;
            var places = new Place[n];
            var ways = new List<Way>();
            var sees = new int[n][];
            for (int i=0; i<Rooms; i++)
            {
                int x=i%5, z=i%20/5, floor=i/20;
                places[i] = new(new(4*x,6.8f*floor,4*z),PlaceKind.Open);
                if (x>0) ways.Add(new(i,i-1,4));
                if (z>0) ways.Add(new(i,i-5,4));
                if (floor>0 && i%20 is 0 or 19) ways.Add(new(i,i-20,8));
                var view = new List<int>();
                for (int j=floor*20; j<floor*20+20; j++)
                    if ((j%5==x && Math.Abs(j-i)<=10) || (j/5==i/5 && Math.Abs(j-i)<=2))
                        view.Add(j);
                sees[i] = view.ToArray();
            }
            for (int k=0; k<doors.Length; k++)
            {
                int i = Rooms+k, door = doors[k];
                places[i] = new(places[door].At+Vector3.UnitZ,PlaceKind.Hide);
                ways.Add(new(i,door,1));
                sees[i] = sees[door];
            }
            Map = new GrannyMap(places,ways.ToArray(),sees);
            distance = new float[n][];
            step = new int[n,n];
            for (int goal=0; goal<n; goal++)
            {
                var d = distance[goal] = new float[n];
                Map.Distances(goal,d);
                foreach (var (a,b,length) in ways)
                {
                    if (d[a]==d[b]+length) step[a,goal]=b;
                    if (d[b]==d[a]+length) step[b,goal]=a;
                }
            }
        }

        int Shelter(int player, int granny)
        {
            int best = Rooms;
            float score = float.NegativeInfinity;
            for (int i=Rooms; i<Map.Count; i++)
            {
                // Prefer a head start, but don't run past shelter for a more distant floor.
                float lead = Math.Min(distance[granny][i],20)/2.65f-distance[player][i]/4;
                if (lead>score) { score=lead; best=i; }
            }
            return best;
        }

        // Both searches see along the route, pursue the last sighting and check
        // a witnessed hiding place. Only the choice while out of sight differs.
        public float Find(int seed, Behavior behavior, bool smart)
        {
            var random = new Random(seed);
            var route = new Random(unchecked(seed*7919+9000));
            var noise = new Random(seed+3000);
            int granny=random.Next(Rooms), player=random.Next(Rooms), goal=player;
            var mind = smart ? new GrannyMind(Map) : null;
            mind?.Begin(1);
            const float dt=.25f;
            float walk=0, run=0, wait=0, hidden=0, search=0;
            int target=-1, chase=-1, next=granny, last=player, previous=-1;
            bool fleeing=false, observed=false;
            for (int tick=0; tick<14400; tick++)
            {
                var view = Map.Sees(granny);
                bool visible = view.Contains(player);
                if (visible)
                {
                    if (behavior!=Behavior.Flee || hidden<0) return tick*dt;
                    if (!fleeing) { fleeing=true; goal=Shelter(player,granny); }
                    mind?.Seen(0,Map[player].At,Map[player].At-Map[last].At);
                    chase=player;
                    wait=0;
                }
                else if (observed && player>=Rooms)
                {
                    mind?.Hid(0,player);
                    chase=player;
                }
                observed=visible;
                bool moving = behavior==Behavior.Walk || behavior==Behavior.Roam || fleeing && hidden==0;
                // Keep footstep errors independent of the choices that determine the route.
                if (moving && run==0 && search<=0)
                {
                    var offset = new Vector3(noise.Next(-2,3),0,noise.Next(-2,3));
                    mind?.Heard(Map[player].At+offset,3,.95f);
                }
                if (mind!=null && walk<=0 && !visible)
                    foreach (int room in view) mind.Empty(room);

                if (walk<=0 && wait<=0)
                {
                    if (granny>=Rooms)
                    {
                        if (granny==player) return tick*dt;
                        mind?.Looked(granny,true);
                    }
                    if (chase==granny) chase=-1;
                    if (chase>=0) target=chase;
                    else if (smart) target=mind.Next(granny).Place;
                    else if (target<0 || target==granny)
                    {
                        do target=patrol[route.Next(patrol.Length)]; while (target==granny);
                    }
                    if (target>=0 && target!=granny)
                    {
                        next=step[granny,target];
                        walk+=distance[granny][next]/2.65f;
                        if (next>=Rooms) walk+=2;
                    }
                }
                if (wait>0) wait-=dt;
                else if (walk>0 && (walk-=dt)<=0)
                {
                    granny=next;
                    if (!smart && granny==target && chase<0) wait=10;
                }
                last=player;
                if (player>=Rooms)
                {
                    if ((hidden-=dt)<=0) { hidden=-1; player=doors[player-Rooms]; }
                }
                else if (search>0) search-=dt;
                else if (moving)
                {
                    if (behavior==Behavior.Walk && goal==player)
                    {
                        // Keep walking and choose a new direction at every junction.
                        var exits = Map.Exits(player);
                        do goal=exits[random.Next(exits.Length)].To; while (goal>=Rooms || goal==previous);
                    }
                    else if (goal==player)
                    {
                        // Wander among nearby rooms instead of crossing the house on every trip.
                        do goal=random.Next(Rooms); while (goal==player || distance[player][goal]>16);
                    }
                    int to=step[player,goal];
                    run+=4*dt;
                    if (run>=distance[player][to])
                    {
                        run-=distance[player][to];
                        previous=player;
                        player=to;
                        // Searching a room takes a few seconds before the next walk.
                        if (behavior==Behavior.Roam && player==goal) search=random.Next(2,6);
                        if (player>=Rooms) hidden=12;
                    }
                }
                mind?.Advance(dt);
            }
            throw new Exception($"Search timed out, {behavior}, seed {seed}, smart {smart}");
        }
    }

    enum Behavior { Wait, Roam, Walk, Flee }

    static float Median(float[] times)
    {
        Array.Sort(times);
        return (times[99]+times[100])/2;
    }

    static void Simulation()
    {
        var house = new House();
        foreach (var behavior in Enum.GetValues<Behavior>())
        {
            var smart = new float[200];
            var patrol = new float[200];
            for (int seed=0; seed<200; seed++)
            {
                smart[seed]=house.Find(seed,behavior,true);
                patrol[seed]=house.Find(seed,behavior,false);
            }
            float a=Median(smart), b=Median(patrol);
            string result = $"{behavior}, 200 seeds, median {a:F2}s vs patrol {b:F2}s";
            Check(a<=.65f*b,result);
            Console.WriteLine("PASS "+result);
        }
    }

    static void Timing()
    {
        const int n=400, rounds=1000;
        var places = new Place[n];
        var ways = new List<Way>();
        var sees = new int[n][];
        for (int i=0; i<n; i++)
        {
            places[i]=new(new(i%20*4,0,i/20*4),PlaceKind.Open);
            if (i%20>0) ways.Add(new(i-1,i,4));
            if (i>=20) ways.Add(new(i-20,i,4));
            sees[i]=new[]{i,i/20*20,(i/20+1)*20-1,i%20,380+i%20};
        }
        var mind = new GrannyMind(new GrannyMap(places,ways.ToArray(),sees));
        mind.Begin(4095);
        for (int i=0; i<100; i++) { mind.Advance(.02f); mind.Next(i); }
        var clock = new Stopwatch();
        long start = GC.GetAllocatedBytesForCurrentThread();
        clock.Start();
        for (int i=0; i<rounds; i++) mind.Advance(.02f);
        double advance = clock.Elapsed.TotalMilliseconds/rounds;
        clock.Restart();
        for (int i=0; i<rounds; i++) mind.Next(i%n);
        double plan = clock.Elapsed.TotalMilliseconds/rounds;
        long bytes = GC.GetAllocatedBytesForCurrentThread()-start;
        string result = $"400 places, 12 players, Advance {advance:F4} ms, Next {plan:F4} ms, {bytes} bytes";
        Check(advance<=1.2 && plan<=6 && bytes==0,result);
        Console.WriteLine("PASS "+result);
    }

    // Rooms along a corridor with a cellar stair at one end. Her eyes are not in this test: she
    // only learns what she walks past, so every step back has to come from the choice itself.
    static void Restless()
    {
        const int n = 24;
        var places = new Place[n];
        var ways = new List<Way>();
        var sees = new int[n][];
        for (int i=0; i<n; i++)
        {
            places[i] = new(i<20 ? new(i%10*4,0,i/10*4) : new(-3,-2*(i-19),0),PlaceKind.Open);
            sees[i] = i<20 ? Enumerable.Range(0,20).Where(j => j/10==i/10 && Math.Abs(i-j)<=2 || j%10==i%10).ToArray() : new[] {i};
            if (i<20 && i%10>0) ways.Add(new(i-1,i,4));
            if (i is >=10 and <20 && i%3==0) ways.Add(new(i-10,i,4));
            if (i>=20) ways.Add(new(i==20 ? 0 : i-1,i,i==20 ? 3.6f : 2));
        }
        var map = new GrannyMap(places,ways.ToArray(),sees);
        foreach (int start in new[] {0,5,15,21,23})
        {
            var mind = new GrannyMind(map);
            mind.Begin(1);
            var seen = new HashSet<int>();
            var trail = new List<int> { start };
            var away = new float[n];
            int at = start, backs = 0;
            for (float time=0; time<150;)
            {
                var plan = mind.Next(at);
                Check(plan.Place>=0,"Nowhere to go on a quiet round");
                map.Distances(at,away);
                float took = Math.Max(.05f,away[plan.Place]/2.9f);
                time += took;
                mind.Advance(took);
                mind.Empty(plan.Place);
                at = plan.Place;
                seen.Add(at);
                if (trail.Count>1 && trail[^2]==at) backs++;
                trail.Add(at);
            }
            string walk = $"from {start}: {string.Join(" ",trail.Take(40))}";
            Check(backs<=2,"Walks to and fro "+walk);
            Check(seen.Count>=9,"Stays in one corner "+walk);
        }
        Console.WriteLine("PASS a quiet round never walks to and fro between two places");
    }

    // Two places four apart and Granny halfway: neither is a place to walk to.
    static void Kept()
    {
        // She keeps the place she was walking to although another one has just become a little better.
        var mind = new GrannyMind(Line(5));
        mind.Begin(1);
        int better = mind.Next(2).Place, kept = better==1 ? 3 : 1;
        mind.Keep(kept);
        mind.Advance(1);
        mind.Empty(kept);
        for (int i=0; i<8; i++)
        {
            Check(mind.Next(kept).Place!=kept,"Forgets that she has just been there");
            mind.Advance(1);
        }
        Console.WriteLine("PASS a place she kept walking to counts as visited");
    }
    static void Halfway()
    {
        var places = Enumerable.Range(0,6).Select(i => new Place(new(i<2 ? 0 : 9*(i-1),0,i==1 ? 4 : 0),PlaceKind.Open)).ToArray();
        var ways = new Way[] { new(0,1,4), new(0,2,9), new(1,2,10), new(2,3,9), new(3,4,9), new(4,5,9) };
        var sees = places.Select((_,i) => i<2 ? new[] {0,1} : new[] {i}).ToArray();
        var mind = new GrannyMind(new GrannyMap(places,ways,sees));
        mind.Begin(1);
        var went = new List<int>();
        for (int i=0; i<3; i++)
        {
            int next = mind.Next(0).Place;
            went.Add(next);
            mind.Empty(next);
            mind.Advance(.05f);
        }
        Check(went.Count(p => p<2)<=1,"Trembles between two near places "+string.Join(" ",went));
        Console.WriteLine("PASS two near places count as one visit");
    }

    static void InSight()
    {
        // Somebody she sees and cannot run after, behind a gap or a floor above: she goes there. She used
        // to stay where she had the best view of him.
        var map = new GrannyMap(new Place[] { new(default,PlaceKind.Open), new(new(6,0,0),PlaceKind.Open), new(new(12,0,0),PlaceKind.Open), new(new(12,0,4),PlaceKind.Hide) },
            new Way[] { new(0,1,6), new(1,2,6), new(2,3,4) }, new int[][] { new[]{0,1,2}, new[]{0,1,2}, new[]{0,1,2}, Array.Empty<int>() });
        var mind = new GrannyMind(map);
        mind.Begin(1);
        for (int i=0; i<20; i++) { mind.Seen(0,map[2].At,default); mind.Advance(.1f); }
        Check(mind.Next(0).Place==2,"She stays where she sees him from "+mind.Next(0).Place);
        Check(mind.Next(2).Place>=0,"No plan beside him");
        Check(mind.Next(0,new[]{false,false,true,false}).Place!=2,"Walks to a closed place");
        Console.WriteLine("PASS goes to somebody in sight");
    }

    static void Combing()
    {
        // A room (0) with a hall (1) and a corner behind it (2, 3). Hiding places 4 and 5 are in the room,
        // 6 is a crawl space in the hall and 7 lies far away.
        var places = new Place[] {
            new(default,PlaceKind.Open), new(new(6,0,0),PlaceKind.Open), new(new(6,0,6),PlaceKind.Open), new(new(6,0,40),PlaceKind.Open),
            new(new(-2,0,0),PlaceKind.Hide), new(new(-2,0,3),PlaceKind.Hide), new(new(8,0,0),PlaceKind.Hole), new(new(6,0,42),PlaceKind.Hide) };
        var map = new GrannyMap(places,new Way[] { new(0,1,6), new(1,2,6), new(2,3,34), new(0,4,2), new(0,5,4), new(1,6,2), new(3,7,2) },
            new int[][] { new[]{0,1}, new[]{0,1,2}, new[]{1,2}, new[]{3}, Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>(), Array.Empty<int>() });
        var mind = new GrannyMind(map);
        mind.Begin(1);
        var round = new System.Collections.Generic.List<int>();
        mind.Comb(0,18,9,round);
        Check(round.Count==3 && round[0]==4 && round[1]==5 && round[2]==6,"Room looked through in a strange order "+string.Join(",",round));
        mind.Comb(0,18,2,round);
        Check(round.Count==2,"Looked into too many places");
        mind.Comb(0,400,9,round);
        Check(round.Count==4 && round[3]==7,"Whole house");
        mind.Comb(0,18,9,round,new[]{false,true,false,false,false,true,false,false});
        Check(round.Count==1 && round[0]==4,"Closed places searched");
        mind.Hid(0,6);
        mind.Comb(0,18,9,round);
        Check(round[0]==6,"The suspected place is not first");
        mind.Comb(-1,18,9,round);
        Check(round.Count==0,"Search from nowhere");
        Check(mind.Lurk(0)==2,"No place out of sight");
        Check(mind.Lurk(0,new[]{false,false,true,false,false,false,false,false})==-1 && mind.Lurk(-1)==-1,"Lurking in plain sight or behind a closed door");
        Console.WriteLine("PASS looking through a room, the house, and waiting out of sight");
    }

    internal static void Run()
    {
        var clock = Stopwatch.StartNew();
        Map();
        Flow();
        Conservation();
        Flight();
        Hiding();
        Rooms();
        Sound();
        Restless();
        Halfway(); Kept(); Combing(); InSight();
        Simulation();
        Timing();
        Console.WriteLine($"PASS suite in {clock.Elapsed.TotalSeconds:F2}s");
    }
}
