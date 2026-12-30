using HarmonyLib;

namespace Orphans;

internal static class MenuHook
{
    static bool patched;
    internal static bool CapturesSelection => patched;

    internal static void Register()
    {
        if (patched) return;
        var harmony = new Harmony("orphans.room.menu");
        harmony.Patch(AccessTools.Method(typeof(clickMainMenuButton), "TaskOnClick"),
            prefix: new HarmonyMethod(typeof(MenuHook), nameof(BeforeMainMenu)));
        harmony.Patch(AccessTools.Method(typeof(ClickContinueButton), "TaskOnClick"),
            prefix: new HarmonyMethod(typeof(RoundMenu), nameof(RoundMenu.Commit)));
        patched = true;
    }

    static bool BeforeMainMenu()
    {
        if (!Game.TryGetActive(out var game)) return true;
        game.RequestMainMenu();
        return false;
    }
}
