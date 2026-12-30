using System;
using System.Numerics;
using Orphans;

static class GrandpaWitsTests
{
    static void Check(bool ok, string what) { if (!ok) throw new Exception(what); }

    internal static void Run()
    {
        int[] rising = { 1, 0, 2, 3 };
        for (int i = 1; i < 4; i++)
        {
            int less = rising[i - 1], more = rising[i];
            Check(GrandpaWits.Places(more) > GrandpaWits.Places(less) && GrandpaWits.Look(more) < GrandpaWits.Look(less) &&
                GrandpaWits.Foresight(more) > GrandpaWits.Foresight(less) && GrandpaWits.Across(5, more) < GrandpaWits.Across(5, less) &&
                GrandpaWits.Haste(more) > GrandpaWits.Haste(less) && GrandpaWits.Memory(more) > GrandpaWits.Memory(less) &&
                GrandpaWits.Trail(more) > GrandpaWits.Trail(less), "Clever Grandpa's difficulty out of order at " + more);
        }
        foreach (int d in rising) Check(GrandpaWits.Crawl(d) is > 2 and < 4.5f, "Crawls too fast or not at all at " + d);
        // He used to lose people far too quickly: he keeps after them for longer than the ordinary one, and the time they
        // need out of the tunnel before him is not enough to be rid of him.
        foreach (int d in rising) Check(GrandpaWits.Memory(d) >= GrandpaMind.Memory(d) * 1.4f && GrandpaWits.Trail(d) > GrandpaWits.Memory(d), "Forgets too soon at " + d);
        foreach (int d in rising) Check(GrandpaWits.Haste(d) < GrandpaMind.ChaseSpeed(d) * 1.2f && GrandpaWits.Across(5, d) > 0, "Too fast or too good a shot");

        // Ahead of whoever runs, never behind them, and straight at them from close by.
        var at = new Vector3(10, 0, 0);
        var ahead = GrandpaWits.Ahead(at, new(0, 0, 6), 12, 4, 0);
        Check(ahead.Z is > 1 and <= 5.5f && ahead.X == 10, "Ahead " + ahead);
        Check(GrandpaWits.Ahead(at, new(0, 0, 6), 3, 4, 0) == at && GrandpaWits.Ahead(at, new(0, 0, 1), 12, 4, 0) == at, "Runs past somebody");
        Check(GrandpaWits.Ahead(at, new(float.NaN, 0, 0), 12, 4, 0) == at, "Runs nowhere");

        // The hiding place on the way they ran, before the one behind them, and rather one that has worked before.
        Vector3 last = default, way = new(0, 0, 5);
        float front = GrandpaWits.Hunch(last, way, new(1, 0, 8), true, 0), back = GrandpaWits.Hunch(last, way, new(1, 0, -8), true, 0);
        Check(front > 3 * back && back > 0, "Looks behind them " + front + " " + back);
        Check(front > GrandpaWits.Hunch(last, way, new(1, 0, 8), false, 0), "A room before a bed");
        Check(GrandpaWits.Hunch(last, way, new(1, 0, 8), true, 2) > front, "Forgets where he found somebody");
        Check(GrandpaWits.Hunch(last, way, new(0, 0, 40), true, 3) == 0 && GrandpaWits.Hunch(last, way, new(0, 12, 2), true, 3) == 0, "Searches the whole house");
        Check(GrandpaWits.Hunch(last, way, new(0, 7, 8), true, 0) < front, "The floor above is as near");

        Check(GrandpaWits.Round(150, 5, .5f) > GrandpaWits.Round(20, 5, .5f) && GrandpaWits.Round(60, 28, .5f) > GrandpaWits.Round(60, 3, .5f), "His round");
        // Whoever keeps away from Granny must not find him waiting at the other end every time.
        Check(GrandpaWits.Round(60, 40, .5f) == GrandpaWits.Round(60, 13, .5f), "Drawn to the far end of the house");
        Console.WriteLine("PASS clever Grandpa thinks ahead");
    }
}
