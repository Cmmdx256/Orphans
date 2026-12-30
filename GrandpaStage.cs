using System;
using System.Linq;
using UnityEngine;
using UnityEngine.UI;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class Session
{
    GrandpaStage grandpaStage;

    // Every computer plays its own ending, so every one has its own Grandpa in it. After the motions of this frame: what
    // he, she and the camera do is laid over them.
    float lostAt = -1;

    // The game's own ending says by itself that the game is over. In a room the mod's own words in the middle of the screen
    // stand right before the faces, so they come when it has all been shown, or when there is no ending at all.
    bool EndingShown()
    {
        if (lostAt < 0) lostAt = Time.unscaledTime;
        if (grandpaStage == null) return true;
        return grandpaStage.Began ? !grandpaStage.Busy : Time.unscaledTime - lostAt > 10;
    }

    void TickGrandpaStage(int scene)
    {
        if (room == null || room.State.Stage != Phase.Lost) lostAt = -1;
        if (scene is 3 or 4 && Compatibility.Supported && GrannyRules.Plays(PlayerPrefs.GetInt("DiffData")))
            (grandpaStage ??= new GrandpaStage()).Tick(scene, Time.unscaledDeltaTime,
                GrandpaPack.Present && (room != null ? room.State.Grandpa : UI.Grandpa.Value));
        else if (grandpaStage != null)
        {
            grandpaStage.Dispose();
            grandpaStage = null;
        }
    }
}

// The two of them in the game's own endings. Where somebody is finished off Grandpa has a part in it, which EndingPlay
// knows; where somebody got away he stands about, another thing every time. Beside the last words on the black screen
// there are both of them. Without him the endings are the game's own, and she is alone with the words.
internal sealed class GrandpaStage : IDisposable
{
    // Where he stands in an ending of the house, by the object that is there as long as it runs.
    readonly record struct Spot(GameObject While, Vector3 Floor, bool Lost, float Size = 1, float Light = 1, EndingAct Act = EndingAct.None);

    // On the black screen: far away from the house, each with a camera of their own.
    static readonly Vector3 stand = new(-80, -900, 0), beside = new(-80, -900, 60);
    const float Dark = .9f;

    Spot[] spots = Array.Empty<Spot>();
    playerDead dead;
    escapeSpiderCellarTrigger tunnel;
    Transform porch;
    GrandpaModel model;
    Transform figure;
    GrandpaShow show;
    EndingDuet duet;
    EndingBooth his, hers;
    EndingPlay play;
    GrannyFigure granny;
    GameObject copy;
    int scene = -1;
    float lookIn, since, yaw, pitch;
    bool failed, black, hidden, floor, him;
    Graphic words;

    public void Tick(int now, float dt, bool with)
    {
        if (failed) return;
        try
        {
            if (now != scene || with != him || model != null && !figure) { Clear(); scene = now; him = with; lookIn = 0; }
            if (spots.Length == 0 && !porch)
            {
                if ((lookIn -= dt) > 0) return;
                lookIn = 1;
                Find();
                return;
            }
            Play(dt);
        }
        catch (Exception e)
        {
            failed = true;
            Plugin.Output.LogWarning("Grandpa at the end: " + e);
            Clear();
        }
    }

    void Find()
    {
        if (scene == 4)
        {
            var her = GameObject.Find("EndSceneHolder/GrannyParent");
            porch = her ? her.transform : null;
            return;
        }
        dead = U.FindObjectsOfType<playerDead>(true).FirstOrDefault();
        tunnel = U.FindObjectsOfType<escapeSpiderCellarTrigger>(true).FirstOrDefault();
        var car = U.FindObjectsOfType<carFrontSensor>(true).FirstOrDefault();
        if (!dead || !tunnel || !car) return;
        spots = new[]
        {
            new Spot(dead.cam1, new(-8.3f, 7.5f, 2.2f), true, Act: EndingAct.Stairs),
            new Spot(dead.cam2, new(1, 7.5f, -5), true, Act: EndingAct.Cellar),
            new Spot(dead.endScene2, new(29, 11.9f, -20), true, Light: .6f, Act: EndingAct.Guillotine),
            new Spot(dead.PlayerendScene3, new(2, 1.6f, -5), true, Act: EndingAct.Garage),
            new Spot(dead.GameOverScene4, new(-2, 26, 8.4f), true, Act: EndingAct.Attic),
            new Spot(tunnel.escapeScene, new(24.8f, 2.5f, -20), false, .82f, .42f),
            // Behind the car, where the bricks it breaks out of the wall do not come down.
            new Spot(car.escapeCam, new(5.8f, 1.6f, 3.5f), false),
            new Spot(car.escapeCamNoGranny, new(5.8f, 1.6f, 3.5f), false)
        };
    }

    static bool On(GameObject thing) => thing && thing.activeInHierarchy;

    // Between the pictures of an ending it is dark for a while, and what it has shown is not always put away at the end.
    public bool Began { get; private set; }
    public bool Busy => Began && !failed && !told && quiet < 8 && running < 50;
    bool spoken, told;
    float quiet, running;
    void Watch(bool plays, GameObject text, float dt)
    {
        var last = text ? text.GetComponent<Graphic>() : null;
        bool reads = last && last.isActiveAndEnabled && last.canvasRenderer.GetAlpha() * last.color.a > .03f;
        if (plays || reads) { Began = true; quiet = 0; } else quiet += dt;
        if (Began) running += dt;
        if (reads) spoken = true;
        else if (spoken) told = true;
    }

    void Play(float dt)
    {
        Spot at = default;
        foreach (var spot in spots) if (On(spot.While)) at = spot;
        var text = On(dead ? dead.gameOverText : null) ? dead.gameOverText : tunnel && On(tunnel.theEndText) ? tunnel.theEndText : null;
        BenOEModel.Offstage = text || at.While;
        Watch(at.While, text, dt);
        bool ends = text || him && (at.While || porch);
        if (!ends)
        {
            if (model != null || black) Clear(false);
            return;
        }
        if (him && model == null)
        {
            // The files are read in the background. Until then the ending goes on without him.
            if ((model = GrandpaModel.Make(GrandpaPack.Theme, null)) == null && !text) return;
            if (model != null)
            {
                figure = model.Root;
                model.Carry(GrandpaHand.Rifle, false);
                // Where a lamp hangs right before him he would be chalk white.
                if (at.While && at.Light < 1) model.Dim(at.Light);
                show = new GrandpaShow(new System.Random(), at.Lost);
                since = 0;
                floor = false;
                if (scene == 3) { Grandpa.Current?.Unseen(true); hidden = true; }
                if (black) Enter();
            }
        }
        if (text && !black) Stage(text);
        since += dt;
        if (black) { Beside(dt); return; }
        if (model == null) return;
        if (at.Act != EndingAct.None) { Act(at); return; }
        var camera = Camera.main && Camera.main.isActiveAndEnabled && scene == 4 ? Camera.main : Watching(at.While);
        var viewer = camera ? camera.transform : null;
        Place(at, viewer);
        var line = show.Step(dt);
        // There are walls, posts and Granny beside him.
        model.Narrow(false);
        Looks(viewer ? viewer.position : null, show.Side, show.Down, show.Chore, show.Shown, dt);
        model.Perform(show.Motion, show.Shown, yaw, pitch, dt, show.Chore, show.Worn, line);
    }

    // Where he looks. The way to a new place takes his neck a moment.
    void Looks(Vector3? at, float toSide, float toDown, GrandpaChore chore, float age, float dt)
    {
        if (at is { } place)
        {
            var to = place - model.Eye.position;
            toSide += Mathf.Clamp(Mathf.DeltaAngle(figure.eulerAngles.y, Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg), -65, 65);
            toDown -= Mathf.Asin(Mathf.Clamp(to.normalized.y, -1, 1)) * Mathf.Rad2Deg;
        }
        if (chore is GrandpaChore.PutOn or GrandpaChore.TakeOff) (toSide, toDown) = GrandpaPose.Gaze(chore, age, toSide, toDown);
        float ease = 1 - Mathf.Exp(-6 * dt);
        yaw = Mathf.Lerp(yaw, toSide, ease);
        pitch = Mathf.Lerp(pitch, toDown, ease);
    }

    // ---- Where somebody is finished off ----

    GameObject acting;
    Camera seen;
    float clock, field;
    Quaternion turnBefore, turnAfter;
    bool turned;

    void Act(Spot at)
    {
        // The game's own clocks run in the time of the game, and so does this.
        float dt = Time.deltaTime;
        if (acting != at.While)
        {
            Untouched();
            acting = at.While;
            // Whoever is played by a figure of its own here is not to be seen walking about in the house as well.
            Alone(at.Act is EndingAct.Guillotine or EndingAct.Garage or EndingAct.Attic);
            play = new EndingPlay(at.Act);
            clock = yaw = pitch = 0;
            seen = null;
        }
        else clock += dt;
        if (!seen)
        {
            seen = Watching(at.While);
            if (!seen) return;
            field = seen.fieldOfView;
            torches = seen.GetComponentsInChildren<Light>(true).Concat(at.While.GetComponentsInChildren<Light>(true)).ToArray();
            if (at.Act == EndingAct.Guillotine) Night();
        }
        if (granny == null && (lookIn -= dt) <= 0)
        {
            lookIn = .25f;
            granny = GrannyFigure.Of(at.Act switch
            {
                EndingAct.Guillotine => at.While.transform, EndingAct.Attic => at.While.transform,
                EndingAct.Garage => dead.grannyInCar ? dead.grannyInCar.transform : null,
                _ => null
            });
        }
        granny?.Restore();
        // A motion that is over leaves the camera where it was turned to in the last frame.
        var view = seen.transform;
        if (turned && view.localRotation == turnAfter) view.localRotation = turnBefore;
        turned = false;
        var native = view.rotation;
        bool there = granny != null && granny.Here;
        play.Step(clock, dt, To(view.position), new(native.x, native.y, native.z, native.w), To(model.Eye.position), there ? To(granny.Eye) : null);

        figure.localScale = Vector3.one * at.Size;
        figure.SetPositionAndRotation(Feet(To(play.Place)), Quaternion.Euler(0, play.Yaw, 0));
        Glimmer(view.position, Exposure(at.Size) * at.Light, at.Size, at.Act == EndingAct.Guillotine ? .05f : .11f);
        model.Narrow(false);
        model.Bear(play.Bearing);
        model.Squat(play.Low);
        Looks(To(play.Watches), 0, 0, play.Chore, play.ChoreAge, dt);
        model.Perform(GrandpaMotion.Roam, play.Chore == GrandpaChore.None ? play.Since : play.ChoreAge, yaw, pitch, dt, play.Chore, false, play.Line, play.Speed, play.Turn);

        if (there && (play.Sign != GrannyChore.None || play.Staring > 0))
        {
            var pose = granny.Pose;
            (pose.Chore, pose.Age) = (play.Sign, play.SignAge);
            (pose.Side, pose.Down) = granny.To(To(play.Stares));
            pose.Side = Mathf.Clamp(pose.Side, -75, 75);
            pose.Looks = play.Staring;
            granny.Apply(dt);
        }

        turnBefore = view.localRotation;
        view.rotation = new Quaternion(play.View.X, play.View.Y, play.View.Z, play.View.W);
        turnAfter = view.localRotation;
        turned = true;
        seen.fieldOfView = field * play.Field;
        if (play.Struck) Impact.Own();
        if (play.Startled > 0) Fright.Play(play.Startled);
    }

    // Somebody carries a torch in every one of these scenes, and right before it he would be chalk white. The nearer he
    // comes, the darker his colours are made.
    Light[] torches = Array.Empty<Light>();
    float Exposure(float size)
    {
        float most = 0;
        var chest = figure.position + Vector3.up * (3.6f * size);
        foreach (var torch in torches)
        {
            if (!torch || !torch.isActiveAndEnabled || torch.range <= 0) continue;
            float far = Vector3.Distance(torch.transform.position, chest) / torch.range;
            if (far < 1) most = Mathf.Max(most, torch.intensity / (1 + 25 * far * far));
        }
        return most > 0 ? Mathf.Clamp(Lit / most, .12f, 1) : 1;
    }
    const float Lit = .95f;

    // The torch leaves its cone and there are posts and beams before it. Without a little light on him alone nothing would
    // be left of his head but the eyes.
    Light glimmer;
    void Glimmer(Vector3 from, float exposure, float size, float strength)
    {
        model.Dim(exposure);
        if (!glimmer)
        {
            glimmer = new GameObject("Orphans glimmer") { layer = 2 }.AddComponent<Light>();
            glimmer.type = LightType.Point;
            glimmer.range = 16;
            glimmer.color = new Color(1, .86f, .72f);
            glimmer.cullingMask = 1 << 2;
            glimmer.shadows = LightShadows.None;
            glimmer.renderMode = LightRenderMode.ForcePixel;
        }
        from.y += .5f;
        glimmer.transform.position = from;
        float far = Vector3.Distance(from, figure.position + Vector3.up * (3.6f * size)) / glimmer.range;
        glimmer.intensity = Mathf.Min(strength / Mathf.Max(exposure, .05f) * (1 + 25 * far * far), 4);
    }

    static System.Numerics.Vector3 To(Vector3 v) => new(v.x, v.y, v.z);
    static Vector3 To(System.Numerics.Vector3 v) => new(v.X, v.Y, v.Z);

    // On whatever floor is under him: steps, boards, stones.
    static Vector3 Feet(Vector3 at)
    {
        // The boards upstairs are on a layer of their own. Without it he stands in the floor up to his knees.
        if (Physics.Raycast(at + Vector3.up * 1.1f, Vector3.down, out var ground, 2.2f, 1 | 1 << 17, QueryTriggerInteraction.Ignore)) at.y = ground.point.y;
        return at;
    }

    // Above the guillotine is nothing but the night. The game's camera gets used to the dark, and whoever bends down there
    // turns as white as chalk. Here it is not allowed to go that far.
    UnityEngine.PostProcessing.PostProcessingBehaviour eyes;
    UnityEngine.PostProcessing.PostProcessingProfile given, own;
    void Night()
    {
        eyes = seen ? seen.GetComponent<UnityEngine.PostProcessing.PostProcessingBehaviour>() : null;
        given = eyes ? eyes.profile : null;
        if (!given) return;
        own = U.Instantiate(given);
        var how = own.eyeAdaptation.settings;
        how.minLuminance = Mathf.Max(how.minLuminance, -3.6f);
        own.eyeAdaptation.settings = how;
        eyes.profile = own;
    }

    void Day()
    {
        if (eyes && own && eyes.profile == own) eyes.profile = given;
        if (own) U.Destroy(own);
        eyes = null;
        given = own = null;
    }

    Renderer[] unseen = Array.Empty<Renderer>();
    void Alone(bool on)
    {
        if (on && unseen.Length == 0)
        {
            var brain = U.FindObjectsOfType<EnemyAIGranny>(true).FirstOrDefault();
            if (brain && brain.animationHolder) unseen = brain.animationHolder.GetComponentsInChildren<Renderer>(true).Where(r => !r.forceRenderingOff).ToArray();
        }
        foreach (var r in unseen) if (r) r.forceRenderingOff = on;
        if (!on) unseen = Array.Empty<Renderer>();
    }

    // The camera and she are given back as the game has them.
    void Untouched()
    {
        Alone(false);
        Day();
        if (glimmer) U.Destroy(glimmer.gameObject);
        glimmer = null;
        granny?.Restore();
        granny = null;
        if (seen)
        {
            seen.fieldOfView = field;
            if (turned && seen.transform.localRotation == turnAfter) seen.transform.localRotation = turnBefore;
        }
        turned = false;
        seen = null;
        acting = null;
        play = null;
    }

    // The camera of an ending, wherever it hangs in it.
    Camera watching;
    Camera Watching(GameObject ending)
    {
        if (watching && watching.isActiveAndEnabled) return watching;
        watching = null;
        if (ending) watching = ending.GetComponentsInChildren<Camera>(false).FirstOrDefault(c => c.isActiveAndEnabled);
        // Some of these cameras leave out the layer the players and he are on.
        if (watching) watching.cullingMask |= 1 << 2;
        return watching;
    }

    void Place(Spot at, Transform viewer)
    {
        if (floor) return;
        if (porch)
        {
            var hers = porch.GetComponentsInChildren<SkinnedMeshRenderer>(false).FirstOrDefault(r => r.name == "Granny");
            if (!hers || !viewer) return;
            // She stands in the door and is smaller in this scene. He stands beside it.
            float size = Mathf.Clamp(hers.bounds.size.y / 4.84f, .2f, .6f);
            var away = viewer.position - hers.bounds.center;
            away.y = 0;
            away.Normalize();
            var across = Vector3.Cross(Vector3.up, away);
            figure.localScale = Vector3.one * size;
            figure.position = new Vector3(hers.bounds.center.x, hers.bounds.min.y, hers.bounds.center.z) + across * (2.1f * size) + away * size;
            figure.rotation = Quaternion.LookRotation(away);
            floor = true;
            return;
        }
        if (!viewer) return;
        var stands = at.Floor;
        // The boards upstairs are on a layer of their own. Without it he stands in the floor up to his knees.
        if (Physics.Raycast(stands + Vector3.up * 1.5f, Vector3.down, out var ground, 4, 1 | 1 << 17, QueryTriggerInteraction.Ignore)) stands.y = ground.point.y;
        stands = Level(Roomy(stands, at.Size), at.Size, viewer.position);
        var facing = viewer.position - stands;
        facing.y = 0;
        // The tunnel is too low for him.
        figure.localScale = Vector3.one * at.Size;
        figure.SetPositionAndRotation(stands, Quaternion.LookRotation(facing));
        floor = true;
    }

    // A step away from walls, shelves and furniture, so that his arms and the rifle go into none of them.
    static Vector3 Roomy(Vector3 at, float size)
    {
        const float thick = .12f;
        float room = 1.35f * size;
        for (int step = 0; step < 5; step++)
        {
            var away = Vector3.zero;
            for (int i = 0; i < 16; i++)
            {
                var way = Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward;
                float near = room;
                for (float high = .9f; high < 3.6f; high += .45f)
                    if (Physics.SphereCast(at + Vector3.up * (high * size), thick, way, out var wall, room - thick, 1 | 1 << 17, QueryTriggerInteraction.Ignore))
                        near = Mathf.Min(near, wall.distance + thick);
                away -= way * (room - near);
            }
            if (away.sqrMagnitude < .001f) break;
            at += Vector3.ClampMagnitude(away * .35f, .5f);
        }
        return at;
    }

    // Bricks and boards lie about where the car went through the wall. The nearest place where both of his feet are on
    // the bare floor, with as much room as before and in sight of the camera.
    static Vector3 Level(Vector3 at, float size, Vector3 viewer)
    {
        const int solid = 1 | 1 << 17;
        for (int ring = 0; ring < 7; ring++)
            for (int i = 0; i < (ring == 0 ? 1 : 16); i++)
            {
                var spot = at + Quaternion.Euler(0, i * 22.5f, 0) * Vector3.forward * (ring * .3f);
                if (Bare(spot) && (ring == 0 || !Physics.CheckCapsule(spot + Vector3.up * (1.6f * size), spot + Vector3.up * (3.1f * size), .85f * size, solid, QueryTriggerInteraction.Ignore) &&
                    !Physics.Linecast(viewer, spot + Vector3.up * (2.8f * size), solid, QueryTriggerInteraction.Ignore))) return spot;
            }
        return at;

        bool Bare(Vector3 spot)
        {
            for (int i = 0; i < 17; i++)
            {
                var foot = i == 0 ? spot : spot + Quaternion.Euler(0, i * 45, 0) * Vector3.forward * ((i > 8 ? .35f : .7f) * size);
                if (!Physics.Raycast(foot + Vector3.up * 1.2f, Vector3.down, out var under, 1.6f, solid, QueryTriggerInteraction.Ignore) || Mathf.Abs(under.point.y - at.y) > .07f) return false;
            }
            return true;
        }
    }

    // ---- Beside the last words ----

    // Everything is black but the words. They come out of the dark on both sides of them.
    void Stage(GameObject text)
    {
        Untouched();
        black = true;
        shown = 0;
        since = yaw = pitch = 0;
        words = text.GetComponent<Graphic>();
        copy = Copy();
        granny = copy ? GrannyFigure.Of(copy.transform) : null;
        if (granny != null) hers = new EndingBooth(beside, false);
        else if (copy) { U.Destroy(copy); copy = null; }
        duet = new EndingDuet(new System.Random(), dead && text == dead.gameOverText, him, granny != null && granny.Armed, GrandpaPack.Shades().Shape);
        if (model != null) Enter();
    }

    void Enter()
    {
        his = new EndingBooth(stand, true);
        model.Dim(1);
        model.Bear(default);
        model.Squat(0);
        figure.localScale = Vector3.one;
        figure.SetPositionAndRotation(stand, Quaternion.Euler(0, 12, 0));
    }

    // Her own figure of this round, with everything she wears in it, and none of what makes her walk about.
    GameObject Copy()
    {
        var brain = U.FindObjectsOfType<EnemyAIGranny>(true).FirstOrDefault();
        if (!brain || !brain.animationHolder) return null;
        var holder = new GameObject("OrphansEnding Granny") { layer = 2 };
        holder.SetActive(false);
        var twin = U.Instantiate(brain.animationHolder, holder.transform);
        foreach (var joint in twin.GetComponentsInChildren<Joint>(true)) U.DestroyImmediate(joint);
        foreach (var part in twin.GetComponentsInChildren<Component>(true))
            if (part && part.TryCast<Transform>() == null && part.TryCast<Renderer>() == null && part.TryCast<Animation>() == null && part.TryCast<MeshFilter>() == null)
                U.DestroyImmediate(part);
        foreach (var t in twin.GetComponentsInChildren<Transform>(true)) { t.gameObject.layer = 2; t.gameObject.tag = "Untagged"; }
        foreach (var skin in twin.GetComponentsInChildren<Renderer>(true)) skin.forceRenderingOff = false;
        twin.transform.localPosition = Vector3.zero;
        twin.transform.localRotation = Quaternion.identity;
        if (!twin.activeSelf) twin.SetActive(true);
        holder.transform.SetPositionAndRotation(beside, Quaternion.Euler(0, -12, 0));
        var moves = twin.GetComponent<Animation>();
        if (moves)
        {
            moves.playAutomatically = false;
            moves.cullingType = AnimationCullingType.AlwaysAnimate;
        }
        holder.SetActive(true);
        if (moves && moves.GetClip("idle"))
        {
            moves.Stop();
            moves["idle"].wrapMode = WrapMode.Loop;
            moves["idle"].speed = 1;
            moves.Play("idle");
        }
        return holder;
    }

    int shown;
    void Beside(float dt)
    {
        shown++;
        var line = duet.Step(dt);
        float light = Mathf.SmoothStep(0, 1, since / Dark);
        if (model != null)
        {
            // There is nothing at all around him.
            model.Narrow(true);
            Looks(his.Eye.position, duet.HisSide, duet.HisDown, duet.Chore, duet.Age, dt);
            model.Perform(GrandpaMotion.Roam, duet.Age, yaw, pitch, dt, duet.Chore, duet.Worn, line);
            his.Shoot(light);
        }
        if (granny == null) return;
        var pose = granny.Pose;
        granny.Restore();
        (pose.Side, pose.Down) = granny.To(hers.Eye.position);
        pose.Side += duet.HerSide;
        pose.Looks = Mathf.Clamp01(since / .3f);
        (pose.Chore, pose.Age) = (duet.Sign, duet.SignAge);
        granny.Apply(dt);
        hers.Shoot(light);
    }

    // At both sides of the words, as high as the screen.
    public void Draw()
    {
        // The black itself comes a moment after the words.
        if (failed || !black || !words || shown < 3) return;
        // They come out of the dark by the light of their lamps and only leave together with the words.
        float seen = since < Dark ? 1 : words.isActiveAndEnabled ? words.canvasRenderer.GetAlpha() * words.color.a : 0;
        float free = Middle();
        his?.Draw(seen, free);
        hers?.Draw(seen, free);
    }

    // How much of the width of the screen the words need, from the middle to one side. In English they are longer.
    float Middle()
    {
        // The English ones are a picture, the others are written.
        var box = words.rectTransform;
        float wide = box.rect.width, half = 0;
        var text = words.TryCast<Text>();
        if (text) wide = text.horizontalOverflow == HorizontalWrapMode.Wrap ? Mathf.Min(wide, text.preferredWidth) : text.preferredWidth;
        var canvas = words.canvas ? words.canvas.rootCanvas : null;
        var through = canvas && canvas.renderMode != RenderMode.ScreenSpaceOverlay ? canvas.worldCamera : null;
        foreach (int end in new[] { -1, 1 })
        {
            var at = RectTransformUtility.WorldToScreenPoint(through, box.TransformPoint(new Vector3(box.rect.center.x + end * wide / 2, box.rect.center.y, 0)));
            half = Mathf.Max(half, Mathf.Abs(at.x / Mathf.Max(1, Screen.width) - .5f));
        }
        return Mathf.Clamp(half + .01f, .1f, .17f);
    }

    void Clear(bool all = true)
    {
        Untouched();
        model?.Dispose();
        model = null;
        figure = null;
        show = null;
        duet = null;
        watching = null;
        black = false;
        words = null;
        if (hidden) Grandpa.Current?.Unseen(false);
        hidden = false;
        his?.Dispose();
        hers?.Dispose();
        his = hers = null;
        if (copy) U.Destroy(copy);
        copy = null;
        if (!all) return;
        BenOEModel.Offstage = Began = spoken = told = false;
        quiet = running = 0;
        spots = Array.Empty<Spot>();
        porch = null;
        dead = null;
        tunnel = null;
    }

    public void Dispose() => Clear();
}

// A place in the dark with two lamps and a camera, whose picture is laid beside the words.
internal sealed class EndingBooth : IDisposable
{
    readonly bool right;
    readonly GameObject set;
    readonly Camera eye;
    readonly Light[] lamps;
    readonly Light face;
    RenderTexture picture;
    public Transform Eye => eye.transform;

    public EndingBooth(Vector3 at, bool right)
    {
        this.right = right;
        set = new GameObject("OrphansEnding") { layer = 2 };
        set.transform.position = at;
        eye = new GameObject("Eye") { layer = 2 }.AddComponent<Camera>();
        eye.transform.SetParent(set.transform, false);
        // She has the wider gestures, and all of them towards the words.
        eye.transform.localPosition = new Vector3(right ? 0 : -.38f, 3.5f, 7.4f);
        eye.transform.localRotation = Quaternion.Euler(1.5f, 180, 0);
        eye.enabled = false;
        eye.cullingMask = 1 << 2;
        eye.clearFlags = CameraClearFlags.SolidColor;
        eye.backgroundColor = Color.black;
        eye.fieldOfView = 36;
        eye.nearClipPlane = .1f;
        eye.farClipPlane = 20;
        eye.allowHDR = false;
        // The warm light comes from where the words are, the red one from behind.
        float side = right ? 1 : -1;
        lamps = new[] { Lamp(new Vector3(2.4f * side, 5.6f, 4.2f), new Color(1, .82f, .58f)), Lamp(new Vector3(-2.6f * side, 3.6f, -2.2f), new Color(.8f, .2f, .12f)) };
        if (right) return;
        // Her skin is much darker than his. One more for her face and her hands.
        face = Lamp(new Vector3(.5f, 4.6f, 6.6f), new Color(1, .88f, .74f));
        face.type = LightType.Spot;
        face.spotAngle = 52;
        face.range = 16;
        face.transform.LookAt(at + new Vector3(-.3f, 4.3f, 0));
    }

    Light Lamp(Vector3 at, Color color)
    {
        var lamp = new GameObject("Lamp") { layer = 2 }.AddComponent<Light>();
        lamp.transform.SetParent(set.transform, false);
        lamp.transform.localPosition = at;
        lamp.type = LightType.Point;
        lamp.range = 14;
        lamp.color = color;
        lamp.intensity = 0;
        lamp.cullingMask = 1 << 2;
        lamp.shadows = LightShadows.None;
        // However few of them the player's own settings allow.
        lamp.renderMode = LightRenderMode.ForcePixel;
        return lamp;
    }

    public void Shoot(float light)
    {
        lamps[0].intensity = (right ? 2.6f : 3) * light;
        lamps[1].intensity = 2.4f * light;
        if (face) face.intensity = 3.2f * light;
        int high = Mathf.Clamp(Screen.height, 240, 1080), wide = high * 7 / 10;
        if (!picture || !picture.IsCreated() || picture.height != high)
        {
            Release();
            picture = new RenderTexture(wide, high, 24, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = "OrphansEnding" };
        }
        eye.targetTexture = picture;
        eye.aspect = (float)wide / high;
        bool fog = RenderSettings.fog;
        var around = RenderSettings.ambientLight;
        RenderSettings.fog = false;
        RenderSettings.ambientLight = Color.black;
        try { eye.Render(); }
        finally
        {
            RenderSettings.fog = fog;
            RenderSettings.ambientLight = around;
            eye.targetTexture = null;
        }
    }

    // free: what is left to the words, from the middle of the screen, as a part of its width.
    public void Draw(float seen, float free)
    {
        if (!picture) return;
        // Black pixels would cover the words, so neither of them comes nearer to the middle than this. On a screen that is
        // less wide they are smaller, or their arms would be cut off.
        float shape = (float)picture.width / picture.height, wide = Mathf.Min(Screen.height * shape, Screen.width * (.5f - free)), high = wide / shape;
        float left = Mathf.Max(Screen.width * (.5f + free), Screen.width * .8f - wide / 2);
        if (!right) left = Screen.width - left - wide;
        UI.Picture(new Box(left, Screen.height - high, wide, high), picture, new Color(seen, seen, seen, 1));
    }

    void Release()
    {
        if (!picture) return;
        picture.Release();
        U.Destroy(picture);
        picture = null;
    }

    public void Dispose()
    {
        Release();
        if (set) U.Destroy(set);
    }
}
