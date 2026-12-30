using System;
using System.Collections.Generic;

namespace Orphans;

// What Granny does in the door of the main menu, over the motion the game gives her there. Mostly she is left alone;
// now and then she looks at whoever sits there and lets her hands speak. When Grandpa is there the two of them know of
// each other. Knows nothing of the engine, so that it can be tested.
internal sealed class GrannyPerch
{
    internal enum Beat : byte { Alone, Stare, Him, Sign, Answer }

    readonly Random random;
    float age, lasts = 2.2f, side, down, looks, speedS, speedD, answerIn = -1, tilt, lean, goalTilt, goalLean, nod;
    Beat last;
    GrannyChore before;
    bool his, hisLook;

    public Beat Now { get; private set; }
    public GrannyChore Chore { get; private set; }
    public float Age { get; private set; }
    // Where she looks, in degrees to her right and to the floor, and how much of that is not the game's own motion.
    public float Side => side;
    public float Down => down;
    public float Looks { get; private set; }
    public GrandpaPose.Bearing Bearing { get; private set; }
    // She has just begun to speak with her hands: somebody who sits beside her may look up.
    public bool Began { get; private set; }

    public GrannyPerch(Random random) => this.random = random;

    float Between(float a, float b) => a + (b - a) * random.NextSingle();

    // viewer and him: how far she would have to turn her head for whoever sits there and for Grandpa's face. chore: what
    // his hands do. sees: he looks at her. bat: she has it with her.
    public void Step(float dt, (float Side, float Down) viewer, (float Side, float Down)? him, GrandpaChore chore, bool sees, bool bat)
    {
        dt = Math.Min(dt, .1f);
        age += dt;
        Began = false;
        if (Chore != GrannyChore.None && (Age += dt) >= GrannyPose.Lasts(Chore)) { Chore = GrannyChore.None; Age = 0; age = lasts; }

        // He has begun something, or he shakes his head at her.
        bool busy = chore is not (GrandpaChore.None or GrandpaChore.PutOn or GrandpaChore.TakeOff);
        if (him != null && Now != Beat.Sign && Now != Beat.Answer && answerIn < 0)
        {
            if (sees && !hisLook && random.Next(3) > 0) answerIn = Between(.45f, .8f);
            else if (busy && !his && random.Next(5) < 2) { answerIn = Between(.4f, .9f); }
        }
        (his, hisLook) = (busy, sees);
        bool answers = false;
        if (answerIn >= 0 && (answerIn -= dt) < 0) { answerIn = -1; answers = him != null && Chore == GrannyChore.None; }
        if (answers) Answer(busy);
        else if (age >= lasts && Chore == GrannyChore.None) Next(him != null, busy, bat);

        var (toSide, toDown) = Now switch
        {
            Beat.Him => him ?? viewer,
            Beat.Answer => age < lasts * .62f || Chore != GrannyChore.None ? him ?? viewer : viewer,
            _ => viewer
        };
        nod = Now is Beat.Him && age > 1 ? 7 * MathF.Max(0, MathF.Sin((age - 1) * 5.2f)) * Math.Clamp((lasts - age) / .4f, 0, 1) : 0;
        looks = Now == Beat.Alone ? 0 : 1;
        // Out of her own motion and back into it without a jerk.
        Looks += Math.Clamp(looks - Looks, -1.4f * dt, 1.9f * dt);
        if (Looks <= .001f) (side, down, speedS, speedD) = (toSide, toDown, 0, 0);
        Ease(ref side, ref speedS, toSide, 6.5f, dt);
        Ease(ref down, ref speedD, toDown + nod, 8, dt);
        float body = 1 - MathF.Exp(-2.6f * dt);
        tilt += ((Now == Beat.Alone || Chore != GrannyChore.None ? 0 : goalTilt) - tilt) * body;
        lean += ((Now == Beat.Alone || Chore != GrannyChore.None ? 0 : goalLean) - lean) * body;
        Bearing = new(0, lean, 0, tilt, 0);
    }

    static void Ease(ref float at, ref float speed, float goal, float haste, float dt)
    {
        float e = MathF.Exp(-haste * dt), off = at - goal, k = (speed + haste * off) * dt;
        at = goal + (off + k) * e;
        speed = (speed - haste * k) * e;
    }

    void Begin(Beat beat, float time)
    {
        last = Now;
        Now = beat;
        age = 0;
        lasts = time;
        goalTilt = (random.Next(2) * 2 - 1) * Between(.05f, .2f);
        goalLean = Between(0, .09f);
    }

    void Sign(GrannyChore chore)
    {
        before = Chore = chore;
        Age = 0;
        Began = true;
        lasts = GrannyPose.Lasts(chore);
    }

    // To him: what does he shake his head for, or what is he waving about.
    void Answer(bool busy)
    {
        Begin(Beat.Answer, Between(1.8f, 2.6f));
        if (busy && random.Next(2) == 0) return;
        var all = new List<GrannyChore> { GrannyChore.Wag, GrannyChore.Fist, GrannyChore.Hush, GrannyChore.Cackle, GrannyChore.Thumb };
        all.Remove(before);
        Sign(all[random.Next(all.Count)]);
    }

    void Next(bool him, bool busy, bool bat)
    {
        // After every sign she is left alone for a while.
        if (Now is Beat.Sign or Beat.Answer) { Begin(Beat.Alone, Between(2.6f, 5.5f)); return; }
        int pick = random.Next(10);
        if (Now == Beat.Alone && last is Beat.Stare or Beat.Him) pick = 9;
        // Two at once would be a shouting match. Mostly she lets him finish.
        if (pick >= 4 && busy && random.Next(4) > 0) pick = 0;
        if (pick < 3 || pick == 3 && !him) Begin(Now == Beat.Stare ? Beat.Alone : Beat.Stare, Between(1.6f, 3));
        else if (pick == 3) Begin(Beat.Him, Between(2, 2.8f));
        else
        {
            var all = new List<GrannyChore>
            {
                GrannyChore.Hush, GrannyChore.Wag, GrannyChore.Ripple, GrannyChore.Kiss, GrannyChore.Count, GrannyChore.Claw, GrannyChore.Cackle, GrannyChore.Hair,
                GrannyChore.Thumb, GrannyChore.Fist, GrannyChore.Neck, GrannyChore.Pat, GrannyChore.Rest, GrannyChore.Aim, GrannyChore.Bow
            };
            all.RemoveAll(c => c == before || !bat && GrannyPose.Bats(c));
            Begin(Beat.Sign, 0);
            Sign(all[random.Next(all.Count)]);
        }
    }
}
