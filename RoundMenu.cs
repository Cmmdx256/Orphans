using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using U = UnityEngine.Object;

namespace Orphans;

// The game's controls and callbacks still own the shared choices. Resolution,
// graphics, sound and sensitivity are never read from or written to the wire.
internal sealed class RoundMenu
{
    static T Named<T>(string name) where T : Component =>
        U.FindObjectsOfType<T>(true).First(c => c.name == name);
    readonly Dropdown difficulty = Named<Dropdown>("DifficultyDropdown");
    readonly Dropdown theme = Named<Dropdown>("GameThemes");
    readonly gameThemeOptions themeController = U.FindObjectOfType<gameThemeOptions>(true);
    readonly Dropdown lamp = Named<Dropdown>("Lantern/FlashlightDropdown");
    readonly Toggle limp = Named<Toggle>("ToggleLimping");
    readonly Button startButton = Named<Button>("ContinueButton");
    readonly Button backButton = Named<Button>("BackButton");
    readonly Toggle locks = Named<Toggle>("ToggleExtraLocks");
    readonly Toggle intro = Named<Toggle>("ToggleShowIntro");
    readonly ClickContinueButton proceed = U.FindObjectOfType<ClickContinueButton>(true);
    readonly ClickBackbuttonMenu back = U.FindObjectOfType<ClickBackbuttonMenu>(true);
    readonly List<Selectable> guards = new();
    byte original;
    bool originalLimp, guest, authorized;
    public bool Limping => limp.isOn;
    internal bool CommittedLimp { get; private set; }
    static RoundMenu current;
    internal byte Committed { get; private set; }

    internal RoundMenu() => current = this;
    internal void Detach()
    {
        if (current == this) current = null;
        foreach (var group in guards) if (group) group.interactable = true;
        guards.Clear();
        if (guest && startButton) startButton.gameObject.SetActive(true);
    }

    // Capture the exact native selection even if the host clicks Continue
    // in the same frame as the last dropdown change.
    internal static bool Commit(ClickContinueButton __instance)
    {
        var menu = current;
        if (menu == null || menu.proceed != __instance || !menu.theme || !menu.difficulty) return true;
        if (menu.guest && !menu.authorized) return false;
        menu.CommittedLimp = menu.Limping;
        menu.Committed = menu.Read();
        if (menu.themeController && menu.themeController.dropdownOptions == menu.theme)
            menu.themeController.SetThemePlayerPrefs();
        return true;
    }

    public bool Ready => proceed && proceed.isActiveAndEnabled;

    public void LockSharedOptions()
    {
        if (!guest)
        {
            guest = true;
            guards.AddRange(new Selectable[] { difficulty, theme, lamp, locks, limp, intro, startButton, backButton });
        }
        // Native difficulty callbacks can re-enable locks after opening the panel.
        foreach (var control in guards)
            if (control && control.interactable) control.interactable = false;
        if (startButton.gameObject.activeSelf) startButton.gameObject.SetActive(false);
    }

    public byte Read() => Frame.Options(difficulty.value, theme.value, lamp.value, locks.isOn, intro.isOn);

    static bool Valid(byte code) => code is >= 1 and <= 160;

    public void Preview(byte code) => Preview(code, Limping);

    public void Preview(byte code, bool limping)
    {
        if (!Valid(code)) return;
        if (original == 0) { original = Read(); originalLimp = Limping; }
        limp.SetIsOnWithoutNotify(limping);
        PreviewControls(code);
        // The native dropdown callback changes the actual menu scene (props,
        // materials and lighting). A silent update only changes the caption.
        theme.value = Frame.ThemeIndex(code);
    }

    void PreviewControls(byte code)
    {
        int n = code - 1;
        difficulty.SetValueWithoutNotify(n % 5);
        lamp.SetValueWithoutNotify(n / 20 % 2);
        locks.SetIsOnWithoutNotify(n / 40 % 2 != 0);
        intro.SetIsOnWithoutNotify(n >= 80);
    }

    public void CancelPreview()
    {
        if (original == 0 || !theme) return;
        Preview(original, originalLimp);
        original = 0;
    }

    public bool Back()
    {
        if (!Ready || !back) return false;
        CancelPreview();
        Detach();
        back.TaskOnClick();
        return true;
    }

    public void Apply(byte code, bool limping)
    {
        if (!Valid(code)) return;
        // Restore only the silently previewed controls. Reverting the live
        // theme here would briefly show the old theme during Continue.
        if (original != 0) { PreviewControls(original); limp.SetIsOnWithoutNotify(originalLimp); original = 0; }
        int n = code - 1;
        difficulty.value = n % 5;
        theme.value = Frame.ThemeIndex(code);
        lamp.value = n / 20 % 2;
        limp.isOn = limping;
        locks.isOn = n / 40 % 2 != 0;
        intro.isOn = n >= 80;
    }
    public void Continue(byte code, bool limping)
    {
        if (!Valid(code)) return;
        Apply(code, limping);
        authorized = true;
        try
        {
            if (!MenuHook.CapturesSelection) Commit(proceed);
            proceed.TaskOnClick();
        }
        finally { authorized = false; }
    }
}
