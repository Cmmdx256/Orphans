using System;
using System.Linq;
using UnityEngine;

namespace Orphans;

internal sealed partial class Session
{
    GrannyMenu grannyMenu;

    void TickGrannyMenu(int scene)
    {
        if (scene == 1 && Compatibility.Supported) (grannyMenu ??= new GrannyMenu()).Tick(Time.unscaledDeltaTime, grandpaMenu);
        else if (grannyMenu != null)
        {
            grannyMenu.Dispose();
            grannyMenu = null;
        }
    }
}

// Granny in the door of the main menu, with a mind of her own over the motion the game plays there. What she does is
// decided by GrannyPerch.
internal sealed class GrannyMenu : IDisposable
{
    GrannyFigure figure;
    GrannyPerch perch;
    Transform holder, eyes;
    Light lamp;
    float glow;
    float checkIn, step;
    bool failed;

    public void Tick(float dt, GrandpaMenu him)
    {
        if (failed) return;
        try
        {
            step = dt;
            if (!holder || !eyes)
            {
                if ((checkIn -= dt) > 0) return;
                checkIn = .25f;
                figure = null;
                var found = GameObject.Find("GrannyParent");
                holder = found ? found.transform : null;
                var camera = GameObject.Find("Camera");
                eyes = camera ? camera.transform : null;
                figure = GrannyFigure.Of(holder);
                if (figure == null) holder = null;
            }
            if (figure == null || !figure.Here || !eyes) return;
            perch ??= new GrannyPerch(new System.Random());
            var his = him?.Face;
            perch.Step(dt, figure.To(eyes.position), his is { } face ? figure.To(face) : null, him?.Chore ?? GrandpaChore.None, him is { Sees: true }, figure.Armed);
            if (perch.Began) him?.Notice();
            Shine(dt);
        }
        catch (Exception e) { Fail(e); }
    }

    // It is dark in the door. While her hands speak a little light falls on them.
    void Shine(float dt)
    {
        float goal = perch.Chore == GrannyChore.None ? 0 : 1;
        glow += Mathf.Clamp(goal - glow, -dt / .9f, dt / .6f);
        if (glow <= 0) { if (lamp) lamp.enabled = false; return; }
        if (!lamp)
        {
            lamp = new GameObject("OrphansMenu Glow").AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.color = new Color(1, .84f, .66f);
            lamp.shadows = LightShadows.None;
            lamp.renderMode = LightRenderMode.ForcePixel;
        }
        // From above whoever sits there, at her chest and her free hand.
        var from = eyes.position + eyes.up * .35f - eyes.right * .3f;
        var to = figure.Eye - Vector3.up * (.45f * figure.Size) + eyes.right * (.35f * figure.Size);
        float far = Vector3.Distance(from, to);
        lamp.transform.position = from;
        lamp.transform.rotation = Quaternion.LookRotation(to - from);
        lamp.range = far * 1.6f;
        lamp.spotAngle = 2 * Mathf.Rad2Deg * Mathf.Atan2(1.75f * figure.Size, far);
        lamp.intensity = Bright * Mathf.SmoothStep(0, 1, glow);
        lamp.enabled = true;
    }
    const float Bright = 4;

    // After her own motion.
    public void Late()
    {
        if (failed || figure == null || perch == null) return;
        try
        {
            figure.Restore();
            if (!figure.Here || perch.Looks <= 0 && perch.Chore == GrannyChore.None && Mathf.Abs(perch.Bearing.Tilt) < .002f) return;
            var pose = figure.Pose;
            (pose.Side, pose.Down, pose.Looks) = (Mathf.Clamp(perch.Side, -75, 75), perch.Down, perch.Looks);
            (pose.Chore, pose.Age, pose.Posture) = (perch.Chore, perch.Age, perch.Bearing);
            figure.Apply(step);
        }
        catch (Exception e) { Fail(e); }
    }

    void Fail(Exception e)
    {
        failed = true;
        Plugin.Output.LogWarning("Granny in the main menu: " + e);
        figure = null;
    }

    public void Dispose()
    {
        figure?.Restore();
        if (lamp) UnityEngine.Object.Destroy(lamp.gameObject);
    }
}
