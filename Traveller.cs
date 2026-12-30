using System;
using System.IO;
using UnityEngine;
using UnityEngine.Bindings;
using System.Runtime.InteropServices;
using U = UnityEngine.Object;

namespace Orphans;

internal sealed partial class Game
{
    internal static (int joint, int dye, Mesh mesh)[] LoadModel(string name, uint magic)
    {
        using var input = new BinaryReader(typeof(Game).Assembly.GetManifestResourceStream("Orphans." + name));
        if (input.ReadUInt32() != magic) throw new InvalidDataException();
        var result = new (int, int, Mesh)[input.ReadByte()];
        for (int i = 0; i < result.Length; i++)
        {
            int joint = input.ReadByte(), dye = input.ReadByte();
            var vertices = new Vector3[input.ReadUInt16()];
            var indices = new int[input.ReadUInt16()*3];
            for (int v = 0; v < vertices.Length; v++)
                vertices[v] = new Vector3(input.ReadSingle(), input.ReadSingle(), input.ReadSingle());
            for (int k = 0; k < indices.Length; k++) indices[k] = input.ReadUInt16();
            var mesh = new Mesh { name = name, vertices = vertices, triangles = indices };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            result[i] = (joint, dye, mesh);
        }
        return result;
    }

    // These two local resources are shared by all players of each appearance.
    // No remote path, renderer, mesh or component is instantiated from a packet.
    sealed class Runner
    {
        public readonly Vector3[] Pivot = new Vector3[Bones.Count];
        public readonly System.Numerics.Vector3[] Rest;
        public readonly Mesh[] Surfaces = new Mesh[2];
        public readonly Material Fabric;
        readonly byte[] paint;
        readonly Wardrobe wardrobe;
        readonly System.Collections.Generic.Dictionary<int,Mesh> pieces = new();
        readonly System.Collections.Generic.Dictionary<Look,(Material material,int users)> dyes = new();
        readonly bool male;

        // The material for these colors. Everyone dressed alike shares it.
        public Material Borrow(Look colors)
        {
            if(colors==default(Look).Colors(0)) return Fabric;
            if(!dyes.TryGetValue(colors,out var dye) || !dye.material || !dye.material.mainTexture)
            {
                var data=new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color32>(1024*1024);
                colors.Paint(paint,MemoryMarshal.AsBytes(data.AsSpan()),0,male);
                dye=(new Material(Fabric) { mainTexture=Picture(data) },0);
            }
            dyes[colors]=(dye.material,dye.users+1);
            return dye.material;
        }
        public void Return(Look colors)
        {
            if(!dyes.TryGetValue(colors,out var dye)) return;
            if(dye.users>1) { dyes[colors]=(dye.material,dye.users-1); return; }
            dyes.Remove(colors);
            if(!dye.material) return;
            U.Destroy(dye.material.mainTexture);
            U.Destroy(dye.material);
        }
        static Texture2D Picture(Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color32> data)
        {
            var texture=new Texture2D(1024,1024,TextureFormat.RGBA32,true);
            texture.SetPixels32(data);
            texture.Apply(true,true);
            return texture;
        }

        public (int joint,Mesh mesh) Piece(int number)
        {
            var piece=Array.Find(wardrobe.Pieces,p=>p.Number==number);
            if(piece==null) return default;
            if(!pieces.TryGetValue(number,out var mesh) || !mesh)
            {
                int n=piece.Points.Length;
                var pos=new Vector3[n];
                var normal=new Vector3[n];
                var uv=new Vector2[n];
                var indices=new int[piece.Faces.Length];
                for(int i=0;i<n;i++)
                {
                    var (p,d,t)=piece.Points[i];
                    pos[i]=new Vector3(p.X,p.Y,p.Z);
                    normal[i]=new Vector3(d.X,d.Y,d.Z);
                    uv[i]=new Vector2(t.X,t.Y);
                }
                for(int i=0;i<indices.Length;i++) indices[i]=piece.Faces[i];
                mesh=new Mesh {name="OrphansPiece",vertices=pos,triangles=indices,normals=normal,uv=uv};
                mesh.RecalculateBounds();
                pieces[number]=mesh;
            }
            return (piece.Joint,mesh);
        }
        static Vector3 To(System.Numerics.Vector3 v) => new(v.X,v.Y,v.Z);

        public unsafe Runner(string asset)
        {
            using var stream = typeof(Game).Assembly.GetManifestResourceStream("Orphans."+asset);
            var model=TravellerModel.Read(stream);
            male=asset=="TravellerMale";
            wardrobe=Wardrobe.Load(male);
            Rest=model.Pivot;
            paint=model.Paint;
            var bind = new Matrix4x4[Pivot.Length];
            for(int i=0;i<Pivot.Length;i++)
            {
                Pivot[i]=To(model.Pivot[i]);
                bind[i] = Matrix4x4.Translate(-Pivot[i]);
            }
            for(int k=0;k<2;k++)
            {
                var surface=model.Surfaces[k];
                int n=surface.Points.Length, length=surface.Faces.Length;
                var pos=new Vector3[n];
                var normal=new Vector3[n];
                var uv=new Vector2[n];
                var weights=new BoneWeight[n];
                for(int i=0;i<n;i++)
                {
                    pos[i]=To(surface.Points[i]);
                    normal[i]=To(surface.Normals[i]);
                    uv[i]=new Vector2(surface.Uvs[i].X,surface.Uvs[i].Y);
                    var w=surface.Weights[i];
                    weights[i]=new BoneWeight {
                        boneIndex0=w.Bone0,boneIndex1=w.Bone1,boneIndex2=w.Bone2,boneIndex3=w.Bone3,
                        weight0=w.Weight0,weight1=w.Weight1,weight2=w.Weight2,weight3=w.Weight3
                    };
                }
                var indices=surface.Faces;
                var mesh=new Mesh {name=asset,vertices=pos};
                if(k==0)
                {
                    // The loose locks come last, so a look can leave them out.
                    var locks=new System.Collections.Generic.List<int>();
                    var rest=new System.Collections.Generic.List<int>();
                    int at=0;
                    foreach(var (from,to) in wardrobe.Hair)
                    {
                        rest.AddRange(new ArraySegment<int>(indices,at,from*3-at));
                        locks.AddRange(new ArraySegment<int>(indices,from*3,(to-from)*3));
                        at=to*3;
                    }
                    rest.AddRange(new ArraySegment<int>(indices,at,length-at));
                    mesh.subMeshCount=2;
                    mesh.SetTriangles(rest.ToArray(),0);
                    mesh.SetTriangles(locks.ToArray(),1);
                }
                else mesh.triangles=indices;
                mesh.normals=normal;
                mesh.uv=uv;
                // The generated IL2CPP array wrapper for BoneWeight is stripped on 1.3.5.
                fixed(Matrix4x4* b=bind)
                fixed(BoneWeight* p=weights)
                {
                    var poses=new ManagedSpanWrapper(b,bind.Length);
                    var influences=new ManagedSpanWrapper(p,weights.Length);
                    Mesh.set_bindposes_Injected(mesh.m_CachedPtr,ref poses);
                    Mesh.SetBoneWeightsImpl_Injected(mesh.m_CachedPtr,ref influences);
                }
                mesh.RecalculateBounds();
                Surfaces[k]=mesh;
            }
            var data=new Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Color32>(1024*1024);
            paint.CopyTo(MemoryMarshal.AsBytes(data.AsSpan()));
            var shader=Shader.Find("Standard");
            Fabric=shader ? new Material(shader) : new Material(Resources.GetBuiltinResource<Material>("Default-Material.mat"));
            Fabric.color=Color.white;
            Fabric.mainTexture=Picture(data);
            if(Fabric.HasProperty("_Glossiness")) Fabric.SetFloat("_Glossiness",.14f);
        }
    }

    sealed partial class Avatar
    {
        public readonly GameObject Root = new("Orphans") { layer = 2 };
        readonly Transform torso, head;
        readonly Transform[] limbs = new Transform[4], ends = new Transform[4];
        readonly Vector3[] pivot;
        static readonly Runner[] models = new Runner[2];
        public readonly bool Male;
        readonly Runner model;
        readonly SkinnedMeshRenderer[] skins=new SkinnedMeshRenderer[2];
        readonly Transform[] rig;
        readonly System.Collections.Generic.List<GameObject> extras=new();
        Look worn, colors;
        Material cloth;
        // The pose is worked out without the engine. Only joints that changed are written.
        readonly BodyMotion motion;
        readonly System.Numerics.Quaternion[] written=new System.Numerics.Quaternion[Bones.Count];
        bool stale=true;
        Game game;
        readonly GroundRay ground;
        readonly RoomRay room;

        public Avatar(Look look,int seat,bool male,StepSounds sounds)
        {
            Male=male;
            soles=NewSteps(Root,sounds);
            int kind=male?1:0;
            model=models[kind];
            if(model==null || !model.Surfaces[0] || !model.Fabric)
                models[kind]=model=new Runner(male?"TravellerMale":"Traveller");
            pivot=model.Pivot;
            motion=new BodyMotion(model.Rest);
            ground=Floor;
            room=Free;
            var bones=rig=new Transform[pivot.Length];
            foreach(int i in Bones.Order)
            {
                string name=i switch {
                    Bones.Hips=>"Spine",Bones.Head=>"Head",2 or 3=>"Hip",4 or 5=>"Shoulder",6 or 7=>"Knee",8 or 9=>"Elbow",
                    Bones.Chest=>"Chest",11 or 12=>"Ankle",13 or 14=>"Toes",15 or 16=>"Wrist",<Bones.Source=>"Finger",_=>"Bend"};
                var t=bones[i]=new GameObject(name){layer=2}.transform;
                int parent=Bones.Parent(i);
                t.SetParent(parent<0?Root.transform:bones[parent],false);
                t.localPosition=parent<0?pivot[i]:pivot[i]-pivot[parent];
            }
            torso=bones[Bones.Hips];head=bones[Bones.Head];
            for(int i=0;i<4;i++)
            {
                limbs[i]=bones[Bones.Thigh+i];
                ends[i]=bones[Bones.Shin+i];
            }
            for(int i=0;i<2;i++)
            {
                var child=new GameObject(i==0?"Runner":"Sleeves"){layer=2};
                child.transform.SetParent(Root.transform,false);
                var skin=child.AddComponent<SkinnedMeshRenderer>();
                skin.bones=bones;
                skin.rootBone=Root.transform;
                skin.sharedMesh=model.Surfaces[i];
                skins[i]=skin;
                skin.localBounds=new Bounds(Vector3.zero,new Vector3(8,8,8));
                skin.updateWhenOffscreen=true;
            }
            Dress(look,seat);
        }

        public void Dress(Look look,int seat)
        {
            var dye=look.Colors(seat);
            if(cloth && look==worn && dye==colors) return;
            if(!cloth || dye!=colors)
            {
                var old=cloth;
                cloth=model.Borrow(dye);
                if(old) model.Return(colors);
                colors=dye;
            }
            worn=look;
            skins[0].sharedMaterials=Wardrobe.OwnHair(look,Male) ? new[] {cloth,cloth} : new[] {cloth};
            skins[1].sharedMaterial=cloth;
            // Destroyed objects are still drawn until the frame ends.
            foreach(var extra in extras) if(extra) { extra.SetActive(false); U.Destroy(extra); }
            extras.Clear();
            foreach(int number in Wardrobe.Wanted(look,Male))
            {
                var (joint,mesh)=model.Piece(number);
                if(!mesh) continue;
                var extra=new GameObject("Wear"){layer=2};
                // Bags hang from the shoulders, which turn against the hips.
                int at=joint==Bones.Hips?Bones.Chest:joint;
                extra.transform.SetParent(rig[at],false);
                extra.transform.localPosition=-pivot[at];
                extra.AddComponent<MeshFilter>().sharedMesh=mesh;
                extra.AddComponent<MeshRenderer>().sharedMaterial=cloth;
                extras.Add(extra);
            }
        }

        public void Destroy()
        {
            if (Root) { Root.SetActive(false); U.Destroy(Root); }
            if (cloth) model.Return(colors);
            cloth=null;
        }

        float look;

        static System.Numerics.Vector3 From(Vector3 v) => new(v.x,v.y,v.z);
        static Vector3 To(System.Numerics.Vector3 v) => new(v.X,v.Y,v.Z);
        static Quaternion To(System.Numerics.Quaternion q) => new(q.X,q.Y,q.Z,q.W);

        bool Floor(System.Numerics.Vector3 from,float length,out float height,out object surface)
        {
            height=0;
            surface=null;
            if(game==null || !game.Ground(To(from),length,out var hit)) return false;
            height=hit.point.y;
            surface=hit.collider;
            return true;
        }

        float Free(System.Numerics.Vector3 from,System.Numerics.Vector3 way,float most) =>
            game!=null && game.Surface(To(from),To(way),most,-2,out var wall) ? wall.distance : most;

        public void Draw(Game game,Pose pose,MotionPoint point,Actor actor,Hold right=default,Hold left=default,GunMotion gun=null)
        {
            RestoreBody();
            this.game=game;
            var t = Root.transform;
            bool snap = !Root.activeSelf || actor?.Snap == true || Dist(t.position,Vec(pose)) > 6;
            if (!Root.activeSelf) Root.SetActive(true);
            t.localScale = Vector3.one*(Seat >= 0 ? InCar : 1);
            look = actor?.Valid == true ? point.Pitch : pose.Pitch;
            var state = game?.room.State;
            var input = new BodyInput
            {
                Position = From(Vec(pose)),
                // In a moving car the seat travels, not the legs.
                Velocity = pose.Away ? default : new(point.VX,point.VY,point.VZ),
                Yaw = pose.Yaw, Pitch = look, Dt = Time.unscaledDeltaTime,
                Low = pose.Low && !pose.Lying, Crawling = pose.Crawling, Prone = pose.Lying, Away = pose.Away,
                Seated = Seat >= 0, Snap = snap, Treadmill = game == null,
                Hunted = actor?.Hunted == true, Speaking = actor?.Speaking > Now,
                // The round option makes everyone limp once they have been hurt.
                Limp = state?.Limping == true && state.Day > 1 ? state.Day > 2 ? 1 : .7f : 0,
                Gesture = actor == null || pose.Away || pose.Crawling ? 0 : actor.Gesture,
                GestureAge = actor == null ? 9 : Now-actor.Start,
                Right = right, Left = left,
                Recoil = gun?.Recoil ?? 0, Open = gun?.Open ?? 0, Way = gun?.Way ?? 0
            };
            motion.Update(input,ground,room);
            t.SetPositionAndRotation(Vec(pose),Quaternion.Euler(0,motion.HipsYaw,0));
            Apply();
            if (Seat >= 0) Sit(pose,motion.Breath);
            Crease();
            Fingers();
            stale=false;
            if (game != null)
                foreach (var fall in motion.Falls)
                    if (fall.Floor is Collider floor) Step(game.steps,floor,fall.Volume);
        }

        void Write(int i)
        {
            var turn=motion.Turns[i];
            if(!stale && System.Numerics.Quaternion.Dot(turn,written[i])>.9999999f) return;
            written[i]=turn;
            rig[i].localRotation=To(turn);
        }

        void Apply()
        {
            // The car and the fallen body turn the first ten by hand, so those are always written.
            for(int i=0;i<Bones.Ragdoll;i++)
            {
                if(i==Bones.Hips || i is Bones.Thigh or Bones.Thigh+1)
                    rig[i].SetLocalPositionAndRotation(To(motion.Offsets[i]),To(motion.Turns[i]));
                else rig[i].localRotation=To(motion.Turns[i]);
            }
            for(int i=Bones.Ragdoll;i<Bones.Finger;i++) Write(i);
            Write(Bones.Twist);
            Write(Bones.Twist+1);
        }

        void Fingers()
        {
            for(int i=Bones.Finger;i<Bones.Source;i++) Write(i);
        }

        // Degrees at the knuckle and at the middle joint, for the car and the fallen body.
        const int fingers = 0, index = 1;
        void Curl(int group,int side,float knuckle,float middle) => motion.Curl(side,group==index,knuckle,middle);

        // Everything a fallen body does not simulate follows along, loosely.
        void Hang()
        {
            for(int i=Bones.Chest;i<Bones.Hand+2;i++) rig[i].localRotation=Quaternion.identity;
            for(int side=0;side<2;side++) rig[Bones.Twist+side].localRotation=Quaternion.identity;
            stale=true;
            Fingers();
        }

        void Crease()
        {
            for (int i=0;i<4;i++) rig[Bones.Bend+i].localRotation = Quaternion.Slerp(Quaternion.identity,ends[i].localRotation,.5f);
        }
    }
}
