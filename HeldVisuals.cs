using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using static Orphans.HandState;

namespace Orphans;

internal sealed partial class Game
{
    readonly Dictionary<ulong,HandItem> handItems=new();
    readonly List<Mesh> bakedHands=new();
    ulong rightItems;
    lanternController lampController;
    flashlightController torchController;
    Transform lampSlot, torchSlot, loadedString, dartSlot, shellSlot;
    ulong crossbowSlot, shotgunSlot;

    sealed class HandItem
    {
        public string Name;
        public Vector3 Grip;
        public float Scale;
        // Sets it straight in the hands of a figure, see Grips.Straight.
        public Quaternion Turn=Quaternion.identity;
        // What the others' hands do with it.
        public Hold Hold;
        public readonly List<HandPart> Meshes=new();
    }

    sealed class HandPart
    {
        public Mesh Mesh;
        public Material[] Materials;
        public Vector3 Position, Scale;
        public Quaternion Rotation;
        public int Layer;
        public ulong Required, Excluded;
    }

    void IndexHands()
    {
        if(days && days.LanternGameController) lampController=days.LanternGameController.GetComponent<lanternController>();
        if(days && days.FlashligtGameController) torchController=days.FlashligtGameController.GetComponent<flashlightController>();
        for(int i=0;i<handSlots.Length;i++)
        {
            var slot=handSlots[i];
            // The rifle has its own bit, see IndexRifle.
            if(slot.name==GrandpaRifle.HandName)continue;
            if(slot.name=="LanternLightHand")
            {
                foreach (var child in slot.GetComponentsInChildren<Transform>(true))
                {
                    if (child.name=="LanternHand") lampSlot=child;
                    if (child.name=="FlashlightHand") torchSlot=child;
                }
                RegisterHand(lampSlot,HandLamp);
                RegisterHand(torchSlot,HandTorch);
                continue;
            }
            if(slot.name=="ArmborstHand") crossbowSlot=1UL<<i;
            if(slot.name=="OldShotgunHand") shotgunSlot=1UL<<i;
            RegisterHand(slot,1UL<<i);
        }
    }

    // His rifle is made only once it has fallen, long after the game's own hands were listed.
    void IndexRifle()
    {
        if(handItems.ContainsKey(HandRifle) || !handRoot)return;
        var hand=Grandpa.Current?.Rifle?.Hand;
        if(hand)RegisterHand(hand,HandRifle);
    }

    void RegisterHand(Transform slot, ulong bit)
    {
        if(!slot)return;
        var item=new HandItem{Name=slot.name};
        var root=handRoot;
        var bounds=new Bounds();
        var axis=Vector3.zero;
        float longest=0;
        var biggest=(Turn:Quaternion.identity,Size:Vector3.one);
        foreach(var r in slot.GetComponentsInChildren<Renderer>(true))
        {
            if(!r)continue;
            var t=r.transform;
            var filter=r.GetComponent<MeshFilter>();
            Mesh mesh=filter ? filter.sharedMesh : null;
            if(!mesh)
            {
                // The dead rat is skinned. Freeze just its visible geometry.
                var skin=r.GetComponent<SkinnedMeshRenderer>();
                if(!skin || !skin.sharedMesh)continue;
                mesh=new Mesh { name=r.name };
                skin.BakeMesh(mesh);
                bakedHands.Add(mesh);
            }
            var part=new HandPart {
                Mesh=mesh, Materials=r.sharedMaterials, Layer=r.gameObject.layer,
                Position=root.InverseTransformPoint(t.position),
                Rotation=Quaternion.Inverse(root.rotation)*t.rotation,
                Scale=t.lossyScale
            };
            switch(t.name)
            {
                case "Laddad": loadedString=t;part.Required=Drawn;break;
                case "Oladdad": part.Excluded=Drawn;break;
                case "StunnSyringe": dartSlot=t;part.Required=Dart;break;
                case "Ammo": shellSlot=t;part.Required=Shell;break;
            }
            // The long side of the biggest part is the handle or the barrel.
            var side=Vector3.Scale(mesh.bounds.size,part.Scale);
            float x=Mathf.Abs(side.x), y=Mathf.Abs(side.y), z=Mathf.Abs(side.z), most=Mathf.Max(x,Mathf.Max(y,z));
            if(most>longest)
            {
                longest=most;
                float thin=Mathf.Max(x+y+z-most-Mathf.Min(x,Mathf.Min(y,z)),.0001f);
                biggest=(part.Rotation,side);
                axis=most>1.4f*thin ? part.Rotation*(most==x?Vector3.right:most==y?Vector3.up:Vector3.forward) : Vector3.zero;
            }
            item.Meshes.Add(part);
        }
        if(item.Meshes.Count==0)return;
        item.Turn=Turned(Grips.Straight(item.Name,Grips.For(item.Name,From(biggest.Size)).Kind,new(biggest.Turn.x,biggest.Turn.y,biggest.Turn.z,biggest.Turn.w),From(biggest.Size)));
        axis=item.Turn*axis;
        bool first=true;
        foreach(var part in item.Meshes)
        {
            // Mesh-local bounds hold even when the local inventory is inactive.
            var b=part.Mesh.bounds;
            for(int j=0;j<8;j++)
            {
                var corner=new Vector3((j&1)==0?b.min.x:b.max.x,(j&2)==0?b.min.y:b.max.y,(j&4)==0?b.min.z:b.max.z);
                var p=item.Turn*(part.Position+part.Rotation*Vector3.Scale(part.Scale,corner));
                if(first)bounds=new Bounds(p,Vector3.zero);
                else bounds.Encapsulate(p);
                first=false;
            }
        }
        var size=bounds.size;
        float length=Mathf.Max(size.x,Mathf.Max(size.y,size.z));
        item.Scale=Mathf.Clamp(2.45f, .23f/Mathf.Max(length,.01f),2.1f/Mathf.Max(length,.01f));
        // Grip the handle rather than the centre of long or hanging objects.
        var grip=Grips.For(item.Name,From(size*item.Scale));
        item.Grip=bounds.center+Vector3.Scale(To(grip.Offset),size);
        var second=(bounds.center+Vector3.Scale(To(grip.Fore),size)-item.Grip)*item.Scale;
        item.Hold=new Hold(grip.Kind,grip.Both,From(axis.normalized),From(second),From(size*item.Scale),From((bounds.center-item.Grip)*item.Scale));
        handItems.Add(bit,item);
        if((bit&LeftItems)==0)rightItems|=bit;
    }

    static System.Numerics.Vector3 From(Vector3 v) => new(v.x,v.y,v.z);
    static Vector3 To(System.Numerics.Vector3 v) => new(v.X,v.Y,v.Z);
    static Quaternion Turned(System.Numerics.Quaternion q) => new(q.X,q.Y,q.Z,q.W);

    Hold Load(ulong bits)
    {
        ulong bit=bits&~HandExtras;
        if(bit==0) return default;
        // An item without a picture still fills the hand.
        return handItems.TryGetValue(bit,out var item) ? item.Hold : new Hold(GripKind.Cup,false,default,default);
    }

    static bool Shown(Transform t)=> t && t.gameObject.activeInHierarchy;
    ulong CaptureHands()
    {
        ulong bits=0;
        // Alternate cameras can temporarily disable the first-person holder.
        // Keep ownership independent of both the local camera and bulb power.
        if(Shown(lampSlot) || lampController && lampController.playerHaveLantern)bits|=HandLamp;
        if(Shown(torchSlot) || torchController && torchController.playerHaveFlashlight)bits|=HandTorch;
        for(int i=0;i<handSlots.Length;i++)
        {
            ulong bit=1UL<<i;
            if((rightItems&bit)!=0 && handSlots[i] && handSlots[i].gameObject.activeSelf && house.CanShowHand(handSlots[i].gameObject))
                bits|=bit;
        }
        if((bits&crossbowSlot)!=0)
        {
            if(Shown(loadedString))bits|=Drawn;
            if(Shown(dartSlot))bits|=Dart;
        }
        if((bits&shotgunSlot)!=0 && Shown(shellSlot))bits|=Shell;
        // His rifle fills the right hand instead of anything of the game's.
        if(Grandpa.Current?.Rifle?.Held==true)bits=bits&LeftItems|HandRifle;
        return bits;
    }

    ulong Equipment(Pose pose)
    {
        IndexRifle();
        return HandState.Equipment(pose,rightItems,crossbowSlot,shotgunSlot);
    }

    sealed class HandDisplay
    {
        public readonly GameObject Root;
        readonly List<(MeshFilter Filter,MeshRenderer Renderer)> pool=new();
        ulong current;
        public HandDisplay(Transform parent)
        {
            Root=new GameObject("OrphansHeld"){layer=2};
            Root.transform.SetParent(parent,false);
            Root.SetActive(false);
        }

        public void Clear()
        {
            if(current==0)return;
            Root.SetActive(false);
            current=0;
        }

        public void Set(Game game,ulong value,bool firstPerson)
        {
            if(current==value)return;
            current=value;
            int count=0;
            ulong bit=value&~HandExtras;
            if(bit!=0 && game.handItems.TryGetValue(bit,out var item))
            {
                foreach(var part in item.Meshes)
                {
                    if((value&part.Required)!=part.Required || (value&part.Excluded)!=0)continue;
                    if(pool.Count==count)
                    {
                        var child=new GameObject("OrphansHeldMesh"){layer=2};
                        child.transform.SetParent(Root.transform,false);
                        pool.Add((child.AddComponent<MeshFilter>(),child.AddComponent<MeshRenderer>()));
                    }
                    var (filter,renderer)=pool[count++];
                    var t=filter.transform;
                    t.gameObject.layer=firstPerson?part.Layer:2;
                    t.localRotation=firstPerson?part.Rotation:item.Turn*part.Rotation;
                    t.localPosition=firstPerson?part.Position:(item.Turn*part.Position-item.Grip)*item.Scale;
                    t.localScale=firstPerson?part.Scale:part.Scale*item.Scale;
                    filter.sharedMesh=part.Mesh;
                    renderer.sharedMaterials=part.Materials;
                    renderer.enabled=true;
                }
            }
            for(int i=count;i<pool.Count;i++)pool[i].Renderer.enabled=false;
            Root.SetActive(count!=0);
        }
    }

    sealed partial class Avatar
    {
        readonly HandDisplay[] grips=new HandDisplay[2];
        public Transform LightGrip => grips[0]?.Root && grips[0].Root.activeInHierarchy ? grips[0].Root.transform : null;

        public void DisplayHands(Game game,Pose pose,MotionPoint point=default,Actor actor=null)
        {
            var equipment=game.Equipment(pose);
            var left=game.Load(equipment&LeftItems);
            var right=game.Load(equipment&~LeftItems);
            Draw(game,pose with {Held=equipment},point,actor,right,left,Gun(game,equipment));
            for(int side=0;side<2;side++)
            {
                ulong mask=side==0?equipment&LeftItems:equipment&~LeftItems;
                if(mask==0 && grips[side]==null)continue;
                var grip=grips[side]??=new HandDisplay(rig[Bones.Hand+side]);
                grip.Set(game,mask,false);
                if(mask==0)continue;
                var t=grip.Root.transform;
                t.localPosition=To(motion.Grip[side]);
                t.rotation=Turned(motion.ItemTurn[side]);
            }
        }
        readonly GunWatch ownGun=new();
        // The game's own long guns show what was done with them: the shell or the dart is there or it is not.
        GunMotion Gun(Game game,ulong equipment)
        {
            bool rifle=(equipment&HandRifle)!=0;
            ulong gun=equipment&(game.shotgunSlot|game.crossbowSlot);
            ownGun.Look(rifle || gun==0 ? -1 : (long)gun,(equipment&(Shell|Dart))!=0?1:0,Time.unscaledDeltaTime,false);
            return rifle ? Grandpa.Current?.Rifle?.Others : ownGun.Motion;
        }
        void EmptyHands()
        {
            foreach(var grip in grips)grip?.Clear();
        }
    }
}
