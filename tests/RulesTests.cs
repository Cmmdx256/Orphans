using System;
using System.IO;
using System.Numerics;
using Orphans;

internal static class RulesTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    // Two players in the spider's attic: it goes for one of them and does not waver between them.
    static void Nest()
    {
        var quarry = new Quarry();
        int who = 0, changes = 0;
        for (float t = 0; t < 6; t += .1f)
        {
            float mine = 6 + t * 10 % 3 * .2f, other = 6 + (t * 10 + 1) % 3 * .2f;
            int next = quarry.Next(t, who, true, false, false, true, mine, who ^ 1, CoopState.Tempts(true, mine, true, other), other);
            if (next != who) changes++;
            who = next;
        }
        Check(changes <= 1, "The spider wavered " + changes + " times");
        Check(CoopState.Tempts(false, 3, true, 9) && !CoopState.Tempts(false, 9, false, 3) && CoopState.Tempts(true, 9, true, 5), "Who tempts the spider");
        Console.WriteLine("PASS spider keeps to one player");
    }

    static void ChalkMarks()
    {
        var wait = new Gestures.Cooldown();
        Check(wait.Start(1, Gestures.Wave, 1) && wait.Start(1, Gestures.Point, 1.3f) &&
            !wait.Start(1, Gestures.Point, 2) && wait.Start(0, Gestures.Point, 2) &&
            wait.Start(1, Gestures.Point, 2.1f), "gesture cooldown per player and kind");
        wait.Clear();
        Check(wait.Start(1, Gestures.Point, 2.2f), "gesture cooldown carried into another day");

        var frame = Frame.Empty with { Stage = Phase.Play, Active = 7, Out = 4 };
        foreach (int sender in new[] { 0, 1 })
        {
            var hit = new Pose(3, 2, -5, 0, 0) { ViewZ = 1 };
            var mark = Gestures.Chalk(frame.Day, sender, hit);
            frame.Players[sender] = new Pose(0, 1, 0, 90, 1) { ViewYaw = 90 };
            using var wire = new MemoryStream();
            mark.Write(new BinaryWriter(wire));
            wire.Position = 0;
            var copy = Change.Read(new BinaryReader(wire));
            Check(copy.Data == hit && !BoundedChangeQueue.IsContinuous(copy) &&
                Gestures.ReadChalk(frame, sender, copy, out int slot) && slot == sender &&
                Gestures.ReadChalk(frame, 0, copy, out _), "point changed with the camera or host relay");
            Check(Gestures.ReadChalk(frame, sender, Gestures.Chalk(frame.Day, sender, default), out _) &&
                !Gestures.ReadChalk(frame with { Day = 2 }, sender, copy, out _) &&
                !Gestures.ReadChalk(frame with { Active = 4 }, sender, copy, out _) &&
                !Gestures.ReadChalk(frame, sender, copy with { Data = hit with { ViewZ = 0 } }, out _),
                "miss, day, disconnect or normal validation");
        }
        Check(!Gestures.ReadChalk(frame, 1, Gestures.Chalk(1, 0, default), out _) &&
            !Gestures.ReadChalk(frame, 2, Gestures.Chalk(1, 2, default), out _), "spoofed or spectator point");
        Console.WriteLine("PASS gesture timing and original chalk surface");
    }

    internal static void Run()
    {
        Nest();
        ChalkMarks();
        // Easy, Normal, Hard, Extreme: the higher the setting, the more of everything that makes her clever.
        var order = new[] { GrannySkill.For(1), GrannySkill.For(0), GrannySkill.For(2), GrannySkill.For(3) };
        for (int i = 0; i < 4; i++)
        {
            var s = order[i];
            Check(s.Walk == 2.3f, "Her legs are not the game's own");
            Check(s.Comb > 0 && s.Feint > 0 && s.Crouch > 0 && s.Behind > 0 && s.Most > 1 && s.Memory > 20, "Easy without a mind");
            if (i == 0) continue;
            var l = order[i - 1];
            Check(s.Comb > l.Comb && s.Feint > l.Feint && s.Crouch > l.Crouch && s.Behind > l.Behind && s.Ears > l.Ears && s.Most > l.Most &&
                s.Memory > l.Memory && s.Check < l.Check, "Cleverness out of order");
        }
        Check(!GrannyRules.Plays(4) && !GrannyRules.Plays(-1) && GrannyRules.Plays(3), "Practice");
        Console.WriteLine("PASS Granny's cleverness per difficulty");

        var near = new Vector3(5, 0, 0);
        Check(GrannyRules.Hears(near, 6, false) > GrannyRules.Hears(near * 2, 6, false), "Hearing by distance");
        Check(GrannyRules.Hears(near, 6, true) == 0 && GrannyRules.Hears(near, 0, false) == 0 && GrannyRules.Hears(near, float.NaN, false) == 0, "Silence heard");
        Check(GrannyRules.Hears(new Vector3(5, 6.8f, 0), 6, false) == 0, "Steps through a floor and a room");
        Check(GrannyRules.Hears(new Vector3(0, 6.8f, 0), 6, false) > 0, "Steps right overhead");
        Check(GrannyRules.Hears(new Vector3(14.9f, 0, 0), 6, false) is > 0 and < .3f && GrannyRules.Hears(new Vector3(15, 0, 0), 6, false) == 0, "Hearing range");
        Check(GrannyRules.Hears(new Vector3(12, 0, 0), 6, false, .75f) == 0 && GrannyRules.Hears(new Vector3(12, 0, 0), 6, false, 1.25f) > 0, "Hearing by skill");
        Console.WriteLine("PASS Granny hears steps by distance, floor and stance");

        // Whoever runs from Grandpa runs loudly. That is his affair, unless she was after them herself.
        Check(GrannyRules.HisAffair(0, 99) && GrannyRules.HisAffair(5, 99), "Grandpa's prey calls Granny");
        Check(!GrannyRules.HisAffair(0, 3), "She forgets whom she just saw");
        Check(!GrannyRules.HisAffair(20, 99) && !GrannyRules.HisAffair(float.PositiveInfinity, 99), "Deaf long after his hunt");
        Console.WriteLine("PASS Granny does not come for a player only Grandpa has seen");

        Check(GrannyRules.Lead(3, 5, 6) == 0 && GrannyRules.Lead(10, 5, 0) == 0 && GrannyRules.Lead(10, 0, 6) == 0, "Lead without need");
        Check(GrannyRules.Lead(8, 5, 6) is > .4f and < .6f && GrannyRules.Lead(90, 5, 6) <= 1.3f, "Lead time");

        // A square loop, 10 to a side. The runner leaves corner 0 for corner 1 and she stands at corner 2, as far from it as they are.
        var places = new Place[] { new(new(0, 0, 0), PlaceKind.Open), new(new(10, 0, 0), PlaceKind.Open),
            new(new(10, 0, 10), PlaceKind.Open), new(new(0, 0, 10), PlaceKind.Open), new(new(20, 0, 0), PlaceKind.Open) };
        var ways = new Way[] { new(0, 1, 10), new(1, 2, 10), new(2, 3, 10), new(3, 0, 10), new(1, 4, 10) };
        var map = new GrannyMap(places, ways, new int[5][]);
        float[] runner = new float[5], hers = new float[5];
        map.Distances(0, runner);
        map.Distances(2, hers);
        int Cut(Vector3 v, float pace) => GrannyRules.CutOff(map, places[0].At, v, 5, runner, hers, pace, places[2].At, float.PositiveInfinity);
        Check(Cut(new(4, 0, 0), 5) == -1, "Cut off a corner she reaches too late");
        Check(Cut(new(4, 0, 0), 7.5f) == 1, "Missed the corner she reaches first");
        Check(Cut(new(0, 0, 4), 7.5f) == 3, "Wrong corner");
        Check(Cut(new(1, 0, 0), 7.5f) == -1, "Cut off somebody who stands");
        map.Distances(2, hers, new[] { false, true, false, true, false });
        Check(Cut(new(4, 0, 0), 50) == -1, "Cut off through a closed way");
        // A corridor: she stands at 0, somebody at 10 runs her way. The end behind her is no corner to wait at.
        var hall = new GrannyMap(new Place[] { new(new(-4, 0, 0), PlaceKind.Open), new(default, PlaceKind.Open), new(new(4, 0, 0), PlaceKind.Open), new(new(10, 0, 0), PlaceKind.Open) },
            new Way[] { new(0, 1, 4), new(1, 2, 4), new(2, 3, 6) }, new int[4][]);
        float[] away = new float[4], near4 = new float[4];
        hall.Distances(3, away);
        hall.Distances(1, near4);
        Check(GrannyRules.CutOff(hall, new(10, 0, 0), new(-6, 0, 0), 5, away, near4, 5.5f, default, near4[3]) == -1, "Turned her back on somebody running towards her");
        Console.WriteLine("PASS Granny cuts off a runner only where she is first");

        // Somebody bumps into her while the game has her watch somebody else.
        Check(CoopState.Touch(0, 0, false, true) == Touched.Native && CoopState.Touch(4, 4, true, true) == Touched.Native, "Touch by the player she watches");
        Check(CoopState.Touch(0, 1, true, false) == Touched.Turn && CoopState.Touch(7, -1, true, false) == Touched.Turn, "Did not notice who touched her");
        Check(CoopState.Touch(0, 1, true, true) == Touched.Ignore, "Dropped a chase for a touch");
        Check(CoopState.Touch(0, 1, false, false) == Touched.Ignore && CoopState.Touch(-1, 1, false, false) == Touched.Ignore, "Turned to a hidden player");
        Console.WriteLine("PASS Granny turns to the player who touches her, not to the one she watched");

        // The position of a guest arrives 10 to 20 times a second. In between it stands still.
        foreach (float every in new[] { .0f, .05f, .08f, .1f })
        {
            var at = Vector3.Zero; var shown = at; var speed = Vector3.Zero; float sent = 0, low = 99, high = 0;
            for (float t = 0; t < 4; t += .05f)
            {
                at = new(6 * t, 0, 0);
                var before = shown;
                if (t >= sent + every) { shown = at; sent = t; }
                speed = GrannyRules.Speed(speed, shown - before, .05f);
                if (t > 1.2f) { low = MathF.Min(low, speed.X); high = MathF.Max(high, speed.X); }
            }
            Check(low > 4.5f && high < 7.5f, $"Speed of a guest between {low} and {high}");
        }
        Check(GrannyRules.Speed(new(6, 0, 0), new(9, 0, 0), .05f) == Vector3.Zero, "A body put somewhere else ran there");
        Check(GrannyRules.Speed(new(6, 0, 0), new(.3f, 0, 0), 0) == new Vector3(6, 0, 0), "Speed without time");
        Console.WriteLine("PASS steady speed of a player between network updates");

        // She hits a box at full pace. It rolls on and falls when she is five metres further.
        foreach (float pace in new[] { 2.7f, 8.8f })
        {
            var wake = new Wake();
            float t = 40;
            for (; t < 50; t += .02f) wake.Mark(t, new(pace * (t - 40), 0, 0));
            float x = pace * (t - 40);
            Check(wake.Near(t, new(x - pace * 1.2f, .5f, 1), 3.2f), "Follows a box she has knocked over herself");
            Check(!wake.Near(t, new(x - pace * 3, 0, 9), 3.2f) && !wake.Near(t, new(x + 5, 0, 0), 3.2f), "Deaf to a noise away from her path");
            Check(!wake.Near(t + 5, new(x, 0, 0), 3.2f), "Deaf to a place she left long ago");
        }
        Check(!new Wake().Near(1, Vector3.Zero, 3.2f), "A path before the first step");
        Console.WriteLine("PASS boxes that fall in her own wake");

        var frame = Frame.Parse((Frame.Empty with { Clever = true, BenOE = true }).Pack());
        Check(frame.Clever && frame.BenOE && !frame.Grandpa && !Frame.Parse(Frame.Empty.Pack()).Clever, "Clever Granny in the room settings");
        frame = Frame.Parse((Frame.Empty with { Grandpa = true, Active = 3 }).WithHit(1, Hit.Grandpa).Pack());
        var both = Frame.Parse((Frame.Empty with { Grandpa = true, CleverGrandpa = true }).Pack());
        Check(both.CleverGrandpa && both.Grandpa && !both.Clever && !frame.CleverGrandpa, "Clever Grandpa in the room settings");
        Check(frame.Grandpa && !frame.Clever && frame.HitFor(1) == Hit.Grandpa, "Grandpa in the room settings and as a cause of death");
        using var wire = new MemoryStream();
        var seen = new Pose(7, 2, -6, 0, 0);
        var rout = new Change(Op.Rout, 3, seen);
        rout.Write(new BinaryWriter(wire));
        wire.Position = 0;
        Check(Change.Read(new BinaryReader(wire)) == rout, "Rout on the wire");
        var next = seen with { X = 10, Y = 6 };
        Check(CoopState.SameHide(seen, next, false) && !CoopState.SameHide(seen, next with { Z = -5 }, false), "Rout at five units");
        var car = seen with { Flags = 1 };
        Check(CoopState.SameHide(car, default, true) && !CoopState.SameHide(car, seen, false) &&
            !CoopState.SameHide(seen, seen, true), "Rout follows only the car");
        wire.GetBuffer()[0] = (byte)Op.Grandpa + 1;
        wire.Position = 0;
        bool refused = false;
        try { Change.Read(new BinaryReader(wire)); } catch (InvalidDataException) { refused = true; }
        Check(refused, "Unknown change accepted");
        Console.WriteLine("PASS clever Granny setting and the message that finds a hidden player");
    }
}
