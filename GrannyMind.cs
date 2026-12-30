using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;

namespace Orphans;

internal enum PlaceKind : byte { Open, Hide, Hole }
internal readonly record struct Place(Vector3 At, PlaceKind Kind);
internal readonly record struct Way(int A, int B, float Length);

internal sealed class GrannyMap
{
    internal readonly record struct Edge(int To, float Length, Vector3 Direction);
    readonly Place[] places;
    readonly Edge[][] edges;
    readonly int[][] sees;
    readonly PriorityQueue<int,float> queue;

    public GrannyMap(Place[] places, Way[] ways, int[][] sees)
    {
        this.places = places;
        this.sees = new int[Count][];
        edges = new Edge[Count][];
        queue = new(ways.Length+1);
        var degree = new int[Count];
        foreach (var way in ways) { degree[way.A]++; degree[way.B]++; }
        for (int i=0; i<Count; i++)
        {
            edges[i] = new Edge[degree[i]];
            var view = sees[i] ?? Array.Empty<int>();
            if (places[i].Kind==PlaceKind.Open && Array.IndexOf(view,i)<0)
            {
                this.sees[i] = new int[view.Length+1];
                view.CopyTo(this.sees[i],0);
                this.sees[i][view.Length] = i;
            }
            else this.sees[i] = view;
        }
        foreach (var (a,b,length) in ways)
        {
            var delta = places[b].At-places[a].At;
            var dir = delta.LengthSquared()>0 ? Vector3.Normalize(delta) : Vector3.Zero;
            edges[a][--degree[a]] = new(b,length,dir);
            edges[b][--degree[b]] = new(a,length,-dir);
        }
    }

    public int Count => places.Length;
    public Place this[int i] => places[i];
    public ReadOnlySpan<int> Sees(int i) => sees[i];
    internal ReadOnlySpan<Edge> Exits(int i) => edges[i];

    internal float DistanceSquared(int i, Vector3 p)
    {
        var d = places[i].At-p;
        d.Y *= 4;
        return d.LengthSquared();
    }

    public int Nearest(Vector3 p, bool open = false)
    {
        int best = -1;
        float nearest = float.PositiveInfinity;
        for (int i=0; i<Count; i++)
        {
            if (open && places[i].Kind!=PlaceKind.Open) continue;
            float d = DistanceSquared(i,p);
            if (d<nearest) { nearest=d; best=i; }
        }
        return best;
    }

    public void Distances(int from, float[] into, bool[] closed = null)
    {
        Array.Fill(into,float.PositiveInfinity);
        if ((uint)from>=Count) return;
        into[from] = 0;
        queue.Enqueue(from,0);
        while (queue.TryDequeue(out int i,out float d))
        {
            if (d>into[i]) continue;
            foreach (var edge in edges[i])
            {
                int j = edge.To;
                if (closed!=null && closed[j] || d+edge.Length>=into[j]) continue;
                into[j] = d+edge.Length;
                queue.Enqueue(j,into[j]);
            }
        }
    }
}

// How clever she is. Her legs are the game's own on every difficulty, the head makes the difference.
internal sealed class GrannySkill
{
    public float Walk { get; set; } = 2.3f;
    public float Check { get; set; } = .18f;   // how sure she must be before she looks into a hiding place
    public float Memory { get; set; } = 45;    // seconds a trail keeps her busy
    public float Ears { get; set; } = 1;       // how far she hears steps
    public float Comb { get; set; } = .5f;     // how often she looks through a room where something fell
    public int Most { get; set; } = 3;         // how many places of it
    public float Feint { get; set; }           // how often she only pretends to leave
    public float Crouch { get; set; }          // how often she bends down and goes in
    public float Behind { get; set; }          // how often she turns round to see who follows
    public bool Cuts { get; set; } = true;     // whether she heads somebody off
    public float Crawl { get; set; } = 2.9f;   // how fast she crawls after somebody. Bent down a player makes 2.5

    // 0 Normal, 1 Easy, 2 Hard, 3 Extreme
    public static GrannySkill For(int difficulty) => difficulty switch
    {
        1 => new() { Check = .3f, Memory = 32, Ears = .75f, Comb = .35f, Most = 2, Feint = .12f, Crouch = .2f, Behind = .2f, Cuts = false, Crawl = 2.3f },
        2 => new() { Check = .13f, Memory = 60, Ears = 1.1f, Comb = .75f, Most = 4, Feint = .35f, Crouch = .55f, Behind = .5f, Crawl = 3.3f },
        3 => new() { Check = .09f, Memory = 80, Ears = 1.25f, Comb = .92f, Most = 6, Feint = .5f, Crouch = .75f, Behind = .7f, Crawl = 4.2f },
        _ => new() { Comb = .55f, Most = 3, Feint = .22f, Crouch = .35f, Behind = .35f, Ears = .95f }
    };
}

internal enum Mood : byte { Patrol, Search, Certain }
internal readonly record struct Plan(int Place, bool Look, float Chance, Mood Mood);

internal sealed class GrannyMind
{
    sealed class Player
    {
        public float[] Mass;
        public Vector3 Direction;
        public bool Hiding;
        public double SinceSeen;
        public double Support;
        public Player(int count) => Mass = new float[count];
    }

    readonly GrannyMap map;
    readonly GrannySkill skill;
    readonly Player[] players = new Player[32];
    readonly float[] interest, distance, chance, flow;
    readonly double[] similarity;
    float[] next;
    readonly double[] visited;
    int living, previous=-1, checkedPlace=-1;
    double age, clock;
    // Seconds until a room she has been to is worth another walk, and how far one visit reaches.
    const double Rest = 75;
    const float Room = 6;

    public GrannyMind(GrannyMap map, GrannySkill skill = null)
    {
        this.map = map;
        this.skill = skill ?? new GrannySkill();
        int n = map.Count;
        interest = new float[n];
        visited = new double[n];
        Array.Fill(interest,1);
        distance = new float[n];
        chance = new float[n];
        similarity = new double[n];
        next = new float[n];
        int degree = 0;
        for (int i=0; i<n; i++) degree = Math.Max(degree,map.Exits(i).Length);
        flow = new float[degree];
        for (int s=0; s<players.Length; s++) players[s] = new Player(n);
        Begin(0);
    }

    public void Interest(int place, float weight) => interest[place] = Math.Clamp(weight,.2f,6);

    public void Begin(int players)
    {
        living = 0;
        previous = checkedPlace = -1;
        age = double.PositiveInfinity;
        Array.Fill(visited,double.NegativeInfinity);
        for (int s=0; s<this.players.Length; s++)
            if ((players & (1<<s))!=0) Join(s);
            else Leave(s);
    }

    public void Join(int slot)
    {
        if ((living & (1<<slot))!=0) return;
        living |= 1<<slot;
        Reset(players[slot]);
    }

    public void Leave(int slot)
    {
        living &= ~(1<<slot);
        Array.Clear(players[slot].Mass);
    }

    void Reset(Player player)
    {
        player.SinceSeen = double.PositiveInfinity;
        player.Direction = default;
        var p = player.Mass;
        double sum = 0;
        for (int i=0; i<p.Length; i++)
        {
            p[i] = map[i].Kind==PlaceKind.Hole ? 0 : interest[i];
            sum += p[i];
        }
        if (sum==0 && p.Length>0) Array.Fill(p,1f/p.Length);
        else if (sum>0) Scale(p,sum);
    }

    static void Scale(float[] p, double sum)
    {
        float factor = (float)(1/sum);
        for (int i=0; i<p.Length; i++) p[i] *= factor;
    }

    public float Chance(int slot, int place) => players[slot].Mass[place];

    public float Chance(int place)
    {
        float sum = 0;
        for (uint bits=(uint)living; bits!=0; bits&=bits-1)
            sum += players[BitOperations.TrailingZeroCount(bits)].Mass[place];
        return sum;
    }

    public float Freshness => age+1e-6<skill.Memory ? (float)(1-age/skill.Memory) : 0;

    void Evidence()
    {
        age = 0;
        checkedPlace = -1;
        // Something new makes the rooms she has just left worth a look again, only not the best ones.
        for (int i=0; i<visited.Length; i++) visited[i] = Math.Min(visited[i],clock-.7*Rest);
    }

    public void Seen(int slot, Vector3 at, Vector3 velocity)
    {
        int place = map.Nearest(at,true);
        if (place<0 || (living & (1<<slot))==0) return;
        var player = players[slot];
        Locate(player,place);
        player.Hiding = false;
        player.SinceSeen = 0;
        player.Direction = velocity.LengthSquared()>.001f ? Vector3.Normalize(velocity) : default;
    }

    public void Hid(int slot, int place)
    {
        if ((living & (1<<slot))==0) return;
        var player = players[slot];
        Locate(player,place);
        player.Hiding = true;
    }

    void Locate(Player player, int place)
    {
        Array.Clear(player.Mass);
        player.Mass[place] = 1;
        Evidence();
    }

    public void Advance(float dt)
    {
        if (!(dt>0)) return;
        age += dt;
        clock += dt;
        int steps = (int)Math.Ceiling(dt*10);
        float step = dt/steps;
        for (uint bits=(uint)living; bits!=0; bits&=bits-1)
        {
            var player = players[BitOperations.TrailingZeroCount(bits)];
            for (int i=0; i<steps; i++)
            {
                Spread(player,step);
                player.SinceSeen += step;
            }
            // Roundoff can accumulate over thousands of frames between sightings.
            Normalize(player);
        }
    }

    void Spread(Player player, float dt)
    {
        bool fleeing = !player.Hiding && player.SinceSeen<5-1e-6;
        var direction = fleeing ? player.Direction : default;
        float travel = (fleeing ? 6 : 1.4f)*dt;
        var p = player.Mass;
        Array.Clear(next);
        for (int i=0; i<p.Length; i++)
        {
            if (p[i]==0) continue;
            var exits = map.Exits(i);
            float weight=0, rate=0;
            for (int k=0; k<exits.Length; k++)
            {
                ref readonly var edge = ref exits[k];
                int j = edge.To;
                float heading = 1+.9f*Vector3.Dot(direction,edge.Direction);
                float w = interest[j]*heading*heading;
                bool hide = map[j].Kind==PlaceKind.Hide;
                if (hide && fleeing) w *= 2;
                weight += w;
                flow[k] = w*(hide ? (fleeing ? .65f : .3f) : 1)/Math.Max(.001f,edge.Length);
                rate += flow[k];
            }
            // A short step through a doorway can consume the whole share, never more.
            if (rate>0)
            {
                float speed = map[i].Kind==PlaceKind.Open ? travel : travel*.08f;
                float scale = p[i]*Math.Min(speed/weight,1/rate);
                for (int k=0; k<exits.Length; k++) next[exits[k].To] += scale*flow[k];
                next[i] += Math.Max(0,p[i]-scale*rate);
            }
            else next[i] += p[i];
        }
        player.Mass = next;
        next = p;
    }

    void Normalize(Player player)
    {
        double sum = 0;
        foreach (float mass in player.Mass) sum += mass;
        if (sum<1e-12) Reset(player);
        else Scale(player.Mass,sum);
    }

    public void Empty(int place, float share = .97f)
    {
        share = Math.Clamp(share,0,1);
        if (previous==place && share>=.9f) { checkedPlace = place; Visit(place); }
        for (uint bits=(uint)living; bits!=0; bits&=bits-1)
        {
            var player = players[BitOperations.TrailingZeroCount(bits)];
            player.Mass[place] *= 1-share;
            Normalize(player);
        }
    }

    // The caller stays with the place she was already walking to.
    public void Keep(int place) => previous = place;

    // Without this the odds drift back into the room she just left and she walks to and fro
    // between two near places. Whatever lies within a few steps of a visit counts as visited.
    void Visit(int place)
    {
        visited[place] = clock;
        foreach (int i in map.Sees(place))
            if (Vector3.Distance(map[i].At,map[place].At)<Room) visited[i] = clock;
    }

    public void Looked(int place, bool canSeeInside)
    {
        Visit(place);
        Empty(place,canSeeInside ? 1 : .65f);
        checkedPlace = place;
    }

    public void Trace(Vector3 at, float age)
    {
        if (age>=0 && age<60) Heard(at,2+age*1.1f,.8f-.65f*(age/60));
    }

    public void Heard(Vector3 at, float spread, float weight)
    {
        if (living==0 || map.Count==0 || !(weight>0)) return;
        weight = Math.Min(weight,1);
        double variance = Math.Max(1e-6,(double)spread*spread);
        double area = 0;
        for (int i=0; i<map.Count; i++)
        {
            similarity[i] = Math.Exp(-map.DistanceSquared(i,at)/(2*variance));
            area += similarity[i];
        }
        if (area==0)
        {
            similarity[map.Nearest(at)] = 1;
            area = 1;
        }

        Player likely = null;
        double total = 0;
        for (uint bits=(uint)living; bits!=0; bits&=bits-1)
        {
            var player = players[BitOperations.TrailingZeroCount(bits)];
            if (player.SinceSeen<1-1e-6) continue;
            double support = 0;
            for (int i=0; i<map.Count; i++) support += player.Mass[i]*similarity[i];
            player.Support = support;
            total += support;
            if (likely==null || support>likely.Support) likely=player;
        }
        if (likely==null) return;
        Evidence();
        for (uint bits=(uint)living; bits!=0; bits&=bits-1)
        {
            var player = players[BitOperations.TrailingZeroCount(bits)];
            if (player.SinceSeen<1-1e-6 || player.Support==0) continue;
            // Mix the posterior with the prior in proportion to who could have made the sound.
            double share = player.Support/total;
            double normal = 1-weight+weight*player.Support;
            var p = player.Mass;
            for (int i=0; i<p.Length; i++)
            {
                double likelihood = 1-weight+weight*similarity[i];
                p[i] = (float)(p[i]*(1-share)+p[i]*share*likelihood/normal);
            }
        }
        // Multiplication alone cannot recover a lost trail where the prior was zero.
        if (likely.Support<.01)
        {
            var p = likely.Mass;
            double add = weight*.6;
            for (int i=0; i<p.Length; i++) p[i] = (float)((1-add)*p[i]+add*(similarity[i]/area));
        }
    }

    // The hiding places around, one after the other the way somebody walks who looks through a room.
    // The ones she suspects come earlier.
    public void Comb(int from, float reach, int most, List<int> into, bool[] closed = null)
    {
        into.Clear();
        if ((uint)from>=map.Count) return;
        map.Distances(from,distance,closed);
        var at = map[from].At;
        while (into.Count<most)
        {
            int best = -1;
            float low = float.PositiveInfinity;
            for (int i=0; i<map.Count; i++)
            {
                if (map[i].Kind==PlaceKind.Open || !(distance[i]<=reach) || closed!=null && closed[i] || into.Contains(i)) continue;
                var d = map[i].At-at;
                float away = into.Count==0 ? distance[i] : d.Length()+3*Math.Abs(d.Y);
                float cost = (away+4)/(1+8*Chance(i));
                if (cost<low) { low=cost; best=i; }
            }
            if (best<0) return;
            into.Add(best);
            at = map[best].At;
        }
    }

    // A place out of sight, a few steps away, to wait until somebody thinks she is gone. Or -1.
    public int Lurk(int from, bool[] closed = null)
    {
        if ((uint)from>=map.Count) return -1;
        map.Distances(from,distance,closed);
        int best = -1;
        for (int i=0; i<map.Count; i++)
        {
            if (map[i].Kind!=PlaceKind.Open || !(distance[i] is >= 7 and <= 20) || closed!=null && closed[i]) continue;
            if (map.Sees(from).IndexOf(i)>=0 || map.Sees(i).IndexOf(from)>=0) continue;
            if (best<0 || distance[i]<distance[best]) best = i;
        }
        return best;
    }

    public Plan Next(int from, bool[] closed = null)
    {
        var mood = Freshness>0 ? Mood.Search : Mood.Patrol;
        map.Distances(from,distance,closed);
        Array.Clear(chance);
        for (uint bits=(uint)living; bits!=0; bits&=bits-1)
        {
            var p = players[BitOperations.TrailingZeroCount(bits)].Mass;
            for (int i=0; i<p.Length; i++) chance[i] += p[i];
        }

        // Somebody she sees and the game does not let her run after, on the floor above for example. She
        // goes to him. The best view of him is no reason to stay where she is.
        int seen = -1;
        for (uint bits=(uint)living; bits!=0; bits&=bits-1)
        {
            var player = players[BitOperations.TrailingZeroCount(bits)];
            if (player.Hiding || player.SinceSeen>1) continue;
            int at = Array.IndexOf(player.Mass,player.Mass.Max());
            if (at==from || !float.IsFinite(distance[at]) || closed!=null && closed[at]) continue;
            if (seen<0 || distance[at]<distance[seen]) seen = at;
        }
        if (seen>=0) { previous = seen; return new(seen,map[seen].Kind!=PlaceKind.Open,chance[seen],Mood.Search); }

        int best=-1;
        float high=0, old=0, gain=0, oldGain=0;
        for (int i=0; i<map.Count; i++)
        {
            if (!float.IsFinite(distance[i]) || closed!=null && closed[i]) continue;
            var kind = map[i].Kind;
            float value = chance[i];
            bool certain = kind==PlaceKind.Hide && value>=.6f;
            if (certain && mood!=Mood.Certain)
            {
                mood = Mood.Certain;
                high = old = 0;
            }
            if (mood==Mood.Certain && !certain) continue;
            float seconds = distance[i]/skill.Walk+2.2f;
            if (kind==PlaceKind.Hide)
            {
                if (!certain && value<skill.Check) continue;
                seconds += 2;
            }
            else if (kind==PlaceKind.Open)
            {
                value = 0;
                foreach (int j in map.Sees(i)) value += chance[j];
            }
            float score = value/seconds;
            if (kind==PlaceKind.Hole) score *= .5f;
            if (!certain && i==checkedPlace) score *= .05f;
            double rest = (clock-visited[i])/Rest;
            if (!certain && rest<1) score *= (float)(.02+.98*rest*rest);
            if (i==previous) { old=score; oldGain=value; }
            if (score>high) { best=i; high=score; gain=value; }
        }
        if (old>0 && high<1.25f*old) { best=previous; gain=oldGain; }
        previous = best;
        return new(best,best>=0 && map[best].Kind!=PlaceKind.Open,gain,mood);
    }
}
