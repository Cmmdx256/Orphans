using System;
using System.Linq;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class Game
{
    const byte Lamp = 1, Torch = 2, Dim = 4, Reacting = 8, Falling = 16, TableLamp = 32, TableTorch = 64;
    Camera view, alternate;
    PlayerWindowController[] windows;
    Light lantern, flashlight, dark;
    Light[] heldLights, tableLights;
    Renderer[] handMeshes;
    bool[] hiddenMeshes, originalLightState;
    LightCullerWithFade_CustomCamera[] cullers;
    Camera[] previousTargets;
    Vector3 oldPosition;
    Quaternion oldRotation;
    float oldFov;
    readonly Light[,] beams = new Light[Frame.MaxPlayers, 3];

    void InitializeView()
    {
        HideGuard.OpenEyes(hero);
        // The named camera carries the player animation. A child camera can
        // actually render the scene and run the game's post-processing.
        view = cam.GetComponentsInChildren<Camera>(true).FirstOrDefault(c => c.isActiveAndEnabled) ?? cam;
        cullers = U.FindObjectsOfType<LightCullerWithFade_CustomCamera>(true).Where(c => c).ToArray();
        var hands = U.FindObjectsOfType<handObjectMoves>(true).FirstOrDefault(c => c && c.name == "HandHoldObjects");
        InitializeHands(hands);
        windows = U.FindObjectsOfType<PlayerWindowController>(true).ToArray();
        heldLights = hands ? hands.GetComponentsInChildren<Light>(true).ToArray() : Array.Empty<Light>();
        handMeshes = hands ? hands.GetComponentsInChildren<Renderer>(true).ToArray() : Array.Empty<Renderer>();
        lantern = heldLights.FirstOrDefault(l => l.name == "LyktaLight");
        flashlight = heldLights.FirstOrDefault(l => l.name == "FlashlightSpotLight");
        dark = heldLights.FirstOrDefault(l => l.name.StartsWith("LightOnplayerDarker", StringComparison.Ordinal));
        tableLights = new[] { days.LanternTable, days.FlashligtTable }.Where(t => t)
            .SelectMany(t => t.GetComponentsInChildren<Light>(true).ToArray()).ToArray();
    }

    static float Degrees(float a) => Mathf.Repeat(a, 360);
    static byte Power(Light light) => light && light.isActiveAndEnabled ?
        (byte)Math.Clamp(Mathf.RoundToInt(light.intensity * 10), 0, 255) : (byte)0;

    Camera CurrentView()
    {
        if (fallCamera && fallCamera.isActiveAndEnabled) return fallCamera;
        if (view.isActiveAndEnabled) return view;
        if (!alternate || !alternate.isActiveAndEnabled)
            alternate = U.FindObjectsOfType<Camera>().Where(c => c && c.isActiveAndEnabled && !c.targetTexture)
                .OrderByDescending(c => c.depth).FirstOrDefault();
        return alternate ? alternate : view;
    }

    Pose CaptureView(Pose body)
    {
        if (observing) return body;
        var current = CurrentView();
        var t = current.transform;
        if (current != view && reaction == Hit.None)
            foreach (var window in windows)
            {
                if (!window || !(window.camIndoor && t.IsChildOf(window.camIndoor.transform) ||
                    window.camOutdoor && t.IsChildOf(window.camOutdoor.transform))) continue;
                body = body with { Flags = (byte)(body.Flags | 2 | 4) };
                break;
            }
        var point = t.position;
        if (!(Math.Abs(point.x) <= 160 && Math.Abs(point.y) <= 120 && Math.Abs(point.z) <= 160)) return body;
        var angles = t.eulerAngles;
        Light l = lantern, spot = flashlight;
        if (current != view)
        {
            if (otherCamera != current)
            {
                otherCamera = current;
                var lights = current.GetComponentsInChildren<Light>(true);
                otherLamp = lights.FirstOrDefault(x => x.name.StartsWith("LyktaLight", StringComparison.Ordinal));
                otherSpot = lights.FirstOrDefault(x => x.name.StartsWith("FlashlightSpotLight", StringComparison.Ordinal));
            }
            l = otherLamp;
            spot = otherSpot;
        }
        byte lp = Power(l), fp = Power(spot);
        int flags = (lp > 0 ? Lamp : 0) | (fp > 0 ? Torch : 0) | (Power(dark) > 0 ? Dim : 0) |
            (reaction != Hit.None ? Reacting : 0) | (fallCamera ? Falling : 0) |
            (days.LanternTable && days.LanternTable.activeInHierarchy ? TableLamp : 0) |
            (days.FlashligtTable && days.FlashligtTable.activeInHierarchy ? TableTorch : 0);
        return body with
        {
            ViewX = point.x, ViewY = point.y, ViewZ = point.z,
            ViewPitch = Degrees(angles.x), ViewYaw = Degrees(angles.y), ViewRoll = Degrees(angles.z),
            FieldOfView = Mathf.Clamp(current.fieldOfView, 1, 179),
            LightFlags = (byte)flags, LampPower = lp, FlashPower = fp,
            Held = CaptureHands(), Prompt = CapturePrompts()
        };
    }

    Camera otherCamera;
    Light otherLamp, otherSpot;
    static Vector3 EyePoint(Pose p) => p.FieldOfView > 0 ? new Vector3(p.ViewX, p.ViewY, p.ViewZ)
        : Vec(p) + Vector3.up * (p.HeadHeight / 50f);
    static Quaternion EyeDirection(Pose p) => p.FieldOfView > 0 ?
        Quaternion.Euler(p.ViewPitch, p.ViewYaw, p.ViewRoll) : Quaternion.Euler(p.Pitch, p.Yaw, 0);

    void BeginView()
    {
        oldPosition = view.transform.localPosition;
        oldRotation = view.transform.localRotation;
        oldFov = view.fieldOfView;
        previousTargets = cullers.Select(c => c ? c.targetCamera : null).ToArray();
        hiddenMeshes = handMeshes.Select(r => r && r.forceRenderingOff).ToArray();
        originalLightState = heldLights.Concat(tableLights).Select(l => l && l.enabled).ToArray();
    }

    void LightUp()
    {
        cam.gameObject.SetActive(true);
        view.gameObject.SetActive(true);
        view.enabled = true;
    }

    float unseenSince;
    // Somebody who is up and about always has a picture. Without any camera the last one would stay on
    // the screen and the game would look frozen.
    void GuardPicture()
    {
        if (observing || reaction != Hit.None || requested || end.enDayStart || hero.playerCaught || hero.ragdollIsHere ||
            !hero.gameObject.activeInHierarchy || Camera.allCamerasCount > 0) { unseenSince = 0; return; }
        if (unseenSince == 0) { unseenSince = Now; return; }
        if (Now - unseenSince < .4f) return;
        unseenSince = 0;
        Plugin.Output.LogWarning("The player's camera was off. Turning it on.");
        LightUp();
    }

    readonly EnemyView sight = new();

    // Whose eyes the camera is: his own hat and face are hidden from it for as long.
    Grandpa lookingThrough;
    void LookThrough(Grandpa him)
    {
        if (lookingThrough != null && lookingThrough != him && lookingThrough == Grandpa.Current) lookingThrough.Unseen(false);
        lookingThrough = him;
        him?.Unseen(true);
    }

    void EndView()
    {
        sight.Hide();
        LookThrough(null);
        if (previousTargets == null) return;
        ClearHands();
        for (int i = 0; i < cullers.Length; i++)
            if (cullers[i]) cullers[i].targetCamera = previousTargets[i];
        previousTargets = null;
        for (int i = 0; i < handMeshes.Length; i++) if (handMeshes[i]) handMeshes[i].forceRenderingOff = hiddenMeshes[i];
        int n = 0;
        foreach (var light in heldLights.Concat(tableLights))
        {
            if (light) light.enabled = originalLightState[n];
            n++;
        }
        view.transform.localPosition = oldPosition;
        view.transform.localRotation = oldRotation;
        view.fieldOfView = oldFov;
        // Never what it was when this player died: a deadly fall turns the camera off before anything
        // else, and the next day then began with a picture that stood still.
        LightUp();
    }

    void Watch(Frame f)
    {
        bool CanWatch(int i) => i >= 0 && i != room.Slot && f.Has(i) && f.Players[i].FieldOfView > 0 &&
            (f.Alive(i) || (f.Players[i].LightFlags & Reacting) != 0);
        // -1 = no target, player slots, then Granny and Grandpa (WatchCycle)
        int previous = watching;
        bool previousTarget = !menuOpen && !typing && Input.GetMouseButtonDown(1);
        bool wantsNext = !menuOpen && !typing && (Input.GetKeyDown(KeyCode.Tab) || Input.GetMouseButtonDown(0) || previousTarget);
        bool grannyVisible = brain && brain.animationHolder && brain.animationHolder.activeInHierarchy;
        var him = Grandpa.Current;
        bool grandpaVisible = him != null && him.Visible && him.Eye && him.Body;
        bool there = watching == WatchCycle.Granny ? grannyVisible : watching == WatchCycle.Grandpa ? grandpaVisible : CanWatch(watching);
        if (!there || wantsNext)
        {
            int open = 0;
            for (int i = 0; i < Frame.MaxPlayers; i++) if (CanWatch(i)) open |= 1 << i;
            if (f.Stage == Phase.Play && grannyVisible) open |= 1 << WatchCycle.Granny;
            if (f.Stage == Phase.Play && grandpaVisible) open |= 1 << WatchCycle.Grandpa;
            watching = WatchCycle.Next(watching, previousTarget ? -1 : 1, open);
        }

        bool throughHim = watching == WatchCycle.Grandpa && grandpaVisible;
        LookThrough(throughHim ? him : null);
        if (throughHim)
        {
            WatchEnemy(him.Eye, him.Body, him.Hunted >= 0, UI.Tr("Spectating  Grandpa     Tab", "Dede izleniyor     Tab"));
            return;
        }
        if (watching == WatchCycle.Granny && grannyVisible)
        {
            WatchEnemy(brain.grannyEye, brain.transform, CoopState.Hunted(f.Enemy.Prompt, false) >= 0,
                UI.Tr("Spectating  Granny     Tab", "Granny izleniyor     Tab"));
            return;
        }

        sight.Hide();
        if (!CanWatch(watching)) { ShowHands(default); return; }
        var pose = f.Players[watching];
        var point = EyePoint(pose);
        var tv = view.transform;
        float kv = previous != watching || Dist(tv.position, point) > 4 ? 1 : 1 - Mathf.Exp(-24 * Time.unscaledDeltaTime);
        tv.SetPositionAndRotation(Vector3.Lerp(tv.position, point, kv), Quaternion.Slerp(tv.rotation, EyeDirection(pose), kv));
        view.fieldOfView = pose.FieldOfView;
        if (!view.enabled) view.enabled = true;
        foreach (var c in cullers) if (c && c.targetCamera != view) c.targetCamera = view;
        foreach (var r in handMeshes) if (r && !r.forceRenderingOff) r.forceRenderingOff = true;
        foreach (var l in heldLights) if (l && l.enabled) l.enabled = false;
        foreach (var light in tableLights)
        {
            if (!light) continue;
            int flag = days.LanternTable && light.transform.IsChildOf(days.LanternTable.transform) ? TableLamp : TableTorch;
            light.enabled = (pose.LightFlags & flag) != 0;
        }
        figures[watching]?.Root.SetActive(false);
        // Show what the watched player is holding and their facing direction arrow
        ShowHands(pose);
        UI.Caption(Screen.width / 2f, Screen.height - 50, Screen.width * .72f,
            UI.Tr("Spectating  ", "İzleniyor  ") + room.Name(watching) + "     Tab");
    }

    void WatchEnemy(Transform eyes, Transform body, bool hunting, string label)
    {
        ShowHands(default);
        sight.Show(view, eyes, body, hunting, Now);
        if (!view.enabled) view.enabled = true;
        foreach (var c in cullers) if (c && c.targetCamera != view) c.targetCamera = view;
        foreach (var r in handMeshes) if (r && !r.forceRenderingOff) r.forceRenderingOff = true;
        foreach (var l in heldLights) if (l && l.enabled) l.enabled = false;
        foreach (var light in tableLights) if (light && light.enabled) light.enabled = false;

        UI.Label(Screen.width / 2f - 180, Screen.height - 60, 360, 28, label, Color.white, true);
    }

    static Light NewBeam(Light original)
    {
        var beam = new GameObject("OrphansLight").AddComponent<Light>();
        beam.type = original.type;
        beam.range = original.range;
        beam.color = original.color;
        beam.cullingMask = original.cullingMask;
        beam.shadows = original.shadows;
        beam.shadowStrength = original.shadowStrength;
        beam.renderMode = original.renderMode;
        beam.cookie = original.cookie;
        if (original.type == LightType.Spot)
        {
            beam.spotAngle = original.spotAngle;
            beam.innerSpotAngle = original.innerSpotAngle;
        }
        return beam;
    }

    void DrawLights(Frame f)    {
        for (int i = 0; i < Frame.MaxPlayers; i++)
        {
            if (i == room.Slot) continue;
            var p = f.Players[i];
            bool watchingThis = observing && i == watching;
            bool live = f.Has(i) && p.Ready && (!Dark || watchingThis) && p.FieldOfView > 0 &&
                (f.Alive(i) || (p.LightFlags & Reacting) != 0);
            var pos = watchingThis ? view.transform.position : EyePoint(p);
            var rotation = watchingThis ? view.transform.rotation : EyeDirection(p);
            for (int j = 0; j < 3; j++)
            {
                var source = j == 0 ? lantern : j == 1 ? flashlight : dark;
                var beam = beams[i, j];
                if (!live || (p.LightFlags & (1 << j)) == 0 || !source)
                {
                    if (beam && beam.enabled) beam.enabled = false;
                    continue;
                }
                if (!beam) beam = beams[i, j] = NewBeam(source);
                beam.enabled = true;
                // Never brighter than a lamp of this game, whatever the sender claims.
                beam.intensity = j == 0 ? Mathf.Min(p.LampPower / 10f, 12) : j == 1 ? Mathf.Min(p.FlashPower / 10f, 12) : source.intensity;
                var offset = j == 2 ? Vector3.zero : new Vector3(-.17f, -.14f, j == 0 ? .19f : .25f);
                var grip = watchingThis || j == 2 ? null : figures[i]?.LightGrip;
                Vector3 origin = grip
                    ? grip.position + (j == 0 ? Vector3.down : rotation * Vector3.forward) * .27f
                    : pos + rotation * offset;
                beam.transform.SetPositionAndRotation(origin, rotation);
            }
        }
    }
    void HideLights()
    {
        foreach (var beam in beams) if (beam) beam.enabled = false;
    }
}
