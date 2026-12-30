using System;
using System.Collections.Generic;
using System.Numerics;
using static System.MathF;

namespace Orphans;

// The fixed house below a point, and the free room towards a direction.
internal delegate bool GroundRay(Vector3 from, float length, out float height, out object floor);
internal delegate float RoomRay(Vector3 from, Vector3 way, float most);
internal readonly record struct Footfall(int Side, object Floor, float Volume);

internal struct BodyInput
{
    // Where the figure stands, which way it looks and how fast it is carried there.
    public Vector3 Position, Velocity;
    public float Yaw, Pitch, Dt, Limp, GestureAge;
    public int Gesture;
    public bool Low, Crawling, Prone, Away, Seated, Snap, Hunted, Speaking, Treadmill;
    public Hold Left, Right;
    // A long gun: how hard it throws its owner back, how far it hangs down to be loaded, and how far the free hand has
    // come from the pocket to the breech. All from 0 to 1.
    public float Recoil, Open, Way;
}

// The whole pose of one traveller, worked out from its own movement. Nothing but the
// position and the look comes over the network. Angles are in degrees, lengths in units
// of the house, and every turn follows the same order as the engine's.
internal sealed partial class BodyMotion
{
    public const float Soles = .595f;
    const float Rad = PI / 180;

    public readonly Vector3[] Pivot;
    // Every joint relative to its parent. Hips and thighs hang from the figure itself.
    public readonly Vector3[] Offsets = new Vector3[Bones.Count];
    public readonly Quaternion[] Turns = new Quaternion[Bones.Count];
    // Where a held thing sits, seen from each wrist, and how it is turned in the world.
    public readonly Vector3[] Grip = new Vector3[2];
    public readonly Quaternion[] ItemTurn = new Quaternion[2];
    public readonly List<Footfall> Falls = new();
    public float HipsYaw { get; private set; }
    public float Breath { get; private set; }
    public float Pitch { get; private set; }

    struct Step
    {
        public bool Swing;
        // Its time to step came while the other foot was still in the air.
        public bool Due;
        // The point under the ankle that the foot stands on, or lands on.
        public Vector3 At, From;
        public float Yaw, Theta, Progress, FromY, FromYaw, FromTheta;
        public object Floor;
    }

    readonly Step[] feet = new Step[2];
    readonly Vector3[] ankles = new Vector3[2];
    readonly float thigh, shin, upper, lower, ankle, heel, ball;
    readonly HandRig[] form = new HandRig[2];
    // How each hand takes hold of what it carries, worked out when the load changes.
    readonly HandFit[] fits = new HandFit[2];
    readonly (Hold load, bool second)[] fitted = new (Hold, bool)[2];
    readonly float[][] hand = { new float[Grips.Angles], new float[Grips.Angles] };
    readonly float[] wanted = new float[Grips.Angles];
    readonly float[] carry = new float[2], rolled = new float[2];
    readonly Hold[] held = new Hold[2];
    // The arms as they were, to glide from one kind of grip into another.
    readonly GripKind[] loaded = new GripKind[2];
    readonly Quaternion[] last = new Quaternion[8], from = new Quaternion[8];
    float changed;

    Vector3 velocity;
    float phase, owed, breathing, crouch, crawl, run, sway, lean, spread, landing, talking, air, sunk, twist, speed, stepping, fore, momentum, sideways, rise, floorWas, climbing, covered;
    bool started, moving, turning, falling;

    public BodyMotion(Vector3[] pivot)
    {
        Pivot = pivot;
        thigh = Vector3.Distance(pivot[Bones.Thigh], pivot[Bones.Shin]);
        shin = Vector3.Distance(pivot[Bones.Shin], pivot[Bones.Foot]);
        upper = Vector3.Distance(pivot[Bones.Upper], pivot[Bones.Fore]);
        lower = Vector3.Distance(pivot[Bones.Fore], pivot[Bones.Hand]);
        ankle = pivot[Bones.Foot].Y + Soles;
        heel = -.11f;
        ball = pivot[Bones.Toe].Z - pivot[Bones.Foot].Z;
        for (int side = 0; side < 2; side++)
        {
            form[side] = new HandRig(pivot, side);
            Grip[side] = form[side].Fingers * .17f + form[side].Palm * .09f;
        }
        Rest();
    }

    // The way an item is turned in the world, from the way its player looks.
    static Quaternion Held(Hold load, float yaw, float pitch) => load.Kind switch
    {
        // Long guns are held across the body, so that the other hand can reach the fore-end.
        GripKind.Gun or GripKind.Crossbow => Yaw(yaw - 20) * About(Vector3.UnitX, Math.Clamp(pitch, -74, 74)),
        // A can hangs with its handle along the way, a lamp and a tail just hang.
        GripKind.Can => Yaw(load.Size.X >= load.Size.Z ? yaw - 90 : yaw),
        GripKind.Ring or GripKind.Tail => Yaw(yaw),
        // What lies on a palm stays level enough to lie there, tipped a little towards its reader.
        GripKind.Flat => Yaw(yaw) * About(Vector3.UnitX, Math.Clamp(pitch * .3f, -14, 14) - 16),
        GripKind.Plank or GripKind.Box or GripKind.Big => Yaw(yaw) * About(Vector3.UnitX, Math.Clamp(pitch * .3f, -14, 14)),
        _ => Yaw(yaw) * About(Vector3.UnitX, Math.Clamp(pitch, -74, 74))
    };

    // The fingers are closed around the item as it lies in the hand of a figure looking straight ahead.
    HandFit Fit(int s, Hold load, bool second)
    {
        if (fits[s].Shape == null || fitted[s] != (load, second))
        {
            var item = Held(load, 0, 0);
            var wrist = Wrist(s, load, second, item, Quaternion.Identity);
            fits[s] = HandFit.For(form[s], load, second, Quaternion.Normalize(Undo(wrist) * item));
            fitted[s] = (load, second);
        }
        return fits[s];
    }

    static float Clamp01(float v) => Math.Clamp(v, 0, 1);
    static float Smooth(float v) { v = Clamp01(v); return v * v * (3 - 2 * v); }
    static float Lerp(float a, float b, float t) => a + (b - a) * t;
    static float Toward(float a, float b, float most) => Abs(b - a) <= most ? b : a + Sign(b - a) * most;
    static float Delta(float a, float b) => IEEERemainder(b - a, 360);
    static float TowardAngle(float a, float b, float most)
    {
        float d = Delta(a, b);
        return Abs(d) <= most ? b : a + Sign(d) * most;
    }
    static float Frac(float v) => v - Floor(v);
    public static Quaternion Euler(float x, float y, float z) => Quaternion.CreateFromYawPitchRoll(y * Rad, x * Rad, z * Rad);
    public static Quaternion Yaw(float degrees) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, degrees * Rad);
    static Quaternion About(Vector3 axis, float degrees) => Quaternion.CreateFromAxisAngle(axis, degrees * Rad);
    static Vector3 Turn(Quaternion by, Vector3 v) => Vector3.Transform(v, by);
    static Quaternion Undo(Quaternion q) => Quaternion.Conjugate(q);

    // The turn that takes the z axis to one direction and the y axis as close as possible to a
    // second one. The same as the engine's look rotation.
    public static Quaternion Frame(Vector3 way, Vector3 pole)
    {
        var z = Vector3.Normalize(way);
        var x = Vector3.Cross(pole, z);
        if (x.LengthSquared() < 1e-8f) x = Vector3.Cross(Abs(z.Y) < .9f ? Vector3.UnitY : Vector3.UnitX, z);
        x = Vector3.Normalize(x);
        var y = Vector3.Cross(z, x);
        return Quaternion.Normalize(Quaternion.CreateFromRotationMatrix(new Matrix4x4(
            x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, 0, 0, 0, 1)));
    }

    // Takes one pair of directions of the resting figure onto another.
    static Quaternion Aim(Vector3 rest, Vector3 restPole, Vector3 way, Vector3 pole) => Frame(way, pole) * Undo(Frame(rest, restPole));

    // One part of a two part limb. It is turned by the plane the limb bends in, which stays
    // defined when the part itself points towards the knee or elbow, as a raised thigh does.
    static Quaternion Part(Vector3 rest, Vector3 restPole, Vector3 way, Vector3 chain, Vector3 pole) =>
        Aim(rest, restPole, way, Vector3.Cross(Vector3.Cross(chain, pole), way));

    internal static Quaternion FromTo(Vector3 a, Vector3 b)
    {
        a = Vector3.Normalize(a);
        b = Vector3.Normalize(b);
        float d = Vector3.Dot(a, b);
        if (d < -.9999f) return About(Vector3.Normalize(Vector3.Cross(Abs(a.X) < .9f ? Vector3.UnitX : Vector3.UnitY, a)), 180);
        var c = Vector3.Cross(a, b);
        return Quaternion.Normalize(new Quaternion(c.X, c.Y, c.Z, 1 + d));
    }

    // Where the middle joint of a two part limb has to be, bulging towards the pole.
    internal static Vector3 Elbow(Vector3 start, Vector3 end, float a, float b, Vector3 pole, out Vector3 tip)
    {
        var delta = end - start;
        float length = delta.Length();
        var way = length > 1e-5f ? delta / length : -Vector3.UnitY;
        length = Math.Clamp(length, Abs(a - b) + .02f, (a + b) * .9995f);
        float along = (a * a - b * b + length * length) / (2 * length);
        var side = pole - way * Vector3.Dot(pole, way);
        if (side.LengthSquared() < 1e-8f) side = Vector3.Cross(way, Vector3.UnitX);
        tip = start + way * length;
        return start + way * along + Vector3.Normalize(side) * Sqrt(Math.Max(0, a * a - along * along));
    }

    void Rest()
    {
        for (int i = 0; i < Bones.Count; i++)
        {
            int parent = Bones.Parent(i);
            Offsets[i] = parent < 0 ? Pivot[i] : Pivot[i] - Pivot[parent];
            Turns[i] = Quaternion.Identity;
        }
    }

    // World places of every joint for a figure at the given place.
    public void Solve(Vector3 position, Vector3[] places, Quaternion[] turns)
    {
        var facing = Yaw(HipsYaw);
        foreach (int i in Bones.Order)
        {
            int parent = Bones.Parent(i);
            var q = parent < 0 ? facing : turns[parent];
            var p = parent < 0 ? position : places[parent];
            places[i] = p + Turn(q, Offsets[i]);
            turns[i] = q * Turns[i];
        }
    }

    // How far the figure is from standing still with both feet down. Only for checks.
    public (bool swinging, Vector3 at, float yaw, float theta) Foot(int side) => (feet[side].Swing, feet[side].At, feet[side].Yaw, feet[side].Theta);
    public float Phase => phase;
    public HandFit Fitted(int side) => fits[side];
    public float Crawled => crawl;

    Vector3 Lateral(int side, float out_) => Turn(Yaw(HipsYaw), new Vector3(side == 0 ? -out_ : out_, 0, 0));

    float Ground(GroundRay ground, Vector3 at, float floor, float root, out object surface)
    {
        surface = null;
        if (ground != null && ground(new Vector3(at.X, root + .7f, at.Z), 2.1f, out var height, out surface) && Abs(height - floor) < .75f)
            return height;
        return floor;
    }

    // Where the ankle is for a foot that stands on a point, rolled about its heel or its ball.
    Vector3 Ankle(Vector3 at, float yaw, float theta)
    {
        var facing = Yaw(yaw);
        float z = theta < 0 ? heel : ball;
        var contact = at + Turn(facing, new Vector3(0, 0, z));
        return contact + Turn(facing * About(Vector3.UnitX, theta), new Vector3(0, ankle, -z));
    }

    void Reset(in BodyInput input)
    {
        HipsYaw = input.Yaw;
        crouch = input.Low ? 1 : 0;
        crawl = input.Crawling ? 1 : 0;
        velocity = Vector3.Zero;
        owed = run = sway = lean = spread = landing = talking = air = sunk = stepping = momentum = sideways = rise = climbing = covered = 0;
        floorWas = input.Position.Y;
        fore = input.Right.Both && input.Left.Kind == GripKind.None ? 1 : 0;
        phase = .1f;
        moving = turning = falling = false;
        ResetCrawl();
        var floor = input.Position.Y - Soles;
        for (int side = 0; side < 2; side++)
        {
            var at = input.Position + Lateral(side, .24f);
            at.Y = floor;
            feet[side] = new Step { At = at, Yaw = HipsYaw + (side == 0 ? -7 : 7) };
            ankles[side] = Ankle(at, feet[side].Yaw, 0);
            carry[side] = (side == 0 ? input.Left : input.Right).Kind != GripKind.None ? 1 : 0;
        }
    }

    public void Update(in BodyInput input, GroundRay ground, RoomRay room)
    {
        Falls.Clear();
        float dt = Math.Clamp(input.Dt, 0, .1f);
        bool snap = input.Snap || !started;
        started = true;
        var root = input.Position;
        var flat = input.Away || input.Prone || input.Seated ? Vector3.Zero : new Vector3(input.Velocity.X, 0, input.Velocity.Z);
        if (flat.LengthSquared() > 64) flat = Vector3.Normalize(flat) * 8;
        if (snap) Reset(input);
        // A packet that is late or early makes the measured speed jump.
        velocity = snap ? flat : Vector3.Lerp(velocity, flat, 1 - Exp(-dt / .08f));
        float pace = velocity.Length();
        if (pace < .03f) { velocity = Vector3.Zero; pace = 0; }
        speed = pace;
        bool was = moving;
        moving = pace > (was ? .2f : .4f);
        float direction = moving ? Delta(input.Yaw, Atan2(velocity.X, velocity.Z) / Rad) : 0;
        bool back = Abs(direction) > 100 || Abs(direction) > 80 && falling;
        if (back) direction = Delta(180, direction);
        float offset = Delta(HipsYaw, input.Yaw);
        turning = !moving && !input.Away && Abs(offset) > (turning ? 2 : 50);
        if (input.Away || input.Seated || input.Prone) HipsYaw = input.Yaw;
        else if (moving || turning)
            HipsYaw = TowardAngle(HipsYaw, input.Yaw + (moving ? Math.Clamp(direction, -55, 55) * Clamp01(pace / 1.5f) : 0), dt * (moving ? 320 : 200));
        twist = Math.Clamp(Delta(HipsYaw, input.Yaw), -85, 85);
        Pitch = input.Pitch;

        crouch = Toward(crouch, input.Low && !input.Prone ? 1 : 0, dt * 5);
        crawl = Toward(crawl, input.Crawling && !input.Prone ? 1 : 0, dt * 3);
        run = Toward(run, Smooth((pace - 3.6f) / 1.8f) * (1 - .8f * crouch) * (1 - .7f * input.Limp) * (back ? .4f : 1), dt * 4);
        bool drop = !input.Away && !input.Seated && !input.Prone && input.Velocity.Y < -3;
        if (falling && !drop) landing = 1;
        falling = drop;
        air = Toward(air, drop ? 1 : 0, dt * 7);
        landing = Toward(landing, 0, dt * 3.4f);
        spread = Toward(spread, drop ? 1 : 0, dt * 6);
        sway = Toward(sway, drop ? 0 : turning ? .2f : Clamp01(pace / 2.4f), dt * 5);
        stepping = Toward(stepping, moving || feet[0].Swing || feet[1].Swing ? 1 : 0, dt * 6);
        // The first steps are short.
        momentum = Toward(momentum, moving ? 1 : 0, dt * 2.2f);
        // A stair step lifts the whole figure at once. The hips take it up over a moment.
        float climbed = root.Y - floorWas;
        floorWas = root.Y;
        rise = !drop && !input.Away && !input.Seated && Abs(climbed) < .6f ? Math.Clamp(rise - climbed, -.42f, .3f) : 0;
        rise *= Exp(-dt * 9);
        // How steep the way has been lately.
        climbing = climbing * Exp(-dt * 2) + (drop || Abs(climbed) >= .6f ? 0 : Abs(climbed));
        covered = covered * Exp(-dt * 2) + pace * dt;
        lean = Lerp(lean, Math.Clamp((flat.Length() - pace) * 3, -7, 7) * (back ? -1 : 1), 1 - Exp(-dt * 8));
        talking = Toward(talking, input.Speaking ? 1 : 0, dt * 7);
        breathing += dt * (input.Hunted ? 4.9f : 2.2f);
        Breath = Sin(breathing) * (input.Hunted ? 2.3f : 1) * (1 - .6f * sway);
        for (int side = 0; side < 2; side++)
        {
            var load = side == 0 ? input.Left : input.Right;
            if (load.Kind != GripKind.None) held[side] = load;
            ItemTurn[side] = Held(held[side], input.Yaw, input.Pitch);
            if (held[side].Kind is GripKind.Gun or GripKind.Crossbow)
                ItemTurn[side] *= About(Vector3.UnitX, 26 * input.Open - 13 * input.Recoil) * About(Vector3.UnitZ, 16 * input.Open);
            carry[side] = snap ? load.Kind != GripKind.None && !input.Prone ? 1 : 0
                : Toward(carry[side], load.Kind != GripKind.None && !input.Prone ? 1 : 0, dt * 5);
        }
        if (!snap && (input.Left.Kind != loaded[0] || input.Right.Kind != loaded[1]))
        {
            Array.Copy(last, from, 8);
            changed = 1;
        }
        loaded[0] = input.Left.Kind;
        loaded[1] = input.Right.Kind;
        changed = snap ? 0 : Toward(changed, 0, dt * 4);
        // The free hand takes the second place on a long or heavy thing.
        fore = Toward(fore, input.Right.Both && input.Left.Kind == GripKind.None ? 1 : 0, dt * 4);

        Rest();
        if (input.Prone) Lie(input);
        else if (!input.Seated)
        {
            Legs(input, ground, dt, back, was, snap);
            Arms(input, back);
            if (crawl > 0) Crawling(input, room, dt, snap);
        }
        else { for (int side = 0; side < 2; side++) feet[side].Swing = false; Head(input, Quaternion.Identity); }
        for (int i = 0; i < 8; i++)
        {
            int bone = (i < 2 ? Bones.Upper : i < 4 ? Bones.Fore : i < 6 ? Bones.Hand : Bones.Twist) + (i & 1);
            if (changed > 0 && !input.Prone && !input.Seated) Turns[bone] = Quaternion.Slerp(Turns[bone], from[i], Smooth(changed));
            last[i] = Turns[bone];
        }
        Hands(input, dt, snap);
        Crease();
    }

    public void Crease()
    {
        for (int i = 0; i < 4; i++) Turns[Bones.Bend + i] = Quaternion.Slerp(Quaternion.Identity, Turns[Bones.Shin + i], .5f);
    }

    // The stance roll of a walking foot: heel first, flat, then up on the ball.
    float Roll(float s, float forward, float duty)
    {
        float strike = Lerp(17, 7, run), off = Lerp(36, 30, run), leave = Lerp(.56f, .45f, run);
        float start = 1 - Smooth(s / .2f), end = Smooth((s - leave) / (1 - leave));
        return forward >= 0
            ? forward * (-strike * start + off * end)
            : -forward * (12 * start - 6 * end);
    }

    void Legs(in BodyInput input, GroundRay ground, float dt, bool back, bool was, bool snap)
    {
        var root = input.Position;
        float floor = root.Y - Soles;
        var facing = Yaw(HipsYaw);
        var ahead = Turn(facing, Vector3.UnitZ);
        var way = moving ? velocity / speed : ahead;
        float forward = Vector3.Dot(way, ahead);
        float limp = input.Limp;
        float duty = Lerp(Lerp(.62f, .32f, run), .6f, crouch);
        float length = Math.Clamp(1.35f + .53f * speed, 1.6f, 5.6f);
        // Crouched legs cannot stride: they take short, quick steps instead.
        length = Lerp(length, Math.Min(length * .74f, 2.2f), crouch);
        // Feet cannot pass through each other, so steps to the side are short and quick.
        float across_ = moving ? Abs(Vector3.Cross(way, ahead).Y) : 0;
        sideways = Toward(sideways, across_, dt * 4);
        length *= 1 - .45f * across_;
        if (back) length *= .8f;
        // On stairs people take them one or two at a time.
        length *= 1 - .7f * Math.Min(.6f, climbing / Math.Max(covered, .3f));
        float rate = moving ? Math.Max(speed / length, .55f) : 0;
        // A planted foot cannot be left further behind than a leg is long.
        float Duty(int side) => Math.Min(Math.Clamp(duty + limp * (side == 1 ? -.1f : .07f), .28f, .75f), 1.9f / length);
        float Shift(int side) => side == 0 ? 0 : .5f;
        float Width() => Lerp(.24f, Lerp(.17f, .14f, run), sway) + .06f * crouch + .3f * across_;

        // A moving treadmill: the picture in the menu walks on the spot.
        if (input.Treadmill)
            for (int side = 0; side < 2; side++) feet[side].At -= velocity * dt;

        for (int side = 0; side < 2; side++)
        {
            ref var foot = ref feet[side];
            // An elevator, a teleport or a wild correction leaves the old footprint behind.
            var away = foot.At - root;
            away.Y = 0;
            if (away.LengthSquared() > 6.3f)
            {
                foot = new Step { At = root + Lateral(side, Width()), Yaw = HipsYaw };
                foot.At.Y = floor;
            }
            if (Abs(foot.At.Y - floor) > .85f) foot.At.Y = floor;
            // Put down before the fall was over, or the body was set right since: standing, nothing
            // else would ever bring that foot to the floor. On a stair it rests on its own step.
            else if (!moving && !foot.Swing && Abs(foot.At.Y - floor) > .03f)
                foot.At.Y = Toward(foot.At.Y, Ground(ground, foot.At, floor, root.Y, out _), dt * 4);
        }

        if (air > .5f)
        {
            Hang(input, facing);
            return;
        }

        int behind_ = Vector3.Dot(feet[0].At - root, way) <= Vector3.Dot(feet[1].At - root, way) ? 0 : 1;
        if (moving && !was && !(feet[0].Swing && feet[1].Swing))
        {
            // Start with the foot that is left behind, or with one that is in the air already.
            int lead = feet[0].Swing ? 0 : feet[1].Swing ? 1 : behind_;
            if (!feet[lead].Swing) Lift(lead, root);
            float led = Duty(lead);
            phase = Frac(led - Shift(lead) + .001f + (1 - led) * feet[lead].Progress);
        }
        float before = phase;
        // The rhythm follows the feet: a step that came late or early moves it, but never backwards.
        float follow = moving ? Math.Clamp(owed, -.7f * rate * dt, 1.5f * dt) : 0;
        owed = moving ? owed - follow : 0;
        phase = Frac(phase + rate * dt + follow);

        if (moving)
        {
            for (int turn = 0; turn < 2; turn++)
            {
                // While both are down a foot does not step away from one that is well behind it.
                int side = turn == 0 ? behind_ : 1 - behind_;
                ref var foot = ref feet[side];
                if (foot.Swing || turn == 1 && !feet[behind_].Swing && Vector3.Dot(foot.At - feet[behind_].At, way) > .25f) continue;
                float d = Duty(side), q0 = Frac(before + Shift(side)), q1 = Frac(phase + Shift(side));
                bool crossed = q0 < d && (q1 >= d || q1 < q0);
                var rest = root + Lateral(side, Width());
                var gap = foot.At - rest;
                gap.Y = 0;
                float ahead_ = Vector3.Dot(gap, way), stance = d * length;
                // Left too far behind or on the wrong side after a turn: step now.
                bool stretched = -ahead_ > stance * .55f + .3f || ahead_ > stance * .42f + .55f || Abs(Vector3.Cross(gap, way).Y) > .8f;
                // Nobody waits for the beat with both feet behind the body.
                stretched |= !feet[1 - side].Swing && ahead_ < -.2f && Vector3.Dot(feet[1 - side].At - root, way) < -.2f;
                // Below half of the time on the floor both feet are in the air for a moment.
                bool free = !feet[1 - side].Swing || (run > .3f || d < .5f) && (feet[1 - side].Progress > .45f
                    || -ahead_ > stance * .55f + .6f && feet[1 - side].Progress > .25f);
                // The share of a step on the floor changes with the speed, so its end can be passed unseen.
                foot.Due = (foot.Due || crossed || q1 >= d) && ahead_ < stance * -.12f;
                if (!(crossed || stretched || foot.Due) || !free) continue;
                float error = Frac(d - Shift(side) - phase + .5f) - .5f;
                if (Abs(error) > .03f) owed = error;
                Lift(side, root);
            }
        }
        else if (!feet[0].Swing && !feet[1].Swing)
        {
            // Standing: put a foot that is out of place back under the body, one at a time.
            float worst = 0;
            int move = -1;
            for (int side = 0; side < 2; side++)
            {
                var rest = root + Lateral(side, Width());
                var gap = feet[side].At - rest;
                gap.Y = 0;
                float turned = Abs(Delta(feet[side].Yaw, HipsYaw + (side == 0 ? -7 : 7)));
                float wrong = Math.Max(gap.Length() / .28f, turned / 30);
                if (wrong > 1 && wrong > worst) { worst = wrong; move = side; }
            }
            if (move >= 0) Lift(move, root);
        }

        for (int side = 0; side < 2; side++)
        {
            ref var foot = ref feet[side];
            float d = Duty(side);
            float toe = HipsYaw + (side == 0 ? -7 : 7);
            float hurt = side == 1 ? 1 - .6f * limp : 1;
            if (!foot.Swing)
            {
                float q = Frac(phase + Shift(side));
                float s = q < d ? q / d : q < (d + 1) / 2 ? 1 : 0;
                float want = moving ? Roll(s, forward, d) * hurt : 0;
                // A foot left far behind comes up on its ball, as in pushing off.
                if (moving && forward > .3f)
                {
                    float behind = Vector3.Dot(root - foot.At, way);
                    want = Math.Max(want, Math.Clamp((behind - d * length * .32f) * 70, 0, 48) * hurt);
                }
                foot.Theta = Toward(foot.Theta, want, dt * (moving ? 420 : 130));
                ankles[side] = Ankle(foot.At, foot.Yaw, foot.Theta);
                continue;
            }
            float time = moving ? (1 - d) / Math.Max(rate, .95f) * (.55f + .45f * momentum) : .32f;
            // A quicker step while the other foot is being left behind.
            if (moving && !feet[1 - side].Swing)
                time /= 1 + 1.6f * Clamp01((Vector3.Dot(root - feet[1 - side].At, way) - d * length * .62f) / .4f);
            foot.Progress += dt / time;
            float left = Math.Max(0, 1 - foot.Progress) * time;
            var centre = root + (input.Treadmill ? Vector3.Zero : velocity * left);
            float reach = moving ? Math.Min(d * length * .42f, 1.15f) * Clamp01(speed / 1.1f) * (.35f + .65f * momentum) : 0;
            var target = centre + Lateral(side, Width()) + way * reach;
            target.Y = Ground(ground, target, floor, root.Y, out var surface);
            float land = moving ? Roll(0, forward, d) * hurt : 0;
            if (foot.Progress >= 1)
            {
                // Never put a foot down where the body can no longer reach it.
                foot = new Step { At = target, Yaw = toe, Theta = land, Floor = surface };
                ankles[side] = Ankle(foot.At, foot.Yaw, foot.Theta);
                Falls.Add(new Footfall(side, surface, (input.Low ? .3f : 1) * (moving ? 1 : .4f)));
                continue;
            }
            float p = foot.Progress, p2 = p * p, p3 = p2 * p;
            float slope = moving ? -(1 - d) / d * .6f : 0;
            float e = (p3 - 2 * p2 + p) * slope + (-2 * p3 + 3 * p2) + (p3 - p2) * slope;
            var end = Ankle(target, toe, land);
            var relative = end - centre;
            var here = root + Vector3.Lerp(foot.From, relative, e);
            float lift = Lerp(Lerp(.17f, .5f, run), .12f, crouch) * (moving ? Clamp01(.35f + speed / 2.5f) : .7f) * hurt;
            // A kick back early in the swing, then the foot is carried low and put down.
            float bell = Sin(PI * Pow(p, Lerp(.8f, .65f, run)));
            here.Y = Lerp(foot.FromY, end.Y, Smooth(p)) + lift * bell;
            float theta = Lerp(foot.FromTheta, land, Smooth(p)) + (moving ? forward * Lerp(8, 30, run) * Sin(PI * Clamp01(p * 1.4f)) : 0);
            foot.Theta = theta;
            foot.Yaw = foot.FromYaw + Delta(foot.FromYaw, toe) * Smooth(p);
            foot.At = new Vector3(here.X, target.Y, here.Z) - Turn(Yaw(foot.Yaw), new Vector3(Ankle(Vector3.Zero, 0, theta).X, 0, Ankle(Vector3.Zero, 0, theta).Z));
            ankles[side] = here;
        }
        Body(input, floor, facing, forward, duty, dt, snap);
    }

    void Lift(int side, Vector3 root)
    {
        ref var foot = ref feet[side];
        var at = Ankle(foot.At, foot.Yaw, foot.Theta);
        var relative = at - root;
        foot.Swing = true;
        foot.Due = false;
        foot.Progress = 0;
        foot.From = relative;
        foot.FromY = at.Y;
        foot.FromYaw = foot.Yaw;
        foot.FromTheta = foot.Theta;
    }

    // In a fall the feet leave the floor and dangle, and they are put down again where they end up.
    void Hang(in BodyInput input, Quaternion facing)
    {
        var root = input.Position;
        var places = new Vector3[2];
        for (int side = 0; side < 2; side++)
        {
            var at = root + Turn(facing, new Vector3(side == 0 ? -.3f : .3f, -Soles + ankle + .2f, side == 0 ? .18f : -.06f));
            ankles[side] = Vector3.Lerp(ankles[side], at, air);
            feet[side] = new Step { At = new Vector3(ankles[side].X, root.Y - Soles, ankles[side].Z), Yaw = HipsYaw, Theta = 25 };
        }
        Body(input, root.Y - Soles, facing, 0, .6f, Math.Clamp(input.Dt, 0, .1f), false);
    }

    // Hips, legs, chest and head for ankles that are already placed.
    void Body(in BodyInput input, float floor, Quaternion facing, float forward, float duty, float dt, bool snap)
    {
        var root = input.Position;
        float limp = input.Limp;
        float wave = Cos(2 * PI * phase);
        float walkBob = -.034f * Cos(4 * PI * (phase - .06f));
        float runBob = -.075f * Cos(4 * PI * (phase - duty / 2));
        float bob = Lerp(walkBob, runBob, run) * sway * (1 - .5f * crouch);
        // The hip drops while the weight is on the hurt leg.
        float q = Frac(phase + .5f), hurting = limp * stepping * (q < duty ? Sin(PI * q / duty) : 0);
        float shift = input.Away ? 0 : Sin(breathing * .41f) * (1 - sway) * (1 - stepping);
        float height = Pivot[Bones.Hips].Y - .006f - .78f * crouch + bob - .2f * Sin(PI * Clamp01(landing))
            - .1f * hurting + .006f * Breath + rise;
        float side = -Cos(2 * PI * (phase - .31f)) * Lerp(.055f, .025f, run) * sway + .06f * shift;
        float pelvisYaw = Lerp(6, 10, run) * wave * sway * (1 - .5f * crouch) * (forward >= 0 ? 1 : -1);
        float pelvisRoll = Lerp(3.6f, 2.5f, run) * Cos(2 * PI * (phase - .81f)) * sway + 2.2f * shift;
        float pelvisPitch = 13 * crouch + 1.5f * sway + 3 * run;
        var pelvis = Euler(pelvisPitch, pelvisYaw, pelvisRoll);
        var hips = new Vector3(Pivot[Bones.Hips].X + side, height, Pivot[Bones.Hips].Z - .1f * crouch);

        // The hips come down as far as the legs need to reach both ankles.
        float need = 0;
        for (int s = 0; s < 2; s++)
        {
            var from = root + Turn(facing, hips + Turn(pelvis, Pivot[Bones.Thigh + s] - Pivot[Bones.Hips]));
            var d = from - ankles[s];
            float flat = d.X * d.X + d.Z * d.Z, most = (thigh + shin) * .998f;
            float top = ankles[s].Y + Sqrt(Math.Max(.04f, most * most - flat));
            // A foot in the air is not reached for until it is nearly down.
            need = Math.Max(need, (from.Y - top) * (feet[s].Swing ? Smooth((feet[s].Progress - .65f) / .35f) : 1));
        }
        need = Math.Min(need, .55f);
        sunk = snap || need > sunk ? need : Toward(sunk, need, dt * .9f);
        hips.Y -= sunk;
        Offsets[Bones.Hips] = hips;
        Turns[Bones.Hips] = pelvis;

        for (int s = 0; s < 2; s++)
        {
            int sign = s == 0 ? -1 : 1;
            var from = root + Turn(facing, hips + Turn(pelvis, Pivot[Bones.Thigh + s] - Pivot[Bones.Hips]));
            float yaw = feet[s].Yaw, theta = feet[s].Theta;
            // Knees point where the foot points, a little outwards in a crouch.
            var pole = Turn(Yaw(HipsYaw + Delta(HipsYaw, yaw) * .7f), new Vector3(sign * (.03f + .34f * crouch), 0, 1));
            var knee = Elbow(from, ankles[s], thigh, shin, pole, out var end);
            var rest = Pivot[Bones.Shin + s] - Pivot[Bones.Thigh + s];
            var over = Part(rest, Vector3.UnitZ, knee - from, end - from, pole);
            var under = Part(Pivot[Bones.Foot + s] - Pivot[Bones.Shin + s], Vector3.UnitZ, end - knee, end - from, pole);
            var sole = Yaw(yaw) * About(Vector3.UnitX, theta);
            Offsets[Bones.Thigh + s] = Turn(Undo(facing), from - root);
            Turns[Bones.Thigh + s] = Undo(facing) * over;
            Turns[Bones.Shin + s] = Undo(over) * under;
            Turns[Bones.Foot + s] = Undo(under) * sole;
            // The toes stay on the floor while the heel comes up.
            Turns[Bones.Toe + s] = About(Vector3.UnitX, -Math.Max(0, theta) * (feet[s].Swing ? .4f : 1));
        }

        float chestYaw = -1.65f * pelvisYaw + .42f * twist;
        float chestPitch = 17 * crouch + 3 * sway + 6 * run + .7f * lean + .85f * Breath + 7 * landing + 2.5f * hurting
            - 5 * input.Recoil + 5 * input.Open;
        float chestRoll = -.75f * pelvisRoll - 7 * hurting;
        Turns[Bones.Chest] = Undo(pelvis) * Euler(chestPitch + pelvisPitch * .3f, pelvisYaw + chestYaw, chestRoll);
        Head(input, pelvis * Turns[Bones.Chest]);
    }

    // The head keeps looking where the player looks while the body moves below it.
    void Head(in BodyInput input, Quaternion chest)
    {
        float nod = 0;
        if (input.Gesture != 0 && input.GestureAge < 1.6f)
        {
            float blend = Smooth(Math.Min(input.GestureAge, 1.6f - input.GestureAge) * 4.5f);
            nod = blend * (input.Gesture == Gestures.Hush ? 9 : 5 * Sin(input.GestureAge * 10));
        }
        float speech = talking * Sin(breathing * 5);
        float yaw = input.Seated ? 0 : input.Yaw - HipsYaw;
        var look = Yaw(Math.Clamp(Delta(0, yaw), -85, 85)) * Euler(Math.Clamp(input.Pitch * .65f, -48, 48) + nod + 2 * speech, 0, speech);
        // A little of the body's sway still shows.
        Turns[Bones.Head] = Quaternion.Slerp(Undo(chest) * look, look, .1f);
    }

    void Arms(in BodyInput input, bool back)
    {
        var root = input.Position;
        var facing = Yaw(HipsYaw);
        float cycle = Cos(2 * PI * (phase - .05f));
        float amp = Lerp(19, 34, run) * sway * (1 - .45f * crouch) * (back ? .6f : 1) * (1 - .45f * sideways);
        for (int s = 0; s < 2; s++)
        {
            int sign = s == 0 ? -1 : 1;
            float swing = (s == 1 ? 1 : -1) * cycle * (input.Limp > 0 ? 1 - .3f * input.Limp : 1);
            // The elbow only bends forwards, so the upper arm has to reach further back than the hand shows.
            float pitch = -3 + 7 * sway - amp * swing - 9 * crouch - 18 * air;
            float elbow = Lerp(10 + (4 + 14 * Math.Max(0, swing)) * sway, 72 + 20 * swing, run * sway) + 22 * crouch + 25 * air;
            float out_ = 4.5f + 1.5f * sway + 55 * spread + 4 * crouch;
            Turns[Bones.Upper + s] = Euler(pitch, 0, sign * out_);
            Turns[Bones.Fore + s] = Euler(-elbow, 0, 0);
        }

        // The hands go where what they hold has to be. The right one first: it leads the left.
        var pelvis = Turns[Bones.Hips];
        var chest = pelvis * Turns[Bones.Chest];
        var centre = root + Turn(facing, Offsets[Bones.Hips] + Turn(pelvis, Offsets[Bones.Chest]));
        var front = Turn(facing * chest, Vector3.UnitZ);
        var frame = Yaw(front.X * front.X + front.Z * front.Z > .01f ? Atan2(front.X, front.Z) / Rad : HipsYaw);
        float tilt = Math.Clamp(input.Pitch, -74, 74);
        var turned = new[] { ItemTurn[0], ItemTurn[1] };
        Quaternion Item(Hold load) => load == held[0] ? turned[0] : turned[1];
        // A gun swings about the middle of its two hands, so the grip rises as the muzzle drops.
        float Raise(Hold load) => load.Kind is GripKind.Ring or GripKind.Can or GripKind.Tail ? 0
            : load.Kind is GripKind.Gun or GripKind.Crossbow ? .18f * Sin(tilt * Rad) : Math.Clamp(-tilt * .005f, -.3f, .3f);
        void Arm(int s, Hold load, bool second, Vector3 target, float weight, ref Vector3 grip)
        {
            var want = Wrist(s, load, second, Item(load), frame);
            var local = Fit(s, load, second).Grip;
            if (!second) Grip[s] = local;
            var shoulder = centre + Turn(facing * chest, Pivot[Bones.Upper + s] - Pivot[Bones.Chest]);
            // An arm that crosses the body to a fore-end keeps its elbow in front of the ribs.
            var pole = Turn(frame, second && load.Kind is GripKind.Gun or GripKind.Crossbow ? new Vector3(-1, -.75f, .25f)
                : new Vector3(s == 0 ? -.42f : .42f, -.9f, -.4f));
            var wrist = Reach(s, shoulder, target - Turn(want, local), want, pole, weight, facing * chest);
            grip = wrist + Turn(want, local);
        }
        Vector3 leading = default, unused = default;
        var right = held[1];
        if (carry[1] > 0 && right.Kind != GripKind.None)
        {
            var place = Carried(right, 1);
            place.Y += Raise(right);
            if (right.Kind is GripKind.Gun or GripKind.Crossbow) place += new Vector3(0, .03f * input.Recoil - .03f * input.Open, -.11f * input.Recoil);
            var both = centre + Turn(frame, place);
            var one = both;
            if (right.Kind is GripKind.Big or GripKind.Plank)
            {
                both -= Turn(Item(right), right.Second) / 2;
                one = centre + Turn(frame, new Vector3(.36f, place.Y, place.Z));
            }
            Arm(1, right, false, Vector3.Lerp(one, both, fore), carry[1], ref leading);
        }
        if (carry[0] > 0 && held[0].Kind != GripKind.None)
        {
            var place = Carried(held[0], 0);
            place.Y += Raise(held[0]);
            Arm(0, held[0], false, centre + Turn(frame, place), carry[0], ref unused);
        }
        if (fore > 0 && carry[1] > 0 && right.Both)
        {
            var under = leading + Turn(Item(right), right.Second);
            if (input.Open > 0)
            {
                // The hand leaves the fore-end, takes a shell out of the pocket and puts it in from above.
                var pocket = centre + Turn(frame, new Vector3(-.3f, -.6f, .2f));
                var breech = leading + Turn(Item(right), right.Second * .4f + new Vector3(0, .1f, 0));
                under = Vector3.Lerp(under, Vector3.Lerp(pocket, breech, input.Way), input.Open);
            }
            Arm(0, right, true, under, fore * carry[1], ref unused);
        }

        // Gestures use a free hand. With both hands full the light itself waves, beckons and points.
        float age = input.GestureAge;
        bool rightFull = input.Right.Kind != GripKind.None, leftFull = input.Left.Kind != GripKind.None;
        int gesture = age < 1.6f && crawl <= 0 ? input.Gesture : 0;
        float blend = gesture == 0 ? 0 : Smooth(Math.Min(age, 1.6f - age) * 4.5f);
        int free = !rightFull ? 1 : !leftFull || gesture != 0 && gesture != Gestures.Hush ? 0 : -1;
        float speech = talking * Sin(breathing * 5);
        if (free >= 0 && talking > 0) Turns[Bones.Fore + free] *= Euler(5 * speech - 9 * talking, 0, 0);
        if (free >= 0 && blend > 0) Signal(input, free, gesture, age, blend);
    }

    // Where the grip of a held thing is, seen from the middle of the chest.
    static Vector3 Carried(Hold load, int s)
    {
        int sign = s == 0 ? -1 : 1;
        var (out_, up, ahead) = load.Kind switch
        {
            GripKind.Ring => (.46f, .1f, .5f),
            GripKind.Torch => (.42f, -.05f, .55f),
            GripKind.Gun or GripKind.Crossbow => (.28f, -.2f, .18f),
            GripKind.Big or GripKind.Plank => (0, -.12f, .62f),
            GripKind.Flat => (.27f, -.02f, .58f),
            GripKind.Key => (.34f, .1f, .62f),
            GripKind.Can or GripKind.Tail => (.52f, -.46f, .12f),
            GripKind.Soft => (.18f, -.08f, .46f),
            GripKind.Spray => (.34f, .1f, .58f),
            _ => (.4f, .03f, .56f)
        };
        // A deep thing is held far enough out to clear the belly.
        if (load.Kind is GripKind.Big or GripKind.Plank or GripKind.Soft or GripKind.Flat or GripKind.Box)
            ahead = Math.Clamp(.27f + load.Size.Z * .5f, ahead, .9f);
        return new Vector3(sign * out_, up, ahead);
    }

    // How a hand has to be turned to close around the thing it holds.
    Quaternion Wrist(int s, Hold load, bool fore, Quaternion item, Quaternion frame)
    {
        var ahead = Turn(frame, Vector3.UnitZ);
        var up = Vector3.UnitY;
        var inward = Turn(frame, new Vector3(s == 0 ? 1 : -1, 0, 0));
        // The long side of the item, taken from the thumb side towards the front or up.
        var axis = load.Axis.LengthSquared() > .5f ? Turn(item, load.Axis) : up;
        if (Vector3.Dot(axis, up + ahead * .4f) < 0) axis = -axis;
        if (Abs(Vector3.Dot(axis, inward)) > .9f) axis = up;
        var hand = form[s];
        Quaternion Fingers(Vector3 way, Vector3 face) => Aim(hand.Fingers, hand.Palm, way, face);
        Quaternion Around(Vector3 thumbs, Vector3 face) => Aim(hand.Across, hand.Palm, thumbs, face);
        if (fore && load.Kind is GripKind.Gun or GripKind.Crossbow)
            return Aim(hand.Palm, hand.Fingers, Turn(item, up), inward + ahead * .25f);
        return load.Kind switch
        {
            // Round the neck of the stock, the first finger forward on the trigger.
            GripKind.Gun or GripKind.Crossbow => Around(Turn(item, new Vector3(0, .65f, .75f)), inward),
            // A lamp's handle runs across it: the hand comes over it from behind, palm down.
            GripKind.Ring => Fingers(ahead - up * .45f, -up - ahead * .45f),
            GripKind.Can => Fingers(-up + ahead * .1f, inward),
            GripKind.Torch => Around(Turn(item, new Vector3(0, .15f, 1)), inward),
            // Under what rests on the palm, and level with it.
            GripKind.Flat => Fingers(ahead, Turn(item, up) + inward * .1f),
            GripKind.Plank => Fingers(ahead + inward * .15f, up + inward * .1f),
            GripKind.Key => Fingers(ahead - up * .15f, inward - up * .7f),
            GripKind.Tail => Fingers(ahead * .5f - up, inward),
            GripKind.Big => Fingers(ahead + up * .15f, inward + up * .12f),
            GripKind.Soft => Fingers(ahead + inward * .2f, up + inward * .15f),
            GripKind.Cup => Fingers(ahead, up * .8f + inward * .6f),
            GripKind.Box => Fingers(ahead + inward * .1f, up + inward * .12f),
            GripKind.Remote => Fingers(ahead, inward + up * .8f),
            _ => Around(axis, inward)
        };
    }

    // A two part reach to a wrist. The forearm takes half of the hand's twist.
    Vector3 Reach(int s, Vector3 shoulder, Vector3 wrist, Quaternion want, Vector3 pole, float weight, Quaternion chest, float most = 72)
    {
        var rest = Pivot[Bones.Fore + s] - Pivot[Bones.Upper + s];
        var forward = Pivot[Bones.Hand + s] - Pivot[Bones.Fore + s];
        var elbow = Elbow(shoulder, wrist, upper, lower, pole, out var tip);
        var over = Part(rest, -Vector3.UnitZ, elbow - shoulder, tip - shoulder, pole);
        var under = Part(forward, -Vector3.UnitZ, tip - elbow, tip - shoulder, pole);
        var axis = Vector3.Normalize(forward);
        var turn = Undo(under) * want;
        if (turn.W < 0) turn = -turn;
        float part = Vector3.Dot(new Vector3(turn.X, turn.Y, turn.Z), axis);
        float roll = 2 * Atan2(part, turn.W) / Rad;
        // Half a turn can be read either way round: stay on the side of the frame before.
        if (Abs(roll - rolled[s]) > 180) roll += 360 * Sign(rolled[s] - roll);
        rolled[s] = Math.Clamp(roll, -215, 215);
        var spin = About(axis, roll);
        var bend = turn * Undo(spin);
        if (bend.W < 0) bend = -bend;
        // A wrist only goes so far.
        float angle = 2 * Acos(Math.Min(1, bend.W)) / Rad;
        if (angle > most) bend = Quaternion.Slerp(Quaternion.Identity, bend, most / angle);
        roll = Math.Clamp(roll, -135, 135);
        spin = About(axis, roll);
        Turns[Bones.Upper + s] = Quaternion.Slerp(Turns[Bones.Upper + s], Undo(chest) * over, weight);
        Turns[Bones.Fore + s] = Quaternion.Slerp(Turns[Bones.Fore + s], Undo(over) * under, weight);
        Turns[Bones.Hand + s] = Quaternion.Slerp(Turns[Bones.Hand + s], bend * spin, weight);
        Turns[Bones.Twist + s] = Quaternion.Slerp(Turns[Bones.Twist + s], About(axis, roll / 2), weight);
        return tip;
    }

    // Wave, come here, be quiet and look there.
    void Signal(in BodyInput input, int s, int gesture, float age, float blend)
    {
        int sign = s == 0 ? -1 : 1;
        var places = new Vector3[Bones.Count];
        var turns = new Quaternion[Bones.Count];
        Solve(input.Position, places, turns);
        var facing = Yaw(input.Yaw);
        float beat = Sin(age * 14);
        Quaternion over, under;
        var shoulder = places[Bones.Upper + s];
        var rest = Pivot[Bones.Fore + s] - Pivot[Bones.Upper + s];
        if (gesture == Gestures.Hush)
        {
            // The raised first finger, not the palm, meets the lips.
            var mouth = places[Bones.Head] + Turn(turns[Bones.Head], new Vector3(0, .08f, .26f));
            var want = Aim(form[s].Fingers, form[s].Palm, Turn(facing, new Vector3(-.25f * sign, 1, .1f)), Turn(facing, new Vector3(-sign, 0, .25f)));
            var tip = Pivot[Bones.Digit(s, Bones.Index, 2)] * 2 - Pivot[Bones.Digit(s, Bones.Index, 1)] - Pivot[Bones.Hand + s];
            var pole = Turn(facing, new Vector3(.5f * sign, -1, .5f));
            Reach(s, shoulder, mouth - Turn(want, tip), want, pole, blend, turns[Bones.Chest], 80);
            return;
        }
        else if (gesture == Gestures.Point)
        {
            over = facing * Euler(input.Pitch - 90, 0, 0) * Euler(0, -40 * sign, 0);
            under = facing * Euler(input.Pitch - 94, 0, 0) * Euler(0, -60 * sign, 0);
        }
        else
        {
            bool wave = gesture == Gestures.Wave;
            over = facing * Euler(wave ? -48 : -46, 0, sign * (wave ? 63 : 14)) * Euler(0, (wave ? -25 : 25) * sign, 0);
            under = facing * Euler(wave ? -165 : -118 + 24 * beat, 0, wave ? sign * 31 * beat : 0) * Euler(0, (wave ? -75 : 75) * sign, 0);
        }
        var chest = turns[Bones.Chest];
        var old = turns[Bones.Fore + s];
        var up = Quaternion.Slerp(turns[Bones.Upper + s], over, blend);
        var low = Quaternion.Slerp(old, under, blend);
        Turns[Bones.Upper + s] = Undo(chest) * up;
        Turns[Bones.Fore + s] = Undo(up) * low;
        Turns[Bones.Hand + s] = Quaternion.Slerp(Turns[Bones.Hand + s], Quaternion.Identity, blend);
        Turns[Bones.Twist + s] = Quaternion.Slerp(Turns[Bones.Twist + s], Quaternion.Identity, blend);
    }

    // Fingers close around the load, open for a gesture, or hang loosely.
    void Hands(in BodyInput input, float dt, bool snap)
    {
        float age = input.GestureAge;
        bool rightFull = input.Right.Kind != GripKind.None, leftFull = input.Left.Kind != GripKind.None;
        int gesture = age < 1.6f && !input.Seated && !input.Prone && crawl <= 0 ? input.Gesture : 0;
        float blend = gesture == 0 ? 0 : Smooth(Math.Min(age, 1.6f - age) * 4.5f);
        int free = !rightFull ? 1 : !leftFull || gesture != 0 && gesture != Gestures.Hush ? 0 : -1;
        for (int s = 0; s < 2; s++)
        {
            var load = s == 0 ? input.Left : input.Right;
            bool second = s == 0 && load.Kind == GripKind.None && input.Right.Both;
            if (second) load = input.Right;
            var shape = load.Kind != GripKind.None ? Fit(s, load, second).Shape
                : crawl > .5f ? Grips.Open : Grips.Relaxed;
            Array.Copy(shape, wanted, Grips.Angles);
            if (s == free && blend > 0)
            {
                var sign = gesture switch
                {
                    Gestures.Point or Gestures.Hush => Grips.Pointing,
                    Gestures.Come => Sin(age * 14) > 0 ? Grips.Beckoning : Grips.Relaxed,
                    _ => Grips.Open
                };
                // With a light in that hand the fingers keep hold of it.
                if (load.Kind == GripKind.None || second)
                    for (int i = 0; i < Grips.Angles; i++) wanted[i] = Lerp(wanted[i], sign[i], blend);
            }
            for (int i = 0; i < Grips.Angles; i++) hand[s][i] = snap ? wanted[i] : Toward(hand[s][i], wanted[i], dt * 480);
            Fingers(s);
        }
    }

    void Fingers(int s)
    {
        for (int finger = Bones.Thumb; finger <= Bones.Pinky; finger++)
            for (int joint = 0; joint < 3; joint++)
                Turns[Bones.Digit(s, finger, joint)] = form[s].Turn(hand[s], finger, joint);
    }

    // The car and the fallen body set their own hands, in degrees on top of the resting ones.
    public void Curl(int s, bool index, float knuckle, float middle)
    {
        int from = index ? Bones.Index : Bones.Middle, to = index ? Bones.Index : Bones.Pinky;
        for (int finger = from; finger <= to; finger++)
        {
            int at = finger * 3 + 1;
            hand[s][at] = knuckle;
            hand[s][at + 1] = middle;
            hand[s][at + 2] = middle * .6f;
        }
        hand[s][Grips.Closed] = .7f;
        hand[s][Grips.Folded] = 12;
        hand[s][0] = Math.Min(30, knuckle * .4f);
        hand[s][1] = hand[s][2] = hand[s][3] = knuckle * .25f;
        Fingers(s);
    }

    // Under a bed, on the back of the floor.
    void Lie(in BodyInput input)
    {
        float wave = Sin(phase * 2 * PI);
        Offsets[Bones.Hips] = new Vector3(0, -.2f, 0);
        Turns[Bones.Hips] = Euler(86, 0, 0);
        Turns[Bones.Head] = Euler(Math.Clamp(input.Pitch * .65f, -48, 48) - 64, .6f * twist, 0);
        for (int s = 0; s < 2; s++)
        {
            int sign = s == 0 ? -1 : 1;
            var from = Offsets[Bones.Hips] + Turn(Turns[Bones.Hips], Pivot[Bones.Thigh + s] - Pivot[Bones.Hips]);
            Offsets[Bones.Thigh + s] = from;
            Turns[Bones.Thigh + s] = Euler(92, 0, sign * 3);
            Turns[Bones.Foot + s] = Euler(58, 0, 0);
            Turns[Bones.Upper + s] = Euler(7, 0, sign * 20);
            Turns[Bones.Fore + s] = Euler(-6, 0, 0);
            feet[s] = new Step { At = input.Position + Lateral(s, .24f) - new Vector3(0, Soles, 0), Yaw = HipsYaw };
        }
    }
}
