using System;

namespace Orphans;

// A heart that beats fast and calms down. Knows nothing of the engine, so that it can be tested.
internal static class FrightSound
{
    internal const int Hz = 24000;
    const float Long = 3.4f;

    // Not every fright has the same heart.
    internal const int Kinds = 3;
    internal static float[] Make(int kind = 0)
    {
        var all = new float[(int)(Long * Hz)];
        // Two thuds to a beat, the second one softer.
        float at = .05f, pace = kind switch { 0 => .43f, 1 => .4f, _ => .46f };
        for (int beat = 0; at < Long - .5f; beat++)
        {
            float loud = .95f * MathF.Exp(-beat * .24f);
            Thud(all, at, 62, .62f * loud);
            Thud(all, at + .15f, 78, .38f * loud);
            at += pace + .028f * beat;
        }
        float top = 0;
        foreach (float v in all) top = MathF.Max(top, MathF.Abs(v));
        for (int i = 0; i < all.Length; i++) all[i] = all[i] / top * .8f * Math.Clamp((all.Length - i) / (.2f * Hz), 0, 1);
        return all;
    }

    static void Thud(float[] all, float at, float pitch, float loud)
    {
        float turn = 0;
        for (int i = (int)(at * Hz), k = 0; i < all.Length && k < .22f * Hz; i++, k++)
        {
            float t = k / (float)Hz;
            turn += 2 * MathF.PI * (pitch * (1 + .7f * MathF.Exp(-t * 45))) / Hz;
            // A little of the octave, or small loudspeakers give back nothing at all.
            all[i] += loud * Math.Clamp(t / .006f, 0, 1) * MathF.Exp(-t * 19) * (MathF.Sin(turn) + .35f * MathF.Sin(2 * turn) + .12f * MathF.Sin(3 * turn));
        }
    }
}
