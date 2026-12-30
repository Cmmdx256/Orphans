using System;
using System.Numerics;
using static System.MathF;

namespace Orphans;

// What she does in front of a camera, in the main menu and when a game is over. None of it goes over the wire.
internal enum GrannyChore : byte { None, Hush, Wag, Ripple, Kiss, Count, Claw, Cackle, Hair, Thumb, Present, Bow, Fist, Neck, Pat, Rest, Aim }

// Her hands: the left one is free, in the right one is the bat.
internal sealed partial class GrannyPose
{
    public static float Lasts(GrannyChore chore) => chore switch
    {
        GrannyChore.Hush => 4f, GrannyChore.Wag => 3.9f, GrannyChore.Ripple => 3.8f, GrannyChore.Kiss => 3.7f, GrannyChore.Count => 4.3f,
        GrannyChore.Claw => 4f, GrannyChore.Cackle => 3.9f, GrannyChore.Hair => 3.9f, GrannyChore.Thumb => 3.7f, GrannyChore.Present => 4f,
        GrannyChore.Bow => 4.1f, GrannyChore.Fist => 3.5f, GrannyChore.Neck => 3.9f, GrannyChore.Pat => 4f, GrannyChore.Rest => 4.4f, GrannyChore.Aim => 4.2f, _ => 0
    };
    // For these she needs the bat.
    public static bool Bats(GrannyChore chore) => chore is GrannyChore.Pat or GrannyChore.Rest or GrannyChore.Aim;

    // What of the hand is at a place: the wrist, the middle of the palm, the ends of the straight fingers, the end of the first one.
    enum Hold : byte { Wrist, Palm, Tips, Point }
    static Vector3 Contact(Hold hold) => hold switch { Hold.Palm => new(-.24f, .05f, 0), Hold.Tips => new(-.46f, .02f, 0), Hold.Point => new(-.455f, .02f, -.08f), _ => default };
    // Where it is at a time, the way its fingers point and the way the palm looks. A stop is a moment it rests.
    readonly record struct Key(float At, bool Head, Vector3 At_, Vector3 Fingers, Vector3 Palm, bool Stop, Hold Hold = Hold.Palm);
    // The same for the right hand: where it holds the bat, which way the bat points and where the palm looks.
    readonly record struct Swing(float At, Vector3 Grip, Vector3 Bat, Vector3 Palm, bool Stop);

    // How far the four fingers are bent, joint after joint from the first finger to the little one, how far they are
    // spread, and the two bones of the thumb seen from the hand: along the fingers, to the palm and to its own side.
    sealed record Shape(float[] Bent, float Fan, Vector3 Thumb, Vector3 End);
    static readonly Shape
        open = new(new[] { .04f, .08f, .02f, .07f, .05f, .1f, .1f, .14f }, 1.5f, new(.55f, .1f, .8f), new(.7f, .1f, .68f)),
        flat = new(new[] { .06f, .08f, .05f, .07f, .06f, .09f, .09f, .12f }, .3f, new(.86f, .2f, .45f), new(.95f, .15f, .25f)),
        point = new(new[] { .02f, .05f, 1.45f, 1.65f, 1.5f, 1.65f, 1.5f, 1.65f }, 0, new(.75f, .62f, .1f), new(.6f, .72f, -.35f)),
        claw = new(new[] { .3f, .95f, .28f, .95f, .32f, 1f, .4f, 1.05f }, 1.3f, new(.6f, .5f, .62f), new(.8f, .55f, .1f)),
        fist = new(new[] { 1.45f, 1.7f, 1.5f, 1.7f, 1.5f, 1.7f, 1.5f, 1.7f }, 0, new(.72f, .66f, .1f), new(.5f, .72f, -.45f)),
        thumb = new(new[] { 1.45f, 1.7f, 1.5f, 1.7f, 1.5f, 1.7f, 1.5f, 1.7f }, 0, new(.2f, .05f, .98f), new(.08f, -.05f, 1f)),
        cup = new(new[] { .3f, .4f, .3f, .4f, .34f, .45f, .4f, .5f }, .5f, new(.7f, .45f, .5f), new(.85f, .4f, .2f));

    // Comes and goes within a gesture.
    static float During(float age, float from, float to, float ease = .35f) => Smooth((age - from) / ease) * (1 - Smooth((age - to + ease) / ease));

    void Act(float age, float lasts)
    {
        float e = During(age, 0, lasts, .6f);
        switch (Chore)
        {
            case GrannyChore.Hush:
                Body(.16f * e, 0, 0, .05f * e, -.12f * e, .05f * e * Sin(age * 1.7f), .05f * e);
                break;
            case GrannyChore.Wag:
            {
                float swing = Sin((age - .8f) * 11) * During(age, .8f, 3.2f, .2f);
                Body(.07f * e, -.02f * swing, .05f * e, .05f * e, .05f * e, -.13f * swing, .03f * e);
                break;
            }
            case GrannyChore.Ripple:
                Body(.04f * e, .06f * e, 0, -.03f * e, .22f * e, 0, .06f * e);
                break;
            case GrannyChore.Kiss:
            {
                float give = During(age, 1.35f, 2.9f, .3f);
                Body(.05f * e + .13f * give, 0, -.1f * give, .12f * e - .22f * give, .1f * e, 0, .05f * e);
                break;
            }
            case GrannyChore.Count:
            {
                // A nod with every finger that goes.
                float nod = 0;
                for (int i = 0; i < 5; i++) nod += Exp(-Pow((age - Folded(i) - .06f) / .09f, 2));
                Body(.03f * e, .02f * e, .04f * e, .02f * e + .07f * nod, .04f * e, 0, .02f * e);
                break;
            }
            case GrannyChore.Claw:
                Body(.2f * e, .03f * e, .1f * e, -.04f * e, .1f * e, 0, .07f * e);
                break;
            case GrannyChore.Cackle:
            {
                float shake = During(age, .5f, lasts - .4f, .4f) * (1 - .4f * Clamp01((age - 1.5f) / 1.5f)), beat = Sin(age * 25);
                float back = .5f + .5f * Sin(age * 2.4f - 1);
                Body((.14f - .26f * back) * e + .02f * shake * beat, .03f * e * Sin(age * 1.9f), 0, (-.2f * back + .02f) * e + .03f * shake * Sin(age * 25 - .8f), .05f * e * Sin(age * 2.1f), 0, .04f * shake * (1 + beat));
                break;
            }
            case GrannyChore.Hair:
            {
                float toss = During(age, 2.6f, 3.6f, .3f);
                Body(-.02f * e, -.05f * e, .06f * e, .03f * e - .12f * toss, -.17f * e + .1f * toss, .18f * e * (1 - toss));
                break;
            }
            case GrannyChore.Thumb:
            {
                float gone = During(age, 1.25f, lasts, .3f);
                Body(.03f * e, 0, .08f * e, -.12f * e + .2f * gone, .06f * e, .08f * gone * Sin((age - 1.5f) * 4), .02f * e);
                break;
            }
            case GrannyChore.Present:
                Body(-.03f * e, .1f * e, -.2f * e, -.05f * e, .08f * e, 0, .02f * e);
                break;
            case GrannyChore.Bow:
            {
                float low = During(age, .75f, 3.1f, .7f);
                Body(.95f * low, 0, .05f * e, .55f * low, 0, 0, .02f * e);
                break;
            }
            case GrannyChore.Fist:
            {
                float shake = Sin(age * 27) * During(age, .7f, 2.9f, .3f);
                Body(.17f * e + .015f * shake, 0, .08f * e, -.06f * e, .02f * shake, .03f * shake, .06f * e);
                break;
            }
            case GrannyChore.Neck:
            {
                // To one side until it cracks, then to the other, and the shoulders come round after it.
                float one = During(age, .3f, 1.5f, .45f), two = During(age, 1.55f, 2.9f, .45f), crack = Exp(-Pow((age - 1.05f) / .05f, 2)) - Exp(-Pow((age - 2.35f) / .05f, 2));
                float round = During(age, 2.5f, lasts, .4f);
                Body(.03f * e + .04f * round, .05f * (one - two), 0, .04f * (one + two), .42f * (one - two) + .13f * crack, .1f * (two - one), .09f * round);
                break;
            }
            case GrannyChore.Pat:
            {
                float hit = 0;
                foreach (float at in pats) hit += Exp(-Pow((age - at - .05f) / .08f, 2));
                Body(.05f * e, .03f * e, 0, .08f * e - .06f * hit, .06f * e, 0, .015f * hit);
                break;
            }
            case GrannyChore.Rest:
                Body(-.09f * e, .07f * e, -.12f * e, -.1f * e, .07f * e, 0, .02f * e);
                break;
            case GrannyChore.Aim:
            {
                float far = During(age, .7f, 3.4f, .45f);
                Body(.06f * far, 0, -.3f * far, 0, .1f * far, .24f * far, .02f * e);
                break;
            }
        }
    }

    // The bat meets the palm at these moments.
    static readonly float[] pats = { 1f, 1.65f, 2.3f, 2.95f };
    // The thumb goes first, then from the little finger to the first one: five days.
    static float Folded(int day) => .95f + .42f * day;

    static readonly Key[] hush =
    {
        new(.8f, true, new(.03f, 4.29f, .385f), new(.2f, .97f, -.12f), new(.93f, -.1f, -.3f), true, Hold.Point),
        new(3f, true, new(.03f, 4.29f, .385f), new(.2f, .97f, -.12f), new(.93f, -.1f, -.3f), true, Hold.Point)
    };
    static readonly Key[] wag =
    {
        new(.8f, false, new(-.5f, 3.95f, .95f), new(0, .98f, .12f), new(.1f, -.12f, .98f), true),
        new(3.1f, false, new(-.5f, 3.95f, .95f), new(0, .98f, .12f), new(.1f, -.12f, .98f), true)
    };
    static readonly Key[] ripple =
    {
        new(.8f, false, new(-.72f, 4.3f, .72f), new(-.06f, .98f, .1f), new(.15f, -.1f, .98f), true),
        new(3f, false, new(-.7f, 4.28f, .74f), new(-.02f, .98f, .1f), new(.15f, -.1f, .98f), true)
    };
    static readonly Key[] kiss =
    {
        new(.75f, true, new(-.02f, 4.1f, .4f), new(.55f, .8f, -.2f), new(.35f, -.05f, -.95f), true, Hold.Tips),
        new(1.3f, true, new(-.02f, 4.1f, .39f), new(.55f, .8f, -.2f), new(.35f, -.05f, -.95f), true, Hold.Tips),
        new(1.75f, false, new(-.42f, 3.98f, 1.3f), new(.05f, .25f, .97f), new(.1f, .96f, -.25f), true),
        new(2.8f, false, new(-.45f, 3.95f, 1.36f), new(-.05f, .15f, .98f), new(.1f, .98f, -.15f), true)
    };
    static readonly Key[] count =
    {
        new(.75f, false, new(-.62f, 4.18f, .82f), new(-.05f, .98f, .1f), new(.1f, -.1f, .98f), true),
        new(3.4f, false, new(-.6f, 4.12f, .85f), new(-.02f, .98f, .12f), new(.1f, -.12f, .98f), true)
    };
    static readonly Key[] claw_ =
    {
        new(.85f, false, new(-.4f, 3.5f, 1.25f), new(.12f, .3f, .95f), new(.12f, .94f, -.32f), true),
        new(3.2f, false, new(-.38f, 3.54f, 1.22f), new(.12f, .34f, .93f), new(.12f, .92f, -.36f), true)
    };
    static readonly Key[] cackle =
    {
        new(.7f, true, new(-.1f, 3.98f, .46f), new(.72f, .68f, -.05f), new(.3f, -.25f, -.92f), true),
        new(3.1f, true, new(-.1f, 3.97f, .47f), new(.72f, .68f, -.05f), new(.3f, -.25f, -.92f), true)
    };
    static readonly Key[] hair =
    {
        new(.75f, true, new(-.4f, 4.42f, .1f), new(.25f, .85f, -.45f), new(.95f, -.2f, .1f), false),
        new(1.05f, true, new(-.33f, 4.44f, -.02f), new(.28f, .8f, -.52f), new(.95f, -.2f, .15f), true),
        new(1.35f, true, new(-.41f, 4.45f, 0), new(.28f, .8f, -.52f), new(.95f, -.2f, .15f), true),
        new(1.65f, true, new(-.33f, 4.4f, -.05f), new(.28f, .76f, -.58f), new(.95f, -.2f, .15f), true),
        new(1.95f, true, new(-.41f, 4.42f, -.03f), new(.28f, .76f, -.58f), new(.95f, -.2f, .15f), true),
        new(2.25f, true, new(-.33f, 4.38f, -.08f), new(.28f, .72f, -.63f), new(.95f, -.2f, .15f), true),
        new(2.8f, true, new(-.62f, 4.35f, .15f), new(-.2f, .9f, -.2f), new(.8f, -.1f, .5f), false)
    };
    static readonly Key[] down =
    {
        new(.8f, false, new(-.42f, 3.62f, 1.02f), new(.93f, .05f, .36f), new(.1f, -1, 0), true),
        new(1.2f, false, new(-.42f, 3.66f, 1.02f), new(.93f, .05f, .36f), new(.1f, -1, 0), true),
        new(1.48f, false, new(-.4f, 3.52f, 1.04f), new(.94f, 0, .34f), new(-.34f, .05f, .94f), true),
        new(2.9f, false, new(-.4f, 3.45f, 1.05f), new(.94f, 0, .34f), new(-.34f, .05f, .94f), true)
    };
    static readonly Key[] present =
    {
        new(.6f, false, new(-.1f, 3.3f, .75f), new(.8f, -.05f, .55f), new(-.1f, .8f, -.5f), false),
        new(1.25f, false, new(-1.5f, 3.72f, .7f), new(-.88f, .12f, .45f), new(.15f, .95f, .3f), true),
        new(3.1f, false, new(-1.52f, 3.76f, .68f), new(-.88f, .15f, .45f), new(.15f, .95f, .3f), true)
    };
    static readonly Key[] bow =
    {
        new(.55f, false, new(-1f, 3.5f, .9f), new(-.4f, .1f, .9f), new(.3f, .9f, .1f), false),
        new(1.35f, false, new(.02f, 2.75f, .78f), new(.95f, -.05f, .2f), new(.15f, .2f, -.97f), true),
        new(2.6f, false, new(.02f, 2.75f, .78f), new(.95f, -.05f, .2f), new(.15f, .2f, -.97f), true)
    };
    static readonly Key[] shaken =
    {
        new(.7f, false, new(-.55f, 4.05f, .95f), new(.05f, .97f, .2f), new(.95f, -.1f, .25f), true),
        new(2.8f, false, new(-.52f, 4.02f, 1f), new(.05f, .97f, .2f), new(.95f, -.1f, .25f), true)
    };
    static readonly Key[] palmUp =
    {
        new(.7f, false, new(-.32f, 3f, .95f), new(.35f, .02f, .93f), new(.2f, .97f, -.1f), true),
        new(3.2f, false, new(-.32f, 3f, .95f), new(.35f, .02f, .93f), new(.2f, .97f, -.1f), true)
    };
    static readonly Key[] hip =
    {
        new(.85f, false, new(-.56f, 2.62f, .12f), new(.35f, -.75f, .55f), new(.9f, .35f, -.1f), true),
        new(3.6f, false, new(-.56f, 2.62f, .12f), new(.35f, -.75f, .55f), new(.9f, .35f, -.1f), true)
    };

    // On her shoulder, like a soldier.
    static readonly Swing[] rested =
    {
        new(.5f, new(.8f, 3f, 1f), new(-.1f, .95f, .3f), new(-.9f, 0, .2f), false),
        new(1f, new(.62f, 3.12f, .62f), new(.02f, .72f, -.69f), new(-.95f, .1f, 0), true),
        new(3.6f, new(.62f, 3.12f, .62f), new(.02f, .72f, -.69f), new(-.95f, .1f, 0), true)
    };
    // At whoever sits there, before she hits the ball.
    static readonly Swing[] aimed =
    {
        new(.45f, new(.8f, 3.1f, .9f), new(-.05f, .9f, .4f), new(-.9f, 0, .1f), false),
        new(1.05f, new(.34f, 3.62f, 1.3f), new(-.1f, .1f, .99f), new(-.95f, .1f, 0), true),
        new(2.9f, new(.34f, 3.64f, 1.32f), new(-.1f, .14f, .98f), new(-.95f, .1f, 0), true)
    };
    static readonly Swing[] patted = Patted();
    static Swing[] Patted()
    {
        // Up between two blows, and down into the palm.
        var all = new System.Collections.Generic.List<Swing> { new(.72f, new(.62f, 3.05f, .72f), new(-.62f, .72f, .3f), new(-.1f, -.4f, .9f), true) };
        for (int i = 0; i < pats.Length; i++)
        {
            all.Add(new(pats[i], new(.6f, 2.97f, .75f), new(-.96f, .13f, .24f), new(-.1f, -.9f, .3f), true));
            if (i + 1 < pats.Length) all.Add(new(pats[i] + .36f, new(.62f, 3.04f, .73f), new(-.76f, .6f, .25f), new(-.1f, -.6f, .7f), true));
        }
        all.Add(new(3.2f, new(.6f, 2.97f, .75f), new(-.96f, .13f, .24f), new(-.1f, -.9f, .3f), true));
        return all.ToArray();
    }

    // What the hand itself does at its place: turned about the way its palm looks, about its fingers, and moved.
    (float Wag, float Roll, Vector3 By) Stir(float age)
    {
        switch (Chore)
        {
            case GrannyChore.Wag: return (.42f * Sin((age - .8f) * 11) * During(age, .8f, 3.2f, .2f), 0, new(.05f * Sin((age - .8f) * 11) * During(age, .8f, 3.2f, .2f), 0, 0));
            case GrannyChore.Fist: return (0, 0, new Vector3(0, .05f, .09f) * (Sin(age * 27) * During(age, .7f, 2.9f, .3f)));
            case GrannyChore.Ripple:
            {
                float k = During(age, .7f, 3f, .3f);
                return (.1f * k * Sin(age * 2.9f), .17f * k * Sin(age * 3.7f + 1), new(.02f * k * Sin(age * 2.9f), .015f * k * Sin(age * 4.6f), 0));
            }
            case GrannyChore.Hush: return (0, 0, new(0, .012f * Sin(age * 9) * During(age, 1, 2.8f, .3f), 0));
            case GrannyChore.Pat:
            {
                // The palm gives way under the blow.
                float hit = 0;
                foreach (float at in pats) if (age > at - .02f) hit += Exp(-(age - at) * 9) * Clamp01((age - at + .02f) / .03f);
                return (0, 0, new(0, -.075f * hit, 0));
            }
            default: return default;
        }
    }

    void Fingering(float age, float weight)
    {
        switch (Chore)
        {
            case GrannyChore.Hush: Form(point, point, 0, weight); break;
            case GrannyChore.Wag: Form(point, point, 0, weight); break;
            case GrannyChore.Kiss: Form(flat, open, Smooth((age - 1.4f) / .3f), weight); break;
            case GrannyChore.Cackle or GrannyChore.Hair: Form(cup, cup, 0, weight); break;
            case GrannyChore.Thumb: Form(fist, thumb, Smooth((age - .7f) / .3f), weight); break;
            case GrannyChore.Present or GrannyChore.Bow or GrannyChore.Pat: Form(flat, flat, 0, weight); break;
            case GrannyChore.Fist: Form(fist, fist, 0, weight); break;
            case GrannyChore.Rest: Form(cup, cup, 0, weight); break;
            case GrannyChore.Ripple or GrannyChore.Claw:
            {
                // One finger after the other, as on a piano.
                var from = Chore == GrannyChore.Ripple ? open : claw;
                float deep = Chore == GrannyChore.Ripple ? .95f : .75f;
                Form(from, from, 0, weight);
                for (int i = 0; i < 4; i++)
                {
                    // No wave is quite like the one before.
                    float beat = Chore == GrannyChore.Ripple ? age * 7.6f + 1.3f * Sin(age * 2.3f) : age * 6 + .5f * Sin(age * 2.6f);
                    float t = Pow(.5f + .5f * Sin(beat + i * .85f), 1.6f) * deep * (.82f + .18f * Sin(age * 3.1f + i * 1.7f));
                    Finger(i, from.Bent[i * 2] + t, from.Bent[i * 2 + 1] + t * .7f, from.Fan, weight);
                }
                break;
            }
            case GrannyChore.Count:
                Form(open, fist, Smooth((age - Folded(0)) / .2f), weight, true);
                for (int day = 1; day < 5; day++)
                {
                    int i = 4 - day;
                    float t = Smooth((age - Folded(day)) / .2f);
                    Finger(i, Lerp(open.Bent[i * 2], fist.Bent[i * 2], t), Lerp(open.Bent[i * 2 + 1], fist.Bent[i * 2 + 1], t), open.Fan * (1 - t), weight);
                }
                break;
        }
    }

    Vector3 Elbows() => Chore switch
    {
        GrannyChore.Thumb => new(-1, -.25f, -.3f),
        // From below, or her wrist would have to break.
        GrannyChore.Hush => new(-.55f, -1, .3f),
        GrannyChore.Hair => new(-1, -.1f, .35f),
        GrannyChore.Rest => new(-1, .15f, -.55f),
        GrannyChore.Present => new(-.3f, -1, -.4f),
        GrannyChore.Bow => new(-1, .1f, -.1f),
        _ => new(-.8f, -.65f, -.15f)
    };

    void FreeHand(float age, float lasts)
    {
        var keys = Chore switch
        {
            GrannyChore.Hush => hush, GrannyChore.Wag => wag, GrannyChore.Ripple => ripple, GrannyChore.Kiss => kiss, GrannyChore.Count => count,
            GrannyChore.Claw => claw_, GrannyChore.Cackle => cackle, GrannyChore.Hair => hair, GrannyChore.Thumb => down, GrannyChore.Present => present,
            GrannyChore.Bow => bow, GrannyChore.Fist => shaken, GrannyChore.Pat => palmUp, GrannyChore.Rest => hip, _ => null
        };
        if (keys == null) return;
        float last = keys[^1].At, weight = Smooth(age / keys[0].At) * (1 - Smooth((age - last) / (lasts - last)));
        if (weight <= 0) return;
        var (wag_, roll, by) = Stir(age);
        Quaternion Lies(int i) => Axes(-Way(keys[i].Head, keys[i].Fingers), Way(keys[i].Head, keys[i].Palm));
        var (at, turn, hold) = Along(keys.Length, age, i => keys[i].At, i => keys[i].Stop, i => Place(keys[i].Head, keys[i].At_), Lies, i => Contact(keys[i].Hold));
        turn = Then(Then(Y(-wag_), X(roll)), turn);
        Lay(0, at + by - Vector3.Transform(hold, turn), turn, Elbows(), weight);
        Fingering(age, weight);
    }

    void BatHand(float age, float lasts)
    {
        var keys = Chore switch { GrannyChore.Pat => patted, GrannyChore.Rest => rested, GrannyChore.Aim => aimed, _ => null };
        if (keys == null) return;
        float last = keys[^1].At, weight = Smooth(age / keys[0].At) * (1 - Smooth((age - last) / (lasts - last)));
        if (weight <= 0) return;
        // The bat lies along the Z of the hand that holds it.
        static Quaternion Held(Vector3 bat, Vector3 palm)
        {
            bat = Vector3.Normalize(bat);
            palm = Vector3.Normalize(palm - bat * Vector3.Dot(palm, bat));
            return Axes(Vector3.Cross(palm, bat), palm);
        }
        var (at, turn, _) = Along(keys.Length, age, i => keys[i].At, i => keys[i].Stop, i => keys[i].Grip, i => Held(keys[i].Bat, keys[i].Palm), _ => default);
        if (Chore == GrannyChore.Aim)
        {
            var to = Y(Math.Clamp(Side, -35, 35) * PI / 180 * Looks);
            at = Vector3.Transform(at, to);
            turn = Then(turn, to);
        }
        Lay(1, at - Vector3.Transform(new Vector3(-.25f, .05f, 0), turn), turn, Chore == GrannyChore.Aim ? new Vector3(.8f, -.6f, 0) : new Vector3(.9f, -.7f, -.2f), weight);
    }

    // Through a place in passing, still at a stop.
    static (Vector3 At, Quaternion Turn, Vector3 Hold) Along(int n, float age, Func<int, float> when, Func<int, bool> stop, Func<int, Vector3> place, Func<int, Quaternion> lies, Func<int, Vector3> hold)
    {
        int b = 0;
        while (b < n && when(b) < age) b++;
        if (b == 0 || b == n)
        {
            int only = b == 0 ? 0 : n - 1;
            return (place(only), lies(only), hold(only));
        }
        int a = b - 1;
        float span = when(b) - when(a), t = (age - when(a)) / span, t2 = t * t, t3 = t2 * t;
        Vector3 Speed(int i) => stop(i) || i == 0 || i == n - 1 ? Vector3.Zero : (place(i + 1) - place(i - 1)) / (when(i + 1) - when(i - 1));
        var at = (2 * t3 - 3 * t2 + 1) * place(a) + (t3 - 2 * t2 + t) * span * Speed(a) + (3 * t2 - 2 * t3) * place(b) + (t3 - t2) * span * Speed(b);
        return (at, Quaternion.Normalize(Quaternion.Slerp(lies(a), lies(b), Smooth(t))), Vector3.Lerp(hold(a), hold(b), Smooth(t)));
    }

    // Up and down again the joints turn, each on its own, so the hand goes in a bow and never through her.
    void Lay(int side, Vector3 wrist, Quaternion turn, Vector3 pole, float weight)
    {
        Span<Quaternion> hangs = stackalloc Quaternion[4];
        for (int i = 1; i <= Hand; i++) hangs[i] = local[Arm(side, i)];
        Limb(side, wrist, pole);
        Set(Arm(side, Hand), turn);
        Wring(side);
        for (int i = 1; i <= Hand; i++) local[Arm(side, i)] = Quaternion.Normalize(Quaternion.Slerp(hangs[i], local[Arm(side, i)], weight));
        Bend(Arm(side, 1), Z((side == 0 ? -.7f : .7f) * weight * (1 - weight)));
    }

    // One finger of the left hand, from the first to the little one. Straight it lies like the hand itself.
    void Finger(int i, float one, float two, float fan, float weight)
    {
        int first = Arm(0, Fingers + 2 + i * 2);
        float spread = fan * (.09f - .075f * i);
        local[first] = Quaternion.Normalize(Quaternion.Slerp(local[first], Then(Z(-one), Y(-spread)), weight));
        local[first + 1] = Quaternion.Normalize(Quaternion.Slerp(local[first + 1], Z(-two), weight));
    }

    void Form(Shape a, Shape b, float t, float weight, bool thumbOnly = false)
    {
        if (!thumbOnly) for (int i = 0; i < 4; i++) Finger(i, Lerp(a.Bent[i * 2], b.Bent[i * 2], t), Lerp(a.Bent[i * 2 + 1], b.Bent[i * 2 + 1], t), Lerp(a.Fan, b.Fan, t), weight);
        // The thumb keeps the roll it has and only points elsewhere.
        int thumb0 = Arm(0, Fingers), thumb1 = thumb0 + 1;
        var way = Seen(Vector3.Lerp(a.Thumb, b.Thumb, t));
        var end = Seen(Vector3.Lerp(a.End, b.End, t));
        Quaternion was0 = local[thumb0], was1 = local[thumb1];
        var now = Then(was0, BodyMotion.FromTo(Vector3.Transform(-Vector3.UnitX, was0), way));
        var tip = Then(was1, now);
        tip = Then(tip, BodyMotion.FromTo(Vector3.Transform(-Vector3.UnitX, tip), end));
        local[thumb0] = Quaternion.Normalize(Quaternion.Slerp(was0, now, weight));
        local[thumb1] = Quaternion.Normalize(Quaternion.Slerp(was1, Then(tip, Quaternion.Conjugate(now)), weight));
        static Vector3 Seen(Vector3 v) => Vector3.Normalize(new Vector3(-v.X, v.Y, -v.Z));
    }
}
