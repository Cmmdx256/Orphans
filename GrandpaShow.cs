using System;

namespace Orphans;

// What Grandpa does in front of the camera when a game is over: one thing after another, never the same one
// twice in a row, and another order every time. Knows nothing of the game, so that it can be tested.
internal sealed class GrandpaShow
{
    internal enum Act : byte { Rest, PutOn, TakeOff, Salute, Beckon, Throat, Wave, Watch, Shake, Nod, Laugh, Brow, Chin }

    readonly Random random;
    readonly bool lost;
    Act last = Act.Rest;
    float lookFor, lasts, side, down;
    bool said;

    public Act Now { get; private set; }
    public float Age { get; private set; }
    public bool Worn { get; private set; }
    public GrandpaChore Chore => Now switch
    {
        Act.PutOn => GrandpaChore.PutOn, Act.TakeOff => GrandpaChore.TakeOff, Act.Salute => GrandpaChore.Salute, Act.Beckon => GrandpaChore.Beckon,
        Act.Throat => GrandpaChore.Throat, Act.Wave => GrandpaChore.Wave, Act.Watch => GrandpaChore.Watch,
        Act.Laugh => GrandpaChore.Belly, Act.Brow => GrandpaChore.Brow, Act.Chin => GrandpaChore.Chin, _ => GrandpaChore.None
    };
    // He stands there. The rifle stays down: nobody is left to shoot at.
    public GrandpaMotion Motion => GrandpaMotion.Roam;
    // The age of what his hand does.
    public float Shown => Age;
    // How far he looks past whoever sits in front of the screen, in degrees.
    public float Side { get; private set; }
    public float Down { get; private set; }

    // lost: they are caught. Otherwise somebody got away from him.
    public GrandpaShow(Random random, bool lost)
    {
        this.random = random;
        this.lost = lost;
        Worn = !lost && random.Next(2) == 0;
        lasts = .5f;
    }

    // What he says at this moment.
    public GrandpaLine Step(float dt)
    {
        Age += dt;
        if (Age >= lasts) Next();
        if (Now == Act.Rest && (lookFor -= dt) <= 0)
        {
            bool viewer = random.Next(3) > 0;
            side = viewer ? 0 : (random.Next(2) * 2 - 1) * (18 + 22 * random.NextSingle());
            down = viewer ? 0 : 8 * random.NextSingle() - 3;
            lookFor = .7f + random.NextSingle();
        }
        if (Now != Act.Rest) side = down = 0;
        float calm = Math.Clamp(Math.Min(Age, lasts - Age) / .3f, 0, 1);
        Side = side + (Now == Act.Shake ? 17 * calm * MathF.Sin(Age * 6.5f) : 0);
        Down = down + Now switch
        {
            Act.Nod => 9 * calm * MathF.Abs(MathF.Sin(Age * 4.2f)),
            _ => 0
        };

        var line = GrandpaLine.None;
        if (!said && Age > .3f && Now is (Act.Laugh or Act.Throat))
        {
            said = true;
            line = Laugh();
        }
        return line;
    }

    GrandpaLine Laugh() => random.Next(2) == 0 ? GrandpaLine.Laugh1 : GrandpaLine.Laugh2;

    void Next()
    {
        if (Now is Act.PutOn or Act.TakeOff) Worn = Now == Act.PutOn;
        Age = 0;
        said = false;
        if (Now != Act.Rest)
        {
            last = Now;
            Now = Act.Rest;
            lookFor = 0;
            lasts = .5f + .9f * random.NextSingle();
            return;
        }
        Span<int> weight = stackalloc int[13];
        for (int i = 1; i < weight.Length; i++) weight[i] = Weight((Act)i);
        weight[(int)last] = 0;
        int all = 0;
        foreach (int w in weight) all += w;
        int pick = random.Next(all), at = 0;
        while (pick >= weight[at]) pick -= weight[at++];
        Now = (Act)at;
        lasts = Now switch
        {
            Act.Shake => 2f,
            Act.Nod => 1.6f,
            _ => GrandpaPose.Lasts(Chore)
        };
    }

    // The glasses first of all. He is pleased when they are caught and has to swallow it when they are gone.
    int Weight(Act act) => act switch
    {
        Act.PutOn => Worn ? 0 : lost ? 7 : 3,
        Act.TakeOff => !Worn ? 0 : lost ? 1 : 5,
        Act.Salute => lost ? 2 : 4,
        Act.Beckon => lost ? 2 : 3,
        Act.Throat => lost ? 4 : 1,
        Act.Wave => lost ? 2 : 3,
        Act.Watch => 4,
        Act.Shake => lost ? 1 : 4,
        Act.Nod => lost ? 2 : 1,
        Act.Laugh => lost ? 4 : 0,
        // The hand over his eyes, but not over his glasses.
        Act.Brow => lost || Worn ? 0 : 5,
        Act.Chin => lost ? 2 : 3,
        _ => 0
    };
}
