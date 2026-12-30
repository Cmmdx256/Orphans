using System;
using System.Linq;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

// The shells left in Grandpa's rifle, as pictures at the side of the screen. The picture is taken
// from the shell the game itself puts in the hand; the mod carries none of its own.
internal sealed class ShellPicture : IDisposable
{
    const int Wide = 96, High = 224;
    static readonly Vector3 stand = new(80, -900, 0);
    static readonly Color spent = new(.30f, .28f, .27f, .7f);
    readonly GameObject shell;
    RenderTexture picture;
    bool failed;

    internal ShellPicture(GameObject shell) => this.shell = shell;

    internal void Draw(int left, int all)
    {
        if (failed) return;
        if (!picture || !picture.IsCreated())
        {
            try { Take(); }
            catch (Exception e)
            {
                failed = true;
                Plugin.Output.LogWarning("The picture of the shells: " + e.Message);
                return;
            }
        }
        for (int i = 0; i < all; i++)
            UI.Picture(RifleHud.Shell(Screen.width, Screen.height, i, all), picture, i < left ? Color.white : spent);
    }

    void Take()
    {
        var filter = shell ? shell.GetComponentsInChildren<MeshFilter>(true).FirstOrDefault(f => f && f.sharedMesh) : null;
        var look = filter ? filter.GetComponent<MeshRenderer>() : null;
        if (!look) throw new InvalidOperationException("the game's shell was not found");
        Release();
        picture = new RenderTexture(Wide, High, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "OrphansShell" };
        var stage = new GameObject("OrphansShellStage") { layer = 2 };
        try
        {
            stage.transform.position = stand;
            var model = new GameObject("Shell") { layer = 2 };
            model.transform.SetParent(stage.transform, false);
            model.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            model.AddComponent<MeshRenderer>().sharedMaterials = look.sharedMaterials;
            var bounds = filter.sharedMesh.bounds;
            var size = bounds.size;
            float length = Mathf.Max(size.x, size.y, size.z);
            // Upright whichever way the mesh lies, seen a little from above.
            var upright = size.x == length ? Quaternion.Euler(0, 0, 90) : size.z == length ? Quaternion.Euler(-90, 0, 0) : Quaternion.identity;
            var turn = Quaternion.Euler(-16, 0, 0) * upright;
            model.transform.localScale = Vector3.one / length;
            model.transform.localRotation = turn;
            model.transform.localPosition = -(turn * bounds.center) / length;
            Lamp(stage.transform, new Vector3(-1.2f, .9f, -1.8f), 1.5f);
            Lamp(stage.transform, new Vector3(1.4f, .2f, -1.4f), .7f);
            var eye = new GameObject("Eye") { layer = 2 };
            eye.transform.SetParent(stage.transform, false);
            eye.transform.localPosition = new Vector3(0, 0, -3);
            var camera = eye.AddComponent<Camera>();
            camera.enabled = false;
            camera.cullingMask = 1 << 2;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = default;
            camera.orthographic = true;
            camera.orthographicSize = .56f;
            camera.nearClipPlane = .1f;
            camera.farClipPlane = 8;
            camera.allowHDR = false;
            camera.targetTexture = picture;
            camera.aspect = (float)Wide / High;
            bool fog = RenderSettings.fog;
            RenderSettings.fog = false;
            try { camera.Render(); }
            finally
            {
                RenderSettings.fog = fog;
                camera.targetTexture = null;
            }
        }
        finally { stage.SetActive(false); U.Destroy(stage); }
    }

    static void Lamp(Transform parent, Vector3 at, float strength)
    {
        var lamp = new GameObject("Lamp") { layer = 2 }.AddComponent<Light>();
        lamp.transform.SetParent(parent, false);
        lamp.transform.localPosition = at;
        lamp.type = LightType.Point;
        lamp.range = 8;
        lamp.color = new Color(1, .93f, .82f);
        lamp.intensity = strength;
        lamp.cullingMask = 1 << 2;
        lamp.shadows = LightShadows.None;
    }

    void Release()
    {
        if (!picture) return;
        picture.Release();
        U.Destroy(picture);
        picture = null;
    }

    public void Dispose() => Release();
}
