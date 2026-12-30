using System;
using System.Linq;
using UnityEngine;
using U = UnityEngine.Object;
using Turn = System.Numerics.Quaternion;
using Spot = System.Numerics.Vector3;

namespace Orphans;

internal sealed partial class Game
{
    // The game's own PlayerRagdoll is a half-size trunk that carries the camera. Its arms and
    // legs are switched off. The body the others see is the figure itself: ten solid parts
    // with knees and elbows, simulated once by the player who was hit.
    sealed class FallBody
    {
        readonly Avatar figure;
        readonly Rigidbody[] parts;
        readonly Collider[] shapes;
        readonly Turn[] turns = new Turn[BodyTrack.Joints];
        int rescues;

        public FallBody(Game game, Pose pose)
        {
            figure = new Avatar(default, 0, pose.Male, game.steps);
            foreach (var skin in figure.Root.GetComponentsInChildren<SkinnedMeshRenderer>(true)) skin.enabled = false;
            // Joint limits count from the turn both parts have now, with every limb straight.
            parts = figure.Joints.Select(Solid).ToArray();
            Shape(figure.Joints);
            Join(1, 0, -45, 35, 35, 45);
            for (int side = 0; side < 2; side++)
            {
                Join(2+side, 0, -30, 105, 38, 28);
                Join(4+side, 0, -55, 150, 80, 50);
                Join(6+side, 2+side, -130, 3, 4, 4);
                Join(8+side, 4+side, -3, 130, 6, 6);
            }
            figure.DisplayHands(game, pose, default, new Actor());
            figure.AlignHips();
            shapes = figure.Root.GetComponentsInChildren<Collider>(true);
            Physics.SyncTransforms();
            // It lands on the house and passes through everyone and everything that moves by itself.
            foreach (var other in Physics.OverlapSphere(figure.Joints[0].position, 16, -1, QueryTriggerInteraction.Collide))
                if (other && !shapes.Contains(other) && (other.isTrigger || !game.Solid(other)))
                    foreach (var shape in shapes) Physics.IgnoreCollision(shape, other, true);
            foreach (var part in parts) part.isKinematic = false;
        }

        static Rigidbody Solid(Transform bone, int i)
        {
            var body = bone.gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.mass = i switch { 0 => 9, 1 => 2, 2 or 3 => 3.5f, 6 or 7 => 2, _ => 1.2f };
            body.drag = .05f;
            body.angularDrag = .9f;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            body.solverIterations = 16;
            body.solverVelocityIterations = 8;
            body.maxDepenetrationVelocity = 3;
            body.maxAngularVelocity = 14;
            return body;
        }

        static void Shape(Transform[] bones)
        {
            Box(bones[0], new(0,.02f,0), new(.6f,.36f,.38f));
            Box(bones[0], new(0,.7f,.01f), new(.62f,.86f,.42f));
            var skull = bones[1].gameObject.AddComponent<SphereCollider>();
            skull.center = SkullCenter;
            skull.radius = .25f;
            for (int side = 0; side < 2; side++)
            {
                int sign = side == 0 ? -1 : 1;
                Limb(bones[2+side], new(sign*.03f,-.41f,.02f), .16f, .9f);
                Limb(bones[4+side], new(sign*.04f,-.27f,-.02f), .1f, .62f);
                Limb(bones[6+side], new(sign*.02f,-.45f,-.02f), .12f, .95f);
                Box(bones[6+side], new(sign*.03f,-.92f,.1f), new(.2f,.15f,.52f));
                Limb(bones[8+side], new(0,-.4f,.04f), .09f, .86f);
            }
        }
        static void Box(Transform bone, Vector3 center, Vector3 size)
        {
            var box = bone.gameObject.AddComponent<BoxCollider>();
            box.center = center;
            box.size = size;
        }
        static void Limb(Transform bone, Vector3 center, float radius, float length)
        {
            var shape = bone.gameObject.AddComponent<CapsuleCollider>();
            shape.direction = 1;
            shape.center = center;
            shape.radius = radius;
            shape.height = length;
        }

        // Low and high bend around the sideways axis: forward is positive for a thigh, arm or head.
        void Join(int part, int parent, float low, float high, float side, float twist)
        {
            static SoftJointLimit Limit(float angle) => new() { limit = angle };
            var joint = parts[part].gameObject.AddComponent<CharacterJoint>();
            joint.anchor = Vector3.zero;
            joint.axis = Vector3.right;
            joint.swingAxis = Vector3.forward;
            joint.connectedBody = parts[parent];
            joint.lowTwistLimit = Limit(low);
            joint.highTwistLimit = Limit(high);
            joint.swing1Limit = Limit(side);
            joint.swing2Limit = Limit(twist);
            joint.enableProjection = true;
            joint.projectionDistance = .04f;
            joint.projectionAngle = 12;
            joint.enablePreprocessing = false;
        }

        // The upper body takes the blow and the legs follow. The side that is hit turns away
        // first, so no two falls look the same and the limbs do not land like a mirror image.
        public void Push(Vector3 speed, float spin)
        {
            for (int i = 0; i < parts.Length; i++)
            {
                float share = i switch { 1 => 1.2f, 2 or 3 => .7f, 6 or 7 => .45f, _ => 1 };
                if (i > 1) share *= 1+(i%2 == 0 ? .22f : -.22f)*spin;
                parts[i].AddForce(speed*share, ForceMode.VelocityChange);
            }
            parts[0].AddTorque(Vector3.up*(1.6f*spin)+speed.normalized*(.8f*spin), ForceMode.VelocityChange);
        }

        public void Step(Rigidbody trunk)
        {
            float dt = Time.deltaTime;
            // At this scale the game's gravity lets a body float down like a balloon.
            foreach (var part in parts) part.AddForce(Physics.gravity*(.6f*dt), ForceMode.VelocityChange);
            // A body that starts inside furniture can be pressed through a floor.
            if (trunk && parts[0].position.y < trunk.position.y-3 && rescues++ < 3)
            {
                var up = trunk.position+Vector3.up*.6f-parts[0].position;
                foreach (var part in parts)
                {
                    part.position += up;
                    part.velocity = part.angularVelocity = Vector3.zero;
                }
            }
        }

        public bool Sample(out Spot hip, Vector3[] points)
        {
            figure.ReadBody(out hip, turns);
            figure.Points(points);
            return BodyTrack.Fits(hip) && Array.TrueForAll(turns, t => float.IsFinite(t.LengthSquared()) && t.LengthSquared() > .5f);
        }
        public ReadOnlySpan<Turn> Turns => turns;
        public void Destroy() => figure.Destroy();
    }

    static readonly Vector3 SkullCenter = new(0,.27f,.02f);

    sealed class FallSample
    {
        public readonly BodyTrack Track = new();
        // Skull, hips, hands, feet, elbows and knees, left before right.
        public readonly Vector3[] Points = new Vector3[10];
        public float Received = float.NegativeInfinity, Still = float.PositiveInfinity;
        readonly Vector3[] rest = new Vector3[10];

        // The body counts as settled once no joint has moved a hand's width for a while.
        public void Watch(float now)
        {
            bool moved = !float.IsFinite(Still);
            for (int i = 0; i < rest.Length && !moved; i++) moved = (Points[i] - rest[i]).sqrMagnitude > .0036f;
            if (!moved) return;
            Still = now;
            Array.Copy(Points, rest, rest.Length);
        }
        public bool Settled(float now) => now - Still > .9f;
    }

    readonly FallSample[] falls = new FallSample[Frame.MaxPlayers];
    FallBody fallBody;
    Rigidbody fallTrunk;
    Vector3 fallBlow;
    Pose fallPose;
    float nextFallSample, fallAt;

    void StartFall()
    {
        fallPose = VisualPose(Local());
        if (!fallPose.Away) fallPose = fallPose with { Y = fallPose.Y + bootOffset };
        fallTrunk = rag ? rag.GetComponentsInChildren<Rigidbody>(true).FirstOrDefault(b => b && b.name == "Spine1") : null;
        // A swing throws the victim away from Granny.
        var away = hero.transform.position - brain.transform.position;
        away.y = 0;
        fallBlow = reaction == Hit.Granny && away.sqrMagnitude is > .01f and < 50 ? away.normalized*2.2f : Vector3.zero;
        // His rifle throws harder than his bar, and from any distance.
        var him = Grandpa.Current;
        if (reaction == Hit.Grandpa && him != null && him.Body)
        {
            away = hero.transform.position - him.Body.position;
            away.y = 0;
            fallBlow = away.normalized * (him.Motion == GrandpaMotion.Fire ? 3.2f : 2.4f);
        }
        nextFallSample = 0;
        fallAt = Time.time + .05f;
    }

    // The game throws its own trunk, which carries the victim's camera, in the first physics
    // steps. The full body starts right after them with the same speed.
    void BuildFall()
    {
        fallAt = 0;
        try
        {
            fallBody = new FallBody(this, fallPose);
            fallBody.Push(Vector3.ClampMagnitude((fallTrunk ? fallTrunk.velocity : Vector3.zero)+fallBlow, 6),
                (UnityEngine.Random.value < .5f ? -1 : 1)*UnityEngine.Random.Range(.5f, 1));
        }
        // Without a body the others still see the player go down.
        catch (Exception e) { RemoveBody(); Plugin.Output.LogWarning("Fallen body: " + e.Message); }
    }

    void SendFall()
    {
        if (fallAt > 0 && Time.time >= fallAt) BuildFall();
        if (fallBody == null) return;
        fallBody.Step(fallTrunk);
        if (Now < nextFallSample) return;
        var local = falls[room.Slot] ??= new FallSample();
        if (!fallBody.Sample(out var hip, local.Points)) return;
        local.Received = Now;
        local.Watch(Now);
        nextFallSample = Now + (local.Settled(Now) ? .25f : 1f/15);
        for (int part = 0; part < BodyTrack.Parts; part++)
            room.Send(new Change(Op.Fall, (uint)((day << 8) | (room.Slot << 4) | part), BodyTrack.Pack(part, hip, fallBody.Turns)));
    }

    void ReceiveFall(Change e)
    {
        int slot = (int)(e.Id >> 4) & 15, part = (int)e.Id & 15;
        if (e.Id >> 8 != day || slot >= Frame.MaxPlayers || slot == room.Slot) return;
        var fall = falls[slot] ??= new FallSample();
        if (fall.Track.Receive(part, e.Data, Now)) fall.Received = Now;
    }

    // Whom somebody has struck today, since when this computer knows of it and whether it was heard.
    readonly float[] struckAt = new float[Frame.MaxPlayers];
    int heard, handed;
    bool hearing;

    // Everybody hears a blow or a shot at the moment it meets its man on their own screen: the one who gets it at the ear, the
    // others where he stands.
    void HearBlows(Frame f)
    {
        if (room.Host) f = f with { Hits = hits };
        for (int i = 0; i < Frame.MaxPlayers; i++)
        {
            int bit = 1 << i;
            var cause = f.HitFor(i);
            if (cause == Hit.None) { heard &= ~bit; handed &= ~bit; struckAt[i] = 0; continue; }
            // Whoever fell before this computer was in the house makes no sound any more.
            if (!hearing || cause is not (Hit.Granny or Hit.Grandpa)) heard |= bit;
            if ((heard & bit) != 0) continue;
            if (struckAt[i] == 0) struckAt[i] = Now;
            float since = Now - struckAt[i];
            // His arm takes its time, the bullet of his rifle does not.
            if (cause == Hit.Grandpa && since < PipeRules.Doubt && Grandpa.Current is { AtHand: true }) handed |= bit;
            if (cause == Hit.Granny ? !Impact.Reached(motion, since, Impact.Meets)
                : !PipeRules.Rings((handed & bit) != 0, Grandpa.Current is { Motion: GrandpaMotion.Fire }, since)) continue;
            heard |= bit;
            if (i == room.Slot) { Impact.Own(); continue; }
            var at = f.Players[i];
            if (at.Ready) Impact.At(new Vector3(at.X, at.Y, at.Z));
        }
        hearing = true;
    }

    bool DrawFall(int slot, Avatar figure)
    {
        var fall = falls[slot];
        if (fall == null || figure == null || !fall.Track.Started || Now - fall.Received > 2.5f) return false;
        var track = fall.Track;
        if (track.Fresh)
        {
            // Fall over from the pose the figure has on this screen.
            var turns = new Turn[BodyTrack.Joints];
            figure.ReadBody(out var hip, turns);
            bool near = figure.Root.activeSelf && Spot.DistanceSquared(hip, track.Hip) < 9;
            track.Seed(near ? hip : track.Hip, near ? turns : track.Turns, Now);
        }
        track.Advance(Now);
        figure.DrawBody(track.Hip, track.Turns);
        figure.Points(fall.Points);
        fall.Watch(Now);
        return true;
    }

    void RemoveBody()
    {
        fallBody?.Destroy();
        fallBody = null;
        fallTrunk = null;
        fallAt = 0;
    }

    void ResetFalls()
    {
        ResetPlayback();
        RemoveBody();
        for (int i = 0; i < falls.Length; i++)
        {
            falls[i] = null;
            figures[i]?.RestoreBody();
        }
    }

    sealed partial class Avatar
    {
        (Transform part, Vector3 position, Quaternion rotation)[] upright;
        Transform[] joints;
        public Transform[] Joints => joints ??= new[] { torso, head }.Concat(limbs).Concat(ends).ToArray();

        public void RestoreBody()
        {
            if (upright == null) return;
            foreach (var (part, position, rotation) in upright)
            {
                if (!part) continue;
                part.localPosition = position;
                part.localRotation = rotation;
            }
            upright = null;
        }

        public void ReadBody(out Spot hip, Turn[] turns)
        {
            var at = torso.position;
            hip = new(at.x, at.y, at.z);
            for (int i = 0; i < turns.Length; i++)
            {
                var q = Joints[i].rotation;
                turns[i] = new(q.x, q.y, q.z, q.w);
            }
        }

        // Standing legs hang from the root. A fallen body has them on its hips.
        public void AlignHips()
        {
            for (int i = 0; i < 2; i++) limbs[i].position = torso.TransformPoint(pivot[i+2]-pivot[0]);
        }

        public void DrawBody(Spot hip, Turn[] turns)
        {
            EmptyHands();
            var root = Root.transform;
            upright ??= Joints.Prepend(root).Select(t => (t, t.localPosition, t.localRotation)).ToArray();
            if (!Root.activeSelf) Root.SetActive(true);
            for (int side = 0; side < 2; side++)
            {
                Curl(fingers, side, 24, 38);
                Curl(index, side, 16, 27);
            }
            root.SetPositionAndRotation(new(hip.X, hip.Y, hip.Z), Rotation(turns[0]));
            torso.localPosition = Vector3.zero;
            head.localPosition = pivot[1]-pivot[Bones.Chest];
            // Legs hang from the hips, arms from the chest above them.
            for (int i = 0; i < 4; i++) limbs[i].localPosition = pivot[i+2]-pivot[i < 2 ? 0 : Bones.Chest];
            Hang();
            for (int i = 0; i < turns.Length; i++) Joints[i].rotation = Rotation(turns[i]);
            Crease();
        }
        static Quaternion Rotation(Turn t) => new(t.X, t.Y, t.Z, t.W);

        public void Points(Vector3[] points)
        {
            points[0] = head.TransformPoint(SkullCenter);
            points[1] = torso.position;
            for (int side = 0; side < 2; side++)
            {
                points[2+side] = ends[2+side].TransformPoint(new(0,-.76f,.05f));
                points[4+side] = ends[side].TransformPoint(new(0,-.92f,.08f));
                points[6+side] = ends[2+side].position;
                points[8+side] = ends[side].position;
            }
        }
    }
}
