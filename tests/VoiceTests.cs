using System;
using System.Collections.Generic;
using System.Linq;
using Orphans;

// Synthetic speech through the whole path: microphone bytes, cleaning, codec, jitter
// buffer and mixer. No device is opened.
internal static class VoiceTests
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }

    internal static void Run()
    {
        Codec();
        Resampling();
        Loudness();
        WordEnds();
        TestToTalk();
        Microphones();
        Formats();
        Response();
        Jitter();
        Drift();
        Mixing();
    }

    // Voiced harmonics shaped by three formants, in syllables with pauses between phrases.
    static float[] Speech(int rate, double seconds, double peak, int seed = 1)
    {
        var random = new Random(seed);
        var samples = new float[(int)(rate * seconds)];
        double phase = 0, most = 0;
        for (int n = 0; n < samples.Length; n++)
        {
            double t = n / (double)rate, pitch = 125 + 25 * Math.Sin(t * 2.1);
            phase += 2 * Math.PI * pitch / rate;
            double value = 0;
            for (int k = 1; k * pitch < Math.Min(rate / 2, 3600); k++)
            {
                double f = k * pitch;
                double shape = Math.Exp(-Math.Pow((f - 550) / 220, 2)) + .6 * Math.Exp(-Math.Pow((f - 1300) / 300, 2)) +
                    .3 * Math.Exp(-Math.Pow((f - 2600) / 400, 2)) + .02;
                value += shape * Math.Sin(k * phase);
            }
            value += (random.NextDouble() - .5) * .05;
            double phrase = t % 2.2;
            double syllable = phrase < 1.6 ? .25 + .75 * Math.Pow(Math.Sin(Math.PI * (phrase % .4) / .4), 2) : 0;
            samples[n] = (float)(value * syllable);
            most = Math.Max(most, Math.Abs(samples[n]));
        }
        for (int n = 0; n < samples.Length; n++) samples[n] = (float)(samples[n] / most * peak);
        return samples;
    }

    static byte[] Pcm(float[] mono, int channels = 1, int bits = 16, bool floating = false, int onChannel = -1)
    {
        int width = bits / 8;
        var data = new byte[mono.Length * channels * width];
        for (int i = 0; i < mono.Length; i++)
        for (int c = 0; c < channels; c++)
        {
            float s = onChannel < 0 || onChannel == c ? Math.Clamp(mono[i], -1, 1) : 0;
            var at = data.AsSpan((i * channels + c) * width);
            if (floating) BitConverter.TryWriteBytes(at, s);
            else if (bits == 8) at[0] = (byte)Math.Clamp((int)MathF.Round(s * 127) + 128, 0, 255);
            else if (bits == 16) BitConverter.TryWriteBytes(at, (short)(s * 32767));
            else if (bits == 24) { int v = (int)(s * 8388607); at[0] = (byte)v; at[1] = (byte)(v >> 8); at[2] = (byte)(v >> 16); }
            else BitConverter.TryWriteBytes(at, (int)(s * 2147483000.0));
        }
        return data;
    }

    // Feeds a device's bytes in 20 ms buffers and returns what a listener decodes.
    static float[] Send(float[] mono, int rate, int channels = 1, int bits = 16, bool floating = false, int onChannel = -1,
        List<byte[]> blocks = null)
    {
        var input = new VoiceInput();
        input.Format(rate, channels, bits, floating);
        input.Start();
        blocks ??= new List<byte[]>();
        var data = Pcm(mono, channels, bits, floating, onChannel);
        int buffer = rate / 50 * channels * (bits / 8);
        for (int at = 0; at < data.Length; at += buffer)
            input.Feed(data.AsSpan(at, Math.Min(buffer, data.Length - at)), blocks.Add);
        input.Finish(blocks.Add);
        return Decode(blocks);
    }

    static float[] Decode(List<byte[]> blocks)
    {
        var output = new List<float>();
        var samples = new short[VoiceCodec.Samples];
        foreach (var block in blocks)
        {
            Check(block.Length == Room.AudioSize && VoiceCodec.Decode(block, samples), "A block cannot be read");
            foreach (var s in samples) output.Add(s / 32768f);
        }
        return output.ToArray();
    }

    static double Db(double rms) => 20 * Math.Log10(Math.Max(rms, 1e-7));
    static double Rms(IEnumerable<float> s) => Math.Sqrt(s.Select(v => (double)v * v).DefaultIfEmpty(0).Average());
    // Loudness of the syllables, without the pauses.
    static double Spoken(float[] s, int from)
    {
        var frames = Enumerable.Range(0, (s.Length - from) / 320).Select(i => Rms(s.Skip(from + i * 320).Take(320))).ToArray();
        double limit = frames.Max() * .2;
        return Math.Sqrt(frames.Where(f => f > limit).Average(f => f * f));
    }

    static double Tone(float[] s, double frequency, int rate, int from, int length)
    {
        double re = 0, im = 0;
        for (int n = 0; n < length; n++)
        {
            double window = .5 - .5 * Math.Cos(2 * Math.PI * n / (length - 1)), a = 2 * Math.PI * frequency * n / rate;
            re += s[from + n] * window * Math.Cos(a);
            im += s[from + n] * window * Math.Sin(a);
        }
        return 4 * Math.Sqrt(re * re + im * im) / length;
    }

    static void Codec()
    {
        var speech = Speech(16000, 3, .5);
        var samples = speech.Select(v => (short)(v * 32767)).ToArray();
        var blocks = new List<byte[]>();
        int value = 0, index = 0;
        for (int i = 0; i < 50; i++)
            blocks.Add(VoiceCodec.Encode(samples.AsSpan(i * VoiceCodec.Samples, VoiceCodec.Samples), ref value, ref index, (byte)i));
        var back = Decode(blocks);
        double noise = 0, signal = 0;
        for (int i = 0; i < back.Length; i++)
        {
            double a = samples[i] / 32768.0;
            signal += a * a;
            noise += (a - back[i]) * (a - back[i]);
        }
        double snr = 10 * Math.Log10(signal / noise);
        Check(snr > 24, $"Codec noise, {snr:F1} dB");
        // A lost block must not spoil the next one.
        var alone = new short[VoiceCodec.Samples];
        Check(VoiceCodec.Decode(blocks[20], alone) && alone.Select(s => s / 32768f).SequenceEqual(
            back.Skip(20 * VoiceCodec.Samples).Take(VoiceCodec.Samples)), "A block depends on the one before");
        var bad = (byte[])blocks[0].Clone();
        bad[2] = 89;
        Check(!VoiceCodec.Decode(bad, alone) && !VoiceCodec.Decode(bad.AsSpan(0, 100), alone), "A broken block was decoded");
        Check(Room.AudioSize == VoiceCodec.Bytes && Room.AudioSize == 484, "Block size on the wire");
        Console.WriteLine($"PASS voice codec, {snr:F1} dB signal to noise at 8 KB per second");
    }

    static void Resampling()
    {
        foreach (var rate in new[] { 8000, 11025, 44100, 48000, 96000 })
        {
            var tone = Enumerable.Range(0, rate).Select(n => .5f * MathF.Sin(2 * MathF.PI * 1000 * n / rate)).ToArray();
            var resampler = new Resampler(rate, 16000);
            var output = new List<float>();
            for (int at = 0; at < tone.Length; at += 441) resampler.Push(tone.AsSpan(at, Math.Min(441, tone.Length - at)), output);
            Check(Math.Abs(output.Count - 16000) < 100, $"Length from {rate}: {output.Count}");
            double level = Tone(output.ToArray(), 1000, 16000, 4000, 8000);
            Check(Math.Abs(Db(level / .5)) < .5, $"Level from {rate}: {Db(level / .5):F2} dB");
        }
        // What the new rate cannot carry must not come back as another tone.
        var high = Enumerable.Range(0, 48000).Select(n => .5f * MathF.Sin(2 * MathF.PI * 11000 * n / 48000f)).ToArray();
        var down = new List<float>();
        new Resampler(48000, 16000).Push(high, down);
        Check(Db(Rms(down.Skip(2000))) < -55, $"Aliasing {Db(Rms(down.Skip(2000))):F1} dB");
        Console.WriteLine("PASS microphone rates from 8 to 96 kHz resample without aliasing");
    }

    static void Loudness()
    {
        var levels = new List<double>();
        foreach (var peak in new[] { .012, .1, .98 })
        {
            // A headset that puts the voice on the right channel only.
            var output = Send(Speech(48000, 9, peak), 48000, channels: 2, onChannel: 1);
            double level = Db(Spoken(output, 16000 * 3)), most = output.Max(MathF.Abs);
            Check(level is > -23 and < -13, $"A microphone peaking at {peak} arrives at {level:F1} dB");
            Check(most < .97, $"Clipping at microphone peak {peak}: {most:F3}");
            levels.Add(level);
        }
        Check(levels.Max() - levels.Min() < 5, "Quiet and loud microphones differ too much");
        // The old path sent the microphone's own level: -44 dB for the quiet one above.
        double before = Db(Spoken(Speech(16000, 9, .012), 16000 * 3));
        Console.WriteLine($"PASS voice level, microphones at {before:F0} to {before + 38:F0} dB arrive at {levels.Min():F1} to {levels.Max():F1} dB without clipping");

        var random = new Random(3);
        var hiss = Enumerable.Range(0, 48000 * 4).Select(_ => (float)(random.NextDouble() - .5) * .006f).ToArray();
        var quiet = Send(hiss, 48000);
        double room = Db(Rms(quiet.Skip(16000)));
        Check(room < -48, $"Room noise alone was raised to {room:F1} dB");
        Console.WriteLine($"PASS room noise stays at {room:F0} dB, no level pumping");
    }

    static void WordEnds()
    {
        const int rate = 16000;
        var random = new Random(5);
        var signal = Speech(rate, 1.5, .3);
        // A soft hissing ending, 24 dB under the vowels, then room noise.
        var all = new List<float>();
        for (int n = 0; n < rate; n++) all.Add((float)(random.NextDouble() - .5) * .0006f);
        all.AddRange(signal);
        int tail = all.Count;
        for (int n = 0; n < rate / 4; n++) all.Add((float)(random.NextDouble() - .5) * .016f);
        for (int n = 0; n < rate; n++) all.Add((float)(random.NextDouble() - .5) * .0006f);
        var output = Send(all.ToArray(), rate);
        // The cleaner looks ahead by 15 ms.
        const int late = 240;
        double spoken = Rms(output.Skip(tail - rate + late).Take(rate - late)) / Rms(all.Skip(tail - rate).Take(rate - late));
        double ending = Rms(output.Skip(tail + late).Take(rate / 4 - late)) / Rms(all.Skip(tail).Take(rate / 4 - late));
        Check(ending > spoken * .7, $"The end of a word was cut: {Db(ending / spoken):F1} dB");
        Console.WriteLine($"PASS word endings keep their level ({Db(ending / spoken):F1} dB)");
    }

    static void Microphones()
    {
        string[] devices = { "Headset", "Headset", "Desk: USB" };
        string Name(int i) => devices[i];
        string Next(string name, int step = 1) => MicChoice.Next(name, step, devices.Length, Name);
        string first = Next(""), second = Next(first), third = Next(second);
        Check(first != second && MicChoice.Label(first) == "Headset" && MicChoice.Label(second) == "Headset" &&
            MicChoice.Find(second, devices.Length, Name) == 1 && MicChoice.Label(third) == devices[2] &&
            Next(third) == "" && Next("", -1) == third && Next(second, -1) == first, "duplicate microphone names");
        Check(Next("Headset") == second && MicChoice.Find(devices[2], devices.Length, Name) == 2 &&
            MicChoice.Find(second, 1, Name) == -1, "legacy or missing microphone");
        devices[1] = "Different";
        Check(MicChoice.Find(second, devices.Length, Name) == -1, "reassigned device id");
        Console.WriteLine("PASS microphone choice by device id and legacy name");
    }

    static void TestToTalk()
    {
        foreach (int rate in new[] { 16000, 44100, 48000 })
        foreach (bool stopped in new[] { false, true })
        {
            var input = new VoiceInput();
            input.Format(rate, 1, 16, false);
            input.Start();
            input.Feed(Pcm(Speech(rate, .105, .8)), null);
            if (stopped) { input.Finish(null); input.Start(); }
            var sent = new List<byte[]>();
            input.Feed(new byte[rate / 25 * 2], sent.Add);
            Check(sent.Count == 0, "test samples completed a speech block");
            input.Feed(new byte[rate / 25 * 2], sent.Add);
            Check(sent.Count == 1 && Decode(sent).All(s => s == 0), "test leaked into speech at " + rate);
            input.Feed(Pcm(Speech(rate, .12, .3)), sent.Add);
            Check(Rms(Decode(sent)) > .01, "speech lost after microphone test");
        }
        Console.WriteLine("PASS microphone test leaves no samples in speech");
    }

    static void Formats()
    {
        var speech = new Dictionary<int, float[]>();
        double reference = Db(Spoken(Send(Speech(48000, 6, .2), 48000), 16000 * 3));
        foreach (var (rate, channels, bits, floating) in new[]
        {
            (44100, 1, 16, false), (44100, 2, 16, false), (8000, 1, 16, false), (16000, 1, 16, false),
            (48000, 2, 32, true), (48000, 1, 24, false), (48000, 2, 32, false), (11025, 1, 8, false)
        })
        {
            double level = Db(Spoken(Send(Speech(rate, 6, .2), rate, channels, bits, floating), 16000 * 3));
            Check(Math.Abs(level - reference) < 4, $"{rate} Hz {channels}x{bits}: {level:F1} dB instead of {reference:F1}");
        }
        var input = new VoiceInput();
        input.Format(48000, 1, 16, false);
        for (int i = 0; i < 150; i++) input.Feed(new byte[1920], null);
        Check(input.Silence > 2.9f, "A muted microphone was not noticed");
        input.Feed(Pcm(Speech(48000, .02, .2)), null);
        Check(input.Silence == 0, "A working microphone was called silent");
        Console.WriteLine("PASS 8, 16, 24 and 32 bit, float, mono, stereo and muted microphones");
    }

    static void Response()
    {
        var tones = new[] { 200.0, 1000, 3000, 5000, 6500 };
        var mix = Enumerable.Range(0, 48000 * 2).Select(n => (float)tones.Sum(f => .04 * Math.Sin(2 * Math.PI * f * n / 48000))).ToArray();
        var output = Send(mix, 48000);
        double middle = Tone(output, 1000, 16000, 8000, 16000);
        var response = tones.Select(f => Db(Tone(output, f, 16000, 8000, 16000) / middle)).ToArray();
        Check(response.All(r => r is > -4 and < 3), "Frequency response " + string.Join(" ", response.Select(r => r.ToString("F1"))));
        // Before, 8000 samples a second carried nothing above 4 kHz.
        Console.WriteLine("PASS frequency response 200 Hz to 6.5 kHz within " +
            $"{response.Min():F1} and {response.Max():F1} dB (the old 8 kHz path ended below 4 kHz)");
    }

    static List<(double Arrival, byte[] Block)> Line(int count, double pace, double jitter, double loss, int seed)
    {
        var random = new Random(seed);
        var speech = Speech(16000, count * .06, .3).Select(v => (short)(v * 32767)).ToArray();
        // No pauses in this one, so every silent moment at the listener is a gap.
        for (int i = 0; i < speech.Length; i++) speech[i] = (short)(6000 * Math.Sin(i * 2 * Math.PI * 180 / 16000.0) + speech[i] / 4);
        var sent = new List<(double, byte[])>();
        int value = 0, index = 0;
        double previous = 0;
        for (int i = 0; i < count; i++)
        {
            var block = VoiceCodec.Encode(speech.AsSpan(i * VoiceCodec.Samples, VoiceCodec.Samples), ref value, ref index, (byte)i);
            // The line keeps the order: a late block holds back those behind it.
            previous = Math.Max(previous, (i + 1) * pace + .04 + random.NextDouble() * jitter);
            if (random.NextDouble() >= loss) sent.Add((previous, block));
        }
        return sent;
    }

    static (double Gaps, double Deepest, double Delay) Listen(List<(double Arrival, byte[] Block)> line)
    {
        var jitter = new VoiceJitter();
        var chunk = new short[VoiceJitter.Chunk];
        int next = 0, gaps = 0, chunks = 0;
        double deepest = 0, delay = 0, end = line[^1].Arrival;
        bool started = false;
        for (double now = 0; now < end; now += .02)
        {
            while (next < line.Count && line[next].Arrival <= now) jitter.Push(line[next].Block, line[next++].Arrival);
            bool heard = jitter.Pull(chunk, now) && chunk.Any(s => Math.Abs((int)s) > 200);
            started |= heard;
            if (!started) continue;
            chunks++;
            if (!heard) gaps++;
            deepest = Math.Max(deepest, jitter.Buffered);
            delay += jitter.Buffered;
        }
        return (gaps / (double)chunks, deepest, delay / chunks);
    }

    static void Jitter()
    {
        var line = Line(1000, .06, .06, .05, 7);
        var (gaps, _, _) = Listen(line);
        // The old listener queued blocks as they came and ran dry whenever one was late.
        double queued = 0, played = 0;
        int dry = 0, total = 0, next = 0;
        bool began = false;
        for (double now = 0; now < line[^1].Arrival; now += .02)
        {
            while (next < line.Count && line[next].Arrival <= now) { queued += .06; next++; began = true; }
            if (!began) continue;
            total++;
            if (queued <= 1e-9) dry++;
            else queued -= .02;
        }
        played = dry / (double)total;
        Check(gaps < .012, $"Gaps with 5 % loss and 60 ms jitter: {gaps:P1}");
        Console.WriteLine($"PASS 5 % loss and 60 ms jitter leave {gaps:P2} silence, unbuffered {played:P1}");

        var clean = Listen(Line(500, .06, 0, 0, 1));
        Check(clean.Gaps == 0 && clean.Delay <= .2, $"A clean line: gaps {clean.Gaps:P2}, delay {clean.Delay:F2} s");
        var rough = Listen(Line(1000, .06, .2, 0, 9));
        Check(rough.Gaps < .03, $"200 ms jitter: {rough.Gaps:P1} silence");
        Console.WriteLine($"PASS a clean line keeps {clean.Delay * 1000:F0} ms buffered, 200 ms jitter keeps {rough.Delay * 1000:F0} ms and leaves {rough.Gaps:P2} silence");
    }

    static void Drift()
    {
        foreach (var pace in new[] { .06 * .97, .06 * 1.03 })
        {
            var (gaps, deepest, delay) = Listen(Line(1500, pace, .02, 0, 11));
            Check(deepest <= .5 && delay <= .3 && gaps < .01,
                $"Clock drift {pace / .06 - 1:P0}: deepest {deepest:F2} s, average {delay:F2} s, gaps {gaps:P2}");
            Console.WriteLine($"PASS a sender {(pace < .06 ? "3 % fast" : "3 % slow")} stays {delay * 1000:F0} ms behind, {gaps:P2} silence");
        }
    }

    static void Mixing()
    {
        var blocks = new List<byte[]>();
        Send(Speech(16000, 4, .9), 16000, blocks: blocks);
        double Play(float volume, int speakers, out float most, float muffle = 0)
        {
            var mixer = new VoiceMixer();
            var stereo = new short[VoiceJitter.Chunk * 2];
            var heard = new List<float>();
            for (int i = 0; i < blocks.Count; i++)
                for (int s = 0; s < speakers; s++) { mixer.Place(s, 1, 1, muffle); mixer.Receive(s, blocks[i], i * .06);
                    if (s == speakers - 1) for (int c = 0; c < 3; c++) if (mixer.Mix(stereo, volume, i * .06 + c * .02)) heard.AddRange(stereo.Select(v => v / 32768f)); }
            most = heard.Max(MathF.Abs);
            return Db(Rms(heard));
        }
        double one = Play(1, 1, out _), two = Play(2, 1, out var loud), crowd = Play(2, 6, out var all);
        Check(two - one is > 3 and < 6.5, $"200 % is {two - one:F1} dB over 100 %");
        Check(loud < 1 && all < 1, "The mix clips");
        double wall = Play(1, 1, out _, 1);
        Check(one - wall is > .5 and < 6, $"A wall takes {one - wall:F1} dB");
        var a = VoiceMix.Gains(0, 0, 0, 0, 0, 0, 2, 20);
        Check(a.left == 1 && a.right == 1, "A voice straight ahead is weakened");
        float state = 0, state2 = 0;
        short[] low = Wave(1000), top = Wave(6000);
        VoiceMix.Muffle(low, ref state, 1);
        VoiceMix.Muffle(top, ref state2, 1);
        double keep = Db(Rms(low.Select(v => v / 32768f)) / Rms(Wave(1000).Select(v => v / 32768f))),
            cut = Db(Rms(top.Select(v => v / 32768f)) / Rms(Wave(6000).Select(v => v / 32768f)));
        Check(keep > -2 && cut < -4, $"Wall filter: 1 kHz {keep:F1} dB, 6 kHz {cut:F1} dB");
        Console.WriteLine($"PASS up to 200 % without clipping; a wall takes {keep:F1} dB at 1 kHz and {cut:F1} dB at 6 kHz");
    }

    static short[] Wave(double frequency) =>
        Enumerable.Range(0, 3200).Select(n => (short)(8000 * Math.Sin(2 * Math.PI * frequency * n / 16000))).ToArray();
}
