using System;
using System.Numerics;
using static System.MathF;

namespace Orphans;

// Hands and knees on the floor. The head stays at the height of the native camera under a
// table, and the back stays below the table top. Hands and knees stay where they are put
// down until it is their turn to move.
internal sealed partial class BodyMotion
{
    // Left hand, right hand, left knee, right knee.
    readonly Step[] limbs = new Step[4];
    readonly Vector3[] contacts = new Vector3[4];
    readonly Vector3[] upright = new Vector3[Bones.Count];
    readonly Quaternion[] standing = new Quaternion[Bones.Count];
    float crawlPhase, trail = float.NaN;
    bool crawling;

    // The height of a knee joint and of a wrist when they rest on the floor.
    const float KneeHeight = .17f, WristHeight = .12f;

    void ResetCrawl()
    {
        crawlPhase = .1f;
        trail = float.NaN;
        crawling = false;
    }

    public (bool swinging, Vector3 at) Limb(int i) => (limbs[i].Swing, contacts[i]);

    static float CrawlOffset(int i) => i is 1 or 2 ? 0 : .5f;

    void Crawling(in BodyInput input, RoomRay room, float dt, bool snap)
    {
        Array.Copy(Offsets, upright, Bones.Count);
        Array.Copy(Turns, standing, Bones.Count);
        var root = input.Position;
        var facing = Yaw(HipsYaw);
        var ahead = Turn(facing, Vector3.UnitZ);
        var aside = Turn(facing, Vector3.UnitX);
        float floor = root.Y - Soles;

        // The head belongs at the player's own camera and the legs follow behind it. With a
        // wall at their back they slide forward as far as the wall in front allows.
        float Room(Vector3 way, float reach) => room != null ? room(root, way, reach) : reach;
        float place = Max(-1.25f, Min(1.1f - Room(-ahead, 2.35f), Room(ahead, 1.6f) - 1.6f));
        trail = crawl < .1f || float.IsNaN(trail) || snap ? place : Toward(trail, place, dt * 3);

        float cycle = Math.Clamp(.55f + .19f * speed, .7f, 1.7f), duty = .62f;
        float rate = moving ? Math.Max(speed / cycle, .8f) : 0;
        float before = crawlPhase;
        crawlPhase = Frac(crawlPhase + rate * dt);
        var way = moving ? velocity / speed : ahead;
        float wave = Sin(2 * PI * crawlPhase) * sway;

        var chestTurn = Euler(12 + .6f * Breath, 0, -3 * wave);
        var pelvis = Euler(63, 2.5f * wave, 2 * wave);
        float low = Pivot[Bones.Hips].Y - Pivot[Bones.Shin].Y - .435f - (Pivot[Bones.Thigh].Y - Pivot[Bones.Shin].Y) * .01f;
        var hips = new Vector3(0, low, trail);

        Vector3 HipJoint(int s) => hips + Turn(pelvis, Pivot[Bones.Thigh + s] - Pivot[Bones.Hips]);
        Vector3 Shoulder(int s) => hips + Turn(pelvis, Pivot[Bones.Chest] - Pivot[Bones.Hips]
            + Turn(chestTurn, Pivot[Bones.Upper + s] - Pivot[Bones.Chest]));
        Vector3 Home(int i)
        {
            int s = i & 1, sign = s == 0 ? -1 : 1;
            var at = root + Turn(facing, i < 2 ? Shoulder(s) : HipJoint(s));
            at += i < 2 ? ahead * .1f + aside * (sign * .07f) : ahead * .12f + aside * (sign * .03f);
            at.Y = floor + (i < 2 ? WristHeight : KneeHeight);
            return at;
        }

        if (!crawling || snap)
            for (int i = 0; i < 4; i++)
            {
                limbs[i] = new Step { At = Home(i) };
                contacts[i] = limbs[i].At;
            }
        crawling = true;

        bool idle = !moving && !limbs[0].Swing && !limbs[1].Swing && !limbs[2].Swing && !limbs[3].Swing;
        int stray = -1;
        float worst = .34f;
        for (int i = 0; i < 4; i++)
        {
            ref var limb = ref limbs[i];
            if (input.Treadmill) limb.At -= velocity * dt;
            var home = Home(i);
            var gap = limb.At - home;
            gap.Y = 0;
            if (gap.LengthSquared() > 4) limb = new Step { At = home };
            limb.At.Y = home.Y;
            if (idle && gap.Length() > worst) { worst = gap.Length(); stray = i; }
        }
        if (moving)
            for (int i = 0; i < 4; i++)
            {
                ref var limb = ref limbs[i];
                if (limb.Swing) continue;
                float q0 = Frac(before + CrawlOffset(i)), q1 = Frac(crawlPhase + CrawlOffset(i));
                bool crossed = q0 < duty && (q1 >= duty || q1 < q0);
                var gap = limb.At - Home(i);
                gap.Y = 0;
                float along = Vector3.Dot(gap, way);
                bool stretched = -along > cycle * .42f + .25f || along > cycle * .3f + .4f;
                // Never lift both hands or both knees together.
                if ((crossed || stretched) && !limbs[i ^ 1].Swing) LiftLimb(ref limb, root);
            }
        else if (stray >= 0) LiftLimb(ref limbs[stray], root);

        for (int i = 0; i < 4; i++)
        {
            ref var limb = ref limbs[i];
            if (!limb.Swing) { contacts[i] = limb.At; continue; }
            float time = moving ? (1 - duty) / Math.Max(rate, 1) : .28f;
            limb.Progress += dt / time;
            var home = Home(i);
            float reach = moving ? duty * cycle * .46f * Clamp01(speed) : 0;
            float left = Math.Max(0, 1 - limb.Progress) * time;
            var centre = root + (input.Treadmill ? Vector3.Zero : velocity * left);
            var target = home - root + centre + way * reach;
            if (limb.Progress >= 1)
            {
                limb = new Step { At = target };
                contacts[i] = target;
                continue;
            }
            float p = limb.Progress, p2 = p * p, p3 = p2 * p;
            float slope = moving ? -(1 - duty) / duty * .5f : 0;
            float e = (p3 - 2 * p2 + p) * slope + (-2 * p3 + 3 * p2) + (p3 - p2) * slope;
            var here = root + Vector3.Lerp(limb.From, target - centre, e);
            here.Y = home.Y + (i < 2 ? .2f : .13f) * Sin(PI * p);
            contacts[i] = here;
            limb.At = new Vector3(here.X, home.Y, here.Z);
        }

        // The hips sink or rise so that both knees reach the floor, rolling if they have to.
        float a = thigh, leftHeight = 0, rightHeight = 0;
        for (int s = 0; s < 2; s++)
        {
            var hip = root + Turn(facing, HipJoint(s));
            var d = contacts[2 + s] - hip;
            float flat = d.X * d.X + d.Z * d.Z;
            float height = contacts[2 + s].Y + Sqrt(Math.Max(.09f, a * a - flat)) - hip.Y;
            if (limbs[2 + s].Swing) height = 0;
            if (s == 0) leftHeight = height; else rightHeight = height;
        }
        float spanX = Pivot[Bones.Thigh + 1].X - Pivot[Bones.Thigh].X;
        float roll = Math.Clamp(Asin(Math.Clamp((rightHeight - leftHeight) / spanX, -.3f, .3f)) / (PI / 180), -14, 14);
        float rise = Math.Clamp((leftHeight + rightHeight) / 2, -.4f, .12f);
        hips.Y += rise;
        pelvis = About(Vector3.UnitZ, roll) * pelvis;

        Offsets[Bones.Hips] = hips;
        Turns[Bones.Hips] = pelvis;
        Turns[Bones.Chest] = chestTurn;
        var chest = pelvis * chestTurn;
        var look = Yaw(Math.Clamp(Delta(HipsYaw, input.Yaw), -75, 75)) * Euler(22 + Math.Clamp(input.Pitch * .65f, -48, 40), 0, 0);
        Turns[Bones.Head] = Undo(chest) * look;

        for (int s = 0; s < 2; s++)
        {
            int sign = s == 0 ? -1 : 1;
            // Thigh to the knee, then the shin flat behind it.
            var hip = root + Turn(facing, hips + Turn(pelvis, Pivot[Bones.Thigh + s] - Pivot[Bones.Hips]));
            var knee = hip + Vector3.Normalize(contacts[2 + s] - hip) * thigh;
            float lift = Math.Max(0, contacts[2 + s].Y - floor - KneeHeight);
            float drop = knee.Y - (floor + .15f + lift * .5f);
            var ankleAt = knee - ahead * Sqrt(Math.Max(.01f, shin * shin - drop * drop)) - Vector3.UnitY * Math.Clamp(drop, -shin * .9f, shin * .9f);
            var over = Aim(Pivot[Bones.Shin + s] - Pivot[Bones.Thigh + s], Vector3.UnitZ, knee - hip, ahead);
            var under = Aim(Pivot[Bones.Foot + s] - Pivot[Bones.Shin + s], Vector3.UnitZ, ankleAt - knee, -Vector3.UnitY);
            Offsets[Bones.Thigh + s] = Turn(Undo(facing), hip - root);
            Turns[Bones.Thigh + s] = Undo(facing) * over;
            Turns[Bones.Shin + s] = Undo(over) * under;
            // The top of the foot lies on the floor.
            Turns[Bones.Foot + s] = Undo(under) * facing * About(Vector3.UnitX, 162);
            Turns[Bones.Toe + s] = Quaternion.Identity;

            // Arm to the palm on the floor, elbows out and back.
            var shoulder = root + Turn(facing, hips + Turn(pelvis, Offsets[Bones.Chest])) + Turn(facing * chest, Pivot[Bones.Upper + s] - Pivot[Bones.Chest]);
            var want = Aim(form[s].Fingers, form[s].Palm, ahead - aside * (sign * .12f), -Vector3.UnitY);
            var pole = Turn(facing, new Vector3(sign * .8f, .2f, -.7f));
            Turns[Bones.Hand + s] = Turns[Bones.Twist + s] = Quaternion.Identity;
            // A hand that carries the body folds back further than one that holds something.
            Reach(s, shoulder, contacts[s], want, pole, 1, facing * chest, 92);
        }

        float w = Smooth(crawl);
        for (int i = 0; i < Bones.Count; i++)
        {
            Offsets[i] = Vector3.Lerp(upright[i], Offsets[i], w);
            Turns[i] = Quaternion.Slerp(standing[i], Turns[i], w);
        }
    }

    void LiftLimb(ref Step limb, Vector3 root)
    {
        limb.Swing = true;
        limb.Progress = 0;
        limb.From = limb.At - root;
    }
}
