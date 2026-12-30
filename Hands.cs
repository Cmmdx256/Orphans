using System;
using System.Numerics;
using static System.MathF;

namespace Orphans;

// One hand at rest, seen from its wrist. Fingers, Across (towards the thumb) and Palm (out of
// the palm) are the directions the rest of the code turns it by.
internal sealed class HandRig
{
    public readonly Vector3 Fingers, Across, Palm, Oppose, Adduct;
    public readonly Vector3[,] Joint = new Vector3[5, 3];
    public readonly Vector3[] Tip = new Vector3[5], Flex = new Vector3[5];
    public readonly float[] Apart = new float[5], Radius = new float[5];
    // Size against the woman's hand, and the depth of the palm below the joints.
    public readonly float Scale, Skin;

    public HandRig(Vector3[] pivot, int side)
    {
        var wrist = pivot[Bones.Hand + side];
        for (int finger = 0; finger < 5; finger++)
        {
            for (int joint = 0; joint < 3; joint++) Joint[finger, joint] = pivot[Bones.Digit(side, finger, joint)] - wrist;
            // The last bone ends about as far beyond its joint as the one before it is long.
            Tip[finger] = Joint[finger, 2] + (Joint[finger, 2] - Joint[finger, 1]) * (finger == 0 ? .8f : 1.05f);
        }
        Vector3 index = Joint[Bones.Index, 0], little = Joint[Bones.Pinky, 0], thumbward = index - little;
        Palm = Vector3.Normalize(Vector3.Cross(index, little)) * (side == 0 ? 1 : -1);
        Across = Vector3.Normalize(thumbward - Palm * Vector3.Dot(thumbward, Palm));
        Fingers = Vector3.Normalize((index + little) / 2);
        Scale = Joint[Bones.Middle, 0].Length() / .213f;
        Skin = .04f * Scale;
        for (int finger = 0; finger < 5; finger++)
            Radius[finger] = Scale * finger switch { Bones.Thumb => .024f, Bones.Ring => .019f, Bones.Pinky => .016f, _ => .022f };
        Vector3 Flat(Vector3 v) => Vector3.Normalize(v - Palm * Vector3.Dot(v, Palm));
        var centre = Flat(Joint[Bones.Middle, 2] - Joint[Bones.Middle, 0]);
        for (int finger = Bones.Index; finger <= Bones.Pinky; finger++)
        {
            var along = Joint[finger, 2] - Joint[finger, 0];
            Flex[finger] = Vector3.Normalize(Vector3.Cross(along, Palm));
            var d = Flat(along);
            Apart[finger] = Atan2(Vector3.Dot(Vector3.Cross(d, centre), Palm), Vector3.Dot(d, centre)) * (180 / PI);
        }
        var thumb = Joint[Bones.Thumb, 2] - Joint[Bones.Thumb, 0];
        Flex[Bones.Thumb] = Vector3.Normalize(Vector3.Cross(thumb, Vector3.Normalize(Palm * .5f - Across)));
        // The ball of the thumb turns in front of the palm, or folds in beside the first finger.
        Oppose = Vector3.Normalize(Vector3.Cross(thumb, Palm));
        Adduct = Vector3.Normalize(Vector3.Cross(Flat(thumb), Fingers));
    }

    public static Quaternion About(Vector3 axis, float degrees) => Quaternion.CreateFromAxisAngle(axis, degrees * (PI / 180));

    // The turn of one joint against its parent for a shape, laid out as described in Grips.
    public Quaternion Turn(float[] shape, int finger, int joint)
    {
        if (finger == Bones.Thumb)
        {
            var bend = About(Flex[0], shape[1 + joint]);
            return joint == 0 ? About(Adduct, shape[Grips.Folded]) * About(Oppose, shape[0]) * bend : bend;
        }
        var turn = About(Flex[finger], shape[finger * 3 + 1 + joint]);
        return joint == 0 ? About(Palm, Apart[finger] * shape[Grips.Closed]) * turn : turn;
    }

    // The three joints and the tip of one finger, from the wrist.
    public void Chain(float[] shape, int finger, Span<Vector3> at)
    {
        var turn = Quaternion.Identity;
        at[0] = Joint[finger, 0];
        for (int joint = 0; joint < 3; joint++)
        {
            turn *= Turn(shape, finger, joint);
            var next = joint < 2 ? Joint[finger, joint + 1] : Tip[finger];
            at[joint + 1] = at[joint] + Vector3.Transform(next - Joint[finger, joint], turn);
        }
    }
}

// What a hand closes around, in the axes of the resting hand: a bar, a ball or a box.
internal struct Solid
{
    public enum Form { None, Bar, Ball, Box }
    public Form Is;
    public Vector3 Centre, X, Y, Z, Half;
    public float Radius;
    // Where a bar ends, along X from its centre.
    public float Low, High;

    // How far a point is outside, negative inside.
    public float Distance(Vector3 point)
    {
        var p = point - Centre;
        switch (Is)
        {
            // A bar runs along X.
            case Form.Bar:
                float along = Vector3.Dot(p, X), side = (p - X * along).Length() - Radius, end = Max(Low - along, along - High);
                return side > 0 && end > 0 ? Sqrt(side * side + end * end) : Max(side, end);
            case Form.Ball: return p.Length() - Radius;
            case Form.Box:
                var q = new Vector3(Abs(Vector3.Dot(p, X)), Abs(Vector3.Dot(p, Y)), Abs(Vector3.Dot(p, Z))) - Half + new Vector3(Radius);
                return Vector3.Max(q, Vector3.Zero).Length() + Min(Max(q.X, Max(q.Y, q.Z)), 0) - Radius;
            default: return 1;
        }
    }
}

// Where an item sits in a hand, and the finger shape that takes hold of it. Item is how the
// item's own axes lie against the resting hand.
internal readonly record struct HandFit(float[] Shape, Vector3 Grip, Solid Solid, Quaternion Item)
{
    // Turn takes the axes of the item into those of the resting hand.
    public static HandFit For(HandRig hand, Hold load, bool second, Quaternion turn)
    {
        var shape = new float[Grips.Angles];
        var kind = load.Kind;
        float scale = hand.Scale;
        Vector3 f = hand.Fingers, a = hand.Across, n = hand.Palm;
        Vector3 ex = Vector3.Transform(Vector3.UnitX, turn), ey = Vector3.Transform(Vector3.UnitY, turn), ez = Vector3.Transform(Vector3.UnitZ, turn);
        var size = load.Size;
        // From the point the item is held at to its middle.
        var off = load.Centre - (second ? load.Second : default);
        var middle = ex * off.X + ey * off.Y + ez * off.Z;
        // How far the item reaches from the held point in one direction of the hand.
        float Reach(Vector3 way) => Vector3.Dot(middle, way)
            + (Abs(Vector3.Dot(ex, way)) * size.X + Abs(Vector3.Dot(ey, way)) * size.Y + Abs(Vector3.Dot(ez, way)) * size.Z) / 2;

        // The thickness of a handle: the smaller of the two sides across its length.
        var long_ = Abs(size.X) >= Abs(size.Y) && Abs(size.X) >= Abs(size.Z) ? 0 : Abs(size.Y) >= Abs(size.Z) ? 1 : 2;
        float thin = long_ == 0 ? Min(size.Y, size.Z) : long_ == 1 ? Min(size.X, size.Z) : Min(size.X, size.Y);
        float Bar(float least, float most) => Math.Clamp(thin / 2, least, most) * scale;

        // A handle is longer than the hand is wide, unless said otherwise below.
        var solid = new Solid { X = a, Y = f, Z = n, Low = -9, High = 9 };
        // The most each finger may close: knuckle, middle joint and last joint.
        Vector3 most = new(85, 105, 70);
        float closed = 1;
        Vector3 grip;
        bool fore = second && kind is GripKind.Gun or GripKind.Crossbow;

        Vector3 Wrapped(float radius)
        {
            solid.Is = Solid.Form.Bar;
            solid.Radius = radius;
            return solid.Centre = f * (.172f * scale) + n * (hand.Skin + radius * .85f) + a * (.006f * scale);
        }
        // Something that rests on the palm: it is lifted until it no longer cuts into the hand.
        // Only the part over the hand counts, a long plank may well reach below it elsewhere.
        Vector3 Laid(float along, float round)
        {
            // The heel of the thumb stands proud of the palm, so what rests there sits a little higher.
            float skin = hand.Skin + .012f * scale;
            var at = f * (along * scale) + n * skin;
            solid.Is = Solid.Form.Box;
            (solid.X, solid.Y, solid.Z) = (ex, ey, ez);
            solid.Half = Vector3.Max(size / 2, new Vector3(.01f));
            solid.Radius = Min(solid.Half.X, Min(solid.Half.Y, solid.Half.Z)) * round;
            for (int pass = 0; pass < 6; pass++)
            {
                solid.Centre = at + middle;
                float depth = -1;
                for (int u = 0; u < 4; u++)
                    for (int w = -1; w <= 1; w++)
                        depth = Max(depth, -solid.Distance(f * ((.05f + .045f * u) * scale) + a * (.045f * w * scale) + n * skin));
                for (int finger = Bones.Index; finger <= Bones.Pinky; finger++)
                    depth = Max(depth, -solid.Distance(hand.Joint[finger, 0] + n * hand.Radius[finger]));
                if (depth < .002f) break;
                at += n * depth;
            }
            solid.Centre = at + middle;
            return at;
        }

        switch (kind)
        {
            case GripKind.Handle: grip = Wrapped(Bar(.028f, .05f)); break;
            case GripKind.Thick: grip = Wrapped(Bar(.06f, .095f)); break;
            case GripKind.Torch: grip = Wrapped(Bar(.04f, .07f)); break;
            case GripKind.Spray:
                grip = Wrapped(Bar(.045f, .075f));
                // The can ends above the hand, where the thumb presses the button.
                solid.Low = Math.Min(-.05f, -Reach(-a));
                solid.High = Math.Clamp(Reach(a), .05f, .15f);
                break;
            case GripKind.Gun or GripKind.Crossbow: grip = Wrapped((fore ? .05f : .04f) * scale); break;
            case GripKind.Ring or GripKind.Can:
                solid.Is = Solid.Form.Bar;
                solid.Radius = (kind == GripKind.Ring ? .014f : .026f) * scale;
                grip = solid.Centre = f * (.25f * scale) + n * (.052f * scale);
                most = new(28, 100, 72);
                break;
            case GripKind.Cup:
                solid.Is = Solid.Form.Ball;
                solid.Radius = Math.Clamp((size.X + size.Y + size.Z) / 6, .05f, .12f) * scale;
                grip = solid.Centre = f * (.152f * scale) + n * (hand.Skin + solid.Radius * .95f);
                most = new(70, 85, 60); closed = .8f;
                break;
            case GripKind.Flat: grip = Laid(.14f, .3f); most = new(45, 60, 40); break;
            case GripKind.Plank: grip = Laid(.15f, .3f); most = new(60, 80, 55); break;
            case GripKind.Box: grip = Laid(.15f, .3f); most = new(55, 70, 45); closed = .7f; break;
            case GripKind.Remote: grip = Laid(.15f, .5f); most = new(65, 80, 55); break;
            case GripKind.Soft: grip = Laid(.15f, .8f); most = new(45, 55, 35); closed = .5f; break;
            case GripKind.Big: grip = Laid(.13f, .3f); most = new(35, 48, 32); closed = .25f; break;
            // Keys and tails are pinched, which the fingers themselves place below.
            default: grip = default; closed = .6f; break;
        }
        shape[Grips.Closed] = closed;
        bool pinch = kind is GripKind.Key or GripKind.Tail;
        Span<Vector3> at = stackalloc Vector3[4];

        for (int finger = Bones.Index; finger <= Bones.Pinky; finger++)
        {
            int first = finger * 3 + 1;
            if (pinch)
            {
                // The first finger makes a half ring, the others are tucked out of the way.
                var (p, q, r) = finger == Bones.Index ? (38f, 46f, 26f) : (52f + 6 * finger, 74f + 3 * finger, 46f);
                (shape[first], shape[first + 1], shape[first + 2]) = (p, q, r);
                continue;
            }
            // The trigger finger stays along the guard.
            if (kind is GripKind.Gun or GripKind.Crossbow && !fore && finger == Bones.Index)
            {
                (shape[first], shape[first + 1], shape[first + 2]) = (8, 42, 30);
                continue;
            }
            Close(hand, shape, finger, solid, most);
        }

        // The thumb comes from the other side.
        Vector3 goal;
        float thumb = hand.Radius[Bones.Thumb];
        Vector3 knuckle = hand.Joint[Bones.Index, 0];
        switch (kind)
        {
            case GripKind.Key or GripKind.Tail:
                hand.Chain(shape, Bones.Index, at);
                goal = Vector3.Lerp(at[2], at[3], .4f) + a * (hand.Radius[Bones.Index] + thumb) * .9f;
                break;
            case GripKind.Ring or GripKind.Can:
                goal = knuckle + f * (.02f * scale) + n * (.04f * scale) + a * (.03f * scale);
                break;
            case GripKind.Spray:
                goal = solid.Centre + a * (solid.High + thumb) + n * (solid.Radius * .3f);
                break;
            case GripKind.Handle or GripKind.Thick or GripKind.Torch or GripKind.Gun or GripKind.Crossbow:
                // Round the far side of the handle, towards the fingers that come to meet it.
                goal = fore ? solid.Centre + a * (.07f * scale) - f * solid.Radius * .6f + n * solid.Radius * .7f
                    : solid.Centre + n * (solid.Radius + thumb * .9f) + f * (solid.Radius * .7f) + a * (.02f * scale);
                break;
            case GripKind.Remote:
                goal = grip + n * (Math.Clamp(Reach(n), .02f, .14f) + thumb) + a * (.02f * scale);
                break;
            case GripKind.Cup:
                goal = solid.Centre + a * (solid.Radius + thumb) * .75f + n * solid.Radius * .45f + f * solid.Radius * .4f;
                break;
            default:
                // Up beside the near edge of what lies on the palm.
                goal = f * (.13f * scale) + a * Math.Clamp(Reach(a) + thumb, .1f * scale, .19f * scale)
                    + n * (hand.Skin + Math.Clamp(Reach(n) * .5f, .02f, .07f) * scale);
                break;
        }
        Thumb(hand, shape, solid, goal);
        if (pinch)
        {
            // The thing sits between the two finger tips.
            hand.Chain(shape, Bones.Thumb, at);
            var tip = Vector3.Lerp(at[2], at[3], .75f);
            hand.Chain(shape, Bones.Index, at);
            grip = (tip + Vector3.Lerp(at[2], at[3], .5f)) / 2;
            solid.Centre = grip;
        }
        return new(shape, grip, solid, turn);
    }

    // How deep the part of a finger between two joints cuts into the thing.
    static float Depth(in Solid solid, Vector3 from, Vector3 to, float radius)
    {
        float worst = -1;
        for (int i = 1; i <= 4; i++) worst = Max(worst, radius - solid.Distance(Vector3.Lerp(from, to, i / 4f)));
        return worst;
    }

    // How deep a finger cuts anywhere beyond one of its joints.
    static float Beyond(in Solid solid, ReadOnlySpan<Vector3> at, int joint, float radius)
    {
        float worst = -1;
        for (int i = joint; i < 3; i++) worst = Max(worst, Depth(solid, at[i], at[i + 1], radius));
        return worst;
    }

    // Closes one finger joint by joint until the part beyond it touches.
    static void Close(HandRig hand, float[] shape, int finger, in Solid solid, Vector3 most)
    {
        const float Step = 3, Soft = .006f;
        Span<Vector3> at = stackalloc Vector3[4];
        int first = finger * 3 + 1;
        for (int joint = 0; joint < 3; joint++)
        {
            float limit = joint == 0 ? most.X : joint == 1 ? most.Y : most.Z, angle = joint == 0 ? -12 : 0;
            shape[first + joint] = angle;
            hand.Chain(shape, finger, at);
            float depth = Beyond(solid, at, joint, hand.Radius[finger]);
            while (angle < limit)
            {
                shape[first + joint] = Min(limit, angle + Step);
                hand.Chain(shape, finger, at);
                float next = Beyond(solid, at, joint, hand.Radius[finger]);
                if (next > Soft && next >= depth) { shape[first + joint] = angle; break; }
                angle = shape[first + joint];
                depth = next;
            }
        }
    }

    // Looks for the thumb pose whose tip comes closest to a point without cutting into the thing.
    static void Thumb(HandRig hand, float[] shape, in Solid solid, Vector3 goal)
    {
        Span<Vector3> at = stackalloc Vector3[4];
        float best = float.MaxValue;
        float turn = 0, fold = 0, bend = 0;
        void Try(float[] shape, in Solid solid, Span<Vector3> at, float t, float o, float b)
        {
            (shape[0], shape[Grips.Folded], shape[1], shape[2], shape[3]) = (t, o, b * .3f, b * .7f, b);
            hand.Chain(shape, Bones.Thumb, at);
            float cost = Vector3.Distance(at[3], goal);
            for (int i = 1; i < 3; i++) cost += 3 * Max(0, Depth(solid, at[i], at[i + 1], hand.Radius[Bones.Thumb]));
            // Of equally good poses the easier one.
            cost += .00012f * (Abs(t) + Abs(o - 15) + Abs(b - 15) * .5f);
            if (cost < best) (best, turn, fold, bend) = (cost, t, o, b);
        }
        for (float t = -35; t <= 70; t += 10)
            for (float o = -30; o <= 50; o += 10)
                for (float b = -5; b <= 65; b += 10) Try(shape, solid, at, t, o, b);
        (float t0, float o0, float b0) = (turn, fold, bend);
        for (float t = -5; t <= 5; t += 2.5f)
            for (float o = -5; o <= 5; o += 2.5f)
                for (float b = -5; b <= 5; b += 5) Try(shape, solid, at, t0 + t, o0 + o, b0 + b);
        (shape[0], shape[Grips.Folded], shape[1], shape[2], shape[3]) = (turn, fold, bend * .3f, bend * .7f, bend);
    }
}
