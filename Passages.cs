using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using U = UnityEngine.Object;

namespace Orphans;

// A low way a player crawls along and the floor she walks on does not know: under the house, through a shaft.
// It has a mouth at either end, both on her floor.
internal sealed class Passage
{
    public Vector3[] Way;
    public float Length;
    public Vector3 Mouth(int end) => end == 0 ? Way[0] : Way[^1];

    // How far a point lies from the way.
    public float Off(Vector3 at)
    {
        float best = float.PositiveInfinity;
        for (int i = 1; i < Way.Length; i++)
        {
            var a = Way[i - 1];
            var d = Way[i] - a;
            float t = d.sqrMagnitude < .0001f ? 0 : Mathf.Clamp01(Vector3.Dot(at - a, d) / d.sqrMagnitude);
            best = Mathf.Min(best, (a + d * t - at).magnitude);
        }
        return best;
    }
}

// Everything of one crawl space a player can get to, dead ends as well, step by step. Whoever goes in after him
// finds the way to where he is and not only the one to the far mouth.
internal sealed class Burrow
{
    internal Vector3[] Cells;
    internal int[][] Next;
    internal bool[] Floor;   // a cell she could walk to as well
    internal (int Cell, Vector3 Spot)[] Ends;
    internal Bounds Area;
    int[] from;
    readonly Queue<int> queue = new();

    // The step somebody is on whose middle is here, or -1.
    internal int Cell(Vector3 at)
    {
        if (!Area.Contains(at)) return -1;
        int best = -1;
        float near = .81f;
        for (int i = 0; i < Cells.Length; i++)
        {
            var d = at - Cells[i];
            // The middle of somebody who crawls or stands there. Who stands on the table above it is not in it.
            if (d.y < -.6f || d.y > 1.5f) continue;
            float away = d.x * d.x + d.z * d.z;
            if (away >= near) continue;
            near = away;
            best = i;
        }
        return best;
    }

    // Down there, not on a floor she walks on.
    internal bool Inside(Vector3 at) => Cell(at) is var i && i >= 0 && !Floor[i];

    // The steps from one cell to another, without the first. shut: steps that turned out to be closed.
    internal bool Way(int a, int b, List<int> into, HashSet<(int, int)> shut = null)
    {
        into.Clear();
        if (a < 0 || b < 0) return false;
        from ??= new int[Cells.Length];
        Array.Fill(from, -1);
        from[b] = b;
        queue.Clear();
        queue.Enqueue(b);
        while (from[a] < 0 && queue.TryDequeue(out int i))
            foreach (int j in Next[i])
                if (from[j] < 0 && (shut == null || !shut.Contains((i, j)) && !shut.Contains((j, i)))) { from[j] = i; queue.Enqueue(j); }
        if (from[a] < 0) return false;
        for (int i = a; i != b;) into.Add(i = from[i]);
        return true;
    }

    // The mouths, the one closest to a cell first, and how many steps it is away.
    internal List<(int Steps, int End)> Reach(int cell)
    {
        var way = new List<int>();
        var steps = new List<(int, int)>();
        for (int e = 0; e < Ends.Length; e++) if (Way(cell, Ends[e].Cell, way)) steps.Add((way.Count, e));
        steps.Sort();
        return steps;
    }

    internal List<int> Mouths(int cell) => Reach(cell).ConvertAll(s => s.End);
}

// Somebody of theirs on such a way: bent down, off the walkable floor and back on it at the far mouth.
internal sealed class Crossing
{
    NavMeshAgent nav;
    Passage passage;
    Burrow hole;
    int next, step, end, own, home, last, aim;
    float look;
    readonly List<int> ahead = new();
    readonly HashSet<(int, int)> shut = new();
    internal bool Active => (passage != null || hole != null) && nav;
    internal Passage Way => passage;
    // After somebody, not only looking for them.
    internal bool Hunting => hole != null;
    internal bool Holds(Vector3 at) => hole != null ? hole.Cell(at) >= 0 : passage != null && passage.Off(at) < 2.4f;
    internal int Far { get; private set; }

    internal void Hunt(NavMeshAgent agent, Burrow burrow, int mouth, Vector3 prey)
    {
        nav = agent;
        passage = null;
        hole = burrow;
        home = mouth;
        own = aim = burrow.Ends[mouth].Cell;
        last = burrow.Cell(prey);
        look = 0;
        shut.Clear();
        ahead.Clear();
        if (nav.isOnNavMesh) nav.ResetPath();
        nav.updatePosition = false;
    }

    // One step after him. Without him: out by the mouth nearest to where he was. True when out again.
    internal bool Step(float speed, float dt, Vector3? prey)
    {
        if (hole == null) return Step(speed, dt);
        var body = nav.transform;
        var feet = body.position + Vector3.down * nav.baseOffset;
        int mouth = -1;
        if ((look -= dt) <= 0)
        {
            look = .2f;
            // The lid he lifted, the box he pushed away: open for whoever comes behind him as well.
            shut.RemoveWhere(e => !Passages.Closed(hole.Cells[e.Item1], hole.Cells[e.Item2]));
            int near = hole.Cell(feet + Vector3.up * .1f);
            if (near >= 0) own = near;
            int his = prey.HasValue ? hole.Cell(prey.Value) : -1;
            if (his >= 0) last = his;
            if (his < 0 || !hole.Way(own, his, ahead, shut))
            {
                // He is out, or behind something that is closed.
                foreach (int e in his < 0 && last >= 0 ? hole.Mouths(last) : new List<int> { home })
                    if (hole.Way(own, hole.Ends[e].Cell, ahead, shut)) { mouth = e; break; }
                if (mouth < 0) { Leave(); return true; }
            }
            Far = mouth;
            // Straight on as far as nothing stands between.
            aim = own;
            int at = own;
            foreach (int cell in ahead)
            {
                if (Passages.Closed(hole.Cells[at], hole.Cells[cell])) { shut.Add((at, cell)); look = 0; break; }
                if (aim != own && (Mathf.Abs(hole.Cells[cell].y - feet.y) > .3f || Passages.Closed(feet, hole.Cells[cell]) || (hole.Cells[cell] - feet).sqrMagnitude > 6)) break;
                aim = at = cell;
            }
        }
        // The mouth itself lies a little beside its cell.
        bool leaving = Far >= 0 && ahead.Count == 0;
        var to = leaving ? hole.Ends[Far].Spot : hole.Cells[aim];
        var way = to - feet;
        way.y = 0;
        if (way.sqrMagnitude > .01f) body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(way), 260 * dt);
        feet = Vector3.MoveTowards(feet, to, speed * dt);
        body.position = feet + Vector3.up * nav.baseOffset;
        if ((feet - to).sqrMagnitude > .0025f) return false;
        if (!leaving) { look = 0; return false; }
        Land(to);
        return true;
    }

    internal void Begin(NavMeshAgent agent, Passage way, int mouth)
    {
        nav = agent;
        hole = null;
        passage = way;
        Far = 1 - mouth;
        step = mouth == 0 ? 1 : -1;
        next = mouth == 0 ? 0 : way.Way.Length - 1;
        int free = Passages.Free(way, mouth);
        end = mouth == 0 ? free : way.Way.Length - 1 - free;
        if (nav.isOnNavMesh) nav.ResetPath();
        nav.updatePosition = false;
    }

    // True when he or she has come out at the other end.
    internal bool Step(float speed, float dt)
    {
        var body = nav.transform;
        var feet = body.position + Vector3.down * nav.baseOffset;
        var to = passage.Way[next];
        var ahead = to - feet;
        ahead.y = 0;
        if (ahead.sqrMagnitude > .01f) body.rotation = Quaternion.RotateTowards(body.rotation, Quaternion.LookRotation(ahead), 220 * dt);
        feet = Vector3.MoveTowards(feet, to, speed * dt);
        body.position = feet + Vector3.up * nav.baseOffset;
        if ((feet - to).sqrMagnitude > .0025f) return false;
        next += step;
        if (next == end && next >= 0 && next < passage.Way.Length)
        {
            // Shut. Back to where he or she came in.
            step = -step;
            next += step;
            Far = 1 - Far;
            end = -9;
        }
        if (next >= 0 && next < passage.Way.Length) return false;
        Land(passage.Mouth(Far));
        return true;
    }

    // Something ended it on the way: back on the floor at the nearer mouth.
    internal void Leave()
    {
        if (!Active) { passage = null; hole = null; return; }
        var at = nav.transform.position;
        if (hole != null)
        {
            var spot = hole.Ends[home].Spot;
            foreach (var e in hole.Ends) if ((e.Spot - at).sqrMagnitude < (spot - at).sqrMagnitude) spot = e.Spot;
            Land(spot);
            return;
        }
        Land((passage.Mouth(0) - at).sqrMagnitude < (passage.Mouth(1) - at).sqrMagnitude ? passage.Mouth(0) : passage.Mouth(1));
    }

    internal void Forget()
    {
        passage = null;
        hole = null;
        if (nav) nav.updatePosition = true;
    }

    void Land(Vector3 at)
    {
        passage = null;
        hole = null;
        if (nav.isActiveAndEnabled) nav.Warp(at);
        nav.updatePosition = true;
    }
}

// Feels its way through every crawl space of the house, a little at a time, and keeps those with a way out elsewhere.
internal static class Passages
{
    const float Step = .4f, Radius = .2f;
    const int Most = 3600;
    const int Solid = 1 | 1 << 17;

    // What comes off, opens or is pushed away during the game: the lid over the tunnel, hatches, doors, boxes.
    // The search looks through it, and whoever wants to go that way asks again then.
    static readonly Dictionary<int, bool> loose = new();
    static bool Loose(Collider c)
    {
        int id = c.GetInstanceID();
        if (loose.TryGetValue(id, out bool is_)) return is_;
        is_ = c.attachedRigidbody && !c.attachedRigidbody.isKinematic;
        foreach (string part in new[] { "Door", "door", "Lock", "Lucka", "Planka", "Kartong", "WoodenBox", "Chair", "Galler" })
            is_ |= c.name.Contains(part, StringComparison.Ordinal) || c.transform.parent && c.transform.parent.name.Contains(part, StringComparison.Ordinal);
        return loose[id] = is_;
    }

    // The first thing on the way that stays where it is.
    static bool Meets(Vector3 from, Vector3 way, float far, out RaycastHit hit)
    {
        hit = default;
        for (int i = 0; i < 6 && far > 0; i++)
        {
            if (!Physics.Raycast(from, way, out hit, far, Solid, QueryTriggerInteraction.Ignore)) return false;
            if (!Loose(hit.collider)) return true;
            float on = hit.distance + .02f;
            from += way * on;
            far -= on;
        }
        return false;
    }

    static bool Shut(Vector3 a, Vector3 b) => Meets(a, (b - a).normalized, (b - a).magnitude, out _);

    static bool Floor(Vector3 near, out Vector3 at) => Floor(near, 1.5f, out at);

    static bool Floor(Vector3 near, float deep, out Vector3 at)
    {
        at = near;
        if (!Meets(near + Vector3.up * .7f, Vector3.down, deep, out var hit) || hit.normal.y < .6f) return false;
        at = hit.point;
        foreach (var c in Physics.OverlapCapsule(at + Vector3.up * (Radius + .15f), at + Vector3.up * (1.05f - Radius), Radius, Solid, QueryTriggerInteraction.Ignore)) if (!Loose(c)) return false;
        return true;
    }

    static bool OnFloor(Vector3 at, out Vector3 spot)
    {
        spot = at;
        if (!NavMesh.SamplePosition(at, out var hit, .8f, -1)) return false;
        spot = hit.position;
        var d = hit.position - at;
        return d.x * d.x + d.z * d.z < .12f;
    }

    static int house;
    static IEnumerator<bool> search;
    static List<Passage> all = new();
    static List<Burrow> burrows = new();
    // The ways that lead somewhere else, for whoever searches the house. And every crawl space there is.
    internal static List<Passage> All => all;
    internal static List<Burrow> Burrows => burrows;

    // The crawl space somebody is in, off the floor the others walk on.
    internal static Burrow Holding(Vector3 at)
    {
        foreach (var b in burrows) if (b.Inside(at)) return b;
        return null;
    }

    // Where to go in after somebody: at the mouth that brings her to him soonest, the walk there and the crawl behind it
    // together. All round the house to the far end only pays when he is about to come out of it.
    internal static int Nearest(Burrow hole, Vector3 prey, Vector3 from, WalkWay way, NavMeshPath route, float run, float crawl, out float walk)
    {
        int best = -1;
        float soonest = float.PositiveInfinity;
        walk = 0;
        int his = hole.Cell(prey);
        foreach (var (least, end) in hole.Reach(his))
        {
            if (least * Step / crawl >= soonest) break;
            if (!way.Open(from, hole.Ends[end].Spot, route)) continue;
            float length = Length(route.corners);
            if (least * Step / crawl + length / run >= soonest) continue;
            // A mouth with a box or the lid behind it is none. She and he crawled in there, met it, came out again and
            // went away, with the other side wide open.
            int steps = Steps(hole, hole.Ends[end].Cell, his);
            if (steps < 0) continue;
            float inside = steps * Step / crawl;
            if (inside + length / run >= soonest) continue;
            soonest = inside + length / run;
            walk = length;
            best = end;
        }
        return best;
    }

    // How many steps it is from one cell to another round everything that is closed now, or -1.
    static int Steps(Burrow hole, int from, int to)
    {
        var shut = new HashSet<(int, int)>();
        var ahead = new List<int>();
        for (int tries = 0; tries < 60 && hole.Way(from, to, ahead, shut); tries++)
        {
            int at = from, closed = shut.Count;
            foreach (int cell in ahead)
            {
                if (Closed(hole.Cells[at], hole.Cells[cell])) shut.Add((at, cell));
                at = cell;
            }
            if (shut.Count == closed) return ahead.Count;
        }
        return -1;
    }

    // Something stands between two steps now: a lid, a hatch, a box.
    internal static bool Closed(Vector3 a, Vector3 b) => Physics.Linecast(a + Vector3.up * .55f, b + Vector3.up * .55f, Solid, QueryTriggerInteraction.Ignore);

    // Once for every house, however many ask. True as soon as the ways are known.
    internal static bool Known(EnemyAIGranny granny)
    {
        int id = granny.GetInstanceID();
        if (id != house)
        {
            house = id;
            all = new List<Passage>();
            burrows = new List<Burrow>();
            search = Find(all, burrows);
        }
        if (search == null) return true;
        try { if (search.MoveNext() && search.Current) return false; }
        catch (Exception e)
        {
            all.Clear();
            burrows.Clear();
            Plugin.Output.LogWarning("The crawl ways: " + e);
        }
        search = null;
        return true;
    }

    // How many places of the way can be reached from one mouth. The lid of the tunnel or a door may be shut.
    internal static int Free(Passage p, int mouth)
    {
        Vector3 At(int i) => p.Way[mouth == 0 ? i : p.Way.Length - 1 - i] + Vector3.up * .55f;
        for (int i = 1; i < p.Way.Length; i++)
            if (Physics.Linecast(At(i - 1), At(i), Solid, QueryTriggerInteraction.Ignore)) return i;
        return p.Way.Length;
    }

    // A few steps in are worth it, even if it goes no further.
    internal static bool Open(Passage p, int mouth)
    {
        int free = Free(p, mouth);
        return free == p.Way.Length || free > 1 && Vector3.Distance(p.Mouth(mouth), p.Way[mouth == 0 ? free - 1 : p.Way.Length - free]) > 2.5f;
    }

    internal static IEnumerator<bool> Find(List<Passage> found, List<Burrow> holes)
    {
        var seeds = new List<Vector3>();
        void Seeds<T>() where T : MonoBehaviour
        {
            foreach (var t in U.FindObjectsOfType<T>(true))
            {
                var area = t.GetComponent<Collider>();
                if (area && t.gameObject.activeInHierarchy) seeds.Add(area.bounds.center);
            }
        }
        Seeds<crawlHoleTrigger>(); Seeds<crawlVentilTrumma>(); Seeds<hideTrigger>();
        loose.Clear();
        var known = new HashSet<(int, int, int)>();
        var route = new NavMeshPath();
        int work = 0;
        foreach (var seed in seeds)
        {
            yield return true;
            if (!Floor(seed - Vector3.up * .4f, 3.8f, out var first)) continue;
            var origin = first;
            (int, int, int) Key(int x, int z, float y) => (Mathf.RoundToInt(origin.x / Step) + x, Mathf.RoundToInt(origin.z / Step) + z, Mathf.RoundToInt(y / 1.2f));
            if (known.Contains(Key(0, 0, first.y))) continue;
            var cells = new List<(Vector3 At, int From, int X, int Z)> { (first, -1, 0, 0) };
            var seen = new Dictionary<(int, int, int), int> { [Key(0, 0, first.y)] = 0 };
            var beside = new List<List<int>> { new() };
            var floors = new HashSet<int>();
            var mouths = new List<(int Cell, Vector3 Spot)>();
            for (int i = 0; i < cells.Count && cells.Count < Most; i++)
            {
                if (++work % 24 == 0) yield return true;
                var (at, from, x, z) = cells[i];
                if (OnFloor(at, out var spot)) { mouths.Add((i, spot)); floors.Add(i); if (i > 0) continue; }
                foreach (var (dx, dz) in new[] { (1, 0), (-1, 0), (0, 1), (0, -1) })
                {
                    var next = new Vector3(at.x + dx * Step, at.y, at.z + dz * Step);
                    if (!Floor(next, out var floor) || Mathf.Abs(floor.y - at.y) > .55f) continue;
                    var key = Key(x + dx, z + dz, floor.y);
                    if (seen.TryGetValue(key, out int there))
                    {
                        if (there == i || beside[i].Contains(there) || Mathf.Abs(cells[there].At.y - at.y) > .55f ||
                            Shut(at + Vector3.up * .6f, cells[there].At + Vector3.up * .6f)) continue;
                        beside[i].Add(there);
                        beside[there].Add(i);
                        continue;
                    }
                    if (Shut(at + Vector3.up * .6f, floor + Vector3.up * .6f)) continue;
                    beside[i].Add(cells.Count);
                    beside.Add(new List<int> { i });
                    seen[key] = cells.Count;
                    cells.Add((floor, i, x + dx, z + dz));
                }
            }
            known.UnionWith(seen.Keys);
            // One mouth for every place she could come out at, the nearest first.
            var ends = new List<(int Cell, Vector3 Spot)>();
            foreach (var mouth in mouths)
                if (!ends.Exists(e => (e.Spot - mouth.Spot).sqrMagnitude < 12)) ends.Add(mouth);
            if (ends.Count > 0 && floors.Count < cells.Count)
            {
                var area = new Bounds(first, Vector3.zero);
                foreach (var cell in cells) area.Encapsulate(cell.At);
                area.Expand(new Vector3(2, 5, 2));
                var walks = new bool[cells.Count];
                foreach (int i in floors) walks[i] = true;
                holes.Add(new Burrow { Cells = cells.ConvertAll(c => c.At).ToArray(), Next = beside.ConvertAll(b => b.ToArray()).ToArray(), Floor = walks, Ends = ends.ToArray(), Area = area });
            }
            for (int a = 0; a < ends.Count; a++)
                for (int b = a + 1; b < ends.Count; b++)
                {
                    yield return true;
                    var way = Join(cells, ends[a], ends[b]);
                    float length = Length(way);
                    if (length < 4) continue;
                    bool open = NavMesh.CalculatePath(ends[a].Spot, ends[b].Spot, -1, route) && route.status == NavMeshPathStatus.PathComplete;
                    if (open && Length(route.corners) < length * 1.4f + 4) continue;
                    found.Add(new Passage { Way = way, Length = length });
                }
        }
        // The short ones first, and no more than anybody needs.
        found.Sort((a, b) => a.Length.CompareTo(b.Length));
        for (int i = found.Count - 1; i >= 0; i--)
            for (int j = 0; j < i; j++)
            {
                bool Same(int s, int t) => (found[i].Mouth(s) - found[j].Mouth(t)).sqrMagnitude < 25;
                if (Same(0, 0) && Same(1, 1) || Same(0, 1) && Same(1, 0)) { found.RemoveAt(i); break; }
            }
        yield return false;
    }

    static float Length(IList<Vector3> way)
    {
        float sum = 0;
        for (int i = 1; i < way.Count; i++) sum += Vector3.Distance(way[i - 1], way[i]);
        return sum;
    }

    // Both ends lead back to the cell the search began with. Where their ways meet, the detour is left out.
    static Vector3[] Join(List<(Vector3 At, int From, int X, int Z)> cells, (int Cell, Vector3 Spot) a, (int Cell, Vector3 Spot) b)
    {
        var up = new List<int>();
        for (int i = a.Cell; i >= 0; i = cells[i].From) up.Add(i);
        var down = new List<int>();
        for (int i = b.Cell; i >= 0; i = cells[i].From) down.Add(i);
        while (up.Count > 1 && down.Count > 1 && up[^2] == down[^2]) { up.RemoveAt(up.Count - 1); down.RemoveAt(down.Count - 1); }
        down.RemoveAt(down.Count - 1);
        down.Reverse();
        var way = new List<Vector3> { a.Spot };
        foreach (int i in up) way.Add(cells[i].At);
        foreach (int i in down) way.Add(cells[i].At);
        way.Add(b.Spot);
        // Straight on wherever nothing stands between.
        var smooth = new List<Vector3> { way[0] };
        for (int i = 0; i < way.Count - 1;)
        {
            int far = i + 1;
            for (int j = Mathf.Min(way.Count - 1, i + 14); j > far; j--) if (Straight(way[i], way[j])) { far = j; break; }
            smooth.Add(way[far]);
            i = far;
        }
        return smooth.ToArray();
    }

    static bool Straight(Vector3 a, Vector3 b)
    {
        var d = b - a;
        if (Mathf.Abs(d.y) > .3f) return false;
        for (float s = Step; s < d.magnitude; s += Step)
            if (!Floor(a + d.normalized * s, out var at) || Mathf.Abs(at.y - (a.y + d.y * s / d.magnitude)) > .2f) return false;
        return !Shut(a + Vector3.up * .65f, b + Vector3.up * .65f);
    }
}
