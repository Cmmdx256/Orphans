using System;
using System.IO;
using UnityEngine;
using UnityEngine.Bindings;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed class BenOEModel : IDisposable
{
    static readonly Color32[] palette = {
        new(9,8,16,255),new(22,19,30,255),new(255,247,255,255),new(114,58,36,255),
        new(198,133,97,255),new(32,27,40,255),new(236,209,165,255),
        new(138,19,34,255)
    };
    readonly GameObject root = new("ben OE") { layer = 2 };
    readonly Material[] materials = new Material[palette.Length];
    readonly Transform head, hand, left, right, leftEye, rightEye, jaw, hair;
    readonly AudioSource speaker;
    readonly AudioClip voice;
    readonly Mesh[] meshes;
    readonly System.Collections.Generic.List<Renderer> skins = new();
    // While an ending plays he goes on living in the house, but must not walk through the picture.
    internal static bool Offstage;
    bool unseen;
    float gait, stride;
    // Face and hair are local decoration. None of it is sent or read back.
    readonly System.Random rng = new();
    float[] loudness = Array.Empty<float>();
    float hot;
    Quaternion heading = Quaternion.identity;
    float anger, mouth, blink, nextBlink = 2, lastYaw;
    Vector2 hairLean, hairSpeed;

    public BenOEModel()
    {
        root.SetActive(false);
        Transform Joint(string name,Vector3 pivot,Transform parent = null)
        {
            var t = new GameObject(name) { layer = 2 }.transform;
            t.SetParent(parent ? parent : root.transform,false);
            t.localPosition = parent ? pivot-parent.localPosition : pivot;
            return t;
        }
        head = Joint("Grin",new Vector3(0,1.53f,0));
        hand = Joint("Hammer",new Vector3(.272f,.82f,0));
        left = Joint("Left boot",new Vector3(.21f,.39f,0));
        right = Joint("Right boot",new Vector3(-.21f,.39f,0));
        leftEye = Joint("Left eye",new Vector3(.22f,1.6f,0),head);
        rightEye = Joint("Right eye",new Vector3(-.22f,1.6f,0),head);
        jaw = Joint("Jaw",new Vector3(0,1.412f,0),head);
        hair = Joint("Hair",new Vector3(0,1.53f,0),head);
        var parts = Game.LoadModel("BenOE",0x3130454f);
        meshes = new Mesh[parts.Length];
        var standard = Shader.Find("Standard");
        for (int i=0;i<parts.Length;i++)
        {
            var (joint,dye,mesh) = parts[i];
            meshes[i] = mesh;
            if (!materials[dye])
            {
                var m = standard ? new Material(standard) :
                    new Material(Resources.GetBuiltinResource<Material>("Default-Material.mat"));
                m.color = palette[dye];
                if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness",.08f);
                if (m.HasProperty("_EmissionColor"))
                {
                    m.EnableKeyword("_EMISSION");
                    m.SetColor("_EmissionColor",dye==2 ? new Color(4.2f,3.9f,4.5f) : m.color*.08f);
                }
                materials[dye] = m;
            }
            var obj = new GameObject("ben OE") { layer = 2 };
            obj.transform.SetParent(joint switch
                { 1=>head,2=>hand,3=>left,4=>right,5=>leftEye,6=>rightEye,7=>jaw,8=>hair,_=>root.transform },false);
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var skin = obj.AddComponent<MeshRenderer>();
            skin.sharedMaterial = materials[dye];
            skins.Add(skin);
        }
        speaker = head.gameObject.AddComponent<AudioSource>();
        speaker.playOnAwake = false;
        speaker.spatialBlend = 1;
        speaker.dopplerLevel = 0;
        speaker.minDistance = 6;
        speaker.maxDistance = 45;
        speaker.rolloffMode = AudioRolloffMode.Linear;
        voice = LoadRecording();
        if (voice) speaker.clip = voice;
    }

    // Sixty levels per second, relative to the loudest moment.
    static float[] Measure(float[] samples,int hz)
    {
        int window = Math.Max(1,hz/60);
        var levels = new float[samples.Length/window+1];
        float peak = .001f;
        for (int i=0;i<levels.Length;i++)
        {
            float sum = 0;
            int end = Math.Min(samples.Length,(i+1)*window);
            for (int n=i*window;n<end;n++) sum += samples[n]*samples[n];
            levels[i] = Mathf.Sqrt(sum/window);
            peak = Math.Max(peak,levels[i]);
        }
        for (int i=0;i<levels.Length;i++) levels[i] /= peak;
        return levels;
    }

    AudioClip LoadRecording()
    {
        // Audio is local, never taken from the network. A custom WAV is optional.
        AudioClip clip = null;
        try
        {
            var asm = typeof(BenOEModel).Assembly;
            string file = Path.Combine(Path.GetDirectoryName(asm.Location)!, "BenOE.wav");
            using var stream = File.Exists(file) ? File.OpenRead(file) : asm.GetManifestResourceStream("Orphans.BenOE.wav");
            if (stream == null) return null;
            var (samples,hz) = EncounterAudio.Read(stream);
            loudness = Measure(samples,hz);
            clip = Clip("ben OE",samples,hz);
        }
        catch (Exception e) { Plugin.Output.LogWarning("ben OE audio unavailable. " + e); }
        return clip;
    }

    // The 1.3.5 interop assembly lacks ReadOnlySpan.GetPinnableReference.
    // Supply the same bounded, pinned buffers to Unity's audio bindings.
    internal static unsafe AudioClip Clip(string label,float[] samples,int hz)
    {
        var clip = AudioClip.Construct_Internal();
        if (!clip || clip.m_CachedPtr == IntPtr.Zero) return null;
        fixed (char* chars = label)
        {
            var name = new ManagedSpanWrapper(chars,label.Length);
            AudioClip.CreateUserSound_Injected(clip.m_CachedPtr,ref name,samples.Length,1,hz,false);
        }
        fixed (float* pcm = samples)
        {
            var data = new ManagedSpanWrapper(pcm,samples.Length);
            if (clip.channels==1 && clip.samples==samples.Length &&
                AudioClip.SetData_Injected(clip.m_CachedPtr,ref data,0)) return clip;
        }
        U.Destroy(clip);
        return null;
    }

    public void Shout()
    {
        if (voice && speaker && speaker.isActiveAndEnabled) speaker.Play();
    }

    public void Draw(Pose pose,float dt,bool exact)
    {
        Vector3 point = new(pose.X,pose.Y,pose.Z);
        Quaternion facing = Quaternion.Euler(0,pose.Yaw,0);
        var state = (BenMotion)pose.LightFlags;
        float age = pose.Prompt*.001f;
        float speed = pose.LampPower/32f;
        // Running somebody down he leans into it, takes longer steps and has the hammer up already.
        hot = Mathf.MoveTowards(hot,state==BenMotion.Pursue || state==BenMotion.Windup && speed>3 ? 1 : 0,dt*4);
        stride += speed*dt*Mathf.Lerp(4.6f,3,hot);
        gait = Mathf.MoveTowards(gait,Mathf.Clamp01(speed*.46f),dt*10);
        float step = Mathf.Sin(stride)*gait;
        // Anticipation, overhead lift and a quick downswing. At contact the
        // head of the hammer is in front of the hand, level with the item.
        float wind = state==BenMotion.Windup ? Mathf.Clamp01(age/BenOE.Windup) : 0;
        float lift = Mathf.SmoothStep(0,1,wind/.62f);
        float strike = Mathf.SmoothStep(0,1,(wind-.62f)/.38f);
        float raise = lift*(1-strike);
        float swing = state==BenMotion.Recover ? 1-Mathf.SmoothStep(0,1,age/.42f) : strike;
        float follow = state==BenMotion.Recover ? Mathf.Sin(Mathf.Min(1,age/.26f)*Mathf.PI) : 0;
        float bob = .012f+.065f*Mathf.Abs(step);
        point += Vector3.up*bob + facing*Vector3.forward*(.43f*swing);
        var t = root.transform;
        if (!exact && root.activeSelf && (t.position-point).sqrMagnitude < 16)
        {
            float k=1-Mathf.Exp(-23*dt);
            point=Vector3.Lerp(t.position,point,k);
            facing=Quaternion.Slerp(heading,facing,k);
        }
        heading = facing;
        t.SetPositionAndRotation(point,facing);
        t.rotation *= Quaternion.Euler(13*hot*(1-swing),0,4*hot*step);
        float kick = Mathf.Lerp(31,54,hot);
        left.localRotation = Quaternion.Euler(kick*step,0,0);
        right.localRotation = Quaternion.Euler(-kick*step,0,0);
        head.localRotation = Quaternion.Euler(-13+8*swing-12*hot*(1-swing),4*Mathf.Sin(Time.time*2),5*step-14*raise);
        float rest = Mathf.Lerp(25-12*step,-58-9*step,hot);
        hand.localRotation = Quaternion.Euler(rest*(1-raise-swing)-89*raise+12*follow,
            -19*swing+18*raise, -14*raise+6*follow);
        DrawFace(state,raise,speed,dt,t.eulerAngles.y);
        if (unseen != Offstage)
        {
            unseen = Offstage;
            foreach (var skin in skins) if (skin) skin.forceRenderingOff = unseen;
        }
        if (!root.activeSelf) root.SetActive(true);
    }

    void DrawFace(BenMotion state,float raise,float speed,float dt,float yaw)
    {
        float voiceLevel = 0;
        if (voice && speaker && speaker.isPlaying && loudness.Length>0)
            voiceLevel = loudness[Math.Clamp((int)(speaker.time*60),0,loudness.Length-1)];
        anger = Mathf.MoveTowards(anger,state is BenMotion.Windup or BenMotion.Pursue ? 1 : 0,dt*3.5f);
        float open = Mathf.Max(voiceLevel,.34f*raise);
        mouth = Mathf.MoveTowards(mouth,open,dt*11);
        jaw.localScale = new Vector3(1-.06f*mouth,1+.95f*mouth,1);

        float wide = Mathf.Max(raise,Mathf.Clamp01(voiceLevel*1.6f));
        nextBlink -= dt;
        if (nextBlink<=0 && wide<.1f)
        {
            blink = .16f;
            nextBlink = 1.8f+(float)rng.NextDouble()*4.4f;
        }
        blink = Mathf.Max(0,blink-dt);
        float lids = 1-.94f*Mathf.Sin(Mathf.Clamp01(blink/.16f)*Mathf.PI);
        float height = Mathf.Lerp(Mathf.Lerp(.9f,.7f,anger),1.18f,wide)*lids;
        float width = 1+.08f*wide;
        leftEye.localScale = rightEye.localScale = new Vector3(width,height,1);
        float tilt = 16*anger*(1-wide);
        leftEye.localRotation = Quaternion.Euler(0,0,tilt);
        rightEye.localRotation = Quaternion.Euler(0,0,-tilt);

        // A damped spring lets the crown lag behind a turn and settle after it.
        float step = Mathf.Min(dt,.04f);
        if (step<=0) return;
        float turn = Mathf.DeltaAngle(lastYaw,yaw)/dt;
        lastYaw = yaw;
        var rest = new Vector2(-Mathf.Min(9,speed*2.1f),Mathf.Clamp(-turn*.045f,-15,15));
        hairSpeed += ((rest-hairLean)*170-hairSpeed*11)*step;
        hairLean += hairSpeed*step;
        hair.localRotation = Quaternion.Euler(hairLean.x,hairLean.y,0);
        hair.localScale = Vector3.one*(1+.1f*wide+.012f*Mathf.Sin(Time.time*1.9f));
    }

    public void Hide()
    {
        if (speaker) speaker.Stop();
        if (root) root.SetActive(false);
    }
    public void Dispose()
    {
        if (root) U.Destroy(root);
        if (voice) U.Destroy(voice);
        foreach (var mesh in meshes) if (mesh) U.Destroy(mesh);
        foreach (var m in materials) if (m) U.Destroy(m);
    }
}
