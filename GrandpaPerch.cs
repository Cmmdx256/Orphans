using System;
using System.Collections.Generic;

namespace Orphans;

// What Grandpa does on the stairs of the main menu. Like her he hardly moves for a while, then something has his
// whole attention. The eyes lead, the chest and the shoulders come after them, and what his hands do is what he does
// at the end of a game. Knows nothing of the engine, so that it can be tested.
internal sealed class GrandpaPerch
{
    // So long he has the glasses on his nose, and so long in his pocket.
    internal const float Wearing = 10, Pocketed = 20;

    internal enum Beat : byte { None, Drift, Snap, Viewer, Weary, Her, Shift, Gesture }

    // From a moment on: where he looks, how fast he gets there, and how he holds himself. Over is the time the eyes
    // wander there at one pace instead of going at once. Degrees, and radians for the body.
    readonly record struct Cue(float At, float Side, float Down, float Haste, float Over = 0, float Lean = 0, float Roll = 0, float Tilt = 0, float Lift = 0, float Share = .36f);

    // It goes to a place without a corner in its way and without passing it.
    struct Ease
    {
        public float At, Speed;
        public void To(float goal, float haste, float dt)
        {
            float e = MathF.Exp(-haste * dt), off = At - goal, k = (Speed + haste * off) * dt;
            At = goal + (off + k) * e;
            Speed = (Speed - haste * k) * e;
        }
    }

    readonly Random random;
    readonly List<Cue> cues = new();
    Ease side, down, twist, lean, roll, tilt, lift, haste, share;
    float age, lasts = .6f, from, fromDown, glassesIn = Wearing - GrandpaPose.Lifted, clock, stir, stirSide, stirDown;
    int cue;
    Beat last;

    public Beat Now { get; private set; }
    public GrandpaChore Chore { get; private set; }
    public float Age { get; private set; }
    public bool Worn { get; private set; } = true;
    // Where he looks, in degrees from straight ahead: to his right and to the floor.
    public float Side { get; private set; }
    public float Down { get; private set; }
    public GrandpaPose.Bearing Bearing { get; private set; }

    public GrandpaPerch(Random random)
    {
        this.random = random;
        haste.At = 5;
        share.At = .36f;
        cues.Add(new(0, 0, 3, 3));
    }

    float Between(float a, float b) => a + (b - a) * random.NextSingle();
    float Either() => random.Next(2) * 2 - 1;

    // viewer: whoever sits in front of the screen. her: Granny's face. Both as he would have to look for them.
    public void Step(float dt, (float Side, float Down) viewer, (float Side, float Down) her, bool glasses = true)
    {
        dt = Math.Min(dt, .1f);
        clock += dt;
        age += dt;
        glassesIn -= dt;
        if (Chore != GrandpaChore.None)
        {
            Age += dt;
            if (Age >= GrandpaPose.Lasts(Chore)) Finish();
        }
        if (Chore == GrandpaChore.None && glasses && glassesIn <= 0)
        {
            Chore = Worn ? GrandpaChore.TakeOff : GrandpaChore.PutOn;
            Age = age = 0;
            Now = Beat.None;
            // The glasses themselves say where he looks.
            Say(GrandpaPose.Lasts(Chore), new Cue(0, 4, 5, 3.5f, Lean: .03f));
        }
        else if (age >= lasts && Chore == GrandpaChore.None) Next(viewer, her);

        while (cue + 1 < cues.Count && age >= cues[cue + 1].At) { cue++; from = side.At; fromDown = down.At; }
        var c = cues[cue];
        float t = c.Over > 0 ? Math.Clamp((age - c.At) / c.Over, 0, 1) : 1;
        // The eyes never rest on one spot: a slow drift, and a small jump now and then.
        if ((stir -= dt) <= 0)
        {
            stir = Between(.45f, 1.5f);
            stirSide = Between(.9f, 2.4f) * (stirSide > 0 ? -1 : 1);
            stirDown = Between(-1.3f, 1.3f);
        }
        float wander = 1.1f * MathF.Sin(clock * .61f) + .6f * MathF.Sin(clock * 1.37f + 1.9f), nodding = .7f * MathF.Sin(clock * .83f + .6f) + .35f * MathF.Sin(clock * 1.71f);
        // How fast he turns changes gently as well, or every change of mind would be a jerk.
        haste.To(c.Haste, 16, dt);
        share.To(c.Share, 5, dt);
        side.To(Math.Clamp(from + (c.Side - from) * t + stirSide + wander, -72, 72), haste.At, dt);
        down.To(Math.Clamp(fromDown + (c.Down - fromDown) * t + stirDown + nodding, -22, 34), haste.At * .85f, dt);
        // The chest follows the head and not his thoughts, so it always comes a little later.
        twist.To(side.At * share.At, Math.Max(2.2f, haste.At * .62f), dt);
        float body = Math.Clamp(haste.At * .5f, 1.6f, 4);
        lean.To(.055f + c.Lean + .012f * MathF.Sin(clock * .43f), body, dt);
        // Whoever turns his head puts his weight there, and lays the head a little over.
        roll.To(c.Roll + twist.At * .0013f, body, dt);
        tilt.To(c.Tilt - side.At * .0011f, Math.Min(6, haste.At * .7f), dt);
        lift.To(c.Lift, body * 1.2f, dt);
        Side = side.At;
        Down = down.At;
        Bearing = new(twist.At * MathF.PI / 180, lean.At, roll.At, tilt.At, lift.At);
    }

    void Finish()
    {
        if (Chore is GrandpaChore.PutOn or GrandpaChore.TakeOff)
        {
            Worn = Chore == GrandpaChore.PutOn;
            // Counted from the moment they sat on his nose, or were in the pocket.
            glassesIn = Worn ? Wearing - (GrandpaPose.PutOn - GrandpaPose.Seated) - GrandpaPose.Lifted
                : Pocketed - (GrandpaPose.TakeOff - GrandpaPose.Stowed) - GrandpaPose.Found;
        }
        Chore = GrandpaChore.None;
        Age = 0;
        age = lasts;
    }

    void Say(float time, params Cue[] what)
    {
        cues.Clear();
        cues.AddRange(what);
        cue = 0;
        age = 0;
        lasts = time;
        from = side.At;
        fromDown = down.At;
    }

    void Next((float Side, float Down) viewer, (float Side, float Down) her)
    {
        last = Now == Beat.None ? last : Now;
        var gesture = Gesture();
        Span<int> weight = stackalloc int[] { 0, 5, 5, 4, 2, 3, 2, gesture == GrandpaChore.None ? 0 : 7 };
        weight[(int)last] = 0;
        int all = 0;
        foreach (int w in weight) all += w;
        int pick = random.Next(all), at = 0;
        while (pick >= weight[at]) pick -= weight[at++];
        Now = (Beat)at;
        // Away from where he looks now.
        float way = MathF.Abs(side.At) > 14 ? -MathF.Sign(side.At) : Either(), here = side.At;
        switch (Now)
        {
            case Beat.Drift:
            {
                // Along the wall, slowly, as if he counted something.
                float over = Between(3.2f, 4.8f), end = way * Between(30, 52);
                Say(over + Between(.5f, 1.1f), new Cue(0, end, Between(-4, 8), 3.2f, over, Lean: .02f, Roll: way * .02f, Share: .42f));
                break;
            }
            case Beat.Snap:
            {
                // He has heard something. For a moment nothing moves, then all of him turns at once.
                float to = way * Between(50, 68), still = Between(.35f, .8f), stare = Between(1, 1.9f), back = Between(1.5f, 2.3f);
                Say(still + stare + back + .5f,
                    new Cue(0, here - way * 5, 7, 3.4f, still, Lean: .03f, Lift: .02f),
                    new Cue(still, to, -3, 10.5f, Lean: -.02f, Roll: way * .035f, Lift: .045f, Share: .46f),
                    new Cue(still + stare * .55f, to + Between(-7, 7), Between(-5, 4), 7, Lean: -.02f, Roll: way * .035f, Tilt: way * .05f, Lift: .03f, Share: .46f),
                    new Cue(still + stare, way * Between(3, 12), 5, 2.8f, back, Lean: .03f));
                break;
            }
            case Beat.Viewer:
            {
                // He looks at whoever sits there, and lays his head to one side.
                float one = Between(1.1f, 1.8f), two = Between(1.2f, 2.2f), over = Either();
                Say(one + two + .4f,
                    new Cue(0, viewer.Side, viewer.Down, 5.2f, Lean: .03f),
                    new Cue(one * .5f, viewer.Side, viewer.Down + 2, 3.4f, Lean: .1f, Tilt: over * .17f),
                    new Cue(one + .3f, viewer.Side, viewer.Down + 4, 3, Lean: .12f, Tilt: over * Between(-.1f, .19f), Lift: .02f));
                break;
            }
            case Beat.Weary:
            {
                // A deep breath, and the shoulders fall.
                float off = way * Between(6, 16);
                Say(4.7f,
                    new Cue(0, off, 21, 2.7f, Lean: .07f),
                    new Cue(1.2f, off, 13, 2.6f, Lean: -.03f, Lift: .075f),
                    new Cue(2.15f, off * .6f, 28, 2.9f, Lean: .13f, Lift: -.05f),
                    new Cue(3.5f, 0, 5, 2.5f, Lean: .03f));
                break;
            }
            case Beat.Her:
            {
                // A look at her, and he shakes his head.
                float then = Between(.9f, 1.4f);
                Say(then + 2.6f,
                    new Cue(0, her.Side, her.Down, 5.6f, Tilt: .05f, Share: .4f),
                    new Cue(then, her.Side * .62f - 8, 9, 7.5f, Lean: .03f),
                    new Cue(then + .27f, her.Side * .62f + 8, 11, 8.5f, Lean: .04f),
                    new Cue(then + .55f, her.Side * .62f - 7, 12, 8.5f, Lean: .05f),
                    new Cue(then + .83f, her.Side * .6f + 3, 12, 6, Lean: .05f),
                    new Cue(then + 1.25f, -MathF.Sign(her.Side) * Between(8, 20), 7, 3, Lean: .03f));
                break;
            }
            case Beat.Shift:
            {
                // From one side of the hard step to the other.
                float to = roll.At > .01f ? -1 : roll.At < -.01f ? 1 : Either();
                Say(3.4f,
                    new Cue(0, here * .5f, 14, 3.2f, Lean: .15f, Lift: .03f),
                    new Cue(.7f, to * 9, 12, 3.4f, Lean: .16f, Roll: to * .085f, Tilt: -to * .05f, Lift: .04f),
                    new Cue(1.7f, to * Between(10, 24), 3, 2.9f, Lean: .02f, Roll: to * .05f));
                break;
            }
            case Beat.Gesture:
            {
                Chore = gesture;
                Age = 0;
                float time = GrandpaPose.Lasts(gesture);
                bool his = gesture is GrandpaChore.Brow or GrandpaChore.Chin;
                Say(time, his ? new[] { new Cue(0, here * .4f, 8, 3), new Cue(time * .55f, way * Between(6, 18), 6, 2.6f, Lean: .02f) }
                    : new[] { new Cue(0, viewer.Side, viewer.Down, 5.4f, Lean: .02f) });
                break;
            }
        }
    }

    // She has begun to do something beside him. Often he looks up, at her and then at whoever it is meant for.
    public void Notice((float Side, float Down) her)
    {
        if (Chore != GrandpaChore.None || Now == Beat.Her || glassesIn < 3 || random.Next(5) < 2) return;
        Now = Beat.Snap;
        Say(3, new Cue(0, side.At, down.At, 4), new Cue(Between(.25f, .6f), her.Side, her.Down, 6.2f, Tilt: .06f, Share: .4f),
            new Cue(Between(1.7f, 2.1f), 0, 5, 3.4f, Lean: .03f));
    }

    // What there is still time for before it is the turn of the glasses. The hand over his eyes would touch them.
    GrandpaChore Gesture()
    {
        var all = new List<GrandpaChore> { GrandpaChore.Salute, GrandpaChore.Beckon, GrandpaChore.Throat, GrandpaChore.Wave, GrandpaChore.Watch, GrandpaChore.Chin };
        if (!Worn) all.Add(GrandpaChore.Brow);
        all.RemoveAll(c => GrandpaPose.Lasts(c) + .7f > glassesIn || c == before);
        if (all.Count == 0) return GrandpaChore.None;
        return before = all[random.Next(all.Count)];
    }
    GrandpaChore before;
}
