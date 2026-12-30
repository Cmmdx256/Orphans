using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

// The car escape for up to four players, in rooms only. The host decides who sits where and what the
// car does (CarState). Every computer plays that with the game's own car: its clips, sensors, sounds,
// dust and broken parts. Normal Play never gets here and keeps the original car.
internal sealed partial class Game
{
    const int CarFloor = 1;
    static bool carPatched;
    // From the driver's seat to the other three, and from the native camera to theirs. The parent of
    // that camera is turned and stretched.
    static readonly Vector3[] seatShift = { Vector3.zero, new(0, 0, -1.29f), new(-1.8f, 0, 0), new(-1.8f, 0, -1.29f) };
    static readonly Vector3[] seatView = { Vector3.zero, new(.42f, 0, 0), new(0, 0, -.365f), new(.42f, 0, -.365f) };
    // Where somebody stands after getting out, measured from the middle of the car.
    static readonly Vector3[] doorstep = { new(.52f, -1.11f, 2.69f), new(.6f, -1.11f, -3.1f), new(-1.8f, -1.11f, 2.65f), new(-1.8f, -1.11f, -2.65f) };

    Transform carRoot;
    Animation carMotion;
    checkTheCar carParts;
    carFrontSensor carFront;
    carBackSensor carRear;
    motorhuvLoss carHood;
    forwardCar carForward;
    reverseCar carReverse;
    AudioSource carDoors;
    soundEffects carEffects;
    objectFallFloor carNoise;
    Collider carNoiseFloor;
    GameObject carEdge;
    Renderer carInside;
    readonly List<Renderer> carSeats = new();
    readonly Light[] carLamps = new Light[2];
    Light carCabin;

    CarState shownCar;
    bool carShown, carLeaving, carAsked, carThrough, carEnded, carHint, carMusic;
    readonly float[] carShut = new float[Frame.MaxPlayers]; // Whom Granny pulled out, and until when the doors stay shut for them.
    int carDay = -1, carExit = -1, carDoor = -1;
    float carUntil, carIdleAt, carHitAt = .6f, carWished, carBarred, carLit, carAlarm, carWatch, carTidy;
    Vector3 carCamHome, carSpot, carWheel;

    void InitializeCar()
    {
        carForward = U.FindObjectsOfType<forwardCar>(true).FirstOrDefault();
        carReverse = U.FindObjectsOfType<reverseCar>(true).FirstOrDefault();
        carParts = U.FindObjectsOfType<checkTheCar>(true).FirstOrDefault();
        carFront = U.FindObjectsOfType<carFrontSensor>(true).FirstOrDefault();
        carRear = U.FindObjectsOfType<carBackSensor>(true).FirstOrDefault();
        carHood = U.FindObjectsOfType<motorhuvLoss>(true).FirstOrDefault();
        if (!vehicle || !carForward || !carReverse || !carParts || !carFront || !carForward.carAnimation) return;
        carMotion = carForward.carAnimation.GetComponent<Animation>();
        if (!carMotion) return;
        carCamHome = vehicle.underBedCam.transform.localPosition;
        carEffects = vehicle.soundHolder ? vehicle.soundHolder.GetComponent<soundEffects>() : null;
        carDoors = carForward.carAnimation.AddComponent<AudioSource>();
        carDoors.playOnAwake = false;
        carDoors.spatialBlend = 1;
        carDoors.minDistance = 2;
        carRoot = carForward.carAnimation.transform;
        BuildSeats();
        BuildLamps();
        if (room.Host) BuildCarNoise();
        if (carPatched) return;
        carPatched = true;
        var harmony = new Harmony("orphans.room.car");
        var keys = new HarmonyMethod(typeof(Game), nameof(OwnCar));
        foreach (var type in new[] { typeof(insideCarButton), typeof(forwardCar), typeof(reverseCar), typeof(startTheCar) })
            harmony.Patch(AccessTools.Method(type, "Update"), prefix: keys);
        harmony.Patch(AccessTools.Method(typeof(carFrontSensor), "OnTriggerEnter"), prefix: new HarmonyMethod(typeof(Game), nameof(BeforeWall)));
    }

    static Game CarGame => active != null && active.TryGetTarget(out var g) && g.carRoot ? g : null;
    // The four car keys belong to the original game outside a room and to RideCar inside one.
    static bool OwnCar() => CarGame == null;

    // The third hit would end the game on every computer at once. In a room only the wall breaks here.
    static bool BeforeWall(Collider __0)
    {
        var g = CarGame;
        if (g == null || !__0 || __0.tag != "car") return true;
        // Opening the door mid-run must not start a local ending.
        if (g.shownCar.Run != CarRun.Escape)
            return !(g.shownCar.Run == CarRun.Forward && g.shownCar.Hits == 2 && g.carFront.garagedoorOpen);
        if (g.carFront.garagedoorOpen) g.BreakWall();
        return false;
    }

    static void Show(GameObject o, bool on) { if (o && o.activeSelf != on) o.SetActive(on); }

    // ---- The host ----

    void Wish(CarWish wish, int seat = 0)
    {
        carWished = Now;
        if (room.Host) ReceiveWish(0, wish, seat);
        else room.Send(new Change(Op.Ride, (uint)day, new Pose(seat, 0, 0, 0, (byte)wish)));
    }

    void ReceiveWish(int source, CarWish wish, float seat)
    {
        var f = room.State;
        if (!room.Host || !carRoot || f.Stage != Phase.Play || !f.Alive(source) || (down & (1 << source)) != 0 || requested) return;
        var car = f.Car;
        switch (wish)
        {
            case CarWish.Leave: car = car.Leave(source); break;
            case CarWish.Board:
                if (seat is not (0 or 1 or 2 or 3) || Now < carShut[source]) return;
                if (source != 0 && (!f.Players[source].Ready || f.Players[source].Away ||
                    Dist(Vec(f.Players[source]), carRoot.position) > 7)) return;
                car = car.Board(source, (int)seat);
                break;
            case CarWish.Change: car = car.Change(source); break;
            case CarWish.Start: car = car.Start(source, CarReady(car)); break;
            case CarWish.Reverse: car = car.Drive(source, false, carFront.garagedoorOpen); break;
            case CarWish.Forward: car = car.Drive(source, true, carFront.garagedoorOpen); break;
        }
        if (car == f.Car) return;
        if (car.Moving && !f.Car.Moving)
        {
            var clip = carMotion[RunClip(car)];
            carUntil = Now + (clip ? clip.length : 2.6f) + (car.Run == CarRun.Forward ? .6f : .15f);
            carThrough = false;
        }
        room.Publish(f with { Car = car });
        nextFrame = 0;
    }

    // Battery, cylinder head, spark plug, fuel, six screws, and the key with somebody in the car.
    bool CarReady(CarState car) => carParts.batteryOK && carParts.topplockOK && carParts.sparkplugOK && carParts.fuelOK &&
        carParts.topplocksskruvar == 6 && house.Carries("carkey", car.Riders);

    void HostCar(Frame f)
    {
        int present = f.Active & ~(down | f.Out | f.Escaped);
        bool over = carDay != day && carDay >= 0 || requested || end.enDayStart;
        carDay = day;
        var car = f.Car;
        // A door closing behind the car cannot bring it back.
        if (car.Run == CarRun.Escape && !carThrough && !carFront.garagedoorOpen) car = car.Finish(false);
        // Whoever is already breaking through the wall gets away, also when the day ends behind them.
        if (over && car.Run == CarRun.Escape) { DriveAway(f, car.Keep(present)); return; }
        car = car.Keep(over ? 0 : present);
        if (car.Moving)
        {
            bool everybody = (present & ~car.Riders) == 0;
            if (Now >= carUntil || carThrough && everybody)
            {
                if (car.Run == CarRun.Escape) { DriveAway(f, car); return; }
                car = car.Finish(carFront.garagedoorOpen);
                if (car.Fronted && !car.Back) carAlarm = 0;
            }
        }
        if (car != f.Car) { room.Publish(f with { Car = car }); nextFrame = 0; }
        CarAlarm(car);
        PullOut(car);
    }

    void DriveAway(Frame f, CarState car)
    {
        ushort aboard = car.Riders;
        car = car.Finish(true);
        if (aboard == 0) { room.Publish(f with { Car = car }); nextFrame = 0; return; }
        Leave(f with { Car = car }, aboard, 2, PlayerPrefs.GetInt("DiffData") == 4);
    }

    // A running engine is loud. The game's own falling-object sound brings her to the driver's door.
    void CarAlarm(CarState car)
    {
        brain.playerStartCar = brain.grannyStandBesideCar = false;
        if (!car.Engine || Now < carAlarm || !carNoise || !brain.isActiveAndEnabled || brain.playerGetCaught ||
            brain.seePlayer || brain.huntPlayer || GrannyWits.Dazed(brain)) return;
        carAlarm = Now + 9;
        carNoise.transform.position = carRoot.position + doorstep[0] + Vector3.up * .3f;
        carNoise.StartCoroutine(carNoise.OnTriggerEnter(carNoiseFloor));
    }

    void BuildCarNoise()
    {
        var bumper = U.FindObjectsOfType<objectFallFloor>(true).FirstOrDefault(o => o && o.spawnObject);
        carNoiseFloor = U.FindObjectsOfType<Collider>(true).FirstOrDefault(c => c && c.tag == "golv");
        if (!bumper || !carNoiseFloor) return;
        var o = new GameObject("OrphansCarNoise");
        var voice = o.AddComponent<AudioSource>();
        voice.playOnAwake = false;
        voice.volume = 0; // The engine is what everybody hears.
        carNoise = o.AddComponent<objectFallFloor>();
        carNoise.Granny = bumper.Granny;
        carNoise.spawnObject = bumper.spawnObject;
        carNoise.ObjectLjud = bumper.ObjectLjud;
    }

    // As in the original, three seconds of Granny beside a standing car end the hiding. The one
    // nearest to her has to get out. The others get three more seconds.
    void PullOut(CarState car)
    {
        var at = brain.transform.position - carRoot.position;
        bool beside = car.Riders != 0 && !car.Moving && brain.isActiveAndEnabled && !brain.playerGetCaught && !brain.attackingPlayer &&
            !GrannyWits.Dazed(brain) && Mathf.Abs(at.y - doorstep[0].y) < 2.5f && Mathf.Abs(at.z) < 4.2f && at.x is > -4 and < 3.6f;
        carWatch = beside ? carWatch + Time.deltaTime : Mathf.Max(0, carWatch - 2 * Time.deltaTime);
        if (carWatch < 3) return;
        carWatch = 0;
        int nearest = -1;
        for (int i = 0; i < CarState.Places; i++)
            if (car.At(i) >= 0 && (nearest < 0 || (doorstep[i] - at).sqrMagnitude < (doorstep[nearest] - at).sqrMagnitude)) nearest = i;
        int slot = car.At(nearest);
        carShut[slot] = Now + 4;
        room.Publish(room.State with { Car = car.Leave(slot) });
        nextFrame = 0;
    }

    // ---- Every computer ----

    void UpdateCar(Frame f)
    {
        if (!carRoot) return;
        if (room.Host) { HostCar(f); f = room.State; }
        PlayCar(f.Car);
        ShineLamps(f.Car.Engine);
        ShineCabin(f.Car);
        RideCar(f);
        StepAside(f.Car);
        PaintSeats();
    }

    static string RunClip(CarState car) => car.Run switch
    {
        CarRun.Reverse => car.Reversed ? "CarReverse2" : "CarReverse",
        CarRun.Forward => "CarForward",
        _ => "CarEscape"
    };

    void PlayCar(CarState car)
    {
        carParts.engineOn = false; // Only the native exit reads this, and it would silence a car others still use.
        var old = shownCar;
        shownCar = car;
        if (!carShown) { carShown = true; CatchUpCar(car); return; }
        if (car == old) { Idle(car); return; }
        if (car.Seats != old.Seats && !car.Gone) DoorSound(old, car);
        if (car.Engine != old.Engine) Ignition(car.Engine);
        if (old.Run == CarRun.Escape && !car.Moving && !car.Gone)
        {
            Show(carFront.brickWallStart, true);
            Show(carFront.brickWallBroken, false);
            StopEscapeMusic();
        }
        if (car.Turn != old.Turn && car.Moving) StartRun(car);
        else if (!car.Moving && (old.Moving || car.Turn != old.Turn)) EndRun(car);
        Idle(car);
    }

    void Idle(CarState car)
    {
        if (carIdleAt == 0 || Now < carIdleAt) return;
        carIdleAt = 0;
        Show(vehicle.engineOnSound, car.Engine && !car.Moving);
    }

    void Ignition(bool on)
    {
        Show(vehicle.engineOffSound, !on);
        Show(vehicle.engineStartSound, on);
        if (on) carIdleAt = Now + .6f;
        else { carIdleAt = 0; Show(vehicle.engineOnSound, false); }
    }

    void DoorSound(CarState old, CarState car)
    {
        for (int i = 0; i < CarState.Places; i++)
        {
            int was = old.At(i), now = car.At(i);
            if (was == now || was == room.Slot || now == room.Slot || !carEffects) continue;
            var clip = now >= 0 ? carEffects.inCar : carEffects.outCar;
            if (clip) carDoors.PlayOneShot(clip);
            return;
        }
    }

    void StartRun(CarState car)
    {
        bool aboard = car.SeatOf(room.Slot) >= 0;
        carParts.carMoving = true;
        carFront.hitGaragedoorCounter = car.Hits;
        // Only the riders are told to open the garage door first.
        carFront.textShown = !aboard || carHint;
        if (aboard && car.Run == CarRun.Forward && !carFront.garagedoorOpen) carHint = true;
        carIdleAt = 0;
        Show(vehicle.engineOnSound, false);
        if (car.Run == CarRun.Reverse)
        {
            carReverse.reverse1Played = true;
            Again(carReverse.carReverseSound1);
            Show(carReverse.frontCrashSound, false);
            Show(carReverse.frontCrashSound2, false);
        }
        else
        {
            Again(carForward.carForwardSound);
            Show(carForward.backCrashSound, false);
            if (car.Run == CarRun.Escape && aboard)
            {
                carMusic = carForward.mainMusic && carForward.mainMusic.activeSelf;
                Show(carForward.mainMusic, false);
                Show(carForward.escapeMusic, true);
            }
        }
        // Granny is hit on the host. The others see her fall.
        Show(carForward.CarHitTriggers, room.Host && car.Run != CarRun.Escape);
        carMotion.Stop();
        carMotion.Play(RunClip(car));
    }

    static void Again(GameObject sound) { if (sound) { sound.SetActive(false); sound.SetActive(true); } }

    void EndRun(CarState car)
    {
        carParts.carMoving = false;
        carParts.forwardOK = car.Back;
        carParts.reverseOK = !car.Back;
        carFront.hitGaragedoorCounter = car.Hits;
        Show(carForward.CarHitTriggers, false);
        Damage(car);
        Park(car);
        carIdleAt = Now + .05f;
        carExit = -1;
        if (!car.Gone) return;
        Show(carForward.carForwardSound, false); // Out of earshot.
        if (carEdge) return;
        // The tunnel behind the wall is scenery: it has no side walls and its floor soon ends.
        carEdge = new GameObject("OrphansTunnelEnd");
        carEdge.transform.position = new Vector3(12.7f, 4, 0);
        carEdge.AddComponent<BoxCollider>().size = new Vector3(.4f, 14, 24);
    }

    // All computers end up with the car in exactly the same place, also when one missed the run.
    void Park(CarState car)
    {
        string name = car.Gone ? "CarEscape" : car.Back ? "CarReverse" : car.Fronted ? "CarForward" : null;
        var clip = name == null ? null : carMotion[name];
        if (!clip) return;
        carMotion.Stop();
        carMotion.Play(name);
        clip.time = clip.length - .001f;
        carMotion.Sample();
        carMotion.Stop();
    }

    // Somebody who joins late finds the car as the others left it.
    void CatchUpCar(CarState car)
    {
        if (car.Turn == 0 && car.Bits == 0) return;
        EndRun(car);
        if (car.Moving) StartRun(car);
    }

    // What the runs broke. The game does this itself during a run, unless this computer missed it.
    void Damage(CarState car)
    {
        if (car.Reversed && carRear && !carRear.bakluckaLoss) { carRear.bakluckaLoss = true; Show(carRear.baklucka, false); }
        if (car.Fronted && carHood && !carHood.MotorhuvLoss) { carHood.MotorhuvLoss = true; Show(carHood.motorhuv, false); }
        carReverse.reverse1Played = car.Reversed;
        var wall = car.Hits > 0 && carFront.brickWallStart ? carFront.brickWallStart.GetComponent<Renderer>() : null;
        if (wall) wall.material.mainTexture = car.Hits == 1 ? carFront.brokenTextureMin : carFront.brokenTextureMax;
        if (car.Gone) { Show(carFront.brickWallStart, false); Show(carFront.brickWallBroken, true); }
    }

    void BreakWall()
    {
        carThrough = true;
        var clip = carMotion["CarEscape"];
        if (clip) carHitAt = clip.time;
        Show(carFront.brickWallStart, false);
        Show(carFront.brickWallBroken, true);
        Again(carFront.crashSound);
        if (shownCar.SeatOf(room.Slot) < 0) return;
        var shake = carFront.headAnim ? carFront.headAnim.GetComponent<Animation>() : null;
        if (shake) shake.Play("HeadForward");
    }

    // ---- The player of this computer ----

    static bool CarKey(KeyCode key) => Input.GetKeyDown(key);

    void RideCar(Frame f)
    {
        var car = f.Car;
        int seat = car.SeatOf(room.Slot);
        bool able = f.Alive(room.Slot) && (down & (1 << room.Slot)) == 0 && !observing && reaction == Hit.None && !requested && !end.enDayStart;
        if (seat < 0) carLeaving = false;
        bool aboard = seat >= 0 && able && !carLeaving;
        if (aboard && !vehicle.PlayerHiding)
        {
            // Walked on, or hid somewhere else, before the host answered.
            if (!hero.gameObject.activeInHierarchy || Dist(hero.transform.position, carRoot.position) > 8) { aboard = false; carLeaving = true; }
            else EnterCar();
        }
        else if (!aboard && vehicle.PlayerHiding)
        {
            if (able && !carAsked) carBarred = Now + 4; // Granny did it.
            LeaveCar(able);
        }
        if (carLeaving && Now > carWished + .3f) Wish(CarWish.Leave);

        bool hands = able && !menuOpen && !typing && !paused && !hero.menuEnabled;
        carDoor = aboard || !able || !hero.gameObject.activeInHierarchy || car.Moving || car.Gone ? -1 : DoorHere();
        bool may = aboard ? !car.Moving : carDoor >= 0 && car.Free > 0 && Now >= carBarred && seat < 0 && !LocalHidden();
        Show(vehicle.gameObject, may);
        if (may && vehicle.button)
        {
            var picture = aboard ? vehicle.UnhideTexture : vehicle.hideTexture;
            if (picture && vehicle.button.sprite != picture) vehicle.button.sprite = picture;
        }
        bool wheel = aboard && seat == 0 && !car.Moving;
        Show(vehicle.startButton, wheel && !car.Engine);
        Show(vehicle.forwardButton, wheel && car.Engine && car.Back);
        Show(vehicle.reverseButton, wheel && car.Engine && !car.Back);
        if (aboard)
        {
            var place = carCamHome + seatView[seat];
            if (vehicle.underBedCam.transform.localPosition != place) vehicle.underBedCam.transform.localPosition = place;
            if (carExit != seat) { carExit = seat; vehicle.playerPosition.transform.position = Doorstep(seat); }
        }
        if (!hands || Now < carWished + .15f) return;
        if (may && CarKey(KeyCode.R))
        {
            // The door opens when the host says so. The driver may have pulled away in the meantime.
            carAsked = aboard;
            Wish(aboard ? CarWish.Leave : CarWish.Board, aboard ? 0 : carDoor);
        }
        else if (aboard && !car.Moving && car.Free > 0 && CarKey(KeyCode.Space)) Wish(CarWish.Change);
        else if (wheel && !car.Engine && CarKey(KeyCode.E))
        {
            if (CarReady(car)) { Wish(CarWish.Start); return; }
            // The game's own texts say whether a part or only the key is missing.
            bool key = carParts.playerHaveCarKey;
            carParts.playerHaveCarKey = house.Carries("carkey", car.Riders);
            carParts.startCar();
            carParts.playerHaveCarKey = key;
        }
        else if (wheel && car.Engine && CarKey(car.Back ? KeyCode.W : KeyCode.S)) Wish(car.Back ? CarWish.Forward : CarWish.Reverse);
    }

    int DoorHere()
    {
        var at = hero.transform.position - carRoot.position;
        return Mathf.Abs(at.y - doorstep[0].y) < 3 ? CarState.Door(at.x, at.z) : -1;
    }

    // Beside the own door, or beside the next one when something stands there.
    Vector3 Doorstep(int seat)
    {
        foreach (int door in new[] { seat, seat ^ 2, seat ^ 1, seat ^ 3 })
        {
            var at = carRoot.position + doorstep[door];
            if (!Physics.CheckCapsule(at + Vector3.up * .8f, at + Vector3.up * 2.4f, .45f, CarFloor, QueryTriggerInteraction.Ignore)) return at;
        }
        return carRoot.position + doorstep[0];
    }

    // The steps of the native button, without its keys.
    void EnterCar()
    {
        carSpot = hero.transform.position;
        carAsked = false;
        vehicle.PlayerHiding = true;
        hero.gameObject.SetActive(false);
        Show(vehicle.inCoffin, true);
        vehicle.underBedCam.transform.localEulerAngles = Vector3.zero;
        brain.playerHidingInCar = brain.hidingInCar = true;
        brain.playerNearGranny = false;
        foreach (var o in new[] { vehicle.crouchButton, vehicle.dropButtonHolder, vehicle.shootGunButtonHolder, vehicle.pickupButton,
            vehicle.openDoorButton, vehicle.mittenRing, vehicle.objectsHolder }) Show(o, false);
        if (carEffects) carEffects.CarIn();
    }

    void LeaveCar(bool beside)
    {
        if (!vehicle.PlayerHiding) return;
        vehicle.PlayerHiding = false;
        brain.playerHidingInCar = brain.hidingInCar = brain.playerStartCar = false;
        int seat = Math.Max(0, carExit);
        vehicle.playerPosition.transform.position = beside ? Doorstep(seat) : carSpot;
        Out(vehicle.inCoffin, vehicle.playerPosition, vehicle.playerCam, vehicle.crouchButton, vehicle.dropButtonHolder,
            vehicle.shootGunButtonHolder, vehicle.soundHolder, HideKind.Car);
        // Out of the door, with the back to the car.
        if (Now >= carBarred) hero.transform.eulerAngles = new Vector3(0, hero.transform.position.z > carRoot.position.z ? 0 : 180, 0);
        vehicle.underBedCam.transform.localPosition = carCamHome;
        Show(vehicle.objectsHolder, true);
        Show(vehicle.startButton, false);
        Show(vehicle.forwardButton, false);
        Show(vehicle.reverseButton, false);
        StopEscapeMusic();
        carExit = -1;
    }

    void StopEscapeMusic()
    {
        Show(carForward.escapeMusic, false);
        if (carMusic) { carMusic = false; Show(carForward.mainMusic, true); }
    }

    // Nobody is left standing inside a car that drives through them.
    void StepAside(CarState car)
    {
        if (!car.Moving || vehicle.PlayerHiding || observing || !hero.gameObject.activeInHierarchy) return;
        var body = hero.character;
        var at = hero.transform.position - carRoot.position;
        if (!body || !body.enabled || Mathf.Abs(at.y - doorstep[0].y) > 3 || Mathf.Abs(at.z) > 2.3f || at.x is < -5.4f or > 5.4f) return;
        HideGuard.Nudge(hero, new Vector3(0, 0, (at.z >= 0 ? 9 : -9) * Mathf.Min(.05f, Time.deltaTime)));
    }

    void CarHud(Frame f)
    {
        if (!carRoot || observing || end.enDayStart || requested) return;
        var car = f.Car;
        float x = Screen.width * .5f, y = Screen.height * .87f, w = Screen.width * .6f;
        if (vehicle.PlayerHiding)
        {
            if (car.SeatOf(room.Slot) < 0 || car.Moving || car.Free == 0) return;
            UI.Caption(x, y, w, car.Driver == byte.MaxValue ? UI.Tr("SPACE   Take the wheel", "BOŞLUK   Direksiyona geç")
                : UI.Tr("SPACE   Change seat", "BOŞLUK   Koltuk değiştir"));
        }
        // Above the game's own line about dropping what is in the hand.
        else if (carDoor >= 0 && car.Free < CarState.Places)
            UI.Caption(x, Screen.height * .81f, w, car.Free == 0 ? UI.Tr("The car is full", "Araba dolu") : UI.Tr("In the car", "Arabada") + "   " + (CarState.Places - car.Free) + " / " + CarState.Places);
    }

    // The game's own last scene: the tunnel camera with the car still coming through it.
    void CarEnding(bool withoutGranny)
    {
        if (carEnded || !carFront) return;
        carEnded = true;
        carLit = Now - 9;
        ShineLamps(true);
        vehicle.PlayerHiding = false;
        foreach (var o in new[] { carFront.brickWallStart, carFront.mittPrick, carFront.camInCar, carFront.granny, carFront.optionButton, carFront.CarHitTriggers,
            carFront.mainMusic, carFront.HalloweenMusic, carFront.ChristmasMusic, carFront.NightmareMusic, carFront.mainMusicHunt, carFront.HalloweenMusicHunt,
            carFront.ChristmasMusicHunt, carFront.NightmareMusicHunt }) Show(o, false);
        Show(carFront.brickWallBroken, true);
        RenderSettings.fog = false;
        hero.gameObject.SetActive(false);
        Show(withoutGranny && carFront.escapeCamNoGranny ? carFront.escapeCamNoGranny : carFront.escapeCam, true);
        var clip = carMotion["CarEscape"];
        if (!clip || carMotion.IsPlaying("CarEscape") && clip.time < carHitAt + .5f) return;
        carMotion.Stop();
        carMotion.Play("CarEscape");
        clip.time = carHitAt;
    }

    // ---- What the others see ----

    // The original car has one seat. The other three are the same one, taken from the car's own model
    // while the game runs. Nothing of it is part of the mod.
    void BuildSeats()
    {
        var inside = carRoot.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(m => m && m.name == "CarInterior");
        var source = inside ? inside.sharedMesh : null;
        if (!source || !source.isReadable) return;
        Vector3[] points = source.vertices, normals = source.normals;
        Vector2[] uv = source.uv;
        int[] index = source.triangles;
        var frame = inside.transform;
        var middle = carRoot.position;
        var part = new int[points.Length];
        Array.Fill(part, -1);
        var used = new List<int>();
        var wheel = new Bounds();
        bool round = false;
        var seat = new bool[points.Length];
        for (int i = 0; i < points.Length; i++)
        {
            var p = frame.TransformPoint(points[i]) - middle;
            seat[i] = p.x is > -.97f and < .56f && p.y is > -.76f and < .78f && p.z is > .1f and < 1.2f;
            if (!(p.x is > .7f and < .96f && p.z is > .2f and < 1.03f && p.y > -.3f)) continue;
            if (!round) wheel = new Bounds(p, Vector3.zero);
            else wheel.Encapsulate(p);
            round = true;
        }
        carWheel = round ? wheel.center : new Vector3(.83f, .3f, .62f);
        var triangles = new List<int>();
        for (int i = 0; i < index.Length; i += 3)
        {
            if (!seat[index[i]] || !seat[index[i + 1]] || !seat[index[i + 2]]) continue;
            for (int k = 0; k < 3; k++)
            {
                int v = index[i + k];
                if (part[v] < 0) { part[v] = used.Count; used.Add(v); }
                triangles.Add(part[v]);
            }
        }
        if (used.Count < 20) return;
        var mesh = new Mesh
        {
            name = "OrphansSeat", vertices = used.Select(v => points[v]).ToArray(), triangles = triangles.ToArray(),
            uv = used.Select(v => v < uv.Length ? uv[v] : Vector2.zero).ToArray()
        };
        if (normals.Length == points.Length) mesh.normals = used.Select(v => normals[v]).ToArray();
        else mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        carInside = inside.GetComponent<Renderer>();
        for (int i = 1; i < CarState.Places; i++)
        {
            var o = new GameObject("OrphansSeat") { layer = inside.gameObject.layer };
            var t = o.transform;
            t.SetParent(frame.parent, false);
            t.localPosition = frame.localPosition;
            t.localRotation = frame.localRotation;
            t.localScale = frame.localScale;
            t.position += seatShift[i];
            o.AddComponent<MeshFilter>().sharedMesh = mesh;
            var cloth = o.AddComponent<MeshRenderer>();
            cloth.sharedMaterial = carInside.sharedMaterial;
            carSeats.Add(cloth);
        }
    }

    // The garage is pitch dark. With the engine the headlights come on, after a flicker.
    void BuildLamps()
    {
        var cabin = new GameObject("OrphansCabinLight");
        cabin.transform.SetParent(carRoot, false);
        var eye = vehicle.underBedCam.transform.position;
        cabin.transform.position = new Vector3(eye.x - .75f, eye.y + .3f, carRoot.position.z);
        carCabin = cabin.AddComponent<Light>();
        carCabin.type = LightType.Point;
        carCabin.range = 3.6f;
        carCabin.color = new Color(1, .84f, .6f);
        carCabin.shadows = LightShadows.None;
        carCabin.intensity = 0;
        carCabin.enabled = false;
        for (int i = 0; i < 2; i++)
        {
            var o = new GameObject("OrphansHeadlight");
            o.transform.SetParent(carRoot, false);
            o.transform.SetPositionAndRotation(carRoot.position + new Vector3(4.55f, -.35f, i == 0 ? 1.05f : -1.05f), Quaternion.Euler(3, 90, 0));
            var lamp = carLamps[i] = o.AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.range = 30;
            lamp.spotAngle = 74;
            lamp.color = new Color(1, .85f, .6f);
            lamp.shadows = LightShadows.None;
            lamp.enabled = false;
        }
    }

    // Four people in a dark garage could not see one another. The light over the seats is on while
    // somebody sits in the car, for everyone who looks at it.
    void ShineCabin(CarState car)
    {
        if (!carCabin) return;
        float want = car.Riders != 0 && !car.Gone && !carEnded ? 1.15f : 0;
        carCabin.intensity = Mathf.MoveTowards(carCabin.intensity, want, Time.deltaTime * 2.6f);
        bool on = carCabin.intensity > .01f;
        if (carCabin.enabled != on) carCabin.enabled = on;
    }

    void ShineLamps(bool on)
    {
        if (!on) carLit = 0;
        else if (carLit == 0) carLit = Now;
        float age = Now - carLit, worn = Mathf.PerlinNoise(Now * 9, 3);
        bool lit = on && age > .35f && (age > 1.5f || worn > .45f);
        for (int i = 0; i < 2; i++)
        {
            var lamp = carLamps[i];
            if (!lamp) continue;
            if (lamp.enabled != lit) lamp.enabled = lit;
            // The left one has a loose contact.
            if (lit) lamp.intensity = i == 0 ? 1.5f + .9f * worn : 2.1f;
        }
    }

    // Themes repaint the car. The added seats follow.
    void PaintSeats()
    {
        if (Now < carTidy || !carInside) return;
        carTidy = Now + 1;
        var cloth = carInside.sharedMaterial;
        foreach (var seat in carSeats) if (seat && seat.sharedMaterial != cloth) seat.sharedMaterial = cloth;
    }

    // A rider sits in the car itself and moves with it. The network only says which seat.
    Pose SeatPose(Pose p, int seat, Avatar figure)
    {
        var at = carRoot.position + new Vector3(-.30f, -.29f, .645f) + seatShift[seat] - Vector3.up * figure.HipHeight;
        figure.Seat = seat;
        figure.Wheel = carRoot.position + carWheel;
        return p with { X = at.x, Y = at.y, Z = at.z, Yaw = 90, Flags = (byte)(p.Flags & ~(4 | 8) | Pose.Elsewhere) };
    }

    sealed partial class Avatar
    {
        const float InCar = .8f;
        public int Seat = -1;
        public Vector3 Wheel;
        public float HipHeight => pivot[2].y * InCar;

        void Sit(Pose pose, float breath)
        {
            bool drives = Seat == 0;
            float lean = drives ? 5 : -7, turn = Mathf.Clamp(Mathf.DeltaAngle(90, pose.ViewYaw), -78, 78);
            torso.localPosition = pivot[0];
            torso.localRotation = Quaternion.Euler(lean + .6f * breath, .12f * turn, 0);
            head.localRotation = Quaternion.Euler(-lean + Mathf.Clamp(look * .65f, -40, 40), .8f * turn, 0);
            for (int i = 0; i < 2; i++)
            {
                int sign = i == 0 ? -1 : 1;
                limbs[i].localPosition = pivot[i + 2];
                limbs[i].localRotation = Quaternion.Euler(-84, sign * 5, 0);
                ends[i].localRotation = Quaternion.Euler(74, 0, 0);
            }
            for (int i = 2; i < 4; i++)
            {
                int sign = i == 2 ? -1 : 1;
                Hold(i, sign, drives ? Wheel + new Vector3(-.06f, .1f, -.3f * sign)
                    : Root.transform.TransformPoint(new Vector3(.2f * sign, pivot[2].y + .2f, .62f)), drives);
            }
        }

        // A two-bone reach: the palm ends up at a point of the car, the elbow hangs outwards.
        void Hold(int i, int sign, Vector3 point, bool grips)
        {
            var arm = limbs[i];
            var delta = arm.parent.InverseTransformPoint(point) - arm.localPosition;
            Vector3 rest = pivot[i + 6] - pivot[i + 2], palm = new(-.045f * sign, -.62f, .1f);
            float a = rest.magnitude, b = palm.magnitude, reach = Mathf.Clamp(delta.magnitude, .25f, a + b - .01f);
            var way = delta.normalized;
            float along = (a * a - b * b + reach * reach) / (2 * reach);
            var joint = way * along + Vector3.ProjectOnPlane(new Vector3(.55f * sign, -1, -.1f), way).normalized * Mathf.Sqrt(Mathf.Max(0, a * a - along * along));
            var upper = Quaternion.FromToRotation(rest, joint);
            var lower = Quaternion.FromToRotation(upper * palm, way * reach - joint) * upper;
            arm.localRotation = upper;
            ends[i].localRotation = Quaternion.Inverse(upper) * lower;
            Curl(fingers, i - 2, grips ? 62 : 16, grips ? 78 : 22);
            Curl(index, i - 2, grips ? 58 : 10, grips ? 74 : 16);
        }
    }
}
