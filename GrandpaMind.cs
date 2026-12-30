using System;
using System.Numerics;

namespace Orphans;

// What a message about him says. The number stands in the third byte of its id, the day in the fourth.
// Say and Rifle come from the host, the others are what a guest asks for.
internal enum GrandpaWord : byte { Say, Rifle, Take, Drop, Fire, Strike, Load }
// What hit him.
// Blast: the fuel can, the coffin, the Christmas bomb. Freeze: the trap and the snow out of a Christmas ball.
internal enum GrandpaHurt : byte { Gun, Arrow, Pepper, Car, Blast, Freeze }

// Where he is going. The engine knows the spots, the mind only which of them.
internal enum GrandpaGoal : byte { Stay, Wander, Chase, LastSeen, Rifle, Bed, Nook, Hunch, Noise }

// What the body has to do for him at this moment.
[Flags]
// Hunch: find the next place somebody may have gone to. Look: he stands there and looks into it.
internal enum GrandpaAct : ushort { None, NewPoint = 1, Shoot = 2, Blow = 4, Take = 8, Peek = 16, Drag = 32, Return = 64, Trap = 128, Hunch = 256, Look = 512, Grasp = 1024 }

// What the engine has found out for one step.
internal struct GrandpaSense
{
    public bool Target;       // there is somebody he is after who is still in the game and not hidden
    public bool Seen;         // and in sight
    public float Distance;    // to him, over the floor
    public bool Clear;        // nothing between the muzzle and him
    public float Off;         // so many degrees he would have to turn to face him
    public bool RifleDown;    // the rifle lies on the floor
    public bool RifleFound;   // and he sees it or all but stands on it
    public float RifleDistance;
    public bool Arrived;      // at the spot of the goal
    public bool Failed;       // there is no getting there
    public bool TrapFree;     // there is room for one more bear trap where he stands
    public bool BedNear;      // a bed stands close to where somebody was last seen
    public bool Enraged;      // somebody carries the teddy bear about, or the spider is dead: he knows where to go
}

// His decisions, without the engine. The rules of the normal Granny, with a rifle.
internal sealed class GrandpaMind
{
    public const float Patrol = 2.0f, Investigate = Patrol * 1.35f;
    public const float Delay = 6, Stand = 10, GiveUp = 80, Searching = 8, Waiting = 5, Gloating = 4.4f, Savour = 1.6f;
    public const float Aimed = 14, Range = 18, Spread = 7, BlindAim = .45f, Reload = 1.2f, BetweenShots = 2.5f;
    public const float Swing = 1.45f, Held = .75f, Square = 35, Before = 45, Kicked = .5f, AfterMiss = 1.2f, Taking = 1.1f, TakeReach = 2.2f, BeforeTrap = 1.5f;
    public const float Flinch = 1, Trapped = 4, Sprayed = 5, Frost = 2.5f;
    public const float SeeSquared = 550;
    // So long he still runs to where he saw them last, once he no longer knows where they are.
    const float Trailing = 8, PeekAt = GrandpaPose.UnderBed + 1.4f, BedTime = 4.2f;

    readonly Random random;
    readonly int difficulty;
    readonly bool clever;
    readonly GrandpaLines lines;
    // How many places the clever one still wants to look at.
    int places;

    public GrandpaMotion Motion { get; private set; } = GrandpaMotion.Roam;
    public GrandpaGoal Goal { get; private set; }
    public float Age { get; private set; }
    public float Speed { get; private set; } = Patrol;
    public GrandpaHand Hand = GrandpaHand.Rifle;
    // Like Granny he knows for a while where the one he runs after is, round every corner.
    public bool Knows => Motion == GrandpaMotion.Chase && Goal == GrandpaGoal.Chase && unseen < Keeps || Motion is GrandpaMotion.Aim or GrandpaMotion.Fire or GrandpaMotion.Strike;
    float Keeps => clever ? GrandpaWits.Memory(difficulty) : Memory(difficulty);
    public bool Hunting => Motion is GrandpaMotion.Chase or GrandpaMotion.Aim or GrandpaMotion.Fire or GrandpaMotion.Strike;

    float pause, unseen, blind, shotWait, strikeWait, searchTime, dazeTime, awayTime, lineIn, wandering;
    bool eager, holding, acted, fetching, needPoint = true, standing, peek, considered, trapping;
    float fetchBarred;
    GrandpaLine says;

    public GrandpaMind(int difficulty, Random random, bool clever = false)
    {
        this.clever = clever;
        this.difficulty = difficulty;
        this.random = random;
        lines = new GrandpaLines(random);
        lineIn = Between(25, 50);
    }

    // 0 Normal, 1 Easy, 2 Hard, 3 Extreme.
    static float Pick(int difficulty, float normal, float easy, float hard, float extreme) =>
        difficulty == 1 ? easy : difficulty == 2 ? hard : difficulty == 3 ? extreme : normal;

    public static float ChaseSpeed(int d) => .92f * Pick(d, 3.8f, 2.5f, 5, 8.5f);
    public static float Memory(int d) => Pick(d, 8, 6, 10, 12);
    public static float AimTime(int d) => Pick(d, 1.05f, 1.4f, .8f, .6f);
    public static float AimTurn(int d) => Pick(d, 85, 65, 105, 130);
    // How much of a sure shot is left to him, and how long he needs after a blow that met nobody.
    public static float Accuracy(int d) => Pick(d, .8f, .6f, .9f, 1);
    public static float Rest(int d) => Pick(d, AfterMiss, 1.7f, .9f, .6f);
    public static float LieTime(int d) => d == 3 ? 15 : 30;
    // As long as she is gone for: longer after a shot or a blast than after an arrow, the car or the frost.
    public static float AwayTime(int d, GrandpaHurt how) => how is GrandpaHurt.Gun or GrandpaHurt.Blast ? Pick(d, 60, 120, 30, 15) : Pick(d, 30, 90, 0, 0);
    // From when it hits him until he is back in the house.
    public static float Absence(int d, GrandpaHurt how) => LieTime(d) + AwayTime(d, how);
    // He is an old man. What she hears from the other end of the house has to fall over close to him.
    public static float Hearing(int d) => Pick(d, 9, 6, 12, 15);

    // As near as Granny has to be. The rest of the way he steps in with the blow.
    public static float StrikeFrom(GrandpaHand hand) => hand == GrandpaHand.Bar ? 3.5f : 3.2f;
    public static float StrikeReach(GrandpaHand hand) => StrikeFrom(hand) + .4f;
    // So close he stands to them when it lands.
    public static float StrikeAt(GrandpaHand hand) => hand == GrandpaHand.Bar ? 2.3f : 1.8f;
    // How fast he steps in, so that he is there a moment before the blow.
    public static float StepIn(GrandpaHand hand, float distance, float age) =>
        Math.Clamp((distance - StrikeAt(hand)) / MathF.Max(.12f, (GrandpaPose.Blow - .1f - age) * .55f), 0, 6);

    // The blow lands on somebody in front of him and in reach, on the same floor.
    public static bool Reaches(GrandpaHand hand, Vector3 forward, Vector3 gap)
    {
        if (MathF.Abs(gap.Y) > 3.5f) return false;
        gap.Y = forward.Y = 0;
        float away = gap.Length();
        return away <= StrikeReach(hand) && (away < .1f || Angle(forward, gap) <= 55);
    }

    // Degrees between two directions over the floor.
    public static float Angle(Vector3 a, Vector3 b)
    {
        a.Y = b.Y = 0;
        float lengths = a.Length() * b.Length();
        return lengths < 1e-6f ? 0 : MathF.Acos(Math.Clamp(Vector3.Dot(a, b) / lengths, -1, 1)) * 180 / MathF.PI;
    }

    // Granny's eyes: the same distance, and a quarter turn to either side.
    public static bool InSight(Vector3 eye, Vector3 forward, Vector3 at) =>
        Vector3.DistanceSquared(eye, at) < SeeSquared && Angle(forward, at - eye) <= 90;

    // Standing still at 8 units is all but certain, running across at 14 about one in three.
    public static float HitChance(float distance, float sideways)
    {
        if (!(distance < Range)) return 0;
        float still = .98f - MathF.Max(0, distance - 8) * .03f;
        return still * (1 - .56f * Math.Clamp(sideways / 6, 0, 1));
    }

    public static bool ShotHits(float roll, float angle, bool clear, float distance, float sideways, float accuracy = 1) =>
        clear && angle <= Spread && roll < HitChance(distance, sideways) * accuracy;

    // Whom he would rather go for among those in sight. Of two equally good ones not the one Granny is after.
    public static float Appeal(float squaredDistance, bool hers) => squaredDistance * (hers ? 1.4f : 1);

    // At how many of the places he stands at he sets a bear trap, and how many of his can lie about at once.
    public static float TrapChance(int d) => Pick(d, .3f, .2f, .4f, .5f);
    public static int MostTraps(int d) => d switch { 1 => 1, 2 => 3, 3 => 4, _ => 2 };

    // The start place that is farthest from everything he should keep away from.
    public static int Farthest(ReadOnlySpan<Vector3> places, ReadOnlySpan<Vector3> avoid)
    {
        int best = -1;
        float far = float.NegativeInfinity;
        for (int i = 0; i < places.Length; i++)
        {
            float near = float.PositiveInfinity;
            foreach (var a in avoid) near = MathF.Min(near, Vector3.Distance(places[i], a));
            if (near > far) { far = near; best = i; }
        }
        return best;
    }

    public GrandpaLine TakeLine()
    {
        var line = says;
        says = GrandpaLine.None;
        return line;
    }

    float Between(float from, float to) => from + (float)random.NextDouble() * (to - from);
    // A cry or a laugh belongs to the moment and does not wait for the last thing he said.
    void Speak(float now, GrandpaLine first, int count, bool atOnce = false)
    {
        var line = lines.Next(now, first, count, atOnce);
        if (line != GrandpaLine.None) says = line;
    }

    void Set(GrandpaMotion motion)
    {
        if (Motion == motion) return;
        Motion = motion;
        Age = 0;
        acted = holding = false;
    }

    // Back to the round of the house.
    void Calm()
    {
        Set(GrandpaMotion.Roam);
        Goal = GrandpaGoal.Stay;
        Speed = Patrol;
        needPoint = true;
        standing = fetching = eager = false;
        unseen = 0;
        places = 0;
    }

    public void Reset(GrandpaHand hand)
    {
        Calm();
        Age = 0;
        Hand = hand;
        pause = shotWait = strikeWait = fetchBarred = 0;
        says = GrandpaLine.None;
        lineIn = Between(25, 50);
    }

    public bool Struck(float now, GrandpaHurt how)
    {
        if (Out || how == GrandpaHurt.Pepper && Motion == GrandpaMotion.Dazed) return false;
        Calm();
        Goal = GrandpaGoal.Stay;
        pause = 0;
        if (how == GrandpaHurt.Pepper)
        {
            dazeTime = Sprayed;
            Set(GrandpaMotion.Dazed);
        }
        else if (how == GrandpaHurt.Freeze)
        {
            awayTime = Absence(difficulty, how) - Frost;
            Set(GrandpaMotion.Frozen);
            // Not a word gets out of the ice.
            says = GrandpaLine.None;
            return true;
        }
        else
        {
            awayTime = AwayTime(difficulty, how);
            Set(GrandpaMotion.Down);
            lineIn = Between(5, 8);
        }
        Speak(now, GrandpaLine.Hurt1, 2, true);
        return true;
    }

    // Lying, frozen or away. Nothing more can happen to him.
    public bool Out => Motion is GrandpaMotion.Down or GrandpaMotion.Gone or GrandpaMotion.Frozen;

    // Something fell over near him. He goes and looks.
    public bool Heard()
    {
        if (pause > 0 || Motion is not (GrandpaMotion.Roam or GrandpaMotion.Search) || fetching || Goal is GrandpaGoal.Bed or GrandpaGoal.Rifle) return false;
        Set(GrandpaMotion.Roam);
        Goal = GrandpaGoal.Noise;
        standing = false;
        needPoint = true;
        places = 0;
        return true;
    }

    public bool Trap()
    {
        if (Motion is not (GrandpaMotion.Roam or GrandpaMotion.Chase or GrandpaMotion.Search)) return false;
        Calm();
        dazeTime = Trapped;
        Set(GrandpaMotion.Hurt);
        return true;
    }

    public void Killed(float now)
    {
        pause = Gloating;
        eager = fetching = false;
        unseen = 0;
        Speak(now, GrandpaLine.Laugh1, 2, true);
    }

    // He has somebody. Their eyes are on him now, and the bar takes its time to come down.
    public bool Holding => holding;
    public void Hold() => holding = Motion == GrandpaMotion.Strike;

    public void Blew(bool hit) { if (!hit) strikeWait = Swing - GrandpaPose.Blow + Rest(difficulty); }

    public bool WantsTrap => standing && !considered && Age >= BeforeTrap - .1f;

    // The trap lies there. He leaves it and goes on.
    public void Laid() => Calm();

    public void Took(bool mine)
    {
        Calm();
        if (!mine) { fetchBarred = 5; return; }
        Hand = GrandpaHand.Rifle;
        // The first thing he does with it again.
        eager = true;
        shotWait = 0;
    }

    public void Returned(GrandpaHand spare) => Reset(spare);

    // Out of the crawl space behind him: the chase goes on. cold: he is long gone, and only the way he ran is left.
    public void Resume(bool cold = false)
    {
        if (Motion is not (GrandpaMotion.Roam or GrandpaMotion.Chase or GrandpaMotion.Search)) return;
        Calm();
        Set(GrandpaMotion.Chase);
        Goal = cold ? GrandpaGoal.LastSeen : GrandpaGoal.Chase;
        if (cold) unseen = Keeps;
        Speed = ChaseSpeed(difficulty);
    }

    // Somebody else is in his sights now: the aim starts over.
    public void Changed() { if (Motion == GrandpaMotion.Aim) Set(GrandpaMotion.Chase); }

    // Somebody climbed into a hiding place under his nose.
    public void SawHide()
    {
        if (pause > 0 || Motion is not (GrandpaMotion.Roam or GrandpaMotion.Chase or GrandpaMotion.Search or GrandpaMotion.Aim)) return;
        Set(GrandpaMotion.Chase);
        Goal = GrandpaGoal.Nook;
        Speed = ChaseSpeed(difficulty);
        standing = false;
        needPoint = true;
    }

    public GrandpaAct Think(float now, float dt, in GrandpaSense s)
    {
        Age += holding && Age < GrandpaPose.Blow ? dt * GrandpaPose.Blow / Held : dt;
        shotWait = MathF.Max(0, shotWait - dt);
        strikeWait = MathF.Max(0, strikeWait - dt);
        fetchBarred = MathF.Max(0, fetchBarred - dt);
        switch (Motion)
        {
            case GrandpaMotion.Down:
                if ((lineIn -= dt) <= 0) { Speak(now, GrandpaLine.Snore1, 4); lineIn = Between(5, 8); }
                if (Age >= LieTime(difficulty)) Set(GrandpaMotion.Gone);
                return GrandpaAct.None;
            case GrandpaMotion.Frozen:
                if (Age >= Frost) Set(GrandpaMotion.Gone);
                return GrandpaAct.None;
            case GrandpaMotion.Gone:
                return Age >= awayTime ? GrandpaAct.Return : GrandpaAct.None;
            case GrandpaMotion.Hurt:
                if (Age >= Flinch) Set(GrandpaMotion.Dazed);
                return GrandpaAct.None;
            case GrandpaMotion.Dazed:
                if (Age >= dazeTime) Calm();
                return GrandpaAct.None;
            case GrandpaMotion.Take:
                if (acted || Age < Taking) return GrandpaAct.None;
                acted = true;
                return trapping ? GrandpaAct.Trap : GrandpaAct.Take;
            case GrandpaMotion.Aim:
                // Somebody stepped up to him. A rifle is no use at arm's length.
                if (s.Target && s.Seen && s.Distance <= StrikeFrom(Hand)) { Set(GrandpaMotion.Chase); break; }
                blind = s.Target && s.Seen && s.Clear ? 0 : blind + dt;
                if (!s.Target || blind > BlindAim || Hand != GrandpaHand.Rifle) { Set(GrandpaMotion.Chase); unseen = 0; return GrandpaAct.None; }
                if (Age < AimTime(difficulty) || blind > 0) return GrandpaAct.None;
                Set(GrandpaMotion.Fire);
                shotWait = BetweenShots;
                return GrandpaAct.Shoot;
            case GrandpaMotion.Fire:
                // Nor does he finish loading it before he hits out.
                if (Age >= Kicked && s.Target && s.Seen && s.Clear && s.Distance <= StrikeFrom(Hand)) { Set(GrandpaMotion.Chase); break; }
                if (Age >= Reload) Set(GrandpaMotion.Chase);
                return GrandpaAct.None;
            case GrandpaMotion.Strike:
                if (!acted && Age >= GrandpaPose.Blow) { acted = true; return GrandpaAct.Blow; }
                if (Age >= Swing) Set(GrandpaMotion.Chase);
                return GrandpaAct.None;
            case GrandpaMotion.Bed:
                if (s.Target && s.Seen) break;
                if (!acted && Age >= PeekAt) { acted = true; return GrandpaAct.Peek; }
                if (Age >= BedTime) Calm();
                return GrandpaAct.None;
        }
        return Walk(now, dt, s);
    }

    GrandpaAct Walk(float now, float dt, in GrandpaSense s)
    {
        if (pause > 0)
        {
            pause -= dt;
            // His laugh over one of them does not make him blind for the next.
            if (pause < Gloating - Savour && s.Target && s.Seen) pause = 0;
            Set(GrandpaMotion.Roam);
            Goal = GrandpaGoal.Stay;
            if (pause <= 0) Calm();
            return GrandpaAct.None;
        }
        bool seen = s.Target && s.Seen;
        float chase = ChaseSpeed(difficulty);

        // The rifle comes first, unless somebody in sight is nearer than it is.
        if (!s.RifleDown || Hand == GrandpaHand.Rifle || seen && s.Distance < s.RifleDistance * (fetching ? .7f : 1)) fetching = false;
        else if (s.RifleFound && fetchBarred <= 0) fetching = true;
        if (fetching)
        {
            if (s.Failed && Goal == GrandpaGoal.Rifle) { Calm(); fetchBarred = 10; return GrandpaAct.None; }
            if (s.RifleDistance <= TakeReach) { Set(GrandpaMotion.Take); trapping = false; Goal = GrandpaGoal.Stay; return GrandpaAct.None; }
            bool hot = Motion == GrandpaMotion.Chase;
            Set(hot ? GrandpaMotion.Chase : GrandpaMotion.Roam);
            Goal = GrandpaGoal.Rifle;
            Speed = hot ? chase : Investigate;
            standing = false;
            needPoint = true;
            return GrandpaAct.None;
        }

        if (seen)
        {
            if (Motion != GrandpaMotion.Chase) Speak(now, GrandpaLine.See1, 4);
            places = 0;
            Set(GrandpaMotion.Chase);
            unseen = 0;
            standing = false;
            needPoint = true;
            Goal = GrandpaGoal.Chase;
            Speed = chase;
            // Right in front of him he hits out, whatever he holds. Like Granny he has them from the first
            // moment of it: whoever could still walk while the bar comes down is never there when it does.
            if (s.Distance <= StrikeFrom(Hand) && (s.Clear || s.Distance <= StrikeAt(Hand)))
            {
                Goal = GrandpaGoal.Stay;
                if (strikeWait > 0 || s.Off > Before) return GrandpaAct.None;
                Set(GrandpaMotion.Strike);
                return GrandpaAct.Grasp;
            }
            // Something stands between them: then he goes round it, and the rifle is no use either.
            else if (Hand == GrandpaHand.Rifle && s.Distance > StrikeFrom(Hand))
            {
                if (shotWait <= 0 && s.Clear && (s.Distance <= Aimed || eager && s.Distance < Range))
                {
                    // First he turns round to them, then he raises it.
                    if (s.Off > Square) { Goal = GrandpaGoal.Stay; return GrandpaAct.None; }
                    eager = false;
                    blind = 0;
                    Set(GrandpaMotion.Aim);
                    Goal = GrandpaGoal.Stay;
                }
                else if (shotWait > 0)
                {
                    // The clever one closes in while he reloads.
                    Speed = clever ? MathF.Max(Patrol, chase * .6f) : Patrol;
                    if (s.Distance < 4 && !clever) Goal = GrandpaGoal.Stay;
                }
            }
            return GrandpaAct.None;
        }

        // In his rage he needs no eyes to find them.
        if (s.Enraged && s.Target)
        {
            places = 0;
            Set(GrandpaMotion.Chase);
            unseen = 0;
            standing = false;
            needPoint = true;
            Goal = GrandpaGoal.Chase;
            Speed = chase;
            return GrandpaAct.None;
        }

        if (Goal == GrandpaGoal.Nook && Motion == GrandpaMotion.Chase)
        {
            if (!s.Arrived && !s.Failed) return GrandpaAct.None;
            var act = s.Failed ? GrandpaAct.None : GrandpaAct.Drag;
            places = 0;
            Search(now, Waiting, s.BedNear);
            peek = false;
            return act;
        }

        if (Motion == GrandpaMotion.Chase)
        {
            unseen += dt;
            bool knows = unseen < Keeps && s.Target;
            if (knows || unseen < Keeps + (clever ? GrandpaWits.Trailing : Trailing) && !(Goal == GrandpaGoal.LastSeen && (s.Arrived || s.Failed)))
            {
                Goal = knows ? GrandpaGoal.Chase : GrandpaGoal.LastSeen;
                Speed = Hand == GrandpaHand.Rifle && shotWait > 0 ? Patrol : chase;
            }
            else if (clever)
            {
                // A short look round, and then one place after another.
                places = GrandpaWits.Places(difficulty);
                Search(now, GrandpaWits.Look(difficulty), false);
                Speak(now, GrandpaLine.Hide1, 1);
            }
            else Search(now, Searching, s.BedNear);
            return GrandpaAct.None;
        }

        if (Motion == GrandpaMotion.Search)
        {
            if (Age < searchTime) return GrandpaAct.None;
            if (places > 0) return Trail();
            bool look = peek && s.BedNear && random.Next(2) == 0;
            Calm();
            if (look) Goal = GrandpaGoal.Bed;
            return GrandpaAct.None;
        }

        Set(GrandpaMotion.Roam);
        if (Goal == GrandpaGoal.Bed)
        {
            if (s.Arrived) { Set(GrandpaMotion.Bed); Goal = GrandpaGoal.Stay; }
            else if (s.Failed) Calm();
            return GrandpaAct.None;
        }

        if (Goal == GrandpaGoal.Noise)
        {
            Speed = Investigate;
            if (s.Failed) Calm();
            else if (s.Arrived) Search(now, Waiting, false);
            return GrandpaAct.None;
        }

        if (Goal == GrandpaGoal.Hunch)
        {
            Speed = GrandpaWits.Haste(difficulty);
            if (s.Failed) { if (places > 0) return Trail(); Calm(); return GrandpaAct.None; }
            if (!s.Arrived) return GrandpaAct.None;
            Search(now, GrandpaWits.Look(difficulty), false);
            return GrandpaAct.Look;
        }

        if ((lineIn -= dt) <= 0) { Speak(now, GrandpaLine.Roam1, 6); lineIn = Between(25, 50); }
        Speed = Patrol;
        if (standing)
        {
            Goal = GrandpaGoal.Stay;
            if (!considered && Age >= BeforeTrap)
            {
                considered = true;
                if (s.TrapFree && random.NextDouble() < TrapChance(difficulty))
                {
                    Set(GrandpaMotion.Take);
                    trapping = true;
                    return GrandpaAct.None;
                }
            }
            if (Age < Stand) return GrandpaAct.None;
            standing = false;
            needPoint = true;
        }
        if (!needPoint && Goal == GrandpaGoal.Wander)
        {
            wandering += dt;
            if (s.Arrived)
            {
                standing = true;
                considered = false;
                Age = 0;
                Goal = GrandpaGoal.Stay;
                return GrandpaAct.None;
            }
            if (!s.Failed && wandering < GiveUp) return GrandpaAct.None;
        }
        needPoint = false;
        wandering = 0;
        Goal = GrandpaGoal.Wander;
        return GrandpaAct.NewPoint;
    }

    GrandpaAct Trail()
    {
        places--;
        Set(GrandpaMotion.Roam);
        Goal = GrandpaGoal.Hunch;
        return GrandpaAct.Hunch;
    }

    void Search(float now, float time, bool hiding)
    {
        Set(GrandpaMotion.Search);
        Age = 0;
        Goal = GrandpaGoal.Stay;
        searchTime = time;
        peek = hiding;
        unseen = 0;
        standing = false;
        needPoint = true;
        if (hiding) Speak(now, GrandpaLine.Hide1, 1);
    }
}

// What he says next: never the same twice in a row, and not one on top of the other.
internal sealed class GrandpaLines
{
    public const float Apart = 5;
    readonly Random random;
    GrandpaLine last;
    float said = float.NegativeInfinity;

    public GrandpaLines(Random random) => this.random = random;

    public GrandpaLine Next(float now, GrandpaLine first, int count, bool atOnce = false)
    {
        if (!atOnce && now - said < Apart) return GrandpaLine.None;
        int at = (int)last - (int)first;
        bool among = at >= 0 && at < count;
        if (among && count == 1) return GrandpaLine.None;
        int pick = random.Next(among ? count - 1 : count);
        if (among && pick >= at) pick++;
        said = now;
        return last = first + (byte)pick;
    }
}
