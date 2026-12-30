using System;
using System.Numerics;

namespace Orphans;

// What makes the Clever Grandpa clever. He stays hard of hearing: nearly all of it comes from what he saw himself, and nobody tells
// him anything. Difficulty as everywhere: 0 Normal, 1 Easy, 2 Hard, 3 Extreme.
internal static class GrandpaWits
{
    static float Pick(int d, float normal, float easy, float hard, float extreme) => d == 1 ? easy : d == 2 ? hard : d == 3 ? extreme : normal;

    // At how many places he looks for somebody he has lost, how long at each, and how fast he goes there.
    public static int Places(int d) => (int)Pick(d, 4, 3, 5, 6);
    public static float Look(int d) => Pick(d, 2.6f, 3.2f, 2.2f, 1.8f);
    public static float Haste(int d) => Pick(d, 3.2f, 2.5f, 3.6f, 5.4f);
    // So long he knows where the one he runs after is although he has lost sight of them, and so long he runs on
    // to where that was. The ordinary one: GrandpaMind.Memory.
    public static float Memory(int d) => Pick(d, 12, 9, 15, 18);
    public const float Trailing = 12;
    // Somebody has crawled out of the far end before him. So long that is no lead at all: he comes out and runs on.
    public static float Trail(int d) => Pick(d, 14, 11, 18, 22);
    // How fast he crawls after somebody. Bent down a player makes 2.5.
    public static float Crawl(int d) => Pick(d, 2.8f, 2.3f, 3.2f, 4);
    // So far ahead he thinks at the most, in seconds.
    public static float Foresight(int d) => Pick(d, .9f, .5f, 1.2f, 1.5f);
    // Somebody who runs across is still a harder shot, but he aims in front of them.
    public static float Across(float sideways, int d) => sideways * Pick(d, .6f, .8f, .45f, .3f);
    public static int MoreTraps(int d) => d == 1 ? 0 : 1;

    // Where he runs to in a chase: not after them but to where they will be. Close by he goes straight for them.
    public static Vector3 Ahead(Vector3 at, Vector3 speed, float distance, float his, int d)
    {
        speed.Y = 0;
        float run = speed.Length();
        if (!(run > 1.5f) || !(distance > 4) || !float.IsFinite(run)) return at;
        return at + speed * MathF.Min((distance - 4) / MathF.Max(his + run, 1), Foresight(d));
    }

    // How likely somebody is at a place who was last seen here and ran that way. 0: not worth a look.
    // caught: how often he has found somebody in there.
    public static float Hunch(Vector3 last, Vector3 way, Vector3 place, bool hideout, int caught)
    {
        var gap = place - last;
        if (MathF.Abs(gap.Y) > 9) return 0;
        // Another floor is a long way.
        float up = MathF.Abs(gap.Y) * 1.5f;
        gap.Y = way.Y = 0;
        float away = gap.Length() + up;
        if (away > 22) return 0;
        float near = 1 / (1 + away * away / 60);
        float ahead = way.Length() < .5f || gap.Length() < 1.5f ? .6f : .5f + .5f * MathF.Cos(GrandpaMind.Angle(way, gap) * MathF.PI / 180);
        return near * (.15f + ahead) * (hideout ? 1.6f : 1) * (1 + .7f * Math.Min(caught, 3));
    }

    // Which place comes next on his round: one he has not been to for long, and not where Granny is already.
    // Farther from her than that is no better: players keep away from her as well, and he does not know where they are.
    public static float Round(float since, float fromGranny, float roll) =>
        MathF.Min(since, 150) / 150 + MathF.Min(fromGranny, 12) / 12 + .5f * roll;
}
