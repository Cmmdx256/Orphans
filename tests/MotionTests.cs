using System;
using System.Numerics;
using Orphans;

internal static class MotionTests
{
    static void Check(bool valid,string message)
    {
        if (!valid) throw new Exception(message);
    }
    static void Microphone()
    {
        var guard=new MicGuard();
        Check(guard.Open(10),"A microphone may be tried at once");
        for(float t=10;t<13;t+=.06f) Check(!guard.Silent(t,true),"A working microphone was dropped");
        Check(!guard.Silent(13.5f,false) && !guard.Silent(14,false),"A short gap dropped the microphone");
        Check(guard.Silent(14.7f,false),"An unplugged microphone was kept");
        guard.Fail(14.7f);
        Check(!guard.Open(15) && !guard.Open(17.6f),"A missing microphone was retried every frame");
        Check(guard.Open(17.8f) && !guard.Silent(18.9f,false) && guard.Silent(19.4f,false),
            "The old silence was charged to the new microphone");
        // A long hitch must not count as silence when sound has arrived meanwhile.
        guard=new MicGuard(); guard.Open(0);
        Check(!guard.Silent(9,true) && !guard.Silent(9.1f,false),"A slow frame dropped the microphone");
        Console.WriteLine("PASS microphone loss, retry delay and slow frames");
    }
    // Sender and receiver run on separate clocks, so some frames repeat the previous
    // position while the player is still walking.
    static void RepeatedFrames()
    {
        var track = new MotionTrack();
        const float dt=1f/60;
        float previous=0;
        double error=0;
        int n=0;
        for(int frame=0, published=-1;frame<1200;frame++)
        {
            double now=frame/60.0;
            int tick=(int)(now/.050);
            if(tick!=published)
            {
                published=tick;
                track.Push(now,(int)(tick*.050/.063)*.063f*3,0,0,0,0);
            }
            track.Sample(now,out var p);
            if(frame>120) { error+=Math.Pow((p.X-previous)/dt-3,2); n++; }
            previous=p.X;
        }
        double rms=Math.Sqrt(error/n);
        Check(rms<.45,$"Repeated frames make a walk stutter, speed RMS {rms:F3}");
        Console.WriteLine($"PASS repeated frames, speed RMS {rms:F3}");
        // Stopping must not slide past the spot or snap back to it.
        track.Reset();
        float furthest=0, back=0;
        previous=0;
        for(int frame=0, published=-1;frame<300;frame++)
        {
            double now=frame/60.0;
            int tick=(int)(now/.050);
            if(tick!=published)
            {
                published=tick;
                track.Push(now,Math.Min((int)(tick*.050/.063)*.063f*3,6.048f),0,0,0,0);
            }
            track.Sample(now,out var p);
            furthest=Math.Max(furthest,p.X);
            back=Math.Max(back,previous-p.X);
            previous=p.X;
        }
        Check(furthest-6.048f<.03f && back<.01f && Near(previous,6.048f),$"Stop slides {furthest-6.048f:F3} and snaps back {back:F3}");
        Console.WriteLine($"PASS stop, overshoot {furthest-6.048f:F3}");
    }
    static bool Near(float a,float b) => Math.Abs(a-b)<.001f;
    static Pose Wire(Pose pose)
    {
        using var stream=new System.IO.MemoryStream();
        pose.Write(new System.IO.BinaryWriter(stream));
        stream.Position=0;
        return Pose.Read(new System.IO.BinaryReader(stream));
    }
    static float Angle(Quaternion a,Quaternion b) => 2*MathF.Acos(Math.Min(1,MathF.Abs(Quaternion.Dot(a,b))));
    static Quaternion[] Turned(Random random)
    {
        var turns=new Quaternion[BodyTrack.Joints];
        for(int i=0;i<turns.Length;i++)
            turns[i]=Quaternion.Normalize(new(random.NextSingle()*2-1,random.NextSingle()*2-1,random.NextSingle()*2-1,random.NextSingle()*2-1));
        return turns;
    }
    static bool Deliver(BodyTrack track,Vector3 hip,Quaternion[] turns,float now)
    {
        bool whole=false;
        for(int part=0;part<BodyTrack.Parts;part++) whole=track.Receive(part,Wire(BodyTrack.Pack(part,hip,turns)),now);
        return whole;
    }
    static void FallenBody()
    {
        var random=new Random(51);
        for(int round=0;round<200;round++)
        {
            var turns=Turned(random);
            // Half turns sit on the edge of what a message may hold.
            if(round==0) turns[3]=new(-1,0,0,0);
            if(round==1) turns[3]=new(0,0,-1,0);
            var hip=new Vector3(round-100,round*.5f,3);
            var track=new BodyTrack();
            Check(Deliver(track,hip,turns,1),"A complete body was not accepted");
            track.Advance(1);
            Check(track.Hip==hip,"The body lies somewhere else");
            for(int i=0;i<turns.Length;i++) Check(Angle(track.Turns[i],turns[i])<.002f,"A joint is turned differently on the other side");
        }
        Check(!BodyTrack.Fits(new(161,0,0)) && !BodyTrack.Fits(new(0,float.NaN,0)) && BodyTrack.Fits(new(-160,120,160)),
            "A body outside the house could be sent");

        var a=Turned(random); var b=Turned(random);
        var mixed=new BodyTrack();
        foreach(var (part,turns) in new[]{(0,a),(1,a),(0,b),(2,a),(3,a),(1,b)})
            Check(!mixed.Receive(part,BodyTrack.Pack(part,default,turns),1) && !mixed.Started,"Parts of different samples were joined");
        Check(!mixed.Receive(0,default(Pose) with { ViewX=.9f, ViewY=.9f },1) && !mixed.Receive(1,BodyTrack.Pack(1,default,a),1),
            "An impossible turn was accepted");

        // The next sample continues from what is on screen and arrives before the one after it.
        var fall=new BodyTrack();
        Deliver(fall,Vector3.Zero,a,1);
        Deliver(fall,Vector3.One,b,1.1f);
        fall.Advance(1.1f);
        Check(fall.Hip.Length()<.001f && Angle(fall.Turns[4],a[4])<.002f,"The body jumped to a new sample");
        fall.Advance(1.16f);
        var between=fall.Hip;
        Check(between.X is >.2f and <.8f && MathF.Abs(fall.Turns[4].Length()-1)<.001f,"The body does not move between samples");
        Deliver(fall,Vector3.One*2,a,1.16f);
        fall.Advance(1.16f);
        Check((fall.Hip-between).Length()<.001f,"An early sample made the body jump");
        fall.Advance(3);
        Check((fall.Hip-Vector3.One*2).Length()<.001f && Angle(fall.Turns[4],a[4])<.002f,"The body did not come to rest at its last sample");

        // The figure that was standing there falls over from the pose it had.
        var first=new BodyTrack();
        Deliver(first,Vector3.One,b,5);
        Check(first.Fresh,"The first sample is not marked");
        first.Seed(Vector3.Zero,a,5);
        first.Advance(5);
        Check(!first.Fresh && first.Hip.Length()<.001f && Angle(first.Turns[0],a[0])<.002f,"The standing figure snapped into the fall");
        first.Advance(5.2f);
        Check((first.Hip-Vector3.One).Length()<.001f,"The standing figure never reached the fall");
        // Far apart samples are a correction, not a movement.
        Deliver(first,new(40,0,0),b,5.3f);
        first.Advance(5.3f);
        Check(first.Hip.X>39,"The body slid through the house");
        Console.WriteLine("PASS fallen body keeps every joint, whole samples and a steady fall");
    }
    internal static void Run()
    {
        FallenBody();
        var track = new MotionTrack();
        double next=0, error=0, oldError=0;
        float source=0, previous=0, old=0;
        int packet=0;
        int[] gaps={30,110,45,95,70,105,35,55,85};
        const float dt=1f/120;
        for(int frame=0;frame<2400;frame++)
        {
            double now=frame/120.0;
            if(now>=next)
            {
                source=packet*.21f;
                track.Push(now,source,0,0,0,0);
                next+=gaps[packet++%gaps.Length]*.001;
            }
            Check(track.Sample(now,out var p) && p.X>=previous,$"Backwards jitter {frame}: {previous} -> {p.X}");
            float oldStep=(source-old)*(1-MathF.Exp(-16*dt));
            if(frame>120)
            {
                error+=Math.Pow((p.X-previous)/dt-3,2);
                oldError+=Math.Pow(oldStep/dt-3,2);
            }
            previous=p.X;
            old+=oldStep;
        }
        Check(error<oldError,"Playback speed variance");
        Console.WriteLine($"PASS motion jitter, speed RMS {Math.Sqrt(error/2279):F3} vs {Math.Sqrt(oldError/2279):F3}");
        RepeatedFrames();
        track.Reset();
        Check(!track.Sample(0,out _),"Reset");
        track.Push(0,0,0,0,359,0);
        track.Push(.05,.1f,0,0,1,20);
        track.Sample(.15,out var angle);
        Check(angle.Yaw>359 && angle.Yaw<361 && angle.Pitch>0 && angle.Pitch<20,"Shortest angle");
        track.Sample(.21,out var moving);
        track.Sample(.5,out var stopped);
        track.Sample(.6,out var held);
        Check(moving.VX is >1.5f and <2.1f && Near(stopped.X,.1f+.1f*moving.VX) && stopped.VX==0 && stopped==held,"Extrapolation bound");
        track.Push(.61,1.22f,0,0,2,0);
        track.Sample(.62,out var recovered);
        Check(recovered.X>held.X && recovered.X<1.23f,"Loss recovery");
        track.Push(.7,10,3,1,10,5);
        Check(track.Sample(.7,out var jump) && jump==new MotionPoint(10,3,1,10,5),"Teleport");
        track.Push(.75,10.1f,3,1,10,5);
        track.Push(.80,10.1f,3,1,10,5);
        track.Push(.85,10.1f,3,1,10,5);
        track.Push(double.NaN,20,3,1,10,5);
        track.Push(.85,float.NaN,3,1,10,5);
        track.Push(.90,20,3,1,float.PositiveInfinity,5);
        Check(!track.Sample(double.PositiveInfinity,out _) && track.Sample(1,out var idle) &&
            Near(idle.X,10.1f) && idle.VX==0,"Idle samples and invalid values");
        Console.WriteLine("PASS motion loss, angles, teleport, idle and nonfinite input");

        Check(Pose.Size==60 && Frame.Size==820 && Change.Size==65 && Room.AudioSize==484,"Wire size");
        var f=Frame.Empty;
        for(int bits=0;bits<16;bits++)
        for(int code=0;code<8;code++)
        for(int seq=0;seq<4;seq++)
        {
            ushort prompt=(ushort)((bits&7)|((bits&8)<<12));
            ushort encoded=Gestures.Encode((ushort)(prompt|248),code,seq);
            f.Players[0]=new Pose {Prompt=encoded};
            var copy=Frame.Parse(f.Pack()).Players[0].Prompt;
            Check((copy&0x8007)==prompt && Gestures.Decode(copy)==(code>4?0:code,seq) &&
                Gestures.Decode((ushort)(prompt|code<<3|seq<<6))==(code>4?0:code,seq),"Gesture bits");
        }
        Console.WriteLine("PASS gestures, ready and reticle bits, wire sizes");
        var right=VoiceMix.Gains(0,0,0,0,1,0,0,0);
        var left=VoiceMix.Gains(0,0,0,90,0,0,1,0);
        var rear=VoiceMix.Gains(0,0,0,0,0,0,-1,0);
        Check(right.right>right.left && left.left>left.right && Near(right.left,left.right) &&
            right.left>=right.right*.2f && Near(rear.left,rear.right),"Pan");
        foreach(int range in new[]{0,5,35})
        for(int i=0;i<=80;i++)
        {
            var (l,r)=VoiceMix.Gains(0,0,0,i*7,i,0,0,range);
            Check(l is >=0 and <=1 && r is >=0 and <=1,"Gain bounds");
            if(i>=(range==0?40:range)) Check(Near(MathF.Max(l,r),range==0?.5f:.3f) && MathF.Min(l,r)>=MathF.Max(l,r)*.54f,"Distance floor");
        }
        short[] samples={10000,0,0,0,0,0}, split=(short[])samples.Clone();
        float one=0,two=0;
        VoiceMix.Muffle(samples,ref one,1);
        VoiceMix.Muffle(split.AsSpan(0,3),ref two,1);
        VoiceMix.Muffle(split.AsSpan(3),ref two,1);
        Check(split[3]>0 && split[0]<10000 && samples.AsSpan().SequenceEqual(split) && one==two,"Filter continuity");
        Console.WriteLine("PASS stereo pan, distance and continuous filtering");
        Microphone();
    }
}
