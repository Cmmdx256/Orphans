using System;
using System.Linq;
using System.IO;
using Orphans;
using static Orphans.HandState;

internal static class CoopTests
{
    static void ChaseMusic()
    {
        if (!HuntMusic.Hears(1,1,true,-1) || HuntMusic.Hears(1,1,false,-1) || HuntMusic.Hears(0,1,true,-1) ||
            !HuntMusic.Hears(2,1,true,2) || HuntMusic.Hears(-1,-1,true,-1))
            throw new Exception("Who hears the chase");
        (float hunt, float house) at = (0, HuntMusic.House);
        void Wait(float seconds, bool wanted, bool caught = false, bool music = true)
        {
            for (float t = 0; t < seconds; t += .05f) at = HuntMusic.Step(at.hunt, at.house, wanted, caught, music, .5f, .05f);
        }
        Wait(1, true);
        if (at.hunt is < .15f or > .25f || at.house > .15f) throw new Exception("Chase music does not rise " + at);
        Wait(3, true);
        if (at != (.5f, 0)) throw new Exception("Chase music at its height " + at);
        Wait(2, false);
        if (at.hunt is < .25f or > .35f || at.house != HuntMusic.House) throw new Exception("Chase music breaks off " + at);
        Wait(1, false, true);
        if (at.hunt != 0) throw new Exception("Chase music goes on after the blow " + at);
        // A second chase plays it again, and music that is switched off stays off.
        at.house = 0;
        Wait(3, true, music: false);
        Wait(8, false, music: false);
        if (at != (0, 0)) throw new Exception("Music of the house came on by itself " + at);
        Console.WriteLine("PASS chase music for whoever is hunted");
    }

    internal static void Run()
    {
        var front = CoopState.SightRank(true,true,25,false);
        if (front.CompareTo(CoopState.SightRank(false,true,1,true)) >= 0 ||
            front.CompareTo(CoopState.SightRank(true,false,1,true)) >= 0 ||
            front.CompareTo(CoopState.SightRank(true,true,26,true)) <= 0 ||
            front.CompareTo(CoopState.SightRank(true,true,100,true)) >= 0)
            throw new Exception("Sight ranking or target stability");
        Console.WriteLine("PASS occlusion, facing and stable sensor selection");
        for (int g=-1;g<Frame.MaxPlayers;g++)
        for (int s=-1;s<Frame.MaxPlayers;s++)
        {
            int targets=CoopState.Hunts(g,s);
            if (CoopState.Hunted(targets,false)!=g || CoopState.Hunted(targets,true)!=s)
                throw new Exception("Crossed hunter targets");
        }
        if (CoopState.Hunted(255,true)!=-1 || CoopState.Hunted(255,false)!=-1)
            throw new Exception("Invalid hunt slot");
        ChaseMusic();
        var writes = new RecentWrites();
        foreach (var kind in new[] { Op.Flag, Op.Active, Op.Counter, Op.Tag })
        {
            if (writes.Record(kind, 1, 0, 10) || writes.Record(kind, 1, 0, 10.5f) ||
                writes.Record(kind, 2, 1, 11) || !writes.Record(kind, 1, 1, 11) ||
                !writes.Record(kind, 1, 1, 12) || writes.Record(kind, 1, 1, 12.6f) ||
                !writes.Record(kind, 1, 2, 12.6f) || !writes.Record(kind, 1, 1, 12.7f) ||
                writes.Record(kind, 1, 2, 15))
                throw new Exception("Competing writes to " + kind);
        }
        Console.WriteLine("PASS only competing changes go back to the sender");
        var quarry = new Quarry();
        float t = 0;
        // A chase stays with one player although another one is nearer for a moment or is hidden.
        for (; t < 4; t += .1f)
            if (quarry.Next(t,0,true,true,false,true,12,1,t % 1 < .4f,3) != 0 || quarry.Next(t,0,true,true,true,false,2,1,true,1) != 0)
                throw new Exception("Target changed during a chase");
        // Gone for a while, and another one in plain view: she changes. Nobody in view: she does not.
        int now = 0;
        for (; t < 6 && now == 0; t += .1f) now = quarry.Next(t,0,true,true,false,false,30,1,true,14);
        if (now != 1 || t is < 5 or > 5.9f) throw new Exception("Target kept for too long " + t);
        for (; t < 12; t += .1f) if (quarry.Next(t,1,true,true,false,false,30,0,false,4) != 1) throw new Exception("Target changed without a reason");
        if (quarry.Next(t,1,true,false,false,false,30,0,true,20) != 0 || quarry.Next(t,1,false,true,false,false,30,2,false,20) != 2 ||
            quarry.Next(t,1,false,true,false,false,30,-1,false,0) != -1)
            throw new Exception("Free target choice");
        // Two players behind walls at about the same distance do not make her waver.
        for (int i = 0, who = 1; i < 60; i++, t += .1f)
            if ((who = quarry.Next(t,who,true,false,false,false,10 + i % 3,who ^ 1,false,10 - i % 3)) != 1) throw new Exception("Wavering target");
        Console.WriteLine("PASS steady target choice");
        // The host's screen while a guest is caught, after the guest is out and at the host's own turn.
        bool foreign = false;
        if (CoopState.OwnEffect(true, false, true, ref foreign) || CoopState.OwnEffect(true, false, false, ref foreign) ||
            CoopState.OwnEffect(false, false, false, ref foreign) || !CoopState.OwnEffect(true, false, false, ref foreign))
            throw new Exception("Blood of somebody else");
        if (CoopState.OwnEffect(true, false, true, ref foreign) || !CoopState.OwnEffect(true, true, true, ref foreign) ||
            !CoopState.OwnEffect(true, false, false, ref foreign))
            throw new Exception("Own blood while others are caught");
        Console.WriteLine("PASS blood stays with the player who was hit");
        if (!CoopState.ReturnsItem(false, 10, 9.7f, 0) || !CoopState.ReturnsItem(false, 10, 9.7f, 9) ||
            CoopState.ReturnsItem(false, 10, 0, 0) || CoopState.ReturnsItem(true, 10, 9.7f, 0) ||
            CoopState.ReturnsItem(false, 10, 8, 0) || CoopState.ReturnsItem(false, 10, 9.9f, 9.7f))
            throw new Exception("an item used by someone who was already down");
        foreach (int winner in new[]{0,1,11})
        {
            if (!CoopState.MayTake(-1,false,0,0) || CoopState.MayTake(winner,false,0,0) ||
                CoopState.MayRelease(winner,(winner+1)%12,0,1) || !CoopState.MayRelease(winner,winner,0,1) ||
                CoopState.MayTake(-1,false,1,0) || CoopState.MayTake(-1,true,1,1) ||
                !CoopState.MayTake(-1,false,1,1) || CoopState.MayRelease(winner,winner,1,1) ||
                !CoopState.MayRelease(winner,winner,ushort.MaxValue,0))
                throw new Exception("Item authority or stale release");
        }
        // Exercise the 1.3.5 hand layout, including the helper transforms
        // that remain active while the player is empty handed.
        const ulong empty=(1UL<<14)|(1UL<<15)|(1UL<<23)|(1UL<<24);
        const ulong items=((1UL<<53)-1)&~empty, bow=1, gun=1UL<<27;
        ulong Gear(Pose p) => Equipment(p,items,bow,gun);
        foreach (var light in new[]{0UL,HandTorch,HandLamp})
        for(int i=0;i<53;i++)
        {
            ulong bit=1UL<<i;
            var f=Frame.Empty;
            f.Players[0]=new Pose(0,1,0,0,1){Held=bit|light|HandExtras|empty,LightFlags=Pose.MaleModel};
            var r=Frame.Parse(f.Pack()).Players[0];
            ulong extra=bit==bow?Drawn|Dart:bit==gun?Shell:0;
            if(!r.Male || Gear(r)!=(light|(bit&items)|extra))throw new Exception("Hand visual "+i);
        }
        if(Gear(new Pose {Held=ulong.MaxValue, LightFlags=2})!=(HandTorch|bow|Drawn|Dart) ||
           Gear(new Pose {Held=empty, LightFlags=1})!=HandLamp || Gear(default)!=0)
            throw new Exception("Light fallback or unexpected hand mask");
        Console.WriteLine("PASS two independent hands, lamp state, empty slots and weapon parts");
        foreach (int male in new[]{0,1,0})
        {
            var f = Frame.Empty with { Active=3, Players=new Pose[Frame.MaxPlayers] };
            for(int i=0;i<2;i++)
                f.Players[i]=new Pose(i,1,2,0,1) {LightFlags=(byte)(65 | (i==male ? Pose.MaleModel : 0))};
            var copy=Frame.Parse(f.Pack());
            if (!copy.Players[male].Male || copy.Players[1-male].Male ||
                copy.Players[0]!=f.Players[0] || copy.Players[1]!=f.Players[1])
                throw new Exception("Avatar or view flags changed");
        }
        foreach(string asset in new[]{"Orphans.Traveller","Orphans.TravellerMale"})
        {
            using var data = new BinaryReader(typeof(CoopTests).Assembly.GetManifestResourceStream(asset));
            if(data.ReadUInt32()!=TravellerModel.Magic || data.ReadByte()!=Bones.Source) throw new InvalidDataException(asset);
            for(int i=0;i<3*Bones.Source;i++)
                if(!(Math.Abs(data.ReadSingle())<4)) throw new InvalidDataException("Joint pivot");
            ulong joints=0;
            int blended=0;
            for(int surface=0;surface<2;surface++)
            {
                int n=data.ReadInt32(), length=data.ReadInt32();
                if(n<3 || n>65535 || length<3 || length>300000 || length%3!=0) throw new InvalidDataException(asset);
                var points=new System.Numerics.Vector3[n];
                var limbs=new int[n];
                for(int i=0;i<n;i++)
                {
                    for(int k=0;k<6;k++)
                    {
                        float value=data.ReadSingle();
                        if(!(Math.Abs(value)<4)) throw new InvalidDataException("Mesh vector");
                        if(k<3) points[i][k]=value;
                    }
                    for(int k=0;k<2;k++)
                        if(!(data.ReadSingle() is >=0 and <=1)) throw new InvalidDataException("Texture coordinate");
                    var ids=data.ReadBytes(4);
                    // 2 and 3 are the legs, 4 and 5 the arms, down to the toes and finger tips.
                    limbs[i]=ids[0] switch {
                        >=Bones.Finger => 4+(ids[0]-Bones.Finger)/15, >=Bones.Hand => 4+ids[0]-Bones.Hand,
                        >=Bones.Toe => 2+ids[0]-Bones.Toe, >=Bones.Foot => 2+ids[0]-Bones.Foot, Bones.Chest => 0,
                        >=Bones.Shin => ids[0]-4, _ => ids[0]
                    };
                    float sum=0,previous=1;
                    for(int k=0;k<4;k++)
                    {
                        float w=data.ReadSingle();
                        if(ids[k]>=Bones.Source || !(w>=0 && w<=previous)) throw new InvalidDataException("Bone weight");
                        if(w>0) joints |= 1UL<<ids[k];
                        if(k==1 && w>.05f) blended++;
                        sum+=w;
                        previous=w;
                    }
                    if(Math.Abs(sum-1)>.0001f) throw new InvalidDataException("Weight total");
                }
                var faces=new int[length];
                for(int i=0;i<length;i++)
                    if((faces[i]=data.ReadUInt16())>=n) throw new InvalidDataException("Index out of range");
                // An arm or leg that is built inside out encloses a negative volume.
                for(int limb=2;limb<6 && surface==0;limb++)
                {
                    var own=points.Where((_,i)=>limbs[i]==limb).ToArray();
                    var centre=own.Aggregate((a,b)=>a+b)/own.Length;
                    float volume=0;
                    for(int i=0;i<length;i+=3) if(limbs[faces[i]]==limb)
                        volume+=System.Numerics.Vector3.Dot(points[faces[i]]-centre,System.Numerics.Vector3.Cross(
                            points[faces[i+1]]-centre,points[faces[i+2]]-centre));
                    if(!(volume>0)) throw new InvalidDataException(asset+" limb "+limb+" is inside out");
                }
            }
            if(joints!=(1UL<<Bones.Source)-1 || blended==0 || data.BaseStream.Length-data.BaseStream.Position!=1024*1024*4)
                throw new InvalidDataException(asset);
        }
        Console.WriteLine("PASS independent pursuit slots, pickup races, stale releases and Traveller meshes");
    }
}
