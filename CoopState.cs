using System;
using System.Collections.Generic;
namespace Orphans;

// Slot zero is the host. Zero in a pursuit field means nobody is being chased.
internal static class CoopState
{
    static int Encode(int slot) => (uint)slot < Frame.MaxPlayers ? slot + 1 : 0;
    public static ushort Hunts(int granny, int spider) => (ushort)(Encode(granny) | (Encode(spider) << 4));
    // The effects of a hit play on the host's screen for every player Granny catches. They belong to
    // this player only if nobody else was being caught while they lasted.
    public static bool OwnEffect(bool playing, bool mine, bool somebodyElse, ref bool foreign)
    {
        if (!playing || mine) foreign = false;
        else if (somebodyElse) foreign = true;
        return playing && !foreign;
    }

    // Somebody in the spider's attic draws it when the one it has in mind is outside or much farther away.
    public static bool Tempts(bool inside, float distance, bool otherInside, float otherDistance) =>
        otherInside && (!inside || otherDistance < distance * .75f);

    public static int Hunted(int targets, bool spider)
    {
        int slot = ((targets >> (spider ? 4 : 0)) & 15) - 1;
        return slot < Frame.MaxPlayers ? slot : -1;
    }

    // Comparing visibility separately keeps map size out of the ordering.
    // A small distance advantage prevents switching between adjacent players.
    public static (int visibility, float distance) SightRank(bool clear, bool forward, float squaredDistance, bool current) =>
        ((clear ? 0 : 2) + (forward ? 0 : 1), squaredDistance * (current ? .82f : 1f));

    // The game takes any touch for a touch by the player Granny watches. In a room that can be somebody
    // else, or the body of the host who is already out: she turned to a player at the other end of the
    // house and back again, many times a second.
    public static Touched Touch(int who, int watched, bool eligible, bool busy) =>
        who == watched && who >= 0 ? Touched.Native : eligible && !busy ? Touched.Turn : Touched.Ignore;

    // What ben OE does at a door, copied from Granny: she rattles a locked room door
    // for two seconds and breaks the lock after four. The other locks stop her.
    public static DoorWork AtDoor(string tag, float waited) => tag switch
    {
        "innerdoorClosed" or "smalldoorClosed" => DoorWork.Open,
        "innerdoorLocked" => waited <= 2 ? DoorWork.Rattle : waited < 4 ? DoorWork.Wait : DoorWork.Open,
        "smalldoorLocked" or "steeldoorLocked" or "prisondoorlocked" or "bastudoorLocked" => DoorWork.Shut,
        _ => DoorWork.None
    };

    static bool StrikeHeight(float y) => y >= -.25f && y <= 1.95f;
    public static bool WithinStrike(float x,float y,float z,float reach=1.65f) =>
        x*x+z*z <= reach*reach && StrikeHeight(y);
    // A guest sees ben OE where he was a moment ago and walks into him there.
    public static bool Touches(float x,float y,float z,bool remote=false) =>
        WithinStrike(x,y,z,remote ? 1.5f : 1.2f);
    public static bool InSwing(float x,float y,float z) =>
        x*x+z*z < 3.2f*3.2f && StrikeHeight(y);

    public static bool EncounterTarget(Frame f, int slot)
    {
        if (!f.BenOE || f.Stage != Phase.Play || !f.Alive(slot) || (f.Riders & (1 << slot)) != 0) return false;
        var p = f.Players[slot];
        // Hand lights are not items. Only what others can see in the right hand counts.
        return p.Ready && !p.Hidden && p.FieldOfView > 0 && (p.LightFlags & (8 | 16)) == 0 &&
            (p.Held & ~(HandState.LeftItems | HandState.HandExtras)) != 0;
    }

    // A late order to leave a bed must not reach a new hiding place. The car can move.
    public static bool SameHide(Pose seen, Pose here, bool riding)
    {
        if (riding || seen.Flags != 0) return riding && seen.Flags == 1;
        float x = seen.X - here.X, y = seen.Y - here.Y, z = seen.Z - here.Z;
        return x*x + y*y + z*z <= 25;
    }

    public static bool MayTake(int owner, bool consumed, ushort revision, ushort request) =>
        owner == -1 && !consumed && request == revision;

    // The other computers close the connection when a coordinate lies outside these limits.
    public static float Within(float value, float limit) => float.IsNaN(value) ? 0 : Math.Clamp(value, -limit, limit);

    // A dropped item may fall down the stairs or roll for a moment. It never walks away.
    public static bool MaySettle(float now, float until, float x, float y, float z) =>
        now <= until && x * x + z * z <= 100 && y <= 3;

    // Someone went down while using an item. When the change it was meant for has just been
    // refused, the item is not spent either. The item always follows that change at once.
    public static bool ReturnsItem(bool alive, float now, float refused, float accepted) =>
        !alive && refused > 0 && now - refused < 1 && (accepted <= 0 || now - accepted > .5f);

    public static bool MayRelease(int owner, int sender, ushort revision, ushort request) =>
        owner >= 0 && owner == sender && request == unchecked((ushort)(revision + 1));
}

// Only a competing write can leave the sender looking at an older value.
internal sealed class RecentWrites
{
    readonly Dictionary<(Op, uint), (int Slot, float Until, float OtherUntil)> writes = new();

    public bool Record(Op kind, uint id, int slot, float now)
    {
        float other = 0;
        if (writes.TryGetValue((kind, id), out var last))
            other = last.Slot == slot ? last.OtherUntil : last.Until;
        writes[(kind, id)] = (slot, now + 2, other);
        return now < other;
    }
}

// Keeps the places of a patrol an even distance apart on every floor.
internal sealed class PatrolSpread
{
    readonly List<(float X, float Y, float Z)> places = new();
    public int Count => places.Count;
    public bool Add(float x, float y, float z)
    {
        if (!Free(x, y, z)) return false;
        places.Add((x, y, z));
        return true;
    }
    public bool Free(float x, float y, float z)
    {
        foreach (var p in places)
        {
            float dx = p.X - x, dz = p.Z - z;
            if (Math.Abs(p.Y - y) < 2.5f && dx * dx + dz * dz < 25) return false;
        }
        return true;
    }
}

internal enum Touched { Native, Turn, Ignore }

// Whom an enemy goes for. She stays with one player, and changes only for a reason somebody watching
// would understand: the other one stands in plain view while this one is long gone, or right beside her.
internal sealed class Quarry
{
    const float Gone = 1.2f, Beside = 5;
    int wished = -1;
    float since, seenAt = float.NegativeInfinity;

    public int Next(float now, int current, bool eligible, bool chasing, bool striking, bool seen, float distance,
        int other, bool otherSeen, float otherDistance)
    {
        if (seen && eligible) seenAt = now;
        if (!eligible) { wished = -1; seenAt = now; return other; }
        float wait = float.PositiveInfinity;
        if (other >= 0 && other != current && !striking)
        {
            if (!chasing) wait = otherSeen ? 0 : seen || otherDistance > distance * .8f ? wait : 1;
            else if (otherSeen && now - seenAt > Gone) wait = .25f;
            else if (otherSeen && otherDistance < Beside && otherDistance < distance * .45f) wait = .7f;
        }
        if (float.IsPositiveInfinity(wait)) { wished = -1; return current; }
        if (wished != other) { wished = other; since = now; }
        if (now - since < wait) return current;
        wished = -1;
        seenAt = now;
        return other;
    }
}
internal enum DoorWork { None, Shut, Rattle, Wait, Open }

// ben OE's way through the house: a handful of rooms by chance, and of them the one with the shortest
// walk. There is no order to learn and he still gets everywhere. A room that is closed for now stays due.
internal sealed class HouseWalk
{
    const int Choices = 8, Paths = 5, Open = 3;
    readonly (float X,float Y,float Z)[] places;
    readonly bool[] done;
    readonly int[] order;
    int last = -1, cursor, due, count;

    public HouseWalk((float X,float Y,float Z)[] places)
    {
        this.places = places;
        done = new bool[places.Length];
        order = new int[places.Length];
    }

    // Some rooms of this round have not been looked at yet.
    public bool Searching => cursor>0;

    public void Skip(int place) => done[place] = true;

    // Every room he walks through counts, not only the one he is heading for.
    public void Pass(float x,float y,float z)
    {
        for (int i=0;i<places.Length;i++)
        {
            var p = places[i];
            float dx = p.X-x, dz = p.Z-z;
            if (Math.Abs(p.Y-y)<=2 && dx*dx+dz*dz<=2.5f*2.5f) done[last=i] = true;
        }
    }

    // The next room, or -1 when none of the few looked at is open. The search then goes on with the next
    // call. The way to a room is negative when something closes it.
    public int Next(Random random,(float X,float Y,float Z) from,Func<int,float> way)
    {
        if (cursor==0)
        {
            count = 0;
            for (int i=0;i<places.Length;i++) if (i!=last && !done[i]) order[count++] = i;
            due = count;
            for (int i=0;i<places.Length;i++) if (i!=last && done[i]) order[count++] = i;
        }
        float Away(int i)
        {
            var p = places[i];
            float dx = p.X-from.X, dz = p.Z-from.Z;
            return MathF.Sqrt(dx*dx+dz*dz)+3*Math.Abs(p.Y-from.Y);
        }
        int best = -1, found = 0;
        float shortest = float.MaxValue;
        for (int checks=0;cursor<count && checks<Paths && found<Open;)
        {
            // Every room he has not seen yet comes before the first one he sees again.
            if (cursor==due && best>=0) break;
            int end = cursor<due ? due : count, take = Math.Min(Choices,end-cursor);
            for (int n=cursor;n<cursor+take;n++)
            {
                int k = random.Next(n,end), i = order[k], at = n;
                order[k] = order[n];
                float away = Away(i);
                for (;at>cursor && Away(order[at-1])>away;at--) order[at] = order[at-1];
                order[at] = i;
            }
            for (;take>0 && checks<Paths && found<Open;take--,checks++)
            {
                int i = order[cursor++];
                float length = way(i);
                if (!(length>=0)) continue;
                found++;
                if (length>=shortest) continue;
                shortest = length;
                best = i;
            }
        }
        if (best>=0) return Go(best);
        if (cursor<count) return -1;
        cursor = 0;
        return last>=0 && way(last)>=0 ? Go(last) : -1;
    }

    int Go(int place)
    {
        cursor = 0;
        if (done[place]) Array.Clear(done,0,done.Length);
        return place;
    }
}

internal sealed class DropWatch
{
    // The recording starts when the struck player's item leaves their hand.
    // A drop reaches the other computers a moment after the hit.
    float until;
    public int Slot { get; private set; } = -1;
    public void Hit(int slot, bool holding, float now)
    {
        Slot = holding ? slot : -1;
        until = now + 1.5f;
    }
    public bool Dropped(bool holding, float now)
    {
        if (Slot < 0 || holding && now <= until) return false;
        Slot = -1;
        return !holding && now <= until;
    }
}

internal static class HandState
{
    // Keep the original alphabetic slot numbers. The two drop points, the
    // light holder and the darkness helper are not items. 1.3.5 has 53 slots.
    public const ulong HandLamp=1UL<<59, HandTorch=1UL<<60, Drawn=1UL<<61,
        Dart=1UL<<62, Shell=1UL<<63;
    // Grandpa's rifle. It is the mod's own thing, above the game's slots.
    public const ulong HandRifle=1UL<<58;
    public const ulong LeftItems=HandLamp|HandTorch;
    public const ulong HandExtras=Drawn|Dart|Shell;
    // A peer can select only one local visual per hand. Never instantiate a
    // game inventory object, pickup script, light, or collider from a packet.
    public static ulong Equipment(Pose pose, ulong rightItems, ulong crossbowSlot, ulong shotgunSlot)
    {
        ulong left=pose.Held&LeftItems;
        if(left==0 || left==LeftItems)
            left=(pose.LightFlags&2)!=0 ? HandTorch : (pose.LightFlags&1)!=0 ? HandLamp : 0;
        ulong right=pose.Held&rightItems;
        right&=unchecked(0UL-right);
        if (right==0) return left;
        ulong extra=right==crossbowSlot ? Drawn|Dart : right==shotgunSlot ? Shell : 0;
        return left|right|(pose.Held&extra);
    }
}
