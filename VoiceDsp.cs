using System;
using System.Collections.Generic;

namespace Orphans;

// Speech travels as 16 kHz IMA ADPCM. Every block starts from the state written in its
// header, so a block that never arrives does not spoil the ones after it.
internal static class VoiceCodec
{
    public const int Rate = 16000, Samples = 960, Header = 4, Bytes = Header + Samples / 2;
    static readonly int[] Steps =
    {
        7, 8, 9, 10, 11, 12, 13, 14, 16, 17, 19, 21, 23, 25, 28, 31, 34, 37, 41, 45, 50, 55, 60, 66,
        73, 80, 88, 97, 107, 118, 130, 143, 157, 173, 190, 209, 230, 253, 279, 307, 337, 371, 408,
        449, 494, 544, 598, 658, 724, 796, 876, 963, 1060, 1166, 1282, 1411, 1552, 1707, 1878, 2066,
        2272, 2499, 2749, 3024, 3327, 3660, 4026, 4428, 4871, 5358, 5894, 6484, 7132, 7845, 8630,
        9493, 10442, 11487, 12635, 13899, 15289, 16818, 18500, 20350, 22385, 24623, 27086, 29794, 32767
    };

    static void Step(int code, ref int value, ref int index)
    {
        int step = Steps[index], change = step >> 3;
        if ((code & 4) != 0) change += step;
        if ((code & 2) != 0) change += step >> 1;
        if ((code & 1) != 0) change += step >> 2;
        value = Math.Clamp((code & 8) != 0 ? value - change : value + change, short.MinValue, short.MaxValue);
        int low = code & 7;
        index = Math.Clamp(index + (low < 4 ? -1 : (low - 3) * 2), 0, 88);
    }

    // The code closest to the sample, looking one sample ahead: a step that is a little
    // worse now can follow a sharp consonant much better.
    static int Best(int sample, int next, int value, int index)
    {
        int best = 0;
        long least = long.MaxValue;
        for (int code = 0; code < 16; code++)
        {
            int v = value, i = index;
            Step(code, ref v, ref i);
            long error = (long)(sample - v) * (sample - v);
            if (error >= least) continue;
            long after = long.MaxValue;
            for (int second = 0; second < 16; second++)
            {
                int v2 = v, i2 = i;
                Step(second, ref v2, ref i2);
                after = Math.Min(after, (long)(next - v2) * (next - v2));
            }
            long total = error + after / 2;
            if (total >= least) continue;
            least = total;
            best = code;
        }
        return best;
    }

    public static byte[] Encode(ReadOnlySpan<short> samples, ref int value, ref int index, byte sequence)
    {
        if (samples.Length != Samples) throw new ArgumentException("block length");
        var block = new byte[Bytes];
        block[0] = (byte)value;
        block[1] = (byte)(value >> 8);
        block[2] = (byte)index;
        block[3] = sequence;
        for (int n = 0; n < Samples; n++)
        {
            int code = Best(samples[n], n + 1 < Samples ? samples[n + 1] : samples[n], value, index);
            Step(code, ref value, ref index);
            block[Header + n / 2] |= (byte)(code << (n & 1) * 4);
        }
        return block;
    }

    public static bool Decode(ReadOnlySpan<byte> block, Span<short> samples)
    {
        if (block.Length != Bytes || block[2] > 88 || samples.Length < Samples) return false;
        int value = (short)(block[0] | block[1] << 8), index = block[2];
        for (int n = 0; n < Samples; n++)
        {
            Step(block[Header + n / 2] >> (n & 1) * 4 & 15, ref value, ref index);
            samples[n] = (short)value;
        }
        return true;
    }
}

// A windowed sinc filter from any rate a microphone delivers.
internal sealed class Resampler
{
    const int Crossings = 16, Fine = 256;
    readonly double step;
    readonly int half;
    readonly float[] kernel;
    readonly List<float> history = new();
    double at;
    readonly bool same;

    public Resampler(int from, int to)
    {
        same = from == to;
        step = from / (double)to;
        double cutoff = Math.Min(1, to / (double)from) * .93;
        half = (int)Math.Ceiling(Crossings / cutoff);
        kernel = new float[half * Fine + 2];
        for (int i = 0; i <= half * Fine; i++)
        {
            double x = i / (double)Fine, s = x * cutoff * Math.PI;
            double window = .42 + .5 * Math.Cos(Math.PI * x / half) + .08 * Math.Cos(2 * Math.PI * x / half);
            kernel[i] = (float)(cutoff * (i == 0 ? 1 : Math.Sin(s) / s) * window);
        }
        for (int i = 0; i < half; i++) history.Add(0);
        at = half;
    }

    public void Push(ReadOnlySpan<float> input, List<float> output)
    {
        if (same) { foreach (var sample in input) output.Add(sample); return; }
        foreach (var sample in input) history.Add(sample);
        while (at + half < history.Count)
        {
            float sum = 0;
            int first = (int)Math.Ceiling(at - half), last = (int)(at + half);
            for (int i = first; i <= last; i++)
            {
                double x = Math.Abs(i - at) * Fine;
                int k = (int)x;
                sum += history[i] * (kernel[k] + (kernel[k + 1] - kernel[k]) * (float)(x - k));
            }
            output.Add(sum);
            at += step;
        }
        int used = (int)at - half;
        if (used <= 0) return;
        used = Math.Min(used, history.Count);
        history.RemoveRange(0, used);
        at -= used;
    }
}

// Ten milliseconds at a time: rumble filter, a gate that lets word ends finish, slow
// level control and a limiter. A quiet microphone and a loud one end up alike.
internal sealed class VoiceCleaner
{
    public const int Frame = 160;
    // Where the loudness of speech should end up: about -18 dB below full scale.
    const float Target = .125f, Ceiling = .84f, Closed = .18f;
    const int Hang = 40, Ahead = 80;
    float x1, x2, y1, y2;
    float floor = .002f, level, gain = 4, gate = Closed;
    int hang, spoken;
    readonly float[] held = new float[Frame], waiting = new float[Ahead], need = new float[Ahead];
    float envelope = 1;
    int cursor;

    public VoiceCleaner() => Array.Fill(need, 1f);
    public float Gain => gain;
    public bool Speaking { get; private set; }

    // 90 Hz second order high pass for desk bumps, hum and breath.
    float HighPass(float x)
    {
        const float b0 = .97532f, b1 = -1.95064f, b2 = .97532f, a1 = -1.95003f, a2 = .95125f;
        float y = b0 * x + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2;
        x2 = x1; x1 = x; y2 = y1; y1 = y;
        return y;
    }

    // The output is the input of the frame before, so the gate opens ahead of a word.
    public void Process(Span<float> frame)
    {
        double sum = 0;
        for (int i = 0; i < frame.Length; i++) { frame[i] = HighPass(frame[i]); sum += frame[i] * frame[i]; }
        float loud = (float)Math.Sqrt(sum / frame.Length);
        // The noise floor follows a quieter moment at once and creeps up otherwise.
        floor = Math.Clamp(loud < floor ? floor * .7f + loud * .3f : floor * 1.003f, .00008f, .05f);
        Speaking = loud > Math.Max(floor * 2.5f, .0005f);
        hang = Speaking ? Hang : Math.Max(0, hang - 1);

        float oldGate = gate, oldGain = gain;
        gate = Speaking || hang > 0 ? 1 : Math.Max(Closed, gate * .93f);
        if (Speaking)
        {
            level = level == 0 ? loud : level + (loud > level ? .15f : .02f) * (loud - level);
            float wanted = Math.Clamp(Target / Math.Max(level, .00001f), .2f, 40);
            // Quick at the very start, gentle afterwards: no pumping between words.
            gain = wanted > gain ? Math.Min(wanted, gain * (spoken++ < 80 ? 1.05f : 1.006f)) : Math.Max(wanted, gain * .94f);
        }

        for (int i = 0; i < frame.Length; i++)
        {
            float t = (i + 1) / (float)frame.Length;
            float value = held[i] * (oldGate + (gate - oldGate) * t) * (oldGain + (gain - oldGain) * t);
            held[i] = frame[i];
            frame[i] = Limit(value);
        }
    }

    // Turns down ahead of a peak instead of cutting it off.
    float Limit(float value)
    {
        float magnitude = Math.Abs(value);
        float output = waiting[cursor];
        waiting[cursor] = value;
        need[cursor] = magnitude > Ceiling ? Ceiling / magnitude : 1;
        cursor = (cursor + 1) % Ahead;
        float least = 1;
        foreach (var n in need) if (n < least) least = n;
        envelope += (least - envelope) * (least < envelope ? .09f : .0015f);
        return Math.Clamp(output * envelope, -Ceiling, Ceiling);
    }
}

// Keep the WinMM id out of the label. Older settings contain just the name.
internal static class MicChoice
{
    static int Id(string choice, out string name)
    {
        name = choice;
        if (!choice.StartsWith("winmm:", StringComparison.Ordinal)) return -1;
        int end = choice.IndexOf(':', 6);
        if (end < 0 || !int.TryParse(choice.AsSpan(6, end - 6), out int id) || id < 0) return -1;
        name = choice.Substring(end + 1);
        return id;
    }

    public static string Label(string choice) { Id(choice, out string name); return name; }

    public static int Find(string choice, int count, Func<int,string> device)
    {
        if (string.IsNullOrEmpty(choice)) return -1;
        int id = Id(choice, out string name);
        if (id >= 0) return id < count && device(id) == name ? id : -1;
        for (int i = 0; i < count; i++) if (device(i) == name) return i;
        return -1;
    }

    public static string Next(string current, int step, int count, Func<int,string> device)
    {
        int at = Find(current, count, device);
        int next = ((at + 1 + step) % (count + 1) + count + 1) % (count + 1) - 1;
        return next < 0 ? "" : "winmm:" + next + ":" + device(next);
    }
}

// From the bytes a recording device delivers to blocks ready for the room.
internal sealed class VoiceInput
{
    VoiceCleaner cleaner = new();
    Resampler resampler = new(VoiceCodec.Rate, VoiceCodec.Rate);
    int rate = VoiceCodec.Rate, channels = 1, bits = 16, channel, value, index;
    bool floating, testing;
    byte sequence;
    readonly List<float> converted = new();
    readonly List<short> pending = new();
    float[] raw = new float[4096];

    // Loudness of what is sent, 0 to 1, for the meter on the sound page.
    public float Level { get; private set; }
    // Seconds in a row in which the device delivered nothing but zeros.
    public float Silence { get; private set; }

    public void Format(int sampleRate, int channelCount, int sampleBits, bool isFloat)
    {
        rate = sampleRate; channels = channelCount; bits = sampleBits; floating = isFloat;
        resampler = new Resampler(sampleRate, VoiceCodec.Rate);
        channel = 0;
        Silence = 0;
    }

    // A new press of the talk key. The level learnt for this microphone stays.
    public void Start() { pending.Clear(); converted.Clear(); Level = 0; Silence = 0; }

    float Sample(ReadOnlySpan<byte> data, int offset) => bits switch
    {
        8 => (data[offset] - 128) / 128f,
        16 => (short)(data[offset] | data[offset + 1] << 8) / 32768f,
        24 => ((data[offset] << 8 | data[offset + 1] << 16 | data[offset + 2] << 24) >> 8) / 8388608f,
        _ => floating ? BitConverter.ToSingle(data.Slice(offset, 4)) : BitConverter.ToInt32(data.Slice(offset, 4)) / 2147483648f
    };

    public void Feed(ReadOnlySpan<byte> data, Action<byte[]> block)
    {
        // The filter and limiter hold audio even after a complete test block.
        if (testing && block != null)
        {
            cleaner = new VoiceCleaner();
            resampler = new Resampler(rate, VoiceCodec.Rate);
            channel = value = index = 0;
            Start();
        }
        testing = block == null;
        int width = bits / 8, frame = width * channels, count = data.Length / frame;
        if (count == 0) return;
        if (raw.Length < count) raw = new float[count];
        // Many headsets and interfaces put the voice on one channel only: take the
        // loudest one rather than a mix that halves it.
        if (channels > 1)
        {
            double held = 0, best = 0;
            int loudest = channel;
            for (int c = 0; c < channels; c++)
            {
                double energy = 0;
                for (int i = 0; i < count; i++) { float s = Sample(data, i * frame + c * width); energy += s * s; }
                if (c == channel) held = energy;
                if (energy > best) { best = energy; loudest = c; }
            }
            if (best > held * 4) channel = loudest;
        }
        bool zeros = true;
        for (int i = 0; i < count; i++)
        {
            float s = Sample(data, i * frame + channel * width);
            if (!float.IsFinite(s)) s = 0;
            // Eight bit silence is not exactly zero on every device.
            if (Math.Abs(s) > .00002f) zeros = false;
            raw[i] = Math.Clamp(s, -1, 1);
        }
        Silence = zeros ? Silence + count / (float)rate : 0;
        resampler.Push(raw.AsSpan(0, count), converted);
        Span<float> ten = stackalloc float[VoiceCleaner.Frame];
        int used = 0;
        for (; used + ten.Length <= converted.Count; used += ten.Length)
        {
            for (int i = 0; i < ten.Length; i++) ten[i] = converted[used + i];
            cleaner.Process(ten);
            double sum = 0;
            foreach (var s in ten) { pending.Add((short)Math.Clamp(s * 32767, -32767, 32767)); sum += s * s; }
            Level = Math.Max((float)Math.Sqrt(sum / ten.Length) * 4, Level * .9f);
        }
        converted.RemoveRange(0, used);
        Emit(block);
    }

    void Emit(Action<byte[]> block)
    {
        if (pending.Count < VoiceCodec.Samples) return;
        Span<short> samples = stackalloc short[VoiceCodec.Samples];
        int used = 0;
        for (; used + VoiceCodec.Samples <= pending.Count; used += VoiceCodec.Samples)
        {
            for (int i = 0; i < samples.Length; i++) samples[i] = pending[used + i];
            block?.Invoke(VoiceCodec.Encode(samples, ref value, ref index, sequence++));
        }
        pending.RemoveRange(0, used);
    }

    // The talk key was let go: what is still in the cleaner goes out too.
    public void Finish(Action<byte[]> block)
    {
        var quiet = new byte[rate / 50 * channels * (bits / 8)];
        if (bits == 8) Array.Fill(quiet, (byte)128);
        Feed(quiet, block);
        if (pending.Count > 0)
            while (pending.Count < VoiceCodec.Samples) pending.Add(0);
        Emit(block);
        pending.Clear();
        converted.Clear();
    }
}
