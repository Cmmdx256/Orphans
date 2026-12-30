using System;
using System.Numerics;
using static System.MathF;

namespace Orphans;

// What his free hand is doing. Only in the main menu and at the end of a game; none of it goes over the wire.
internal enum GrandpaChore : byte { None, PutOn, TakeOff, Salute, Beckon, Throat, Wave, Watch, Belly, Brow, Chin, Present, Thumb, Back, Halt, Drop, Dust, Rest, Point, Hush, Stamp }

// He takes his glasses out of the trouser pocket and puts them on his nose, and later back again.
internal sealed partial class GrandpaPose
{
    // On a low step: bent forward, the feet on the floor, the rifle beside the right knee and the other hand
    // on the left one. The torso and the head stay alive.
    // How he holds himself there, in radians: the chest turned with the head, bent forward, over to one side, the head
    // laid over, and how far the shoulders are drawn up.
    public readonly record struct Bearing(float Twist, float Lean, float Roll, float Tilt, float Lift);
    public Bearing Posture;
    void Sit(float side, float up)
    {
        side = Math.Clamp(side, -1.22f, 1.22f);
        up = Math.Clamp(up, -.61f, .61f);
        float air = Sin(breath), sway = .03f * Sin(clock * .53f) + .014f * Sin(clock * 1.21f + 1);
        var (turn, lean, roll, tilt, lift) = Posture;
        turn = Math.Clamp(turn, -.62f, .62f);
        // His weight goes to one side of the step, and the back comes halfway up again over it.
        Shift(new Vector3(sway * .6f + roll * .9f, Seat + .27f - Joint(root).Place.Y, .2f + .12f * lean));
        Bend(root, Quaternion.Concatenate(Quaternion.Concatenate(Z(-sway * .4f - roll * .8f), X(.04f + lean * .15f)), Y(turn * .12f)));
        Bend(spine, Quaternion.Concatenate(Quaternion.Concatenate(Z(sway * .9f + roll * .45f), X(.2f + .4f * Abs(sway) + lean * .45f)), Y(turn * .4f)));
        Bend(chest, Quaternion.Concatenate(X(.13f - .014f * air + lean * .4f - lift * .5f), Y(turn * .48f)));
        for (int s = 0; s < 2; s++) Bend(shoulder[s], Z((s == 0 ? -1 : 1) * (.024f * air + lift)));
        // The rest of the way his neck and his head make up for.
        float rest = Math.Clamp(side - turn, -.95f, .95f);
        Bend(neck, Quaternion.Concatenate(Quaternion.Concatenate(Z(-tilt * .45f), X(up * .4f - .16f - lean * .42f)), Y(rest * .44f)));
        Bend(head, Quaternion.Concatenate(Quaternion.Concatenate(Z(.03f * Sin(clock * .29f) - tilt * .55f), X(up * .5f - .2f - lean * .42f)), Y(rest * .56f)));

        for (int s = 0; s < 2; s++)
        {
            float edge = s == 0 ? -1 : 1;
            var facing = Y(edge * .22f);
            var place = new Vector3(edge * (s == 0 ? .36f : .46f), figure.Places[foot[s]].Y, s == 0 ? 1.4f : .7f);
            Limb(thigh[s], shin[s], foot[s], place, new Vector3(edge * .3f, 1, .5f), 1);
            Set(foot[s], facing);
            Set(toe[s], facing);
        }
        Limb(upper[1], lower[1], hand[1], Joint(shin[1]).Place + new Vector3(.39f + 1.1f * Math.Max(0, roll), .165f, -.16f), new Vector3(.12f, -.5f, -1), 1);
        Set(hand[1], Quaternion.Concatenate(X(.85f), Y(-.1f)));
        Limb(upper[0], lower[0], hand[0], Joint(shin[0]).Place + new Vector3(-.03f, .24f, -.2f + .02f * Sin(clock * .7f)), new Vector3(-.9f, .1f, -.7f), 1);
        Set(hand[0], Quaternion.Concatenate(Quaternion.Concatenate(X(-1.05f), Z(-1.25f)), Y(.12f)));
        Busy();
    }

    // The hand closes on them in the pocket, they come out, they sit on his nose.
    public const float Found = 1.15f, Seated = 3.35f, PutOn = 5.2f, Lifted = 1.0f, Stowed = 2.35f, TakeOff = 4.1f;

    // Where the tips of his fingers are at a time, in the figure at rest, fixed to a joint. A stop is a moment
    // the hand comes to rest at. Fingers: the way they point.
    // Palm: where the palm looks. Hold: what of the hand is at that place.
    enum Hold : byte { Flat, Pinch, Point }
    readonly record struct Key(float At, bool Head, Vector3 Tips, Vector3 Fingers, bool Stop, Vector3 Palm = default, Hold Hold = Hold.Flat);
    // Stands before the motions below: they are built from these when the class is first used.
    static readonly Shape
        // Hanging, with nothing to do.
        loose = new(new[] { .16f, .24f, .22f, .32f, .3f, .4f, .38f, .46f }, new(new(.082f, -.165f, .165f), new(.125f, -.325f, .172f))),
        open = new(new[] { .02f, .08f, 0, .07f, .04f, .1f, .1f, .16f }, new(new(.055f, -.15f, .2f), new(.075f, -.285f, .3f))),
        flat = new(new[] { .03f, .05f, .03f, .06f, .05f, .08f, .08f, .1f }, new(new(.062f, -.17f, .155f), new(.05f, -.335f, .172f))),
        // The first two straight, the thumb across the other two.
        two = new(new[] { .02f, .06f, .02f, .06f, 1.4f, 1.5f, 1.45f, 1.55f }, new(new(.112f, -.15f, .09f), new(.165f, -.3f, .02f))),
        hook = new(new[] { .35f, .3f, 1.3f, 1.4f, 1.4f, 1.5f, 1.45f, 1.55f }, new(new(.112f, -.15f, .1f), new(.168f, -.29f, .055f))),
        hooked = new(new[] { 1.1f, 1.35f, 1.35f, 1.45f, 1.42f, 1.5f, 1.45f, 1.55f }, new(new(.112f, -.15f, .1f), new(.168f, -.29f, .055f))),
        // The first one straight, or the thumb alone.
        one = new(new[] { .02f, .06f, 1.35f, 1.45f, 1.4f, 1.5f, 1.45f, 1.55f }, new(new(.112f, -.15f, .09f), new(.168f, -.29f, .03f))),
        fist = new(new[] { 1.3f, 1.45f, 1.35f, 1.45f, 1.4f, 1.5f, 1.45f, 1.55f }, new(new(.112f, -.15f, .09f), new(.168f, -.29f, .03f))),
        thumb = new(new[] { 1.3f, 1.45f, 1.35f, 1.45f, 1.4f, 1.5f, 1.45f, 1.55f }, new(new(.05f, -.12f, .22f), new(.04f, -.14f, .4f))),
        // Laid over his eyes, the thumb at the temple.
        laid = new(new[] { .1f, .16f, .08f, .15f, .1f, .18f, .16f, .24f }, new(new(.04f, -.14f, .205f), new(.045f, -.27f, .31f))),
        // Round something large, like his belly.
        cupped = new(new[] { .3f, .34f, .32f, .38f, .36f, .42f, .42f, .46f }, new(new(.09f, -.155f, .17f), new(.15f, -.3f, .2f)));

    // Between his eyes when they are on his nose, in the figure at rest.
    public static readonly Vector3 Nose = new(-.03f, 4.265f, .47f);
    // Between the thumb and the first finger when they close, and the end of the first finger when it is
    // straight, seen from the wrist of the hanging hand.
    static readonly Vector3 between = new(.19f, -.362f, .14f), fingertip = new(-.005f, -.55f, .12f);
    // The upper corner of the frame on the side of that hand, seen from the nose. That is where he holds them.
    public static readonly Vector3 Corner = new(-.165f, .005f, -.025f);
    static readonly Vector3 inward = new(1, -.1f, 0), corner = Nose + Corner;
    // The pocket lies along the thigh of somebody who sits, and hangs down beside the hip of somebody who stands.
    static readonly Vector3 seatedMouth = new(-.55f, 2.68f, -.12f), seatedFloor = new(-.45f, 2.44f, .16f), standingMouth = new(-.56f, 2.42f, .08f), standingFloor = new(-.5f, 2.12f, .12f);
    static readonly Vector3 seatedInto = new(.2f, -.55f, .8f), seatedOut = new(.25f, -.35f, .9f), standingInto = new(.12f, -.98f, .12f), standingOut = new(.2f, -.8f, .55f);
    static readonly Vector3 atFace = new(.2f, .93f, -.25f), palmAtFace = new(.95f, -.2f, .1f);
    static readonly Key[] on = On(seatedMouth, seatedFloor, seatedInto, seatedOut), onUp = On(standingMouth, standingFloor, standingInto, standingOut);
    static readonly Key[] off = Off(seatedMouth, seatedFloor, seatedInto, seatedOut), offUp = Off(standingMouth, standingFloor, standingInto, standingOut);
    static Key[] On(Vector3 pocketMouth, Vector3 pocketFloor, Vector3 intoPocket, Vector3 outOfPocket) => new Key[]
    {
        new(.55f, false, pocketMouth, intoPocket, false, inward),
        new(.95f, false, pocketFloor, intoPocket, true, inward),
        new(Found, false, pocketFloor + new Vector3(0, .02f, -.03f), intoPocket, true, inward),
        new(1.55f, false, pocketMouth + new Vector3(-.12f, .24f, .12f), outOfPocket, false, inward),
        // He holds them up and looks at them.
        new(2.25f, true, new(-.2f, 3.96f, 1.02f), new(.2f, .95f, .12f), true, palmAtFace, Hold.Pinch),
        new(2.6f, true, new(-.21f, 3.99f, 1f), new(.2f, .95f, .06f), true, palmAtFace, Hold.Pinch),
        new(3.05f, true, corner + new Vector3(-.005f, -.03f, .22f), atFace, false, palmAtFace, Hold.Pinch),
        new(Seated, true, corner, atFace, true, palmAtFace, Hold.Pinch),
        new(Seated + .12f, true, corner + new Vector3(-.03f, -.01f, .02f), atFace, false, palmAtFace, Hold.Pinch),
        // One push with a finger, up the nose.
        new(3.78f, true, Nose + new Vector3(-.01f, -.07f, .07f), new(.6f, .55f, -.45f), true, new(.1f, -.4f, -.9f), Hold.Point),
        new(4f, true, Nose + new Vector3(0, -.02f, .03f), new(.6f, .57f, -.47f), true, new(.1f, -.4f, -.9f), Hold.Point),
        new(4.4f, true, new(-.38f, 3.75f, .78f), new(.1f, .1f, .9f), false, new(.5f, -.8f, 0))
    };
    static Key[] Off(Vector3 pocketMouth, Vector3 pocketFloor, Vector3 intoPocket, Vector3 outOfPocket) => new Key[]
    {
        new(.55f, true, corner + new Vector3(-.12f, -.3f, .3f), new(.2f, .8f, .1f), false, palmAtFace, Hold.Pinch),
        new(Lifted, true, corner, atFace, true, palmAtFace, Hold.Pinch),
        new(1.35f, true, corner + new Vector3(-.01f, -.08f, .32f), atFace, false, palmAtFace, Hold.Pinch),
        new(1.85f, false, pocketMouth + new Vector3(-.14f, .28f, .16f), outOfPocket, false, inward),
        new(2.1f, false, pocketMouth, intoPocket, false, inward),
        new(Stowed, false, pocketFloor, intoPocket, true, inward),
        new(2.6f, false, pocketFloor + new Vector3(0, .02f, -.02f), intoPocket, true, inward),
        new(2.9f, false, pocketMouth, intoPocket, false, inward),
        // Clear of his thigh before it lies down on the knee again.
        new(3.3f, false, pocketMouth + new Vector3(-.16f, .34f, .3f), outOfPocket, false, inward)
    };
    public GrandpaChore Chore;
    public float ChoreAge;

    public static float Lasts(GrandpaChore chore) => chore switch { GrandpaChore.PutOn => PutOn, GrandpaChore.TakeOff => TakeOff, GrandpaChore.Salute => 3.05f,
        GrandpaChore.Beckon => 3.7f, GrandpaChore.Throat => 3f, GrandpaChore.Wave => 3.4f, GrandpaChore.Watch => 4.1f,
        GrandpaChore.Belly => 3.7f, GrandpaChore.Brow => 3.9f, GrandpaChore.Chin => 3.9f,
        GrandpaChore.Present => 4f, GrandpaChore.Thumb => 3.7f, GrandpaChore.Back => 3.9f, GrandpaChore.Halt => 2.6f, GrandpaChore.Drop => 3f,
        GrandpaChore.Dust => 3.7f, GrandpaChore.Rest => 4.4f, GrandpaChore.Point => 3.2f, GrandpaChore.Hush => 3.9f, GrandpaChore.Stamp => 3.3f, _ => 0 };
    // Whether anybody can see them. In the pocket nobody does.
    public static bool Seen(GrandpaChore chore, float age, bool worn) => chore switch
    {
        GrandpaChore.PutOn => age >= Found + .22f,
        GrandpaChore.TakeOff => age < Stowed - .22f,
        _ => worn
    };

    // Where he looks while his hand is busy, in degrees: down at the pocket, at the glasses, and up again.
    public static (float Side, float Down) Gaze(GrandpaChore chore, float age, float side, float down)
    {
        static (float, float) Mix((float S, float D) a, (float S, float D) b, float t) => (Lerp(a.S, b.S, Smooth(t)), Lerp(a.D, b.D, Smooth(t)));
        (float, float) free = (side, down), pocket = (-26, 26), hand = (-6, 12), front = (0, 7);
        return chore switch
        {
            GrandpaChore.PutOn when age < 1.4f => Mix(free, pocket, (age - .15f) / .7f),
            GrandpaChore.PutOn when age < 2.7f => Mix(pocket, hand, (age - 1.4f) / .7f),
            GrandpaChore.PutOn when age < 4.2f => Mix(hand, front, (age - 2.7f) / .6f),
            GrandpaChore.PutOn => Mix(front, free, (age - 4.2f) / .9f),
            GrandpaChore.TakeOff when age < 1.3f => Mix(free, front, age / .8f),
            GrandpaChore.TakeOff when age < 2.7f => Mix(front, pocket, (age - 1.3f) / .6f),
            GrandpaChore.TakeOff => Mix(pocket, free, (age - 2.7f) / .9f),
            _ => free
        };
    }

    // A place of the figure at rest that goes along with a joint.
    Vector3 With(int joint, Vector3 rest)
    {
        var (place, turn) = Joint(joint);
        return place + Vector3.Transform(rest - figure.Places[joint], Quaternion.Concatenate(Quaternion.Conjugate(figure.Turns[joint]), turn));
    }
    Vector3 Along(int joint, Vector3 way) => With(joint, figure.Places[joint] + way) - Joint(joint).Place;

    // While he sits, or stands still.
    void Busy()
    {
        bool sits = Seat > 0;
        if (Chore == GrandpaChore.Stamp) { Stamp(Math.Clamp(ChoreAge, 0, Lasts(Chore)), Lasts(Chore)); return; }
        var keys = Chore switch
        {
            GrandpaChore.PutOn => sits ? on : onUp, GrandpaChore.TakeOff => sits ? off : offUp, GrandpaChore.Salute => salute, GrandpaChore.Beckon => beckon,
            GrandpaChore.Throat => throat, GrandpaChore.Wave => wave, GrandpaChore.Watch => watch,
            GrandpaChore.Belly => belly, GrandpaChore.Brow => brow, GrandpaChore.Chin => chin,
            GrandpaChore.Present => present, GrandpaChore.Thumb => down, GrandpaChore.Back => back, GrandpaChore.Halt => halt, GrandpaChore.Drop => drop,
            GrandpaChore.Dust => dust, GrandpaChore.Rest => pocketed, GrandpaChore.Point => pointed, GrandpaChore.Hush => hush, _ => null
        };
        if (keys == null) return;
        float lasts = Lasts(Chore), age = Math.Clamp(ChoreAge, 0, lasts), last = keys[^1].At;
        // The arm leaves its swing for the first place and falls back into it after the last one.
        float weight = Smooth(age / keys[0].At) * (1 - Smooth((age - last) / (lasts - last)));
        if (!sits || Chore is not (GrandpaChore.PutOn or GrandpaChore.TakeOff)) Act(age, lasts);
        if (weight <= 0) return;
        if (Chore == GrandpaChore.Rest) Shoulder(age, weight);
        (Vector3 Tips, Vector3 Fingers) Now(int i) => (With(keys[i].Head ? head : root, keys[i].Tips), Vector3.Normalize(Along(keys[i].Head ? head : root, keys[i].Fingers)));
        int b = 0;
        while (b < keys.Length && keys[b].At < age) b++;
        // How the hand lies there: its fingers along one way and its palm to another.
        Quaternion Lies(int i)
        {
            var way = Now(i).Fingers;
            return Lying(way, Along(keys[i].Head ? head : root, keys[i].Palm));
        }
        static Vector3 Contact(Hold hold) => hold switch { Hold.Pinch => between, Hold.Point => fingertip, _ => new(0, -Reach, 0) };
        bool holds = Chore is GrandpaChore.PutOn or GrandpaChore.TakeOff;
        var contact = Contact(Hold.Flat);
        Vector3 tips;
        Quaternion points;
        if (b == 0 || b == keys.Length)
        {
            int only = b == 0 ? 0 : keys.Length - 1;
            tips = Now(only).Tips;
            points = Lies(only);
            contact = Contact(keys[only].Hold);
        }
        else
        {
            int a = b - 1;
            float span = keys[b].At - keys[a].At, t = (age - keys[a].At) / span, t2 = t * t, t3 = t2 * t;
            Vector3 p = Now(a).Tips, q = Now(b).Tips;
            // Through a place in passing, still at a stop.
            Vector3 Speed(int i) => keys[i].Stop || i == 0 || i == keys.Length - 1 ? Vector3.Zero : (Now(i + 1).Tips - Now(i - 1).Tips) / (keys[i + 1].At - keys[i - 1].At);
            tips = (2 * t3 - 3 * t2 + 1) * p + (t3 - 2 * t2 + t) * span * Speed(a) + (3 * t2 - 2 * t3) * q + (t3 - t2) * span * Speed(b);
            points = Quaternion.Normalize(Quaternion.Slerp(Lies(a), Lies(b), Smooth(t)));
            contact = Vector3.Lerp(Contact(keys[a].Hold), Contact(keys[b].Hold), Smooth(t));
        }
        // The wrist is as far behind as the hand is long. The elbow stays low and a little out.
        var wrist = tips - Vector3.Transform(contact, points);
        int[] arm = { shoulder[0], upper[0], lower[0], hand[0] };
        Span<Quaternion> hangs = stackalloc Quaternion[4];
        for (int i = 0; i < 4; i++) hangs[i] = Turns[arm[i]];
        Limb(upper[0], lower[0], hand[0], wrist, Chore is GrandpaChore.Thumb or GrandpaChore.Rest ? new Vector3(-1, -.1f, -.45f) : new Vector3(-.75f, -.55f, -.25f), 1);
        Set(hand[0], points);
        Wring(0);
        // Up and down again the joints turn, each on its own, so the hand goes in a bow and never through him.
        for (int i = 1; i < 4; i++) Turns[arm[i]] = Quaternion.Normalize(Quaternion.Slerp(hangs[i], Turns[arm[i]], weight));
        // The elbow goes a little out on the way.
        Bend(upper[0], Z(-.7f * weight * (1 - weight)));
        // Over the knee, not through it.
        if (sits) Bend(lower[0], X(-1.3f * weight * (1 - weight)));
        if (!holds) Fingers(age, weight);
        if (!holds || !fingers) return;
        // The palm of the hanging left hand looks at his leg, so the fingers close towards it.
        for (int i = 0; i < 8; i++) Curl(finger[0][i + 2], Holding(i, age), weight);
        Curl(finger[0][0], -.1f * Holds(age), weight);
        Curl(finger[0][1], 0, weight);
    }

    // The turn that takes the hanging left hand, fingers down and palm to the leg, to where it is wanted.
    static Quaternion Lying(Vector3 fingers, Vector3 palm)
    {
        var y = -Vector3.Normalize(fingers);
        var x = Vector3.Normalize(palm - y * Vector3.Dot(palm, y));
        var z = Vector3.Cross(x, y);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));
    }

    // The first finger over the frame and the thumb under it. The others are bent beside it.
    static readonly float[] around = { .8f, .6f, .88f, .68f, .92f, .8f, 1.02f, .9f }, straight = { .05f, .08f, 1.25f, 1.35f, 1.4f, 1.45f, 1.45f, 1.5f };
    float Holds(float age) => Chore == GrandpaChore.PutOn ? Smooth((age - .95f) / .2f) * (1 - Smooth((age - Seated) / .12f))
        : Smooth((age - Lifted + .18f) / .18f) * (1 - Smooth((age - Stowed) / .2f));
    float Holding(int joint, float age)
    {
        float held = Holds(age), push = Chore == GrandpaChore.PutOn ? Smooth((age - Seated - .12f) / .25f) * (1 - Smooth((age - 4.1f) / .3f)) : 0;
        return Lerp(Lerp(.25f, around[joint], held), straight[joint], push);
    }

    const float Reach = .38f;
    // How far a joint is turned from its rest.
    Quaternion Swing(int joint) => Quaternion.Concatenate(Quaternion.Conjugate(figure.Turns[joint]), Joint(joint).Turn);

    // The glasses, in the axes of the figure: where the middle of the frame is and how it is turned.
    public (Vector3 Place, Quaternion Turn) Glasses(bool worn)
    {
        var face = (With(head, Nose), Swing(head));
        float held = Chore switch
        {
            GrandpaChore.PutOn => 1 - Smooth((ChoreAge - (Seated - .15f)) / .15f),
            GrandpaChore.TakeOff => Smooth((ChoreAge - Lifted) / .15f),
            _ => worn ? 0 : 1
        };
        if (held <= 0) return face;
        // Held by one corner, and turned with the hand. On his nose that hand lies as in the keys above.
        var (wrist, _) = Joint(hand[0]);
        var turn = Swing(hand[0]);
        // Down at the pocket they lie along the fingers, so that they do not run into his body.
        float up = Smooth((wrist.Y - Joint(head).Place.Y + 1.3f) / .7f);
        var grip = Quaternion.Concatenate(Quaternion.Conjugate(Lying(atFace, palmAtFace)), Z(-PI / 2 * (1 - up)));
        var look = Quaternion.Normalize(Quaternion.Concatenate(grip, turn));
        var place = wrist + Vector3.Transform(between, turn) - Vector3.Transform(Corner, look);
        return (Vector3.Lerp(face.Item1, place, held), Quaternion.Normalize(Quaternion.Slerp(face.Item2, look, held)));
    }
}
