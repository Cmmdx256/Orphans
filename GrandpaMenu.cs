using System;
using System.Linq;
using UnityEngine;

namespace Orphans;

internal sealed partial class Session
{
    GrandpaMenu grandpaMenu;

    // Guests see what the host chose.
    void TickGrandpaMenu(int scene)
    {
        if (scene == 1 && Compatibility.Supported && GrandpaPack.Present &&
            (room != null && room.Slot > 0 ? room.State.Grandpa : UI.Grandpa.Value))
            (grandpaMenu ??= new GrandpaMenu()).Tick(Time.unscaledDeltaTime);
        else if (grandpaMenu != null)
        {
            grandpaMenu.Dispose();
            grandpaMenu = null;
        }
    }
}

// He sits on the stairs of the main menu, well away from Granny. What he does there is decided by GrandpaPerch.
internal sealed class GrandpaMenu : IDisposable
{
    // Seen from her place: how far in front of her, to her left and above her floor he has his own floor, and how far
    // he is turned from the way she looks. The lowest step is his seat.
    const float Before = .42f, Aside = .48f, Up = .03f, Turn = 45, Light = .42f;
    const float Step = .56f;

    // What Granny sees of him: his face while he is there, what his hands do, and whether he looks at her.
    public Vector3? Face => model != null && figure && figure.gameObject.activeInHierarchy ? model.Eye.position : null;
    public GrandpaChore Chore => perch?.Chore ?? GrandpaChore.None;
    public bool Sees => perch is { Now: GrandpaPerch.Beat.Her };
    // She has begun something beside him.
    public void Notice() { if (Face != null) perch?.Notice(To(face)); }

    GrandpaModel model;
    GrandpaPerch perch;
    Transform figure, granny, face, eyes;
    float checkIn;
    bool failed;

    public void Tick(float dt)
    {
        if (failed) return;
        try
        {
            // The menu scene was loaded again and took the figure with it.
            if (model != null && !figure) Remove();
            // The theme dropdown writes its choice at once; reading it every frame is not needed.
            checkIn -= dt;
            if (checkIn <= 0)
            {
                checkIn = .15f;
                if (!granny)
                {
                    var found = GameObject.Find("GrannyParent");
                    granny = found ? found.transform : null;
                    face = granny ? granny.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == "Bip01 Head") : null;
                    var camera = GameObject.Find("Camera");
                    eyes = camera ? camera.transform : null;
                }
                if (granny && (model == null || model.Look != GrandpaPack.Theme)) Dress(GrandpaPack.Theme);
            }
            if (model == null || !figure || !granny) return;
            // A screen that takes her away takes him too.
            if (granny.gameObject.activeInHierarchy) Live(dt);
            else model.Hide();
        }
        catch (Exception e)
        {
            failed = true;
            Plugin.Output.LogWarning("Grandpa in the main menu: " + e);
            Remove();
        }
    }

    // The old look stays until the files of the new one are read.
    void Dress(GrandpaLook look)
    {
        var fresh = GrandpaModel.Make(look, null);
        if (fresh == null) return;
        Remove();
        model = fresh;
        figure = model.Root;
        model.Carry(GrandpaHand.Rifle, false);
        model.Dim(Light);
        model.Sit(Step);

        var spot = granny.position + granny.forward * Before - granny.right * Aside + Vector3.up * Up;
        figure.SetPositionAndRotation(spot, granny.rotation * Quaternion.Euler(0, Turn, 0));
        // His figure and hers are made in the same units.
        figure.localScale = granny.lossyScale;
        perch ??= new GrandpaPerch(new System.Random());
        model.Move(GrandpaMotion.Roam, 0, 0, perch.Side, perch.Down, 1, 0, perch.Chore, perch.Worn);
    }

    void Live(float dt)
    {
        perch.Step(dt, To(eyes), To(face), GrandpaPack.Shades().Shape);
        var (side, down) = GrandpaPose.Gaze(perch.Chore, perch.Age, perch.Side, perch.Down);
        model.Bear(perch.Bearing);
        model.Move(GrandpaMotion.Roam, perch.Age, 0, side, down, dt, 0, perch.Chore, perch.Worn);
    }

    // How far he has to turn his head for it, in degrees.
    (float Side, float Down) To(Transform thing)
    {
        if (!thing) return (0, 4);
        var way = figure.InverseTransformDirection(thing.position - model.Eye.position).normalized;
        return (Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, -Mathf.Asin(Mathf.Clamp(way.y, -1, 1)) * Mathf.Rad2Deg);
    }

    void Remove()
    {
        model?.Dispose();
        model = null;
        figure = null;
    }

    public void Dispose() => Remove();
}
