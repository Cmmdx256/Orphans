using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using UnityEngine.AI;
using Hero = UnityStandardAssets.Characters.FirstPerson.FirstPersonController_Egen;
using U = UnityEngine.Object;

namespace Orphans;

// Where his rifle is: in his hands, in somebody else's or on the floor. The host decides, everybody shows it.
// It is a thing of the mod's own and has no tag, so the game's pickup never touches it.
internal sealed class GrandpaRifle : IDisposable
{
    internal const int Floor = RifleBook.Floor, His = RifleBook.His;
    internal const string HandName = "OrphansRifleHand";
    internal int Owner => book.Owner;
    internal Vector3 Position => box ? box.transform.TransformPoint(box.center) : wirePlace;
    // In the hands of the player of this computer.
    internal bool Held => !failed && !letGo && book.Owner == Local;
    internal int Shells => Authority ? book.Shells : debt.Left(book.Shells, Time.time);
    // The first-person rifle, for the others' view of this player's hands. None until it has fallen once.
    internal Transform Hand => hand ? hand.transform : null;
    // What the player who has it does with it, unless it is the one of this computer.
    readonly GunWatch others = new();
    internal GunMotion Others => others.Motion;
    internal void Follow(Transform held) => hands.Follow(others.Motion, held);

    readonly Grandpa him;
    readonly Room room;
    readonly House house;
    readonly Hero hero;
    readonly InventoryController inventory;
    readonly EnemyAIGranny brain;
    readonly GrandpaLook look;
    readonly startNewDay days;
    readonly endDay ending;
    readonly shootGun gun;
    readonly PickUp pickUp;
    readonly GameObject[] natives;
    readonly GrandpaHits hits;
    readonly RifleBook book = new();
    readonly RifleDebt debt = new();

    GameObject loose, hand, flash;
    Rigidbody loosebody;
    BoxCollider box;
    int day, number;
    readonly ShellPicture shells;
    readonly RifleHands hands;
    bool failed, forcedGun, looking, letGo, shown;
    float nextSend, nextWord, letGoUntil, readyAt, flashUntil;
    Vector3 dropAt, wirePlace, toldAt, lastAt, holderAt;
    Quaternion wireTurn = Quaternion.identity, toldTurn = Quaternion.identity;
    // From the way the barrel points to the way the thing itself is turned.
    Quaternion inside = Quaternion.identity;

    static GrandpaRifle live;
    static bool patched;

    bool Authority => room == null || room.Host;
    int Local => room?.Slot ?? 0;
    int Day => room?.State.Day ?? (days ? Mathf.Clamp((int)days.daysCounter, 1, 6) : 1);
    // Where the game's own gun looks from.
    internal Transform Eye => gun && gun.SeeRay1 ? gun.SeeRay1.transform : null;

    // room and house are missing in the game for one player.
    internal GrandpaRifle(Grandpa him, Room room, House house, Hero hero, InventoryController inventory, EnemyAIGranny brain, GrandpaLook look)
    {
        this.him = him;
        this.room = room;
        this.house = house;
        this.hero = hero;
        this.inventory = inventory;
        this.brain = brain;
        this.look = look;
        days = U.FindObjectsOfType<startNewDay>(true).FirstOrDefault();
        ending = U.FindObjectsOfType<endDay>(true).FirstOrDefault();
        gun = U.FindObjectsOfType<shootGun>(true).FirstOrDefault();
        if (gun && gun.ammoCheckHolder) pickUp = gun.ammoCheckHolder.GetComponent<PickUp>();
        natives = House.Hands(inventory);
        var hers = inventory && inventory.oldShotgun ? inventory.oldShotgun.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t && t.name == "Ammo") : null;
        shells = new ShellPicture(hers ? hers.gameObject : null);
        hands = new RifleHands(inventory, pickUp, hers);
        hits = new GrandpaHits(him, this, room, house, hero);
        day = Day;
        if (!pickUp) Plugin.Output.LogWarning("Grandpa's rifle cannot be fired: the game's gun is missing.");
        Patch();
        live = this;
    }

    // ---- The host ----

    // Out of his hands, by the host.
    internal void Drop(Vector3 at, Quaternion turn, Vector3 push)
    {
        if (failed || !Authority || book.Owner != His) return;
        try { PutDown(at, turn, push); }
        catch (Exception e) { Stop(e); }
    }

    // Back into his hands, by the host. No if somebody has it.
    internal bool PickUp()
    {
        if (failed || !Authority || book.Owner >= 0) return false;
        if (book.Owner == His) return true;
        book.TakeBack();
        Tell();
        return true;
    }

    // Whether a shot reported by this player can have come from the rifle.
    internal bool Armed(int slot) => !failed && book.Armed(slot, Time.time);

    void PutDown(Vector3 at, Quaternion turn, Vector3 push)
    {
        book.PutDown();
        debt.Clear();
        dropAt = at = Bounded(at);
        Build();
        turn *= Quaternion.Inverse(inside);
        loose.SetActive(true);
        loose.transform.SetPositionAndRotation(at, turn);
        loosebody.position = at;
        loosebody.rotation = turn;
        loosebody.isKinematic = false;
        box.excludeLayers = Leaving;
        freeAt = Time.time + .35f;
        loosebody.linearVelocity = push;
        loosebody.angularVelocity = Vector3.zero;
        shown = true;
        house?.Dropped(loose.transform);
        Tell();
    }

    void Tell(int only = -1)
    {
        if (room == null || !room.Host) return;
        var at = Bounded(loose ? loose.transform.position : dropAt);
        var angles = loose ? loose.transform.eulerAngles : Vector3.zero;
        var data = new Pose(at.x, at.y, at.z, 0, 0)
        {
            LightFlags = RifleBook.Code(book.Owner), LampPower = (byte)book.Shells, Prompt = book.Revision,
            ViewPitch = Mathf.Repeat(angles.x, 360), ViewYaw = Mathf.Repeat(angles.y, 360), ViewRoll = Mathf.Repeat(angles.z, 360)
        };
        room.Send(new Change(Op.Grandpa, Grandpa.Id(day, GrandpaWord.Rifle), data), only);
        if (only >= 0) return;
        nextSend = .1f;
        nextWord = 3;
        toldAt = at;
        toldTurn = loose ? loose.transform.rotation : Quaternion.identity;
    }

    static Vector3 Bounded(Vector3 v) => new(CoopState.Within(v.x, 160), CoopState.Within(v.y, 120), CoopState.Within(v.z, 160));
    static Vector3 Point(Pose p) => new(p.X, p.Y, p.Z);
    static Quaternion Flat(float yaw) => Quaternion.Euler(0, yaw, 80);

    // Here it falls, lies and is carried along in a drawer by the game's own physics, for as long as it is
    // nobody's. The others are told whenever it has moved.
    void Simulate(float dt)
    {
        nextWord -= dt;
        if (book.Owner == Floor && loose)
        {
            if (Time.time >= freeAt && box.excludeLayers != Lying) box.excludeLayers = Lying;
            Shoved();
            var at = loose.transform.position;
            // The game fetches what falls out of the house back by itself. This is for what slips past that.
            if (at.y < -25)
            {
                loose.transform.position = (NavMesh.SamplePosition(dropAt, out var floor, 30, -1) ? floor.position : dropAt) + Vector3.up * .5f;
                loosebody.linearVelocity = loosebody.angularVelocity = Vector3.zero;
            }
            if (nextSend <= 0 && ((at - toldAt).sqrMagnitude > .0009f || Quaternion.Angle(loose.transform.rotation, toldTurn) > 2)) Tell();
        }
        // Said again now and then, so that nobody is left behind over a change of the day.
        if (nextWord <= 0) Tell();
    }

    // The figures of the others and his own falling body it always passes through. Everybody else it meets like the
    // game's shotgun, but it is thicker than that one and would hang on the chest of whoever lets go of it. On a
    // guest's computer it only follows what the host says, and must not stand in anybody's way at all.
    const int Lying = 1 << 2, Leaving = Lying | 1 << 8;
    float freeAt;

    // Whoever walks against a thing of the game moves it along with his feet. The player of this computer does so by
    // the game's own script; for the guests, who have no body here, the host does the same.
    void Shoved()
    {
        if (room == null) return;
        var f = room.State;
        for (int i = 1; i < Frame.MaxPlayers; i++)
        {
            var p = f.Players[i];
            var at = Point(p);
            var way = at - feetAt[i];
            feetAt[i] = at;
            way.y = 0;
            if (!f.Alive(i) || !p.Ready || p.Away || p.Hidden || way.sqrMagnitude is < .0004f or > 1) continue;
            var near = box.ClosestPoint(at + Vector3.down * .7f) - at;
            if (near.y is < -1.3f or > .6f) continue;
            near.y = 0;
            if (near.sqrMagnitude > .3f || Vector3.Dot(near, way) < 0) continue;
            loosebody.linearVelocity = way.normalized * 2 + Vector3.up * Mathf.Min(0, loosebody.linearVelocity.y);
        }
    }
    readonly Vector3[] feetAt = new Vector3[Frame.MaxPlayers];

    // A holder who is gone or out leaves it where he was. In a bed, a coffin or the car he keeps it.
    void WatchHolder()
    {
        int owner = book.Owner;
        if (room == null || owner < 0 || owner == Local) return;
        var f = room.State;
        if (f.Has(owner) && f.Alive(owner))
        {
            var p = f.Players[owner];
            if (p.Ready && !p.Away) holderAt = Point(p);
            return;
        }
        PutDown(holderAt + Vector3.up * .5f, Flat(0), Vector3.zero);
    }

    // ---- This computer ----

    bool Out => hero.playerCaught || hero.playerEscape || room != null && !room.State.Alive(Local);
    // Under a bed, in a coffin or in the car it stays in the hand, as every thing of the game does. It only
    // cannot be let go there.
    bool Able => hero && !Out && hero.gameObject.activeInHierarchy;
    // Chat and the menus switch the game's own input scripts off.
    bool Busy => !pickUp || !pickUp.enabled || hero.menuEnabled || Time.timeScale == 0 || !Application.isFocused;

    bool NativeInHand()
    {
        foreach (var thing in natives) if (thing && thing.activeSelf) return true;
        return false;
    }

    // Whatever this player holds is put down: he is out.
    internal void Release()
    {
        var eye = Eye;
        if (eye && hero && !hero.playerCaught && hero.isActiveAndEnabled) LetGo(eye);
        else LetGo(lastAt, hero ? hero.transform.eulerAngles.y : 0, 0, false);
    }

    // Out of the hand, the way the game lets go of its shotgun: from the same point, turned alike and as hard.
    void LetGo(Transform eye)
    {
        var angles = eye.eulerAngles;
        float yaw = angles.y, pitch = Mathf.DeltaAngle(0, angles.x);
        LetGo(eye.position + Quaternion.Euler(pitch, yaw, 0) * Palm.At, yaw, pitch, true);
    }

    // Where the game's things leave the hand, seen from the eyes.
    (Vector3 At, Quaternion Turn) Palm
    {
        get
        {
            var eye = Eye;
            if (palm == null && eye && inventory && inventory.dropPoint)
            {
                var point = inventory.dropPoint.transform;
                palm = (Quaternion.Inverse(eye.rotation) * (point.position - eye.position), Quaternion.Inverse(eye.rotation) * point.rotation);
            }
            return palm ?? (new Vector3(.08f, -.05f, .29f), Quaternion.Euler(345, 0, 270));
        }
    }
    (Vector3, Quaternion)? palm;

    void LetGo(Vector3 at, float yaw, float pitch, bool thrown)
    {
        if (!Held) return;
        try
        {
            if (Authority) Fall(at, yaw, pitch, thrown);
            else
            {
                letGo = true;
                letGoUntil = Time.time + 2;
                var place = Bounded(at);
                Ask(GrandpaWord.Drop, new Pose(place.x, place.y, place.z, Mathf.Repeat(yaw, 360), (byte)(thrown ? 1 : 0))
                    { Pitch = (sbyte)Mathf.Clamp(Mathf.RoundToInt(pitch), -90, 90) });
            }
        }
        catch (Exception e) { Stop(e); }
    }

    void Fall(Vector3 at, float yaw, float pitch, bool thrown)
    {
        if (!thrown) { PutDown(at, Flat(yaw + 90), Vector3.zero); return; }
        var turn = Quaternion.Euler(pitch, yaw, 0) * Palm.Turn;
        Build();
        // A push of 250 for one step, forward and a little up, whatever the thing weighs.
        PutDown(at, turn * inside, turn * Vector3.forward * (250 * Time.fixedDeltaTime / Mathf.Max(loosebody.mass, .1f)));
    }

    void Ask(GrandpaWord word, Pose data) => room.Send(new Change(Op.Grandpa, Grandpa.Id(day, word, ++number), data));

    void Keys()
    {
        looking = false;
        var eye = Eye;
        if (letGo && Time.time > letGoUntil) letGo = false;
        if (!eye) return;
        bool able = Able;
        if (Held)
        {
            if (hero && Out) { Release(); return; }
            if (!able) return;
            lastAt = hero.transform.position;
            if (NativeInHand() || !Busy && Input.GetKeyDown(KeyCode.Space)) LetGo(eye);
            return;
        }
        // What the game itself points at comes first.
        if (book.Owner != Floor || !loose || !able || Busy || pickUp.readyPickUp && !hands.Pointing) return;
        if (!Points(eye)) return;
        looking = true;
        if (!Input.GetKeyDown(KeyCode.E)) return;
        // Whatever the game has in that hand is dropped first, the way the game drops it.
        if (inventory) inventory.CheckInventory();
        if (!Authority) Ask(GrandpaWord.Take, new Pose(0, 0, 0, 0, 0) { Prompt = book.Revision });
        else if (book.Take(Local, book.Revision, true, 0))
        {
            lastAt = hero.transform.position;
            Tell();
        }
    }

    bool Ours(Collider c) => c && loose && c.transform.IsChildOf(loose.transform);

    // The game's own ray, and then a thicker one: it is a long thing, but a thin one. Whoever stands over it need
    // not even aim.
    bool Points(Transform eye)
    {
        int mask = pickUp.layerMask;
        if (Physics.Raycast(eye.position, eye.forward, out var hit, GrandpaReach.Look, mask, QueryTriggerInteraction.Ignore) && Ours(hit.collider)) return true;
        if (Physics.SphereCast(eye.position, .16f, eye.forward, out hit, GrandpaReach.Look, mask, QueryTriggerInteraction.Ignore) && Ours(hit.collider)) return true;
        return GrandpaReach.LooksAt(Spot(eye.position), Spot(eye.forward), Spot(Position)) && InView(eye.position);
    }

    // Whether anything stands between it and these eyes. A closed drawer does.
    internal bool InView(Vector3 eye) =>
        !Physics.Linecast(eye, Position + Vector3.up * .12f, out var hit, 1 | 1 << 17, QueryTriggerInteraction.Ignore) || Ours(hit.collider);

    static System.Numerics.Vector3 Spot(Vector3 v) => new(v.x, v.y, v.z);

    internal void Hud()
    {
        if (failed || !hero || Busy || ending && ending.enDayStart) return;
        if (Held) shells.Draw(Shells, RifleBook.Full);
    }

    // ---- Every computer ----

    // It lies in the morning where it lay at night. Whoever held it has lost it where the day ended.
    internal void NewDay()
    {
        day = Day;
        if (Authority && book.Owner >= 0)
            PutDown((book.Owner == Local ? lastAt : holderAt) + Vector3.up * .5f, Flat(0), Vector3.zero);
        book.NewDay();
        debt.Clear();
        looking = letGo = false;
        readyAt = 0;
        hands.Rest();
        hits.NewDay();
        if (Authority) Tell();
    }

    internal void Tick(float dt)
    {
        if (failed) return;
        try
        {
            if (day != Day) NewDay();
            others.Look(RifleBook.Player(book.Owner) && book.Owner != Local ? book.Owner : -1, book.Shells, dt);
            if (ending && ending.enDayStart)
            {
                looking = false;
                hands.Prompt(false, false);
                Show(dt);
                return;
            }
            if (Authority)
            {
                nextSend -= dt;
                WatchHolder();
                Simulate(dt);
            }
            Keys();
            hands.Prompt(looking && !Held, Held && !Busy && !NativeInHand());
            Show(dt);
            hits.Tick();
        }
        catch (Exception e) { Stop(e); }
    }

    void Show(float dt)
    {
        if (book.Owner != His && !hand) BuildHand();
        if (loose)
        {
            bool floor = book.Owner == Floor;
            if (floor && !Authority)
            {
                var t = loose.transform;
                float k = !shown || (t.position - wirePlace).sqrMagnitude > 9 ? 1 : 1 - Mathf.Exp(-18 * dt);
                t.SetPositionAndRotation(Vector3.Lerp(t.position, wirePlace, k), Quaternion.Slerp(t.rotation, wireTurn, k));
            }
            if (loose.activeSelf != floor)
            {
                loose.SetActive(floor);
                if (floor) house?.Dropped(loose.transform);
            }
            shown = floor;
        }
        bool held = Held;
        if (hand)
        {
            if (hand.activeSelf != held)
            {
                hand.SetActive(held);
                if (held) hands.Taken(); else hands.Rest();
            }
            if (held) hands.Move(hand.transform, dt);
        }
        // The game fires from here, and only this switches it on while our rifle is the gun.
        if (gun)
        {
            if (held && !gun.gameObject.activeSelf) { gun.gameObject.SetActive(true); forcedGun = true; }
            else if (!held && forcedGun) StopForcing();
        }
        if (flash && flash.activeSelf && Time.time >= flashUntil) flash.SetActive(false);
    }

    // The game's shotgun may just have been taken up: then the gun stays on, as the game wants it.
    void StopForcing()
    {
        forcedGun = false;
        if (gun && !(inventory && inventory.oldShotgun && inventory.oldShotgun.activeSelf)) gun.gameObject.SetActive(false);
    }

    internal void Receive(int source, Change change)
    {
        if (failed || room == null || change.Op != Op.Grandpa) return;
        try
        {
            if (day != Day) NewDay();
            if (change.Id >> 24 != day) return;
            var word = Grandpa.Word(change.Id);
            var p = change.Data;
            if (!room.Host)
            {
                if (source == 0 && word == GrandpaWord.Rifle) Copy(p);
                return;
            }
            if (source <= 0 || source >= Frame.MaxPlayers || !room.State.Alive(source)) return;
            if (word == GrandpaWord.Strike) { hits.Receive(source, p); return; }
            var who = room.State.Players[source];
            if (!who.Ready) return;
            switch (word)
            {
                case GrandpaWord.Take:
                    if (book.Take(source, p.Prompt, !who.Away, Vector3.Distance(Point(who), Position)))
                    {
                        holderAt = Point(who);
                        Tell();
                    }
                    // Refused: this player is told what is true.
                    else Tell(source);
                    break;
                case GrandpaWord.Drop:
                    if (book.MayDrop(source, Vector3.Distance(Point(who), Point(p))))
                        Fall(Point(p), p.Yaw, p.Pitch, p.Flags == 1);
                    else Tell(source);
                    break;
                case GrandpaWord.Load:
                    book.Load(source, Time.time);
                    Tell();
                    break;
                case GrandpaWord.Fire:
                    if (book.Fire(source, Time.time))
                    {
                        Flash(who);
                        Tell();
                    }
                    else Tell(source);
                    break;
            }
        }
        catch (Exception e) { Stop(e); }
    }

    void Copy(Pose p)
    {
        if (!RifleBook.TryRead(p, out int owner, out int shells, out ushort revision)) return;
        int before = book.Owner, had = book.Shells;
        bool fired = book.Copy(owner, shells, revision);
        if (owner != before) { debt.Clear(); letGo = false; }
        else debt.Counted(had - shells);
        wirePlace = Point(p);
        wireTurn = Quaternion.Euler(p.ViewPitch, p.ViewYaw, p.ViewRoll);
        if (owner != His && !loose)
        {
            Build();
            loose.SetActive(false);
        }
        if (owner == Local) lastAt = hero.transform.position;
        else if (fired) Flash(room.State.Players[owner]);
    }

    internal void CatchUp(int slot)
    {
        if (!failed) Tell(slot);
    }

    // A short light at the muzzle of somebody else's shot. The sound is the game's own, shared like every other.
    void Flash(Pose who)
    {
        if (!who.Ready) return;
        if (!flash)
        {
            flash = new GameObject("Orphans rifle flash") { layer = 2 };
            var light = flash.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1, .72f, .38f);
            light.range = 9;
            light.intensity = 4;
        }
        flash.transform.position = Point(who) + Vector3.up * 2.6f + Quaternion.Euler(0, who.Yaw, 0) * Vector3.forward * 1.6f;
        flash.SetActive(true);
        flashUntil = Time.time + .08f;
    }

    // ---- The two things it looks like ----

    // On the floor it is the game's own shotgun: its weight, its body, the way it leaves the hand and is kicked
    // about, the clatter she hears, the glint on it and its way back out of the well. Only the looks are his. Without the tag and the name the game's pickup and
    // the shared things of the house leave it alone.
    void Build()
    {
        if (loose) return;
        var view = GrandpaModel.Rifle(look, inventory, out var real);
        var mine = real.z > .1f ? new Bounds(Vector3.zero, real) : Straighten(view.transform);
        var native = inventory && inventory.newoldShotgun ? inventory.newoldShotgun.gameObject : null;
        var middle = Vector3.zero;
        if (native)
        {
            loose = U.Instantiate(native, wirePlace, Quaternion.identity);
            foreach (var t in loose.GetComponentsInChildren<Transform>(true)) t.gameObject.tag = "Untagged";
            var mesh = loose.GetComponent<MeshFilter>();
            if (mesh && mesh.sharedMesh)
            {
                var size = mesh.sharedMesh.bounds.size;
                int along = size.x >= size.y && size.x >= size.z ? 0 : size.y >= size.z ? 1 : 2;
                int up = along == 0 ? size.y >= size.z ? 1 : 2 : along == 1 ? size.x >= size.z ? 0 : 2 : size.x >= size.y ? 0 : 1;
                inside = Quaternion.LookRotation(Axis(along), Axis(up));
                middle = mesh.sharedMesh.bounds.center;
            }
            var theirs = loose.GetComponent<MeshRenderer>();
            if (theirs) U.Destroy(theirs);
            box = loose.GetComponent<BoxCollider>();
            loosebody = loose.GetComponent<Rigidbody>();
        }
        else loose = new GameObject();
        loose.name = "OrphansRifle";
        if (!box) box = loose.AddComponent<BoxCollider>();
        if (!loosebody) loosebody = loose.AddComponent<Rigidbody>();

        // The game's thing is drawn two hundred times too big and inside out, and shrunk again.
        float whole = loose.transform.localScale.x, back = Mathf.Abs(whole) > 1e-5f ? 1 / whole : 1;
        view.transform.SetParent(loose.transform, false);
        view.transform.localRotation = inside;
        view.transform.localScale = Vector3.one * back;
        view.transform.localPosition = middle - inside * mine.center * back;
        foreach (var t in view.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = loose.layer;
        // As slim as hers, or it would roll about on its bolt and its trigger guard and get stuck in every drawer.
        var slim = new Vector3(Mathf.Clamp(mine.size.x * .75f, .09f, .17f), Mathf.Clamp(mine.size.y, .1f, .36f), Mathf.Max(mine.size.z, .1f));
        var body = inside * slim * Mathf.Abs(back);
        box.center = middle;
        box.size = new Vector3(Mathf.Abs(body.x), Mathf.Abs(body.y), Mathf.Abs(body.z));
        box.excludeLayers = Leaving;
        loosebody.isKinematic = !Authority;
        loose.transform.SetPositionAndRotation(wirePlace, wireTurn);
    }

    static Vector3 Axis(int i) => i == 0 ? Vector3.right : i == 1 ? Vector3.up : Vector3.forward;

    // The box around the meshes, in the axes of the holder.
    static Bounds Around(Transform holder, Quaternion turn)
    {
        var inverse = Quaternion.Inverse(turn);
        Bounds all = default;
        bool any = false;
        foreach (var filter in holder.GetComponentsInChildren<MeshFilter>(true))
        {
            if (!filter || !filter.sharedMesh || filter.name == "Ammo") continue;
            var b = filter.sharedMesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
                var at = inverse * holder.InverseTransformPoint(filter.transform.TransformPoint(corner));
                if (!any) { all = new Bounds(at, Vector3.zero); any = true; }
                else all.Encapsulate(at);
            }
        }
        return all;
    }

    // His own rifle comes with the barrel along z and the middle at zero; the game's shotgun may not.
    static Bounds Straighten(Transform holder)
    {
        var all = Around(holder, Quaternion.identity);
        var size = all.size;
        var turn = size.x > size.z && size.x >= size.y ? Quaternion.Euler(0, -90, 0)
            : size.y > size.z ? Quaternion.Euler(90, 0, 0) : Quaternion.identity;
        var shift = turn * all.center;
        for (int i = 0; i < holder.childCount; i++)
        {
            var piece = holder.GetChild(i);
            piece.localRotation = turn * piece.localRotation;
            piece.localPosition = turn * piece.localPosition - shift;
        }
        return Around(holder, Quaternion.identity);
    }

    // The same size, place and direction as the game's shotgun has in the hand, so the game's hand camera shows it alike.
    void BuildHand()
    {
        var native = inventory ? inventory.oldShotgun : null;
        if (!native || !native.transform.parent) return;
        var root = native.transform.parent;
        // The barrels hang open until the game has loaded them, so only the stock tells the direction and the
        // place. With the barrels shut the gun is a little more than twice as long.
        var stock = native.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f && f.sharedMesh && f.name == "ShotgunHand");
        var turn = Quaternion.identity;
        Bounds theirs = default;
        if (stock)
        {
            var size = stock.sharedMesh.bounds.size;
            var long_ = size.x >= size.y && size.x >= size.z ? Vector3.right : size.y >= size.z ? Vector3.up : Vector3.forward;
            var forward = root.InverseTransformDirection(stock.transform.rotation * long_).normalized;
            // The hand holder looks the way the camera looks.
            turn = Quaternion.LookRotation(forward.z < 0 ? -forward : forward, Vector3.up);
            theirs = Around(stock, root, turn);
            theirs.max += Vector3.forward * theirs.size.z * 1.1f;
            // His is stouter than hers: a little smaller and lower it fills no more of the picture.
            theirs.center += Vector3.down * .02f;
            theirs.size *= .85f;
        }

        var holder = new GameObject(HandName) { layer = native.layer };
        holder.transform.SetParent(root, false);
        holder.SetActive(false);
        var model = GrandpaModel.Rifle(look, inventory);
        model.transform.SetParent(holder.transform, false);
        float mine = Straighten(model.transform).size.z, length = theirs.size.z;
        var place = turn * theirs.center;
        if (!(length > .05f))
        {
            Plugin.Output.LogWarning("Grandpa's rifle in the hand is placed by guess: the game's shotgun has no size.");
            length = 1.8f;
            place = new Vector3(.45f, -.45f, 1.1f);
        }
        holder.transform.localPosition = place;
        holder.transform.localRotation = turn;
        holder.transform.localScale = Vector3.one * (length / Mathf.Max(mine, .01f));
        foreach (var t in holder.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = native.layer;
        hand = holder;
        hands.Hold(holder.transform, length);
    }

    // The box around the stock of the game's shotgun, in the space of the hand holder and along the gun.
    static Bounds Around(MeshFilter filter, Transform root, Quaternion turn)
    {
        var inverse = Quaternion.Inverse(turn);
        var b = filter.sharedMesh.bounds;
        Bounds all = default;
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? b.min.x : b.max.x, (i & 2) == 0 ? b.min.y : b.max.y, (i & 4) == 0 ? b.min.z : b.max.z);
            var at = inverse * root.InverseTransformPoint(filter.transform.TransformPoint(corner));
            if (i == 0) all = new Bounds(at, Vector3.zero);
            else all.Encapsulate(at);
        }
        return all;
    }

    // ---- The shot ----

    // The game's own gun shoots: recoil, sound, the noise she hears and every hit. It asks only for the loaded
    // flag of the game's shotgun, so the flag stands for our rifle while this one script runs. Its pickup
    // never sees it, and the real shotgun keeps its own state.
    struct Trigger { public bool Watching, Ours, Real, Armed; }

    static void Patch()
    {
        if (patched) return;
        try
        {
            new Harmony("orphans.grandpa.rifle").Patch(AccessTools.Method(typeof(shootGun), "Update"),
                prefix: new HarmonyMethod(typeof(GrandpaRifle), nameof(BeforeShot)),
                finalizer: new HarmonyMethod(typeof(GrandpaRifle), nameof(AfterShot)));
            new Harmony("orphans.grandpa.rifle").Patch(AccessTools.Method(typeof(PickUp), "Update"),
                prefix: new HarmonyMethod(typeof(GrandpaRifle), nameof(BeforePick)),
                finalizer: new HarmonyMethod(typeof(GrandpaRifle), nameof(AfterPick)));
            patched = true;
        }
        catch (Exception e) { Plugin.Output.LogWarning("Grandpa's rifle cannot be fired: " + e); }
    }

    static void BeforeShot(shootGun __instance, out Trigger __state)
    {
        __state = default;
        var rifle = live;
        if (rifle == null || rifle.failed || __instance != rifle.gun || !rifle.pickUp) return;
        try
        {
            __state.Watching = true;
            __state.Real = __state.Armed = rifle.pickUp.oldShotgunLoaded;
            if (!rifle.Held) return;
            __state.Ours = true;
            rifle.pickUp.oldShotgunLoaded = __state.Armed = rifle.Shells > 0 && Time.time >= rifle.readyAt && !rifle.Busy;
        }
        catch (Exception e) { rifle.Stop(e); }
    }

    static void AfterShot(Trigger __state)
    {
        var rifle = live;
        if (rifle == null || !__state.Watching || !rifle.pickUp) return;
        try
        {
            bool fired = __state.Armed && !rifle.pickUp.oldShotgunLoaded;
            if (__state.Ours)
            {
                rifle.pickUp.oldShotgunLoaded = __state.Real;
                if (fired) rifle.Fired();
            }
            else if (fired && rifle.inventory && rifle.inventory.oldShotgun && rifle.inventory.oldShotgun.activeSelf)
                rifle.hits.Shot(rifle.Eye);
        }
        catch (Exception e) { rifle.Stop(e); }
    }

    // The game's shells are taken up by its own pickup, with its own texts and sounds. It asks whether its
    // shotgun is in the hand and whether that is loaded, so while it points at a shell both stand for our rifle.
    struct Shell { public bool Ours, Have, Real, Full, Gun, Button, Ray; }

    static void BeforePick(PickUp __instance, out Shell __state)
    {
        __state = default;
        var rifle = live;
        if (rifle == null || rifle.failed || __instance != rifle.pickUp || !rifle.Held || !rifle.inventory || Input.GetKeyDown(KeyCode.Space)) return;
        try
        {
            if (!rifle.hands.AtShell()) return;
            var pick = rifle.pickUp;
            __state = new Shell
            {
                Ours = true, Have = rifle.inventory.haveoldShotgun, Real = pick.oldShotgunLoaded, Full = rifle.Shells >= RifleBook.Full || Time.time < rifle.readyAt,
                Gun = pick.ammo && pick.ammo.activeSelf, Button = pick.shootButton && pick.shootButton.activeSelf, Ray = pick.shootRay && pick.shootRay.activeSelf
            };
            rifle.inventory.haveoldShotgun = true;
            pick.oldShotgunLoaded = __state.Full;
        }
        catch (Exception e) { rifle.Stop(e); }
    }

    static void AfterPick(Shell __state)
    {
        var rifle = live;
        // The game takes its mark away again wherever it knows of no thing.
        if (rifle != null && !rifle.failed) rifle.hands.Mark();
        if (rifle == null || !__state.Ours || !rifle.pickUp) return;
        try
        {
            var pick = rifle.pickUp;
            bool took = !__state.Full && pick.oldShotgunLoaded;
            pick.oldShotgunLoaded = __state.Real;
            if (rifle.inventory) rifle.inventory.haveoldShotgun = __state.Have;
            if (!took) return;
            if (pick.ammo) pick.ammo.SetActive(__state.Gun);
            if (pick.shootButton) pick.shootButton.SetActive(__state.Button);
            if (pick.shootRay) pick.shootRay.SetActive(__state.Ray);
            rifle.Loaded();
        }
        catch (Exception e) { rifle.Stop(e); }
    }

    void Loaded()
    {
        readyAt = Time.time + RifleBook.Loading;
        hands.Load();
        if (!Authority) Ask(GrandpaWord.Load, new Pose(0, 0, 0, 0, 0));
        else if (book.Load(Local, Time.time)) Tell();
    }

    void Fired()
    {
        readyAt = Time.time + RifleBook.Cadence;
        hands.Kick();
        if (Authority)
        {
            if (book.Fire(Local, Time.time)) Tell();
        }
        else
        {
            debt.Shot(Time.time);
            Ask(GrandpaWord.Fire, new Pose(0, 0, 0, 0, 0));
        }
        hits.Shot(Eye);
    }

    void Stop(Exception e)
    {
        if (failed) return;
        failed = true;
        looking = false;
        Plugin.Output.LogWarning("Grandpa's rifle is switched off for this round. " + e);
        hits.Dispose();
        hands.Dispose();
        Clear();
    }

    void Clear()
    {
        if (forcedGun) StopForcing();
        if (loose) U.Destroy(loose);
        if (hand) U.Destroy(hand);
        if (flash) U.Destroy(flash);
        loose = hand = flash = null;
        box = null;
    }

    public void Dispose()
    {
        // Nobody holds what is gone, see Held.
        failed = true;
        if (live == this) live = null;
        hits.Dispose();
        shells.Dispose();
        hands.Dispose();
        Clear();
    }
}
