using System;
using System.Collections.Generic;
using System.Linq;
using Orphans;

// What he does on the stairs of the main menu.
static class GrandpaPerchTests
{
    static readonly (float, float) viewer = (-32, 2), her = (80, -8);

    internal static void Run()
    {
        Steady();
        Glasses();
        Beats();
        Console.WriteLine("PASS Grandpa lives on the stairs: no jerks, no standstill, glasses 10 and 20 seconds");
    }

    // Neither a jump nor a corner in anything he does, at a high frame rate and at a low one, and never quite still.
    static void Steady()
    {
        foreach (int rate in new[] { 144, 60, 24 })
            for (int seed = 1; seed <= 4; seed++)
            {
                var him = new GrandpaPerch(new Random(seed));
                float dt = 1f / rate, was = 0, speed = 0, top = 0, body = 0, low = 0, high = 0;
                var moved = new Queue<float>();
                for (int i = 0; i < rate * 150; i++)
                {
                    him.Step(dt, viewer, her);
                    var b = him.Bearing;
                    foreach (float v in new[] { him.Side, him.Down, b.Twist, b.Lean, b.Roll, b.Tilt, b.Lift })
                        if (!float.IsFinite(v)) throw new Exception("No number");
                    if (Math.Abs(him.Side) > 74 || him.Down is < -24 or > 36 || Math.Abs(b.Twist) > .62f || Math.Abs(b.Lean) > .25f || Math.Abs(b.Roll) > .14f || Math.Abs(b.Tilt) > .3f || Math.Abs(b.Lift) > .1f)
                        throw new Exception($"Too far: {him.Now} {him.Side} {him.Down} {b}");
                    float now = (him.Side - was) / dt, jerk = Math.Abs(now - speed) / dt;
                    // From rest to a fast turn takes him about a tenth of a second.
                    if (i > 1 && jerk > 9000) throw new Exception($"A jerk of {jerk:0} in {him.Now} at {i * dt:0.00}, {rate} frames");
                    top = Math.Max(top, Math.Abs(now));
                    body = Math.Max(body, Math.Abs(b.Twist));
                    was = him.Side;
                    speed = now;
                    moved.Enqueue(him.Side + him.Down * .5f + b.Twist * 40 + b.Lean * 60);
                    if (moved.Count <= rate * 1.5f) continue;
                    moved.Dequeue();
                    if (i % rate == 0 && him.Chore == GrandpaChore.None && moved.Max() - moved.Min() < .6f) throw new Exception($"He stands still in {him.Now} at {i * dt:0.0}");
                    (low, high) = (Math.Min(low, him.Side), Math.Max(high, him.Side));
                }
                // As fast as she turns, and with his whole upper body.
                if (top is < 170 or > 480 || body < .35f || high < 40 || low > -40) throw new Exception($"Turns {top:0} a second, body {body:0.00}, {low:0} to {high:0}");
            }
    }

    static void Glasses()
    {
        for (int seed = 1; seed <= 12; seed++)
        {
            var him = new GrandpaPerch(new Random(seed));
            const float dt = 1 / 60f;
            float since = -1;
            int turns = 0;
            bool on = true;
            for (float t = 0; t < 200; t += dt)
            {
                him.Step(dt, viewer, her);
                // On his nose, or in the pocket.
                bool now = him.Chore == GrandpaChore.PutOn ? him.Age >= GrandpaPose.Seated : him.Chore == GrandpaChore.TakeOff ? him.Age < GrandpaPose.Lifted : him.Worn;
                if (now == on) continue;
                on = now;
                float took = t - since, wanted = now ? 0 : GrandpaPerch.Wearing;
                if (!now && since >= 0 && Math.Abs(took - wanted) > .1f) throw new Exception($"He wore them {took:0.0} seconds");
                if (now) { since = t; turns++; }
            }
            if (turns < 5) throw new Exception("Glasses " + turns);
            if (Pocket(seed) is var rest && Math.Abs(rest - GrandpaPerch.Pocketed) > .1f) throw new Exception($"They were in the pocket for {rest:0.0} seconds");
        }
        // Without the shape of the glasses he never reaches for them.
        var bare = new GrandpaPerch(new Random(5));
        for (float t = 0; t < 60; t += .02f) { bare.Step(.02f, viewer, her, false); if (bare.Chore is GrandpaChore.PutOn or GrandpaChore.TakeOff) throw new Exception("No glasses"); }
    }

    static float Pocket(int seed)
    {
        var him = new GrandpaPerch(new Random(seed));
        float from = -1;
        for (float t = 0; ; t += 1 / 60f)
        {
            if (t > 60) throw new Exception("They stay in the pocket");
            him.Step(1 / 60f, viewer, her);
            if (him.Chore == GrandpaChore.TakeOff && him.Age >= GrandpaPose.Stowed && from < 0) from = t;
            if (him.Chore == GrandpaChore.PutOn && him.Age >= GrandpaPose.Found) return t - from;
        }
    }

    // Everything comes up, nothing twice in a row, and never a hand over the glasses.
    static void Beats()
    {
        var him = new GrandpaPerch(new Random(9));
        var seen = new HashSet<GrandpaPerch.Beat>();
        var gestures = new HashSet<GrandpaChore>();
        var before = GrandpaPerch.Beat.None;
        for (float t = 0; t < 900; t += .02f)
        {
            him.Step(.02f, viewer, her);
            gestures.Add(him.Chore);
            if (him.Chore == GrandpaChore.Brow && him.Worn) throw new Exception("The hand over his glasses");
            if (him.Now == before) continue;
            before = him.Now;
            seen.Add(before);
        }
        if (seen.Count != Enum.GetValues<GrandpaPerch.Beat>().Length) throw new Exception("Only " + string.Join(", ", seen));
        foreach (var c in Enum.GetValues<GrandpaChore>()) if (gestures.Contains(c) == (c is GrandpaChore.Belly or >= GrandpaChore.Present)) throw new Exception("Gesture " + c);
    }
}
