using System;
using System.Numerics;

namespace Orphans;

internal readonly record struct MotionPoint(float X, float Y, float Z, float Yaw, float Pitch,
    float VX = 0, float VY = 0, float VZ = 0);

internal sealed class MotionTrack
{
    readonly (double time, MotionPoint point)[] ring = new (double, MotionPoint)[32];
    int last, count;
    double arrival, changed, interval, jitter, delay, cursor;
    MotionPoint rendered;
    public void Reset() => count = 0;

    public void Push(double now, float x, float y, float z, float yaw, float pitch)
    {
        if (!double.IsFinite(now) || !float.IsFinite(x) || !float.IsFinite(y) || !float.IsFinite(z) ||
            !float.IsFinite(yaw) || !float.IsFinite(pitch) || count != 0 && now < arrival) return;
        var (time, prev) = ring[last];
        // The host publishes a little faster than a guest sends. A single repeat is
        // that overlap, not a stop, and must not cut the walk into pieces.
        if (count != 0 && x == prev.X && y == prev.Y && z == prev.Z && yaw == prev.Yaw && pitch == prev.Pitch)
        {
            if (now-changed < .085) return;
        }
        else changed = now;
        float dx = x-prev.X, dy = y-prev.Y, dz = z-prev.Z;
        if (count == 0 || dx*dx+dy*dy+dz*dz > 36)
        {
            Reset();
            time = now;
            cursor = double.NegativeInfinity;
            interval = .06;
            jitter = .015;
            delay = .13;
            rendered = new(x,y,z,yaw,pitch);
        }
        else
        {
            double gap = now-arrival;
            double measured = Math.Clamp(gap, .01, .20);
            jitter += .1*(Math.Abs(measured-interval)-jitter);
            interval += .08*(measured-interval);
            double predicted = time+interval;
            // Keep clock drift bounded even after a burst or a missing packet.
            time = Math.Max(time+.005, Math.Clamp(predicted+.12*(now-predicted), now-.08, now+.04));
        }
        arrival = now;
        last = (last+1)%ring.Length;
        ring[last] = (time,new MotionPoint(x,y,z,yaw,pitch));
        count = Math.Min(count+1,ring.Length);
    }

    static float Delta(float a, float b) => (float)Math.IEEERemainder((double)b-a,360);

    public bool Sample(double now, out MotionPoint p)
    {
        p = default;
        if (count == 0 || !double.IsFinite(now)) return false;
        double target = Math.Clamp(1.65*interval+2*jitter,.07,.20);
        double elapsed = double.IsFinite(cursor) ? Math.Max(0,now-delay-cursor) : 0;
        delay += Math.Clamp(target-delay,-.06*elapsed,.06*elapsed);
        cursor = Math.Max(cursor, now-delay);
        int i = (last+ring.Length-count+1)%ring.Length;
        var (start,a) = ring[i];
        if (count == 1 || cursor < start) { p = a; return true; }
        while (i != last)
        {
            i = (i+1)%ring.Length;
            var (stop,b) = ring[i];
            if (cursor <= stop || i == last)
            {
                float inv = (float)(1/(stop-start));
                float extra = (float)Math.Clamp(cursor-stop,0,.10);
                float t = cursor >= stop ? 1 : (float)((cursor-start)/(stop-start));
                float vx = (b.X-a.X)*inv, vy = (b.Y-a.Y)*inv, vz = (b.Z-a.Z)*inv;
                float x = a.X+(b.X-a.X)*t+vx*extra, y = a.Y+(b.Y-a.Y)*t+vy*extra, z = a.Z+(b.Z-a.Z)*t+vz*extra;
                if (extra >= .10f) vx = vy = vz = 0;
                // A late packet can revise an extrapolated position. Don't retrace
                // the same segment while the source is still moving forward.
                float speed2 = vx*vx+vy*vy+vz*vz;
                float advance = (x-rendered.X)*vx+(y-rendered.Y)*vy+(z-rendered.Z)*vz;
                if (advance < 0 && speed2 > 0 && rendered.VX*vx+rendered.VY*vy+rendered.VZ*vz > 0)
                {
                    x -= vx*(advance/speed2);
                    y -= vy*(advance/speed2);
                    z -= vz*(advance/speed2);
                }
                p = rendered = new(x,y,z,a.Yaw+Delta(a.Yaw,b.Yaw)*t,a.Pitch+Delta(a.Pitch,b.Pitch)*t,vx,vy,vz);
                return true;
            }
            (start,a) = (stop,b);
        }
        return false;
    }
}

internal static class Gestures
{
    public const int Wave = 1, Come = 2, Hush = 3, Point = 4;
    static int Valid(int code) => code is >= Wave and <= Point ? code : 0;

    internal sealed class Cooldown
    {
        readonly float[,] next = new float[Frame.MaxPlayers, Point + 1];

        public bool Start(int slot, int code, float now)
        {
            if (Valid(code) == 0 || now < next[slot,code]) return false;
            next[slot,code] = now + .8f;
            return true;
        }

        public void Clear() => Array.Clear(next);
    }

    // The original hit and its normal travel together, independent of later camera samples.
    public static Change Chalk(int day, int slot, Pose hit) => new(Op.Chalk, (uint)(day << 8 | slot), hit);

    public static bool ReadChalk(Frame frame, int source, Change change, out int slot)
    {
        slot = (int)(change.Id & 255);
        if (change.Op != Op.Chalk || frame.Stage != Phase.Play || change.Id >> 8 != frame.Day ||
            slot >= Frame.MaxPlayers || source != 0 && source != slot || !frame.Alive(slot)) return false;
        var p = change.Data;
        if (p == default) return true;
        float length = p.ViewX*p.ViewX + p.ViewY*p.ViewY + p.ViewZ*p.ViewZ;
        return length is >= .99f and <= 1.01f && Math.Abs(p.X) <= 160 && Math.Abs(p.Y) <= 120 && Math.Abs(p.Z) <= 160;
    }

    public static ushort Encode(ushort prompt, int code, int sequence) =>
        (ushort)((prompt & ~0xf8) | Valid(code)<<3 | (sequence & 3)<<6);
    public static (int code, int sequence) Decode(ushort prompt) => (Valid(prompt>>3 & 7),prompt>>6 & 3);
}

// Windows can keep an unplugged microphone open without an error or any sound.
// A block is due every 60 ms, so a long silence from the device means it is gone.
internal sealed class MicGuard
{
    float heard, retry = float.NegativeInfinity;
    public bool Failed(float now) => now < retry;
    public bool Open(float now)
    {
        if (Failed(now)) return false;
        heard = now;
        return true;
    }
    public bool Silent(float now, bool received)
    {
        if (received) heard = now;
        return now-heard > 1.5f;
    }
    public void Fail(float now) => retry = now+3;
}

internal static class VoiceMix
{
    // Full strength within a few steps, quieter further off, and still clear at the edge of
    // the range. Straight ahead both ears get the voice unweakened.
    public static (float left, float right) Gains(float x,float y,float z,float yaw,
        float sx,float sy,float sz,float range)
    {
        const float near = 3;
        float dx = sx-x, dy = sy-y, dz = sz-z;
        float distance = MathF.Sqrt(dx*dx+dy*dy+dz*dz);
        float t = Math.Clamp((distance-near)/((range > 0 ? range : 40)-near),0,1);
        float gain = 1-(range > 0 ? .7f : .5f)*t*t*(3-2*t);
        float angle = yaw*(MathF.PI/180);
        float pan = (dx*MathF.Cos(angle)-dz*MathF.Sin(angle))/MathF.Max(.001f,distance);
        float balance = .7f*Math.Clamp(pan,-1,1);
        return (gain*MathF.Sqrt(MathF.Min(1,1-balance)),gain*MathF.Sqrt(MathF.Min(1,1+balance)));
    }

    // A wall takes the high end above about 2 kHz at 16 kHz sampling; words stay clear.
    public static void Muffle(Span<short> samples, ref float state, float amount)
    {
        float alpha = 1-.46f*Math.Clamp(amount,0,1);
        foreach (ref short sample in samples)
        {
            state += alpha*(sample-state);
            sample = (short)state;
        }
    }
}

// Where a fallen body lies and how each of its joints is turned. No positions of hands or
// feet travel, so a body can never arrive with shortened or stretched limbs.
internal sealed class BodyTrack
{
    // Spine, head, thighs, upper arms, shins and forearms, left before right.
    public const int Joints = 10, Parts = 4;
    readonly Quaternion[] from = new Quaternion[Joints], target = new Quaternion[Joints], pending = new Quaternion[Joints];
    Vector3 fromHip, targetHip, pendingHip;
    float began, span;
    int next;
    public readonly Quaternion[] Turns = new Quaternion[Joints];
    public Vector3 Hip;
    public float Received { get; private set; } = float.NegativeInfinity;
    public bool Started { get; private set; }
    // No sample has been drawn yet.
    public bool Fresh { get; private set; }

    // Every message has to pass the limits of a pose, or the receiver drops the sender.
    public static bool Fits(Vector3 hip) => Math.Abs(hip.X) <= 160 && Math.Abs(hip.Y) <= 120 && Math.Abs(hip.Z) <= 160;

    public static Pose Pack(int part, Vector3 hip, ReadOnlySpan<Quaternion> turns)
    {
        var a = part == 0 ? hip : Short(turns, 3*part-1);
        var b = Short(turns, 3*part);
        var c = Vector3.Clamp(Short(turns, 3*part+1)+Vector3.One, Vector3.Zero, new(2));
        return new Pose(a.X, a.Y, a.Z, 0, 0)
        {
            ViewX = b.X, ViewY = b.Y, ViewZ = b.Z, ViewYaw = c.X, ViewPitch = c.Y, ViewRoll = c.Z
        };
    }

    // The fourth number of a turn follows from the other three once it is not negative.
    static Vector3 Short(ReadOnlySpan<Quaternion> turns, int i)
    {
        if (i >= turns.Length) return default;
        var q = Quaternion.Normalize(turns[i]);
        return new Vector3(q.X, q.Y, q.Z)*(q.W < 0 ? -1 : 1);
    }

    bool Long(int i, float x, float y, float z)
    {
        if (i >= Joints) return true;
        float rest = 1-x*x-y*y-z*z;
        if (!(rest > -.001f)) return false;
        pending[i] = Quaternion.Normalize(new(x, y, z, MathF.Sqrt(Math.Max(0, rest))));
        return true;
    }

    // Messages can be merged or dropped on the way. Only a sample that arrived whole and in order counts.
    // Where the last sample has the body, before anything of it is drawn.
    public Vector3 Reported => targetHip;

    public bool Receive(int part, Pose p, float now)
    {
        if (part == 0) next = 0;
        if (part != next || part >= Parts) { next = -1; return false; }
        bool valid = part == 0 || Long(3*part-1, p.X, p.Y, p.Z);
        if (part == 0) pendingHip = new(p.X, p.Y, p.Z);
        if (!valid || !Long(3*part, p.ViewX, p.ViewY, p.ViewZ) ||
            !Long(3*part+1, p.ViewYaw-1, p.ViewPitch-1, p.ViewRoll-1)) { next = -1; return false; }
        if (++next < Parts) return false;
        next = -1;
        Advance(now);
        bool jump = !Started || Vector3.DistanceSquared(Hip, pendingHip) > 36;
        targetHip = pendingHip;
        pending.CopyTo(target, 0);
        Begin(jump ? targetHip : Hip, jump ? target : Turns, now, (now-Received)*1.25f);
        Fresh |= !Started;
        Started = true;
        Received = now;
        return true;
    }

    void Begin(Vector3 hip, ReadOnlySpan<Quaternion> turns, float now, float length)
    {
        fromHip = hip;
        turns.CopyTo(from);
        began = now;
        span = Math.Clamp(length, .05f, .4f);
    }

    // The fall starts from the pose the standing figure had.
    public void Seed(Vector3 hip, ReadOnlySpan<Quaternion> turns, float now)
    {
        Fresh = false;
        Begin(hip, turns, now, .1f);
    }

    public void Advance(float now)
    {
        if (!Started) return;
        float t = Math.Clamp((now-began)/span, 0, 1);
        Hip = Vector3.Lerp(fromHip, targetHip, t);
        for (int i = 0; i < Joints; i++) Turns[i] = Quaternion.Slerp(from[i], target[i], t);
    }
}
