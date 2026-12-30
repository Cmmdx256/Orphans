using System;
using System.Linq;
using Orphans;

static class OpeningTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception("Opening: " + what); }

    internal static void Run()
    {
        // In order, and with enough time to read both names.
        float[] times = { OpeningInk.Bead, OpeningInk.Fall, OpeningInk.Hit, OpeningInk.Settle, OpeningInk.Write, OpeningInk.Swoosh, OpeningInk.Heavy, OpeningInk.Written, OpeningInk.Leave, OpeningInk.Left, OpeningInk.Eyes, OpeningInk.Shut, OpeningInk.Dark };
        for (int i = 1; i < times.Length; i++) Check(times[i] > times[i - 1], "out of order at " + i);
        Check(OpeningInk.Settled < OpeningInk.Written && OpeningInk.Leave - OpeningInk.Written >= 3, "the names are gone too soon");
        // The game loads the menu fifteen and a half seconds after its start.
        Check(OpeningInk.Dark < 15.5f, "still running when the menu comes");
        Check(OpeningInk.X >= 0 && OpeningInk.Y >= 0 && OpeningInk.X + OpeningInk.W <= 1280 && OpeningInk.Y + OpeningInk.H <= 720, "outside the picture");
        Console.WriteLine("PASS the opening keeps its times and both names stand for three seconds");

        foreach (float scale in new[] { 1f, 1.5f, 2f })
        {
            var ink = new OpeningInk(scale);
            int w = ink.Columns, h = ink.Rows;
            int Painted() => Enumerable.Range(0, w * h).Count(i => ink.Pixels[i * 4 + 3] > 128);
            ink.Paint(OpeningInk.Write - .1f);
            Check(Painted() == 0, "written before its time");
            int last = 0;
            for (float t = OpeningInk.Write + .15f; t < OpeningInk.Leave; t += .15f)
            {
                ink.Paint(t);
                int now = Painted();
                Check(now >= last, "blood goes back");
                last = now;
            }
            Check(last > w * h / 40 && last < w * h / 4, "too little or too much of it: " + last);
            for (int x = 0; x < w; x++) Check(ink.Pixels[x * 4 + 3] == 0 && ink.Pixels[((h - 1) * w + x) * 4 + 3] == 0, "cut off above or below");
            for (int y = 0; y < h; y++) Check(ink.Pixels[y * w * 4 + 3] == 0 && ink.Pixels[(y * w + w - 1) * 4 + 3] == 0, "cut off at the side");
            // Both ends of the line are there: the M under the D and the 6 at the far right.
            bool At(float from, float to) => Enumerable.Range((int)((from - OpeningInk.X) * scale), (int)((to - from) * scale)).Any(x => Enumerable.Range(0, h).Any(y => ink.Pixels[(y * w + x) * 4 + 3] > 200));
            Check(At(215, 260) && At(1020, 1065), "a letter is missing at an end");
            Check(Enumerable.Range(0, w * h).All(i => ink.Pixels[i * 4] > 200), "a dark edge round the letters");
        }
        Console.WriteLine("PASS the line under the title is written whole, in blood that only runs down");

        float before = 9;
        for (float t = OpeningInk.Bead; t < OpeningInk.Hit; t += .01f)
        {
            var drop = OpeningInk.Drop(t);
            Check(drop is { Size: > 0 and <= 1.01f, Long: > .9f and < 2.6f }, "a strange drop");
            Check(drop.Value.Up <= before + .001f && before - drop.Value.Up < .06f || before > 2, "the drop jumps");
            before = drop.Value.Up;
        }
        Check(before < .06f && OpeningInk.Drop(OpeningInk.Hit) == null, "the drop does not land");
        Check(MathF.Abs(OpeningInk.Ring(OpeningInk.Hit)) < .001f && OpeningInk.Ring(OpeningInk.Hit + OpeningInk.Burst) == 1, "the ring does not open");
        Check(MathF.Abs(OpeningInk.Ease(5, 9, 0, OpeningInk.Settle) - 5) < .001f && MathF.Abs(OpeningInk.Ease(5, 9, -30, OpeningInk.Settled) - 9) < .001f, "the title does not come to rest");
        for (float t = OpeningInk.Settled; t < OpeningInk.Leave; t += .005f) Check(OpeningInk.Bulb(t) is > .25f and <= 1, "the light is out too soon");
        Check(OpeningInk.Bulb(OpeningInk.Left) < .01f && OpeningInk.Rings(OpeningInk.Eyes) > .9f && OpeningInk.Rings(OpeningInk.Dark) < .01f && OpeningInk.Look(OpeningInk.Dark).Open < .01f, "something is left in the dark");
        Check(OpeningInk.DropPicture().Length == OpeningInk.DropW * OpeningInk.DropH * 4 && OpeningInk.EyePicture().Length == OpeningInk.EyeW * OpeningInk.EyeH * 4 && OpeningInk.SpeckPicture().Length == OpeningInk.Speck * OpeningInk.Speck * 4, "a picture has the wrong size");
        Console.WriteLine("PASS a drop falls, the ring opens where it lands, and in the end it is dark");

        // The recording was made to the times of the picture. Whoever moves one of them has to make it again.
        using var file = typeof(OpeningTests).Assembly.GetManifestResourceStream(OpeningInk.Sound);
        var (sound, hz) = EncounterAudio.Read(file);
        Check(hz == 48000 && MathF.Abs(sound.Length / (float)hz - OpeningInk.Dark) < .001f, "the sound does not last as long as the picture");
        Span<float> Part(float from, float to) => sound.AsSpan((int)(from * hz), (int)((to - from) * hz));
        float Loud(float from, float to) { float most = 0; foreach (float v in Part(from, to)) most = Math.Max(most, MathF.Abs(v)); return most; }
        float Even(float from, float to) { double all = 0; var part = Part(from, to); foreach (float v in part) all += v * v; return (float)Math.Sqrt(all / part.Length); }
        Check(Loud(0, OpeningInk.Bead) == 0 && Loud(OpeningInk.Fall, OpeningInk.Hit - .01f) < .2f, "the drop is loud before it lands");
        Check(Loud(OpeningInk.Hit, OpeningInk.Hit + .02f) > .5f && Even(OpeningInk.Hit, OpeningInk.Hit + .1f) > 6 * Even(OpeningInk.Hit - .1f, OpeningInk.Hit), "it does not burst where it lands");
        Check(Loud(OpeningInk.Write - .4f, OpeningInk.Write - .28f) > .2f && Loud(OpeningInk.Written + .3f, OpeningInk.Written + .5f) > .15f, "no pen is made ready or put away");
        Check(Even(OpeningInk.Write, OpeningInk.Written) > 5 * Even(OpeningInk.Write - .2f, OpeningInk.Write - .01f) && Even(OpeningInk.Write + .1f, OpeningInk.Written) is > .04f and < .2f, "the pen is not heard while it writes");
        Check(Loud(OpeningInk.Eyes, OpeningInk.Dark - .01f) == 0 && Loud(OpeningInk.Leave, OpeningInk.Leave + .1f) > .03f, "something is heard beside the laugh");
        // Stroke by stroke: it scratches while the nib is on the wall, and less where it is lifted.
        var line = new OpeningInk(1);
        float down = 0, up = 0;
        int strokes = 0;
        foreach (var stroke in line.Touch.GroupBy(t => t.Stroke))
        {
            float from = stroke.First().When, to = stroke.Last().When, middle = (from + to) / 2;
            down += Even(middle - .008f, middle + .008f);
            up += Even(to + .001f, to + .005f);
            strokes++;
        }
        Check(strokes == 35 && down > 1.5f * up, $"the pen does not keep to the strokes: {down / strokes} {up / strokes}");
        Check(line.Side(1) == 0 && line.Side(OpeningInk.Write) < -.4f && line.Side(OpeningInk.Written) > .4f && line.Side(OpeningInk.Eyes) == 0, "the pen is heard at the wrong side");
        Console.WriteLine($"PASS drop, pen and lamp are heard when they are seen, {strokes} strokes");
    }
}
