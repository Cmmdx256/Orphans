using System;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class Game
{
    // The real player model, alive, as a picture for the menus. It stands far below the
    // house, where no other camera looks and the lamps light nothing else.
    internal sealed class Portrait : IDisposable
    {
        const float Depth = -900;
        static Camera camera;
        readonly bool male;
        readonly Vector3 stand;
        readonly Actor actor = new() { Valid = true };
        Avatar figure;
        RenderTexture picture;
        float turn = 18, middle = Middle, tall = Tall, began;
        int scene = -1;
        bool lively;
        Part? shown;
        float shownUntil;

        // The whole body from the soles to the hair.
        const float Middle = 1.24f, Tall = 4.05f;
        // Turned by the player, in degrees.
        public float Spin;

        public Portrait(bool male)
        {
            this.male = male;
            stand = new Vector3(male ? 40 : 0, Depth, 0);
        }

        // Come closer to the part that was just changed.
        public void Show(Part part)
        {
            shown = part;
            shownUntil = Time.realtimeSinceStartup + 3.5f;
            Spin = 0;
        }

        static void Lamp(Transform parent, Vector3 at, Color color, float strength)
        {
            var lamp = new GameObject("OrphansPortraitLight") { layer = 2 }.AddComponent<Light>();
            lamp.transform.SetParent(parent, false);
            lamp.transform.localPosition = at;
            lamp.type = LightType.Point;
            lamp.range = 14;
            lamp.color = color;
            lamp.intensity = strength;
            lamp.cullingMask = 1 << 2;
            lamp.shadows = LightShadows.None;
        }

        // What a lively character does while you look: wave, stroll, beckon, point, ask for silence.
        static readonly (float at, int gesture)[] scenes =
            { (0, Gestures.Wave), (3.2f, 0), (8.2f, Gestures.Come), (11.4f, Gestures.Point), (14.6f, 0), (19.6f, Gestures.Hush), (22.8f, 0) };
        const float Loop = 25;

        public Texture Take(Box size, Look look, int seat, bool alive)
        {
            int height = Mathf.Clamp(Mathf.RoundToInt(size.H), 64, 1440), width = Mathf.Clamp(Mathf.RoundToInt(size.W), 64, 1440);
            if (picture && (picture.width != width || picture.height != height)) Release();
            if (!picture) picture = RenderTexture.GetTemporary(width, height, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Default, 4);
            if (!camera)
            {
                var stage = new GameObject("OrphansPortrait") { layer = 2 };
                camera = stage.AddComponent<Camera>();
                camera.enabled = false;
                camera.cullingMask = 1 << 2;
                camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = default;
                camera.fieldOfView = 24;
                camera.nearClipPlane = .3f;
                camera.farClipPlane = 24;
                camera.allowHDR = false;
            }
            if (figure == null || !figure.Root)
            {
                figure?.Destroy();
                figure = new Avatar(look, seat, male, null);
                // A warm lamp in front, a cold one from the side and an edge of light from behind.
                var lights = new GameObject("OrphansPortraitLights") { layer = 2 }.transform;
                lights.position = stand;
                lamps = lights.gameObject;
                Lamp(lights, new Vector3(2.4f, 3.6f, -4.2f), new Color(1, .84f, .68f), 3.6f);
                Lamp(lights, new Vector3(-3.4f, 1.4f, -3.4f), new Color(.58f, .68f, .90f), 2.4f);
                Lamp(lights, new Vector3(-1.6f, 3.4f, 3.4f), new Color(.80f, .88f, 1), 2.6f);
            }
            else figure.Dress(look, seat);

            float now = Time.realtimeSinceStartup, dt = Mathf.Min(.1f, Time.unscaledDeltaTime), pace = 0;
            if (alive && !lively) { began = now; scene = -1; }
            lively = alive;
            if (alive)
            {
                float at = (now - began) % Loop;
                int current = Array.FindLastIndex(scenes, s => at >= s.at);
                if (current != scene)
                {
                    scene = current;
                    if (scenes[scene].gesture != 0) { actor.Gesture = scenes[scene].gesture; actor.Start = Now; }
                }
                // Walking on the spot.
                if (at is > 3.4f and < 7.6f) pace = Mathf.Min(1, Mathf.Min(at - 3.4f, 7.6f - at) * 1.6f) * 1.5f;
                else if (at is > 14.8f and < 19.2f) pace = Mathf.Min(1, Mathf.Min(at - 14.8f, 19.2f - at) * 1.6f) * 3.1f;
            }
            var part = now < shownUntil ? shown : null;
            float aim = Spin + part switch
            {
                Part.Bag => 152,
                Part.Style => 38 * Mathf.Sin((shownUntil - now) * 1.7f),
                _ => (alive ? 9 : 16) * Mathf.Sin(now * .5f + (male ? 1.7f : 0)) + (pace > 0 ? 24 : 0)
            };
            turn = Mathf.LerpAngle(turn, aim, 1 - Mathf.Exp(-dt * 6));
            var (wantMiddle, wantTall) = part switch
            {
                Part.Skin or Part.Hair or Part.Style or Part.Hat or Part.Face => (2.52f, 1.75f),
                Part.Shirt or Part.Sleeve or Part.Bag => (1.98f, 2.35f),
                Part.Trousers => (.70f, 2.6f),
                Part.Shoes => (-.12f, 1.35f),
                _ => (Middle, Tall)
            };
            float glide = 1 - Mathf.Exp(-dt * 4.5f);
            middle = Mathf.Lerp(middle, wantMiddle, glide);
            tall = Mathf.Lerp(tall, wantTall, glide);

            figure.Draw(null, new Pose(stand.x, stand.y, stand.z, 180, 1), new MotionPoint(stand.x, stand.y, stand.z, 180, 0, VZ: -pace), actor);
            figure.Root.transform.rotation = Quaternion.Euler(0, 180 + turn, 0);

            float ratio = (float)width / height;
            float away = tall / 2 / Mathf.Tan(12 * Mathf.Deg2Rad) * Mathf.Max(1, .46f / ratio);
            camera.transform.SetPositionAndRotation(stand + new Vector3(0, middle, -away), Quaternion.identity);
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            camera.targetTexture = picture;
            camera.aspect = ratio;
            try { camera.Render(); }
            finally
            {
                camera.targetTexture = null;
                RenderSettings.fog = fog;
            }
            return picture;
        }
        GameObject lamps;

        void Release()
        {
            if (picture) RenderTexture.ReleaseTemporary(picture);
            picture = null;
        }

        public void Dispose()
        {
            Release();
            figure?.Destroy();
            figure = null;
            if (lamps) U.Destroy(lamps);
            lamps = null;
            lively = false;
            Spin = shownUntil = 0;
            if (camera) U.Destroy(camera.gameObject);
            camera = null;
        }
    }
}
