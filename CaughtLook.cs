using System.Collections.Generic;
using UnityEngine;
using Hero = UnityStandardAssets.Characters.FirstPerson.FirstPersonController_Egen;

namespace Orphans;

// What the game does with the view when Granny has somebody, for him: the eyes are drawn to his face and
// cannot get away from it, and the picture closes in. The same speeds, taken from the game's own script.
internal sealed class CaughtLook
{
    // Granny needs this long from the grip to the fall.
    internal const float Time = .75f;
    const float Zoom = 100, Close = 30, Turn = .4f;

    readonly Transform eye;
    readonly Camera view;
    readonly float speed;
    readonly List<Behaviour> held = new();
    float field, rate;

    internal CaughtLook(playerCaught caught)
    {
        eye = caught.playerEye;
        view = caught.playerStop ? caught.playerStop.GetComponent<Camera>() : null;
        speed = Mathf.Max(caught.speed, 4);
        if (view) field = view.fieldOfView;
        if (!eye) return;
        // Whatever else turns the head: the mouse and the sway of the steps.
        foreach (var part in eye.GetComponents<Behaviour>())
            if (part && part.enabled && !part.TryCast<Camera>() && !part.TryCast<AudioListener>()) { part.enabled = false; held.Add(part); }
    }

    internal void Step(Vector3 face, float dt)
    {
        if (!eye) return;
        var to = face - eye.position;
        if (to.sqrMagnitude > .01f)
        {
            // Round and not over: caught from behind he looked at the ceiling first and saw the face when it was too late.
            Vector3 now = eye.eulerAngles, then = Quaternion.LookRotation(to).eulerAngles;
            float far = Mathf.Max(Mathf.Abs(Mathf.DeltaAngle(now.x, then.x)), Mathf.Abs(Mathf.DeltaAngle(now.y, then.y)));
            if (rate <= 0) rate = Mathf.Max(speed * Mathf.Rad2Deg, far / Turn);
            eye.rotation = Quaternion.Euler(Mathf.MoveTowardsAngle(now.x, then.x, rate * dt), Mathf.MoveTowardsAngle(now.y, then.y, rate * dt), 0);
        }
        if (view && view.fieldOfView > Close) view.fieldOfView = Mathf.Max(Close, view.fieldOfView - Zoom * dt);
    }

    internal void End()
    {
        foreach (var part in held) if (part) part.enabled = true;
        held.Clear();
        if (view && field > 1) view.fieldOfView = field;
    }
}
