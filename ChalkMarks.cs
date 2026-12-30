using System;
using UnityEngine;
using UnityEngine.UI;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class Game
{
    sealed class Mark
    {
        public readonly GameObject Root;
        public readonly RawImage Image;
        public readonly float Start;

        public Mark(Texture2D texture,Vector3 point,Quaternion rotation,float width)
        {
            Start = Now;
            Root = new GameObject("OrphansChalk");
            var rect = Root.AddComponent<RectTransform>();
            var canvas = Root.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            rect.SetPositionAndRotation(point,rotation);
            rect.sizeDelta = new(width,width);
            var paper = new GameObject("Chalk");
            var area = paper.AddComponent<RectTransform>();
            area.SetParent(rect,false);
            area.sizeDelta = rect.sizeDelta;
            paper.AddComponent<CanvasRenderer>();
            Image = paper.AddComponent<RawImage>();
            Image.raycastTarget = false;
            Image.texture = texture;
        }
        public void Destroy()
        {
            if (Root) { Root.SetActive(false); U.Destroy(Root); }
        }
    }

    readonly Mark[] points = new Mark[Frame.MaxPlayers], bodiesOnFloor = new Mark[Frame.MaxPlayers];
    readonly Texture2D[] outlines = new Texture2D[Frame.MaxPlayers];
    Texture2D cross;
    readonly Gestures.Cooldown gestures = new();
    float signalUntil;
    int signal, sequence;
    Pose GestureInput(Pose p)
    {
        if (observing || !CanChat || typing || p.Hidden || !Application.isFocused || !room.State.Alive(room.Slot))
        {
            signal = 0;
            return p;
        }
        int code = Input.GetKeyDown(UI.Wave.Value) ? Gestures.Wave :
            Input.GetKeyDown(UI.Come.Value) ? Gestures.Come :
            Input.GetKeyDown(UI.Hush.Value) ? Gestures.Hush :
            Input.GetKeyDown(UI.Point.Value) ? Gestures.Point : 0;
        float now = Now;
        if (gestures.Start(room.Slot,code,now))
        {
            signal = code;
            sequence = (sequence+1)&3;
            signalUntil = now+.55f;
            if (code==Gestures.Point) PointAt(p);
        }
        if (now >= signalUntil) signal = 0;
        return p with { Prompt=Gestures.Encode(p.Prompt,signal,sequence) };
    }

    void ReceiveGesture(int slot,Pose p,Actor a)
    {
        var (code,seq) = Gestures.Decode(p.Prompt);
        if (p.Hidden || (p.LightFlags & Reacting)!=0)
        {
            a.Gesture = a.Token = 0;
            return;
        }
        int token = code | seq<<3;
        // Point arrives with its surface, even if the pose has already changed.
        if (code!=Gestures.Point && a.Token!=token && gestures.Start(slot,code,Now))
        {
            a.Gesture = code;
            a.Start = Now;
        }
        a.Token = token;
    }

    static Quaternion OnSurface(Vector3 normal) =>
        Quaternion.LookRotation(-normal,Mathf.Abs(normal.y)>.95f ? Vector3.forward : Vector3.up);

    void PointAt(Pose p)
    {
        Pose data = default;
        if (Surface(EyePoint(p),EyeDirection(p)*Vector3.forward,30,-2,out var hit))
            data = new Pose(hit.point.x,hit.point.y,hit.point.z,0,0)
                { ViewX=hit.normal.x, ViewY=hit.normal.y, ViewZ=hit.normal.z };
        var change = Gestures.Chalk(day,room.Slot,data);
        if (!Gestures.ReadChalk(room.State,room.Slot,change,out int slot)) return;
        ShowPoint(slot,data);
        room.Send(change);
    }

    bool ReceivePoint(int source,Change change)
    {
        var f = room.State;
        if (!Gestures.ReadChalk(f,source,change,out int slot) || slot==room.Slot) return false;
        var p = f.Players[slot];
        if (room.Host && (!p.Ready || p.Hidden || (p.LightFlags & Reacting)!=0 ||
            change.Data!=default && Vector3.Distance(EyePoint(p),Vec(change.Data))>33)) return false;
        if (!gestures.Start(slot,Gestures.Point,Now)) return false;
        actors[slot].Gesture = Gestures.Point;
        actors[slot].Start = Now;
        ShowPoint(slot,change.Data);
        return true;
    }

    void ShowPoint(int slot,Pose hit)
    {
        ClearPoint(slot);
        if (hit==default) return;
        var normal = new Vector3(hit.ViewX,hit.ViewY,hit.ViewZ);
        if (!cross) cross = Powder(default,1);
        points[slot] = new Mark(cross,Vec(hit)+normal*.012f,OnSurface(normal),.86f);
    }

    void Outline(int slot)
    {
        var fall = falls[slot];
        if (fall==null || !float.IsFinite(fall.Still) || bodiesOnFloor[slot]!=null) return;
        var hip = fall.Points[1];
        if (!Ground(hip+Vector3.up*.5f,4,out var ground)) return;
        var rotation = OnSurface(ground.normal);
        var inverse = Quaternion.Inverse(rotation);
        Span<Vector2> joints = stackalloc Vector2[fall.Points.Length];
        var min = Vector2.zero;
        var max = Vector2.zero;
        for (int i=0;i<joints.Length;i++)
        {
            var local = inverse*(fall.Points[i]-ground.point);
            joints[i] = new(local.x,local.y);
            min = Vector2.Min(min,joints[i]);
            max = Vector2.Max(max,joints[i]);
        }
        var mid = (min+max)*.5f;
        float size = Mathf.Max(max.x-min.x,max.y-min.y)+1;
        for (int i=0;i<joints.Length;i++) joints[i] -= mid;
        var center = ground.point+rotation*new Vector3(mid.x,mid.y,0)+ground.normal*.014f;
        outlines[slot] = Powder(joints,size);
        bodiesOnFloor[slot] = new Mark(outlines[slot],center,rotation,size);
    }

    static float Capsule(float x,float y,Vector2 a,Vector2 b,float radius)
    {
        float dx=b.x-a.x, dy=b.y-a.y;
        x-=a.x; y-=a.y;
        float t = Math.Clamp((x*dx+y*dy)/Math.Max(.00001f,dx*dx+dy*dy),0,1);
        x-=dx*t; y-=dy*t;
        return MathF.Sqrt(x*x+y*y)-radius;
    }

    static Texture2D Powder(ReadOnlySpan<Vector2> joints,float size)
    {
        bool ring = joints.IsEmpty;
        int n = ring ? 128 : 256;
        var data = new Il2CppStructArray<Color32>(n*n);
        var pixels = data.AsSpan();
        var rng = new System.Random(7983);
        Vector2 shoulder = ring ? default : Vector2.Lerp(joints[1],joints[0],.64f);
        float width = ring ? .018f : Math.Max(.024f,size/n*1.4f);
        for (int row=0;row<n;row++)
        for (int col=0;col<n;col++)
        {
            float x = (col+.5f-n*.5f)*size/n, y = (row+.5f-n*.5f)*size/n;
            float d;
            if (ring)
            {
                float r = MathF.Sqrt(x*x+y*y);
                d = MathF.Abs(r-.417f);
                if (r < .33f) d = Math.Min(d,MathF.Abs(MathF.Abs(x)-MathF.Abs(y))*.6f);
            }
            else
            {
                d = Math.Min(Capsule(x,y,joints[0],joints[0],.34f),Capsule(x,y,joints[1],shoulder,.4f));
                d = Math.Min(d,Capsule(x,y,shoulder,joints[0],.17f));
                for (int i=2;i<6;i++)
                {
                    // Through the elbow or knee to the hand or foot.
                    float thick = i<4 ? .19f : .23f;
                    d = Math.Min(d,Capsule(x,y,i<4 ? shoulder : joints[1],joints[i+4],thick));
                    d = Math.Min(d,Capsule(x,y,joints[i+4],joints[i],thick-.02f));
                }
                d = MathF.Abs(d);
            }
            byte alpha = d<width*(.68f+rng.Next(75)*.01f) && rng.Next(10)!=0 ? (byte)rng.Next(130,256) : (byte)0;
            pixels[row*n+col] = new Color32(255,249,228,alpha);
        }
        var texture = new Texture2D(n,n,TextureFormat.RGBA32,true);
        texture.SetPixels32(data);
        texture.Apply(true,true);
        return texture;
    }

    void UpdateMarks(float now)
    {
        for (int i=0;i<points.Length;i++)
        {
            var m = points[i];
            if (m==null) continue;
            float remaining = m.Start+7-now;
            if (remaining<=0 || !m.Root) ClearPoint(i);
            else m.Image.color = new Color(1,1,1,Mathf.Clamp01(remaining/1.5f));
        }
    }

    void ClearPoint(int slot)
    {
        points[slot]?.Destroy();
        points[slot] = null;
    }
    void ClearOutline(int slot)
    {
        bodiesOnFloor[slot]?.Destroy();
        bodiesOnFloor[slot] = null;
        if (outlines[slot]) U.Destroy(outlines[slot]);
        outlines[slot] = null;
    }
    internal void ClearMarks()
    {
        for (int i=0;i<points.Length;i++)
        {
            ClearPoint(i);
            ClearOutline(i);
        }
        if (cross) U.Destroy(cross);
        cross = null;
        gestures.Clear();
        signal = 0;
    }

    static readonly string[] tally = { "", "|", "||", "|||", "||||", "⁙", "⁙ |" };
    void DrawBoard(Frame f)
    {
        var camera = CurrentView();
        for (int i=0;i<points.Length;i++)
        {
            var m = points[i];
            if (m==null || !m.Root || !f.Has(i)) continue;
            var p = camera.WorldToScreenPoint(m.Root.transform.position);
            if (p.z<=0 || p.x<0 || p.x>Screen.width) continue;
            var color = UI.gold;
            color.a = m.Image.color.a;
            UI.Label(p.x-72,Screen.height-p.y+14,144,20,room.Name(i),color,true);
        }
        if (!observing && (reaction!=Hit.None || !Input.GetKey(KeyCode.Tab))) return;
        float h = Screen.height*(observing ? .029f : .043f);
        float x = Screen.width*.035f, y = Screen.height*.065f;
        UI.Label(x,y,h*3,h,UI.Tr("Day","Gün"),UI.gold);
        UI.Label(x+h*3,y,h*4,h,tally[Math.Clamp((int)f.Day,1,6)],UI.gold);
        for (int i=0;i<Frame.MaxPlayers;i++)
        {
            if (!f.Has(i)) continue;
            y += h*1.12f;
            string name = room.Name(i);
            UI.Label(x,y,h*7,h,name,actors[i].Speaking>Now ? UI.gold : Color.white);
            if ((f.Out & (1<<i))!=0) UI.Strike(x,y+h*.5f,h*7,h,name);
            if ((f.Escaped & (1<<i))!=0) UI.Label(x+h*7.4f,y,h*4,h,UI.Tr("escaped","kaçtı"),UI.gold);
        }
    }
}
