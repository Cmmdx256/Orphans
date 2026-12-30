using System;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class House
{
    static House activeHouse;
    static bool patched;
    CheckExitDoor front;
    checkIronDoors iron;
    Vector3? frontPoint;
    Transform vehicleRoot;
    float sentEscape;

    void AttachEvents()
    {
        front = U.FindObjectsOfType<CheckExitDoor>(true).FirstOrDefault();
        iron = U.FindObjectsOfType<checkIronDoors>(true).FirstOrDefault();
        var forward = U.FindObjectsOfType<forwardCar>(true).FirstOrDefault();
        if (forward && forward.carAnimation) vehicleRoot = forward.carAnimation.transform;
        if (!patched)
        {
            var harmony = new Harmony("orphans.room.world");
            var iterator = typeof(CheckExitDoor).GetNestedTypes(System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Public).Single(t => t.Name.StartsWith("_openExitdoor_d__", StringComparison.Ordinal));
            harmony.Patch(AccessTools.Method(iterator, "MoveNext"),
                postfix: new HarmonyMethod(typeof(House), nameof(AfterFrontDoor)));
            harmony.Patch(AccessTools.Method(typeof(escapeSpiderCellarTrigger), "OnTriggerEnter"),
                prefix: new HarmonyMethod(typeof(House), nameof(BeforeTunnel)));
            harmony.Patch(AccessTools.Method(typeof(BearTrap), "OnTriggerEnter"),
                prefix: new HarmonyMethod(typeof(House), nameof(BeforeTrap)));
            harmony.Patch(AccessTools.Method(typeof(EnemyAIGranny),"FixedUpdate"),
                prefix: new HarmonyMethod(typeof(House),nameof(BeforeGrannyTick)),
                postfix: new HarmonyMethod(typeof(House),nameof(AfterGrannyTick)));
            harmony.Patch(AccessTools.Method(typeof(EnemyAIGranny),"Playercaught"),
                postfix: new HarmonyMethod(typeof(House),nameof(RememberCapture)));
            harmony.Patch(AccessTools.Method(typeof(EnemyAIGranny._Playercaught_d__202),"MoveNext"),
                prefix: new HarmonyMethod(typeof(House),nameof(BeforeStrike)),
                postfix: new HarmonyMethod(typeof(House),nameof(AfterStrike)));
            PatchThemeEffects(harmony);
            PatchSounds(harmony);
            PatchShared(harmony);
            patched = true;
        }
        activeHouse = this;
    }

    public void Detach()
    {
        encounter?.Dispose();
        grandpa?.Dispose();
        DetachSounds();
        if (activeHouse == this) activeHouse = null;
    }

    static House PlayingHouse => activeHouse is { } h && h.player && h.room.State.Stage == Phase.Play ? h : null;

    // The native coroutine returns false for a locked door. Its first yield
    // indicates success, just before the fade and single-player scene load.
    static void AfterFrontDoor(ref bool __result)
    {
        var h = PlayingHouse;
        if (h == null || !__result) return;
        __result = false;
        h.Escaped(1);
    }

    static bool BeforeTunnel(escapeSpiderCellarTrigger __instance, Collider __0)
    {
        var h = PlayingHouse;
        if (h == null || __instance != h.tunnel) return true;
        if (__0 && __0.transform.IsChildOf(h.player) && __instance.gameObject.activeInHierarchy)
            h.Escaped(3);
        return false;
    }

    bool ValidExit(int source, uint route)
    {
        if (route == 3) return tunnel && iron && iron.spinnLockOK && iron.padlockOK && iron.chainsOK &&
            Nearby(source, tunnel.transform.position, 9);
        return route == 1 && front && frontPoint.HasValue && Nearby(source, frontPoint.Value, 9) &&
            front.lampa1ok && front.lampa2ok && front.planka1Bort && front.planka2Bort && front.hangLockBort &&
            (!front.extraLockPlaced || front.DpadlockBort || front.extraLockOK) &&
            (!Live(front.extraLockHard) || front.batteryLockOk) &&
            (!Live(front.extraLockExtreme) || front.extremeLockOk);
    }

    void Escaped(byte route)
    {
        if (!room.State.Alive(room.Slot) || Time.realtimeSinceStartup < sentEscape) return;
        sentEscape = Time.realtimeSinceStartup + .8f;
        if (room.Host) result = route;
        else room.Send(new Change(Op.End, route));
    }
}
