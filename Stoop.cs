using System.Linq;
using UnityEngine;

namespace Orphans;

// Granny bent down: hips low, back flat, knees bent and the feet where the animation put them. Laid
// over whatever clip is playing, after it, on every computer.
internal sealed class Stoop
{
    readonly Transform root, hips, back, neck;
    readonly Transform[] thigh = new Transform[2], calf = new Transform[2], foot = new Transform[2];
    Vector3 hipsBefore, hipsAfter;
    readonly Transform[] arm = new Transform[2], hand = new Transform[2];
    readonly Transform[] bent;
    readonly Quaternion[] before, after;
    float shown, low, look;
    bool under;
    bool applied;
    // The point whoever she strikes is made to look at. It hangs where her face is when she stands.
    readonly Transform face, head;
    readonly Vector3 faceAt;
    readonly Animation motion;

    public Stoop(EnemyAIGranny granny)
    {
        root = granny.transform;
        var all = granny.animationHolder.GetComponentsInChildren<Transform>(true).ToArray();
        Transform Bone(string name) => all.FirstOrDefault(t => t.name == name);
        hips = Bone("Bip01 Pelvis");
        back = Bone("Bip01 Spine1");
        neck = Bone("Bip01 Neck");
        for (int i = 0; i < 2; i++)
        {
            string side = i == 0 ? "Bip01 L " : "Bip01 R ";
            thigh[i] = Bone(side + "Thigh"); calf[i] = Bone(side + "Calf"); foot[i] = Bone(side + "Foot");
            arm[i] = Bone(side + "UpperArm"); hand[i] = Bone(side + "Hand");
        }
        bent = new[] { back, neck }.Concat(thigh).Concat(calf).Concat(foot).Concat(arm).Concat(hand).ToArray();
        before = new Quaternion[bent.Length];
        after = new Quaternion[bent.Length];
        if (!hips || bent.Any(t => !t)) hips = null;
        head = Bone("Bip01 Head");
        motion = granny.animationHolder.GetComponent<Animation>();
        var caught = granny.player ? granny.player.GetComponent<playerCaught>() : null;
        face = head && caught && caught.grannyEye ? caught.grannyEye.transform : null;
        if (face) faceAt = face.localPosition;
    }

    float top = float.PositiveInfinity;

    // Turns a bone until a point that hangs on it lies between two heights, the same way round and as far away as before.
    void Keep(Transform bone, Vector3 end, float low, float high)
    {
        float height = Mathf.Min(Mathf.Max(end.y, low), high);
        if (end.y == height) return;
        var way = end - bone.position;
        float far = way.magnitude, up = Mathf.Clamp(height - bone.position.y, -far, far);
        var flat = new Vector3(way.x, 0, way.z);
        flat = flat.sqrMagnitude > .01f ? flat.normalized : root.forward;
        bone.rotation = Quaternion.FromToRotation(way, flat * Mathf.Sqrt(far * far - up * up) + Vector3.up * up) * bone.rotation;
    }

    // The far end of what she holds.
    static Vector3? Tip(Transform hand)
    {
        Vector3? best = null;
        float far = .09f;
        for (int i = 0; i < hand.childCount; i++)
        {
            var held = hand.GetChild(i);
            if (!held.gameObject.activeInHierarchy) continue;
            foreach (var part in held.GetComponentsInChildren<MeshRenderer>())
            {
                if (!part.enabled || part.GetComponent<MeshFilter>() is not { } shape || !shape || !shape.sharedMesh) continue;
                var box = shape.sharedMesh.bounds;
                // The ends of the longest axis.
                var size = box.extents;
                var along = size.x >= size.y && size.x >= size.z ? new Vector3(size.x, 0, 0) : size.y >= size.z ? new Vector3(0, size.y, 0) : new Vector3(0, 0, size.z);
                for (int side = -1; side < 2; side += 2)
                {
                    var end = part.transform.TransformPoint(box.center + along * side);
                    float away = (end - hand.position).sqrMagnitude;
                    if (away > far) { far = away; best = end; }
                }
            }
        }
        return best;
    }

    public void Apply(float want, float dt)
    {
        if (!hips) return;
        // A clip that leaves a bone alone, or stands still, must not add one bend to the next.
        if (applied)
        {
            applied = false;
            if (hips.localPosition == hipsAfter) hips.localPosition = hipsBefore;
            for (int i = 0; i < bent.Length; i++) if (bent[i].localRotation == after[i]) bent[i].localRotation = before[i];
        }
        if (face && face.localPosition != faceAt) face.localPosition = faceAt;
        shown = Mathf.MoveTowards(shown, want, dt * (want > shown ? 3 : 2));
        if (shown <= 0 || !hips.gameObject.activeInHierarchy) return;
        float s = shown * shown * (3 - 2 * shown);
        // Under a roof that is lower still she goes down almost to the floor.
        if ((look -= dt) <= 0)
        {
            look = .1f;
            var over = root.position + Vector3.up * .5f + root.forward * .5f;
            under = Physics.Raycast(over, Vector3.up, out var roof, 2.5f, 1 | 1 << 17, QueryTriggerInteraction.Ignore);
            if (under) top = roof.point.y;
            if (Physics.Raycast(over + root.forward * .9f, Vector3.up, out roof, 2.5f, 1 | 1 << 17, QueryTriggerInteraction.Ignore))
                top = under ? Mathf.Min(top, roof.point.y) : roof.point.y;
            else if (!under) top = float.PositiveInfinity;
        }
        low = Mathf.MoveTowards(low, under ? 1 : 0, dt * 3);
        hipsBefore = hips.localPosition;
        for (int i = 0; i < bent.Length; i++) before[i] = bent[i].localRotation;
        var right = root.right;
        var stand = new Vector3[2];
        var soles = new Quaternion[2];
        for (int i = 0; i < 2; i++) { stand[i] = foot[i].position; soles[i] = foot[i].rotation; }
        hips.position += (Vector3.down * (1.05f + .3f * low) - root.forward * (.45f + .2f * low)) * s;
        back.rotation = Quaternion.AngleAxis((62 + 26 * low) * s, right) * back.rotation;
        neck.rotation = Quaternion.AngleAxis((-44 - 14 * low) * s, right) * neck.rotation;
        for (int i = 0; i < 2; i++)
        {
            var from = thigh[i].position;
            var way = stand[i] - from;
            float a = Vector3.Distance(from, calf[i].position), b = Vector3.Distance(calf[i].position, foot[i].position);
            float d = Mathf.Clamp(way.magnitude, .2f, a + b - .01f);
            float angle = Mathf.Acos(Mathf.Clamp((a * a + d * d - b * b) / (2 * a * d), -1, 1)) * Mathf.Rad2Deg;
            thigh[i].rotation = Quaternion.FromToRotation(calf[i].position - from, Quaternion.AngleAxis(-angle, right) * way) * thigh[i].rotation;
            calf[i].rotation = Quaternion.FromToRotation(foot[i].position - calf[i].position, stand[i] - calf[i].position) * calf[i].rotation;
            foot[i].rotation = soles[i];
        }
        // Her arms move as if she stood: they hung through the floor, and the blow lifted the bat through the table.
        float floor = root.position.y, roofed = top < floor + 4 ? top : float.PositiveInfinity;
        if (s > .5f)
            for (int i = 0; i < 2; i++)
            {
                Keep(arm[i], hand[i].position, floor + .34f, roofed - .16f);
                if (Tip(hand[i]) is { } tip) Keep(hand[i], tip, floor + .14f, roofed - .08f);
            }
        hipsAfter = hips.localPosition;
        for (int i = 0; i < bent.Length; i++) after[i] = bent[i].localRotation;
        applied = true;
        // Bent down she strikes from below: he used to stare at the underside of the table and never saw her come.
        if (face && motion && motion.IsPlaying("Hit")) face.position = head.position;
    }
}
