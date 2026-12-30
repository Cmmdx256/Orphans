using System.Collections.Generic;
using UnityEngine;
using U = UnityEngine.Object;

namespace Orphans;

// The ice he stood in, broken: a heap of splinters that jump apart, slide over the floor and melt away.
internal sealed class IceShards
{
    const int Count = 34;
    const float Lying = 3.2f, Melting = 1.4f;

    readonly GameObject root = new("Orphans ice") { layer = 2 };
    readonly Material ice;
    readonly Mesh splinter;
    readonly List<Transform> pieces = new();
    readonly float born = Time.time;

    internal IceShards(Vector3 feet, AudioClip crash, UnityEngine.Audio.AudioMixerGroup volume)
    {
        if (crash)
        {
            var sound = root.AddComponent<AudioSource>();
            root.transform.position = feet;
            sound.spatialBlend = 1;
            sound.dopplerLevel = 0;
            sound.rolloffMode = AudioRolloffMode.Linear;
            sound.minDistance = 4;
            sound.maxDistance = 36;
            sound.outputAudioMixerGroup = volume;
            sound.PlayOneShot(crash);
        }
        splinter = Splinter();
        ice = new Material(Shader.Find("Transparent/Diffuse") ?? Shader.Find("Diffuse")) { color = new Color(.74f, .92f, 1, .82f) };
        for (int i = 0; i < Count; i++)
        {
            var piece = new GameObject("Splinter") { layer = 2 };
            var t = piece.transform;
            t.SetParent(root.transform, false);
            float high = .2f + 3.9f * i / Count;
            var out_ = Quaternion.Euler(0, Random.Range(0, 360f), 0) * Vector3.forward;
            t.position = feet + Vector3.up * high + out_ * Random.Range(.1f, .5f);
            t.rotation = Random.rotation;
            float size = Random.Range(.16f, .5f);
            t.localScale = new Vector3(size * Random.Range(.5f, 1), size * Random.Range(1, 1.8f), size * Random.Range(.4f, .8f));
            piece.AddComponent<MeshFilter>().sharedMesh = splinter;
            piece.AddComponent<MeshRenderer>().sharedMaterial = ice;
            piece.AddComponent<BoxCollider>().size = Vector3.one * .8f;
            var body = piece.AddComponent<Rigidbody>();
            body.mass = .2f;
            // The splinters are for the eye. They push no player, no item and not each other.
            body.excludeLayers = ~1;
            body.linearVelocity = out_ * Random.Range(.8f, 3.2f) + Vector3.up * Random.Range(.2f, 2.4f);
            body.angularVelocity = Random.insideUnitSphere * 9;
            pieces.Add(t);
        }
    }

    // True once nothing is left of it.
    internal bool Step()
    {
        float melted = (Time.time - born - Lying) / Melting;
        if (melted >= 1) { Dispose(); return true; }
        if (melted > 0) ice.color = new Color(.74f, .92f, 1, .82f * (1 - melted));
        return false;
    }

    internal void Dispose()
    {
        if (root) U.Destroy(root);
        if (ice) U.Destroy(ice);
        if (splinter) U.Destroy(splinter);
    }

    // Six flat faces and two points, like something broken off.
    static Mesh Splinter()
    {
        var ring = new[] { new Vector3(-.5f, -.1f, -.3f), new Vector3(.35f, -.2f, -.5f), new Vector3(.5f, .15f, .35f), new Vector3(-.3f, .05f, .5f) };
        Vector3 top = new(.12f, .6f, 0), low = new(-.1f, -.55f, .08f);
        var points = new List<Vector3>();
        for (int i = 0; i < 4; i++)
        {
            var a = ring[i];
            var b = ring[(i + 1) % 4];
            points.AddRange(new[] { a, top, b, b, low, a });
        }
        var order = new int[points.Count];
        for (int i = 0; i < order.Length; i++) order[i] = i;
        var mesh = new Mesh { name = "Orphans splinter", vertices = points.ToArray(), triangles = order };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }
}
