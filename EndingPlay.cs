using System;
using System.Numerics;
using static System.MathF;

namespace Orphans;

internal enum EndingAct : byte { None, Stairs, Cellar, Guillotine, Garage, Attic }

// The four ways a lost game ends, played with Grandpa in them: where he walks and what he does, what Granny does about
// it, where whoever lies there looks and when he gets a fright. The game's own pictures stay the clock of it all: her
// blow, the blade, the car and the push come at their old moments. Knows nothing of the engine, so that it can be tested.
internal sealed class EndingPlay
{
    // What somebody looks at. Own: what the game's own camera looks at, or whoever sits there.
    internal enum Look : byte { Own, Him, Her, Spot }

    // From a moment on the eyes go to something, in so much time.
    // Near: how much closer it seems to whoever stares at it.
    readonly record struct Eye(float At, float Over, Look Where, Vector3 Spot = default, float Near = 1);
    // From a moment on he walks to a place, in so much time.
    readonly record struct Walk(float At, float Over, float X, float Z);
    readonly record struct His(float At, GrandpaChore Chore, float Pace = 1);
    readonly record struct Hers(float At, GrannyChore Chore, float Pace = 1);
    // How he holds himself.
    readonly record struct Hold(float At, float Over, float Lean, float Tilt = 0, float Lift = 0, float Low = 0);
    readonly record struct Say(float At, GrandpaLine Line);
    // A fright, and how great it is.
    readonly record struct Fright(float At, float Strength);

    sealed class Script
    {
        public Vector3 Start;
        public Walk[] Way = Array.Empty<Walk>();
        public Eye[] Eyes = Array.Empty<Eye>();
        // Where he looks. Nothing here: at whoever lies there.
        public Eye[] Gaze = Array.Empty<Eye>();
        // Where she looks. Nothing here: wherever her own motion looks.
        public Eye[] Stare = Array.Empty<Eye>();
        public His[] Acts = Array.Empty<His>();
        public Hers[] Signs = Array.Empty<Hers>();
        public Hold[] Holds = Array.Empty<Hold>();
        public Say[] Lines = Array.Empty<Say>();
        public Fright[] Frights = Array.Empty<Fright>();
        // How far her own motion lets go of her head.
        public float Bound = 1;
        // The butt of the rifle meets a head here.
        public float Blow = float.PositiveInfinity;
    }

    static Script Of(EndingAct act) => act switch
    {
        EndingAct.Stairs => stairs, EndingAct.Cellar => cellar, EndingAct.Guillotine => guillotine,
        EndingAct.Garage => garage, EndingAct.Attic => attic, _ => throw new ArgumentOutOfRangeException(nameof(act))
    };

    // The game lets it get dark at this moment.
    const float Butt = 5.05f;
    // She has thrown them down the cellar stairs. He comes out of the passage beside the stairs and finishes it.
    static readonly Script stairs = new()
    {
        Start = new(-8.3f, 7.5f, 2.2f),
        Way = new Walk[] { new(.8f, 2f, -8.2f, -3.4f), new(2.8f, .95f, -6.25f, -5.6f), new(4.05f, .6f, -5.96f, -6.5f) },
        Eyes = new Eye[] { new(2.15f, .3f, Look.Him) },
        Frights = new Fright[] { new(2.35f, .8f), new(4.3f, .65f) },
        Acts = new His[] { new(Butt - GrandpaPose.Stamped, GrandpaChore.Stamp) },
        Holds = new Hold[] { new(3f, .5f, .16f, .1f), new(4.05f, .4f, 0), new(4.78f, .32f, .12f, Low: .55f) },
        Blow = Butt + .04f
    };

    // They come to, lying on one side. He waits for that and looks at his watch. While they look at the note on the wall
    // he comes over and gets down on the floor to them. Then he looks at something behind them.
    static readonly Script cellar = new()
    {
        Start = new(.75f, 7.5f, -4.9f),
        Way = new Walk[] { new(4.05f, 1.45f, .85f, -1.3f) },
        Eyes = new Eye[] { new(6.3f, .17f, Look.Him, Near: .85f), new(8f, .22f, Look.Own) },
        Gaze = new Eye[] { new(7.15f, .3f, Look.Spot, new(.35f, 9.6f, 3.2f)) },
        Acts = new His[] { new(.7f, GrandpaChore.Watch), new(6.45f, GrandpaChore.Beckon) },
        Frights = new Fright[] { new(6.42f, 1), new(8.42f, 1) },
        Lines = new Say[] { new(6.7f, GrandpaLine.Laugh1) },
        Holds = new Hold[] { new(5.45f, .75f, .42f, .1f, Low: 1) }
    };

    // Their head is in the guillotine. First only his boots come, then he bends down and shows them what will happen. He
    // goes over to her, and she waits for his sign with her hand on the lever.
    static readonly Script guillotine = new()
    {
        Start = new(28.2f, 11.77f, -14.6f),
        Way = new Walk[] { new(.3f, 2.6f, 24.8f, -16.8f), new(6.9f, 2.3f, 27.3f, -18.9f) },
        Eyes = new Eye[]
        {
            new(3.9f, .95f, Look.Him), new(6.95f, .75f, Look.Own), new(9.15f, .3f, Look.Her), new(10.4f, .45f, Look.Him), new(11.6f, .3f, Look.Own)
        },
        Gaze = new Eye[] { new(6.5f, .3f, Look.Her), new(8.9f, .2f, Look.Own), new(9.7f, .4f, Look.Her), new(10.6f, .3f, Look.Own), new(11.3f, .2f, Look.Her) },
        // She leans out from behind the post to look at them. Only for him she turns her head.
        Stare = new Eye[] { new(10.15f, .4f, Look.Him) },
        Bound = .7f,
        Acts = new His[] { new(4.1f, GrandpaChore.Throat), new(9.85f, GrandpaChore.Drop) },
        Holds = new Hold[] { new(3f, .8f, .3f, .08f), new(6.8f, .4f, .05f) },
        Lines = new Say[] { new(5.1f, GrandpaLine.Laugh2) },
        Frights = new Fright[] { new(4.75f, .55f), new(9.3f, .9f), new(11.75f, .6f) }
    };

    // He has been standing beside them all the time. Then he sees to it that she gets the car right.
    static readonly Script garage = new()
    {
        Start = new(8.6f, 1.6f, -2.95f),
        Way = new Walk[] { new(5f, 1.1f, 7.1f, -3.9f), new(6.1f, 1.5f, 4.7f, -3.75f) },
        Eyes = new Eye[]
        {
            new(2.7f, .55f, Look.Him), new(5.05f, .4f, Look.Own), new(10.7f, .4f, Look.Him, Near: .85f), new(12.1f, .4f, Look.Her, Near: .7f), new(13.5f, .4f, Look.Him, Near: .85f),
            new(14.9f, .4f, Look.Own), new(16.3f, .45f, Look.Him, Near: .85f), new(17.8f, .4f, Look.Own), new(18.45f, .8f, Look.Him, Near: .85f), new(19.82f, .22f, Look.Own)
        },
        Gaze = new Eye[] { new(7.6f, .4f, Look.Her), new(9.2f, .35f, Look.Own), new(12.7f, .4f, Look.Her), new(17.1f, .3f, Look.Own), new(18.2f, .3f, Look.Her) },
        Stare = new Eye[] { new(7.5f, .1f, Look.Own), new(13f, .4f, Look.Him), new(17f, .4f, Look.Own), new(18.3f, .4f, Look.Him), new(19.8f, .15f, Look.Own) },
        Acts = new His[]
        {
            new(2.25f, GrandpaChore.Point), new(8.6f, GrandpaChore.Rest), new(13f, GrandpaChore.Back, 1.22f), new(16.2f, GrandpaChore.Halt, 1.42f), new(18.05f, GrandpaChore.Drop)
        },
        Holds = new Hold[] { new(2f, .6f, .22f, .1f), new(4.9f, .4f, 0) },
        Lines = new Say[] { new(3.5f, GrandpaLine.Laugh1) },
        Frights = new Fright[] { new(3.05f, .85f), new(9.65f, .6f), new(19.95f, 1) }
    };

    // Between them and him is the hole in the floor. He calls them over, sends their eyes the wrong way and laughs at
    // somebody who stands right beside them.
    static readonly Script attic = new()
    {
        Start = new(-7.6f, 26.85f, 8.5f),
        Way = new Walk[] { new(2f, 3.2f, -2.1f, 8.4f) },
        Eyes = new Eye[]
        {
            new(5.3f, 1.3f, Look.Him, Near: .84f), new(11.35f, .4f, Look.Own), new(15.2f, .25f, Look.Him, Near: .84f), new(16.85f, .4f, Look.Own), new(17.25f, .32f, Look.Her),
            new(19.7f, .4f, Look.Him, Near: .8f), new(21.75f, .35f, Look.Spot, new(3.7f, 30.95f, 9.8f)), new(24.4f, .3f, Look.Own)
        },
        Gaze = new Eye[] { new(10.3f, .4f, Look.Spot, new(2.2f, 29.4f, 1f)), new(14.4f, .3f, Look.Own), new(16.1f, .3f, Look.Her), new(19.3f, .3f, Look.Own), new(23.9f, .4f, Look.Her), new(25.2f, .3f, Look.Own) },
        Stare = new Eye[] { new(16.5f, .3f, Look.Own), new(19.9f, .4f, Look.Him), new(21.2f, .35f, Look.Own), new(24.2f, .4f, Look.Him), new(25f, .2f, Look.Own) },
        Acts = new His[]
        {
            new(6f, GrandpaChore.Beckon), new(10.3f, GrandpaChore.Present), new(14.5f, GrandpaChore.Belly), new(19.3f, GrandpaChore.Thumb), new(24.9f, GrandpaChore.Wave)
        },
        Signs = new Hers[] { new(17f, GrannyChore.Hush), new(21f, GrannyChore.Ripple) },
        Holds = new Hold[] { new(5.2f, .8f, .1f, .08f), new(10.2f, .4f, 0), new(19.2f, .5f, .12f), new(26.2f, .4f, .32f) },
        Lines = new Say[] { new(14.75f, GrandpaLine.Laugh2) },
        Frights = new Fright[] { new(6.1f, .5f), new(17.35f, 1), new(26.05f, .8f) }
    };

    readonly Script play;
    public readonly EndingAct Which;
    Vector3 place;
    float yaw, turning, was = -1, near = 1;

    public EndingPlay(EndingAct act)
    {
        play = Of(Which = act);
        place = play.Start;
        yaw = float.NaN;
    }

    // ---- Him ----
    public Vector3 Place => place;
    // Degrees, like the engine counts them: from the Z axis to the X axis.
    public float Yaw => float.IsNaN(yaw) ? 0 : yaw;
    public float Speed { get; private set; }
    public float Turn => turning;
    public float Since { get; private set; }
    public GrandpaChore Chore { get; private set; }
    public float ChoreAge { get; private set; }
    public GrandpaLine Line { get; private set; }
    public GrandpaPose.Bearing Bearing { get; private set; }
    // How far he is down on his heels.
    public float Low { get; private set; }
    // Where he looks, as a place in the house.
    public Vector3 Watches { get; private set; }

    // ---- Her ----
    public GrannyChore Sign { get; private set; }
    public float SignAge { get; private set; }
    // Where she looks, and how much of it is not her own motion.
    public Vector3 Stares { get; private set; }
    public float Staring { get; private set; }

    // ---- Whoever lies there ----
    // The view as it is to be, in place of the game's own.
    public Quaternion View { get; private set; } = Quaternion.Identity;
    // The field of view goes together in a fright.
    public float Field { get; private set; } = 1;
    // How great the fright is that began in this step.
    public float Startled { get; private set; }
    // The moment of the blow.
    public bool Struck { get; private set; }

    static float Smooth(float v) { v = Math.Clamp(v, 0, 1); return v * v * (3 - 2 * v); }
    static Vector3 Unit(Vector3 v, Vector3 instead) => v.LengthSquared() > 1e-6f ? Vector3.Normalize(v) : instead;
    static float Between(float from, float to) { float d = (to - from) % 360; return d > 180 ? d - 360 : d < -180 ? d + 360 : d; }

    // t: since the camera of the scene was switched on. view and native: where the game's own camera hangs and how it is
    // turned. him and her: their faces. her is nothing while she is not there.
    public void Step(float t, float dt, Vector3 view, Quaternion native, Vector3 him, Vector3? her)
    {
        bool Now(float at) => at <= t && at > was;
        Walks(t, dt);
        Struck = Now(play.Blow);
        Line = GrandpaLine.None;
        foreach (var line in play.Lines) if (Now(line.At)) Line = line.Line;
        Startled = 0;
        foreach (var fright in play.Frights) if (Now(fright.At)) Startled = fright.Strength;

        Since = t;
        Chore = GrandpaChore.None;
        ChoreAge = 0;
        foreach (var act in play.Acts)
            if (t >= act.At && (t - act.At) * act.Pace < GrandpaPose.Lasts(act.Chore)) (Chore, ChoreAge) = (act.Chore, (t - act.At) * act.Pace);
        Sign = GrannyChore.None;
        SignAge = 0;
        foreach (var sign in play.Signs)
            if (t >= sign.At && (t - sign.At) * sign.Pace < GrannyPose.Lasts(sign.Chore)) (Sign, SignAge) = (sign.Chore, (t - sign.At) * sign.Pace);

        Hold from = default, hold = default;
        foreach (var next in play.Holds) if (t >= next.At) (from, hold) = (hold, next);
        float held = hold.Over > 0 ? Smooth((t - hold.At) / hold.Over) : 0;
        float Mix(float a, float b) => a + (b - a) * held;
        Bearing = new(0, Mix(from.Lean, hold.Lean), 0, Mix(from.Tilt, hold.Tilt), Mix(from.Lift, hold.Lift));
        Low = Mix(from.Low, hold.Low);

        Vector3 Point(Look where, Vector3 spot, Vector3 own) => where switch { Look.Him => him, Look.Her => her ?? own, Look.Spot => spot, _ => own };
        // Between two things the eyes go the short way, not in a straight line through the room.
        (Vector3 At, float Share) Follow(Eye[] cues, Vector3 origin, Vector3 own, bool counts)
        {
            Eye last = default, now = default;
            foreach (var next in cues) if (t >= next.At) (last, now) = (now, next);
            if (now.Over <= 0) return (own, 0);
            float k = Smooth((t - now.At) / now.Over);
            Vector3 a = Point(last.Where, last.Spot, own) - origin, b = Point(now.Where, now.Spot, own) - origin;
            float far = a.Length() + (b.Length() - a.Length()) * k;
            return (origin + Vector3.Transform(Unit(a, Vector3.UnitZ), Quaternion.Slerp(Quaternion.Identity, BodyMotion.FromTo(Unit(a, Vector3.UnitZ), Unit(b, Vector3.UnitZ)), k)) * far,
                counts && last.Over <= 0 ? k : 1);
        }
        Watches = Follow(play.Gaze, him, view, false).At;
        (Stares, Staring) = her is { } face ? Follow(play.Stare, face, view, true) : (view, 0);
        Staring *= play.Bound;

        // Where he does not walk his body turns after his eyes, unless he is busy down on the floor.
        var forward = Vector3.Transform(Vector3.UnitZ, native);
        var seen = Follow(play.Eyes, view, view + forward * 3, false).At - view;
        View = Quaternion.Normalize(Then(native, BodyMotion.FromTo(forward, Unit(seen, forward))));
        Eye before = default, eyes = default;
        foreach (var next in play.Eyes) if (t >= next.At) (before, eyes) = (eyes, next);
        near = eyes.Over > 0 ? (before.Over > 0 ? before.Near : 1) + (eyes.Near - (before.Over > 0 ? before.Near : 1)) * Smooth((t - eyes.At) / (eyes.Over * 2.2f)) : 1;
        Shiver(t);
        Heads(t, dt, view);
        was = t;
    }

    static Quaternion Then(Quaternion a, Quaternion b) => Quaternion.Concatenate(a, b);

    void Walks(float t, float dt)
    {
        var from = new Vector3(play.Start.X, play.Start.Y, play.Start.Z);
        var to = from;
        var here = from;
        for (int i = 0; i < play.Way.Length; i++)
        {
            var w = play.Way[i];
            to = new(w.X, play.Start.Y, w.Z);
            if (t < w.At) break;
            // He sets off and stops gently, but goes on without a halt from one stretch to the next.
            bool joins = i > 0 && w.At - (play.Way[i - 1].At + play.Way[i - 1].Over) < .05f, goes = i + 1 < play.Way.Length && play.Way[i + 1].At - (w.At + w.Over) < .05f;
            float k = Math.Clamp((t - w.At) / w.Over, 0, 1);
            k = joins && goes ? k : joins ? Arrive(k) : goes ? 1 - Arrive(1 - k) : (Arrive(k) + 1 - Arrive(1 - k)) / 2;
            here = Vector3.Lerp(from, to, k);
            from = to;
        }
        var step = here - place;
        Speed = was < 0 || dt <= 0 ? 0 : step.Length() / dt;
        heading = step;
        place = here;
        // At full pace at the beginning, at rest at the end.
        static float Arrive(float k) => k < .6f ? k * 1.25f : .75f + .25f * (1 - (1 - (k - .6f) / .4f) * (1 - (k - .6f) / .4f));
    }
    Vector3 heading;

    void Heads(float t, float dt, Vector3 view)
    {
        var way = Speed > .35f ? heading : view - place;
        float want = Atan2(way.X, way.Z) * 180 / PI;
        if (float.IsNaN(yaw)) { yaw = want; turning = 0; return; }
        float goal = Between(yaw, want) * 7;
        goal = Math.Clamp(goal, -260, 260);
        turning += (goal - turning) * (1 - Exp(-11 * dt));
        yaw += turning * dt;
        yaw -= 360 * Floor((yaw + 180) / 360);
    }

    // A fright: the head goes back, the eyes open to nothing but what is there, and the picture shakes for a while.
    void Shiver(float t)
    {
        float up = 0, side = 0, roll = 0, shut = 0, fear = 0;
        for (int i = 0; i < play.Frights.Length; i++)
        {
            float a = t - play.Frights[i].At, s = play.Frights[i].Strength;
            if (a < 0) continue;
            float kick = Smooth(a / .08f) * Exp(-Math.Max(0, a - .08f) * 4.5f) * s;
            up -= 5.5f * kick;
            roll += (i % 2 == 0 ? 4 : -4) * kick;
            side += 1.5f * s * Exp(-3.2f * a) * Sin(a * 61) * Smooth(a / .05f);
            up += 1.2f * s * Exp(-3.2f * a) * Sin(a * 73 + 1) * Smooth(a / .05f);
            shut += Smooth(a / .1f) * Exp(-Math.Max(0, a - .1f) * 2.4f) * s;
            fear += Smooth(a / .3f) * Exp(-a * .22f) * s;
        }
        // The blow throws the head round.
        if (t >= play.Blow)
        {
            float a = t - play.Blow, kick = Smooth(a / .07f) * Exp(-Math.Max(0, a - .07f) * 1.6f);
            up += 13 * kick;
            roll += 24 * kick;
            side += 9 * kick + 3 * Exp(-6 * a) * Sin(a * 80);
        }
        // Whoever has been frightened once does not hold his head still any more.
        fear = Math.Min(fear, 1.2f);
        side += fear * (.35f * Sin(t * 9.1f) + .22f * Sin(t * 14.3f + 1.1f));
        up += fear * (.45f * Sin(t * 4.4f) + .2f * Sin(t * 17.7f + .4f));
        const float rad = PI / 180;
        var shake = Then(Then(Quaternion.CreateFromAxisAngle(Vector3.UnitZ, roll * rad), Quaternion.CreateFromAxisAngle(Vector3.UnitX, up * rad)), Quaternion.CreateFromAxisAngle(Vector3.UnitY, side * rad));
        View = Quaternion.Normalize(Then(shake, View));
        Field = near * (1 - .2f * Math.Min(shut, 1));
    }
}
