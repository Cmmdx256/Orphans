using System;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

// The wire only addresses locally registered scene objects and explicit controls.
// No incoming object paths, type names, method names or serialized Unity objects.
internal sealed partial class House
{
    readonly Room room;
    sealed class Value
    {
        public Func<int> Read;
        public Action<int> Set;
        public int Last, Limit;
        public Op Kind;
        public bool InitialOnly;
    }
    readonly Dictionary<uint, Value> values = new();
    static readonly string[][] tagGroups ={
        new[]{"innerdoorClosed","innerdoorOpen","innerdoorLocked","bastudoorLocked","prisondoorlocked","steeldoorLocked"},
        new[]{"smalldoorClosed","smalldoorOpen","smalldoorLocked","steeldoorLocked"},
        new[]{"bakluckaClosed","bakluckaOpen","bakluckaLocked"},
        new[]{"garde1Closed","garde1Open"},new[]{"kitchenDoor1Closed","kitchenDoor1Open"},new[]{"kitchenDoor2Closed","kitchenDoor2Open"},
        new[]{"kylClosed","kylOpen"},new[]{"loda1Closed","loda1Open"},new[]{"loda2Closed","loda2Open"},
        new[]{"motorhuvClosed","motorhuvOpen"},new[]{"vitrindoorRclosed","vitrindoorRopen"},new[]{"vitrindoorLclosed","vitrindoorLopen"},
        new[]{"vitrindoorVRLclosed","vitrindoorVRLopen"},new[]{"vitrindoorVRRclosed","vitrindoorVRRopen"},
        new[]{"irondoors","irondoorsOpen"}
    };
    void Number<T>(string name, int max, bool initial = false) where T : MonoBehaviour
    {
        var p = typeof(T).GetProperty(name);
        if (p?.PropertyType != typeof(float) || !p.CanWrite) return;
        foreach (var c in U.FindObjectsOfType<T>(true))
        {
            int Read() => c ? Math.Clamp((int)(float)p.GetValue(c), 0, max) : 0;
            void Set(int n) { if (c) p.SetValue(c, (float)n); }
            values.TryAdd(Key("num:" + Path(c.transform) + ":" + name), new Value { Read = Read, Set = Set, Last = Read(), Limit = max, Kind = Op.Counter, InitialOnly = initial });
        }
    }
    void Tags(GameObject o, string tag)
    {
        foreach (var group in tagGroups)
        {
            int ix = Array.IndexOf(group, tag);
            if (ix < 0) continue;
            values.TryAdd(Key("tag:" + Path(o.transform)), new Value
            {
                Read = () => o ? Array.IndexOf(group, o.tag) : -1,
                Set = k => { if (o) o.tag = group[k]; },
                Last = ix,
                Limit = group.Length - 1,
                Kind = Op.Tag
            }); return;
        }
    }
    static Change Numeric(Op op, uint id, int n) => new Change(op, id, new Pose(n, 0, 0, 0, 0));
    readonly Dictionary<uint, Switch> switches = new();
    readonly Dictionary<uint, (Animation a, string clip)> clips = new();
    readonly List<(Animation a, List<(uint id, AnimationState state)> states)> anims = new();
    readonly Dictionary<int, uint> playing = new();
    readonly Dictionary<uint, Item> items = new();
    readonly Dictionary<int, string> paths = new();
    readonly HashSet<int> registered = new();
    readonly Transform player;
    // The bedroom pickup, held light, and its controller belong to this
    // copy of the game, even when the other players chose the same light.
    readonly Transform[] personal;
    bool Personal(Transform t)
    {
        if (t.IsChildOf(player)) return true;
        foreach (var root in personal) if (root && t.IsChildOf(root)) return true;
        return false;
    }
    readonly carFrontSensor car;
    readonly escapeSpiderCellarTrigger tunnel;
    public event Action<int, Change> NativeEvent;
    public event Func<int, Change, bool> Chalk;
    public event Action CaughtUp;
    public event Action<int, byte> EscapeEvent;
    byte result;
    public byte Result { get { byte value = result; result = 0; return value; } }
    public bool Synchronized => synced;
    float scan;
    bool synced;
    internal static uint Key(string s)
    {
        uint h = 2166136261; foreach (char c in s) h = unchecked((h ^ c) * 16777619); return h;
    }
    string Path(Transform t)
    {
        var n = t.GetInstanceID();
        if (paths.TryGetValue(n, out string p)) return p;
        string part = t.name; var parent = t.parent;
        int ordinal = 0;
        if (parent) for (int i = 0; i < t.GetSiblingIndex(); i++) if (parent.GetChild(i).name == part) ordinal++;
        return paths[n] = (parent ? Path(parent) + "/" : "") + part + "#" + ordinal;
    }
    sealed class Switch
    {
        public Func<bool> Read;
        public Action<bool> Set;
        public bool Last, InitialOnly, HostOnly, Reveal;
        public Item Pickup;
        public Op Kind;
    }
    void Bind(string key, Op kind, Func<bool> read, Action<bool> set, bool initial = false, bool hostOnly = false)
    {
        switches.TryAdd(Key(key), new Switch { Read = read, Set = set, Last = read(), Kind = kind, InitialOnly = initial, HostOnly = hostOnly });
    }
    void Active(GameObject obj, bool initial = false, bool hostOnly = false)
    {
        if (!obj || !obj.scene.IsValid() || Personal(obj.transform) || !registered.Add(obj.GetInstanceID())) return;
        Bind("on:" + Path(obj.transform), Op.Active, () => obj && obj.activeSelf, on => { if (obj) obj.SetActive(on); }, initial, hostOnly);
    }
    void Flags<T>(string fields, bool references = false, bool hostOnly = false) where T : MonoBehaviour
    {
        var allow = fields.Split(' ').ToHashSet();
        foreach (var c in U.FindObjectsOfType<T>(true))
        {
            foreach (var p in typeof(T).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
            {
                if (references && p.PropertyType == typeof(GameObject) &&
                   (allow.Contains(p.Name) || typeof(T) == typeof(startNewDay) && p.Name.StartsWith("OP", StringComparison.Ordinal)))
                {
                    Active((GameObject)p.GetValue(c), typeof(T) == typeof(startNewDay), hostOnly); continue;
                }
                if (!allow.Contains(p.Name) || p.PropertyType != typeof(bool) || !p.CanWrite) continue;
                Bind(Path(c.transform) + ":" + typeof(T).Name + ":" + p.Name, Op.Flag, () => c && (bool)p.GetValue(c), on => { if (c) p.SetValue(c, on); }, hostOnly: hostOnly);
            }
        }
    }
    static bool WorldClip(string s)
    {
        string n = s.ToLowerInvariant();
        return n.Contains("open") || n.Contains("close") || n.Contains("locked") ||
            n.Contains("lucka") || n.Contains("spak") || n.Contains("screw") || n.Contains("hiss") ||
            n.Contains("skjutplatta") || n.Contains("bastubom") || n.Contains("garageport") ||
            n is "sprintanim" or "giljotinon" or "bookshelfmove" or "dlockanim" or "carreverse" or "carforward" or "carreverse2" or "rotatespinlock" or "cutchain" or "gallerhole" or "secretdoorbutton";
    }
    static bool Interactable(string tag) => ("hanglock hanglockgarage phpadlock plankavind planka screw1 screw2 screwout1 screwout2 screwout3 screwout4 screwspidercellar bluekabel bluekabelcellar bluekabelvind dpadlock lockmotor topplocksskruv vind2lock bastubomUppe").Split(' ').Contains(tag);
    public House(Room room, Transform player, startNewDay day, NativePlayers players)
    {
        this.room = room; this.player = player;
        this.players = players;
        personal = new[] { day.LanternTable, day.FlashligtTable, day.LanternControllerPlayer,
            day.FlashligtControllerPlayer, day.LanternGameController, day.FlashligtGameController,
            day.lanternAnimation }.Where(o => o).Select(o => o.transform).ToArray();
        car = U.FindObjectOfType<carFrontSensor>(true); tunnel = U.FindObjectOfType<escapeSpiderCellarTrigger>(true);
        Door<OpenCloseDoors>(); Door<OpenCloseBackdoor>(); Door<OpenCloseSmallDoors>(); Door<OpenCloseDoorVind>();
        Door<OpenCloseDoorV>(); Door<OpenCloseOldDoor>(); Door<OpenCloseLeftOldDoor>(); Door<OpenCloseKyl>();
        Door<OpenCloseKitchenDoor1>(); Door<OpenCloseKitchenDoor2>(); Door<OpenCloseLoda1>(); Door<OpenCloseLoda2>();
        Door<OpenCloseGarde1>(); Door<openCloseBaklucka>(); Door<openCloseMotorhuv>(); Door<prisonDoorOpenClose>();
        Door<openCloseVitrindoorL>(); Door<openCloseVitrindoorR>(); Door<openCloseVitrindoorVRL>(); Door<openCloseVitrindoorVRR>();
        Flags<CheckExitDoor>("lampa1ok lampa2ok planka1Bort planka2Bort hangLockBort DpadlockBort batteryLockOk extremeLockOk extraLockOK extraLockPlaced GallerHole", true);
        Flags<checkTheCar>("batteryOK topplockOK sparkplugOK fuelOK topplocksskruvar", true);
        Flags<carFrontSensor>("garagedoorOpen brickWallStart brickWallBroken", true);
        Flags<checkIronDoors>("spinnLockOK padlockOK chainsOK escapeTrigger", true);
        Flags<startNewDay>("tavelbit1 tavelbit2 tavelbit3 tavelbit4 allaTavelbitarOnPlace tavelBitPlace1 tavelBitPlace2 tavelBitPlace3", true);
        Flags<PickUp>("kugg1OK kugg2OK avklipptKabelCellar avklipptKabelVind KabelVind avklipptKabel fan fanCollider LampaDoor1 LampaDoor2 Bom DdoorLock topplockInPlace carbatteryInPlace sparkPlugInPlace sparkPlugCable meatOnPlate spiderTrigger specialkeyLock specialkeyInPlace wheelCrankInPlace woodenStickInPlace bookInPlace plankaHole kamera kameraBroken galler gallerColliders batteryOnPlace melonInPlace kugg1inPlace kugg2inPlace brunnsvevInPlace extremeLockOn extremeLockOff AllSyringe", true);
        Flags<PlayHouseLock>("kugg1OK kugg2OK"); Flags<playerVevar>("noMoreVev vevInPlace");
        Flags<skruvplatta>("skruv1 skruv2 skruvBorta Screw1 Screw2", true);
        Flags<openDoors>("secretDoorTrigger bastuBom bastuDoorCarv garageportLock bombCoffin_1 bombCoffin_2", true);
        Flags<prisonDoorOpenClose>("sprint1 sprint2 sparcle1 sparcle2 galler gallerColliders camSeeTrigger bottomCollider", true);
        Flags<skruvplattaOutside>("skruv1 skruv2 skruv3 skruv4 skruvBorta Screw1 Screw2 Screw3 Screw4", true);
        Flags<DeliverShotgunParts>("shotgunPart1 shotgunPart2 shotgunPart3 shotgunPart1Table shotgunPart2Table shotgunPart3Table Shotgun moreAmmo", true);
        Flags<giljotinTrigger>("meloninPlace touchGround melon deladMelon keyShow", true);
        Flags<SkjutplattaDoor>("doorUnlocked doorUnlockedArrow lockDel1 lockDel2", true);
        Flags<tryckplatta>("ironKlumpOnPlace bildVit bildGreen", true);
        Flags<placePlanka>("holeOpen");
        Flags<fillingFuel>("noMoreFill tanklockAnimPlayed");
        Door<lockerdoorscript>();
        Door<doorSlide>(); Flags<doorSlide>("plattaTryck");
        Flags<OpenCloseDoorV>("doorDead doorStop", true);
        Flags<screwsSpiderCellar>("lucka", true);
        Number<checkTheCar>("topplocksskruvar", 8);
        Number<screwsSpiderCellar>("countScrews", 12);
        Number<OpenCloseDoorV>("doorHealth", 100);
        Number<startNewDay>("RandomNR", 10, true);
        Number<startNewDay>("RandomPlaceObjects", 10, true);
        Number<startNewDay>("RandomNRTavelbitar", 10, true);
        Flags<CrowControl>("burdoorIsOpen CrowStartEat playerSteal shootInBur crowGetShoot crowNotShotAgain Seed seedPlate crowGone", true);
        Flags<spiderControll>("meatOnPlate foodCollider inactivateSpider inactivateSpiderTrigger", true);
        Flags<spiderControll>("spiderDead foodTime spiderStartEat", hostOnly: true);
        Flags<MomSpiderHead>("getShot", hostOnly: true);
        Inventory();
        if (room.State.BenOE) encounter = new BenOE(player, room, this);
        if (room.State.Grandpa) grandpa = new Grandpa(player, room, this, players);
        RegisterActors();
        RegisterThemes(day);
        RegisterSensors();
        RegisterProps();
        AttachEvents();
        InitTraps();
        InitSounds();
        FindReveals();
        RegisterShared();
        var loot = items.Values.Where(i => !i.Ball).ToDictionary(i => i.Prefab.gameObject.tag);
        items.TryGetValue(Key("item:christmasBall"), out var ball);
        foreach (var gift in U.FindObjectsOfType<PackageDisappearController>(true))
        {
            // The native effect destroys its controller at the end of the fade.
            // That is still an opened package for spectators and late joins.
            bool Opened() => !gift || gift.IsDisappeared || gift.hasDisappeared || gift.isFading;
            Bind("gift:" + Path(gift.transform), Op.Flag, Opened, value =>
            {
                if (!gift || value == Opened()) return;
                if (value) gift.StartDisappearEffect();
                else gift.ResetPackage();
            });
        }
        foreach (var t in U.FindObjectsOfType<Transform>(true))
        {
            var o = t.gameObject; string tag = o.tag;
            if (tag == "hanglock" && !frontPoint.HasValue) frontPoint = t.position;
            if (tag != "Untagged" && !doorByRoot.ContainsKey(t.GetInstanceID()) && !Personal(t)) Tags(o, tag);
            var item = tag == "Untagged" && t.name == "ChristmasKula" ? ball : loot.GetValueOrDefault(tag);
            if (item != null || tag == "ammo" || t.name.StartsWith("RandomPlace", StringComparison.Ordinal))
            {
                if (Personal(t) || Path(t).Contains("HandHoldObjects")) continue;
                if (item != null && !t.IsChildOf(player))
                {
                    item.Sources.Add(t);
                    var key = "on:" + Path(t);
                    // An old Active(true) or the end of a gift fade must never
                    // recreate a pickup while another hand owns it.
                    switches.Remove(Key(key));
                    registered.Add(o.GetInstanceID());
                    Bind(key, Op.Active, () => o && o.activeSelf, value =>
                    {
                        if (!o || value && item.Owner >= 0) return;
                        if (value) item.Consumed = false;
                        o.SetActive(value);
                    }, hostOnly:true);
                    switches[Key(key)].Pickup = item;
                    switches[Key(key)].Reveal = reveals.Contains(o.GetInstanceID());
                }
                else Active(o);
                continue;
            }
            if (Interactable(tag))
            {
                Active(o);
                var collider = o.GetComponent<Collider>();
                if (collider) Bind("col:" + Path(t), Op.Flag, () => collider && collider.enabled, v => { if (collider) collider.enabled = v; });
                var rb = o.GetComponent<Rigidbody>();
                if (rb) Bind("body:" + Path(t), Op.Flag, () => rb && rb.isKinematic, v => { if (rb) rb.isKinematic = v; });
            }
        }
        foreach (var a in U.FindObjectsOfType<Animation>(true))
        {
            if (Personal(a.transform)) continue;
            var group = new List<(uint, AnimationState)>();
            for (int j = 0; j < a.GetStateCount(); j++)
            {
                var st = a.GetStateAtIndex(j);
                if (a.transform == vehicleRoot || !WorldClip(st.name) && !bookAnimations.Contains(a.transform.GetInstanceID())) continue;
                uint id = Key("anim:" + Path(a.transform) + ":" + st.name);
                if (clips.TryAdd(id, (a, st.name))) group.Add((id, st));
            }
            if (group.Count > 0) anims.Add((a, group));
        }
        Plugin.Output.LogInfo($"House registry: {doors.Count} doors, {switches.Count} controls, {clips.Count} clips, {items.Count} inventory entries");
        if (room.Host)
        {
            foreach (var (id, b) in switches) room.Send(Bit(b.Kind, id, b.Last));
            foreach (var (id, v) in values) room.Send(Numeric(v.Kind, id, v.Last));
            WriteDoors(Time.realtimeSinceStartup, true);
            room.Send(new Change(Op.Synced, 0)); synced = true;
        }
    }
    static Change Bit(Op op, uint id, bool v) => new(op, id, new Pose(0, 0, 0, 0, (byte)(v ? 1 : 0)));
    sealed class Item
    {
        public Transform Prefab, Loose;
        public readonly List<Transform> Sources = new();
        public Transform LastSource;
        public Vector3 LastPosition;
        public GameObject Hand;
        public Action Clear;
        public bool Held, Ball, Seasonal, Consumed, Pending;
        public ushort Revision;
        public Vector3 Claim;
        public Transform TakenSource;
        public int Owner = -1, Dropper=-1;
        public float ReleaseAt, Settle, SettleBy;
        public Vector3 Last, Released;
        public Quaternion Turn;
        public Vector3? HolderAt;
    }
    // The native right-hand slots. Lanterns and flashlights are not items.
    static IEnumerable<(Transform Prefab, GameObject Hand, bool Ball, string Name)> HandItems(InventoryController inv)
    {
        var props = typeof(InventoryController).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
        foreach (var p in props.Where(p => p.PropertyType == typeof(Transform) && p.Name.StartsWith("new")))
        {
            var prefab = (Transform)p.GetValue(inv);
            bool ball = p.Name == "newchristmasBall";
            if (!prefab || !ball && prefab.gameObject.tag == "Untagged") continue;
            var suffix = p.Name.Substring(3);
            if (suffix.Contains("lantern", StringComparison.OrdinalIgnoreCase) ||
                suffix.Contains("flashlight", StringComparison.OrdinalIgnoreCase)) continue;
            var hand = props.FirstOrDefault(x => x.Name.Equals(suffix, StringComparison.OrdinalIgnoreCase));
            if (hand?.PropertyType != typeof(GameObject)) continue;
            var go = (GameObject)hand.GetValue(inv);
            if (go) yield return (prefab, go, ball, suffix);
        }
    }
    internal static GameObject[] Hands(InventoryController inv) =>
        inv ? HandItems(inv).Select(i => i.Hand).ToArray() : Array.Empty<GameObject>();
    void Inventory()
    {
        var inv = U.FindObjectOfType<InventoryController>(true);
        if (!inv) return;
        var props = typeof(InventoryController).GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
        foreach (var (prefab, go, ball, suffix) in HandItems(inv))
        {
            var flag = props.FirstOrDefault(x => x.Name.Equals("have" + suffix, StringComparison.OrdinalIgnoreCase));
            items.TryAdd(Key("item:" + (ball ? "christmasBall" : prefab.gameObject.tag)), new Item
            {
                Ball = ball, Seasonal = ball || prefab.gameObject.tag == "christmasbomb", Hand = go,
                Prefab = prefab,
                Clear = () =>
                {
                    // As after a drop, the button belongs to something in the hand.
                    if (go && go.activeSelf && inv && inv.dropObjectButton) inv.dropObjectButton.SetActive(false);
                    if (go) go.SetActive(false);
                    if (inv && flag?.PropertyType == typeof(bool) && flag.CanWrite) flag.SetValue(inv, false);
                }
            });
        }
    }
    static Vector3 Point(Pose d) => new(d.X, d.Y, d.Z);
    static bool InBounds(Vector3 p) => Mathf.Abs(p.x) <= 160 && Mathf.Abs(p.z) <= 160 && Mathf.Abs(p.y) <= 120;
    static Pose WorldPose(Vector3 point, Quaternion rotation, byte flags)
    {
        var r = rotation.eulerAngles;
        return new Pose(point.x, point.y, point.z, 0, flags)
        {
            ViewPitch = Mathf.Repeat(r.x, 360), ViewYaw = Mathf.Repeat(r.y, 360), ViewRoll = Mathf.Repeat(r.z, 360)
        };
    }
    static Quaternion Rotation(Pose p) => Quaternion.Euler(p.ViewPitch, p.ViewYaw, p.ViewRoll);
    bool Nearby(int slot, Vector3 point, float radius)
    {
        if (!room.State.Alive(slot)) return false;
        var pose = room.State.Players[slot];
        return pose.Ready && (Point(pose) - point).sqrMagnitude <= radius * radius;
    }
    static Pose DropPose(Vector3 p, int slot) =>
        new(CoopState.Within(p.x, 160), CoopState.Within(p.y, 120), CoopState.Within(p.z, 160), 0, (byte)slot);
    static Transform FindLoose(Item item)
    {
        if (item.Ball)
        {
            var ball = GameObject.Find(item.Prefab.name + "(Clone)");
            return ball ? ball.transform : null;
        }
        foreach (var g in GameObject.FindGameObjectsWithTag(item.Prefab.gameObject.tag))
            if (g.name.EndsWith("(Clone)", StringComparison.Ordinal)) return g.transform;
        return null;
    }
    static void Place(Item item, Vector3 pos, Pose at = default)
    {
        if (!item.Loose) item.Loose = FindLoose(item);
        if (!item.Loose)
        {
            // It arrives upright although it may lie flat where it was last seen. Started
            // inside the thin floor it would fall out of the house.
            item.Loose = U.Instantiate(item.Prefab, pos, Quaternion.identity);
            float low = pos.y;
            if (at.FieldOfView <= 0)
                foreach (var c in item.Loose.GetComponentsInChildren<Collider>())
                    if (c && !c.isTrigger) low = Mathf.Min(low, c.bounds.min.y);
            pos.y += Mathf.Min(pos.y - low, 1.5f) + .03f;
        }
        // Lying the same way as on the other computers keeps it on top of the thin floor.
        if (at.FieldOfView > 0) item.Loose.rotation = Quaternion.Euler(at.ViewPitch, at.ViewYaw, at.ViewRoll);
        item.Loose.position = pos;
        var body = item.Loose.GetComponent<Rigidbody>();
        if (body && !body.isKinematic) body.linearVelocity = body.angularVelocity = Vector3.zero;
    }
    // The original pickup can destroy or reparent a scene object before
    // the next poll. Keep its last world position for layouts with other paths.
    void RememberSource(Item item)
    {
        Transform nearest = item.Loose;
        float distance = nearest ? Vector3.Distance(nearest.position, player.position) : float.MaxValue;
        foreach (var t in item.Sources)
        {
            if (!t || !t.gameObject.activeInHierarchy) continue;
            float d = Vector3.Distance(t.position, player.position);
            if (d >= distance) continue;
            distance = d;
            nearest = t;
        }
        if (!nearest) return;
        item.LastSource = nearest;
        item.LastPosition = nearest.position;
    }
    void Pick(Item item, int owner, Vector3 source)
    {
        item.Pending = !room.Host && owner == room.Slot;
        item.Claim = source;
        item.Owner = owner;
        item.TakenSource = null;
        item.Consumed = false;
        item.Dropper = -1;
        item.ReleaseAt = item.Settle = 0;
        // Someone may leave right after taking it.
        item.HolderAt = room.Host && room.State.Players[owner].Ready ? Point(room.State.Players[owner]) : null;
        if (owner != room.Slot) { item.Clear(); item.Held = false; }
        var loose = item.Loose ? item.Loose : FindLoose(item);
        if (loose)
        {
            loose.gameObject.SetActive(false);
            U.Destroy(loose.gameObject);
        }
        else
        {
            float best = 3f;
            foreach (var t in item.Sources)
            {
                if (!t || !t.gameObject.activeInHierarchy) continue;
                float distance = Vector3.Distance(t.position, source);
                if (distance >= best) continue;
                best = distance;
                item.TakenSource = t;
            }
            if (item.TakenSource) item.TakenSource.gameObject.SetActive(false);
        }
        if (item.Seasonal && item.Sources.Count == 1)
        {
            item.TakenSource = item.Sources[0];
            if (item.TakenSource) item.TakenSource.gameObject.SetActive(false);
        }
        item.Loose = item.LastSource = null;
    }

    // Advances on release so delayed requests cannot claim a new drop.
    static Change ItemChange(Op op, uint id, Item item, Vector3 pos, int owner)
    {
        var data = DropPose(pos, owner) with { Prompt = item.Revision };
        if (item.Loose)
        {
            var turn = item.Loose.eulerAngles;
            data = data with { FieldOfView = 1, ViewPitch = Mathf.Repeat(turn.x, 360), ViewYaw = Mathf.Repeat(turn.y, 360), ViewRoll = Mathf.Repeat(turn.z, 360) };
        }
        return new(op, id, data);
    }

    void SendItem(uint id, Item item, int slot)
    {
        if (item.Owner < 0 && !item.Loose && !item.Consumed) return;
        int owner = item.Owner >= 0 ? item.Owner : Math.Max(0, item.Dropper);
        room.Send(ItemChange(Op.Take, id, item, item.Claim, owner), slot);
        if (item.Owner < 0)
            room.Send(ItemChange(item.Loose ? Op.Drop : Op.Used, id, item,
                item.Loose ? item.Loose.position : item.Last, owner), slot);
    }
    // The sender already changed its own copy. When nobody moved the item here there is no
    // claim to repeat, so empty that hand and put the original back.
    void Reject(uint id, Item item, int slot)
    {
        if (item.Owner >= 0 || item.Loose || item.Consumed) { SendItem(id, item, slot); return; }
        room.Send(ItemChange(Op.Used, id, item, item.Last, 0), slot);
        foreach (var (key, b) in switches)
            if (b.Pickup == item) SendSwitch(key, b, slot);
    }
    void SendSwitch(uint id, Switch b, int slot)
    {
        var bit = Bit(b.Kind, id, b.Read());
        if (b.Pickup != null) bit = bit with { Data = bit.Data with { Prompt = b.Pickup.Revision } };
        room.Send(bit, slot);
    }
    void SendValue(uint id, Value v, int slot)
    {
        int current = v.Read();
        if (current >= 0 && current <= v.Limit) room.Send(Numeric(v.Kind, id, current), slot);
    }
    // The sender went down here before it knew. Its own copy already changed, so answer with
    // what is still true instead of leaving it in a different house.
    readonly RecentWrites writes = new();
    readonly float[] refused = new float[Frame.MaxPlayers], accepted = new float[Frame.MaxPlayers];
    void Correct(int slot, Change e)
    {
        if (e.Op is Op.Flag or Op.Active or Op.Counter or Op.Tag) refused[slot] = Time.realtimeSinceStartup;
        if (e.Op is Op.Flag or Op.Active && switches.TryGetValue(e.Id, out var b) && b.Kind == e.Op) SendSwitch(e.Id, b, slot);
        else if (e.Op is Op.Counter or Op.Tag && values.TryGetValue(e.Id, out var v) && v.Kind == e.Op) SendValue(e.Id, v, slot);
        else if (e.Op == Op.Take && items.TryGetValue(e.Id, out var it)) Reject(e.Id, it, slot);
        // Doors repeat their own state. Anything else goes back to its last clip, or to the start.
        else if (e.Op == Op.Clip && clips.TryGetValue(e.Id, out var c) && c.a &&
            !doorByRoot.ContainsKey(c.a.transform.GetInstanceID()))
        {
            bool ran = lastClip.TryGetValue(c.a.transform.GetInstanceID(), out uint last);
            room.Send(new Change(Op.Clip, ran ? last : e.Id, new Pose(0, 0, 0, 0, (byte)(ran ? 1 : 2))), slot);
        }
    }
    // A pickup has to be near a copy this computer knows. With none known the native game may
    // have moved it first, and the claim stands.
    bool WithinReach(Item item, int slot, ref Vector3 claim)
    {
        bool known = item.Loose;
        if (known && Nearby(slot, item.Loose.position, 9)) return true;
        Transform taken = null;
        foreach (var t in item.Sources)
        {
            if (!t || !t.gameObject.activeInHierarchy) continue;
            known = true;
            if (Nearby(slot, t.position, 9) &&
                (!taken || (t.position - claim).sqrMagnitude < (taken.position - claim).sqrMagnitude)) taken = t;
        }
        // Everyone hides this copy, even when the guest saw it somewhere else.
        if (taken) claim = taken.position;
        return taken || !known;
    }
    public bool CanShowHand(GameObject hand)
    {
        foreach (var item in items.Values)
            if (item.Hand == hand) return item.Owner == room.Slot && !item.Pending;
        return true;
    }
    // Who carries something in his hands, or -1.
    internal int Holder(string hand)
    {
        foreach (var item in items.Values) if (item.Owner >= 0 && item.Hand && item.Hand.name == hand) return item.Owner;
        return -1;
    }

    public bool OwnsWeapon(int source, string name) =>
        items.Values.Any(i => i.Owner == source && i.Hand && i.Hand.name == name);

    public void ReleaseHeld()
    {
        foreach (var (id, item) in items)
        {
            if (item.Owner != room.Slot || !item.Hand || !item.Hand.activeSelf) continue;
            var point = player.position + Vector3.up * .4f;
            item.Clear();
            item.Held = false;
            item.ReleaseAt = 0;
            item.Owner = -1;
            item.Dropper = room.Slot;
            Place(item, point);
            item.Last = point = item.Loose.position;
            item.Turn = item.Loose.rotation;
            item.Settle = Time.realtimeSinceStartup + 3;
            item.Revision++;
            Dropped(item);
            room.Send(ItemChange(Op.Drop, id, item, point, room.Slot));
        }
    }
    void Items(float now)
    {
        foreach (var (id, it) in items)
        {
            bool held = it.Hand && it.Hand.activeSelf;
            if (it.Owner >= 0 && it.TakenSource && it.TakenSource.gameObject.activeSelf)
                it.TakenSource.gameObject.SetActive(false);
            // Native collisions destroy dropped ornaments and bombs. A guest
            // whose local collision happened later must also lose the loose copy.
            if (room.Host && it.Seasonal && !ReferenceEquals(it.Loose,null) && !it.Loose &&
                it.Owner < 0 && !held && it.Dropper >= 0)
            {
                it.Loose = null;
                it.Consumed = true;
                it.Revision++;
                room.Send(ItemChange(Op.Used,id,it,it.Last,it.Dropper));
            }
            if (it.Consumed && room.Host && it.Sources.Any(t => t && t.gameObject.activeInHierarchy))
                it.Consumed = false;
            if (held && it.Owner == room.Slot && !room.State.Alive(room.Slot))
            {
                ReleaseHeld();
                return;
            }
            if (held && (it.Consumed || it.Owner >= 0 && it.Owner != room.Slot || !room.State.Alive(room.Slot)))
            {
                it.Clear();
                it.Held = false;
                continue;
            }
            if (!held && !it.Held && it.Owner < 0) RememberSource(it);
            if (held != it.Held)
            {
                it.Held = held;
                if (held)
                {
                    if (it.Owner == room.Slot) { it.ReleaseAt = 0; continue; }
                    var source = ReferenceEquals(it.LastSource, null) ? player.position : it.LastPosition;
                    Pick(it, room.Slot, source);
                    room.Send(ItemChange(Op.Take, id, it, source, room.Slot));
                }
                else if (it.Owner == room.Slot) { it.ReleaseAt = now + .24f; releasedAt = now; }
            }
            if (it.Owner == room.Slot && it.ReleaseAt > 0 && now >= it.ReleaseAt)
            {
                it.ReleaseAt = 0; it.Loose = FindLoose(it);
                it.Owner = -1; it.Dropper=room.Slot;
                if (it.Loose) { it.Last = it.Loose.position; it.Turn = it.Loose.rotation; it.Settle = now + 3; Dropped(it); }
                it.Consumed = !it.Loose;
                it.Revision++;
                room.Send(ItemChange(it.Loose ? Op.Drop : Op.Used, id, it, it.Last, room.Slot));
            }
            if (it.Loose && it.Settle > now && (Vector3.Distance(it.Loose.position, it.Last) > .12f ||
                Quaternion.Angle(it.Loose.rotation, it.Turn) > 8))
            {
                it.Last = it.Loose.position; it.Turn = it.Loose.rotation; room.Send(ItemChange(Op.Position,id,it,it.Last,room.Slot));
            }
            if (room.Host && it.Owner >= 0 && room.State.Has(it.Owner) && room.State.Players[it.Owner].Ready)
                it.HolderAt = Point(room.State.Players[it.Owner]);
            if (room.Host && it.Owner >= 0 && !room.State.Has(it.Owner))
            {
                it.Owner = -1;it.Dropper=0;
                Place(it,(it.HolderAt ?? player.position)+Vector3.up);
                Dropped(it);
                it.Revision++;
                room.Send(ItemChange(Op.Drop, id, it, it.Loose.position, 0));
            }
        }
    }
    // A late guest requests state after registering its native components. Send
    // current values, never replay old interactions, hits or day transitions.
    void SendCurrent(int slot)
    {
        foreach (var (id,b) in switches) SendSwitch(id,b,slot);
        foreach (var (id,v) in values) SendValue(id,v,slot);
        // A port or bookcase that was opened once keeps no other state than its last clip.
        foreach (var id in lastClip.Values)
            if (clips.TryGetValue(id,out var c) && c.a) room.Send(new Change(Op.Clip,id,new Pose(0,0,0,0,1)),slot);
        foreach (var (id,d) in doors)
        {
            if (!d.Root || !d.Control) continue;
            var current = d.Capture();
            if (InBounds(Point(current))) room.Send(new Change(Op.Door,id,current),slot);
        }
        foreach (var (id,p) in props)
        {
            if (!p.Root) continue;
            var current = p.Capture();
            if (InBounds(Point(current))) room.Send(new Change(Op.Prop,id,current),slot);
        }
        // Unmoving and inactive actors may never produce another delta.
        foreach (var (id,a) in actors)
            if (a.Received) room.Send(new Change(Op.Actor,id,a.Last),slot);
        foreach (var (id,t) in traps)
            if (t.Native && !t.PendingRemoval && t.Last.Ready) room.Send(new Change(Op.Trap,id,t.Last),slot);
        foreach (var (id,it) in items)
        {
            SendItem(id,it,slot);
        }
        encounter?.CatchUp(slot);
        grandpa?.CatchUp(slot);
        room.Send(new Change(Op.Synced,0),slot);
        CaughtUp?.Invoke();
    }
    bool Apply(int src, Change e)
    {
        if (e.Op == Op.BenOE || BenOE.IsMotion(e))
        {
            if (!room.Host && src == 0) encounter?.Receive(e);
            return false;
        }
        if (e.Op == Op.Grandpa || Grandpa.IsMotion(e))
        {
            // Guests only ask, and only while they are alive. The host answers everybody.
            if (room.Host ? src is > 0 and < Frame.MaxPlayers && e.Op == Op.Grandpa && room.State.Alive(src) : src == 0) grandpa?.Receive(src, e);
            return false;
        }
        if (e.Op == Op.RequestState)
        {
            if (room.BeginCatchup(src)) SendCurrent(src);
            return false;
        }
        if (room.Host && (src <= 0 || src >= Frame.MaxPlayers || !room.State.Has(src) ||
            !room.State.Alive(src) && e.Op is not (Op.Fall or Op.Drop or Op.Used)))
        {
            if (src > 0 && src < Frame.MaxPlayers && room.State.Has(src)) Correct(src, e);
            return false;
        }
        if (e.Op == Op.Chalk) return Chalk?.Invoke(src, e) == true;
        if (e.Op is Op.Strike or Op.EnemyRig or Op.Ride)
        {
            NativeEvent?.Invoke(src, e);
            return false;
        }
        if (e.Op == Op.Doll)
        {
            if (!room.Host && src == 0) NativeEvent?.Invoke(src, e);
            return false;
        }
        if (e.Op == Op.Rout)
        {
            if (!room.Host && src == 0) NativeEvent?.Invoke(src, e);
            return false;
        }
        if (e.Op == Op.Sound) return ReadSound(src, e);
        if (e.Op == Op.Fall)
        {
            int slot = (int)((e.Id >> 4) & 15);
            var frame = room.State;
            if ((e.Id >> 8) != frame.Day || (e.Id & 15) >= BodyTrack.Parts || slot >= Frame.MaxPlayers ||
                !frame.Has(slot) || slot == room.Slot || room.Host && (slot != src || frame.Alive(src))) return false;
            NativeEvent?.Invoke(src, e);
            return true;
        }
        if (e.Op is Op.Door or Op.DoorRepair) { ReadDoor(src, e); return false; }
        if (e.Op == Op.Prop) { ReadProp(src, e); return false; }
        if (e.Op == Op.Trap) { ReadTrap(src, e); return false; }
        if (e.Op == Op.Sensor) { ReceiveSensor(src, e); return false; }
        if (e.Op == Op.Actor || e.Op == Op.ActorClip) { ReadActor(e); return false; }
        if (e.Op == Op.Synced) { if (!room.Host) { synced = true; quietUntil = Time.realtimeSinceStartup + 3; } return false; }
        if (e.Op == Op.DayEnd || e.Op == Op.Down)
        {
            if (e.Op == Op.Down && e.Data.Flags is < 1 or > (byte)Hit.Grandpa) return false;
            if (e.Id == room.State.Day && (e.Op == Op.Down) == room.Host)
                NativeEvent?.Invoke(src, e);
            return false;
        }
        if (e.Op == Op.End)
        {
            if (e.Id is not (1 or 3)) return false;
            if (!room.Host || !room.State.Has(src) || !room.State.Players[src].Ready) return false;
            if (e.Data.Flags != 0 || !ValidExit(src, e.Id)) return false;
            EscapeEvent?.Invoke(src, (byte)e.Id);
            return false;
        }
        if (e.Op == Op.Flag || e.Op == Op.Active)
        {
            // Trusted-client alpha: this is structural validation, not puzzle-legality validation.
            // See AGENTS.md before adding proximity or prerequisite checks here.
            if (!switches.TryGetValue(e.Id, out var b) || b.Kind != e.Op || room.Host && b.InitialOnly || e.Data.Flags > 1) return false;
            bool value = e.Data.Flags == 1;
            if (room.Host && b.HostOnly && !(value && b.Reveal && b.Pickup is { Owner: < 0, Consumed: false } shown && !shown.Loose))
            {
                if (b.Reveal) SendSwitch(e.Id, b, src);
                return false;
            }
            if (!room.Host && b.Pickup != null)
            {
                if (!synced) b.Pickup.Revision = e.Data.Prompt;
                if (value && b.Pickup.Owner < 0) b.Pickup.Consumed = false;
            }
            if (b.Read() != value) b.Set(value);
            // The native pickup may have destroyed this computer's copy before the host refused it.
            if (value && synced && !room.Host && b.Pickup is { Owner: < 0 } back && !back.Loose && back.Claim != default && !b.Read() &&
                !back.Sources.Any(t => t && t.gameObject.activeInHierarchy)) Place(back, back.Claim);
            b.Last = b.Read(); return true;
        }
        if (e.Op == Op.Counter || e.Op == Op.Tag)
        {
            if (!values.TryGetValue(e.Id, out var v) || v.Kind != e.Op || room.Host && v.InitialOnly) return false;
            int n = (int)e.Data.X;
            if (n < 0 || n > v.Limit || n != e.Data.X) return false;
            if (v.Read() != n) v.Set(n);
            v.Last = n; return true;
        }
        if (e.Op == Op.Clip)
        {
            if (!clips.TryGetValue(e.Id, out var c) || !c.a || !c.a.gameObject.activeInHierarchy || room.Host && e.Data.Flags != 0) return false;
            if (!BeginDoorClip(c.a.transform.GetInstanceID(), src, Time.realtimeSinceStartup)) return false;
            if (!c.a.IsPlaying(c.clip)) c.a.Play(c.clip);
            if (e.Data.Flags != 0)
            {
                // Someone who joins later sees the result, not the movement.
                var state = c.a.GetState(c.clip);
                if (state) state.normalizedTime = e.Data.Flags == 2 ? 0 : 1;
                c.a.Sample();
                if (e.Data.Flags == 2) { c.a.Stop(); return true; }
            }
            playing[c.a.transform.GetInstanceID()] = e.Id;
            RememberClip(c.a, e.Id); return true;
        }
        if (!items.TryGetValue(e.Id, out var it)) return false;
        int owner = e.Data.Flags; if (owner >= Frame.MaxPlayers || room.Host && owner != src) return false;
        if (e.Op == Op.Take)
        {
            var claim = Point(e.Data);
            if (room.Host && (!CoopState.MayTake(it.Owner,it.Consumed,it.Revision,e.Data.Prompt) || !WithinReach(it, src, ref claim)))
            {
                Reject(e.Id, it, src);
                return false;
            }
            // TCP preserves order. A confirmation may arrive after the
            // requester's own drop. Do not resurrect that earlier claim.
            if (!room.Host && owner == room.Slot && (it.Owner == owner ||
                it.Dropper == owner && it.Revision == unchecked((ushort)(e.Data.Prompt + 1))))
            {
                it.Pending = false;
                return false;
            }
            it.Revision = e.Data.Prompt;
            Pick(it, owner, claim);
            if (room.Host) room.Send(e with { Data = e.Data with { X = claim.x, Y = claim.y, Z = claim.z } });
            return false;
        }
        if (e.Op == Op.Position)
        {
            if (it.Revision != e.Data.Prompt || it.Dropper!=owner || !it.Loose || it.Owner >= 0) return false;
            var travel = Point(e.Data) - it.Released;
            if (room.Host && (Vector3.Distance(it.Loose.position, Point(e.Data)) > 10 ||
                !CoopState.MaySettle(Time.realtimeSinceStartup, it.SettleBy, travel.x, travel.y, travel.z)))
            {
                // Nothing later from this drop counts, or the sender would end up somewhere else.
                it.SettleBy = 0;
                room.Send(ItemChange(Op.Position, e.Id, it, it.Loose.position, it.Dropper), src);
                return false;
            }
            // Only a refusal comes back to the one who dropped it.
            if (owner == room.Slot) it.Settle = 0;
            Place(it, Point(e.Data), e.Data); return true;
        }
        if (e.Op != Op.Drop && e.Op != Op.Used) return false;
        if (room.Host && !CoopState.MayRelease(it.Owner,src,it.Revision,e.Data.Prompt))
        {
            Reject(e.Id,it,src);
            return false;
        }
        if (room.Host && (e.Op == Op.Drop ? Vector3.Distance(Point(e.Data), Point(room.State.Players[src])) > 14 :
            CoopState.ReturnsItem(room.State.Alive(src), Time.realtimeSinceStartup, refused[src], accepted[src])))
        {
            var safe = (room.State.Players[src].Ready ? Point(room.State.Players[src]) : it.HolderAt ?? player.position) + Vector3.up;
            Place(it,safe);
            it.Owner = -1;
            it.Dropper = 0;
            it.Revision++;
            Dropped(it);
            room.Send(ItemChange(Op.Drop,e.Id,it,safe,0));
            return false;
        }
        it.Pending = false;
        it.Revision = e.Data.Prompt;
        it.Consumed = e.Op == Op.Used;
        it.ReleaseAt = it.Settle = 0;
        it.Owner = -1; it.Dropper=owner;
        if (e.Op == Op.Drop)
        {
            // It lies there although this hand may have closed around it a moment ago.
            if (!room.Host) { it.Clear(); it.Held = false; }
            Place(it, Point(e.Data), e.Data);
            Dropped(it);
            it.Released = Point(e.Data);
            it.SettleBy = Time.realtimeSinceStartup + 6;
        }
        else
        {
            if (it.Loose)
            {
                it.Loose.gameObject.SetActive(false);
                U.Destroy(it.Loose.gameObject);
            }
            it.Loose = null;
            it.Clear();
            it.Held = false;
        }
        return true;
    }
    // Whether one of these players has it with them.
    internal bool Carries(string item, ushort players) =>
        items.TryGetValue(Key("item:" + item), out var it) && it.Owner >= 0 && (players & (1 << it.Owner)) != 0;
    static bool Live(GameObject g) => g && g.activeInHierarchy;
    bool shown;
    public void ShowEnding(int route)
    {
        if (shown) return;
        shown = true;
        if (route == 3 && tunnel && !Live(tunnel.escapeScene) && tunnel.escapeScene)
        {
            // The trigger may be inactive on a peer when the escape arrives.
            // Start the game's own sequence on the persistent game controller.
            var runner = U.FindObjectOfType<startNewDay>(true);
            if (runner && runner.gameObject.activeInHierarchy)
                runner.StartCoroutine(tunnel.escapeCam());
            else tunnel.escapeScene.SetActive(true);
        }
    }
    readonly Dictionary<int,uint> lastClip = new();
    void RememberClip(Animation a, uint id)
    {
        int root = a.transform.GetInstanceID();
        if (room.Host && !doorByRoot.ContainsKey(root)) lastClip[root] = id;
    }
    public void Tick()
    {
        float now = Time.realtimeSinceStartup;
        int count = 0;
        while (count++ < 1024 && room.Next(out var entry))
        {
            if(room.Host && (!room.State.Has(entry.player)||room.State.Stage!=Phase.Play))continue;
            if (!Apply(entry.player, entry.change) || !room.Host) continue;
            var e = entry.change;
            if (e.Op is Op.Flag or Op.Active or Op.Counter or Op.Tag)
            {
                accepted[entry.player] = Time.realtimeSinceStartup;
                if (writes.Record(e.Op, e.Id, entry.player, now))
                {
                    if (e.Op is Op.Flag or Op.Active) SendSwitch(e.Id, switches[e.Id], entry.player);
                    else SendValue(e.Id, values[e.Id], entry.player);
                }
            }
            for (int i = 1; i < Frame.MaxPlayers; i++) if (i != entry.player && room.State.Has(i)) room.Send(entry.change, i);
        }
        if (!synced || room.State.Stage != Phase.Play) return;
        if (room.State.Alive(room.Slot)) SampleSensors();
        SyncActors(now);
        encounter?.Tick();
        grandpa?.Tick();
        TickSounds(now);
        if (now < scan) return;
        scan = now + .05f;
        Items(now);
        bool publish = room.Host || room.State.Alive(room.Slot);
        SettleShared();
        foreach (var (id, b) in switches)
        {
            if (b.InitialOnly) continue;
            if (b.HostOnly && !room.Host)
            {
                if (b.Read() == b.Last) continue;
                if (publish && !b.Last && b.Reveal && b.Pickup is { Owner: < 0, Consumed: false })
                {
                    b.Last = true;
                    room.Send(Bit(b.Kind, id, true));
                }
                else b.Set(b.Last);
                continue;
            }
            bool v = b.Read(); if (v == b.Last) continue;
            b.Last = v;
            if (room.Host) writes.Record(b.Kind, id, 0, now);
            if (publish) room.Send(Bit(b.Kind, id, v));
        }
        foreach (var (id, v) in values)
        {
            if (v.InitialOnly) continue;
            int n = v.Read(); if (n < 0 || v.Last == n) continue;
            v.Last = n;
            if (room.Host) writes.Record(v.Kind, id, 0, now);
            if (publish) room.Send(Numeric(v.Kind, id, n));
        }
        foreach (var (a, states) in anims)
        {
            if (!a) continue; int aid = a.transform.GetInstanceID();
            bool running = false;
            foreach (var (id, st) in states) if (st && a.IsPlaying(st.name))
            {
                running = true;
                if (!playing.TryGetValue(aid, out uint old) || old != id)
                {
                    playing[aid] = id;
                    if (publish && BeginDoorClip(aid, room.Slot, now)) room.Send(new Change(Op.Clip, id));
                    RememberClip(a, id);
                }
                break;
            }
            if (!running) playing.Remove(aid);
        }
        WriteDoors(now);
        SendProps(now);
        SendTraps(now);
    }
}
