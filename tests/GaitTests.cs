using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Numerics;
using Orphans;

static class GaitTests
{
    static TravellerModel model;

    static void Check(bool ok, string label)
    {
        if (!ok) throw new Exception(label);
    }

    // A figure that is carried around a flat floor or a stair, one frame at a time.
    sealed class Walker
    {
        public readonly BodyMotion Motion = new(model.Pivot);
        public readonly Vector3[] Places = new Vector3[Bones.Count];
        public readonly Quaternion[] Turns = new Quaternion[Bones.Count];
        public Vector3 Root = new(0, BodyMotion.Soles, 0), Velocity;
        public float Yaw, Pitch, Time, Limp, Start = -9, Dt = 1f / 60;
        public int Gesture;
        public bool Low, Crawl, Prone, Seated, Hunted, Speaking, Treadmill, Snap = true;
        public Hold Left, Right;
        public Func<float, float> Floor = _ => 0;
        public BodyInput Last;
        public readonly GunWatch Gun = new();
        public int Shells = -1;

        bool Ground(Vector3 from, float length, out float height, out object surface)
        {
            height = Floor(from.Z);
            surface = this;
            return from.Y > height && from.Y - height <= length;
        }

        public void Step()
        {
            Root += new Vector3(Velocity.X, 0, Velocity.Z) * Dt;
            Root.Y = Floor(Root.Z) + BodyMotion.Soles;
            Show(Root, Velocity);
        }

        public void Show(Vector3 root, Vector3 velocity)
        {
            Root = root;
            Gun.Look(Shells < 0 ? -1 : 1, Shells, Dt, false);
            Last = new BodyInput
            {
                Position = root, Velocity = velocity, Yaw = Yaw, Pitch = Pitch, Dt = Dt, Limp = Limp,
                Low = Low, Crawling = Crawl, Prone = Prone, Away = Prone, Snap = Snap,
                Seated = Seated, Hunted = Hunted, Speaking = Speaking, Treadmill = Treadmill,
                Gesture = Gesture, GestureAge = Time - Start, Left = Left, Right = Right,
                Recoil = Gun.Motion.Recoil, Open = Gun.Motion.Open, Way = Gun.Motion.Way
            };
            Motion.Update(Last, Ground, null);
            Motion.Solve(root, Places, Turns);
            Snap = false;
            Time += Dt;
        }

        public void Run(float seconds)
        {
            for (int i = 0; i < seconds / Dt; i++) Step();
        }

        public Vector3 Sole(int side, bool ball)
        {
            var pivot = model.Pivot;
            float z = ball ? pivot[Bones.Toe].Z - pivot[Bones.Foot].Z : -.11f;
            var local = new Vector3(0, -(pivot[Bones.Foot].Y + BodyMotion.Soles), z);
            return Places[Bones.Foot + side] + Vector3.Transform(local, Turns[Bones.Foot + side]);
        }

        // Positive while the knee bends the way a knee does.
        public float Knee(int side)
        {
            var hip = Places[Bones.Thigh + side];
            var knee = Places[Bones.Shin + side];
            var over = Vector3.Normalize(knee - hip);
            var under = Vector3.Normalize(Places[Bones.Foot + side] - knee);
            return Vector3.Dot(Vector3.Cross(over, under), Vector3.Transform(Vector3.UnitX, Turns[Bones.Thigh + side]));
        }
    }

    static Vector3 Heading(float degrees, float speed) =>
        new Vector3(MathF.Sin(degrees * MathF.PI / 180), 0, MathF.Cos(degrees * MathF.PI / 180)) * speed;

    static float Flat(Vector3 a, Vector3 b) => MathF.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Z - b.Z) * (a.Z - b.Z));

    // How far a planted foot travels over the floor during one step: whichever of heel and
    // ball carries it has to stay where it is.
    static (float worst, int steps) Slide(Walker walker, float seconds)
    {
        var was = new (bool swinging, Vector3 heel, Vector3 ball)[2];
        var sum = new float[2];
        float worst = 0;
        int steps = 0;
        for (int frame = 0; frame < seconds / walker.Dt; frame++)
        {
            walker.Step();
            for (int side = 0; side < 2; side++)
            {
                bool swinging = walker.Motion.Foot(side).swinging;
                var heel = walker.Sole(side, false);
                var ball = walker.Sole(side, true);
                if (frame > 0 && !swinging && !was[side].swinging)
                    sum[side] += MathF.Min(Flat(heel, was[side].heel), Flat(ball, was[side].ball));
                if (swinging && !was[side].swinging) { worst = MathF.Max(worst, sum[side]); sum[side] = 0; steps++; }
                Check(walker.Knee(side) > -.03f, "a knee bends backwards");
                was[side] = (swinging, heel, ball);
            }
        }
        return (MathF.Max(worst, MathF.Max(sum[0], sum[1])), steps);
    }

    static void Planting()
    {
        var kinds = new (string name, float direction, bool low, float limp, float[] speeds)[]
        {
            ("forward", 0, false, 0, new[] { 1f, 2.7f, 4, 6 }), ("backwards", 180, false, 0, new[] { 2.7f, 6 }),
            ("sideways", 90, false, 0, new[] { 2.7f, 6 }), ("slanted", -40, false, 0, new[] { 4f }),
            ("crouched", 0, true, 0, new[] { 2.7f, 6 }), ("limping", 0, false, 1, new[] { 4f, 6 })
        };
        foreach (var kind in kinds)
        {
            float worst = 0;
            foreach (float speed in kind.speeds)
                foreach (int rate in new[] { 30, 60, 144 })
                {
                    var walker = new Walker { Dt = 1f / rate, Low = kind.low, Limp = kind.limp };
                    walker.Run(.3f);
                    walker.Velocity = Heading(kind.direction, speed);
                    walker.Run(1.5f);
                    var (slide, steps) = Slide(walker, 3);
                    Check(steps >= 3, kind.name + " takes steps");
                    worst = MathF.Max(worst, slide);
                }
            Console.WriteLine($"     foot slide {kind.name} {worst:F3}");
            Check(worst < .08f, kind.name + " feet do not slide");
        }
        var stairs = new Walker { Floor = z => MathF.Max(0, MathF.Floor(z / .6f)) * .3f };
        stairs.Run(.3f);
        stairs.Velocity = new Vector3(0, 0, 2.7f);
        stairs.Run(1);
        var (climbing, _) = Slide(stairs, 2.5f);
        Console.WriteLine($"     foot slide stairs {climbing:F3}");
        Check(climbing < .12f, "feet do not slide on stairs");
        for (int side = 0; side < 2; side++)
            if (!stairs.Motion.Foot(side).swinging)
            {
                var foot = stairs.Motion.Foot(side).at;
                Check(MathF.Abs(foot.Y - stairs.Floor(foot.Z)) < .01f, "a planted foot stands on its stair");
            }
        Console.WriteLine("PASS planted feet hold still at every speed and frame rate, knees bend forwards");
    }

    // How far a foot on the floor is left behind the body.
    static float Trailing(Walker walker, float seconds)
    {
        float worst = 0;
        for (int frame = 0; frame < seconds / walker.Dt; frame++)
        {
            walker.Step();
            if (walker.Velocity == Vector3.Zero) continue;
            var way = Vector3.Normalize(walker.Velocity);
            for (int side = 0; side < 2; side++)
            {
                var (swinging, at, _, _) = walker.Motion.Foot(side);
                if (!swinging) worst = MathF.Max(worst, Vector3.Dot(walker.Root - at, way));
            }
        }
        return worst;
    }

    // Walking off, turning round and stopping at any moment of a step leaves no foot behind.
    static void Setting_off()
    {
        float most = 0;
        // The hip stands at this height. A foot further behind than that would tear the leg off.
        float leg = model.Pivot[Bones.Thigh].Y + BodyMotion.Soles;
        string where = "";
        foreach (bool low in new[] { false, true })
            foreach (float speed in new[] { 1.2f, 2, 2.7f, 4, 6 })
            {
                void Try(string name, Walker walker)
                {
                    float left = Trailing(walker, 1.6f);
                    if (left > most) { most = left; where = name + (low ? " low " : " ") + speed; }
                }
                foreach (float turn in new[] { 0f, 60, 90, -90, 135, 180 })
                    for (int wait = 0; wait <= 24; wait += 2)
                    {
                        var walker = new Walker { Low = low };
                        walker.Run(.3f);
                        walker.Yaw = turn;
                        walker.Run(wait / 60f);
                        walker.Velocity = Heading(turn, speed);
                        Try("turned " + turn + " for " + wait + " frames", walker);
                        // Straight back again.
                        walker.Yaw += 180;
                        walker.Velocity = -walker.Velocity;
                        walker.Run(.35f);
                        Try("turned back after " + turn + " and " + wait, walker);
                    }
                for (int stop = 0; stop <= 24; stop += 2)
                {
                    var walker = new Walker { Low = low, Velocity = new(0, 0, speed) };
                    walker.Run(1.5f + stop / 60f);
                    walker.Velocity = default;
                    walker.Run(.1f + stop % 6 / 30f);
                    walker.Velocity = new(0, 0, speed);
                    Try("paused after " + stop + " frames", walker);
                }
            }
        Console.WriteLine($"     furthest foot left behind {most:F2} of a leg of {leg:F2} ({where})");
        Check(most < leg * .9f, "a foot is left behind: " + where);
        Console.WriteLine("PASS no foot stays behind when setting off, turning round or pausing");
    }

    // Everything a player can do in turn. No joint may jump between two frames.
    // Coming down late, or being set right by the network while standing, never leaves the feet in the air.
    static void Landing()
    {
        foreach (float height in new[] { .1f, .3f, .6f, .8f, -.3f })
        {
            var walker = new Walker();
            walker.Run(.5f);
            for (int i = 0; i < 20; i++) walker.Show(new Vector3(0, BodyMotion.Soles + height, 0), default);
            for (int i = 0; i < 90; i++) walker.Show(new Vector3(0, BodyMotion.Soles, 0), default);
            for (int side = 0; side < 2; side++)
                Check(MathF.Abs(walker.Sole(side, false).Y) < .02f && MathF.Abs(walker.Sole(side, true).Y) < .02f,
                    $"a foot stays {walker.Sole(side, false).Y:0.00} above the floor after a landing from {height}");
        }
        foreach (float late in new[] { .2f, .5f, .7f })
        {
            var walker = new Walker();
            walker.Run(.5f);
            for (float y = 5; y > late; y -= .15f) walker.Show(new Vector3(0, BodyMotion.Soles + y, 0), new Vector3(0, -9, 0));
            for (int i = 0; i < 25; i++) walker.Show(new Vector3(0, BodyMotion.Soles + late, 0), default);
            for (int i = 0; i < 90; i++) walker.Show(new Vector3(0, BodyMotion.Soles, 0), default);
            for (int side = 0; side < 2; side++)
                Check(MathF.Abs(walker.Sole(side, false).Y) < .02f, $"a foot hangs {walker.Sole(side, false).Y:0.00} above the floor after a fall");
        }
        Console.WriteLine("PASS both feet are on the floor after every landing");
    }

    static void Transitions()
    {
        var walker = new Walker();
        var before = new Vector3[Bones.Count];
        var turns = new Quaternion[Bones.Count];
        float worst = 0, spin = 0, rise = 0;
        string where = "", turned = "", lifted = "";
        walker.Run(.5f);
        void Play(string name, float seconds, Action change = null)
        {
            change?.Invoke();
            for (int frame = 0; frame < seconds * 60; frame++)
            {
                var root = walker.Root;
                for (int i = 0; i < Bones.Count; i++) before[i] = walker.Places[i] - root;
                Array.Copy(walker.Motion.Turns, turns, Bones.Count);
                walker.Step();
                for (int i = 0; i < Bones.Count; i++)
                {
                    float move = Vector3.Distance(walker.Places[i] - walker.Root, before[i]);
                    if (move > worst) { worst = move; where = name + " joint " + i; }
                    float angle = 2 * MathF.Acos(MathF.Min(1, MathF.Abs(Quaternion.Dot(walker.Motion.Turns[i], turns[i])))) * 180 / MathF.PI;
                    if (angle > spin) { spin = angle; turned = name + " joint " + i; }
                }
                float hop = MathF.Abs(walker.Places[0].Y - walker.Root.Y - before[0].Y);
                if (hop > rise) { rise = hop; lifted = name; }
                for (int side = 0; side < 2; side++) Check(walker.Knee(side) > -.03f, "a knee bends backwards in " + name);
                Check(walker.Places.All(p => float.IsFinite(p.X + p.Y + p.Z)), "finite pose in " + name);
            }
        }
        var hammer = Load("HammerHand", new(.3f, 1, .2f), Vector3.UnitY);
        var gun = Load("OldShotgunHand", new(.2f, .5f, 2), Vector3.UnitZ);
        var lamp = Load("LanternHand", new(.4f, .75f, .4f), Vector3.UnitY);
        Play("walk", 1, () => walker.Velocity = new(0, 0, 2.7f));
        Play("run", 1, () => walker.Velocity = new(0, 0, 6));
        Play("stop", 1.2f, () => walker.Velocity = default);
        Play("back", 1, () => walker.Velocity = new(0, 0, -4));
        Play("side", 1, () => walker.Velocity = new(4, 0, 0));
        Play("reverse", 1, () => walker.Velocity = new(-4, 0, 0));
        Play("stand", 1, () => walker.Velocity = default);
        for (int i = 0; i < 30; i++) Play("look around", 1f / 60, () => walker.Yaw += 6);
        Play("turned", 1);
        Play("crouch", 1, () => walker.Low = true);
        Play("sneak", 1, () => walker.Velocity = new(0, 0, 3));
        Play("crawl", 1, () => walker.Crawl = true);
        Play("lie still", 1, () => walker.Velocity = default);
        Play("get up", 1, () => { walker.Crawl = false; walker.Low = false; });
        Play("pick up", .8f, () => walker.Right = hammer);
        Play("swap", .8f, () => walker.Right = gun);
        Play("lamp too", .8f, () => walker.Left = lamp);
        Play("drop", .8f, () => { walker.Left = default; walker.Right = default; });
        walker.Right = gun;
        Play("take aim", .8f);
        for (int i = 0; i < 40; i++) Play("aim down and up", 1f / 60, () => walker.Pitch = i < 10 ? i * 6 : Math.Max(-60, 60 - (i - 10) * 6));
        for (int i = 0; i < 10; i++) Play("lower the eyes", 1f / 60, () => walker.Pitch = -60 + (i + 1) * 6);
        Play("put the gun away", .8f, () => walker.Right = default);
        foreach (int gesture in new[] { 1, 2, 3, 4 })
            Play("gesture " + gesture, 1.8f, () => { walker.Gesture = gesture; walker.Start = walker.Time; });
        Play("hurt", 1.5f, () => { walker.Gesture = 0; walker.Limp = 1; walker.Velocity = new(0, 0, 5); });
        Console.WriteLine($"     largest step per frame {worst:F3} ({where}), turn {spin:F1} ({turned}), hips {rise:F3} ({lifted})");
        Check(worst < .4f, "no joint jumps: " + where);
        Check(spin < 45, "no joint snaps round: " + turned);
        Check(rise < .1f, "the hips move smoothly: " + lifted);
        Console.WriteLine("PASS every change of pose blends without a jump");
    }

    static Hold Load(string name, Vector3 size, Vector3 axis)
    {
        var grip = Grips.For(name, size);
        return new(grip.Kind, grip.Both, axis, (grip.Fore - grip.Offset) * size, size, -grip.Offset * size);
    }

    // The states a walk does not pass through.
    static void Poses()
    {
        var walker = new Walker();
        walker.Run(.3f);
        float standing = walker.Places[Bones.Head].Y - walker.Root.Y;
        walker.Hunted = walker.Speaking = true;
        float deepest = 0;
        for (int frame = 0; frame < 180; frame++) { walker.Step(); deepest = MathF.Max(deepest, MathF.Abs(walker.Motion.Breath)); }
        Check(deepest > 1.5f, "a hunted player breathes hard");
        walker.Hunted = walker.Speaking = false;
        // The character screen walks on the spot.
        walker.Treadmill = true;
        var root = walker.Root;
        int swings = 0;
        for (int frame = 0; frame < 180; frame++)
        {
            walker.Show(root, new(0, 0, 2.7f));
            if (walker.Motion.Foot(0).swinging) swings++;
        }
        Check(swings > 30 && swings < 150, "feet keep stepping on the character screen");
        walker.Treadmill = false;
        walker.Run(1);
        walker.Seated = true;
        walker.Run(.5f);
        Check(walker.Places.All(p => float.IsFinite(p.X + p.Y + p.Z)), "a seated body has a pose");
        walker.Seated = false;
        walker.Prone = true;
        walker.Run(.5f);
        Check(walker.Places[Bones.Head].Y - walker.Root.Y < standing - 1, "a hidden body lies down");
        walker.Prone = false;
        walker.Run(1);
        Check(MathF.Abs(walker.Places[Bones.Head].Y - walker.Root.Y - standing) < .05f, "and stands up again");
        Console.WriteLine("PASS hunted, seated, hidden and character screen poses");
    }

    static void Symmetry()
    {
        var walker = new Walker();
        walker.Run(.3f);
        walker.Velocity = new(0, 0, 2.7f);
        walker.Run(1.5f);
        var reach = new float[2, 2];
        var lift = new float[2];
        var planted = new float[2];
        var hand = new float[2, 2];
        var swung = new float[2, 2];
        float against = 0;
        for (int side = 0; side < 2; side++) { reach[side, 0] = hand[side, 0] = swung[side, 0] = 9; reach[side, 1] = hand[side, 1] = swung[side, 1] = -9; }
        for (int frame = 0; frame < 360; frame++)
        {
            walker.Step();
            against += (walker.Places[Bones.Foot].Z - walker.Places[Bones.Foot + 1].Z) * (walker.Places[Bones.Hand].Z - walker.Places[Bones.Hand + 1].Z);
            for (int side = 0; side < 2; side++)
            {
                var foot = walker.Places[Bones.Foot + side] - walker.Root;
                var palm = walker.Places[Bones.Hand + side] - walker.Root;
                reach[side, 0] = MathF.Min(reach[side, 0], foot.Z);
                reach[side, 1] = MathF.Max(reach[side, 1], foot.Z);
                hand[side, 0] = MathF.Min(hand[side, 0], palm.Z);
                hand[side, 1] = MathF.Max(hand[side, 1], palm.Z);
                lift[side] = MathF.Max(lift[side], foot.Y);
                float past = walker.Places[Bones.Hand + side].Z - walker.Places[Bones.Upper + side].Z;
                swung[side, 0] = MathF.Min(swung[side, 0], past);
                swung[side, 1] = MathF.Max(swung[side, 1], past);
                if (!walker.Motion.Foot(side).swinging) planted[side]++;
            }
        }
        for (int end = 0; end < 2; end++)
        {
            Check(MathF.Abs(reach[0, end] - reach[1, end]) < .08f, "both feet reach the same way");
            Check(MathF.Abs(hand[0, end] - hand[1, end]) < .08f, "both arms swing the same way");
        }
        Check(MathF.Abs(lift[0] - lift[1]) < .05f && MathF.Abs(planted[0] - planted[1]) < 24, "left and right steps match");
        Check(planted[0] > 180 && planted[0] < 290, "a walking foot is on the floor most of the time");
        Check(against < 0, "each arm swings against the leg on its side");
        for (int side = 0; side < 2; side++)
            Check(swung[side, 0] < -.1f && swung[side, 1] > .2f && -swung[side, 0] > swung[side, 1] * .3f,
                $"an arm swings behind its shoulder as well as ahead: {swung[side, 0]:F2} {swung[side, 1]:F2}");
        // Limping is on one side only.
        walker.Limp = 1;
        walker.Run(1);
        planted[0] = planted[1] = 0;
        for (int frame = 0; frame < 360; frame++)
        {
            walker.Step();
            for (int side = 0; side < 2; side++) if (!walker.Motion.Foot(side).swinging) planted[side]++;
        }
        Check(planted[0] > planted[1] + 30, "a limp favours the hurt leg");
        Console.WriteLine("PASS the walk is the same left and right, a limp is not");
    }

    // Only places arrive over the network, about sixteen times a second and unevenly.
    static void Network()
    {
        var random = new Random(7);
        var track = new MotionTrack();
        var walker = new Walker();
        double sent = 0;
        var before = new Vector3[Bones.Count];
        float worst = 0, slide = 0;
        var was = new (bool swinging, Vector3 heel, Vector3 ball)[2];
        var sum = new float[2];
        for (int frame = 0; frame < 600; frame++)
        {
            double now = frame / 60.0;
            if (now >= sent)
            {
                // Walks, stops half way through, walks on.
                double moved = Math.Min(now, 4) + Math.Max(0, now - 5);
                track.Push(now, 0, BodyMotion.Soles, (float)(moved * 4), 0, 0);
                sent = now + .045 + random.NextDouble() * .04;
            }
            if (!track.Sample(now, out var point)) continue;
            for (int i = 0; i < Bones.Count; i++) before[i] = walker.Places[i] - walker.Root;
            walker.Show(new(point.X, point.Y, point.Z), new(point.VX, point.VY, point.VZ));
            if (frame < 30) continue;
            for (int i = 0; i < Bones.Count; i++) worst = MathF.Max(worst, Vector3.Distance(walker.Places[i] - walker.Root, before[i]));
            for (int side = 0; side < 2; side++)
            {
                bool swinging = walker.Motion.Foot(side).swinging;
                var heel = walker.Sole(side, false);
                var ball = walker.Sole(side, true);
                if (!swinging && !was[side].swinging && frame > 31) sum[side] += MathF.Min(Flat(heel, was[side].heel), Flat(ball, was[side].ball));
                if (swinging && !was[side].swinging) { slide = MathF.Max(slide, sum[side]); sum[side] = 0; }
                was[side] = (swinging, heel, ball);
                Check(walker.Knee(side) > -.03f, "a knee bends backwards over the network");
            }
        }
        Console.WriteLine($"     over the network: step per frame {worst:F3}, foot slide {slide:F3}");
        Check(worst < .45f && slide < .12f, "an uneven network still walks smoothly");
        // Left standing in the end, on both feet.
        Check(!walker.Motion.Foot(0).swinging || !walker.Motion.Foot(1).swinging, "keeps a foot down");
        Console.WriteLine("PASS walking from uneven network places");
    }

    // The names of the things the game can put into a hand.
    static readonly string[] Items =
    {
        "LanternHand", "FlashlightHand", "TB1Hand", "TB2Hand", "TB3Hand", "TB4Hand", "CodePlattaHand", "HammerHand",
        "WrenchHand", "SafeKeyHand", "TextMessageHand", "SparkPlugHand", "HanglockKeyHand", "HouseKeyHand", "CarBatteryHand",
        "BatteryHand", "VapennyckelHand", "VasHand", "Vas2Hand", "MeatHand", "CarkeyHand", "playHouseKey", "PlankaHand",
        "BensindunkHand", "BrunnsVevHand", "Kugg1Hand", "Kugg2Hand", "TeddyHand", "BookHand", "SpecialKeyHand",
        "ScrewdriverHand", "AvbitareHand", "ArmborstHand", "TopplockHand", "MelonHand", "RemoteControlHand", "FreezeTrapHand",
        "OldShotgunHand", "BirdSeedBoxHand", "ShotgunHandP1", "ShotgunHandP2", "ShotgunHandP3", "PepperSprayHand",
        "ChristmasBombHand", "DeadRatHand", "Wheel_SpiderCellarHand", "ChristmasBallHand", "IronDoorSpinlockStickHand",
        "PadlockKeySpiderCellarHand", "ChainCutterHand", "SpiderMomKeyHand"
    };

    static void Hands()
    {
        foreach (string name in Items)
        {
            Check(Grips.Known(name), "a grip for " + name);
            var grip = Grips.For(name, new(.5f, .5f, .5f));
            Check(grip.Kind != GripKind.None, "a hand shape for " + name);
        }
        Check(Grips.For("NewKeyHand", new(.3f, .3f, .3f)).Kind == GripKind.Key, "a new key is a key");
        Check(Grips.For("Pipe", new(.1f, 1.4f, .1f)).Kind == GripKind.Handle, "a long thin thing has a handle");
        var crate = Grips.For("Crate", new(1.2f, 1.1f, 1));
        Check(crate.Kind == GripKind.Big && crate.Both, "a large thing takes both hands");
        Check(Grips.For("Card", new(.6f, .05f, .5f)).Kind == GripKind.Flat, "a flat thing lies in the hand");

        // Every hand ends up at its item, and closes around it.
        foreach (string name in Items)
        {
            var size = name.Contains("Key") || name.Contains("nyckel") ? new Vector3(.1f, .25f, .08f) : new Vector3(.4f, .7f, .5f);
            var axis = Vector3.UnitY;
            if (name is "OldShotgunHand" or "ArmborstHand") { size = new(.3f, .45f, 2); axis = Vector3.UnitZ; }
            var walker = new Walker();
            var hold = Load(name, size, axis);
            bool left = name is "LanternHand" or "FlashlightHand";
            if (left) walker.Left = hold; else walker.Right = hold;
            walker.Run(1);
            int side = left ? 0 : 1;
            var held = walker.Places[Bones.Hand + side] + Vector3.Transform(walker.Motion.Grip[side], walker.Turns[Bones.Hand + side]);
            var palm = held - walker.Root;
            Check(palm.Z > (hold.Kind is GripKind.Can or GripKind.Tail ? -.1f : .15f) && palm.Z < 1.1f && (side == 0 ? palm.X < .2f : palm.X > -.2f)
                && palm.Y > -.1f && palm.Y < 2f, "the hand is where it carries " + name);
            if (hold.Both)
            {
                var fore = held + Vector3.Transform(hold.Second, walker.Motion.ItemTurn[side]);
                var other = walker.Places[Bones.Hand] + Vector3.Transform(model.Pivot[Bones.Digit(0, Bones.Middle, 0)] - model.Pivot[Bones.Hand], walker.Turns[Bones.Hand]);
                Check(Vector3.Distance(fore, other) < .28f, $"the second hand reaches {name}: {Vector3.Distance(fore, other):F2}");
            }
        }
        // Fingers of a full hand are bent further than those of an empty one.
        var full = new Walker { Right = Load("HammerHand", new(.3f, 1, .2f), Vector3.UnitY) };
        full.Run(1);
        float Tip(int side) => Vector3.Distance(full.Places[Bones.Digit(side, Bones.Middle, 2)], full.Places[Bones.Hand + side]);
        Check(Tip(1) < Tip(0) - .03f, "the fingers close around the handle");
        Console.WriteLine("PASS a grip for every item, hands on their things");
    }

    // The things the game can put into a hand, in about the shape and size the figure shows them.
    static (Vector3 size, Vector3 axis) Shape(string name)
    {
        var kind = Grips.For(name, new(.5f, .5f, .5f)).Kind;
        return kind switch
        {
            GripKind.Handle => (new(.35f, 1, .2f), Vector3.UnitY), GripKind.Thick => (new(.4f, .7f, .4f), Vector3.UnitY),
            GripKind.Gun => (new(.2f, .5f, 2), Vector3.UnitZ), GripKind.Crossbow => (new(1.1f, .5f, 1.4f), Vector3.UnitZ),
            GripKind.Ring => (new(.4f, .75f, .4f), Vector3.UnitY), GripKind.Torch => (new(.15f, .15f, .6f), Vector3.UnitZ),
            GripKind.Flat => (new(.5f, .15f, .65f), default), GripKind.Plank => (new(2, .12f, .35f), Vector3.UnitX),
            GripKind.Key => (new(.08f, .25f, .1f), Vector3.UnitY), GripKind.Spray => (new(.16f, .42f, .16f), Vector3.UnitY),
            GripKind.Remote => (new(.2f, .1f, .45f), default), GripKind.Cup => (new(.3f, .3f, .3f), default),
            GripKind.Box => (new(.35f, .5f, .2f), default), GripKind.Soft => (new(.6f, .8f, .45f), default),
            GripKind.Big => (new(.8f, .75f, .8f), default), GripKind.Tail => (new(.25f, 1, .25f), Vector3.UnitY),
            _ => (new(.6f, .8f, .35f), default)
        };
    }

    // How deep the worst finger cuts into what the hand holds, and how many of the five come
    // to within a finger's width of it.
    static (float depth, int touching) Grasp(Walker walker, int side, int item)
    {
        var fit = walker.Motion.Fitted(side);
        var hand = Bones.Hand + side;
        var undo = Quaternion.Conjugate(walker.Turns[hand]);
        // The item as it really lies, should the wrist not have turned as far as the fit hoped.
        var real = Quaternion.Normalize(undo * walker.Motion.ItemTurn[item]);
        var delta = Quaternion.Normalize(real * Quaternion.Conjugate(fit.Item));
        var solid = fit.Solid;
        solid.Centre = fit.Grip + Vector3.Transform(solid.Centre - fit.Grip, delta);
        (solid.X, solid.Y, solid.Z) = (Vector3.Transform(solid.X, delta), Vector3.Transform(solid.Y, delta), Vector3.Transform(solid.Z, delta));
        var pivot = model.Pivot;
        float depth = -1;
        int touching = 0;
        for (int finger = 0; finger < 5; finger++)
        {
            float near = 9, radius = finger == 0 ? .024f : finger == 4 ? .016f : finger == 3 ? .019f : .022f;
            var at = new Vector3[4];
            for (int joint = 0; joint < 3; joint++) at[joint] = walker.Places[Bones.Digit(side, finger, joint)];
            var end = pivot[Bones.Digit(side, finger, 2)] - pivot[Bones.Digit(side, finger, 1)];
            at[3] = at[2] + Vector3.Transform(end, walker.Turns[Bones.Digit(side, finger, 2)]);
            for (int joint = 0; joint < 3; joint++)
                for (int i = 1; i <= 4; i++)
                {
                    var point = Vector3.Transform(Vector3.Lerp(at[joint], at[joint + 1], i / 4f) - walker.Places[hand], undo);
                    float gap = solid.Distance(point) - radius;
                    depth = MathF.Max(depth, -gap);
                    near = MathF.Min(near, gap);
                }
            if (near < .035f) touching++;
        }
        return (depth, touching);
    }

    // The soft end of a finger.
    static Vector3 Pad(Walker walker, int side, int finger)
    {
        var last = Bones.Digit(side, finger, 2);
        var end = model.Pivot[last] - model.Pivot[Bones.Digit(side, finger, 1)];
        return walker.Places[last] + Vector3.Transform(end * .6f, walker.Turns[last]);
    }

    static void Closing()
    {
        foreach (string name in Items)
        {
            var (size, axis) = Shape(name);
            var hold = Load(name, size, axis);
            bool left = name is "LanternHand" or "FlashlightHand";
            var walker = new Walker();
            if (left) walker.Left = hold; else walker.Right = hold;
            walker.Run(1);
            int side = left ? 0 : 1;
            for (int hands = 0; hands < (hold.Both ? 2 : 1); hands++)
            {
                int which = hands == 0 ? side : 0;
                var (depth, touching) = Grasp(walker, which, side);
                var turn = Quaternion.Normalize(Quaternion.Conjugate(walker.Turns[Bones.Hand + which]) * walker.Motion.ItemTurn[side]);
                float off = 2 * MathF.Acos(MathF.Min(1, MathF.Abs(Quaternion.Dot(turn, walker.Motion.Fitted(which).Item)))) * 180 / MathF.PI;
                if (hold.Kind is GripKind.Key or GripKind.Tail)
                {
                    // A pinch: the pads of the thumb and the first finger meet at the thing.
                    var thumb = Pad(walker, which, 0);
                    var first = Pad(walker, which, 1);
                    var held = walker.Places[Bones.Hand + which] + Vector3.Transform(walker.Motion.Grip[which], walker.Turns[Bones.Hand + which]);
                    Check(Vector3.Distance(thumb, first) < .08f && Vector3.Distance(held, (thumb + first) / 2) < .03f,
                        $"{name} is pinched: {Vector3.Distance(thumb, first):F3}");
                }
                else Check(depth < .025f && touching >= 4, $"{name} is held in the fingers: {depth:F3}, {touching}");
                Check(off < 20, $"the wrist turns as far as {name} needs: {off:F0}");
            }
        }
        Console.WriteLine("PASS the fingers close round every item without cutting into it");
    }

    // Whoever stands beside a player sees the gun kick and the hand that loads it.
    static void Shooting()
    {
        var (size, axis) = Shape("OldShotgunHand");
        var hold = Load("OldShotgunHand", size, axis);
        Check(hold.Kind == GripKind.Gun && hold.Both, "a gun is held with both hands");
        foreach (float pitch in new[] { -40f, 0, 40 })
            foreach (int rate in new[] { 60, 24 })
            {
                var walker = new Walker { Right = hold, Pitch = pitch, Dt = 1f / rate, Shells = 2 };
                walker.Run(1.5f);
                int right = Bones.Hand + 1, left = Bones.Hand;
                Vector3 restRight = walker.Places[right], restLeft = walker.Places[left];
                var restTurn = walker.Motion.ItemTurn[1];
                float Muzzle() => Vector3.Transform(Vector3.UnitZ, walker.Motion.ItemTurn[1]).Y;
                float level = Muzzle(), up = 0, down = 0, back = 0, away = 0, jump = 0;
                void Watch(float seconds)
                {
                    var was = (walker.Places[right], walker.Places[left]);
                    for (int i = 0; i < seconds * rate; i++)
                    {
                        walker.Step();
                        up = MathF.Max(up, Muzzle() - level);
                        down = MathF.Max(down, level - Muzzle());
                        back = MathF.Max(back, restRight.Z - walker.Places[right].Z);
                        away = MathF.Max(away, Vector3.Distance(restLeft, walker.Places[left]));
                        jump = MathF.Max(jump, MathF.Max(Vector3.Distance(was.Item1, walker.Places[right]), Vector3.Distance(was.Item2, walker.Places[left])) * rate);
                        was = (walker.Places[right], walker.Places[left]);
                    }
                }
                walker.Shells = 1;
                Watch(.45f);
                Check(up > .1f && back > .04f && down < .05f, $"the shot throws the gun up {up:0.00} and back {back:0.00} at {pitch}");
                Check(walker.Motion.ItemTurn[1] == restTurn && Vector3.Distance(walker.Places[right], restRight) < .03f, "the gun comes down again");
                (up, down, away) = (0, 0, 0);
                walker.Shells = 2;
                Watch(RifleBook.Loading + .3f);
                Check(down > .12f && away > .25f, $"the gun is opened {down:0.00}, the hand gets a shell {away:0.00} at {pitch}");
                // Against the other hand, for he breathes all the while.
                float apart = Vector3.Distance(walker.Places[left] - walker.Places[right], restLeft - restRight);
                Check(apart < .03f, $"the hand comes back to the gun, {apart:0.000} beside it at {pitch}");
                Check(jump < 9, $"a hand jumps, {jump:0.0} a second at {pitch}, {rate} frames");
                // Changing hands is no shot.
                walker.Shells = -1;
                walker.Step();
                walker.Shells = 1;
                walker.Step();
                Check(!walker.Gun.Motion.Busy, "a gun that has just been taken up does not go off");
            }
        Console.WriteLine("PASS a shot and loading show on the whole figure");
    }

    static void Cost()
    {
        var walkers = Enumerable.Range(0, 11).Select(i => new Walker { Yaw = i * 33, Right = Load("OldShotgunHand", new(.2f, .5f, 2), Vector3.UnitZ) }).ToArray();
        foreach (var walker in walkers) { walker.Velocity = Heading(walker.Yaw, 4); walker.Run(.5f); }
        var clock = Stopwatch.StartNew();
        const int frames = 600;
        for (int frame = 0; frame < frames; frame++)
            foreach (var walker in walkers) walker.Step();
        double each = clock.Elapsed.TotalMilliseconds / frames;
        Console.WriteLine($"     eleven bodies {each:F3} ms a frame");
        Check(each < 1, "eleven bodies cost under a millisecond");
        Console.WriteLine("PASS the pose of eleven bodies fits in a frame");
    }

    // A thing hangs askew in front of the first-person camera. In the hands of a figure it is set straight.
    static void Straightened()
    {
        static Vector3 To(Quaternion q, Vector3 v) => Vector3.Transform(v, q);
        var askew = BodyMotion.Euler(24, 31, -17);
        void Same(Vector3 a, Vector3 b, string what) => Check(Vector3.Distance(a, b) < .001f, what + " points to " + a);
        // A gun keeps its barrel ahead and its sights up.
        var gun = Quaternion.Concatenate(askew, Grips.Straight(GripKind.Gun, askew, new Vector3(.1f, .3f, 2)));
        Same(To(gun, Vector3.UnitZ), Vector3.UnitZ, "the barrel"); Same(To(gun, Vector3.UnitY), Vector3.UnitY, "the sights");
        // A book lies on the palm, with the side up that its player sees.
        var book = Quaternion.Concatenate(askew, Grips.Straight(GripKind.Flat, askew, new Vector3(.5f, .7f, .1f)));
        Same(To(book, -Vector3.UnitZ), Vector3.UnitY, "the cover"); Same(To(book, Vector3.UnitY), Vector3.UnitZ, "the top of the page");
        // Its thin side may be any side of the mesh.
        foreach (var size in new[] { new Vector3(.1f, .7f, .5f), new Vector3(.7f, .1f, .5f), new Vector3(.5f, .7f, .1f) })
        {
            var thin = size.X < .2f ? Vector3.UnitX : size.Y < .2f ? Vector3.UnitY : Vector3.UnitZ;
            Check(MathF.Abs(To(Quaternion.Concatenate(askew, Grips.Straight(GripKind.Flat, askew, size)), thin).Y) > .999f, "a flat thing lies down " + size);
        }
        // A board lies across both hands.
        foreach (var size in new[] { new Vector3(.3f, 2.2f, .08f), new Vector3(2.2f, .3f, .08f), new Vector3(.08f, .3f, 2.2f) })
        {
            var board = Quaternion.Concatenate(askew, Grips.Straight(GripKind.Plank, askew, size));
            var length = size.X > 1 ? Vector3.UnitX : size.Y > 1 ? Vector3.UnitY : Vector3.UnitZ;
            var thin = size.X < .1f ? Vector3.UnitX : size.Y < .1f ? Vector3.UnitY : Vector3.UnitZ;
            Check(MathF.Abs(To(board, length).X) > .999f && MathF.Abs(To(board, thin).Y) > .999f, "a board lies across the hands " + size);
        }
        Check(Grips.Straight(GripKind.Handle, askew, Vector3.One) == Quaternion.Identity, "a hammer keeps its own turn");
        Check(Grips.For("TeddyHand", Vector3.One).Kind == GripKind.Thick && Grips.For("TextMessageHand", Vector3.One).Kind == GripKind.Plank, "the teddy and the board");
    }

    public static void Run()
    {
        // Both bodies go through the same tests.
        foreach (string body in new[] { "Orphans.Traveller", "Orphans.TravellerMale" })
        {
            using (var stream = typeof(GaitTests).Assembly.GetManifestResourceStream(body)) model = TravellerModel.Read(stream);
            Planting();
            Setting_off();
            Landing();
            Transitions();
            Symmetry();
            Poses();
            Straightened();
            Network();
            Hands();
            Closing();
            Shooting();
            Cost();
            Console.WriteLine("PASS every walking and hand test for " + body);
        }
    }
}
