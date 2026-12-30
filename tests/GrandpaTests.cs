using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Numerics;
using System.Text;
using Orphans;

// The figure's files stay on the player's computer, so the tests make a small one of their own.
internal static class GrandpaTests
{
    static readonly (string Name, int Parent, Vector3 Place)[] joints =
    {
        ("Armature", -1, new(0, 2.4f, 0)), ("Bone", 0, new(0, 2.4f, 0)), ("Spine1", 1, new(0, 2.8f, 0)), ("Spine2", 2, new(0, 3.3f, 0)),
        ("Neck", 3, new(0, 3.7f, 0)), ("granpaHead", 4, new(0, 4, 0)),
        ("Shoulder.L", 3, new(-.1f, 3.8f, 0)), ("upArm.L", 6, new(-.46f, 3.75f, 0)), ("lowArm.L", 7, new(-.69f, 3.04f, -.2f)), ("hand.L", 8, new(-.9f, 2.4f, 0)),
        ("Shoulder.R", 3, new(.1f, 3.8f, 0)), ("upArm.R.001", 10, new(.46f, 3.75f, 0)), ("lowArm.R.001", 11, new(.69f, 3.04f, -.2f)), ("hand.R.001", 12, new(.9f, 2.4f, 0)),
        ("upLeg.L", 1, new(-.26f, 2.4f, 0)), ("lowLeg.L", 14, new(-.28f, 1.42f, .12f)), ("foot.L", 15, new(-.26f, .43f, -.1f)), ("toe.L", 16, new(-.3f, .18f, .25f)),
        ("upLeg.R.001", 1, new(.26f, 2.4f, 0)), ("lowLeg.R.001", 18, new(.28f, 1.42f, .12f)), ("foot.R.001", 19, new(.26f, .43f, -.1f)), ("toe.R.001", 20, new(.3f, .18f, .25f))
    };

    // The glasses come out of the pocket in his hand, sit on his nose and go back, without a jump.
    static void Glasses(GrandpaFigure figure, bool sits)
    {
        const float dt = 1 / 60f;
        var pose = new GrandpaPose(figure) { Seat = sits ? .56f : 0 };
        int head = figure.Joint("granpaHead"), hand = figure.Joint("hand.L"), hip = figure.Joint("Bone");
        bool worn = false;
        Vector3 place = default, wrist = default;
        float side = 0, down = 0, widest = 0;
        void Play(GrandpaChore chore, float seconds)
        {
            for (float age = 0; age < seconds; age += dt)
            {
                pose.Chore = chore;
                pose.ChoreAge = age;
                var gaze = GrandpaPose.Gaze(chore, age, 0, 0);
                side += (gaze.Side - side) * .1f;
                down += (gaze.Down - down) * .1f;
                pose.Step(GrandpaMotion.Roam, age, 0, side, down, dt);
                var (now, turn) = pose.Glasses(worn);
                var at = pose.Joint(hand).Place;
                if (!float.IsFinite(now.X + now.Y + now.Z + turn.W + at.X)) throw new Exception("Glasses nowhere");
                if (place != default && (Vector3.Distance(now, place) > .11f || Vector3.Distance(at, wrist) > .11f))
                    throw new Exception($"Glasses jump {Vector3.Distance(now, place)} hand {Vector3.Distance(at, wrist)} in {chore} at {age}");
                place = now;
                wrist = at;
                bool held = chore == GrandpaChore.PutOn ? age < GrandpaPose.Seated - .5f : chore == GrandpaChore.TakeOff && age > GrandpaPose.Lifted + .4f;
                if (held && GrandpaPose.Seen(chore, age, worn)) widest = Math.Max(widest, Vector3.Distance(now, at));
                if (chore == GrandpaChore.PutOn && age > GrandpaPose.Seated && Vector3.Distance(now, pose.Joint(head).Place) > .7f) throw new Exception("Glasses beside the nose");
            }
            if (chore != GrandpaChore.None) worn = chore == GrandpaChore.PutOn;
        }
        Play(GrandpaChore.None, 1.5f);
        var hanging = pose.Joint(hand).Place;
        if (sits && Math.Abs(pose.Joint(hip).Place.Y - .83f) > .12f) throw new Exception("He does not sit on the step " + pose.Joint(hip).Place.Y);
        foreach (string name in new[] { "foot.L", "foot.R.001" })
            if (Math.Abs(pose.Joint(figure.Joint(name)).Place.Y - figure.Places[figure.Joint(name)].Y) > .05f) throw new Exception("His feet leave the floor while he sits");
        for (int round = 0; round < 2; round++)
        {
            Play(GrandpaChore.PutOn, GrandpaPose.PutOn);
            Play(GrandpaChore.None, 1.5f);
            Play(GrandpaChore.TakeOff, GrandpaPose.TakeOff);
            Play(GrandpaChore.None, 1.5f);
        }
        if (Vector3.Distance(pose.Joint(hand).Place, hanging) > .15f) throw new Exception("His arm stays up");
        if (widest > .85f) throw new Exception("Glasses float " + widest + " from his hand");
        if (GrandpaPose.Seen(GrandpaChore.None, 0, false) || !GrandpaPose.Seen(GrandpaChore.None, 0, true) || GrandpaPose.Seen(GrandpaChore.PutOn, 0, false) ||
            !GrandpaPose.Seen(GrandpaChore.PutOn, GrandpaPose.PutOn, false) || !GrandpaPose.Seen(GrandpaChore.TakeOff, 0, true) || GrandpaPose.Seen(GrandpaChore.TakeOff, GrandpaPose.TakeOff, true))
            throw new Exception("Glasses seen in the pocket");
    }

    static byte[] Make(Action<BinaryWriter> spoil = null, int cut = 0, float weight = 1, int face = 2, string without = null, ushort picture = 16)
    {
        var raw = new MemoryStream();
        using (var w = new BinaryWriter(raw, Encoding.ASCII, true))
        {
            void Floats(params float[] all) { w.Write(all.Length); foreach (float v in all) w.Write(v); }
            void Word(string s) { w.Write((byte)s.Length); w.Write(Encoding.ASCII.GetBytes(s)); }
            w.Write(0x31415047);
            w.Write((byte)joints.Length);
            foreach (var j in joints) { Word(j.Name); w.Write((sbyte)j.Parent); }
            foreach (var j in joints) { w.Write(j.Place.X); w.Write(j.Place.Y); w.Write(j.Place.Z); w.Write(0f); w.Write(0f); w.Write(0f); w.Write(1f); }
            Floats(0, 0, 0, 1, 0, 0, 0, 1, 0);
            Floats(0, 0, 1, 0, 0, 1, 0, 0, 1);
            Floats(0, 0, 1, 0, 0, 1);
            w.Write(12); for (int i = 0; i < 12; i++) w.Write((byte)(i % 4));
            Floats(weight, 0, 0, 0, .5f, .5f, 0, 0, .25f, .25f, .25f, .25f);
            w.Write(3); w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)face);
            w.Write((byte)1); w.Write((byte)1); w.Write((byte)0); w.Write((byte)6);
            Floats(0, 0, 0, 1, 0, 0, 0, 1, 0);
            Floats(0, 0, 1, 0, 0, 1, 0, 0, 1);
            Floats(0, 0, 1, 0, 0, 1);
            w.Write(3); w.Write((ushort)0); w.Write((ushort)1); w.Write((ushort)2);
            w.Write(0f); w.Write(0f); w.Write(1f); w.Write(0f); w.Write(0f); w.Write(0f);
            var clips = GrandpaPose.Needed.Where(c => c != without).ToArray();
            w.Write((byte)clips.Length);
            for (int c = 0; c < clips.Length; c++)
            {
                Word(clips[c]); w.Write(2f); w.Write((ushort)21);
                w.Write(21 * joints.Length * 4);
                for (int f = 0; f < 21; f++)
                    for (int i = 0; i < joints.Length; i++)
                    {
                        // Every motion turns the hand its own way.
                        var q = Quaternion.CreateFromAxisAngle(Vector3.UnitX, i == 13 ? .1f * c + .02f * f : 0);
                        w.Write((short)(q.X * 32767)); w.Write((short)(q.Y * 32767)); w.Write((short)(q.Z * 32767)); w.Write((short)(q.W * 32767));
                    }
                Floats(Enumerable.Range(0, 63).Select(i => i % 3 == 1 ? 0f : 0).ToArray());
            }
            w.Write((byte)1); w.Write(picture); w.Write(new byte[16 * 16 * 3]);
            spoil?.Invoke(w);
        }
        var data = raw.ToArray();
        var file = new MemoryStream();
        file.Write(BitConverter.GetBytes(0x315a5047)); file.Write(BitConverter.GetBytes(data.Length));
        using (var z = new DeflateStream(file, CompressionLevel.Fastest, true)) z.Write(data, 0, data.Length - cut);
        return file.ToArray();
    }

    static void Refuse(string what, byte[] file)
    {
        try { GrandpaFigure.Read(new MemoryStream(file)); }
        catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { return; }
        throw new Exception("Grandpa file accepted: " + what);
    }

    public static void Run()
    {
        var figure = GrandpaFigure.Read(new MemoryStream(Make()));
        if (figure.Names.Length != 22 || figure.Points.Length != 3 || figure.Parts.Length != 1 || figure.Clips.Length != 8 || figure.Pictures[0].Size != 16)
            throw new Exception("Grandpa file read wrong");
        Refuse("cut short", Make(cut: 200));
        Refuse("weights", Make(weight: .4f));
        Refuse("no number", Make(weight: float.NaN));
        Refuse("faces", Make(face: 9));
        Refuse("a motion missing", Make(without: "walk"));
        Refuse("picture size", Make(picture: 17));
        Refuse("empty", Array.Empty<byte>());
        var huge = Make(); BitConverter.GetBytes(int.MaxValue).CopyTo(huge, 4); Refuse("huge", huge);
        for (int i = 8; i < 400; i += 3) { var bad = Make(); bad[i % bad.Length] ^= 0x55; try { GrandpaFigure.Read(new MemoryStream(bad)); } catch (Exception e) when (e is InvalidDataException or EndOfStreamException) { } }
        Console.WriteLine("PASS Grandpa's figure is read and a damaged file is refused");
        Pose(figure);

        if (!GrandpaFigure.Present()) throw new Exception("His figures are not in the build");
        for (var look = GrandpaLook.Normal; look <= GrandpaLook.Nightmare; look++)
        {
            using var file = GrandpaFigure.Open(GrandpaFigure.File(look));
            var real = GrandpaFigure.Read(file);
            var pair = real.Glasses(GrandpaPose.Nose);
            // The menu takes them from Halloween. At Christmas the same place holds his cap.
            if (look != GrandpaLook.Christmas && pair.Part != null != (look == GrandpaLook.Halloween)) throw new Exception("Sunglasses in " + look);
            if (look == GrandpaLook.Halloween && (pair.Part.Points.Any(p => Math.Abs(p.X) > .3f || Math.Abs(p.Y) > .15f || p.Z is > .05f or < -.45f) || pair.Picture.Rgb.Length != pair.Picture.Size * pair.Picture.Size * 3))
                throw new Exception("Sunglasses off the nose");
            Pose(real);
            // The four of them have the same body.
            if (look == GrandpaLook.Normal) { GrandpaShowTests.Butt(real); GrandpaShowTests.Apart(real); }
            Fingers(real, look);
            Grip(real, look);
        }
        for (var line = GrandpaLine.See1; line <= GrandpaLine.Snore4; line++)
        {
            using var voice = GrandpaFigure.Open(line.ToString().ToLowerInvariant() + ".wav");
            if (voice == null) throw new Exception("He has no voice for " + line);
            EncounterAudio.Read(voice);
        }
        Console.WriteLine("PASS Grandpa's four figures and every line of his voice are in the build");
    }

    // A hand that closes brings the finger ends to the thumb's side of the palm, never to the back of it.
    static void Fingers(GrandpaFigure figure, GrandpaLook look)
    {
        foreach (float seat in new[] { 1f, 0 })
            foreach (var chore in new[] { GrandpaChore.PutOn, GrandpaChore.TakeOff })
            {
                var pose = new GrandpaPose(figure) { Seat = seat, Chore = chore };
                for (float age = 0; age < GrandpaPose.Lasts(chore); age += .05f)
                {
                    pose.ChoreAge = age;
                    pose.Step(GrandpaMotion.Roam, age, 0, 0, 0, .05f);
                    int wrist = figure.Joint("hand.L");
                    var (at, turn) = pose.Joint(wrist);
                    var back = Quaternion.Concatenate(Quaternion.Conjugate(turn), figure.Turns[wrist]);
                    foreach (string name in new[] { "pek", "mid" })
                    {
                        int first = figure.Joint(name + "1.L"), second = figure.Joint(name + "2.L");
                        var now = Vector3.Transform(pose.Joint(second).Place - pose.Joint(first).Place, back);
                        var rest = figure.Places[second] - figure.Places[first];
                        // At rest the left hand hangs beside him with the palm to his leg.
                        if (now.X < rest.X - .004f) throw new Exception($"{look}: {name} opens outward in {chore} at {age:0.00}: {now.X:0.000} from {rest.X:0.000}");
                    }
                }
            }
    }

    // The frame is between the first finger and the thumb, when they go on and when they come off.
    static void Grip(GrandpaFigure figure, GrandpaLook look)
    {
        int first = figure.Joint("pek2.L"), thumb = figure.Joint("thumb2.L");
        foreach (float seat in new[] { 1f, 0 })
            foreach (var (chore, at) in new[] { (GrandpaChore.PutOn, 2.4f), (GrandpaChore.PutOn, 3.05f), (GrandpaChore.PutOn, GrandpaPose.Seated), (GrandpaChore.TakeOff, GrandpaPose.Lifted), (GrandpaChore.TakeOff, 1.35f) })
            {
                var pose = new GrandpaPose(figure) { Seat = seat, Chore = chore };
                for (float age = 0; age < at + .001f; age += 1 / 60f)
                {
                    pose.ChoreAge = age;
                    pose.Step(GrandpaMotion.Roam, age, 0, 0, 0, 1 / 60f);
                }
                pose.ChoreAge = at;
                pose.Step(GrandpaMotion.Roam, at, 0, 0, 0, 0);
                var (place, turn) = pose.Glasses(false);
                var corner = place + Vector3.Transform(GrandpaPose.Corner, turn);
                float Away(int joint)
                {
                    var (p, q) = pose.Joint(joint);
                    float near = 9;
                    for (int i = 0; i < figure.Points.Length; i++)
                        if (figure.Bones[i * 4] == joint) near = Math.Min(near, Vector3.Distance(corner, p + Vector3.Transform(figure.Points[i] - figure.Places[joint], Quaternion.Concatenate(Quaternion.Conjugate(figure.Turns[joint]), q))));
                    return near;
                }
                if (Away(first) > .085f || Away(thumb) > .085f) throw new Exception($"{look}: the glasses are not in his fingers in {chore} at {at}: {Away(first):0.000} {Away(thumb):0.000}");
            }
    }

    // The feet stay where they stand, the weight goes from side to side and nothing moves in jerks.
    static void Walks(GrandpaFigure figure)
    {
        const float dt = 1 / 60f;
        int[] feet = { figure.Joint("foot.L"), figure.Joint("foot.R.001") };
        int head = figure.Joint("granpaHead"), hand = figure.Joint("hand.L"), hips = figure.Joint("Spine1"), knee = figure.Joint("lowLeg.L");
        foreach (float speed in new[] { 1.5f, 2, 3.5f, 5, 7.8f })
        {
            var pose = new GrandpaPose(figure);
            for (int i = 0; i < 120; i++) pose.Step(GrandpaMotion.Roam, i * dt, speed, 0, 0, dt);
            float slid = 0, low = 9, rise = 0, left = 9, right = -9;
            int planted = 0;
            var old = new Vector3[2];
            var trail = new System.Collections.Generic.List<Vector3[]>();
            for (int i = 0; i < 240; i++)
            {
                float before = pose.Phase;
                pose.Step(GrandpaMotion.Roam, 2 + i * dt, speed, 0, 0, dt);
                for (int s = 0; s < 2; s++)
                {
                    var at = pose.Joint(feet[s]).Place;
                    low = MathF.Min(low, at.Y);
                    rise = MathF.Max(rise, at.Y);
                    // The sole is flat on the floor in the middle of its time there.
                    float round = (pose.Phase + .75f + s * .5f) % 1;
                    if (i > 0 && round > .13f && round < .22f)
                    {
                        planted++;
                        slid = MathF.Max(slid, MathF.Abs((at.Z - old[s].Z) / dt + speed));
                    }
                    old[s] = at;
                }
                float x = pose.Joint(hips).Place.X;
                left = MathF.Min(left, x);
                right = MathF.Max(right, x);
                trail.Add(new[] { pose.Joint(head).Place, pose.Joint(hand).Place, pose.Joint(knee).Place });
            }
            if (planted < 10 || slid > .12f + speed * .02f) throw new Exception($"Grandpa's feet slide {slid:0.00} at {speed}, {planted}");
            if (low < .36f || rise < .5f) throw new Exception($"Grandpa's feet at {speed}: {low:0.00} {rise:0.00}");
            if (right - left < .08f || right - left > .35f) throw new Exception($"Grandpa's weight stays put at {speed}: {right - left:0.00}");
            // How fast the pace of a joint changes, in units a second for every second.
            float[] most = { 40, 90, 230 };
            for (int j = 0; j < 3; j++)
                for (int i = 2; i < trail.Count; i++)
                {
                    float jerk = (trail[i][j] - 2 * trail[i - 1][j] + trail[i - 2][j]).Length() / (dt * dt);
                    if (jerk > most[j] * (.6f + speed / 5)) throw new Exception($"Grandpa's joint {j} jerks {jerk:0} at {speed}");
                }
        }

        // Standing he breathes and shifts his weight, and his feet do not move.
        {
            var pose = new GrandpaPose(figure);
            for (int i = 0; i < 60; i++) pose.Step(GrandpaMotion.Roam, i * dt, 0, 0, 0, dt);
            Vector3 stood = pose.Joint(feet[0]).Place, low = pose.Joint(head).Place, high = low;
            for (int i = 0; i < 900; i++)
            {
                pose.Step(GrandpaMotion.Roam, 1 + i * dt, 0, 0, 0, dt);
                if (Vector3.Distance(pose.Joint(feet[0]).Place, stood) > .02f) throw new Exception("Grandpa's feet wander while he stands");
                low = Vector3.Min(low, pose.Joint(head).Place);
                high = Vector3.Max(high, pose.Joint(head).Place);
            }
            if ((high - low).X < .06f) throw new Exception("Grandpa stands like a statue " + (high - low));
            // Turning on the spot he lifts his feet.
            float up = 0;
            for (int i = 0; i < 120; i++) { pose.Step(GrandpaMotion.Roam, 0, 0, 0, 0, dt, 120); up = MathF.Max(up, pose.Joint(feet[0]).Place.Y - stood.Y); }
            if (up < .05f) throw new Exception("Grandpa turns like a post " + up);
        }

        // He reaches the floor with the free hand.
        foreach (bool laden in new[] { false, true })
        {
            var pose = new GrandpaPose(figure) { Held = laden ? GrandpaHand.Rifle : GrandpaHand.Empty };
            for (int i = 0; i < 60; i++) pose.Step(GrandpaMotion.Roam, i * dt, 0, 0, 0, dt);
            for (float t = 0; t < GrandpaMind.Taking; t += dt) pose.Step(GrandpaMotion.Take, t, 0, 0, 0, dt);
            float reach = pose.Joint(figure.Joint(laden ? "hand.L" : "hand.R.001")).Place.Y;
            if (reach > .95f) throw new Exception($"Grandpa's hand stays {reach:0.00} above the floor");
        }
    }

    // He runs up and hits out over his last steps: his feet carry him there, and nothing of him jumps.
    static void StepsIn(GrandpaFigure figure)
    {
        const float dt = 1 / 60f;
        int[] feet = { figure.Joint("foot.L"), figure.Joint("foot.R") };
        if (feet[0] < 0 || feet[1] < 0) feet = Enumerable.Range(0, figure.Names.Length).Where(i => figure.Names[i].StartsWith("foot", StringComparison.Ordinal)).Take(2).ToArray();
        foreach (var held in new[] { GrandpaHand.Rifle, GrandpaHand.Bar, GrandpaHand.Empty })
            foreach (float chase in new[] { 2.3f, 3.5f, 7.8f })
                for (int start = 0; start < 6; start++)
                {
                    var pose = new GrandpaPose(figure) { Held = held };
                    float gap = GrandpaMind.StrikeFrom(held), slid = 0, walked = 0, after = 0;
                    for (int i = 0; i < 90 + start * 7; i++) pose.Step(GrandpaMotion.Chase, i * dt, chase, 0, 0, dt);
                    var before = feet.Select(f => pose.Joint(f).Place).ToArray();
                    for (float age = 0; age < GrandpaMind.Swing + 1.6f; age += dt)
                    {
                        float speed = age < GrandpaPose.Blow ? GrandpaMind.StepIn(held, gap, age) : 0;
                        gap -= speed * dt;
                        walked += speed * dt;
                        bool swings = age < GrandpaMind.Swing;
                        pose.Step(swings ? GrandpaMotion.Strike : GrandpaMotion.Roam, swings ? age : age - GrandpaMind.Swing, speed, 0, 0, dt);
                        // The lower foot is the one he stands on. Over the floor it does not move.
                        var now = feet.Select(f => pose.Joint(f).Place).ToArray();
                        int on = now[0].Y < now[1].Y ? 0 : 1;
                        slid += MathF.Abs(now[on].Z - before[on].Z + speed * dt);
                        // Once he stands in it a foot turns, or it is lifted and set down. It is not dragged about.
                        for (int f = 0; f < 2; f++)
                            if (age > GrandpaPose.Blow && now[f].Y < figure.Places[feet[f]].Y + .05f && before[f].Y < figure.Places[feet[f]].Y + .05f)
                                after += MathF.Sqrt(MathF.Pow(now[f].X - before[f].X, 2) + MathF.Pow(now[f].Z - before[f].Z, 2));
                        for (int f = 0; f < 2; f++) if (Vector3.Distance(now[f], before[f]) > .45f) throw new Exception($"Grandpa's foot jumps by {Vector3.Distance(now[f], before[f]):0.00} at {age:0.00} from {chase}");
                        before = now;
                    }
                    worst = MathF.Max(worst, slid);
                    turning = MathF.Max(turning, after);
                    if (after > .3f) throw new Exception($"Grandpa drags his feet {after:0.00} after the blow with {held} from {chase}");
                    if (slid > walked + .6f) throw new Exception($"Grandpa slides {slid:0.00} over {walked:0.00} with {held} from {chase}");
                }
        Console.WriteLine($"PASS Grandpa steps in with the blow, his feet slide {worst:0.00} at the most, {turning:0.00} after it");
    }
    // On his knees under a table he strikes with the empty reach of his arm: the hand comes round from the side, is
    // before him when the sound is heard, and neither it nor his head leaves the space under the table.
    static void Cuffs(GrandpaFigure figure)
    {
        const float dt = 1 / 60f;
        var pose = new GrandpaPose(figure);
        int hand = figure.Joint("hand.R.001"), head = figure.Joint("granpaHead");
        for (int i = 0; i < 90; i++) pose.Step(GrandpaMotion.Crawl, 0, 0, 0, 0, dt);
        Vector3 rest = pose.Joint(hand).Place, before = rest;
        float roof = pose.Joint(head).Place.Y, side = 0, top = 0, low = 9, jump = 0, met = 9, ahead = 0;
        for (float t = 0; t < 2.2f; t += dt)
        {
            pose.Step(GrandpaMotion.Crawl, GrandpaPose.Cuffs + t, 0, 0, 0, dt);
            var at = pose.Joint(hand).Place;
            jump = MathF.Max(jump, Vector3.Distance(at, before));
            before = at;
            top = MathF.Max(top, MathF.Max(at.Y, pose.Joint(head).Place.Y));
            low = MathF.Min(low, at.Y);
            if (t < GrandpaPose.Meets - .2f) side = MathF.Max(side, MathF.Abs(at.X));
            if (MathF.Abs(t - GrandpaPose.Meets) < dt) { met = MathF.Min(met, MathF.Abs(at.X)); ahead = MathF.Max(ahead, at.Z - rest.Z); }
        }
        for (int i = 0; i < 60; i++) pose.Step(GrandpaMotion.Crawl, 0, 0, 0, 0, dt);
        float back = Vector3.Distance(pose.Joint(hand).Place, rest);
        if (side < 1 || met > .15f || ahead < 2 || top > roof + .15f || low < .8f || jump > .4f || back > .1f)
            throw new Exception($"Grandpa's blow under a table: side {side:0.00} met {met:0.00} ahead {ahead:0.00} top {top:0.00}/{roof:0.00} low {low:0.00} jump {jump:0.00} back {back:0.00}");
        Console.WriteLine("PASS Grandpa's blow on his knees meets the player when it is heard and stays under the table");
    }

    static float worst, turning;

    static void Pose(GrandpaFigure figure)
    {
        var pose = new GrandpaPose(figure);
        int hand = figure.Joint("hand.R.001"), head = figure.Joint("granpaHead");
        const float dt = 1 / 60f;
        // Every change of what he does, in the middle of any other: no joint may jump.
        var states = new[] { GrandpaMotion.Roam, GrandpaMotion.Chase, GrandpaMotion.Aim, GrandpaMotion.Fire, GrandpaMotion.Search, GrandpaMotion.Strike, GrandpaMotion.Bed, GrandpaMotion.Dazed, GrandpaMotion.Hurt, GrandpaMotion.Roam };
        Vector3 before = default;
        for (int s = 0; s < states.Length; s++)
            for (float age = 0; age < .9f; age += dt)
            {
                float speed = states[s] == GrandpaMotion.Chase ? 5 : states[s] == GrandpaMotion.Roam ? 2 : 0;
                pose.Step(states[s], age, speed, 0, 0, dt);
                foreach (var q in pose.Turns) if (!(MathF.Abs(q.Length() - 1) < .001f)) throw new Exception("Grandpa's joints");
                var at = pose.Joint(hand).Place;
                if (!(at.Length() < 9)) throw new Exception("Grandpa's hand is lost");
                if ((s > 0 || age > 0) && Vector3.Distance(at, before) > .62f) throw new Exception($"Grandpa jumps by {Vector3.Distance(at, before):0.00} into {states[s]} at {age:0.00}");
                before = at;
            }
        // His head turns to the side somebody stands on, and never right round.
        Vector3 Nose(float yaw, float pitch)
        {
            for (int i = 0; i < 60; i++) pose.Step(GrandpaMotion.Roam, 0, 0, yaw, pitch, dt);
            var rest = Quaternion.Conjugate(figure.Turns[head]);
            return Vector3.Transform(Vector3.UnitZ, Quaternion.Concatenate(rest, pose.Joint(head).Turn));
        }
        var ahead = Nose(0, 0); var right = Nose(60, 0); var far = Nose(179, 0); var down = Nose(0, 30);
        if (!(right.X > ahead.X + .5f) || !(far.Z > 0) || !(down.Y < ahead.Y - .2f)) throw new Exception($"Grandpa looks {ahead} {right} {far} {down}");
        // One round of the walk covers one stride at any speed.
        float start = pose.Phase, rounds = 0, last = start;
        for (int i = 0; i < 600; i++) { pose.Step(GrandpaMotion.Chase, i * dt, 4.2f, 0, 0, dt); rounds += (pose.Phase - last + 1) % 1; last = pose.Phase; }
        if (MathF.Abs(rounds - 10 * 4.2f / GrandpaPose.StrideAt(4.2f)) > .2f) throw new Exception("Grandpa's stride " + rounds);
        Walks(figure);
        StepsIn(figure);
        Cuffs(figure);
        Console.WriteLine("PASS Grandpa's motions follow each other without a jump");
        Glasses(figure, true);
        Glasses(figure, false);
        GrandpaShowTests.Figure(figure);
        Console.WriteLine("PASS Grandpa puts his glasses on and away again without a jump");
    }
}
