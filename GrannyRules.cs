using System;
using System.Numerics;

namespace Orphans;

// The numbers behind the clever Granny. Difficulty is the game's own setting:
// 0 Normal, 1 Easy, 2 Hard, 3 Extreme, 4 Practice (she is switched off there).
internal static class GrannyRules
{
    public static bool Plays(int difficulty) => difficulty is >= 0 and < 4;

    // How surely she hears someone walk, 0 to 1. Crouching is silent and a floor in between muffles.
    public static float Hears(Vector3 gap, float speed, bool crouched, float ears = 1)
    {
        if (crouched || !(speed > 2)) return 0;
        float range = (speed > 4 ? 15 : 9) * ears;
        float away = MathF.Sqrt(gap.X * gap.X + gap.Z * gap.Z) + MathF.Abs(gap.Y) * 1.6f;
        return away >= range ? 0 : .25f + .55f * (1 - away / range);
    }

    // A player Grandpa is after runs, and doors and boxes fly. She used to come along every time without
    // having seen anybody. Such noise is his affair for a while, unless she saw that player herself just now.
    public static bool HisAffair(float sinceHunted, float sinceSeen) => sinceHunted < 8 && !(sinceSeen < 10);

    // How fast a player runs. A guest's position arrives a few times a second and stands still in between.
    public static Vector3 Speed(Vector3 speed, Vector3 step, float dt)
    {
        if (!(dt > 0)) return speed;
        // A body put somewhere else did not run there.
        if (step.LengthSquared() > 9) return Vector3.Zero;
        return Vector3.Lerp(speed, step / dt, 1 - MathF.Exp(-dt / .3f));
    }

    // Seconds to aim ahead of a running player. None within reach, where the game's own steps decide.
    public static float Lead(float gap, float pursuer, float runner)
    {
        if (gap < 4.5f || runner < 1.5f || pursuer < .5f) return 0;
        return MathF.Min(1.3f, .5f * (gap - 3) / pursuer);
    }

    // A corner the runner is heading for that she can reach first, or -1. The house is full of
    // loops, and following someone around one never ends.
    public static int CutOff(GrannyMap map, Vector3 runner, Vector3 velocity, float runs, float[] toRunner, float[] toHer, float pursuer, Vector3 hunter, float direct)
    {
        float speed = velocity.Length();
        if (speed < 1.5f || pursuer < .5f) return -1;
        var heading = velocity / speed;
        int best = -1;
        float soonest = 7;
        // Somebody who comes her way is met sooner by going straight on. Turning round for a corner behind her looks like fleeing.
        var between = hunter - runner;
        if (Vector3.Dot(between, heading) > .35f * between.Length() && float.IsFinite(direct)) soonest = MathF.Min(soonest, direct / (pursuer + speed));
        for (int i = 0; i < map.Count; i++)
        {
            if (map[i].Kind != PlaceKind.Open) continue;
            var ahead = map[i].At - runner;
            float straight = ahead.Length();
            if (straight < 5 || Vector3.Dot(ahead, heading) < straight * .6f) continue;
            float run = toRunner[i], walk = toHer[i];
            // Where she already stands is no way to cut anybody off. She would only wait there.
            if (!(run < straight * 1.4f + 2) || !float.IsFinite(walk) || walk < 3) continue;
            float arrives = run / MathF.Max(speed, runs);
            if (arrives >= soonest || walk / pursuer > arrives - .3f) continue;
            soonest = arrives;
            best = i;
        }
        return best;
    }
}

// Where somebody has just walked. What falls there is his own doing, also when it falls a little later.
internal sealed class Wake
{
    const float Step = .2f, Memory = 4;
    readonly (float When, Vector3 At)[] marks = new (float, Vector3)[(int)(Memory / Step) + 1];
    int count, next;

    public void Mark(float now, Vector3 at)
    {
        if (count > 0 && now - marks[(next + marks.Length - 1) % marks.Length].When is >= 0 and < Step) return;
        marks[next] = (now, at);
        next = (next + 1) % marks.Length;
        count = Math.Min(count + 1, marks.Length);
    }

    public bool Near(float now, Vector3 at, float reach)
    {
        for (int i = 0; i < count; i++)
            if (now - marks[i].When is >= 0 and <= Memory && Vector3.DistanceSquared(marks[i].At, at) < reach * reach) return true;
        return false;
    }
}
