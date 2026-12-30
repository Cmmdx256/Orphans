using System;
using System.Collections.Generic;

namespace Orphans;

// One speaker's blocks on their way to the ear. It waits a little before it starts, longer
// when the line is uneven, covers a late or lost block with the last sound dying away, and
// keeps pace with a sender whose clock runs fast.
internal sealed class VoiceJitter
{
    public const int Chunk = 320;
    const int Fade = VoiceCodec.Rate * 12 / 100, Blend = 80, Longest = 240, Shortest = 40;
    const float BlockSeconds = VoiceCodec.Samples / (float)VoiceCodec.Rate;
    // A null entry is a block that was lost on the way.
    readonly Queue<short[]> blocks = new();
    readonly short[] history = new short[640];
    short[] current;
    int at, lost, write, faded, period, sequence = -1, sinceSkip;
    bool playing;
    double arrived = double.NegativeInfinity;
    float late;

    // How many blocks wait before playback starts.
    public int Target { get; private set; } = 2;
    // Seconds of sound that have arrived and are not played yet.
    public float Buffered => (blocks.Count * VoiceCodec.Samples + (current == null ? 0 : current.Length - at)) / (float)VoiceCodec.Rate;

    public void Push(ReadOnlySpan<byte> packet, double now)
    {
        var samples = new short[VoiceCodec.Samples];
        if (!VoiceCodec.Decode(packet, samples)) return;
        int number = packet[3];
        double gap = now - arrived;
        // Silence this long is a new press of the talk key, not a late block.
        bool spurt = gap > .6;
        int missing = spurt || sequence < 0 ? 0 : (byte)(number - sequence - 1);
        if (!spurt) late = Math.Max((float)gap - BlockSeconds * (Math.Min(missing, 8) + 1), late * .995f);
        Target = Math.Clamp(1 + (int)MathF.Ceiling(late / BlockSeconds - .1f), 2, 8);
        sequence = number;
        arrived = now;
        for (int i = 0; i < missing && i < 3; i++) blocks.Enqueue(null);
        blocks.Enqueue(samples);
        while (blocks.Count > 24) blocks.Dequeue();
    }

    // False when this speaker is quiet; the chunk is then left alone.
    public bool Pull(Span<short> chunk, double now)
    {
        if (!playing)
        {
            // Wait for enough, but never hold a short word back for long.
            if (blocks.Count == 0 || blocks.Count < Target && now - arrived < Target * BlockSeconds) return false;
            playing = true;
            faded = 0;
        }
        // A long stall delivered everything at once: go back to being nearly live.
        if (blocks.Count > Target + 4)
            while (blocks.Count > Target + 1) blocks.Dequeue();
        else if (blocks.Count > Target && ++sinceSkip >= 10) Shorten();
        for (int i = 0; i < chunk.Length; i++)
        {
            if (current == null && lost == 0 && blocks.Count > 0)
            {
                current = blocks.Dequeue();
                at = 0;
                if (current == null) lost = VoiceCodec.Samples;
            }
            if (current == null)
            {
                if (lost > 0) lost--;
                chunk[i] = Conceal();
                continue;
            }
            int value = current[at++];
            // Coming back from a cover-up without a click.
            if (faded > 0 && at <= Blend)
                value = (value * at + Conceal() * (Blend - at)) / Blend;
            if (at >= Blend || faded == 0) faded = 0;
            chunk[i] = (short)value;
            history[write] = (short)value;
            write = (write + 1) % history.Length;
            if (at == current.Length) current = null;
        }
        if (current == null && lost == 0 && blocks.Count == 0 && faded >= Fade) playing = false;
        return true;
    }

    // Repeats the last pitch period of the voice, fading to nothing.
    short Conceal()
    {
        if (faded == 0) period = Period(history, write);
        if (faded >= Fade) return 0;
        int from = (write - period + faded % period + history.Length) % history.Length;
        short value = (short)(history[from] * (1 - faded / (float)Fade));
        faded++;
        return value;
    }

    // The lag at which the sound before "end" repeats best.
    static int Period(short[] ring, int end)
    {
        int best = Longest, size = ring.Length;
        double most = 0;
        for (int lag = Shortest; lag <= Longest; lag++)
        {
            double both = 0, energy = 1;
            for (int i = 1; i <= 320; i += 2)
            {
                int a = ring[((end - i) % size + size) % size], b = ring[((end - i - lag) % size + size) % size];
                both += (double)a * b;
                energy += (double)b * b;
            }
            double score = both > 0 ? both * both / energy : 0;
            if (score > most) { most = score; best = lag; }
        }
        return best;
    }

    // Leaves out one pitch period so a growing delay shrinks without a gap.
    void Shorten()
    {
        if (current == null || at + Longest + Blend >= current.Length) return;
        int skip = Longest;
        double most = 0;
        for (int lag = Shortest; lag <= Longest; lag++)
        {
            double both = 0, energy = 1;
            for (int i = 0; i < Blend * 2; i += 2)
            {
                if (at + i + lag >= current.Length) break;
                both += (double)current[at + i] * current[at + i + lag];
                energy += (double)current[at + i + lag] * current[at + i + lag];
            }
            double score = both > 0 ? both * both / energy : 0;
            if (score > most) { most = score; skip = lag; }
        }
        Span<short> before = stackalloc short[Blend];
        current.AsSpan(at, Blend).CopyTo(before);
        for (int i = 0; i < Blend; i++)
            current[at + skip + i] = (short)((before[i] * (Blend - i) + current[at + skip + i] * i) / Blend);
        at += skip;
        sinceSkip = 0;
    }
}

// Every speaker together for one pair of ears.
internal sealed class VoiceMixer
{
    sealed class Speaker
    {
        public readonly VoiceJitter Jitter = new();
        public float Left = 1, Right = 1, Muffle, WasLeft = -1, WasRight, Wall, State;
    }
    readonly Speaker[] speakers = new Speaker[Frame.MaxPlayers];

    public void Receive(int slot, byte[] block, double now)
    {
        if ((uint)slot >= speakers.Length) return;
        (speakers[slot] ??= new Speaker()).Jitter.Push(block, now);
    }

    public void Place(int slot, float left, float right, float muffle)
    {
        if ((uint)slot >= speakers.Length) return;
        var s = speakers[slot] ??= new Speaker();
        s.Left = left; s.Right = right; s.Muffle = muffle;
    }

    public void Forget(int slot) { if ((uint)slot < speakers.Length) speakers[slot] = null; }
    public void Clear() => Array.Clear(speakers);

    // Keeps loud moments below full scale without the crackle of cutting them off.
    static float Soft(float x)
    {
        float size = MathF.Abs(x);
        return size <= .85f ? x : MathF.CopySign(.85f + .14f * MathF.Tanh((size - .85f) / .14f), x);
    }

    // Interleaved stereo, one chunk. False when nobody is heard. Volume 1 is 100 percent.
    public bool Mix(Span<short> stereo, float volume, double now)
    {
        Span<float> sum = stackalloc float[VoiceJitter.Chunk * 2];
        Span<short> mono = stackalloc short[VoiceJitter.Chunk];
        sum.Clear();
        bool heard = false;
        foreach (var s in speakers)
        {
            if (s == null || !s.Jitter.Pull(mono, now)) continue;
            heard = true;
            if (s.WasLeft < 0) { s.WasLeft = s.Left; s.WasRight = s.Right; s.Wall = s.Muffle; }
            s.Wall += (s.Muffle - s.Wall) * .25f;
            VoiceMix.Muffle(mono, ref s.State, s.Wall);
            float body = volume * (1 - .2f * s.Wall) / 32768f;
            for (int i = 0; i < mono.Length; i++)
            {
                float t = (i + 1) / (float)mono.Length;
                sum[2 * i] += mono[i] * body * (s.WasLeft + (s.Left - s.WasLeft) * t);
                sum[2 * i + 1] += mono[i] * body * (s.WasRight + (s.Right - s.WasRight) * t);
            }
            s.WasLeft = s.Left;
            s.WasRight = s.Right;
        }
        if (!heard) return false;
        for (int i = 0; i < sum.Length && i < stereo.Length; i++) stereo[i] = (short)(Soft(sum[i]) * 32767);
        return true;
    }
}
