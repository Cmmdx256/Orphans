using System;
using System.Linq;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class Game
{
    bool typing;
    MonoBehaviour[] chatInputs = Array.Empty<MonoBehaviour>();
    public bool CanChat => !WaitingForHouse && !menuOpen && !paused && !requested && reaction == Hit.None && !end.enDayStart;
    static MonoBehaviour[] InputScripts() => U.FindObjectsOfType<MonoBehaviour>(true).Where(c => c && c.enabled &&
                c.GetIl2CppType().Name is "FirstPersonController_Egen" or "openDoors" or "PickUp" or "PickUpNew"
                or "pickupFlashlight" or "pickupLantern" or "InventoryController" or "ShootArrow" or "shootGun"
                or "shootGunButton" or "shootArrowButton" or "sprayPepper" or "seeBearTrap" or "playerVevar"
                or "fillingFuel" or "bedButton" or "bedButton2" or "bedButton3" or "coffinButton"
                or "coffinButtonBackyard" or "insideCarButton" or "forwardCar" or "reverseCar" or "startTheCar"
                or "placePlankaHole" or "pressFueltankButton" or "removeBeartrap" or "vevaBrunnsVev" or "UseRemote").ToArray();
    public void TypeChat(bool on)
    {
        if (typing == on) return;
        typing = on;
        if (on)
        {
            chatInputs = InputScripts();
            foreach (var c in chatInputs) if (c) c.enabled = false;
        }
        else
        {
            foreach (var c in chatInputs) if (c) c.enabled = true;
            chatInputs = Array.Empty<MonoBehaviour>();
            if (observing || reaction != Hit.None) hero.enabled = false;
            // The Escape that closed chat or settings must not also open the pause menu.
            closedFrame = Time.frameCount;
        }
    }
    bool menuOpen;
    public bool PauseShown => menuOpen && !requested && hero && hero.inGameOptionMenu && hero.inGameOptionMenu.activeInHierarchy;
    public void LeavePause() => CloseMenu();
    int openedFrame, closedFrame = -1;
    MonoBehaviour[] menuInputs = Array.Empty<MonoBehaviour>();

    // The single-player menu sets the whole Unity clock to zero. Only override
    // that pause during live co-op, never during loading or in single player.
    void LocalMenu(bool late)
    {
        if (paused || !hero || typing) return;
        if (!requested && !end.enDayStart && Time.timeScale == 0) Time.timeScale = 1;
        if (!hero.inGameOptionMenu) return;
        var panel = hero.inGameOptionMenu;
        if (late && observing && !menuOpen && !panel.activeSelf && !requested &&
            Time.frameCount != closedFrame && Input.GetKeyDown(KeyCode.Escape))
        {
            hero.menuEnabled = true;
            panel.SetActive(true);
        }
        if (!panel.activeInHierarchy)
        {
            if (menuOpen) ReleaseMenu();
            return;
        }
        if (Time.timeScale == 0) Time.timeScale = 1;
        if (!menuOpen)
        {
            menuOpen = true;
            openedFrame = Time.frameCount;
            menuInputs = InputScripts();
        }
        // While the controller is disabled it cannot itself handle a second Esc.
        if (requested || reaction != Hit.None || late && Time.frameCount != openedFrame && Input.GetKeyDown(KeyCode.Escape))
        {
            CloseMenu();
            return;
        }
        foreach (var c in menuInputs) if (c && c.enabled) c.enabled = false;
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    void CloseMenu()
    {
        if (!menuOpen) return;
        var panel = hero.inGameOptionMenu;
        var resume = panel ? panel.GetComponent<clickResumeButton>() : null;
        if (resume && panel.activeInHierarchy) resume.TaskOnClick();
        if (panel && panel.activeSelf) panel.SetActive(false);
        ReleaseMenu();
    }

    void ReleaseMenu()
    {
        menuOpen = false;
        closedFrame = Time.frameCount;
        hero.menuEnabled = false;
        if (Time.timeScale == 0) Time.timeScale = 1;
        foreach (var c in menuInputs) if (c) c.enabled = true;
        menuInputs = Array.Empty<MonoBehaviour>();
        if (observing) hero.enabled = false;
        Cursor.visible = false;
        Cursor.lockState = CursorLockMode.Locked;
    }
}
