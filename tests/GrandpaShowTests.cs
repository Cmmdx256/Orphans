using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Orphans;

static class GrandpaShowTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    // No files needed.
    internal static void Run()
    {
        foreach (bool lost in new[] { true, false })
        {
            var firsts = new HashSet<GrandpaShow.Act>();
            var all = new HashSet<GrandpaShow.Act>();
            for (int seed = 0; seed < 60; seed++)
            {
                var show = new GrandpaShow(new Random(seed), lost);
                var done = new List<GrandpaShow.Act>();
                var was = show.Now;
                bool worn = show.Worn;
                float since = 0;
                for (float t = 0; t < 60; t += .02f)
                {
                    var line = show.Step(.02f);
                    since += .02f;
                    Check(show.Motion == GrandpaMotion.Roam, "Raises his rifle when the game is over");
                    if (line != GrandpaLine.None) Check(show.Now is GrandpaShow.Act.Laugh or GrandpaShow.Act.Throat, "Laughs at the wrong time");
                    Check(MathF.Abs(show.Side) < 45 && MathF.Abs(show.Down) < 20, "Looks away");
                    if (show.Now == was) { Check(since < 7, "Stands there for ever in " + was); continue; }
                    if (show.Now != GrandpaShow.Act.Rest)
                    {
                        Check(done.Count == 0 || done[^1] != show.Now, "The same thing twice: " + show.Now);
                        done.Add(show.Now);
                        if (show.Now == GrandpaShow.Act.PutOn) Check(!worn, "Puts on what he wears");
                        if (show.Now == GrandpaShow.Act.TakeOff) Check(worn, "Takes off what he does not wear");
                    }
                    if (was == GrandpaShow.Act.PutOn) worn = true;
                    if (was == GrandpaShow.Act.TakeOff) worn = false;
                    Check(show.Worn == worn, "Lost his glasses");
                    was = show.Now;
                    since = 0;
                }
                Check(done.Count >= 10, "Only " + done.Count + " things in a minute");
                firsts.Add(done[0]);
                all.UnionWith(done);
            }
            Check(firsts.Count >= 6, "Always begins the same way");
            Check(all.Count >= 9, "Never does everything: " + all.Count);
            Check(all.Contains(GrandpaShow.Act.Laugh) == lost, "Laughs at the wrong ending");
        }
        Console.WriteLine("PASS grandpa's show at the end of a game");
    }

    // With his figure: standing, every gesture brings the hand where it belongs, without a jump.
    internal static void Figure(GrandpaFigure figure)
    {
        int hand = figure.Joint("hand.L"), head = figure.Joint("granpaHead"), rifle = figure.Joint("hand.R.001");
        foreach (var chore in Enum.GetValues<GrandpaChore>())
        {
            if (chore == GrandpaChore.None) continue;
            var pose = new GrandpaPose(figure);
            if (chore is GrandpaChore.Rest or GrandpaChore.Stamp) pose.Held = GrandpaHand.Rifle;
            for (int i = 0; i < 90; i++) pose.Step(GrandpaMotion.Roam, i / 60f, 0, 0, 0, 1 / 60f);
            var was = pose.Joint(hand).Place;
            var hung = pose.Joint(rifle).Turn;
            float top = float.MinValue, high = float.MinValue, lasts = GrandpaPose.Lasts(chore);
            Check(lasts is > 1 and < 6, "Length of " + chore);
            for (float age = 0; age < lasts + 1; age += 1 / 60f)
            {
                pose.Chore = age < lasts ? chore : GrandpaChore.None;
                pose.ChoreAge = age;
                pose.Step(GrandpaMotion.Roam, age, 0, 0, 0, 1 / 60f);
                var now = pose.Joint(hand).Place;
                Check(float.IsFinite(now.X + now.Y + now.Z), "Hand nowhere");
                Check(Vector3.Distance(now, was) < .3f, $"Hand jumps {Vector3.Distance(now, was)} in {chore} at {age}");
                was = now;
                top = MathF.Max(top, now.Y);
                high = MathF.Max(high, 2 * MathF.Acos(Math.Min(1, MathF.Abs(Quaternion.Dot(pose.Joint(rifle).Turn, hung)))));
            }
            // In his pocket it does nothing: there it is the rifle that goes up.
            Check(chore is GrandpaChore.Rest or GrandpaChore.Stamp ? high > 1.2f : top > figure.Places[head].Y - 1.3f, $"The hand stays down in {chore}: {top} {high} of {figure.Places[head].Y}");
        }
    }

    // At the foot of the cellar stairs the butt of the rifle comes down on whoever lies there, right before their eyes.
    internal static void Butt(GrandpaFigure figure)
    {
        int hand = figure.Joint("hand.R.001"), other = figure.Joint("hand.L"), head = figure.Joint("granpaHead");
        var rifle = figure.Parts.Where(p => p.Kind == GrandpaFigure.Rifle).SelectMany(p => p.Points).ToArray();
        var eye = new Vector3(-5.6f, 8.15f, -7.7f);
        foreach (int rate in new[] { 25, 60, 144 })
        {
            var play = new EndingPlay(EndingAct.Stairs);
            var pose = new GrandpaPose(figure) { Held = GrandpaHand.Rifle };
            float dt = 1f / rate, least = float.MaxValue, before = float.MaxValue, met = float.MaxValue, raised = 0;
            var face = play.Place + new Vector3(0, 4.2f, 0);
            for (int i = 0; i <= 5.4f * rate; i++)
            {
                float t = i * dt;
                play.Step(t, dt, eye, Quaternion.Identity, face, null);
                (pose.Chore, pose.ChoreAge, pose.Posture, pose.Squat) = (play.Chore, play.ChoreAge, play.Bearing, play.Low);
                pose.Step(GrandpaMotion.Roam, play.Since, play.Speed, 0, 0, dt, play.Turn);
                var facing = Quaternion.CreateFromAxisAngle(Vector3.UnitY, play.Yaw * MathF.PI / 180);
                Vector3 World(Vector3 v) => play.Place + Vector3.Transform(v, facing);
                face = World(pose.Joint(head).Place);
                var (at, turn) = pose.Joint(hand);
                float near = rifle.Min(p => Vector3.Distance(World(at + Vector3.Transform(p, turn)), eye));
                least = MathF.Min(least, near);
                if (t < 4.8f) before = MathF.Min(before, near);
                if (t > 4.5f && t < 4.85f) raised = MathF.Max(raised, MathF.Min(at.Y, pose.Joint(other).Place.Y - .3f));
                if (play.Struck) met = near;
            }
            Check(met < .9f && least is > .15f and < .6f && before > .9f, $"The butt is {met:0.00} from their eyes in the blow at {rate}, {least:0.00} at the nearest, {before:0.00} before it");
            Check(raised > 3.6f, $"He holds the rifle with both hands no higher than {raised:0.00}");
        }
        Console.WriteLine("PASS Grandpa turns his rifle round and the butt comes down right before their eyes");
    }

    // His hands, his forearms and the rifle never go into the rest of him, whatever he does.
    internal static void Apart(GrandpaFigure figure)
    {
        // The game lets go of the shape once it has its mesh. He is put together after that.
        var (points, weights, bones, faces) = (figure.Points, figure.Weights, figure.Bones, figure.Faces);
        (figure.Points, figure.Weights, figure.Bones, figure.Faces) = (null, null, null, null);
        new GrandpaPose(figure) { Held = GrandpaHand.Rifle }.Step(GrandpaMotion.Roam, 0, 0, 0, 0, 1 / 60f);
        (figure.Points, figure.Weights, figure.Bones, figure.Faces) = (points, weights, bones, faces);
        int[] owner = new int[figure.Points.Length];
        for (int i = 0; i < owner.Length; i++)
        {
            int most = 0;
            for (int k = 1; k < 4; k++) if (figure.Weights[i * 4 + k] > figure.Weights[i * 4 + most]) most = k;
            owner[i] = figure.Bones[i * 4 + most];
        }
        bool Under(int joint, string top) { for (; joint >= 0; joint = figure.Parents[joint]) if (figure.Names[joint].StartsWith(top)) return true; return false; }
        var moves = Enumerable.Range(0, owner.Length).Where(i => Under(owner[i], "lowArm")).ToArray();
        var still = new List<int>();
        for (int i = 0; i < figure.Faces.Length; i += 3) if (!Enumerable.Range(0, 3).Any(k => Under(owner[figure.Faces[i + k]], "upArm"))) still.Add(i);
        var rifle = figure.Parts.Where(p => p.Kind == GrandpaFigure.Rifle).SelectMany(p => p.Points.Where((_, i) => i % 5 == 0)).ToArray();
        int carrier = figure.Joint("hand.R.001");
        var tasks = Enum.GetValues<GrandpaChore>().SelectMany(c => new[] { (c, 0f, GrandpaMotion.Roam), (c, 1f, GrandpaMotion.Roam) })
            .Concat(new[] { GrandpaMotion.Chase, GrandpaMotion.Search, GrandpaMotion.Aim, GrandpaMotion.Strike }.Select(m => (GrandpaChore.None, 0f, m)))
            // On the stairs of the main menu: a minute and a half of whatever he does there. Narrow says which one.
            .Concat(Enumerable.Range(1, 4).Select(seed => (GrandpaChore.None, -(float)seed, GrandpaMotion.Roam))).ToArray();
        var wrong = new System.Collections.Concurrent.ConcurrentQueue<string>();
        System.Threading.Tasks.Parallel.ForEach(tasks, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 3 }, task =>
        {
            var (chore, narrow, motion) = task;
            var perch = narrow < 0 ? new GrandpaPerch(new Random((int)-narrow)) : null;
            var pose = new GrandpaPose(figure) { Held = GrandpaHand.Rifle, Narrow = Math.Max(0, narrow), Seat = perch != null ? .56f : 0 };
            var place = new Vector3[figure.Points.Length];
            var turn = new (Vector3 At, Quaternion Turn)[figure.Names.Length];
            for (int i = 0; i < 90; i++) pose.Step(GrandpaMotion.Roam, i / 60f, 0, 0, 0, 1 / 60f);
            int step = 0;
            float speed = motion == GrandpaMotion.Chase ? 3.8f : 0;
            for (float age = 0; age < (perch != null ? 90 : Math.Max(motion == GrandpaMotion.Roam ? 1 : 2.6f, GrandpaPose.Lasts(chore)) + .4f); age += 1 / 60f, step++)
            {
                pose.Chore = age <= GrandpaPose.Lasts(chore) ? chore : GrandpaChore.None;
                pose.ChoreAge = age;
                // He aims for a second, then he shoots.
                bool fires = motion == GrandpaMotion.Aim && age > 1;
                if (perch != null)
                {
                    perch.Step(1 / 60f, (-32, 2), (80, -8));
                    (pose.Chore, pose.ChoreAge, pose.Posture) = (perch.Chore, perch.Age, perch.Bearing);
                    var (side, down) = GrandpaPose.Gaze(perch.Chore, perch.Age, perch.Side, perch.Down);
                    pose.Step(GrandpaMotion.Roam, perch.Age, 0, side, down, 1 / 60f);
                    // The pocket lies on his thigh, and the hand belongs in there.
                    bool pocket = perch.Chore == GrandpaChore.PutOn && perch.Age is > .5f and < 1.6f || perch.Chore == GrandpaChore.TakeOff && perch.Age is > 1.8f and < 3.15f;
                    if (step % 24 != 0 || pocket) continue;
                }
                else pose.Step(fires ? GrandpaMotion.Fire : motion, fires ? age - 1 : age, speed, 0, 0, 1 / 60f);
                if (step % 6 != 0) continue;
                for (int i = 0; i < turn.Length; i++) { var (at, t) = pose.Joint(i); turn[i] = (at, Quaternion.Concatenate(Quaternion.Conjugate(figure.Turns[i]), t)); }
                for (int i = 0; i < place.Length; i++)
                {
                    Vector3 sum = default;
                    for (int k = 0; k < 4; k++) if (figure.Weights[i * 4 + k] is > 0 and var w) { int b = figure.Bones[i * 4 + k]; sum += w * (turn[b].At + Vector3.Transform(figure.Points[i] - figure.Places[b], turn[b].Turn)); }
                    place[i] = sum;
                }
                foreach (int i in moves) Test(place[i], figure.Names[owner[i]]);
                var (hand, facing) = pose.Joint(carrier);
                foreach (var p in rifle) Test(hand + Vector3.Transform(p, facing), "rifle");
                void Test(Vector3 at, string what)
                {
                    // Deeper than .06 inside him: seen from there he is all round, also that far away to every side.
                    foreach (var way in new[] { Vector3.Zero, new Vector3(.06f, 0, 0), new Vector3(-.06f, 0, 0), new Vector3(0, .06f, 0), new Vector3(0, -.06f, 0), new Vector3(0, 0, .06f), new Vector3(0, 0, -.06f) })
                        if (!Inside(at + way)) return;
                    wrong.Enqueue($"{what} goes through him in {(perch != null ? "the menu " + perch.Now : motion)} {pose.Chore} at {age:0.00} {pose.Posture} at {at:0.00}, narrow {narrow}");
                }
                bool Inside(Vector3 at)
                {
                    int hits = 0;
                    foreach (int i in still) if (Hit(at, new Vector3(.04f, .07f, 1), place[figure.Faces[i]], place[figure.Faces[i + 1]], place[figure.Faces[i + 2]])) hits++;
                    return (hits & 1) == 1;
                }
            }
        });
        if (!wrong.IsEmpty) throw new Exception(string.Join("\n", wrong.Distinct().OrderBy(w => w).Take(40)));
        Console.WriteLine("PASS Grandpa's hands and his rifle never go through him");
    }

    static bool Hit(Vector3 from, Vector3 way, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 e = b - a, g = c - a, h = Vector3.Cross(way, g);
        float k = Vector3.Dot(e, h);
        if (MathF.Abs(k) < 1e-9f) return false;
        var s = from - a;
        float u = Vector3.Dot(s, h) / k;
        if (u is < 0 or > 1) return false;
        var q = Vector3.Cross(s, e);
        float v = Vector3.Dot(way, q) / k;
        return v >= 0 && u + v <= 1 && Vector3.Dot(g, q) / k > 1e-6f;
    }
}
