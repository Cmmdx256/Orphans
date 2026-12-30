using System;
using System.Numerics;
using static System.MathF;

namespace Orphans;

// His hands: how the fingers lie round what he carries, how they stand in a gesture, and what the rest of him
// does with it. All places are seen from the wrist of a hanging hand: to his right, up and ahead.
internal sealed partial class GrandpaPose
{
    static readonly string[] digits = { "thumb", "pek", "mid", "ring", "lill" };

    // Two bones a finger: where the middle joint and the tip are.
    readonly record struct Digit(Vector3 Middle, Vector3 Tip);
    // Round the neck of the stock. The thumb goes over it, the others under it and up on the far side.
    static readonly Digit[] neckOfStock =
    {
        new(new(-.068f, -.062f, .206f), new(-.226f, -.122f, .272f)),
        new(new(-.08f, -.292f, .15f), new(-.212f, -.258f, .145f)),
        new(new(-.077f, -.293f, .07f), new(-.21f, -.26f, .07f)),
        new(new(-.077f, -.32f, 0), new(-.205f, -.296f, .012f)),
        new(new(-.012f, -.388f, -.066f), new(-.12f, -.396f, -.042f))
    };

    // Round the wood under the barrels: it lies across the left hand, the fingers come up beyond it.
    static readonly Digit[] underBarrels =
    {
        new(new(.11f, -.105f, .18f), new(.25f, -.19f, .27f)),
        new(new(0, -.412f, .12f), new(.12f, -.47f, .118f)),
        new(new(-.005f, -.415f, .045f), new(.12f, -.455f, .05f)),
        new(new(-.005f, -.41f, -.03f), new(.115f, -.44f, -.03f)),
        new(new(-.01f, -.385f, -.108f), new(.09f, -.42f, -.108f))
    };
    // From where the motion has it, further onto the wood.
    static readonly Vector3 onto = new(-.045f, -.1f, 0);
    // The left hand on the rifle, seen from the right one.
    Vector3 foreAt;
    Quaternion foreTurn;
    float fore;

    // How far the four fingers are bent, joint after joint from the first finger to the little one, and the thumb.
    sealed record Shape(float[] Bent, Digit Thumb);

    readonly int[][] finger = new int[2][];
    // A figure without all of them keeps the hands its motions give it.
    bool fingers;
    readonly Vector3[] tips = new Vector3[10];
    readonly Quaternion[] gripped = new Quaternion[10];

    // The joints of both hands, where every finger ends, and the grip, which is the same whatever his arm does.
    void Hands()
    {
        for (int s = 0; s < 2; s++)
        {
            finger[s] = new int[10];
            for (int i = 0; i < 10; i++) finger[s][i] = figure.Joint(digits[i / 2] + (i % 2 + 1) + (s == 0 ? ".L" : ".R.001"));
        }
        if (!(fingers = Array.TrueForAll(finger, f => Array.TrueForAll(f, j => j >= 0)))) return;
        for (int s = 0; s < 2; s++)
        {
            for (int i = 0; i < 5; i++) tips[s * 5 + i] = Tip(finger[s][i * 2 + 1]);
        }
        Take(shoot, Level, false);
        Quaternion near = Swing(hand[0]), far = Quaternion.Conjugate(Swing(hand[1]));
        foreAt = Vector3.Transform(Joint(hand[0]).Place + Vector3.Transform(onto, near) - Joint(hand[1]).Place, far);
        foreTurn = Quaternion.Concatenate(near, far);
        Hip = default;
        for (int i = 0; i < Turns.Length; i++)
            Turns[i] = figure.Parents[i] < 0 ? figure.Turns[i] : Quaternion.Normalize(Quaternion.Concatenate(figure.Turns[i], Quaternion.Conjugate(figure.Turns[figure.Parents[i]])));
        for (int i = 0; i < 5; i++) Lay(1, i, neckOfStock[i]);
        for (int i = 0; i < 10; i++) gripped[i] = Turns[finger[1][i]];
    }

    // The middle of the end of a finger, in the figure at rest.
    Vector3 Tip(int joint) => figure.Tips.TryGetValue(joint, out var tip) ? tip : figure.Places[joint] - Vector3.UnitY * .13f;

    // Brings one finger to where it belongs.
    void Lay(int s, int i, Digit to)
    {
        int first = finger[s][i * 2], second = finger[s][i * 2 + 1];
        var wrist = Joint(hand[s]).Place;
        var turn = Swing(hand[s]);
        var start = Joint(first).Place;
        Bend(first, BodyMotion.FromTo(Joint(second).Place - start, wrist + Vector3.Transform(to.Middle, turn) - start));
        var middle = Joint(second).Place;
        Bend(second, BodyMotion.FromTo(Vector3.Transform(tips[s * 5 + i] - figure.Places[second], Swing(second)), wrist + Vector3.Transform(to.Tip, turn) - middle));
    }

    // The right hand has closed round the rifle.
    void Grip()
    {
        if (!fingers || Held != GrandpaHand.Rifle) return;
        for (int i = 0; i < 10; i++) Turns[finger[1][i]] = gripped[i];
    }

    // While he aims, shoots and takes the kick, the left hand stays closed round the wood under the barrels.
    void Support(GrandpaMotion motion, float age, float dt)
    {
        float wanted = !fingers || Held != GrandpaHand.Rifle ? 0 : Chore == GrandpaChore.Stamp ? Smooth((ChoreAge - .98f) / .56f) * (1 - Smooth((ChoreAge - 2.53f) / .32f)) : motion switch
        {
            GrandpaMotion.Aim => Smooth((age - .08f) / .3f),
            GrandpaMotion.Fire => 1 - Smooth((age - .8f) / .2f),
            _ => 0
        };
        fore += (wanted - fore) * Near(14, dt);
        if (fore < .005f) return;
        var turn = Swing(hand[1]);
        Limb(upper[0], lower[0], hand[0], Joint(hand[1]).Place + Vector3.Transform(foreAt, turn), new Vector3(-.75f, -1, -.35f), fore);
        var was = Turns[hand[0]];
        Set(hand[0], Quaternion.Concatenate(foreTurn, turn));
        Turns[hand[0]] = Quaternion.Normalize(Quaternion.Slerp(was, Turns[hand[0]], fore));
        for (int i = 0; i < 5; i++)
        {
            int first = finger[0][i * 2], second = finger[0][i * 2 + 1];
            Quaternion one = Turns[first], two_ = Turns[second];
            Lay(0, i, underBarrels[i]);
            Turns[first] = Quaternion.Normalize(Quaternion.Slerp(one, Turns[first], fore));
            Turns[second] = Quaternion.Normalize(Quaternion.Slerp(two_, Turns[second], fore));
        }
        Wring(0);
        // On the way there and back the arm goes round him.
        if (Chore == GrandpaChore.Stamp) Bend(upper[0], Z((ChoreAge > Stamped ? -2.6f : -1.5f) * fore * (1 - fore)));
    }

    // Bends a joint of the left hand towards its palm, from the way the figure is made and not from what the motion does with it.
    void Curl(int joint, float angle, float weight)
    {
        var was = Turns[joint];
        Turns[joint] = Quaternion.Normalize(Quaternion.Concatenate(figure.Turns[joint], Quaternion.Conjugate(figure.Turns[figure.Parents[joint]])));
        Bend(joint, Quaternion.CreateFromAxisAngle(Vector3.Transform(Vector3.UnitZ, Swing(hand[0])), angle));
        Turns[joint] = Quaternion.Normalize(Quaternion.Slerp(was, Turns[joint], weight));
    }

    // The left hand in one shape, or on the way from one to the other.
    void Form(Shape a, Shape b, float t, float weight, float stir = 0)
    {
        if (!fingers) return;
        for (int i = 0; i < 8; i++) Curl(finger[0][i + 2], Lerp(a.Bent[i], b.Bent[i], t) + stir * Sin(clock * .9f + i * .7f), weight);
        int first = finger[0][0], second = finger[0][1];
        Quaternion one = Turns[first], two_ = Turns[second];
        Lay(0, 0, new(Vector3.Lerp(a.Thumb.Middle, b.Thumb.Middle, t), Vector3.Lerp(a.Thumb.Tip, b.Thumb.Tip, t)));
        Turns[first] = Quaternion.Normalize(Quaternion.Slerp(one, Turns[first], weight));
        Turns[second] = Quaternion.Normalize(Quaternion.Slerp(two_, Turns[second], weight));
    }

    // Half of the turn of a wrist is made by the forearm, as with everybody. Otherwise the sleeve is wrung out.
    void Wring(int s)
    {
        var axis = Vector3.Normalize(Joint(hand[s]).Place - Joint(lower[s]).Place);
        var wanted = Joint(hand[s]).Turn;
        var turn = Quaternion.Concatenate(Quaternion.Conjugate(Swing(lower[s])), Swing(hand[s]));
        float twist = 2 * Atan2(Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), axis), turn.W);
        if (twist > PI) twist -= 2 * PI;
        if (twist < -PI) twist += 2 * PI;
        Bend(lower[s], Quaternion.CreateFromAxisAngle(axis, Math.Clamp(twist, -2.2f, 2.2f) * .5f));
        Set(hand[s], Quaternion.Concatenate(Quaternion.Conjugate(figure.Turns[hand[s]]), wanted));
    }

    // ---- What the rest of him does with it ----

    // Comes and goes within a gesture.
    static float During(float age, float from, float to, float ease = .35f) => Smooth((age - from) / ease) * (1 - Smooth((age - to + ease) / ease));

    void Act(float age, float lasts)
    {
        float e = During(age, 0, lasts, .55f);
        // nod: chin down. tilt: to his right shoulder. look: to his right.
        void Body(float lean, float roll, float turn, float nod, float tilt, float look, float lift = 0)
        {
            Bend(spine, Quaternion.Concatenate(X(lean * .5f), Z(roll * .5f)));
            Bend(chest, Quaternion.Concatenate(Quaternion.Concatenate(X(lean * .5f), Z(roll * .5f)), Y(turn)));
            Bend(shoulder[0], Z(-lift));
            Bend(neck, Quaternion.Concatenate(Quaternion.Concatenate(X(nod * .4f - lean * .4f), Z(tilt * .5f)), Y(look * .4f)));
            Bend(head, Quaternion.Concatenate(Quaternion.Concatenate(X(nod * .6f - lean * .4f), Z(tilt * .5f)), Y(look * .6f)));
        }
        switch (Chore)
        {
            case GrandpaChore.Wave:
            {
                float swing = Sin((age - .85f) / .32f * PI);
                Body(.02f * e, (.05f + .012f * swing) * e, .04f * e, -.06f * e, (-.1f - .03f * swing) * e, 0, .12f * e);
                break;
            }
            case GrandpaChore.Beckon:
            {
                float pull = .5f - .5f * Cos((age - .95f) * 7f);
                Body((.13f + .02f * pull) * e, 0, .08f * e, (-.03f + .05f * pull) * e, .06f * e, -.05f * e, .03f * e);
                break;
            }
            case GrandpaChore.Throat:
            {
                float go = Smooth((age - 1.2f) / .55f), after = During(age, 1.75f, lasts, .35f);
                Body(-.03f * e + .07f * after, 0, (.05f - .12f * go) * e, (-.2f + .06f * go) * e + .2f * after, .05f * e, (-.1f + .2f * go) * e);
                break;
            }
            case GrandpaChore.Watch:
            {
                float you = During(age, 1.9f, lasts, .45f);
                Body(.05f * e + .12f * you, 0, .1f * you, .04f * e - .04f * you, .04f * e, -.04f * you, .03f * e);
                break;
            }
            case GrandpaChore.Salute:
            {
                float away = During(age, 1.5f, 2.4f, .25f);
                Body(-.07f * e + .05f * away, 0, .03f * e, -.06f * e + .14f * away, .04f * e, 0, .05f * e);
                break;
            }
            case GrandpaChore.Belly:
            {
                // It takes hold of him, shakes him, and leaves him short of breath.
                float shake = During(age, .3f, lasts - .5f, .5f) * (1 - .55f * Clamp01((age - 1.2f) / 1.6f)), beat = Sin(age * 24);
                float back = .5f + .5f * Sin(age * 2.3f - 1.2f);
                Body((.1f - .2f * back) * e + .022f * shake * beat, .02f * e * Sin(age * 1.7f), 0, (-.16f * back + .05f) * e + .03f * shake * Sin(age * 24 - .8f), .05f * e * Sin(age * 1.9f), 0, .035f * shake * (1 + beat));
                Bend(shoulder[1], Z(.035f * shake * (1 + beat)));
                break;
            }
            case GrandpaChore.Brow:
            {
                // He cannot believe it.
                float no = During(age, 1.2f, lasts - .7f, .4f);
                Body(.12f * e, .03f * e, 0, .34f * e, 0, .15f * no * Sin((age - 1.2f) * 4.6f), .04f * e);
                break;
            }
            case GrandpaChore.Chin:
                Body(.03f * e, -.02f * e, .05f * e, .06f * e + .03f * e * Sin(age * 2.6f), .11f * e, .05f * e * Sin(age * 1.3f), .02f * e);
                break;
            case GrandpaChore.Present:
                Body(-.04f * e, -.05f * e, .26f * e, -.03f * e, -.06f * e, .12f * e, .02f * e);
                break;
            case GrandpaChore.Thumb:
            {
                float gone = During(age, 1.25f, lasts, .3f);
                Body(-.03f * e, 0, .08f * e, -.1f * e + .16f * gone, .05f * e, 0, .02f * e);
                break;
            }
            case GrandpaChore.Back:
            {
                float push = .5f - .5f * Cos((age - .8f) * 5.2f);
                Body((.03f + .06f * push) * e, 0, .12f * e, .04f * push * e, 0, 0, .03f * e);
                break;
            }
            case GrandpaChore.Halt:
                Body(-.07f * e, 0, .1f * e, -.05f * e, 0, 0, .04f * e);
                break;
            case GrandpaChore.Drop:
            {
                // All of him goes down with the arm.
                float gone = During(age, Dropped - .16f, lasts, .2f);
                Body(-.08f * e + .3f * gone, 0, .05f * e + .1f * gone, -.06f * e + .1f * gone, 0, 0, .09f * e - .07f * gone);
                break;
            }
            case GrandpaChore.Dust:
            {
                float glance = During(age, .55f, 2.7f, .35f);
                Body(-.02f * e, .03f * e, -.05f * e, .16f * glance - .1f * During(age, 2.5f, lasts, .3f), -.08f * glance, .55f * glance, 0);
                break;
            }
            case GrandpaChore.Rest:
                Body(-.09f * e, .05f * e, -.1f * e, -.13f * e, .09f * e, 0, .01f * e);
                break;
            case GrandpaChore.Point:
                Body(.09f * e, 0, .16f * e, .05f * e, .05f * e, -.1f * e, .04f * e);
                break;
            case GrandpaChore.Hush:
                Body(.13f * e, 0, 0, .06f * e, .1f * e, .05f * e * Sin(age * 1.6f), .03f * e);
                break;
            case GrandpaChore.PutOn or GrandpaChore.TakeOff:
                // He bows his head to meet them.
                Body(.03f * e, 0, 0, .05f * e, .03f * e, 0, .03f * e);
                break;
        }
    }

    // What the fingers do meanwhile.
    void Fingers(float age, float weight)
    {
        switch (Chore)
        {
            case GrandpaChore.Wave: Form(open, open, 0, weight, .05f); break;
            case GrandpaChore.Beckon: Form(hook, hooked, .5f - .5f * Cos((age - .95f) * 7f), weight); break;
            case GrandpaChore.Salute or GrandpaChore.Watch: Form(two, two, 0, weight); break;
            case GrandpaChore.Throat: Form(flat, flat, 0, weight); break;
            case GrandpaChore.Belly: Form(cupped, cupped, 0, weight); break;
            case GrandpaChore.Brow: Form(laid, laid, 0, weight); break;
            case GrandpaChore.Chin: Form(hook, hooked, .55f + .2f * Sin(age * 5), weight); break;
            case GrandpaChore.Present or GrandpaChore.Drop or GrandpaChore.Dust: Form(flat, flat, 0, weight); break;
            case GrandpaChore.Back or GrandpaChore.Halt: Form(open, open, 0, weight); break;
            case GrandpaChore.Thumb: Form(fist, thumb, Smooth((age - .7f) / .3f), weight); break;
            case GrandpaChore.Point or GrandpaChore.Hush: Form(one, one, 0, weight); break;
            case GrandpaChore.Rest: Form(cupped, cupped, 0, weight); break;
        }
    }

    // The rifle on his shoulder: the hand before his chest, the barrels up and behind him.
    void Shoulder(float age, float weight)
    {
        if (Held != GrandpaHand.Rifle) return;
        float lie = Smooth((age - .4f) / .6f) * (1 - Smooth((age - 3.6f) / .5f));
        var grip = Vector3.Lerp(new(.75f, 3.2f, .95f), new(.62f, 3.12f, .66f), lie);
        var way = Vector3.Normalize(Vector3.Lerp(new(-.05f, .97f, .25f), new(.04f, .74f, -.67f), lie));
        Bring(grip, Lying(way, new(-.95f, .1f, 0)), new Vector3(.9f, -.7f, -.2f), weight);
    }

    // The right hand and the rifle in it. lies: how the barrels and the palm lie there.
    void Bring(Vector3 grip, Quaternion lies, Vector3 elbow, float weight)
    {
        Span<Quaternion> hangs = stackalloc Quaternion[3];
        int[] arm = { upper[1], lower[1], hand[1] };
        for (int i = 0; i < 3; i++) hangs[i] = Turns[arm[i]];
        Limb(upper[1], lower[1], hand[1], grip, elbow, 1);
        // Barrel and palm of the hanging hand, brought to where they are wanted.
        var barrel = Vector3.Normalize(Vector3.Transform(figure.Muzzle, figure.Turns[hand[1]]));
        Set(hand[1], Quaternion.Concatenate(Quaternion.Conjugate(Lying(barrel, -Vector3.UnitX)), lies));
        Wring(1);
        for (int i = 0; i < 3; i++) Turns[arm[i]] = Quaternion.Normalize(Quaternion.Slerp(hangs[i], Turns[arm[i]], weight));
        Bend(upper[1], Z(.6f * weight * (1 - weight)));
    }

    // One place of the right hand with the rifle in it, and where the barrels point.
    readonly record struct Haft(float At, Vector3 Grip, Vector3 Way, bool Stop = false);

    // The barrels come up and look at whoever lies there. Then he thinks better of it, turns the rifle round, the other
    // hand closes on it, and the butt goes up and comes down on their head.
    static readonly Haft[] hafts =
    {
        new(.74f, new(.56f, 2.85f, .92f), new(.12f, -.68f, .72f)),
        new(.98f, new(.56f, 2.92f, .96f), new(-.02f, -.72f, .69f), true),
        new(1.36f, new(.5f, 3.05f, .95f), new(-.1f, .95f, .3f)),
        new(1.8f, new(.36f, 3.85f, .72f), new(0, .99f, -.1f)),
        new(2.04f, new(.36f, 4f, .55f), new(0, .97f, -.22f), true),
        new(Stamped - .04f, new(.14f, 1.2f, 1.02f), new(.36f, .92f, -.08f)),
        new(2.6f, new(.14f, 1.08f, 1.04f), new(.36f, .92f, -.08f), true)
    };
    // The butt meets them here.
    public const float Stamped = 2.3f;

    void Stamp(float age, float lasts)
    {
        float e = During(age, 0, lasts, .5f), up = During(age, 1.3f, 2.34f, .5f), blow = Smooth((age - 2.06f) / (Stamped - 2.04f)) * (1 - Smooth((age - 2.75f) / .5f));
        // He straightens up with it, and then all of him goes down after it.
        float lean = .06f * e - .2f * up + .8f * blow, twist = -.1f * e - .14f * up + .24f * blow;
        Bend(spine, X(lean * .55f));
        Bend(chest, Quaternion.Concatenate(X(lean * .45f), Y(twist)));
        Bend(neck, X(-lean * .3f));
        Bend(head, Quaternion.Concatenate(X(-lean * .35f), Z(.1f * e * (1 - blow))));
        if (Held != GrandpaHand.Rifle) return;
        int b = 1;
        while (b < hafts.Length - 1 && hafts[b].At < age) b++;
        Haft p = hafts[b - 1], q = hafts[b];
        float span = q.At - p.At, t = Clamp01((age - p.At) / span), t2 = t * t, t3 = t2 * t;
        Vector3 Speed(int i) => hafts[i].Stop || i == 0 || i == hafts.Length - 1 ? Vector3.Zero : (hafts[i + 1].Grip - hafts[i - 1].Grip) / (hafts[i + 1].At - hafts[i - 1].At);
        // It is at its fastest when it meets them.
        var after = q.At == Stamped - .04f ? (q.Grip - p.Grip) / span * 1.9f : Speed(b);
        var grip = (2 * t3 - 3 * t2 + 1) * p.Grip + (t3 - 2 * t2 + t) * span * Speed(b - 1) + (3 * t2 - 2 * t3) * q.Grip + (t3 - t2) * span * after;
        var palm = new Vector3(-1, .1f, 0);
        var lies = Quaternion.Normalize(Quaternion.Slerp(Lying(p.Way, palm), Lying(q.Way, palm), Smooth(t)));
        Bring(grip, lies, new Vector3(1, -.6f, -.35f), Smooth(age / hafts[0].At) * (1 - Smooth((age - 2.75f) / (lasts - 2.75f))));
    }

    // The arm is down at this moment.
    public const float Dropped = 1.75f;

    // ---- The gestures ----

    // Ladies and gentlemen: what stands beside him.
    static readonly Key[] present =
    {
        new(.6f, false, new(-.25f, 3.35f, 1f), new(.55f, .1f, .8f), false, new(.1f, .8f, -.4f)),
        new(1.25f, false, new(.85f, 3.55f, 1.15f), new(.9f, .16f, .4f), true, new(-.15f, .95f, .15f)),
        new(3.1f, false, new(.88f, 3.59f, 1.13f), new(.9f, .18f, .4f), true, new(-.15f, .95f, .15f))
    };
    // First the fist lies flat, then it turns the thumb to the floor.
    static readonly Key[] down =
    {
        new(.8f, false, new(-.3f, 3.62f, 1.05f), new(.93f, .05f, .36f), true, new(.1f, -1, 0)),
        new(1.2f, false, new(-.3f, 3.66f, 1.05f), new(.93f, .05f, .36f), true, new(.1f, -1, 0)),
        new(1.48f, false, new(-.28f, 3.52f, 1.07f), new(.94f, 0, .34f), true, new(-.34f, .05f, .94f)),
        new(2.9f, false, new(-.28f, 3.45f, 1.08f), new(.94f, 0, .34f), true, new(-.34f, .05f, .94f))
    };
    // Back, back, a little more.
    static readonly Key[] back =
    {
        new(.8f, false, new(-.85f, 3.85f, .85f), new(-.05f, .96f, -.2f), true, new(.05f, .2f, .97f)),
        new(1.4f, false, new(-.78f, 3.7f, 1.5f), new(0, .8f, .6f), true, new(.05f, -.6f, .8f)),
        new(2f, false, new(-.85f, 3.85f, .88f), new(-.05f, .96f, -.2f), true, new(.05f, .2f, .97f)),
        new(2.6f, false, new(-.78f, 3.7f, 1.5f), new(0, .8f, .6f), true, new(.05f, -.6f, .8f)),
        new(3.1f, false, new(-.82f, 3.75f, 1f), new(-.05f, .96f, 0), true, new(.05f, .1f, .97f))
    };
    static readonly Key[] halt =
    {
        new(.45f, false, new(-.72f, 4.12f, 1.35f), new(0, .99f, .12f), true, new(.05f, -.12f, .98f)),
        new(1.9f, false, new(-.72f, 4.12f, 1.37f), new(0, .99f, .12f), true, new(.05f, -.12f, .98f))
    };
    // Up as high as it goes, and down at once, as at the start of a race.
    static readonly Key[] drop =
    {
        new(.7f, false, new(-.62f, 5.35f, .3f), new(-.03f, .99f, .05f), true, new(.95f, 0, .2f)),
        new(Dropped - .28f, false, new(-.62f, 5.4f, .28f), new(-.03f, .99f, 0), true, new(.95f, 0, .2f)),
        new(Dropped, false, new(-.45f, 3f, 1.55f), new(.05f, -.35f, .93f), true, new(.95f, .1f, 0)),
        new(2.3f, false, new(-.45f, 2.95f, 1.5f), new(.05f, -.4f, .9f), true, new(.95f, .1f, 0))
    };
    // Something lay on his shoulder.
    static readonly Key[] dust =
    {
        new(.75f, false, new(.46f, 4.02f, .56f), new(.88f, .35f, -.22f), true, new(-.2f, -.75f, -.62f)),
        new(1.05f, false, new(.86f, 3.94f, .62f), new(.95f, .1f, -.18f), false, new(0, -.8f, -.6f)),
        new(1.35f, false, new(.62f, 4.1f, .72f), new(.86f, .4f, -.2f), false, new(-.2f, -.75f, -.62f)),
        new(1.6f, false, new(.46f, 4.02f, .56f), new(.88f, .35f, -.22f), true, new(-.2f, -.75f, -.62f)),
        new(1.9f, false, new(.88f, 3.94f, .62f), new(.95f, .1f, -.18f), false, new(0, -.8f, -.6f)),
        new(2.4f, false, new(.55f, 3.75f, .95f), new(.7f, .35f, .4f), false, new(-.1f, -.8f, -.4f))
    };
    // In his pocket, while the other one holds the rifle on the shoulder.
    static readonly Key[] pocketed =
    {
        new(.7f, false, new(-.6f, 2.5f, .12f), new(.12f, -.98f, .12f), false, new(1, -.1f, 0)),
        new(1.05f, false, new(-.5f, 2.2f, .14f), new(.12f, -.98f, .12f), true, new(1, -.1f, 0)),
        new(3.5f, false, new(-.5f, 2.2f, .14f), new(.12f, -.98f, .12f), true, new(1, -.1f, 0)),
        new(3.75f, false, new(-.6f, 2.5f, .12f), new(.12f, -.98f, .12f), false, new(1, -.1f, 0))
    };
    // The first finger over his lips.
    static readonly Key[] hush =
    {
        new(.8f, true, new(-.02f, 4.23f, .56f), new(.12f, .98f, -.06f), true, new(.93f, -.1f, -.3f)),
        new(2.9f, true, new(-.02f, 4.23f, .56f), new(.12f, .98f, -.06f), true, new(.93f, -.1f, -.3f))
    };
    // You.
    static readonly Key[] pointed =
    {
        new(.7f, false, new(-.42f, 3.5f, 1.6f), new(.1f, .06f, .99f), true, new(.6f, -.75f, 0)),
        new(2.4f, false, new(-.42f, 3.48f, 1.6f), new(.1f, .06f, .99f), true, new(.6f, -.75f, 0))
    };

    // Two fingers to the brow and away.
    static readonly Key[] salute =
    {
        new(.85f, true, new(-.37f, 4.38f, .43f), new(.72f, .68f, .05f), true, new(.35f, -.4f, .85f)),
        new(1.5f, true, new(-.36f, 4.39f, .43f), new(.72f, .68f, .05f), true, new(.35f, -.4f, .85f)),
        new(1.82f, true, new(-.55f, 4.58f, .9f), new(.2f, .8f, .55f), true, new(.2f, -.55f, .8f)),
        new(2.1f, true, new(-.55f, 4.55f, .9f), new(.2f, .8f, .55f), true, new(.2f, -.55f, .8f))
    };
    // Come here. The palm is up and towards him.
    static readonly Key[] beckon =
    {
        new(.95f, false, new(-.4f, 3.68f, 1.25f), new(.1f, .72f, .68f), true, new(.12f, .68f, -.72f)),
        new(2.75f, false, new(-.36f, 3.72f, 1.2f), new(.1f, .75f, .64f), true, new(.12f, .64f, -.76f))
    };
    // The side of the hand along the throat, from one ear to the other.
    static readonly Key[] throat =
    {
        new(.85f, true, new(-.12f, 3.76f, .5f), new(.96f, .2f, .1f), true, new(.2f, -.95f, .1f)),
        new(1.2f, true, new(-.08f, 3.75f, .5f), new(.96f, .18f, .12f), true, new(.18f, -.95f, .1f)),
        new(1.7f, true, new(.5f, 3.72f, .52f), new(.98f, .02f, .02f), true, new(.02f, -.98f, .05f)),
        new(2f, true, new(.54f, 3.69f, .55f), new(.98f, 0, .05f), true, new(.02f, -.98f, .05f))
    };
    // The palm to whoever looks.
    static readonly Key[] wave =
    {
        new(.85f, false, new(-1.02f, 4.5f, .55f), new(-.35f, .92f, .1f), false, new(.05f, -.09f, 1)),
        new(1.17f, false, new(-.66f, 4.57f, .6f), new(.3f, .94f, .1f), false, new(-.02f, -.1f, 1)),
        new(1.49f, false, new(-1.03f, 4.5f, .55f), new(-.37f, .91f, .1f), false, new(.05f, -.09f, 1)),
        new(1.81f, false, new(-.66f, 4.57f, .6f), new(.3f, .94f, .1f), false, new(-.02f, -.1f, 1)),
        new(2.13f, false, new(-1f, 4.5f, .55f), new(-.33f, .92f, .1f), false, new(.05f, -.09f, 1)),
        new(2.45f, false, new(-.78f, 4.52f, .58f), new(0, .98f, .1f), false, new(0, -.1f, 1))
    };
    // My eyes, and you.
    static readonly Key[] watch =
    {
        new(.95f, true, new(-.13f, 4.2f, .68f), new(.45f, .5f, -.72f), true, new(.1f, -.8f, -.5f)),
        new(1.5f, true, new(-.13f, 4.21f, .65f), new(.45f, .5f, -.72f), true, new(.1f, -.8f, -.5f)),
        new(1.9f, true, new(-.42f, 4.05f, 1f), new(.25f, .95f, .1f), false, new(.5f, -.2f, .75f)),
        new(2.3f, true, new(-.3f, 3.84f, 1.5f), new(.12f, .1f, .98f), true, new(.15f, -.98f, .08f)),
        new(3.1f, true, new(-.29f, 3.87f, 1.52f), new(.12f, .13f, .98f), true, new(.15f, -.98f, .1f))
    };
    // He holds his belly.
    static readonly Key[] belly =
    {
        new(.75f, false, new(.02f, 2.98f, .32f), new(.93f, -.16f, .3f), true, new(.3f, .05f, -.95f)),
        new(1.6f, false, new(.05f, 3f, .32f), new(.93f, -.12f, .3f), true, new(.3f, .05f, -.95f)),
        new(2.7f, false, new(.02f, 2.97f, .32f), new(.93f, -.16f, .3f), true, new(.3f, .05f, -.95f))
    };
    // The hand over his brow.
    static readonly Key[] brow =
    {
        new(.7f, true, new(-.1f, 4.12f, .82f), new(.5f, .84f, -.1f), false, new(.2f, -.3f, -.93f)),
        new(1f, true, new(.0f, 4.34f, .55f), new(.62f, .74f, -.1f), true, new(.2f, -.3f, -.93f)),
        new(2.7f, true, new(.0f, 4.31f, .56f), new(.62f, .74f, -.1f), true, new(.2f, -.3f, -.93f)),
        // Away from the face first, then down.
        new(3.05f, true, new(-.12f, 4.1f, .86f), new(.5f, .84f, -.1f), false, new(.2f, -.3f, -.93f))
    };
    // Finger and thumb at his chin.
    static readonly Key[] chin =
    {
        new(.95f, true, new(-.1f, 3.97f, .46f), new(.52f, .84f, -.1f), true, new(.45f, -.2f, -.87f)),
        new(1.8f, true, new(-.08f, 3.95f, .48f), new(.52f, .84f, -.1f), true, new(.45f, -.2f, -.87f)),
        new(2.9f, true, new(-.1f, 3.97f, .46f), new(.52f, .84f, -.1f), true, new(.45f, -.2f, -.87f))
    };
}
