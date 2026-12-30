using System;
using System.Linq;
using UnityEngine;
using Spot = System.Numerics.Vector3;
using Turn = System.Numerics.Quaternion;

namespace Orphans;

// One of the game's figures of Granny, wherever it stands. Her own motion is played by the game; after it, in every
// frame, the upper half of her is taken further by GrannyPose. Nothing of it stays: the next motion finds her as it left her.
internal sealed class GrannyFigure
{
    // The small of her back over the floor, and her forearm, in the units of the house.
    const float Waist = 2.878f, Behind = -.063f, Forearm = 1.033f;

    readonly Transform hips, waist, elbow, wrist, grip;
    readonly Transform[] bones;
    readonly Quaternion[] before, after;
    bool applied;
    public readonly GrannyPose Pose = new();
    public Transform Head { get; }
    public bool Here => hips && Head.gameObject.activeInHierarchy;
    // Between her eyes.
    public Vector3 Eye => Head.position - Head.right * (.3f * Size) + Head.up * (.2f * Size);
    public float Size { get; private set; } = 1;

    GrannyFigure(Transform hips, Transform[] bones)
    {
        this.hips = hips;
        this.bones = bones;
        before = new Quaternion[bones.Length];
        after = new Quaternion[bones.Length];
        waist = bones[0];
        Transform One(string name) => bones[Array.IndexOf(GrannyPose.Names, name)];
        Head = One("Bip01 Head");
        elbow = One("Bip01 L Forearm");
        wrist = One("Bip01 L Hand");
        grip = One("Bip01 R Hand");
        Measure();
    }

    // Nothing if this is not her, or not all of her.
    public static GrannyFigure Of(Transform top)
    {
        if (!top) return null;
        var all = top.GetComponentsInChildren<Transform>(true);
        var hips = all.FirstOrDefault(t => t.name == "Bip01 Pelvis");
        if (!hips) return null;
        var own = hips.GetComponentsInChildren<Transform>(true);
        var bones = GrannyPose.Names.Select(name => own.FirstOrDefault(t => t.name == name)).ToArray();
        for (int i = 0; i < bones.Length; i++)
            if (!bones[i] || GrannyPose.Parents[i] >= 0 && bones[i].parent != bones[GrannyPose.Parents[i]]) return null;
        return new GrannyFigure(hips, bones);
    }

    // The way she faces. Every scene hangs her up in another way, so her hips say it: their Y lies ahead of her.
    Quaternion Facing
    {
        get
        {
            var ahead = hips.up;
            ahead.y = 0;
            return ahead.sqrMagnitude > 1e-4f ? Quaternion.LookRotation(ahead) : Quaternion.identity;
        }
    }

    void Measure()
    {
        float size = Vector3.Distance(elbow.position, wrist.position) / Forearm;
        if (size > .01f) Size = size;
    }

    // The bat, and not the broom of the witch or an empty hand.
    public bool Armed
    {
        get
        {
            for (int i = 0; i < grip.childCount; i++)
            {
                var held = grip.GetChild(i);
                if (held.name.StartsWith("BatBloody", StringComparison.Ordinal) && held.gameObject.activeInHierarchy) return true;
            }
            return false;
        }
    }

    // How far she would have to turn her head for a place, in degrees: to her right and to the floor.
    public (float Side, float Down) To(Vector3 place)
    {
        var way = Quaternion.Inverse(Facing) * (place - Eye);
        if (way.sqrMagnitude < 1e-6f) return (0, 0);
        way.Normalize();
        return (Mathf.Atan2(way.x, way.z) * Mathf.Rad2Deg, -Mathf.Asin(Mathf.Clamp(way.y, -1, 1)) * Mathf.Rad2Deg);
    }

    // After her own motion of this frame. A motion that leaves a bone alone, or stands still, does not add one turn to the next.
    public void Apply(float dt)
    {
        Restore();
        if (!Here) return;
        Measure();
        var facing = Facing;
        var back = Quaternion.Inverse(facing);
        // Where her floor is follows from the small of her back: in the car her feet are deep under it.
        var floor = waist.position - facing * new Vector3(0, Waist, Behind) * Size;
        for (int i = 0; i < bones.Length; i++)
        {
            before[i] = bones[i].localRotation;
            var at = back * (bones[i].position - floor) / Size;
            var turn = back * bones[i].rotation;
            Pose.Places[i] = new Spot(at.x, at.y, at.z);
            Pose.Turns[i] = new Turn(turn.x, turn.y, turn.z, turn.w);
        }
        Pose.Step(dt);
        for (int i = 0; i < bones.Length; i++)
        {
            var turn = Pose.Turns[i];
            bones[i].rotation = facing * new Quaternion(turn.X, turn.Y, turn.Z, turn.W);
            after[i] = bones[i].localRotation;
        }
        applied = true;
    }

    public void Restore()
    {
        if (!applied) return;
        applied = false;
        if (!hips) return;
        for (int i = 0; i < bones.Length; i++) if (bones[i] && bones[i].localRotation == after[i]) bones[i].localRotation = before[i];
    }
}
