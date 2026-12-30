using System;
using System.IO;
using System.Numerics;
using static System.MathF;

namespace Orphans;

// His joints at one moment. What he does with his arms comes from the motions of his figure. How he stands,
// walks and breathes is worked out here: the feet stay where they were set down, the weight goes from one leg
// to the other, and the upper body follows a moment later.
internal sealed partial class GrandpaPose
{
    public static readonly string[] Needed = { "idle", "walk", "search", "attack", "shootGun", "Stunned", "underbed", "arrowHit" };
    // The rifle is level, both hands are on it and the shot breaks here. Before it he only aims.
    public const float Level = .45f, Shot = .5f;
    // The bar meets somebody here.
    public const float Blow = .7f;
    // Down on his knees with his head under the bed.
    public const float UnderBed = .9f;
    const float Kneeling = .4f, FromBed = 1.85f;
    // His hand is at the floor.
    public const float Down = .75f;

    readonly GrandpaFigure figure;
    readonly GrandpaFigure.Clip idle, search, attack, shoot, stunned, bed, hit;
    readonly int root = 1, spine, chest, neck, head;
    readonly int[] shoulder, upper, lower, hand, thigh, shin, foot, toe;
    readonly Quaternion[] from, now, soft, softer;
    readonly float[] lag;
    readonly float sole, ball;
    Vector3 hipFrom;
    GrandpaMotion last = (GrandpaMotion)255;
    float blend = 1, fade = .3f, phase = .1f, pace, breath, effort, clock, spin, aiming;
    bool settled, left;

    public readonly Quaternion[] Turns;
    public Vector3 Hip;
    // Something is in his right hand, so he reaches for the floor with the other one.
    public GrandpaHand Held = GrandpaHand.Empty;
    bool Laden => Held != GrandpaHand.Empty;
    // Between a post and a door there is little room: his arms stay at his sides and the barrel points to the floor. 0 to 1.
    public float Narrow;
    // How high above the floor he sits, in the figure's units. Nothing while he is on his feet.
    public float Seat;
    // Down on his heels, 0 to 1, as somebody gets down to a child.
    public float Squat;
    // The round of the walk, 0 to 1. A heel meets the floor at a quarter and at three quarters.
    public float Phase => phase;

    // He covers this much floor in one round: small steps at a walk, longer ones in a hurry.
    public static float StrideAt(float speed) => 1.25f + .43f * Math.Clamp(speed, .5f, 9);
    // The part of a round a foot stays on the floor.
    static float Stance(float speed) => .64f - .22f * Clamp01((speed - 1.5f) / 6);

    public GrandpaPose(GrandpaFigure figure)
    {
        this.figure = figure;
        idle = figure.Find("idle"); search = figure.Find("search"); attack = figure.Find("attack");
        shoot = figure.Find("shootGun"); stunned = figure.Find("Stunned"); bed = figure.Find("underbed"); hit = figure.Find("arrowHit");
        spine = Find("Spine1"); chest = Find("Spine2"); neck = Find("Neck"); head = Find("granpaHead");
        int[] Pair(string name, string right = ".R.001") => new[] { Find(name + ".L"), Find(name + right) };
        shoulder = Pair("Shoulder", ".R"); upper = Pair("upArm"); lower = Pair("lowArm"); hand = Pair("hand");
        thigh = Pair("upLeg"); shin = Pair("lowLeg"); foot = Pair("foot"); toe = Pair("toe");
        int n = figure.Names.Length;
        Turns = new Quaternion[n];
        from = new Quaternion[n];
        now = new Quaternion[n];
        soft = new Quaternion[n];
        softer = new Quaternion[n];
        // The further out a joint is, the later it comes along. The legs carry him and are never late.
        lag = new float[n];
        lag[spine] = lag[chest] = .035f;
        lag[neck] = lag[head] = .05f;
        for (int s = 0; s < 2; s++)
        {
            lag[shoulder[s]] = lag[upper[s]] = .035f;
            lag[lower[s]] = .05f;
            lag[hand[s]] = .06f;
        }
        for (int i = 0; i < n; i++) if (lag[i] == 0 && figure.Parents[i] >= 0 && lag[figure.Parents[i]] >= .06f) lag[i] = .06f;
        ball = figure.Places[toe[0]].Z - figure.Places[foot[0]].Z;
        sole = .3f;
        Hands();
    }

    int Find(string name)
    {
        int joint = figure.Joint(name);
        return joint >= 0 ? joint : throw new InvalidDataException("Grandpa " + name);
    }

    static float Clamp01(float v) => Math.Clamp(v, 0, 1);
    static float Smooth(float v) { v = Clamp01(v); return v * v * (3 - 2 * v); }
    static float Lerp(float a, float b, float t) => a + (b - a) * t;
    static float Frac(float v) => v - Floor(v);
    static float Near(float rate, float dt) => 1 - Exp(-rate * dt);
    static Quaternion X(float angle) => Quaternion.CreateFromAxisAngle(Vector3.UnitX, angle);
    static Quaternion Y(float angle) => Quaternion.CreateFromAxisAngle(Vector3.UnitY, angle);
    static Quaternion Z(float angle) => Quaternion.CreateFromAxisAngle(Vector3.UnitZ, angle);

    // The motion as it was made, into the joints that are being worked on.
    void Take(GrandpaFigure.Clip clip, float time, bool loop)
    {
        float at = Math.Clamp(loop ? time - Floor(time / clip.Length) * clip.Length : time, 0, clip.Length) / clip.Length * (clip.Frames - 1);
        int a = Math.Min((int)at, clip.Frames - 2), n = Turns.Length;
        float t = at - a;
        Quaternion Key(int frame, int joint)
        {
            int k = (frame * n + joint) * 4;
            return new(clip.Turns[k], clip.Turns[k + 1], clip.Turns[k + 2], clip.Turns[k + 3]);
        }
        for (int i = 0; i < n; i++) Turns[i] = Quaternion.Normalize(Quaternion.Lerp(Quaternion.Normalize(Key(a, i)), Quaternion.Normalize(Key(a + 1, i)), t));
        Hip = Vector3.Lerp(clip.Hips[a], clip.Hips[a + 1], t);
    }

    // How long he takes from one thing to the next.
    static float Passage(GrandpaMotion before, GrandpaMotion next) => next switch
    {
        GrandpaMotion.Fire => .06f,
        GrandpaMotion.Hurt => .1f,
        GrandpaMotion.Strike => .2f,
        GrandpaMotion.Aim => .26f,
        _ => before is GrandpaMotion.Take or GrandpaMotion.Bed or GrandpaMotion.Dazed ? .6f : before == GrandpaMotion.Strike ? .52f : .38f
    };

    // age: seconds in this state. speed: over the floor. look: how far his head is turned towards somebody, degrees.
    // turn: how fast his whole figure is turned, degrees a second.
    public void Step(GrandpaMotion motion, float age, float speed, float yaw, float pitch, float dt, float turn = 0)
    {
        bool first = last == (GrandpaMotion)255;
        if (motion != last)
        {
            if (!first)
            {
                Array.Copy(Turns, from, from.Length);
                hipFrom = Hip;
                blend = 0;
                fade = Passage(last, motion);
            }
            if (motion == GrandpaMotion.Take) left = Laden;
            last = motion;
        }
        bool hunting = motion is GrandpaMotion.Chase or GrandpaMotion.Aim or GrandpaMotion.Fire or GrandpaMotion.Strike;
        // The step into a blow ends with the blow, not a moment later.
        pace += (speed - pace) * Near(motion == GrandpaMotion.Strike && speed < pace ? 20 : 7, dt);
        spin += (Math.Clamp(turn, -320, 320) - spin) * Near(9, dt);
        effort += ((hunting ? 1 : 0) - effort) * Near(hunting ? 1.2f : .25f, dt);
        aiming += ((motion is GrandpaMotion.Aim or GrandpaMotion.Fire ? 1 : 0) - aiming) * Near(9, dt);
        clock += dt;
        breath += dt * (1.6f + 2.4f * effort);
        float gait = Smooth(pace / .9f), pivot = (1 - gait) * Clamp01((Abs(spin) - 15) / 80);
        phase = Frac(phase + (speed > .1f ? speed : pace) * dt / StrideAt(pace) + pivot * 1.1f * dt);

        switch (motion)
        {
            case GrandpaMotion.Search: Take(search, age, true); break;
            case GrandpaMotion.Aim: Take(shoot, Math.Min(age, Level), false); break;
            case GrandpaMotion.Fire: Take(shoot, Shot + age, false); break;
            case GrandpaMotion.Strike: Take(attack, age, false); break;
            case GrandpaMotion.Bed: Take(bed, age < UnderBed ? Kneeling * Smooth(age / UnderBed) : Math.Min(FromBed, Kneeling + (age - UnderBed) % (FromBed - Kneeling)), false); break;
            case GrandpaMotion.Hurt: Take(hit, age, false); break;
            case GrandpaMotion.Dazed: Take(stunned, age, true); break;
            default: Take(idle, clock, true); break;
        }
        Grip();
        if (Seat > 0) Sit(yaw * PI / 180, pitch * PI / 180);
        else if (motion is GrandpaMotion.Strike or GrandpaMotion.Hurt or GrandpaMotion.Dazed)
        {
            Bend(spine, X(.05f));
            // He throws himself back for the blow. His eyes stay on whoever gets it.
            if (motion == GrandpaMotion.Strike)
            {
                // The other arm swings clear of his side.
                Bend(upper[0], Z(-.3f * During(age, .5f, 1.2f, .25f)));
                Stepping(gait);
                Face(yaw * PI / 180, pitch * PI / 180, Smooth(age / .12f) * (1 - .8f * Smooth((age - Blow - .12f) / .4f)));
            }
        }
        else if (motion != GrandpaMotion.Bed)
            Body(motion, age, speed, gait, pivot, yaw * PI / 180, pitch * PI / 180);

        blend = Math.Min(1, blend + dt / fade);
        float w = blend * blend * blend * (blend * (blend * 6 - 15) + 10);
        for (int i = 0; i < Turns.Length; i++) now[i] = w >= 1 ? Turns[i] : Quaternion.Normalize(Quaternion.Slerp(from[i], Turns[i], w));
        if (w < 1) Hip = Vector3.Lerp(hipFrom, Hip, w);

        // The upper body comes along a moment later than it is told to, without a corner in any movement.
        float haste = motion is GrandpaMotion.Aim or GrandpaMotion.Fire or GrandpaMotion.Strike or GrandpaMotion.Hurt || Chore == GrandpaChore.Stamp ? .45f : 1;
        for (int i = 0; i < Turns.Length; i++)
        {
            if (lag[i] <= 0 || first || !settled) { Turns[i] = soft[i] = softer[i] = now[i]; continue; }
            float k = Near(1 / (lag[i] * haste), dt);
            soft[i] = Quaternion.Normalize(Quaternion.Slerp(soft[i], now[i], k));
            Turns[i] = softer[i] = Quaternion.Normalize(Quaternion.Slerp(softer[i], soft[i], k));
        }
        settled = true;
        swung = motion == GrandpaMotion.Strike ? 0 : Math.Min(9, swung + dt);
        if (swung < Settling && Seat <= 0 && motion is GrandpaMotion.Strike or GrandpaMotion.Roam or GrandpaMotion.Search or GrandpaMotion.Chase)
            Footing(swung > 0 ? 9 : age, speed, gait, dt);
        Support(motion, age, dt);
    }

    // On his knees he only counts the time from here on, and only while he strikes: the arm is drawn back and comes
    // round, and meets whoever is before him after Meets.
    public const float Cuffs = 10, Meets = .7f;

    void Cuff(float t)
    {
        float s = Smooth((t - .34f) / .42f), about = 1.7f - 2.3f * s;
        Vector3 from = Joint(upper[1]).Place, middle = Joint(lower[1]).Place;
        float arm = Vector3.Distance(from, middle) + Vector3.Distance(middle, Joint(hand[1]).Place);
        float far = arm * Lerp(.52f, .97f, Clamp01((1.5f - Abs(about)) / 1.1f));
        Limb(upper[1], lower[1], hand[1], from + new Vector3(far * Sin(about), Lerp(.12f, -.3f, s), far * Cos(about)), new Vector3(.7f, .35f, -1),
            Smooth(t / .28f) * (1 - Smooth((t - 1) / .5f)));
    }

    void Body(GrandpaMotion motion, float age, float speed, float gait, float pivot, float side, float up)
    {
        bool aims = motion is GrandpaMotion.Aim or GrandpaMotion.Fire;
        float still = 1 - gait, run = Smooth((pace - 2.6f) / 3.4f) * gait, share = Stance(pace);
        // The round of the left foot. The right one is half a round behind it.
        float round = Frac(phase - .25f), full = 2 * PI;
        float stoop = motion == GrandpaMotion.Take ? Smooth(age / Down) : 0;
        // Under a low roof: deep in the knees, the back almost level and the head up.
        float low = motion == GrandpaMotion.Crawl ? 1 : 0;
        float heels = Smooth(Squat) * still;
        float cuff = low > 0 && age >= Cuffs ? age - Cuffs : 0;
        float drawn = Smooth(cuff / .3f) * (1 - Smooth((cuff - .36f) / .26f)), lunge = Smooth((cuff - .36f) / .28f) * (1 - Smooth((cuff - .95f) / .6f));
        float kick = motion == GrandpaMotion.Fire ? (age < .05f ? age / .05f : Exp(-(age - .05f) * 6)) : 0;
        // Standing he shifts his weight now and then.
        float shift = still * (1 - aiming * .7f) * (.075f * Sin(clock * .53f) + .03f * Sin(clock * 1.21f + 1));

        // ---- The hips ----
        float bob = -Lerp(.05f, -.07f, run) * Cos(2 * full * (round - (share - .5f) / 2)) * gait;
        float middle = Cos(full * (round - share / 2));
        float across = -.105f * (1 - .25f * run) * middle * gait + shift;
        float turned = (.12f + .05f * run) * Cos(full * round) * gait + still * .04f * Sin(clock * .41f);
        float tipped = -.06f * middle * gait - shift * .35f;
        // An old man's left leg is the better one.
        bob -= .014f * Cos(full * round) * gait;
        Shift(new Vector3(across, bob - .05f - .1f * gait - .1f * run - .04f * aiming - .98f * stoop - 1.2f * low - 1.62f * heels - .012f * Abs(shift) * 10,
            -.07f * kick - .22f * stoop - .35f * low - .42f * heels + .05f * aiming + .42f * lunge - .08f * drawn));
        Bend(root, Quaternion.Concatenate(Quaternion.Concatenate(Z(tipped), X(.05f * gait + .1f * run + .28f * stoop + .5f * low + .3f * heels)), Y(turned)));

        // ---- The back ----
        // With the rifle up the upper body is ahead of the legs.
        side = Math.Clamp(side, -1.22f, 1.22f);
        float twist = Math.Clamp(side, -.95f, .95f) * aiming;
        float air = Sin(breath), hurry = Math.Clamp((speed - pace) * .06f, -.1f, .12f);
        Bend(spine, Quaternion.Concatenate(Quaternion.Concatenate(Z(-tipped * 1.1f), X((aims ? .05f : .11f + .03f * gait) + .07f * run + hurry + .42f * stoop + .5f * low + .3f * heels - .06f * kick)), Y(twist * .4f)));
        Bend(chest, Quaternion.Concatenate(X((aims ? 0 : .05f) - .012f * (1 + effort) * air + .3f * stoop + .42f * low - .12f * kick + (aims ? up * .45f : 0)),
            Y(-turned * 1.9f + twist * .45f + .55f * drawn - .5f * lunge)));
        side -= twist * .85f;
        for (int s = 0; s < 2; s++) Bend(shoulder[s], Z((s == 0 ? -1 : 1) * .022f * (1 + .8f * effort) * air));

        // ---- The arms ----
        if (!aims)
            for (int s = 0; s < 2; s++)
            {
                // Each arm goes with the leg of the other side. What he carries slows the right one down.
                float swing = Cos(full * (round + (s == 0 ? .5f : 0) - .03f));
                float far = (.3f + .2f * run) * (s == 1 && Laden ? .55f : 1) * gait;
                float bent = (.1f + .1f * (swing + 1) + .55f * run) * gait + .06f;
                Bend(upper[s], Quaternion.Concatenate(X(-far * swing + .1f * run), Z((s == 0 ? -1 : 1) * (.03f * gait + .012f * Sin(clock * .7f + s)))));
                Bend(lower[s], X(-bent - .5f * low));
                if (Narrow <= 0) continue;
                float at = s == 0 ? -1 : 1;
                Limb(upper[s], lower[s], hand[s], new Vector3(at * .8f + shift * .7f, 2.27f + .012f * air, .025f * Sin(clock * .61f + 2 * s) - .02f), new Vector3(at * .3f, 0, -1), Narrow);
                if (s == 1 && Laden) Bend(hand[s], X(.6f * Narrow));
            }

        if (cuff > 0) Cuff(cuff);
        // The barrels do not go into the floor.
        if (heels > 0 && Laden) Bend(hand[1], X(-.95f * heels));

        // ---- The head ----
        up = Math.Clamp(up, -.61f, .61f);
        float free = still * (motion == GrandpaMotion.Roam ? 1 - stoop : 0);
        float gaze = side + free * (.13f * Sin(clock * .37f) + .07f * Sin(clock * .83f + 2)), level = .9f * turned;
        float raise = (aims ? 0 : -.13f) - .06f * run - .3f * stoop - 1.25f * low - .75f * heels - .04f * kick;
        Bend(neck, Quaternion.Concatenate(X(up * .3f + raise * .6f), Y(gaze * .4f + level * .4f)));
        Bend(head, Quaternion.Concatenate(Quaternion.Concatenate(Z(.03f * free * Sin(clock * .29f)), X(up * .4f + raise * .5f)), Y(gaze * .5f + level * .4f)));

        // ---- The legs ----
        for (int s = 0; s < 2; s++) Leg(s, Frac(round + s * .5f), share, gait, run, pivot, stoop);

        if (stoop <= 0)
        {
            // An empty hand hangs loosely, the fingers a little bent and never quite still.
            if (!aims) Form(loose, loose, 0, 1, .035f);
            if ((gait < .01f || Chore == GrandpaChore.Stamp) && !aims) Busy();
            return;
        }
        // One hand goes to the floor in front of him, the other one rests on the knee.
        int far_ = left ? 0 : 1, near = 1 - far_;
        float edge = far_ == 0 ? -1 : 1;
        var elbow = new Vector3(edge * .7f, .2f, -1);
        Limb(upper[far_], lower[far_], hand[far_], new Vector3(edge * .22f, .42f, .7f), elbow, stoop);
        var knee = Joint(shin[near]).Place;
        Limb(upper[near], lower[near], hand[near], knee + new Vector3(-edge * .05f, .22f, .12f), new Vector3(-elbow.X, elbow.Y, elbow.Z), stoop * .85f);
    }

    // The clip drags his feet over the floor while he turns into the blow, and so would the way back out of it. A foot
    // that bears him stays where it is and only turns; when the body has gone too far from it, it is lifted and set
    // down where the clip has it.
    void Footing(float age, float speed, float gait, float dt)
    {
        const float Lifted = .16f, Stride = .22f;
        // At the end of the swing both feet come back under him, one after the other.
        float far = age > 1 ? .1f : .5f;
        for (int s = 0; s < 2; s++)
        {
            var (at, _) = Joint(foot[s]);
            var flat = new Vector3(at.X, 0, at.Z);
            stood[s].Z -= speed * dt;
            bool free = age <= dt * 1.5f || at.Y - figure.Places[foot[s]].Y > Lifted;
            if (free) { stood[s] = flat; moved[s] = 1; bears[s] = 0; continue; }
            // While he walks it is the walk that knows where the feet are.
            bears[s] = Math.Min(Math.Min(1 - gait, Clamp01((Settling - swung) / .2f)), bears[s] + dt / .12f);
            if (gait > .5f) { stood[s] = flat; moved[s] = 1; continue; }
            float gap = Vector3.Distance(stood[s], flat);
            if (moved[s] >= 1 && gap > far && moved[1 - s] >= 1) { moved[s] = 0; steps[s] = stood[s]; }
            float up = 0;
            if (moved[s] < 1)
            {
                moved[s] = Math.Min(1, moved[s] + dt / Stride);
                stood[s] = Vector3.Lerp(steps[s], flat, Smooth(moved[s]));
                up = .16f * Sin(PI * moved[s]);
            }
            var turn = Joint(foot[s]).Turn;
            var place = Vector3.Lerp(at, new Vector3(stood[s].X, at.Y + up, stood[s].Z), bears[s]);
            Limb(thigh[s], shin[s], foot[s], place, Vector3.Transform(new Vector3(0, 0, 1), Quaternion.Concatenate(Quaternion.Conjugate(figure.Turns[foot[s]]), turn)), .999f);
            Bend(foot[s], Quaternion.Concatenate(Quaternion.Conjugate(Joint(foot[s]).Turn), turn));
        }
    }
    readonly Vector3[] stood = new Vector3[2], steps = new Vector3[2];
    readonly float[] moved = { 1, 1 }, bears = new float[2];
    // Seconds since his last blow, and how long after it the feet are still looked after.
    float swung = 9;
    const float Settling = 1.3f;

    // He steps in with the blow: his own legs instead of those of the clip, which stands on one spot.
    void Stepping(float gait)
    {
        if (gait < .01f) return;
        float run = Smooth((pace - 2.6f) / 3.4f), share = Stance(pace);
        for (int s = 0; s < 2; s++)
        {
            Quaternion a = Turns[thigh[s]], b = Turns[shin[s]], c = Turns[foot[s]], d = Turns[toe[s]];
            Leg(s, Frac(phase - .25f + s * .5f), share, 1, run, 0, 0);
            Turns[thigh[s]] = Quaternion.Normalize(Quaternion.Slerp(a, Turns[thigh[s]], gait));
            Turns[shin[s]] = Quaternion.Normalize(Quaternion.Slerp(b, Turns[shin[s]], gait));
            Turns[foot[s]] = Quaternion.Normalize(Quaternion.Slerp(c, Turns[foot[s]], gait));
            Turns[toe[s]] = Quaternion.Normalize(Quaternion.Slerp(d, Turns[toe[s]], gait));
        }
    }

    void Leg(int s, float round, float share, float gait, float run, float pivot, float stoop)
    {
        float edge = s == 0 ? -1 : 1;
        var ankle = figure.Places[foot[s]];
        float stride = StrideAt(pace) * share, height, reach, tilt, u;
        // The part of the turn of his figure that falls into the time this foot stands still.
        float standing = pace > .5f ? stride / pace : .55f;
        float held = Math.Clamp(spin * standing, -56, 56) * PI / 180 * Math.Max(gait, pivot), way;
        if (round < share)
        {
            u = round / share;
            reach = stride * (.5f - u);
            height = 0;
            // Heel first, then the whole sole, and off over the ball.
            tilt = u < .16f ? -Lerp(.3f, .2f, run) * (1 - Smooth(u / .16f)) : u > .58f ? .62f * Pow((u - .58f) / .42f, 1.7f) : 0;
            way = held * (.5f - u);
        }
        else
        {
            u = (round - share) / (1 - share);
            // It leaves and meets the floor as fast as the floor goes by.
            float push = -StrideAt(pace) * (1 - share), a = u * u, b = a * u;
            reach = stride * .5f * (-(2 * b - 3 * a + 1) + (3 * a - 2 * b)) + push * ((b - 2 * a + u) + (b - a));
            height = Lerp(.13f, .34f, run) * Pow(Sin(PI * Pow(u, .85f)), 1.4f);
            tilt = u < .55f ? Lerp(.62f, -.12f, Smooth(u / .55f)) : Lerp(-.12f, -Lerp(.3f, .2f, run), Smooth((u - .55f) / .45f));
            way = held * (Smooth(u) - .5f);
        }
        float lift = Math.Max(gait, pivot * .8f);
        // Where the foot is when he stands: a little apart, and one before the other when he aims or bends down.
        bool ahead = s == (stoop > 0 ? left ? 1 : 0 : 0);
        float before = (ahead ? .06f + .34f * aiming + .3f * stoop : -.03f - .22f * aiming - .32f * stoop) * (1 - gait);
        var at = new Vector3(edge * Lerp(Math.Abs(ankle.X) + .05f * aiming + .06f * stoop, .17f, gait), 0, ankle.Z + before + (reach + .04f) * gait);
        tilt = tilt * gait + (ahead ? 0 : .55f * stoop);
        var facing = Y(edge * (.12f + .1f * aiming) * (1 - .4f * gait) + way);
        // Rolled over the heel or over the ball, the point it turns about stays where it is.
        var edgeOf = new Vector3(0, ankle.Y - sole, tilt < 0 ? -.11f : ball);
        var place = at + new Vector3(0, height * lift, 0) + Vector3.Transform(edgeOf + Vector3.Transform(new Vector3(0, sole, -edgeOf.Z), X(tilt)), facing);
        Limb(thigh[s], shin[s], foot[s], place, Vector3.Transform(new Vector3(edge * .16f, 0, 1), facing), 1);
        Set(foot[s], Quaternion.Concatenate(X(tilt), facing));
        // The toes stay on the floor while the heel comes up.
        Set(toe[s], Quaternion.Concatenate(X(tilt > 0 ? tilt * .25f : tilt), facing));
    }

    // Moves the hips by so much in the figure's own axes.
    void Shift(Vector3 by)
    {
        int parent = figure.Parents[root];
        Hip += parent < 0 ? by : Vector3.Transform(by, Quaternion.Conjugate(Joint(parent).Turn));
    }

    // Brings the end of an arm or a leg to a place. The elbow or knee goes towards the pole.
    void Limb(int a, int b, int c, Vector3 target, Vector3 pole, float weight)
    {
        if (weight <= 0) return;
        Vector3 start = Joint(a).Place, mid = Joint(b).Place, end = Joint(c).Place;
        if (weight < 1) target = Vector3.Lerp(end, target, weight);
        float one = Vector3.Distance(start, mid), two = Vector3.Distance(mid, end);
        if (weight < 1)
        {
            var bulge = mid - (start + end) / 2;
            if (bulge.LengthSquared() > 1e-4f) pole = Vector3.Lerp(Vector3.Normalize(bulge), Vector3.Normalize(pole), weight);
        }
        var goal = BodyMotion.Elbow(start, target, one, two, pole, out var tip);
        Bend(a, BodyMotion.FromTo(mid - start, goal - start));
        mid = Joint(b).Place;
        end = Joint(c).Place;
        Bend(b, BodyMotion.FromTo(end - mid, tip - mid));
    }

    // Turns a joint so that it is turned by so much from the way it rests, whatever its parents do.
    void Set(int joint, Quaternion turn) =>
        Bend(joint, Quaternion.Concatenate(Quaternion.Conjugate(Joint(joint).Turn), Quaternion.Concatenate(figure.Turns[joint], turn)));

    // Neck and head share the way to where he looks, as far as a neck goes.
    void Face(float side, float up, float weight)
    {
        var aim = Quaternion.Concatenate(X(up), Y(side));
        for (int i = 0; i < 2; i++)
        {
            int joint = i == 0 ? neck : head;
            var turn = Quaternion.Normalize(Quaternion.Concatenate(Quaternion.Conjugate(Swing(head)), aim));
            if (turn.W < 0) turn = -turn;
            float angle = 2 * Acos(Math.Clamp(turn.W, -1, 1)), most = i == 0 ? .5f : .95f, part = i == 0 ? .4f : 1;
            if (angle < .001f) return;
            Bend(joint, Quaternion.Slerp(Quaternion.Identity, turn, weight * Math.Min(part, most / angle)));
        }
    }

    // Turns a joint in the figure's own axes, whatever way its bone lies.
    void Bend(int joint, Quaternion turn)
    {
        var parent = Quaternion.Identity;
        for (int p = figure.Parents[joint]; p >= 0; p = figure.Parents[p]) parent = Quaternion.Concatenate(parent, Turns[p]);
        Turns[joint] = Quaternion.Normalize(Quaternion.Concatenate(Quaternion.Concatenate(Quaternion.Concatenate(Turns[joint], parent), turn), Quaternion.Conjugate(parent)));
    }

    // Where a joint is, for the tests and for things that hang on him before he is drawn.
    public (Vector3 Place, Quaternion Turn) Joint(int joint)
    {
        int parent = figure.Parents[joint];
        var offset = joint == root ? Hip : figure.Offsets[joint];
        if (parent < 0) return (offset, Turns[joint]);
        var (place, turn) = Joint(parent);
        return (place + Vector3.Transform(offset, turn), Quaternion.Concatenate(Turns[joint], turn));
    }
}
