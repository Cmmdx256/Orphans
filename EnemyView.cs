using UnityEngine;
using UnityEngine.UI;
using U = UnityEngine.Object;

namespace Orphans;

// The house through the eyes of an enemy, for somebody who is out. The animated head shakes and
// stares at the floor, so the picture only follows where it looks. The light is on this screen alone.
internal sealed class EnemyView
{
    Light lamp, glow;
    GameObject frame;
    RawImage edge;
    Texture2D red;
    float yaw, pitch, turn, tilt;
    Vector3 drift;
    bool shown;

    public void Show(Camera view, Transform eye, Transform body, bool hunting, float now)
    {
        float dt = Time.unscaledDeltaTime;
        var ahead = eye.forward;
        float wantYaw = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg, wantPitch = -Mathf.Asin(Mathf.Clamp(ahead.y, -1, 1)) * Mathf.Rad2Deg;
        // Never looking behind her own back, and half as far up and down as the head goes.
        wantYaw = body.eulerAngles.y + Mathf.Clamp(Mathf.DeltaAngle(body.eulerAngles.y, wantYaw), -65, 65);
        wantPitch = Mathf.Clamp(wantPitch * .5f, -16, 20) + 3;
        var at = eye.position + Vector3.up * .22f + new Vector3(Mathf.Sin(wantYaw * Mathf.Deg2Rad), 0, Mathf.Cos(wantYaw * Mathf.Deg2Rad)) * .38f;
        var t = view.transform;
        if (!shown || (t.position - at).sqrMagnitude > 16)
        {
            t.position = at; yaw = wantYaw; pitch = wantPitch;
            turn = tilt = 0; drift = default;
        }
        shown = true;
        t.position = Vector3.SmoothDamp(t.position, at, ref drift, .07f, 200, dt);
        yaw = Mathf.SmoothDampAngle(yaw, wantYaw, ref turn, .13f, 900, dt);
        pitch = Mathf.SmoothDampAngle(pitch, wantPitch, ref tilt, .2f, 300, dt);
        t.rotation = Quaternion.Euler(pitch, yaw, 0);
        view.fieldOfView = Mathf.MoveTowards(view.fieldOfView, hunting ? 84 : 76, dt * 20);

        if (!lamp)
        {
            lamp = Shine("OrphansEnemySight", LightType.Spot, 50, 1.9f, new Color(1, .9f, .82f));
            lamp.spotAngle = 118;
            glow = Shine("OrphansEnemyGlow", LightType.Point, 20, 1f, new Color(1, .8f, .74f));
        }
        lamp.transform.SetPositionAndRotation(t.position, t.rotation);
        glow.transform.position = t.position + Vector3.up * .5f;
        if (!lamp.enabled) { lamp.enabled = glow.enabled = true; }
        Frame();
        edge.color = new Color(1, 1, 1, (hunting ? .55f : .34f) + .05f * Mathf.Sin(now * (hunting ? 5 : 1.7f)));
    }

    static Light Shine(string name, LightType type, float range, float power, Color color)
    {
        var light = new GameObject(name).AddComponent<Light>();
        light.type = type;
        light.range = range;
        light.intensity = power;
        light.color = color;
        light.shadows = LightShadows.None;
        light.renderMode = LightRenderMode.ForcePixel;
        light.enabled = false;
        return light;
    }

    void Frame()
    {
        if (frame) { if (!frame.activeSelf) frame.SetActive(true); return; }
        const int n = 96;
        red = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear, hideFlags = HideFlags.HideAndDontSave };
        var paint = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++) paint[y * n + x] = new Color32(150, 8, 6, (byte)(255 * Redness((x + .5f) / n, (y + .5f) / n)));
        red.SetPixels32(paint);
        red.Apply();
        frame = new GameObject("OrphansEnemySight");
        var canvas = frame.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = -1;
        var picture = new GameObject("Edge");
        picture.transform.SetParent(frame.transform, false);
        edge = picture.AddComponent<RawImage>();
        edge.texture = red;
        edge.raycastTarget = false;
        var area = edge.rectTransform;
        area.anchorMin = area.offsetMin = area.offsetMax = Vector2.zero;
        area.anchorMax = Vector2.one;
    }

    // Nothing in the middle, light at the sides, most in the corners.
    internal static float Redness(float x, float y)
    {
        float a = Mathf.Abs(x * 2 - 1), b = Mathf.Abs(y * 2 - 1);
        float side = Mathf.Max(0, a - .62f) / .38f, top = Mathf.Max(0, b - .66f) / .34f;
        return Mathf.Min(1, .5f * (side * side + top * top) + .55f * side * top);
    }

    public void Hide()
    {
        if (!shown) return;
        shown = false;
        if (lamp) lamp.enabled = glow.enabled = false;
        if (frame) frame.SetActive(false);
    }

    public void Destroy()
    {
        Hide();
        if (lamp) { U.Destroy(lamp.gameObject); U.Destroy(glow.gameObject); }
        if (frame) U.Destroy(frame);
        if (red) U.Destroy(red);
    }
}
