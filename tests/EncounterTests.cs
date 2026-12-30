using System;
using System.IO;
using Orphans;

internal static class EncounterTests
{
    // Tab goes players, Granny, Grandpa and round; the right button goes back.
    static void Watching()
    {
        const int granny = WatchCycle.Granny, him = WatchCycle.Grandpa;
        static int Bits(params int[] slots) { int open = 0; foreach (int s in slots) open |= 1 << s; return open; }
        void Round(int open, params int[] order)
        {
            int at = -1;
            for (int n = 0; n <= order.Length; n++)
                if ((at = WatchCycle.Next(at, 1, open)) != order[n % order.Length]) throw new Exception("Watching forward " + open + " " + at);
            at = -1;
            for (int n = 0; n <= order.Length; n++)
                if ((at = WatchCycle.Next(at, -1, open)) != order[^(n % order.Length + 1)]) throw new Exception("Watching back " + open + " " + at);
        }
        Round(Bits(0, 3, granny, him), 0, 3, granny, him);
        Round(Bits(0, 3, him), 0, 3, him);
        Round(Bits(0, 3, granny), 0, 3, granny);
        Round(Bits(granny, him), granny, him);
        Round(Bits(11, him), 11, him);
        Round(Bits(him), him);
        Round(Bits(5), 5);
        if (WatchCycle.Next(-1, 1, 0) != -1 || WatchCycle.Next(him, -1, 0) != -1 || WatchCycle.Next(3, 1, 0) != -1)
            throw new Exception("Watching nobody");
        // He is gone while somebody looks through his eyes.
        if (WatchCycle.Next(him, 1, Bits(2, granny)) != 2 || WatchCycle.Next(him, -1, Bits(2, granny)) != granny)
            throw new Exception("Watching after he left");
        Console.WriteLine("PASS a spectator cycles players, Granny and Grandpa both ways");
    }

    public static void Run()
    {
        foreach (bool limp in new[]{false,true})
        foreach (bool encounter in new[]{false,true})
        for (byte code=1;code<=160;code++)
        {
            var setup=Frame.Parse((Frame.Empty with {Setup=code,Preview=code,Limping=limp,BenOE=encounter}).Pack());
            if (setup.Preview!=code || setup.Setup!=code || setup.Limping!=limp || setup.BenOE!=encounter)
                throw new InvalidDataException("Shared controls drift");
        }
        Console.WriteLine("PASS Limping, locks, intro and ben OE across 640 setup combinations");
        WalkTests();
        HuntTests();

        var f = Frame.Empty with { Stage=Phase.Play, Active=2049, Capacity=12, BenOE=true, NoSewerSpider=true };
        f.Players[11] = new Pose(1,2,3,0,1) { FieldOfView=65, Held=1UL<<17 };
        f = Frame.Parse(f.Pack());
        if (!f.BenOE || !f.NoSewerSpider || !CoopState.EncounterTarget(f,11) ||
            CoopState.EncounterTarget(f,0) || CoopState.EncounterTarget(f,12) ||
            CoopState.EncounterTarget(f with { Stage=Phase.Loading },11) ||
            CoopState.EncounterTarget(f with { BenOE=false },11) ||
            CoopState.EncounterTarget(f with { Car=default(CarState).Board(11,0) },11) ||
            CoopState.EncounterTarget(f with { Out=2048 },11) ||
            CoopState.EncounterTarget(f with { Escaped=2048 },11))
            throw new Exception("Encounter setting or target");
        // An empty hand, a lantern or a flashlight never attracts ben OE.
        foreach (ulong light in new[]{0UL,HandState.HandLamp,HandState.HandTorch,HandState.LeftItems,HandState.HandExtras})
        {
            var empty = f with { Players=(Pose[])f.Players.Clone() };
            empty.Players[11] = f.Players[11] with { Held=light };
            if (CoopState.EncounterTarget(empty,11)) throw new Exception("Empty hand chosen");
        }
        Console.WriteLine("PASS ben OE ignores empty hands and hand lights");

        // The recording belongs to the falling item, once, on every computer.
        var fall = new DropWatch();
        fall.Hit(7,true,100);
        if (fall.Dropped(true,100.1f) || !fall.Dropped(false,100.3f) || fall.Dropped(false,100.4f)) throw new Exception("Drop recording");
        fall.Hit(7,false,200);
        if (fall.Dropped(false,200.1f)) throw new Exception("Recording without an item");
        fall.Hit(7,true,300);
        if (fall.Dropped(true,300.5f) || fall.Dropped(false,303)) throw new Exception("Late recording");
        Console.WriteLine("PASS ben OE recording plays only when the item falls");

        if (!CoopState.Touches(1.2f,-.25f,0) || !CoopState.Touches(0,1.95f,-1.2f) ||
            CoopState.Touches(.9f,1,.9f) || CoopState.Touches(1.201f,0,0) ||
            CoopState.Touches(0,-.251f,0) || CoopState.Touches(0,1.951f,0) ||
            !CoopState.Touches(1.45f,0,0,true) || CoopState.Touches(1.55f,0,0,true) ||
            CoopState.Touches(float.NaN,0,0) || CoopState.Touches(0,float.NaN,0))
            throw new Exception("Contact range");
        if (!CoopState.InSwing(0,1.95f,3.19f) || CoopState.InSwing(3.2f,0,0) ||
            CoopState.InSwing(0,1.951f,0) || CoopState.InSwing(0,-.251f,0))
            throw new Exception("Hammer follow-through");
        Console.WriteLine("PASS ben OE contact and hammer reach on the same floor");

        // Places are spread over the floors: one per five steps, floors kept apart.
        var spread = new PatrolSpread();
        if (!spread.Add(0,13.3f,0) || spread.Add(3,13.3f,3) || !spread.Add(3.6f,13.3f,3.6f) || !spread.Add(0,20.1f,0) ||
            spread.Add(0,14.5f,0) || !spread.Add(-5,13.3f,0) || spread.Count!=4) throw new Exception("Patrol spread");
        Console.WriteLine("PASS ben OE patrol places cover each floor");

        // Granny rattles a locked room door for two seconds and breaks it after four.
        if (CoopState.AtDoor("innerdoorClosed",0)!=DoorWork.Open || CoopState.AtDoor("smalldoorClosed",0)!=DoorWork.Open ||
            CoopState.AtDoor("innerdoorLocked",0)!=DoorWork.Rattle || CoopState.AtDoor("innerdoorLocked",2)!=DoorWork.Rattle ||
            CoopState.AtDoor("innerdoorLocked",2.1f)!=DoorWork.Wait || CoopState.AtDoor("innerdoorLocked",3.9f)!=DoorWork.Wait ||
            CoopState.AtDoor("innerdoorLocked",4)!=DoorWork.Open) throw new Exception("Door forcing");
        // The locks that stop her stop him too, however long he waits.
        foreach (var held in new[] { "steeldoorLocked","smalldoorLocked","bastudoorLocked","prisondoorlocked" })
            if (CoopState.AtDoor(held,60)!=DoorWork.Shut) throw new Exception("Forced " + held);
        if (CoopState.AtDoor("innerdoorOpen",9)!=DoorWork.None || CoopState.AtDoor("Untagged",9)!=DoorWork.None) throw new Exception("Open door");
        Console.WriteLine("PASS ben OE forces locked doors the way Granny does");

        // A bed, coffin or car has its own camera. Under a table the player is still there.
        var bed=new Pose(3,21,4,90,1|2|8|Pose.Elsewhere);
        var table=new Pose(3,21,4,90,1|2|4|8);
        using (var posture=new MemoryStream())
        {
            var writer=new BinaryWriter(posture);
            bed.Write(writer); table.Write(writer); (bed with { Flags=64 }).Write(writer);
            posture.Position=0;
            var wireReader=new BinaryReader(posture);
            if (Pose.Read(wireReader)!=bed || Pose.Read(wireReader)!=table || !bed.Lying || bed.Crawling || !bed.Away ||
                table.Lying || !table.Crawling || table.Away) throw new Exception("Hiding posture");
            try { Pose.Read(wireReader); throw new Exception("Unknown posture accepted"); } catch (InvalidDataException) { }
        }
        Console.WriteLine("PASS lying in a bed and crawling under a table are told apart");

        if (!CoopState.MaySettle(4,5,6,-19,6) || CoopState.MaySettle(5.1f,5,0,0,0) || CoopState.MaySettle(1,5,8,0,8) ||
            CoopState.MaySettle(1,5,0,4,0)) throw new Exception("Dropped item travel");
        Console.WriteLine("PASS a dropped item can fall and roll but not be walked away");
        if (CoopState.Within(120.5f,120)!=120 || CoopState.Within(-900,160)!=-160 || CoopState.Within(3.5f,160)!=3.5f ||
            CoopState.Within(float.NaN,120)!=0 || CoopState.Within(float.PositiveInfinity,120)!=120) throw new Exception("Sent position range");
        Console.WriteLine("PASS a position outside the house is never sent");
        f.Players[11]=f.Players[11] with { Flags=3 };
        if (CoopState.EncounterTarget(f,11)) throw new Exception("Hidden target");
        f.Players[11]=f.Players[11] with { Flags=1, LightFlags=8 };
        if (CoopState.EncounterTarget(f,11)) throw new Exception("Hit target");
        if (!CoopState.WithinStrike(1,.9f,1) || CoopState.WithinStrike(1.2f,1,1.3f) ||
            CoopState.WithinStrike(0,3,0) || CoopState.WithinStrike(0,-2,0) ||
            CoopState.WithinStrike(float.NaN,0,0)) throw new Exception("Strike reach");
        Console.WriteLine("PASS ben OE reach, vertical separation and invalid coordinates");
        var msg = new Change(Op.BenOE, 1u<<24 | 1, new Pose(-11,22,15,305,11));
        using var wire = new MemoryStream();
        msg.Write(new BinaryWriter(wire));
        var walk = new Change(Op.Actor,34,new Pose(4,12,3,180,1){Prompt=348,LightFlags=2,LampPower=88});
        walk.Write(new BinaryWriter(wire));
        wire.Position=0;
        using var reader = new BinaryReader(wire);
        if (Change.Read(reader)!=msg || Change.Read(reader)!=walk) throw new Exception("Encounter packet");
        Console.WriteLine("PASS ben OE settings, target eligibility and late join packet");

        using var br = new BinaryReader(typeof(EncounterTests).Assembly.GetManifestResourceStream("Orphans.BenOE"));
        if (br.ReadUInt32()!=0x3130454f) throw new InvalidDataException();
        int parts=br.ReadByte(), joints=0, dyes=0;
        for (int j=0;j<parts;j++)
        {
            int joint=br.ReadByte(), dye=br.ReadByte();
            if (joint>8 || dye>7) throw new InvalidDataException();
            joints |= 1<<joint;
            dyes |= 1<<dye;
            int vertices=br.ReadUInt16(), triangles=br.ReadUInt16();
            if (vertices<3 || triangles<1) throw new InvalidDataException();
            for (int n=0;n<vertices*3;n++)
                if (!(Math.Abs(br.ReadSingle())<3)) throw new InvalidDataException();
            for (int n=0;n<triangles*3;n++)
                if (br.ReadUInt16()>=vertices) throw new InvalidDataException();
        }
        if (parts!=22 || joints!=511 || dyes!=255 || br.BaseStream.Position!=br.BaseStream.Length) throw new InvalidDataException();
        Console.WriteLine("PASS ben OE model parts, indices and materials");

        using var label = typeof(EncounterTests).Assembly.GetManifestResourceStream("Orphans.BenOE.label");
        if (label?.Length != 384 * 128) throw new InvalidDataException("Options label size");
        var alpha = new byte[label.Length];
        label.ReadExactly(alpha);
        if (!Array.Exists(alpha, a => a == 255) || !Array.Exists(alpha, a => a == 0))
            throw new InvalidDataException("Options label is blank or opaque");
        Console.WriteLine("PASS ben OE checkbox label size, ink and transparency");

        foreach (var word in new[] { "Grandpa", "GrandpaWits" })
        using (var his = typeof(EncounterTests).Assembly.GetManifestResourceStream($"Orphans.{word}.label"))
        {
            if (his?.Length != 768 * 128) throw new InvalidDataException("Grandpa label size");
            var ink = new byte[his.Length];
            his.ReadExactly(ink);
            if (!Array.Exists(ink, a => a == 255) || !Array.Exists(ink, a => a == 0))
                throw new InvalidDataException("Grandpa label is blank or opaque");
            // Ink on a side edge means a letter was cut off.
            for (int y = 0; y < 128; y++)
                if (ink[y * 768] != 0 || ink[y * 768 + 767] != 0) throw new InvalidDataException("Grandpa label is cut off");
        }
        Console.WriteLine("PASS Grandpa checkbox label size, ink and margins");
        Watching();

        using var effect = typeof(EncounterTests).Assembly.GetManifestResourceStream("Orphans.BenOE.wav");
        var recording = EncounterAudio.Read(effect);
        if (recording.hz != 48000 || recording.samples.Length < 90000 || recording.samples.Length > 92000 ||
            !Array.Exists(recording.samples, s => Math.Abs(s)>.1f)) throw new InvalidDataException();
        Console.WriteLine("PASS embedded ben OE recording");
        using var audio = new MemoryStream();
        using var w = new BinaryWriter(audio);
        w.Write(0x46464952); w.Write(40); w.Write(0x45564157); w.Write(0x20746d66); w.Write(16);
        w.Write((ushort)1); w.Write((ushort)2); w.Write(24000); w.Write(96000); w.Write((ushort)4);
        w.Write((ushort)16); w.Write(0x61746164); w.Write(4); w.Write((short)32767); w.Write((short)-32767);
        audio.Position=0;
        var (samples,hz) = EncounterAudio.Read(audio);
        if (hz!=24000 || samples.Length!=1 || samples[0]!=0) throw new InvalidDataException();
        foreach (var offset in new[]{0,4,8,12,16,20,22,24,28,32,34,36,40})
        {
            var copy=audio.ToArray();
            copy[offset]=255;
            try { EncounterAudio.Read(new MemoryStream(copy)); throw new Exception("Invalid WAV accepted"); }
            catch (InvalidDataException) { }
        }
        Console.WriteLine("PASS recording format, stereo downmix and malformed WAV rejection");
    }

    static void HuntTests()
    {
        const float dt = .02f;
        static void Is(bool right, string what) { if (!right) throw new Exception("ben OE's chase: " + what); }
        static BenHunt Awake() { var h = new BenHunt(); h.Tick(BenHunt.FirstRest + .1f); return h; }
        (bool, float, float, float) At(float x, float y = 1, bool fair = true) => (fair, x, y, 0);

        var early = new BenHunt();
        Is(!early.Look(1, _ => At(2), _ => 2), "starts with the day");
        early.Tick(BenHunt.FirstRest - .1f);
        Is(!early.Look(1, _ => At(2), _ => 2), "starts too soon");
        early.Tick(.2f);
        Is(early.Look(1, _ => At(2), _ => 2) && early.Target == 0, "never starts");

        Is(!Awake().Look(12, _ => At(2, 1, false), _ => 2), "after an empty hand");
        Is(!Awake().Look(12, _ => At(8.1f), _ => 8.1f), "from too far away");
        Is(!Awake().Look(12, _ => At(2, 5), _ => 6), "through the ceiling");
        Is(!Awake().Look(12, _ => At(2), _ => 20), "round the whole house");
        Is(!Awake().Look(12, _ => At(2), _ => -1), "through a steel door");
        var pick = Awake();
        Is(pick.Look(12, i => At(i == 11 ? 6 : 3, 1, i is 4 or 11), i => i == 4 ? 12 : 6) && pick.Target == 11, "not the shortest walk");
        Is(!pick.Look(12, _ => At(1), _ => 1) && pick.Target == 11, "changes over to somebody nearer");

        // A player runs six metres a second and has the lead he notices them at. He gets everybody in the end.
        foreach (float lead in new[] { 2f, 5f, 7.9f })
        {
            var hunt = Awake();
            Is(hunt.Look(1, _ => At(lead), _ => lead), "ignores somebody near");
            float gap = lead, time = 0;
            while (!CoopState.Touches(gap, 1, 0, true))
            {
                gap += (6 - BenHunt.Running) * dt;
                time += dt;
                Is(hunt.Keep(true, gap, 1, 0, true, dt) && time < 5, "gives up on a runner with a lead of " + lead);
            }
            // He runs on through the swing, so the hammer lands where the player is by then.
            gap += (6 - BenHunt.Running) * .28f;
            Is(CoopState.InSwing(gap, 1, 0), "swings at nothing");
            hunt.Struck();
            Is(!hunt.Chasing, "goes on after the blow");
            hunt.Tick(BenHunt.Rest - .1f);
            Is(!hunt.Look(1, _ => At(1), _ => 1), "strikes again at once");
            hunt.Tick(.2f);
            Is(hunt.Look(1, _ => At(1), _ => 1), "rests for good");
        }
        // However long it takes, he does not tire.
        var steady = Awake();
        steady.Look(1, _ => At(5), _ => 5);
        for (float t = 0; t < 120; t += dt) Is(steady.Keep(true, 6, 1, 0, true, dt), "tires");
        Is(!steady.Keep(true, 31, 1, 0, true, dt) && !steady.Chasing, "follows out of sight");

        var gone = Awake();
        gone.Look(1, _ => At(5), _ => 5);
        Is(!gone.Keep(false, 5, 1, 0, true, dt) && !gone.Chasing && gone.Ready, "after a dropped item");

        var door = Awake();
        door.Look(1, _ => At(5), _ => 5);
        for (float t = 0; t < BenHunt.Patience - .1f; t += dt) Is(door.Keep(true, 5, 1, 0, false, dt), "impatient at a door");
        Is(door.Keep(true, 5, 1, 0, true, dt), "an opened door");
        float waited = 0;
        while (door.Keep(true, 5, 1, 0, false, dt)) Is((waited += dt) < BenHunt.Patience + .1f, "stands at a closed door for ever");
        Is(!door.Ready, "back at the closed door at once");
        door.Tick(BenHunt.Sulk + .1f);
        Is(door.Ready, "sulks for good");

        var table = Awake();
        table.Look(1, _ => At(2), _ => 2);
        Is(!table.Stuck(true, .2f) && !table.Stuck(false, .2f) && !table.Stuck(true, .2f) && table.Stuck(true, .2f), "somebody on a table");
        // On the way to one he may bump into another. Losing that other is not the end of the chase.
        var busy = Awake();
        Is(busy.Swing(3, true, true) == Blow.Lands && busy.Swing(3, true, false) == Blow.Ends && busy.Swing(3, false, false) == Blow.Ends, "a swing in passing");
        busy.Look(4, i => At(5, 1, i == 1), _ => 5);
        Is(busy.Swing(1, true, true) == Blow.Lands && busy.Swing(3, true, true) == Blow.Lands, "a hit in a chase");
        Is(busy.Swing(1, true, false) == Blow.Misses && busy.Swing(3, true, false) == Blow.Misses, "a miss ends the chase");
        Is(busy.Swing(3, false, false) == Blow.Misses, "somebody in the way ends the chase");
        Is(busy.Swing(1, false, false) == Blow.Ends, "after somebody who is gone");
        Console.WriteLine("PASS ben OE runs down whoever carries an item near him, strikes once and rests like the little Santa");
    }

    static void WalkTests()
    {
        var places = new (float X,float Y,float Z)[17];
        for (int i=0;i<places.Length;i++) places[i] = (6*i,0,0);
        string Tour(int seed,int closed)
        {
            var chance = new Random(seed);
            var walk = new HouseWalk(places);
            var from = (X:-6f,Y:0f,Z:0f);
            string path = "";
            int previous = -1, turns = 0, direction = 0;
            for (int round=0;round<20;round++)
            {
                var seen = new bool[places.Length];
                for (int n=0;n<places.Length-(closed<0?0:1);n++)
                {
                    int calls = 0;
                    int place = walk.Next(chance,from,i=>{ calls++; return i!=closed ? 1 : -1; });
                    if (place<0 || place==closed || place==previous || seen[place] || calls>(closed<0?3:5))
                        throw new Exception("Walk repeats, stalls or checks too many paths");
                    int step = Math.Sign(place-previous);
                    if (step!=direction) turns++;
                    direction = step;
                    from = places[place];
                    walk.Pass(from.X,from.Y,from.Z);
                    seen[previous=place] = true;
                    if (round==0) path += place+" ";
                }
            }
            if (turns<40) throw new Exception("Walk keeps the same direction");
            return path;
        }
        if (Tour(5,-1)==Tour(93,-1)) throw new Exception("Fixed walk order");
        Tour(5,4);
        Console.WriteLine("PASS ben OE visits every open place each round and changes direction and order");

        var random = new Random(6);
        var small = places[..3];
        var route = new HouseWalk(small);
        route.Pass(0,0,0);
        if (route.Next(random,small[0],i=>i!=1 ? 1 : -1)!=2) throw new Exception("Closed room");
        route.Pass(12,0,0);
        if (route.Next(random,small[2],_=>1)!=1) throw new Exception("Reopened room");
        var passed = new HouseWalk(small);
        passed.Pass(1.5f,2,2);
        passed.Pass(6,-2.01f,0);
        passed.Pass(12,0,2.51f);
        if (passed.Next(random,small[0],_=>1)!=1) throw new Exception("Passing distance");
        passed.Skip(1);
        if (passed.Next(random,small[0],_=>1)!=2) throw new Exception("Stalled destination retried");
        passed.Pass(12,0,0);
        if (passed.Next(random,small[2],_=>1)!=1) throw new Exception("Stalled destination lost");
        var levels = new HouseWalk(new[] { (1f,3f,0f), (5f,0f,0f), (4f,0f,4f) });
        if (levels.Next(random,default,_=>1)!=1) throw new Exception("Floor distance");
        Console.WriteLine("PASS ben OE counts nearby rooms, retries skipped and reopened rooms and prefers short walks");

        // The room behind the wall is close and still a long walk.
        var wall = new HouseWalk(new[] { (0f,0f,0f), (4f,0f,0f), (9f,0f,0f) });
        wall.Pass(0,0,0);
        if (wall.Next(random,default,i=>i==1 ? 40 : 9)!=2) throw new Exception("Walks around the wall first");
        // A big floor, 144 places. Wandering off to the far end every time takes him all night.
        var floor = new (float X,float Y,float Z)[144];
        for (int i=0;i<floor.Length;i++) floor[i] = (i%12*4,0,i/12*4);
        float walked = 0;
        for (int seed=0;seed<20;seed++)
        {
            var wide = new HouseWalk(floor);
            var chance = new Random(seed);
            var at = floor[0];
            wide.Pass(at.X,at.Y,at.Z);
            for (int n=1;n<floor.Length;n++)
            {
                var to = floor[wide.Next(chance,at,_=>1)];
                walked += MathF.Sqrt((to.X-at.X)*(to.X-at.X)+(to.Z-at.Z)*(to.Z-at.Z));
                wide.Pass((at=to).X,to.Y,to.Z);
            }
        }
        walked /= 20*143;
        if (walked is <6 or >12.5f) throw new Exception($"Walks {walked} between two places");
        Console.WriteLine($"PASS ben OE takes near rooms first, {walked:0.0} m between two places");

        if (new HouseWalk(places[..0]).Next(random,default,_=>1)!=-1) throw new Exception("Empty house");
        var one = new HouseWalk(places[..1]);
        one.Pass(0,0,0);
        if (one.Next(random,default,_=>1)!=0 || one.Next(random,default,_=>-1)!=-1)
            throw new Exception("Single room");
        var blocked = new HouseWalk(places);
        for (int n=0;n<10;n++)
        {
            int calls = 0;
            if (blocked.Next(random,default,_=>{ calls++; return -1; })!=-1 || calls>5)
                throw new Exception("Closed house path budget");
        }
        for (int n=0;n<12;n++)
        {
            int calls = 0;
            int next = blocked.Next(random,default,i=>{ calls++; return i==9 ? 1 : -1; });
            if (calls>5) throw new Exception("Sparse house path budget");
            if (next==9) break;
            if (n==11) throw new Exception("Only open room never found");
        }
        // Looking for an open room among closed ones takes several calls. Only a whole round without
        // one is a reason to stand still.
        var search = new HouseWalk(places);
        int waits = 0, calm = 0;
        for (int n=0;n<places.Length/5+1;n++)
        {
            if (search.Next(random,default,_=>-1)>=0) throw new Exception("Closed house");
            if (search.Searching) waits++; else calm++;
        }
        if (waits==0 || calm!=1) throw new Exception($"Search ends {calm} times in one round");
        Console.WriteLine("PASS empty, single and blocked houses and bounded path checks");
    }
}
