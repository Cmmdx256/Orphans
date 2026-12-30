namespace Orphans;

internal sealed partial class House
{
    static void RememberCapture(Il2CppSystem.Collections.IEnumerator __result)
    {
        var current = PlayingHouse?.players;
        if (current == null) return;
        current.CaptureSequence = __result;
        current.StruckSlot = current.Slot;
    }

    // These native flags describe local input, independent of the sensor target.
    // Scope the substitution to a single AI tick. Keep the host's hiding state
    // intact for the camera, prompts and next network pose.
    internal static void BeforeGrannyTick(EnemyAIGranny __instance, out int __state)
    {
        __state = 0;
        if (PlayingHouse?.players?.TrackingGuest(__instance) == true) __state = Unhide(__instance);
    }

    // The strike goes on for some seconds, and asks at every step where the player of this computer
    // hides. While she has a guest, a host in a coffin or under a bed is none of its business. He used
    // to get the blood and the end of the day that belonged to the guest.
    static void BeforeStrike(EnemyAIGranny._Playercaught_d__202 __instance, out int __state)
    {
        var g = __instance.__4__this;
        __state = g && PlayingHouse?.players?.StruckSlot > 0 ? Unhide(g) : 0;
    }

    static void AfterStrike(EnemyAIGranny._Playercaught_d__202 __instance, int __state)
    {
        if (__state != 0) AfterGrannyTick(__instance.__4__this, __state);
    }

    static int Unhide(EnemyAIGranny g)
    {
        int __state = (g.playerHiding ? 1 : 0) | (g.playerInHole ? 2 : 0) |
            (g.hidingUnderBed1 ? 4 : 0) | (g.hidingUnderBed2 ? 8 : 0) | (g.hidingUnderBed3 ? 16 : 0) |
            (g.hidingInCoffin4 ? 32 : 0) | (g.hidingInCoffinBY ? 64 : 0) | (g.hidingInCar ? 128 : 0) |
            (g.playerHidingUnderBed ? 256 : 0) | (g.playerHidingInCoffin ? 512 : 0) |
            (g.playerHidingInCoffinBackyard ? 1024 : 0) | (g.playerHidingInCar ? 2048 : 0);
        if (__state == 0) return 0;
        g.playerHiding = g.playerInHole = false;
        g.hidingUnderBed1 = g.hidingUnderBed2 = g.hidingUnderBed3 = false;
        g.hidingInCoffin4 = g.hidingInCoffinBY = g.hidingInCar = false;
        g.playerHidingUnderBed = g.playerHidingInCoffin = false;
        g.playerHidingInCoffinBackyard = g.playerHidingInCar = false;
        return __state;
    }

    internal static void AfterGrannyTick(EnemyAIGranny __instance, int __state)
    {
        if (__state == 0) return;
        var g = __instance;
        g.playerHiding = (__state & 1) != 0;
        g.playerInHole = (__state & 2) != 0;
        g.hidingUnderBed1 = (__state & 4) != 0;
        g.hidingUnderBed2 = (__state & 8) != 0;
        g.hidingUnderBed3 = (__state & 16) != 0;
        g.hidingInCoffin4 = (__state & 32) != 0;
        g.hidingInCoffinBY = (__state & 64) != 0;
        g.hidingInCar = (__state & 128) != 0;
        g.playerHidingUnderBed = (__state & 256) != 0;
        g.playerHidingInCoffin = (__state & 512) != 0;
        g.playerHidingInCoffinBackyard = (__state & 1024) != 0;
        g.playerHidingInCar = (__state & 2048) != 0;
    }
}
