using System;
using System.Collections.Generic;

namespace Orphans;

// What the two of them do beside the last words of a game. They look at each other, then at whoever sits there, and do
// something together, never the same twice in a row. The words do not stay long, so they begin at once. The first thing he
// does there is always the same, but nobody knows when: he takes his black glasses out of the pocket and puts them on.
// Knows nothing of the engine, so that it can be tested.
internal sealed class EndingDuet
{
    // What he does, what she does, how often, whether he shakes his head and what he says.
    readonly record struct Pair(GrandpaChore His, GrannyChore Hers, int Often = 3, bool Shakes = false, GrandpaLine Line = GrandpaLine.None);

    static readonly Pair[] caught =
    {
        // Ladies and gentlemen: the last words.
        new(GrandpaChore.Present, GrannyChore.Present, 5),
        // Rifle and bat on the shoulder.
        new(GrandpaChore.Rest, GrannyChore.Rest, 5),
        new(GrandpaChore.Thumb, GrannyChore.Thumb, 4),
        new(GrandpaChore.Throat, GrannyChore.Hush, 4, Line: GrandpaLine.Laugh2),
        // Five days, and time is up.
        new(GrandpaChore.Watch, GrannyChore.Count, 4),
        new(GrandpaChore.PutOn, GrannyChore.Pat, 5),
        new(GrandpaChore.Salute, GrannyChore.Kiss, 4),
        new(GrandpaChore.Belly, GrannyChore.Cackle, 4, Line: GrandpaLine.Laugh1),
        new(GrandpaChore.None, GrannyChore.Wag, 3, Shakes: true),
        new(GrandpaChore.Wave, GrannyChore.Ripple, 4),
        new(GrandpaChore.Dust, GrannyChore.Hair, 4),
        new(GrandpaChore.Point, GrannyChore.Aim, 4),
        // Once more?
        new(GrandpaChore.Beckon, GrannyChore.Claw, 3),
        new(GrandpaChore.Salute, GrannyChore.Bow, 3),
        new(GrandpaChore.Chin, GrannyChore.Neck, 2)
    };
    // Somebody got away from them.
    static readonly Pair[] escaped =
    {
        new(GrandpaChore.Brow, GrannyChore.Fist, 5),
        new(GrandpaChore.None, GrannyChore.Wag, 4, Shakes: true),
        new(GrandpaChore.Watch, GrannyChore.Neck, 3),
        new(GrandpaChore.Point, GrannyChore.Aim, 4),
        new(GrandpaChore.Beckon, GrannyChore.Claw, 4),
        new(GrandpaChore.Halt, GrannyChore.Fist, 2),
        new(GrandpaChore.TakeOff, GrannyChore.Pat, 4),
        new(GrandpaChore.Salute, GrannyChore.Thumb, 3)
    };

    readonly Random random;
    readonly Pair[] all;
    readonly bool him, bat, glasses;
    int last = -1;
    // A little brisker than elsewhere, so that they sit on his nose before the words fade.
    const float Brisk = 1.4f;
    float age, lasts = .3f, his, hers, over, pace = 1, says;
    bool glance, said, promised;
    Pair now;
    bool resting = true;

    public GrandpaChore Chore { get; private set; }
    public float Age { get; private set; }
    public bool Worn { get; private set; }
    public GrannyChore Sign { get; private set; }
    public float SignAge { get; private set; }
    // How far they look past whoever sits there, in degrees: he to his right, she to her right.
    public float HisSide { get; private set; }
    public float HisDown { get; private set; }
    public float HerSide { get; private set; }
    public int Done { get; private set; }

    // bat: she has it with her. glasses: there is a pair for him.
    public EndingDuet(Random random, bool lost, bool him, bool bat, bool glasses = true)
    {
        this.random = random;
        (this.him, this.bat, this.glasses) = (him, bat, glasses);
        all = lost ? caught : escaped;
        promised = him && glasses;
        if (promised) glance = false; else (glance, lasts) = (him, .5f);
    }

    float Between(float a, float b) => a + (b - a) * random.NextSingle();

    // What he says at this moment.
    public GrandpaLine Step(float dt)
    {
        age += dt;
        if (age >= lasts) Next();
        var line = GrandpaLine.None;
        Chore = GrandpaChore.None;
        Sign = GrannyChore.None;
        Age = SignAge = 0;
        float goalHis = 0, goalHers = 0, down = 0;
        if (resting)
        {
            if (glance && age < lasts * .62f) (goalHis, goalHers) = (48, -52);
        }
        else
        {
            float a = age - his, b = age - hers;
            if (a >= 0 && a * pace < GrandpaPose.Lasts(now.His)) (Chore, Age) = (now.His, a * pace);
            // Until then he watches what she is doing.
            if (pace > 1 && a < -.3f) goalHis = 48;
            if (b >= 0 && b < GrannyPose.Lasts(now.Hers)) (Sign, SignAge) = (now.Hers, b);
            if (now.Shakes)
            {
                float calm = Math.Clamp(Math.Min(age - .4f, lasts - .4f - age) / .3f, 0, 1);
                goalHis = 17 * calm * MathF.Sin(age * 6.5f);
                down = 3 * calm;
            }
            if (!said && now.Line != GrandpaLine.None && age > his + says) { said = true; line = now.Line; }
        }
        // His neck is eased by whoever moves him. Hers is eased here.
        HisSide = goalHis;
        HisDown = down;
        over += (goalHers - over) * (1 - MathF.Exp(-9 * dt));
        HerSide = over;
        return him ? line : GrandpaLine.None;
    }

    void Next()
    {
        age = 0;
        if (!resting)
        {
            if (now.His is GrandpaChore.PutOn or GrandpaChore.TakeOff) Worn = now.His == GrandpaChore.PutOn;
            resting = true;
            glance = him && random.Next(3) > 0;
            lasts = glance ? Between(1, 1.5f) : Between(.5f, .9f);
            return;
        }
        Span<int> weight = stackalloc int[all.Length];
        int sum = 0;
        for (int i = 0; i < all.Length; i++) sum += weight[i] = last >= 0 && (all[i].Hers == now.Hers || all[i].His == now.His) || !Fits(all[i]) ? 0 : all[i].Often;
        int pick = random.Next(sum), at = 0;
        while (pick >= weight[at]) pick -= weight[at++];
        last = at;
        now = all[at];
        (pace, says) = (1, .35f);
        resting = said = false;
        Done++;
        // One of them is a moment earlier than the other, as people are.
        his = Between(0, .22f);
        if (promised)
        {
            promised = false;
            now = now with { His = GrandpaChore.PutOn, Shakes = false, Line = all == caught && random.Next(2) == 0 ? GrandpaLine.Laugh2 : GrandpaLine.None };
            (pace, his, says) = (Brisk, Between(0, 1.1f), GrandpaPose.Seated / Brisk);
        }
        hers = random.Next(2) == 0 ? 0 : Between(0, .22f);
        lasts = MathF.Max(him ? his + GrandpaPose.Lasts(now.His) / pace : 0, hers + GrannyPose.Lasts(now.Hers));
    }

    bool Fits(Pair pair) => (bat || !GrannyPose.Bats(pair.Hers)) && (!him || pair.His switch
    {
        GrandpaChore.PutOn => glasses && !Worn, GrandpaChore.TakeOff => glasses && Worn,
        // The hand over his eyes, but not over his glasses.
        GrandpaChore.Brow => !Worn,
        _ => true
    });
}
