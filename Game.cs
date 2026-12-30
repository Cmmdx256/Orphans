using System;
using System.Linq;
using UnityEngine;
using UnityEngine.AI;
using Hero = UnityStandardAssets.Characters.FirstPerson.FirstPersonController_Egen;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class Game
{
    static WeakReference<Game> active;
    internal event Action MainMenuRequested;
    internal static bool TryGetActive(out Game game)
    {
        game = null;
        return active != null && active.TryGetTarget(out game);
    }
    internal void RequestMainMenu() => MainMenuRequested?.Invoke();

    readonly Room room;
    readonly Hero hero;
    readonly EnemyAIGranny brain;
    readonly EnemyEye eye;
    readonly NavMeshAgent agent;
    readonly Animation motion;
    readonly AnimationState[] clips;
    readonly Avatar[] figures = new Avatar[Frame.MaxPlayers];
    readonly startNewDay days;
    readonly endDay end;
    readonly playerDead ending;
    readonly playerCaught caught;
    readonly Camera cam;
    readonly MonoBehaviour[] controls;
    readonly NativePlayers players;
    House house;
    float nextFrame, previousScale, bootOffset;
    bool paused, requested, pending;
    int day = 1, playing = -1;
    static float Now => Time.realtimeSinceStartup;
    static float Dist(Vector3 a, Vector3 b) => Vector3.Distance(a, b);
    static Vector3 Vec(Pose p) => new(p.X, p.Y, p.Z);
    static Pose At(Transform t, int flags)
    {
        var v = t.position;
        return new Pose(v.x, v.y, v.z, t.eulerAngles.y, (byte)flags);
    }

    public Game(Room room, Hero hero, EnemyAIGranny brain)
    {
        this.room = room;
        this.hero = hero;
        this.brain = brain;
        controls = U.FindObjectsOfType<PickUp>(true).Select(c => (MonoBehaviour)c)
            .Concat(U.FindObjectsOfType<PickUpNew>(true).Select(c => (MonoBehaviour)c))
            .Concat(U.FindObjectsOfType<openDoors>(true).Select(c => (MonoBehaviour)c))
            .Where(c => c.enabled).ToArray();
        days = U.FindObjectOfType<startNewDay>(true);
        end = U.FindObjectOfType<endDay>(true);
        ending = U.FindObjectOfType<playerDead>(true);
        caught = hero.GetComponent<playerCaught>();
        cam = hero.GetComponentsInChildren<Camera>(true).FirstOrDefault(c => c.name == "Main Camera") ?? Camera.main;
        eye = brain.grannyEye.GetComponent<EnemyEye>();
        agent = brain.GetComponent<NavMeshAgent>();
        motion = brain.animationHolder.GetComponent<Animation>();
        clips = Enumerable.Range(0, motion.GetStateCount()).Select(i => motion.GetStateAtIndex(i))
            .Where(c => c).OrderBy(c => c.name, StringComparer.Ordinal).Take(64).ToArray();
        if (room.Host) players = new NativePlayers(brain, eye, hero, room);
        else FollowHost();
        active = new WeakReference<Game>(this);
    }

    // The host runs the original game. Only its network replica suppresses
    // independent pathfinding and detection.
    void FollowHost()
    {
        if (eye.enabled) eye.enabled = false;
        if (brain.enabled) brain.enabled = false;
        if (agent.enabled) agent.enabled = false;
    }

    public void Detach()
    {
        if (active != null && active.TryGetTarget(out var current) && ReferenceEquals(current, this)) active = null;
        MainMenuRequested = null;
        ClearMarks();
        RestoreEffects();
        house?.Detach();
        CloseMenu();
        StopObserving();
        if (nativeField > 0 && view) view.fieldOfView = nativeField;
        HideLights();
        foreach (var avatar in figures) avatar?.Destroy();
        foreach (var mesh in bakedHands) if (mesh) U.Destroy(mesh);
        foreach (var beam in beams) if (beam) U.Destroy(beam.gameObject);
        sight.Destroy();
        wits?.Dispose();
        players?.Detach();
    }

    Pose Local()
    {
        bool hidden = observing || !hero.gameObject.activeInHierarchy || LocalHidden();
        float head = cam.transform.position.y - hero.transform.position.y;
        bool away = hidden && !hero.gameObject.activeInHierarchy;
        bool low = away ? brain.playerHidingUnderBed || hideBed && hideBed.PlayerHiding ||
            hideBed2 && hideBed2.PlayerHiding || hideBed3 && hideBed3.PlayerHiding :
            hero.playerCrouch && (brain.playerInHole || Covered());
        var body = At(hero.transform, 1 | (hidden ? 2 : 0) | (hero.playerCrouch ? 4 : 0) | (low ? 8 : 0) | (away ? Pose.Elsewhere : 0))
            with
            {
                HeadHeight = (byte)Math.Clamp(Mathf.RoundToInt(head * 50), 0, 255),
                Pitch = (sbyte)Math.Clamp(Mathf.RoundToInt(Mathf.DeltaAngle(0, cam.transform.eulerAngles.x)), -90, 90)
            };
        var sample = CaptureView(body);
        if (!paused) sample = GestureInput(sample);
        return UI.Male.Value ? sample with { LightFlags = (byte)(sample.LightFlags | Pose.MaleModel) } : sample;
    }

    // A table, shelf or ceiling too low for a crouching body. The others see this player
    // on hands and knees there.
    bool Covered()
    {
        var t = hero.transform;
        for (int i=-1;i<2;i++)
            if (Surface(t.position+t.forward*(.4f*i),Vector3.up,1.75f,-2,out _)) return true;
        return false;
    }

    void Begin()
    {
        // The Traveller's soles are .595 units below the render origin.
        // Match the original controller once, before any crouch or hiding offsets.
        if (hero.character && hero.character.enabled && !hero.playerCrouch)
            bootOffset = Mathf.Clamp(hero.character.bounds.min.y - hero.transform.position.y + .595f, -.5f, .5f);
        previousScale = Time.timeScale;
        Time.timeScale = 0;
        hero.enabled = false;
        foreach (var c in controls) if (c) c.enabled = false;
        paused = true;
        InitializeLocalControls();
        InitializeView();
        InitializeSteps();
        InitializeEnemies();
        StartWits();
        InitializeEffects();
        InitializeWeapons();
        InitializeCar();
        house = new House(room, hero.transform, days, players);
        house.NativeEvent += OnNativeEvent;
        house.Chalk += ReceivePoint;
        if (room.Host && house.Grandpa != null) house.Grandpa.Kills = slot => KnockDown(slot, Hit.Grandpa);
        house.CaughtUp += () => dollRefresh = 0;
        house.EscapeEvent += EscapeEvent;
        if (room.JoinedLate) room.Send(new Change(Op.RequestState,0));
    }

    Frame Snapshot(Frame f, Pose[] poses)
    {
        int index = -1;
        for (int i = 0; i < clips.Length; i++)
            if (motion.IsPlaying(clips[i].name))
            {
                if (clips[i].name == "Hit" && brain.attackingPlayer) { index = i; break; }
                if (index < 0 || clips[i].weight > clips[index].weight) index = i;
            }
        var state = index < 0 ? null : clips[index];
        float phase = state ? state.normalizedTime : 0;
        float speed = state ? state.speed : 0;
        int flags = (brain.gameObject.activeInHierarchy ? 1 : 0) | (brain.animationHolder.activeSelf ? 2 : 0)
            | (brain.huntPlayer ? 4 : 0) | (brain.attackingPlayer ? 8 : 0);
        bool lost = requested && f.AllOut && ending && (ending.endSceneRunning || ending.endSceneRunning2 || ending.endSceneRunning3);
        return f with
        {
            Stage = lost ? Phase.Lost : Phase.Play,
            Players = poses, Out = down, Hits = hits, Day = (byte)Math.Clamp(day, 1, 6), Enemy = EnemyPose(flags),
            Clip = (byte)(index + 1),
            ClipTime = float.IsFinite(phase) ? phase - MathF.Floor(phase) : 0,
            ClipSpeed = float.IsFinite(speed) ? Math.Clamp(speed, -16, 16) : 0
        };
    }

    // A day that ends is over once nobody sees anything any more.
    bool Dark => (requested || end.enDayStart) && HideGuard.Dark(end);

    void Mirror(Frame f)
    {
        if (day != f.Day || Dark) return;
        bool active = f.Enemy.Ready;
        if (brain.gameObject.activeSelf != active) brain.gameObject.SetActive(active);
        if (!active) { playing = -1; return; }
        bool visible = (f.Enemy.Flags & 2) != 0;
        if (brain.animationHolder.activeSelf != visible) brain.animationHolder.SetActive(visible);
        var enemy = f.Enemy;
        if (enemyTrack.Sample(Now,out var point))
            brain.transform.SetPositionAndRotation(new(point.X,point.Y,point.Z),Quaternion.Euler(0,point.Yaw,0));
        else brain.transform.SetPositionAndRotation(Vec(enemy),Quaternion.Euler(0,enemy.Yaw,0));
        int i = f.Clip - 1;
        if (!visible || i < 0 || i >= clips.Length || !clips[i]) { playing = -1; return; }
        var clip = clips[i];
        if (playing != i || !motion.IsPlaying(clip.name))
        {
            motion.CrossFade(clip.name, .1f);
            clip.normalizedTime = f.ClipTime;
            playing = i;
        }
        clip.speed = f.ClipSpeed;
        float difference = Mathf.DeltaAngle(clip.normalizedTime * 360, f.ClipTime * 360);
        if (Math.Abs(difference) > 55) clip.normalizedTime = f.ClipTime;
    }

    float startBy;
    public bool LoadedHouse => house != null && house.Synchronized;
    public bool WaitingForHouse => room.JoinedLate && (house == null || !house.Synchronized);

    // Someone who joins late but never gets into the house would keep the day from ending.
    void RemoveStuck(Frame f)
    {
        if (f.Stage != Phase.Play) return;
        for (int i = 1; i < Frame.MaxPlayers; i++)
            if (f.Has(i) && room.Waiting(i) > 160) room.Remove(i, false);
    }

    public void Tick()
    {
        if (!hero || !brain) throw new InvalidOperationException("Sahne değişti");
        if (!room.Host) FollowHost();
        if (house == null)
        {
            if (!hero.isActiveAndEnabled) return;
            Begin();
        }
        var f = room.State;
        Listen();
        if (room.JoinedLate && paused && f.Stage == Phase.Play)
        {
            house.Tick();
            if (!house.Synchronized) return;
            days.daysCounter = day = f.Day;
        }
        if (f.Stage == Phase.Loading)
        {
            ResetPlayback();
            house.Tick();
            if (!house.Synchronized) return;
            room.SetLocal(Local());
            if (!room.Host) return;
            var initial = room.Snapshot();
            // One computer that never finishes loading must not hold everyone else.
            if (startBy == 0) startBy = Now + 90;
            for (int i = 0; i < Frame.MaxPlayers; i++)
                if (f.Has(i) && !initial[i].Ready)
                {
                    if (Now >= startBy) room.Remove(i, false);
                    if (Now >= nextFrame)
                    {
                        room.Publish(f with { Players = initial });
                        nextFrame = Now + .25f;
                    }
                    return;
                }
            f = Snapshot(f, initial);
            room.Publish(f);
        }
        if (paused)
        {
            paused = false;
            Time.timeScale = previousScale > 0 ? previousScale : 1;
            hero.enabled = true;
            foreach (var c in controls) if (c) c.enabled = true;
        }
        if (room.Host) RemoveStuck(f);
        if (f.Stage != Phase.Play)
        {
            house.StopHeldSounds();
            ResetPlayback();
            CloseMenu();
            StopObserving();
            HideLights();
            ClearDoll();
            LocalEffects(f);
            foreach (var figure in figures) figure?.Root.SetActive(false);
            if (f.ExitFor(room.Slot) != 0)
            {
                if (f.ExitFor(room.Slot) == 2) CarEnding(f.CarFor(room.Slot));
                else house.ShowEnding(f.ExitFor(room.Slot));
                return;
            }
            if (f.Stage == Phase.Lost && !requested && !end.enDayStart)
            {
                FinishDay();
            }
            return;
        }
        LocalMenu(false);
        GuardHides();
        GuardShelter();
        GuardPicture();
        // Read guest hit edges before House restores host-only spider flags.
        SyncWeapons(f);
        house.Tick();
        byte route = house.Result;
        if (route != 0 && room.Host) EscapeEvent(0, route);
        f = room.State;
        if (f.Stage != Phase.Play) return;
        UpdateCar(f);
        f = room.State;
        DayEvents(f);
        if (room.State.Stage != Phase.Play) return;
        HearBlows(room.State);
        room.SetLocal(Local());
        if (room.Host)
        {
            var poses = room.Snapshot();
            // Keep the AI loop running even when the host player has fallen into
            // spectator mode, so other players can continue being chased.
            if (!end.enDayStart && !requested && attackVictim < 0 && !brain.playerGetCaught)
            {
                players.Clever = wits?.Working == true;
                players.Pursued = wits?.Pursued ?? -1;
                players.Teddy(house.Holder("TeddyHand"));
                players.Update(f with { Out = down }, poses);
                wits?.Tick();
                if (routed) { routed = false; LeaveHide(); }
            }
            if (Now >= nextFrame)
            {
                // Guests still receive one frame about every 60 ms. Publishing more
                // often only makes that frame, and the host's own view, fresher.
                nextFrame = Now + .015f;
                f = Snapshot(f, poses);
                room.Publish(f);
            }
        }
        f = room.State;
        if (f.Stage != Phase.Play) { ResetPlayback(); return; }
        bool live = f.Day == day && !Dark;
        if (live) Playback(f);
        else ResetPlayback();
        if (!room.Host) Mirror(f);
        SyncEnemies(f);
        SyncDoll();
        for (int i = 0; i < Frame.MaxPlayers; i++) if (i != room.Slot)
        {
            if (f.Has(i) && (f.Out & (1 << i)) != 0 && !Dark && !(observing && i == watching))
            {
                EnsureAvatar(i, f.Players[i].Male);
                bool lying = DrawFall(i, figures[i]);
                if (live && (!lying || falls[i].Settled(Now))) Outline(i);
                if (lying) continue;
                // Leave the victim standing while the native swing winds up and until the
                // first sample of the falling body is here.
                if ((f.Players[i].LightFlags & Reacting) != 0 && falls[i]?.Track.Started != true)
                {
                    if ((f.Players[i].LightFlags & Falling) == 0) lastReady[i] = Now;
                    if (Now-lastReady[i] < .6f)
                    {
                        var hit = VisualPose(f.Players[i]);
                        figures[i].DisplayHands(this,hit.Away ? hit : hit with { Y = hit.Y+bootOffset });
                        continue;
                    }
                }
            }
            // Hidden is a sensor exclusion, not a network despawn.
            if (!f.Alive(i) || Dark || observing && i == watching)
            {
                if (observing && i == watching && f.Alive(i)) WatchedSteps(i, f.Players[i]);
                lastReady[i] = 0;
                figures[i]?.Root.SetActive(false);
                continue;
            }
            if (!f.Players[i].Ready)
            {
                if (Now-lastReady[i] > .35f) figures[i]?.Root.SetActive(false);
                continue;
            }
            lastReady[i] = Now;
            EnsureAvatar(i, f.Players[i].Male);
            var actor = actors[i];
            int seat = carRoot ? f.Car.SeatOf(i) : -1;
            if (seat >= 0)
            {
                figures[i].DisplayHands(this,SeatPose(f.Players[i],seat,figures[i]),default,actor);
                actor.Snap = false;
                continue;
            }
            figures[i].Seat = -1;
            var pose = VisualPose(f.Players[i]);
            actor.Track.Sample(Now,out var point);
            if (actor.Valid)
                pose = pose with { X=point.X,Y=point.Y,Z=point.Z,Yaw=point.Yaw,Pitch=(sbyte)Mathf.RoundToInt(point.Pitch) };
            if (!pose.Away) pose = pose with { Y = pose.Y + bootOffset };
            if (!observing)
            {
                // Keep overlapping bodies visible without moving the real collider.
                var offset = Vec(pose) - hero.transform.position;
                if (Math.Abs(offset.y) < 2)
                {
                    offset.y = 0;
                    if (offset.sqrMagnitude < .64f)
                    {
                        var normal = offset.sqrMagnitude < .001f ? hero.transform.forward : offset.normalized;
                        var at = hero.transform.position + normal * .8f;
                        pose = pose with { X = at.x, Z = at.z };
                    }
                }
            }
            figures[i].DisplayHands(this,pose,point,actor);
            actor.Snap = false;
        }
    }
    readonly Fitting fitting = new();
    void EnsureAvatar(int id, bool male)
    {
        (var look, male) = fitting.Wear(id, room.Look(id), male, Now);
        if (figures[id] != null && figures[id].Male == male) { figures[id].Dress(look,id); return; }
        figures[id]?.Destroy();
        figures[id] = new Avatar(look,id,male,steps);
    }

    sealed class Actor
    {
        public readonly MotionTrack Track = new();
        public bool Valid, Away, Hunted, Snap = true;
        public int Gesture, Token;
        public float Start, Speaking;
        public void Reset()
        {
            Track.Reset();
            Valid = false;
            Snap = true;
        }
    }
    readonly Actor[] actors = Enumerable.Range(0,Frame.MaxPlayers).Select(_ => new Actor()).ToArray();
    readonly MotionTrack enemyTrack = new();
    Frame lastFrame;
    int lastTarget = -2;
    void ResetPlayback()
    {
        if (lastFrame == null) { ClearMarks(); return; }
        lastFrame = null;
        enemyTrack.Reset();
        foreach (var a in actors)
        {
            a.Reset();
            a.Token = a.Gesture = 0;
            a.Speaking = 0;
        }
        ClearMarks();
    }

    void Playback(Frame f)
    {
        if (lastFrame != null && lastFrame.Day != f.Day) ResetPlayback();
        int target = observing ? watching : -2;
        bool switched = target != lastTarget;
        lastTarget = target;
        if (switched)
        {
            enemyTrack.Reset();
            foreach (var a in actors) a.Reset();
        }
        bool fresh = !ReferenceEquals(f,lastFrame);
        lastFrame = f;
        float now = Now;
        if (!room.Host && fresh)
        {
            var e = f.Enemy;
            if (!e.Ready) enemyTrack.Reset();
            else enemyTrack.Push(now,e.X,e.Y,e.Z,e.Yaw,e.Pitch);
        }
        for (int i=0;i<actors.Length;i++)
        {
            var a = actors[i];
            var p = f.Players[i];
            if (!f.Has(i))
            {
                ClearPoint(i);
                ClearOutline(i);
                falls[i] = null;
                a.Speaking = 0;
                figures[i]?.Destroy();
                figures[i] = null;
            }
            if (i == room.Slot) continue;
            if (!f.Alive(i) || !p.Ready)
            {
                a.Reset();
                a.Token = a.Gesture = 0;
                continue;
            }
            if (!fresh) continue;
            if (a.Away != p.Away) a.Reset();
            a.Away = p.Away;
            a.Hunted = CoopState.Hunted(f.Enemy.Prompt,false)==i || CoopState.Hunted(f.Enemy.Prompt,true)==i ||
                Grandpa.Current?.Hunted == i;
            ReceiveGesture(i,p,a);
            p = VisualPose(p);
            a.Track.Push(now,p.X,p.Y,p.Z,p.Yaw,p.Pitch);
            a.Valid = true;
        }
        if (observing && (f.Out & (1<<room.Slot))!=0) Outline(room.Slot);
        UpdateMarks(now);
    }

    internal void Speaking(int slot,float until) => actors[slot].Speaking = until;
    internal (float left,float right,float muffle) VoiceAt(Frame f,int slot)
    {
        var p = f.Players[slot];
        if (observing || !view || !f.Alive(room.Slot) || !f.Alive(slot) || !p.Ready ||
            p.FieldOfView<=0 && p.HeadHeight==0) return (1,1,0);
        var t = CurrentView().transform;
        var ear = t.position;
        var mouth = EyePoint(p);
        var (left,right) = VoiceMix.Gains(ear.x,ear.y,ear.z,t.eulerAngles.y,mouth.x,mouth.y,mouth.z,room.VoiceRange);
        var path = mouth-ear;
        bool wall = path.sqrMagnitude > .01f && Surface(ear,path.normalized,path.magnitude,-2,out _,false);
        return (left,right,wall ? 1 : 0);
    }
    readonly float[] lastReady = new float[Frame.MaxPlayers];
    // Under a table or in a closet the player object is still where the body belongs. In a
    // bed, coffin or car only the camera shows it.
    Pose VisualPose(Pose p)
    {
        if (!p.Away || p.FieldOfView <= 0) return p;
        var viewPoint = EyePoint(p);
        if (Dist(viewPoint, Vec(p)) > 9) return p;
        if (!p.Lying && viewPoint.y-p.Y < 1.96f) p = p with { Flags = (byte)(p.Flags | 4) };
        var root = viewPoint - (p.Lying ? Quaternion.Euler(0,p.ViewYaw,0)*Vector3.forward*1.46f :
            Vector3.up*(p.Low ? 1.56f : 2.65f));
        if (!p.Lying)
            root += 1.05f * (intoAttic != default && (viewPoint-atticCoffin).sqrMagnitude < 4 ? intoAttic :
                intoYard != default && (viewPoint-yardCoffin).sqrMagnitude < 4 ? intoYard : default);
        // The bed cameras stand .69 above the floor. The body lies on it.
        if (p.Lying) root.y += .2f;
        return p with { X=root.x,Y=root.y,Z=root.z,Yaw=p.ViewYaw };
    }
    float nativeField;
    void SetView()
    {
        if (!view || observing || reaction != Hit.None) return;
        int angle = room.LockedFov == 0 ? UI.Fov.Value : room.LockedFov;
        if (angle != 0)
        {
            if (nativeField == 0) nativeField = view.fieldOfView;
            view.fieldOfView = angle;
        }
        else if (nativeField > 0) { view.fieldOfView = nativeField; nativeField = 0; }
    }
    Stoop stoop;
    public void Hud(Frame f)
    {
        if (house != null && f.Stage == Phase.Play)
        {
            if (room.Host) wits?.Late(Time.deltaTime);
            else if (stoop != null || f.Enemy.HeadHeight != 0) (stoop ??= new Stoop(brain)).Apply(f.Enemy.HeadHeight != 0 ? 1 : 0, Time.deltaTime);
            SetView();
            if (!room.Host) LateEnemies(f);
            LocalEffects(f);
            LocalMenu(true);
            if (observing) Watch(f);
            DrawLights(f);
            if (!requested && !end.enDayStart && !menuOpen && !typing) { CarHud(f); DrawBoard(f); Grandpa.Current?.Rifle?.Hud(); }
        }
        if (!UI.Tags.Value || menuOpen || observing || reaction != Hit.None) return;
        if (house == null || !cam || f.Stage != Phase.Play || end.enDayStart || !hero.gameObject.activeInHierarchy) return;
        for (int i = 0; i < Frame.MaxPlayers; i++) if (i != room.Slot && f.Alive(i))
        {
            var p = figures[i]?.Root && figures[i].Root.activeSelf ? figures[i].Root.transform.position : Vec(f.Players[i]);
            if (f.Players[i].Ready && !f.Players[i].Hidden && Dist(hero.transform.position, p) < 15)
                Marker(p + Vector3.up * 3.2f, room.Name(i), actors[i].Speaking > Now ? UI.gold : Color.white);
        }
    }
    void Marker(Vector3 v, string label, Color color)
    {
        var p = cam.WorldToScreenPoint(v);
        if (p.z <= 0 || p.x < 0 || p.x > Screen.width) return;
        float y = Screen.height - p.y;
        UI.Label(p.x - 76, y + 1, 154, 25, label, Color.black, true);
        UI.Label(p.x - 77, y, 154, 25, label, color, true);
    }
}
