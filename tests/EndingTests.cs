using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Orphans;

// The two of them at the end of a game and Granny in the main menu.
static class EndingTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }
    static bool Fine(Vector3 v) => float.IsFinite(v.X + v.Y + v.Z);

    internal static void Run()
    {
        Hands();
        Looks();
        Scenes();
        Duet();
        Perch();
        Sound();
    }

    // Somebody of about her size with straight arms, every bone along its own minus X. Not her figure.
    static GrannyPose Somebody()
    {
        var pose = new GrannyPose();
        Quaternion Along(Vector3 way, Vector3 y)
        {
            var x = Vector3.Normalize(-way);
            y = Vector3.Normalize(y - x * Vector3.Dot(x, y));
            var z = Vector3.Cross(x, y);
            return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));
        }
        void Put(int i, Vector3 at, Vector3 way, Vector3 y) => (pose.Places[i], pose.Turns[i]) = (at, Along(way, y));
        float[] high = { 2.88f, 3.1f, 3.35f, 3.7f, 3.95f };
        for (int i = 0; i < 5; i++) Put(i, new(0, high[i], -.03f), Vector3.UnitY, Vector3.UnitZ);
        for (int s = 0; s < 2; s++)
        {
            float x = s == 0 ? -1 : 1;
            int a = 5 + s * 14;
            Put(a, new(.08f * x, 3.6f, -.05f), new(x, 0, 0), Vector3.UnitZ);
            Vector3 upper = new(.45f * x, 3.55f, -.05f), elbow = upper + new Vector3(.2f * x, -.95f, 0), wrist = elbow + new Vector3(.1f * x, -1.02f, .1f), ahead = Vector3.Normalize(wrist - elbow), palm = new(-x, 0, 0);
            Put(a + 1, upper, elbow - upper, palm);
            Put(a + 2, elbow, wrist - elbow, palm);
            Put(a + 3, wrist, ahead, palm);
            for (int f = 0; f < 5; f++)
            {
                var root = wrist + ahead * (f == 0 ? .1f : .3f) + new Vector3(0, 0, .12f - .06f * f);
                Put(a + 4 + f * 2, root, ahead, palm);
                Put(a + 5 + f * 2, root + ahead * .14f, ahead, palm);
            }
        }
        return pose;
    }

    static void Hands()
    {
        var rest = Somebody();
        int hand = Array.IndexOf(GrannyPose.Names, "Bip01 L Hand"), grip = Array.IndexOf(GrannyPose.Names, "Bip01 R Hand"), head = Array.IndexOf(GrannyPose.Names, "Bip01 Head");
        Check(GrannyPose.Names.Distinct().Count() == 33 && GrannyPose.Parents.Select((p, i) => p < i).All(v => v), "Her joints are in disorder");
        foreach (var chore in Enum.GetValues<GrannyChore>())
        {
            if (chore == GrannyChore.None) continue;
            float lasts = GrannyPose.Lasts(chore);
            Check(lasts is > 3 and < 5, "Length of " + chore);
            foreach (int rate in new[] { 24, 60, 144 })
            {
                var pose = Somebody();
                Vector3 left = rest.Places[hand], right = rest.Places[grip], face = rest.Places[head];
                float high = 0, most = 0, swung = 0;
                for (int i = 0; i <= lasts * rate + 2; i++)
                {
                    rest.Places.CopyTo(pose.Places, 0);
                    rest.Turns.CopyTo(pose.Turns, 0);
                    (pose.Chore, pose.Age) = (chore, i / (float)rate);
                    pose.Step(1f / rate);
                    for (int j = 0; j < 33; j++)
                    {
                        Check(Fine(pose.Places[j]) && MathF.Abs(pose.Turns[j].Length() - 1) < .001f, $"{GrannyPose.Names[j]} is nowhere in {chore}");
                        int p = GrannyPose.Parents[j];
                        if (p >= 0) Check(MathF.Abs(Vector3.Distance(pose.Places[j], pose.Places[p]) - Vector3.Distance(rest.Places[j], rest.Places[p])) < .002f, $"{GrannyPose.Names[j]} comes off in {chore}");
                    }
                    // The laugh, the kiss and the bat are the fastest of all.
                    float quick = MathF.Max(Vector3.Distance(left, pose.Places[hand]), Vector3.Distance(right, pose.Places[grip])) * rate;
                    if (i > 0) most = MathF.Max(most, quick);
                    (left, right, face) = (pose.Places[hand], pose.Places[grip], pose.Places[head]);
                    high = MathF.Max(high, left.Y);
                    swung = MathF.Max(swung, Vector3.Distance(right, rest.Places[grip]));
                }
                Check(most < 11, $"A hand flies at {most:0.0} in {chore}, {rate} frames");
                Check(high > rest.Places[hand].Y + .7f || chore is GrannyChore.Aim or GrannyChore.Neck, "The hand stays down in " + chore);
                Check(chore == GrannyChore.Bow || GrannyPose.Bats(chore) == swung > 1, "Does the wrong thing with the bat in " + chore);
                Check(Vector3.Distance(left, rest.Places[hand]) < .01f && Vector3.Distance(right, rest.Places[grip]) < .01f && Vector3.Distance(face, rest.Places[head]) < .01f, chore + " does not end where it began");
            }
        }
        Console.WriteLine("PASS Granny's hands: every gesture whole, without a jump, and back again");
    }

    static void Looks()
    {
        var rest = Somebody();
        var pose = Somebody();
        int head = Array.IndexOf(GrannyPose.Names, "Bip01 Head");
        void Again() { rest.Places.CopyTo(pose.Places, 0); rest.Turns.CopyTo(pose.Turns, 0); pose.Step(1 / 60f); }
        Again();
        for (int i = 0; i < 33; i++) Check(Vector3.Distance(pose.Places[i], rest.Places[i]) < 1e-4f && MathF.Abs(Quaternion.Dot(pose.Turns[i], rest.Turns[i])) > .99999f, "Moves her for nothing");
        foreach (var (side, down) in new[] { (0f, 0f), (50f, 10f), (-60f, -15f), (30f, 25f) })
        {
            (pose.Side, pose.Down, pose.Looks) = (side, down, 1);
            Again();
            var ahead = Vector3.Transform(Vector3.UnitY, pose.Turns[head]);
            float is_ = MathF.Atan2(ahead.X, ahead.Z) * 180 / MathF.PI, low = -MathF.Asin(ahead.Y) * 180 / MathF.PI;
            Check(MathF.Abs(is_ - side) < 1 && MathF.Abs(low - down) < 1, $"Looks to {is_:0} {low:0} and not to {side} {down}");
            // Only her head turns. Her arms hang from the neck and stay where they are.
            for (int i = 5; i < 33; i++) Check(Vector3.Distance(pose.Places[i], rest.Places[i]) < .08f, $"{GrannyPose.Names[i]} goes round with her head: {Vector3.Distance(pose.Places[i], rest.Places[i]):0.00}");
        }
        Console.WriteLine("PASS Granny looks where she is told to");
    }

    static void Scenes()
    {
        float[] ends = { 0, 6, 10.5f, 13, 21, 28 };
        // Where the eyes of whoever lies there are, and where the game's camera looks.
        Vector3[] eyes = { default, new(-5.6f, 8.2f, -8), new(.95f, 7.8f, 1.2f), new(23.5f, 13.6f, -18.9f), new(10.5f, 4.3f, -.1f), new(2.9f, 31.1f, 8.6f) };
        foreach (var act in Enum.GetValues<EndingAct>())
        {
            if (act == EndingAct.None) continue;
            string? first = null;
            foreach (int rate in new[] { 20, 60, 144 })
            {
                var play = new EndingPlay(act);
                float dt = 1f / rate, turned = 0, fast = 0, spun = 0;
                int frights = 0, blows = 0;
                var done = new List<string>();
                GrandpaChore was = default;
                GrannyChore sign = default;
                float age = 0, signAge = 0;
                var eye = eyes[(int)act];
                var native = Quaternion.CreateFromYawPitchRoll(-1.2f, .2f, .3f);
                var view = native;
                Vector3 place = default;
                float yaw = 0;
                for (int i = 0; i <= ends[(int)act] * rate; i++)
                {
                    float t = i * dt;
                    var him = (i == 0 ? eye + Vector3.UnitZ : play.Place) + new Vector3(0, 4.2f - play.Low * 1.3f, .2f);
                    play.Step(t, dt, eye, native, him, act is EndingAct.Stairs or EndingAct.Cellar ? null : eye + new Vector3(2, .8f, -2));
                    Check(Fine(play.Place) && Fine(play.Watches) && Fine(play.Stares) && float.IsFinite(play.Yaw + play.Turn + play.Speed + play.Field + play.View.Length()), act + " loses itself");
                    Check(MathF.Abs(play.View.Length() - 1) < .001f && play.Field is > .5f and <= 1.001f && play.Low is >= 0 and <= 1 && play.Staring is >= 0 and <= 1, act + " out of its bounds");
                    if (i == 0) Check(MathF.Abs(Quaternion.Dot(play.View, native)) > .9999f && play.Field > .999f, act + " begins with a jump of the eyes");
                    else
                    {
                        turned = MathF.Max(turned, 2 * MathF.Acos(Math.Min(1, MathF.Abs(Quaternion.Dot(play.View, view)))) * 57.3f / dt);
                        fast = MathF.Max(fast, Vector3.Distance(place, play.Place) / dt);
                        float d = MathF.Abs(play.Yaw - yaw);
                        spun = MathF.Max(spun, MathF.Min(d, 360 - d) / dt);
                    }
                    (view, place, yaw) = (play.View, play.Place, play.Yaw);
                    if (play.Startled > 0) { frights++; done.Add("fright"); }
                    if (play.Struck) blows++;
                    if (play.Line != GrandpaLine.None) done.Add(play.Line.ToString());
                    if (play.Chore != was || play.ChoreAge < age)
                    {
                        // Nothing he begins is broken off by the next thing.
                        Check(was == GrandpaChore.None || age > GrandpaPose.Lasts(was) - .2f, $"{was} is broken off at {age:0.0} by {play.Chore} in {act}");
                        if (play.Chore != GrandpaChore.None) done.Add(play.Chore.ToString());
                    }
                    (was, age) = (play.Chore, play.ChoreAge);
                    if (play.Sign != sign || play.SignAge < signAge)
                    {
                        Check(sign == GrannyChore.None || signAge > GrannyPose.Lasts(sign) - .2f, $"{sign} is broken off in {act}");
                        if (play.Sign != GrannyChore.None) done.Add(play.Sign.ToString());
                    }
                    (sign, signAge) = (play.Sign, play.SignAge);
                    // Not a second time while the game stands still.
                    if (i % 7 == 0)
                    {
                        play.Step(t, 0, eye, native, him, null);
                        Check(play.Startled == 0 && !play.Struck && play.Line == GrandpaLine.None, act + " happens twice");
                    }
                }
                Check(blows == (act == EndingAct.Stairs ? 1 : 0), $"{blows} blows in {act}");
                Check(frights is >= 1 and <= 4, $"{frights} frights in {act}");
                Check(fast < 5, $"He runs at {fast:0.0} in {act}");
                Check(spun < 265, $"He spins at {spun:0} in {act}");
                Check(rate < 60 || turned < 2000, $"The eyes jump at {turned:0} in {act}");
                Check(act == EndingAct.Stairs || done.Count > 3, "Nothing happens in " + act);
                string all = string.Join(' ', done);
                Check((first ??= all) == all, $"{act} is another at {rate} frames: {all} instead of {first}");
            }
        }
        Console.WriteLine("PASS Grandpa's four endings: the same at every frame rate, nothing broken off, one blow");
    }

    static void Duet()
    {
        foreach (bool lost in new[] { true, false })
            foreach (bool him in new[] { true, false })
                foreach (bool bat in new[] { true, false })
                {
                    var his = new HashSet<GrandpaChore>();
                    var hers = new HashSet<GrannyChore>();
                    var firsts = new HashSet<GrannyChore>();
                    var starts = new HashSet<int>();
                    for (int seed = 0; seed < 60; seed++)
                    {
                        var duet = new EndingDuet(new Random(seed), lost, him, bat, seed % 4 != 0);
                        bool worn = duet.Worn;
                        Check(!worn || him && seed % 4 != 0, "Wears glasses there are not");
                        GrannyChore last = default, now = default;
                        GrandpaChore was = default;
                        float idle = 0, side = 0, from = -1, seated = -1;
                        for (float t = 0; t < 60; t += .02f)
                        {
                            var line = duet.Step(.02f);
                            if (line != GrandpaLine.None) Check(him && lost, "Somebody laughs who is not there");
                            if (duet.Sign != GrannyChore.None)
                            {
                                Check(bat || !GrannyPose.Bats(duet.Sign), "Swings a bat she has not");
                                Check(duet.SignAge < GrannyPose.Lasts(duet.Sign), "Too long");
                                if (now == GrannyChore.None)
                                {
                                    Check(duet.Sign != last, "Twice " + last);
                                    if (last == GrannyChore.None) { firsts.Add(duet.Sign); Check(t < 1.6f, "Begins late"); }
                                    last = duet.Sign;
                                }
                                hers.Add(duet.Sign);
                            }
                            now = duet.Sign;
                            if (duet.Chore != was && was is GrandpaChore.PutOn or GrandpaChore.TakeOff && duet.Chore != was) worn = was == GrandpaChore.PutOn;
                            if (him && duet.Chore == GrandpaChore.PutOn) Check(seed % 4 != 0, "Puts on what there is not");
                            if (from < 0 && duet.Chore != GrandpaChore.None)
                            {
                                from = t;
                                if (him && seed % 4 != 0) { Check(duet.Chore == GrandpaChore.PutOn, "Leaves his glasses in the pocket"); starts.Add((int)(t * 4)); }
                            }
                            if (seated < 0 && duet.Chore == GrandpaChore.PutOn && duet.Age >= GrandpaPose.Seated) seated = t;
                            was = duet.Chore;
                            if (duet.Chore != GrandpaChore.None) his.Add(duet.Chore);
                            idle = duet.Chore == GrandpaChore.None && duet.Sign == GrannyChore.None && duet.HisSide == 0 ? idle + .02f : 0;
                            Check(idle < 2.2f, "They stand there for ever");
                            Check(MathF.Abs(duet.HerSide - side) < 12 && MathF.Abs(duet.HerSide) < 60 && MathF.Abs(duet.HisSide) < 60, "A neck breaks");
                            side = duet.HerSide;
                        }
                        // The words stay for a little more than four seconds.
                        if (him && seed % 4 != 0) Check(seated is > 2 and < 3.9f, "Glasses on after " + seated);
                        Check(duet.Done >= 9, $"Only {duet.Done} things in a minute");
                    }
                    Check(hers.Count >= (lost ? 11 : 5) && firsts.Count >= (lost ? 8 : 4), $"Always the same: {hers.Count} {firsts.Count}");
                    if (him) Check(his.Count >= (lost ? 9 : 5) && starts.Count >= 4, "He always does the same");
                }
        Console.WriteLine("PASS both of them beside the last words");
    }

    static void Perch()
    {
        foreach (bool him in new[] { true, false })
            foreach (bool bat in new[] { true, false })
            {
                var all = new Dictionary<GrannyChore, int>();
                float alone = 0, time = 0;
                int answers = 0;
                for (int seed = 1; seed <= 6; seed++)
                {
                    int rate = seed % 3 == 0 ? 24 : seed % 3 == 1 ? 60 : 144;
                    float dt = 1f / rate, side = 0, speed = 0, gap = 0, longest = 0;
                    var her = new GrannyPerch(new Random(seed));
                    var he = new GrandpaPerch(new Random(seed));
                    GrannyChore last = default, was = default;
                    for (int i = 0; i < rate * 240; i++)
                    {
                        he.Step(dt, (-32, 2), (80, -8));
                        her.Step(dt, (6, 4), him ? (-70, 12) : null, him ? he.Chore : GrandpaChore.None, him && he.Now == GrandpaPerch.Beat.Her, bat);
                        if (her.Began && him) he.Notice((80, -8));
                        Check(float.IsFinite(her.Side + her.Down + her.Looks) && MathF.Abs(her.Side) < 76 && her.Looks is >= 0 and <= 1, "Her neck breaks");
                        float now = (her.Side * her.Looks - side) / dt;
                        if (i > 0) Check(MathF.Abs(now) < 520, $"Her head flies at {now:0} in {her.Now}");
                        side = her.Side * her.Looks;
                        speed = now;
                        if (her.Chore != was)
                        {
                            Check(was == GrannyChore.None || her.Chore == GrannyChore.None, $"{was} is broken off by {her.Chore}");
                            if (her.Chore != GrannyChore.None)
                            {
                                Check(her.Began && her.Chore != last, "Twice " + last);
                                Check(bat || !GrannyPose.Bats(her.Chore), "Swings a bat she has not");
                                all[last = her.Chore] = all.GetValueOrDefault(her.Chore) + 1;
                                if (her.Now == GrannyPerch.Beat.Answer) answers++;
                                gap = 0;
                            }
                            was = her.Chore;
                        }
                        gap += dt;
                        longest = MathF.Max(longest, gap);
                        if (her.Looks <= 0) alone += dt;
                        time += dt;
                    }
                    Check(longest < 32, $"Nothing for {longest:0} seconds");
                }
                int count = all.Values.Sum();
                Check(count is > 100 and < 330, $"{count} gestures in 24 minutes");
                Check(all.Count >= (bat ? 14 : 11), $"Only {all.Count} gestures");
                Check(alone / time is > .12f and < .7f, $"Left alone for {alone / time:0.00} of the time");
                Check(him ? answers > 8 : answers == 0, $"{answers} answers");
            }
        Console.WriteLine("PASS Granny lives in the door of the main menu");
    }

    static void Sound()
    {
        Check(FrightSound.Make(0).Zip(FrightSound.Make(1)).Any(p => MathF.Abs(p.First - p.Second) > .1f), "Always the same heart");
        for (int kind = 0; kind < FrightSound.Kinds; kind++)
        {
        var all = FrightSound.Make(kind);
        Check(all.Length > 2 * FrightSound.Hz && all.All(float.IsFinite), "No sound");
        float top = all.Max(MathF.Abs);
        Check(top is > .6f and <= .85f, "Loudness " + top);
        Check(MathF.Abs(all[0]) < .01f && MathF.Abs(all[^1]) < .01f, "Clicks");
        double Loud(float from, float to) { var part = all[(int)(from * FrightSound.Hz)..(int)(to * FrightSound.Hz)]; return Math.Sqrt(part.Sum(v => (double)v * v) / part.Length); }
        // Nothing but the heart: a hiss changes its sign all the time.
        Check(Enumerable.Range(1, all.Length - 1).Count(i => all[i] > 0 != all[i - 1] > 0) < 400 * all.Length / FrightSound.Hz, "Something hisses");
        Check(Loud(.1f, 1) > 2 * Loud(2.4f, 3.3f), "The heart does not calm down");
        }
        Console.WriteLine("PASS a fright");
    }
}
