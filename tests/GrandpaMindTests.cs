using System;
using System.Numerics;
using Orphans;

internal static class GrandpaMindTests
{
    const float Step = .05f;
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    // A mind with its own clock.
    sealed class Run
    {
        public readonly GrandpaMind Mind;
        public float Now;
        public GrandpaAct Acts;
        public Run(int difficulty = 0, int seed = 7, bool clever = false) => Mind = new GrandpaMind(difficulty, new Random(seed), clever);
        public Run(bool clever) => Mind = new GrandpaMind(0, new Random(7), clever);
        public void For(float time, GrandpaSense sense)
        {
            Acts = GrandpaAct.None;
            for (float end = Now + time; Now < end - 1e-4f; Now += Step) Acts |= Mind.Think(Now, Step, sense);
        }
        public float Until(Func<bool> done, GrandpaSense sense, float limit = 200)
        {
            float from = Now;
            Acts = GrandpaAct.None;
            while (!done())
            {
                Check(Now - from < limit, "It never came: " + Mind.Motion + " " + Mind.Goal);
                Acts |= Mind.Think(Now, Step, sense);
                Now += Step;
            }
            return Now - from;
        }
    }

    static GrandpaSense Nothing => new() { Distance = float.PositiveInfinity, RifleDistance = float.PositiveInfinity };
    static GrandpaSense See(float distance) => Nothing with { Target = true, Seen = true, Clear = true, Distance = distance };
    static bool Near(float a, float b) => MathF.Abs(a - b) < .12f;

    static void Numbers()
    {
        Check(Near(GrandpaMind.ChaseSpeed(0), 3.8f * .92f) && Near(GrandpaMind.ChaseSpeed(1), 2.3f) && GrandpaMind.ChaseSpeed(3) > 7.8f, "Chase speed");
        Check(GrandpaMind.Memory(0) == 8 && GrandpaMind.Memory(1) == 6 && GrandpaMind.Memory(2) == 10 && GrandpaMind.Memory(3) == 12, "Memory");
        Check(GrandpaMind.AimTime(0) == 1.05f && GrandpaMind.AimTime(3) == .6f && GrandpaMind.AimTurn(1) == 65 && GrandpaMind.AimTurn(2) == 105, "Aim");
        Check(GrandpaMind.AwayTime(0, GrandpaHurt.Gun) == 60 && GrandpaMind.AwayTime(1, GrandpaHurt.Blast) == 120 && GrandpaMind.AwayTime(1, GrandpaHurt.Car) == 90 && GrandpaMind.AwayTime(3, GrandpaHurt.Gun) == 15 &&
            GrandpaMind.AwayTime(0, GrandpaHurt.Arrow) == 30 && GrandpaMind.AwayTime(2, GrandpaHurt.Arrow) == 0 && GrandpaMind.LieTime(3) == 15, "Time away");
        Console.WriteLine("PASS grandpa's numbers by difficulty");
    }

    static void Aiming()
    {
        Check(GrandpaMind.HitChance(8, 0) > .95f, "Standing close is nearly certain");
        Trail();
        // Easy, Normal, Hard, Extreme: a better shot each time.
        int[] rising = { 1, 0, 2, 3 };
        for (int i = 1; i < rising.Length; i++)
        {
            int less = rising[i - 1], more = rising[i];
            Check(GrandpaMind.Accuracy(more) > GrandpaMind.Accuracy(less) &&
                GrandpaMind.ChaseSpeed(more) > GrandpaMind.ChaseSpeed(less) && GrandpaMind.AimTime(more) < GrandpaMind.AimTime(less) &&
                GrandpaMind.Rest(more) < GrandpaMind.Rest(less) && GrandpaMind.Memory(more) > GrandpaMind.Memory(less), "Difficulty out of order at " + more);
        }
        Check(GrandpaMind.Accuracy(3) == 1 && GrandpaMind.Accuracy(1) > .5f, "Limits of his skill");
        Check(Near(GrandpaMind.HitChance(14, 6), .35f), "Running across far away: " + GrandpaMind.HitChance(14, 6));
        Check(GrandpaMind.HitChance(18, 0) == 0 && GrandpaMind.HitChance(float.NaN, 0) == 0, "Out of range");
        Check(GrandpaMind.ShotHits(0, 6, true, 8, 0) && !GrandpaMind.ShotHits(0, 8, true, 8, 0) && !GrandpaMind.ShotHits(0, 0, false, 8, 0) &&
            !GrandpaMind.ShotHits(0, 0, true, 19, 0) && !GrandpaMind.ShotHits(.99f, 0, true, 8, 0), "What a shot needs");
        var ahead = Vector3.UnitZ;
        Check(GrandpaMind.Reaches(GrandpaHand.Bar, ahead, new(0, 1, 3.8f)) && !GrandpaMind.Reaches(GrandpaHand.Empty, ahead, new(0, 1, 3.8f)) && GrandpaMind.StrikeFrom(GrandpaHand.Bar) >= 3.5f, "Reach");
        Check(!GrandpaMind.Reaches(GrandpaHand.Bar, ahead, new(3, 0, 1)) && !GrandpaMind.Reaches(GrandpaHand.Bar, ahead, new(0, 6, 1)) &&
            GrandpaMind.Reaches(GrandpaHand.Bar, ahead, new(2, 0, 1.6f)), "Beside him or a floor up");
        Check(GrandpaMind.InSight(default, ahead, new(20, 0, .1f)) && !GrandpaMind.InSight(default, ahead, new(0, 0, -5)) &&
            !GrandpaMind.InSight(default, ahead, new(0, 0, 24)), "His eyes");
        Check(GrandpaMind.Appeal(100, true) > GrandpaMind.Appeal(100, false) && GrandpaMind.Appeal(50, true) < GrandpaMind.Appeal(100, false), "Granny's prey");
        Vector3[] places = { new(0, 0, 0), new(10, 0, 0), new(30, 0, 0), new(20, 0, 0) };
        Check(GrandpaMind.Farthest(places, new Vector3[] { new(1, 0, 0), new(31, 0, 0) }) == 3 &&
            GrandpaMind.Farthest(places, Array.Empty<Vector3>()) == 0 && GrandpaMind.Farthest(Array.Empty<Vector3>(), places) == -1, "Start place");
        Console.WriteLine("PASS grandpa's sight, aim and reach");
    }

    static void Rounds()
    {
        var run = new Run();
        run.For(Step, Nothing);
        Check(run.Acts == GrandpaAct.NewPoint && run.Mind.Goal == GrandpaGoal.Wander && run.Mind.Speed == 2, "Sets out");
        run.For(5, Nothing);
        Check(run.Acts == GrandpaAct.None, "Changes his mind on the way");
        run.For(Step, Nothing with { Arrived = true });
        float stood = run.Until(() => run.Mind.Goal == GrandpaGoal.Wander, Nothing);
        Check(Near(stood, GrandpaMind.Stand) && (run.Acts & GrandpaAct.NewPoint) != 0, "Stands " + stood);
        float walked = run.Until(() => (run.Acts & GrandpaAct.NewPoint) != 0, Nothing);
        Check(Near(walked, GrandpaMind.GiveUp), "Gives up after " + walked);
        run.For(Step, Nothing with { Failed = true });
        Check(run.Acts == GrandpaAct.NewPoint, "No way there");

        Console.WriteLine("PASS grandpa's round");
    }

    // On his round he sets a bear trap now and then where he stands.
    static void Trapping()
    {
        var laid = new int[4];
        for (int d = 0; d < 4; d++)
            for (int seed = 0; seed < 400; seed++)
            {
                var run = new Run(d, seed);
                run.For(Step, Nothing);
                run.For(Step, Nothing with { Arrived = true });
                run.For(GrandpaMind.Stand - .5f, Nothing with { TrapFree = true });
                if (run.Mind.Motion == GrandpaMotion.Roam && run.Acts == GrandpaAct.None) continue;
                laid[d]++;
            }
        Check(laid[1] > 40 && laid[1] < laid[0] && laid[0] < laid[2] && laid[2] < laid[3] && laid[3] < 280, "How often: " + string.Join(" ", laid));

        for (int seed = 0; seed < 200; seed++)
        {
            var run = new Run(3, seed);
            run.For(Step, Nothing);
            run.For(Step, Nothing with { Arrived = true });
            run.For(GrandpaMind.Stand - .5f, Nothing);
            Check(run.Mind.Motion == GrandpaMotion.Roam && run.Acts == GrandpaAct.None, "No room for a trap");
        }

        var one = new Run(3);
        for (int seed = 0; one.Mind.Motion != GrandpaMotion.Take; seed++)
        {
            one = new Run(3, seed);
            one.For(Step, Nothing);
            one.For(Step, Nothing with { Arrived = true });
            for (float t = 0; t < 5 && one.Mind.Motion != GrandpaMotion.Take; t += Step) one.For(Step, Nothing with { TrapFree = true });
        }
        float bent = one.Until(() => one.Acts != GrandpaAct.None, Nothing with { TrapFree = true });
        Check(one.Acts == GrandpaAct.Trap && Near(bent, GrandpaMind.Taking), "Lays it after " + bent + " " + one.Acts);
        one.Mind.Laid();
        Check(one.Mind.Motion == GrandpaMotion.Roam && one.Mind.Hand == GrandpaHand.Rifle, "Goes on afterwards");
        one.For(Step, Nothing with { TrapFree = true });
        Check(one.Acts == GrandpaAct.NewPoint, "To another place");

        // Bending down for his rifle afterwards is about the rifle again.
        one.Mind.Returned(GrandpaHand.Bar);
        var near = Nothing with { RifleDown = true, RifleFound = true, RifleDistance = 1 };
        one.For(Step, near);
        one.Until(() => one.Acts != GrandpaAct.None, near);
        Check(one.Acts == GrandpaAct.Take, "The rifle, not a trap");
        Console.WriteLine("PASS grandpa lays bear traps on his round");
    }

    static void Shooting()
    {
        var run = new Run();
        run.For(Step, See(20));
        Check(run.Mind.Motion == GrandpaMotion.Chase && run.Mind.Goal == GrandpaGoal.Chase && run.Mind.Speed == GrandpaMind.ChaseSpeed(0) && run.Mind.Hunting, "Chase");
        var line = run.Mind.TakeLine();
        Check(line is >= GrandpaLine.See1 and <= GrandpaLine.See4 && run.Mind.TakeLine() == GrandpaLine.None, "Says he sees");
        run.For(Step, See(13) with { Clear = false });
        Check(run.Mind.Motion == GrandpaMotion.Chase, "No shot through a wall");
        run.For(Step, See(13));
        Check(run.Mind.Motion == GrandpaMotion.Aim && run.Mind.Goal == GrandpaGoal.Stay, "Stops to aim");
        run.For(.4f, See(13) with { Seen = false });
        Check(run.Mind.Motion == GrandpaMotion.Aim, "A blink does not end the aim");
        run.For(.15f, See(13) with { Seen = false });
        Check(run.Mind.Motion == GrandpaMotion.Chase && run.Acts == GrandpaAct.None, "Cover ends the aim");
        run.For(Step, See(13));
        float aimed = run.Until(() => run.Mind.Motion == GrandpaMotion.Fire, See(13));
        Check(Near(aimed, 1.05f) && run.Acts == GrandpaAct.Shoot, "Fires after " + aimed);
        float loaded = run.Until(() => run.Mind.Motion == GrandpaMotion.Chase, See(13));
        Check(Near(loaded, GrandpaMind.Reload) && run.Mind.Goal == GrandpaGoal.Stay, "Reloads " + loaded);
        run.For(Step, See(13));
        Check(run.Mind.Goal == GrandpaGoal.Chase && run.Mind.Speed == GrandpaMind.Patrol, "Walks while he cannot aim");
        float again = run.Until(() => run.Mind.Motion == GrandpaMotion.Aim, See(13));
        Check(Near(again + loaded, GrandpaMind.BetweenShots), "Aims again after " + (again + loaded));
        Console.WriteLine("PASS grandpa aims, fires and reloads");
    }

    static void Losing()
    {
        var run = new Run(1);
        run.For(1, See(20));
        var gone = Nothing with { Target = true, Distance = 20 };
        // As long as Granny he knows where they are, round every corner. Then he goes to where he saw them last.
        float knew = run.Until(() => run.Mind.Goal != GrandpaGoal.Chase, gone);
        Check(Near(knew, GrandpaMind.Memory(1)) && !run.Mind.Knows && run.Mind.Goal == GrandpaGoal.LastSeen && run.Mind.Motion == GrandpaMotion.Chase, "Knew for " + knew);
        float chased = run.Until(() => run.Mind.Motion == GrandpaMotion.Search, gone);
        Check(Near(chased, 8), "Kept it up " + chased);
        run = new Run(1);
        run.For(1, See(20));
        Check(run.Mind.Knows, "Does not know whom he is after");
        run.For(Step, Nothing);
        Check(!run.Mind.Knows && run.Mind.Goal == GrandpaGoal.LastSeen, "Knows where somebody hides");
        run.Mind.Resume();
        Check(run.Mind.Knows && run.Mind.Speed == GrandpaMind.ChaseSpeed(1), "Lets him go behind the tunnel");
        run.Mind.Struck(run.Now, GrandpaHurt.Gun);
        run.Mind.Resume();
        Check(run.Mind.Motion == GrandpaMotion.Down, "Runs on while he lies there");
        // The clever one keeps after them for longer. Out of a tunnel too late he does not know where they are, but he
        // runs to where they ran, and looks round there.
        run = new Run(1, clever: true);
        run.For(1, See(20));
        knew = run.Until(() => run.Mind.Goal != GrandpaGoal.Chase, gone);
        Check(Near(knew, GrandpaWits.Memory(1)) && run.Mind.Goal == GrandpaGoal.LastSeen, "The clever one knew for " + knew);
        run = new Run(1, clever: true);
        run.Mind.Resume(true);
        Check(run.Mind.Motion == GrandpaMotion.Chase && run.Mind.Goal == GrandpaGoal.LastSeen && !run.Mind.Knows, "Turns back at the end of the tunnel");
        run.For(1, gone);
        Check(run.Mind.Goal == GrandpaGoal.LastSeen && !run.Mind.Knows, "Knows where somebody is who is long gone");
        run.For(Step * 2, gone with { Arrived = true });
        Check(run.Mind.Motion == GrandpaMotion.Search, "Does not look round where they ran");

        run = new Run();
        run.For(1, See(20));
        run.For(2, Nothing);
        run.For(Step, Nothing with { Arrived = true });
        Check(run.Mind.Motion == GrandpaMotion.Search, "Searches on arrival");
        // With a bed close by he looks under it sooner or later.
        bool looked = false;
        for (int i = 0; i < 20 && !looked; i++)
        {
            run = new Run(0, 50 + i);
            run.For(1, See(20));
            run.For(2, Nothing with { BedNear = true });
            run.For(Step, Nothing with { Arrived = true, BedNear = true });
            run.Until(() => run.Mind.Motion != GrandpaMotion.Search, Nothing with { BedNear = true });
            looked = run.Mind.Goal == GrandpaGoal.Bed;
            if (!looked) continue;
            run.For(Step, Nothing with { Arrived = true });
            Check(run.Mind.Motion == GrandpaMotion.Bed, "Bends down");
            run.For(5, Nothing);
            Check(run.Acts.HasFlag(GrandpaAct.Peek) && run.Mind.Motion == GrandpaMotion.Roam, "Looks once and goes on");
        }
        Check(looked || Peeks(), "Never under a bed");
        Console.WriteLine("PASS grandpa loses somebody and searches");
    }

    static bool Peeks()
    {
        for (int seed = 0; seed < 40; seed++)
        {
            var mind = new GrandpaMind(0, new Random(seed));
            mind.Think(0, Step, See(20));
            for (float t = 0; t < 40; t += Step)
            {
                mind.Think(t, Step, Nothing with { BedNear = true, Arrived = mind.Goal == GrandpaGoal.LastSeen });
                if (mind.Goal == GrandpaGoal.Bed) return true;
            }
        }
        return false;
    }

    static void Hiding()
    {
        var run = new Run();
        run.For(1, See(5) with { Clear = false });
        run.Mind.SawHide();
        Check(run.Mind.Goal == GrandpaGoal.Nook, "Goes to the hiding place");
        run.For(1, Nothing);
        Check(run.Mind.Goal == GrandpaGoal.Nook, "Forgot it");
        run.For(Step, Nothing with { Arrived = true });
        Check(run.Acts == GrandpaAct.Drag && run.Mind.Motion == GrandpaMotion.Search, "Drags them out");
        float waited = run.Until(() => run.Mind.Motion == GrandpaMotion.Roam, Nothing);
        Check(Near(waited, GrandpaMind.Waiting), "Waits " + waited);
        Console.WriteLine("PASS grandpa at a hiding place");
    }

    // The clever one goes on looking where somebody may be hiding, and looks into it.
    static void Trail()
    {
        foreach (bool clever in new[] { false, true })
        {
            var run = new Run(clever);
            run.For(1, See(16));
            Check(run.Mind.Motion == GrandpaMotion.Chase, "No chase");
            int picks = 0, looks = 0;
            float hunting = 0;
            var lost = Nothing;
            for (float t = 0; t < 60 && (picks == 0 || run.Mind.Goal != GrandpaGoal.Wander); t += Step)
            {
                lost.Arrived = run.Mind.Goal is GrandpaGoal.LastSeen or GrandpaGoal.Hunch;
                run.For(Step, lost);
                if (run.Mind.Hunting) hunting += Step;
                if (run.Acts.HasFlag(GrandpaAct.Hunch)) { picks++; Check(run.Mind.Goal == GrandpaGoal.Hunch && !run.Mind.Hunting, "The music plays on while he searches"); }
                if (run.Acts.HasFlag(GrandpaAct.Look)) { looks++; Check(run.Mind.Motion == GrandpaMotion.Search, "Looks in passing"); }
                if (!clever && t > 30) break;
            }
            Check(clever ? picks == GrandpaWits.Places(0) && looks == picks : picks == 0 && looks == 0, $"Trail {clever}: {picks} places, {looks} looks");
        }
        // Seen again on the way: straight after them. No way there: on to the next one.
        var again = new Run(true);
        again.For(1, See(16));
        var gone = Nothing;
        gone.Arrived = true;
        again.Until(() => again.Mind.Goal == GrandpaGoal.Hunch, gone);
        again.For(Step, See(16));
        Check(again.Mind.Motion == GrandpaMotion.Chase && again.Mind.Goal == GrandpaGoal.Chase, "Searches on with somebody in sight");
        var shut = new Run(true);
        shut.For(1, See(16));
        shut.Until(() => shut.Mind.Goal == GrandpaGoal.Hunch, gone);
        // Mornings: away from the bed and from where he was, and not always the same place.
        var spots = new Vector3[] { new(0, 0, 0), new(20, 0, 0), new(40, 0, 0), new(60, 0, 0) };
        var avoid = new Vector3[] { new(1, 0, 0), new(42, 0, 0) };
        var chosen = new int[4];
        for (int i = 0; i < 200; i++) chosen[Morning.Place(spots, avoid, new Random(i))]++;
        Check(chosen[0] == 0 && chosen[2] == 0 && chosen[1] > 50 && chosen[3] > 50, "Mornings " + string.Join(" ", chosen));
        Check(Morning.Place(spots, spots, new Random(1)) >= 0 && Morning.Place(Array.Empty<Vector3>(), avoid, new Random(1)) == -1, "No place for the morning");
        var wakes = new Morning();
        Check(!wakes.Up(false, 1, 100) && wakes.Up(true, 1, .1f) && wakes.Up(false, 1, .1f), "The first day waits until somebody stands");
        wakes.Night();
        Check(!wakes.Up(false, 2, 20) && wakes.Up(false, 2, 7), "A later one does not wait for ever");
        var failed = Nothing;
        failed.Failed = true;
        shut.For(1, failed);
        Check(shut.Mind.Goal != GrandpaGoal.Hunch, "Stands before a place he cannot reach");
        Console.WriteLine("PASS clever Grandpa searches where somebody may hide");
    }

    static void Melee()
    {
        var run = new Run();
        run.Mind.Hand = GrandpaHand.Bar;
        run.For(Step, See(10));
        Check(run.Mind.Motion == GrandpaMotion.Chase && run.Mind.Speed == GrandpaMind.ChaseSpeed(0), "No aiming without a rifle");
        run.For(Step, See(3.4f) with { Off = 90 });
        Check(run.Mind.Motion == GrandpaMotion.Chase && run.Mind.Goal == GrandpaGoal.Stay && !run.Acts.HasFlag(GrandpaAct.Grasp), "Hits out behind his back");
        run.For(Step, See(3.4f) with { Clear = false });
        Check(run.Mind.Motion == GrandpaMotion.Chase && run.Mind.Goal == GrandpaGoal.Chase, "Hits the wall between them");
        run.For(Step, See(3.4f));
        Check(run.Mind.Motion == GrandpaMotion.Strike && run.Acts.HasFlag(GrandpaAct.Grasp), "He has them with the first moment of the swing, like Granny");
        float landed = run.Until(() => run.Acts.HasFlag(GrandpaAct.Blow), See(2.5f));
        Check(Near(landed, GrandpaPose.Blow), "The blow lands after " + landed);
        run.Mind.Blew(false);
        float next = run.Until(() => run.Mind.Motion == GrandpaMotion.Strike && run.Mind.Age == 0, See(2.5f));
        Check(Near(next + landed, GrandpaMind.Swing + GrandpaMind.AfterMiss), "After a miss " + (next + landed));
        run.Until(() => run.Acts.HasFlag(GrandpaAct.Blow), See(2.5f));
        run.Mind.Blew(true);
        run.Mind.Killed(run.Now);
        run.Until(() => run.Mind.Motion == GrandpaMotion.Roam, See(2.5f));
        float gloated = run.Until(() => run.Mind.Motion == GrandpaMotion.Chase, See(8));
        Check(Near(gloated, GrandpaMind.Savour), "Laughs before the eyes of the next one for " + gloated);
        run = new Run();
        run.Mind.Killed(run.Now);
        gloated = run.Until(() => run.Acts.HasFlag(GrandpaAct.NewPoint), Nothing);
        Check(Near(gloated, GrandpaMind.Gloating), "Laughs for " + gloated);
        var hands = new Run();
        hands.Mind.Hand = GrandpaHand.Empty;
        hands.For(Step, See(3.4f));
        Check(hands.Mind.Motion == GrandpaMotion.Chase, "Bare hands reach less far");
        // From as far as he begins he stands right before them when the blow lands, without a jerk.
        foreach (var hand in new[] { GrandpaHand.Bar, GrandpaHand.Empty, GrandpaHand.Rifle })
            for (float from = .5f; from <= GrandpaMind.StrikeReach(hand); from += .3f)
            {
                float gap = from;
                for (float t = 0; t < GrandpaPose.Blow - .05f; t += Step * GrandpaPose.Blow / GrandpaMind.Held)
                {
                    float speed = GrandpaMind.StepIn(hand, gap, t);
                    Check(speed is >= 0 and <= 6, "Leaps at them with " + speed);
                    gap -= speed * Step;
                }
                Check(gap <= MathF.Max(GrandpaMind.StrikeAt(hand) + .25f, from) && gap >= MathF.Min(from, GrandpaMind.StrikeAt(hand) - .01f), $"From {from:0.0} he stands {gap:0.00} away when it lands");
            }
        // Whoever comes close while he loads again gets the blow as well.
        var loads = new Run();
        loads.Until(() => loads.Mind.Motion == GrandpaMotion.Fire, See(9));
        float kicked = loads.Until(() => loads.Mind.Motion == GrandpaMotion.Strike, See(3));
        Check(Near(kicked, GrandpaMind.Kicked) && loads.Acts.HasFlag(GrandpaAct.Grasp), "Loads for " + kicked);
        Console.WriteLine("PASS grandpa with a bar or bare hands");

        // The rifle in his hands does not help whoever stands right in front of him.
        var armed = new Run();
        armed.For(Step, See(1.8f));
        Check(armed.Mind.Motion == GrandpaMotion.Strike && armed.Mind.Hand == GrandpaHand.Rifle, "Strikes with the rifle in his hands: " + armed.Mind.Motion);
        Check(Near(armed.Until(() => armed.Acts.HasFlag(GrandpaAct.Blow), See(1.8f)), GrandpaPose.Blow), "Blow beside the rifle");
        armed.Mind.Blew(false);
        // Between two blows at the same spot he does not start to aim at arm's length.
        for (float t = 0; t < 2; t += Step) { armed.For(Step, See(1.8f)); Check(armed.Mind.Motion is GrandpaMotion.Strike or GrandpaMotion.Chase, "Aims at arm's length"); }
        // Somebody runs up to him while he aims.
        var aims = new Run();
        aims.Until(() => aims.Mind.Motion == GrandpaMotion.Aim, See(9));
        aims.For(Step, See(9));
        aims.For(Step, See(1.8f));
        Check(aims.Mind.Motion == GrandpaMotion.Strike, "Goes on aiming at somebody beside him");
        // And while he waits for the next shot.
        var waits = new Run();
        waits.Until(() => waits.Mind.Motion == GrandpaMotion.Fire, See(9));
        waits.Until(() => waits.Mind.Motion == GrandpaMotion.Chase, See(9));
        waits.For(Step, See(1.8f));
        Check(waits.Mind.Motion == GrandpaMotion.Strike, "Waits beside somebody for his next shot");
        // From further away he still shoots, and not through a wall.
        var far = new Run();
        far.Until(() => far.Mind.Motion == GrandpaMotion.Aim, See(4));
        Console.WriteLine("PASS grandpa hits whoever stands beside his rifle");
    }

    static void Rifle()
    {
        var run = new Run();
        run.Mind.Hand = GrandpaHand.Bar;
        var lies = Nothing with { RifleDown = true, RifleDistance = 10 };
        run.For(Step, lies);
        Check(run.Mind.Goal != GrandpaGoal.Rifle, "Knows where it is without seeing it");
        run.For(Step, lies with { RifleFound = true });
        Check(run.Mind.Goal == GrandpaGoal.Rifle, "Goes for it");
        run.For(Step, See(20) with { RifleDown = true, RifleDistance = 10 });
        Check(run.Mind.Goal == GrandpaGoal.Rifle, "A player further off does not stop him");
        run.For(Step, See(4) with { RifleDown = true, RifleDistance = 10 });
        Check(run.Mind.Goal == GrandpaGoal.Chase, "A player close by does");
        run.For(Step, lies with { RifleFound = true, RifleDistance = 2 });
        Check(run.Mind.Motion == GrandpaMotion.Take, "Bends for it");
        float took = run.Until(() => run.Acts.HasFlag(GrandpaAct.Take), lies with { RifleDistance = 2 });
        Check(Near(took, GrandpaMind.Taking), "Takes " + took);
        run.Mind.Took(true);
        run.For(Step, See(16));
        Check(run.Mind.Motion == GrandpaMotion.Aim && run.Mind.Hand == GrandpaHand.Rifle, "Aims at once with it");

        run = new Run();
        run.Mind.Hand = GrandpaHand.Empty;
        run.For(Step, lies with { RifleFound = true });
        run.For(Step, lies with { RifleFound = true, Failed = true });
        run.For(1, lies with { RifleFound = true });
        Check(run.Mind.Goal != GrandpaGoal.Rifle, "Keeps running into a wall");
        Console.WriteLine("PASS grandpa and his lost rifle");
    }

    static void Hurt()
    {
        var run = new Run();
        Check(run.Mind.Struck(run.Now, GrandpaHurt.Gun) && run.Mind.Motion == GrandpaMotion.Down, "Falls");
        Check(run.Mind.TakeLine() is GrandpaLine.Hurt1 or GrandpaLine.Hurt2, "Cries out");
        Check(!run.Mind.Struck(run.Now, GrandpaHurt.Car) && !run.Mind.Trap(), "Hit while down");
        int snores = 0;
        float from = run.Now;
        while (run.Mind.Motion == GrandpaMotion.Down)
        {
            run.For(Step, See(3));
            var line = run.Mind.TakeLine();
            if (line == GrandpaLine.None) continue;
            Check(line is >= GrandpaLine.Snore1 and <= GrandpaLine.Snore4, "Talks in his sleep: " + line);
            snores++;
        }
        Check(Near(run.Now - from, 30) && snores is >= 3 and <= 6 && run.Mind.Motion == GrandpaMotion.Gone, "Lay " + (run.Now - from) + " and snored " + snores);
        float away = run.Until(() => run.Acts.HasFlag(GrandpaAct.Return), Nothing);
        Check(Near(away, 60), "Away " + away);
        run.Mind.Returned(GrandpaHand.Bar);
        Check(run.Mind.Motion == GrandpaMotion.Roam && run.Mind.Hand == GrandpaHand.Bar, "Back");

        Check(run.Mind.Struck(run.Now, GrandpaHurt.Pepper) && run.Mind.Motion == GrandpaMotion.Dazed && !run.Mind.Struck(run.Now, GrandpaHurt.Pepper), "Sprayed");
        Check(Near(run.Until(() => run.Mind.Motion == GrandpaMotion.Roam, See(3)), 5), "Blind for five seconds");
        Check(run.Mind.Trap() && run.Mind.Motion == GrandpaMotion.Hurt, "Steps into a trap");
        Check(Near(run.Until(() => run.Mind.Motion == GrandpaMotion.Roam, See(3)), 5), "Held by it");
        // Frozen he stands there without a word, falls apart and is gone for as long as after an arrow.
        run.Mind.TakeLine();
        Check(run.Mind.Struck(run.Now, GrandpaHurt.Freeze) && run.Mind.Motion == GrandpaMotion.Frozen && run.Mind.TakeLine() == GrandpaLine.None, "Speaks out of the ice");
        Check(run.Mind.Out && !run.Mind.Struck(run.Now, GrandpaHurt.Gun) && !run.Mind.Trap() && !run.Mind.Heard(), "Hit in the ice");
        from = run.Now;
        run.Until(() => run.Acts.HasFlag(GrandpaAct.Return), See(3));
        Check(Near(run.Now - from, GrandpaMind.Absence(0, GrandpaHurt.Freeze)) && GrandpaMind.Absence(0, GrandpaHurt.Freeze) == 60, "Frozen for " + (run.Now - from));
        for (int d = 0; d < 4; d++)
            Check(GrandpaMind.Absence(d, GrandpaHurt.Blast) == new[] { 90f, 150, 60, 30 }[d] && GrandpaMind.Absence(d, GrandpaHurt.Car) == new[] { 60f, 120, 30, 15 }[d], "Not the times of the game");
        Console.WriteLine("PASS grandpa knocked out, sprayed and trapped");
    }

    // A noise close by, the teddy bear, and somebody he has got hold of.
    static void Stirred()
    {
        var run = new Run();
        run.For(1, Nothing);
        Check(run.Mind.Heard() && run.Mind.Goal == GrandpaGoal.Noise && !run.Mind.Hunting, "Hears nothing");
        run.For(2, Nothing);
        Check(run.Mind.Goal == GrandpaGoal.Noise && run.Mind.Speed == GrandpaMind.Investigate, "Forgets what he heard");
        run.For(Step, Nothing with { Arrived = true });
        Check(run.Mind.Motion == GrandpaMotion.Search, "Does not look round where it fell");
        run.For(Step, See(9));
        Check(run.Mind.Hunting && !run.Mind.Heard(), "Leaves somebody for a noise");

        var angry = new Run();
        var sense = Nothing with { Target = true, Distance = 40, Enraged = true };
        angry.For(60, sense);
        Check(angry.Mind.Motion == GrandpaMotion.Chase && angry.Mind.Goal == GrandpaGoal.Chase, "The teddy bear leaves him cold");
        angry.For(Step, See(2));
        Check(angry.Mind.Motion == GrandpaMotion.Strike, "Only looks at him");

        var grip = new Run();
        grip.For(Step, See(2));
        Check(grip.Mind.Motion == GrandpaMotion.Strike && grip.Acts.HasFlag(GrandpaAct.Grasp), "Does not strike");
        grip.Mind.Hold();
        float taken = grip.Until(() => grip.Acts.HasFlag(GrandpaAct.Blow), Nothing);
        Check(Near(taken, GrandpaMind.Held) && grip.Mind.Holding, "Their eyes are on him for " + taken);
        grip.Until(() => grip.Mind.Motion != GrandpaMotion.Strike, Nothing);
        Check(!grip.Mind.Holding, "Never lets go");

        // Somebody behind him: first he turns, then he raises the rifle.
        var behind = new Run();
        behind.For(1, See(10) with { Off = 120 });
        Check(behind.Mind.Motion == GrandpaMotion.Chase && behind.Mind.Goal == GrandpaGoal.Stay, "Aims at the wall");
        behind.For(Step, See(10) with { Off = 20 });
        Check(behind.Mind.Motion == GrandpaMotion.Aim, "Turned round and does nothing");
        Console.WriteLine("PASS grandpa stirred");
    }

    static void Lines()
    {
        var lines = new GrandpaLines(new Random(5));
        var last = GrandpaLine.None;
        var heard = new bool[6];
        for (int i = 0; i < 200; i++)
        {
            var line = lines.Next(i * 5, GrandpaLine.Roam1, 6);
            Check(line is >= GrandpaLine.Roam1 and <= GrandpaLine.Roam6 && line != last, "Twice the same: " + line);
            heard[line - GrandpaLine.Roam1] = true;
            last = line;
            Check(lines.Next(i * 5 + 4.9f, GrandpaLine.See1, 4) == GrandpaLine.None, "On top of each other");
        }
        Check(Array.TrueForAll(heard, h => h), "A line nobody hears");
        Check(lines.Next(2000, GrandpaLine.Hide1, 1) == GrandpaLine.Hide1 && lines.Next(2010, GrandpaLine.Hide1, 1) == GrandpaLine.None, "The only one of its kind");
        Console.WriteLine("PASS grandpa's lines");
    }

    static void Interruptions()
    {
        var run = new Run();
        run.For(Step, See(13));
        run.For(Step, See(13));
        Check(run.Mind.Motion == GrandpaMotion.Aim, "Aims");
        run.Mind.Changed();
        Check(run.Mind.Motion == GrandpaMotion.Chase, "The aim carries over to somebody else");
        run.Mind.TakeLine();
        run.Mind.Killed(run.Now);
        Check(run.Mind.TakeLine() is GrandpaLine.Laugh1 or GrandpaLine.Laugh2, "No laugh right after he saw them");
        Check(run.Mind.Struck(run.Now, GrandpaHurt.Gun) && run.Mind.TakeLine() is GrandpaLine.Hurt1 or GrandpaLine.Hurt2, "Hit without a sound");
        Console.WriteLine("PASS grandpa interrupted");
    }

    internal static void All()
    {
        Numbers(); Aiming(); Rounds(); Trapping(); Shooting(); Losing(); Hiding(); Melee(); Rifle(); Hurt(); Stirred(); Lines(); Interruptions();
    }
}
