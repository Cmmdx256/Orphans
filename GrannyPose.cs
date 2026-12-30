using System;
using System.Numerics;
using static System.MathF;

namespace Orphans;

// Granny from the small of her back upwards, on top of whatever motion the game gives her: where she looks, how she
// holds herself and what her hands do. Everything is seen from the floor she stands on: to her right, up and ahead,
// in the units of the house. Knows nothing of the engine, so that it can be tested.
internal sealed partial class GrannyPose
{
    const int Hand = 3, Fingers = 4, Side_ = 14;
    const int spine = 0, neck = 3, head = 4;
    // A parent always stands before its children. The left arm, then the right one.
    public static readonly string[] Names = Named();
    public static readonly int[] Parents = Parented();
    static int Arm(int side, int joint) => 5 + side * Side_ + joint;

    static string[] Named()
    {
        var all = new string[5 + 2 * Side_];
        "Bip01 Spine1,Bip01 Spine2,Bip01 Spine3,Bip01 Neck,Bip01 Head".Split(',').CopyTo(all, 0);
        for (int s = 0; s < 2; s++)
        {
            string side = s == 0 ? "L" : "R";
            string[] arm = { "Clavicle", "UpperArm", "Forearm", "Hand", "Finger0" };
            for (int i = 0; i < arm.Length; i++) all[Arm(s, i)] = $"Bip01 {side} {arm[i]}";
            string[] rest = { "01", "1", "11", "2", "21", "3", "31", "4", "41" };
            for (int i = 0; i < rest.Length; i++) all[Arm(s, Fingers + 1 + i)] = $"SlendrinaMom {side} Finger{rest[i]}";
        }
        return all;
    }

    static int[] Parented()
    {
        var all = new int[5 + 2 * Side_];
        for (int i = 0; i < 5; i++) all[i] = i - 1;
        for (int s = 0; s < 2; s++)
        {
            all[Arm(s, 0)] = neck;
            for (int i = 1; i <= Hand; i++) all[Arm(s, i)] = Arm(s, i - 1);
            for (int i = 0; i < 10; i++) all[Arm(s, Fingers + i)] = i % 2 == 0 ? Arm(s, Hand) : Arm(s, Fingers + i - 1);
        }
        return all;
    }

    // Every joint as the game's motion has it, filled in before each step, and as it is afterwards.
    public readonly Vector3[] Places = new Vector3[5 + 2 * Side_];
    public readonly Quaternion[] Turns = new Quaternion[5 + 2 * Side_];

    // Where she looks, in degrees from straight ahead: to her right and to the floor, and how much of it is hers and
    // not the motion's.
    public float Side, Down, Looks;
    // The chest turned with the head, bent forward, over to her left, the head laid over, and the shoulders drawn up.
    public GrandpaPose.Bearing Posture;
    public GrannyChore Chore;
    public float Age;

    readonly Vector3[] offset = new Vector3[5 + 2 * Side_];
    readonly Quaternion[] local = new Quaternion[5 + 2 * Side_], given = new Quaternion[5 + 2 * Side_];
    float clock;

    // Along every bone of hers runs its own minus X. Seen from the resting head: up, ahead and to her right.
    static readonly Quaternion upright = Axes(-Vector3.UnitY, Vector3.UnitZ);

    public void Step(float dt)
    {
        clock += dt;
        for (int i = 0; i < local.Length; i++)
        {
            int p = Parents[i];
            var back = p < 0 ? Quaternion.Identity : Quaternion.Conjugate(Turns[p]);
            offset[i] = p < 0 ? Places[i] : Vector3.Transform(Places[i] - Places[p], back);
            local[i] = p < 0 ? Turns[i] : Quaternion.Normalize(Quaternion.Concatenate(Turns[i], back));
            given[i] = Turns[i];
        }
        var (twist, lean, roll, tilt, lift) = Posture;
        Body(lean, roll, twist, 0, tilt, 0, lift);
        float lasts = Lasts(Chore), age = Math.Clamp(Age, 0, lasts);
        Face(Side * PI / 180, Down * PI / 180, Smooth(Looks));
        if (Chore != GrannyChore.None)
        {
            Act(age, lasts);
            FreeHand(age, lasts);
            BatHand(age, lasts);
        }
        for (int i = 0; i < local.Length; i++)
        {
            int p = Parents[i];
            Turns[i] = p < 0 ? local[i] : Quaternion.Normalize(Quaternion.Concatenate(local[i], Turns[p]));
            Places[i] = p < 0 ? offset[i] : Places[p] + Vector3.Transform(offset[i], Turns[p]);
        }
    }

    static float Clamp01(float v) => Math.Clamp(v, 0, 1);
    static float Smooth(float v) { v = Clamp01(v); return v * v * (3 - 2 * v); }
    static float Lerp(float a, float b, float t) => a + (b - a) * t;
    static Quaternion X(float angle) => Quaternion.CreateFromAxisAngle(Vector3.UnitX, angle);
    static Quaternion Y(float angle) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle);
    static Quaternion Z(float angle) => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle);
    static Quaternion Then(Quaternion a, Quaternion b) => Quaternion.Concatenate(a, b);

    // The turn that brings a joint's X and Y to two directions.
    static Quaternion Axes(Vector3 x, Vector3 y)
    {
        x = Vector3.Normalize(x);
        y = Vector3.Normalize(y - x * Vector3.Dot(y, x));
        var z = Vector3.Cross(x, y);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));
    }

    (Vector3 Place, Quaternion Turn) Joint(int joint)
    {
        int p = Parents[joint];
        if (p < 0) return (offset[joint], local[joint]);
        var (place, turn) = Joint(p);
        return (place + Vector3.Transform(offset[joint], turn), Quaternion.Concatenate(local[joint], turn));
    }

    Quaternion Above(int joint) => Parents[joint] < 0 ? Quaternion.Identity : Joint(Parents[joint]).Turn;

    // Turns a joint in her own axes, whatever way its bone lies.
    void Bend(int joint, Quaternion turn)
    {
        var parent = Above(joint);
        local[joint] = Quaternion.Normalize(Then(Then(Then(local[joint], parent), turn), Quaternion.Conjugate(parent)));
    }

    void Set(int joint, Quaternion turn) => local[joint] = Quaternion.Normalize(Then(turn, Quaternion.Conjugate(Above(joint))));

    // lean: forward. roll and tilt: over to her left. turn and look: to her right. nod: the chin down.
    void Body(float lean, float roll, float turn, float nod, float tilt, float look, float lift = 0)
    {
        for (int i = 0; i < 3; i++) Bend(spine + i, Then(Then(X(lean / 3), Z(roll / 3)), Y(turn / 3)));
        for (int s = 0; s < 2; s++) Bend(Arm(s, 0), Z(s == 0 ? -lift : lift));
        Crane(Then(Then(X(nod * .4f - lean * .4f), Z(tilt * .5f)), Y(look * .4f)));
        Bend(head, Then(Then(X(nod * .6f - lean * .4f), Z(tilt * .5f)), Y(look * .6f)));
    }

    // Her shoulders hang on her neck and would go round with it, arms and all, through the dress.
    void Crane(Quaternion turn)
    {
        Quaternion left = Joint(Arm(0, 0)).Turn, right = Joint(Arm(1, 0)).Turn;
        Bend(neck, turn);
        Set(Arm(0, 0), left);
        Set(Arm(1, 0), right);
    }

    // Neck and head share the way to where she looks, as far as a neck goes.
    void Face(float side, float down, float weight)
    {
        if (weight <= 0) return;
        var aim = Then(X(down), Y(side));
        for (int i = 0; i < 2; i++)
        {
            int joint = i == 0 ? neck : head;
            var now = Then(Quaternion.Conjugate(upright), Joint(head).Turn);
            var turn = Quaternion.Normalize(Then(Quaternion.Conjugate(now), aim));
            if (turn.W < 0) turn = -turn;
            float angle = 2 * Acos(Math.Clamp(turn.W, -1, 1)), most = i == 0 ? .6f : 1.1f, part = i == 0 ? .4f : 1;
            if (angle < .001f) return;
            turn = Quaternion.Slerp(Quaternion.Identity, turn, weight * Math.Min(part, most / angle));
            if (i == 0) Crane(turn); else Bend(joint, turn);
        }
    }

    // Brings the hand of an arm to a place. The elbow goes towards the pole.
    void Limb(int side, Vector3 target, Vector3 pole)
    {
        int a = Arm(side, 1), b = Arm(side, 2), c = Arm(side, Hand);
        Vector3 start = Joint(a).Place, mid = Joint(b).Place, end = Joint(c).Place;
        var goal = BodyMotion.Elbow(start, target, Vector3.Distance(start, mid), Vector3.Distance(mid, end), pole, out var tip);
        Bend(a, BodyMotion.FromTo(mid - start, goal - start));
        mid = Joint(b).Place;
        end = Joint(c).Place;
        Bend(b, BodyMotion.FromTo(end - mid, tip - mid));
    }

    // Half of the turn of a wrist is made by the forearm. Otherwise the skin of it is wrung out.
    void Wring(int side)
    {
        int low = Arm(side, 2), hand = Arm(side, Hand);
        var axis = Vector3.Normalize(Joint(hand).Place - Joint(low).Place);
        var wanted = Joint(hand).Turn;
        Quaternion Since(int joint, Quaternion now) => Then(Quaternion.Conjugate(given[joint]), now);
        var turn = Then(Quaternion.Conjugate(Since(low, Joint(low).Turn)), Since(hand, wanted));
        float twist = 2 * Atan2(Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), axis), turn.W);
        if (twist > PI) twist -= 2 * PI;
        if (twist < -PI) twist += 2 * PI;
        Bend(low, Quaternion.CreateFromAxisAngle(axis, Math.Clamp(twist, -2.4f, 2.4f) * .5f));
        Set(hand, wanted);
    }

    // A place at her resting head that goes along with it, and a way.
    static readonly Vector3 crown = new(0, 3.955f, -.01f);
    Vector3 Place(bool atHead, Vector3 at)
    {
        if (!atHead) return at;
        var (place, turn) = Joint(head);
        return place + Vector3.Transform(at - crown, Then(Quaternion.Conjugate(upright), turn));
    }
    Vector3 Way(bool atHead, Vector3 way) => atHead ? Vector3.Transform(way, Then(Quaternion.Conjugate(upright), Joint(head).Turn)) : way;
}
