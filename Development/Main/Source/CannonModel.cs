using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // A close-detail moving assembly on the existing split-trail gun.
    // The squad still owns the gun, muzzle, ammunition, aim and damage.
    internal sealed partial class CannonModel
    {
        static readonly Dictionary<string,Mesh> shapes=new Dictionary<string,Mesh>();
        static readonly Vector3 X=Vector3.right,Y=Vector3.up,Z=Vector3.forward;
        static Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);
        static readonly Vector3 crankPivot=P(-.177f,.019f,-.392f);
        static readonly Vector3 crankGrip=P(-.071f,.086f,-.177f);
        static readonly Vector3 guidePivot=P(0,-.077f,-.46f);
        static readonly Vector3 center=P(0,0,-.747f);
        static readonly Vector3 eject=P(-.161f,-.127f,-.846f);
        const float Half=.266f, Head=-.351f;
        static Quaternion Lever(float fraction)=>Quaternion.AngleAxis(-84*fraction,X);

        Member owner;
        Transform nativeAxis,station,cradle,slide,block,lever,coupler,cartridge,stub;
        MeshFilter live;
        Mesh shellMesh,missileMesh;
        Renderer baked,baseModel;
        bool wasForcedOff,baseWasOff;
        internal Transform Root {get;private set;}
        internal Vector3 Cord=>slide.TransformPoint(lanyardEye);
        internal Vector3 Handle=>lever.TransformPoint(crankGrip);
        internal Vector3 ClosedHandle=>slide.TransformPoint(crankPivot+crankGrip);
        internal Vector3 OpenHandle=>slide.TransformPoint(crankPivot+Lever(1)*crankGrip);
        internal Vector3 Mouth=>slide.TransformPoint(Z*Head);
        internal Vector3 Case=>stub.position;
        internal Vector3 SpentBase=>slide.TransformPoint(Z*(Head-.084f));
        internal Vector3 ExtractEnd=>slide.TransformPoint(eject);
        internal Vector3 Round=>cartridge.position;
        internal Quaternion RoundRotation=>cartridge.rotation;
        internal Vector3 Base=>cartridge.TransformPoint(-Z*Half);
        internal Vector3 AlignedRound=>slide.TransformPoint(center);
        internal Vector3 AlignedBase=>slide.TransformPoint(center-Z*Half);
        internal Vector3 SeatedBase=>Mouth;
        internal bool Owns(Renderer r)=>station&&r&&r.transform.IsChildOf(station);

        static Mesh Shape(string name,Action<MeshBuild> build)
        {
            if(shapes.TryGetValue(name,out var mesh)&&mesh)return mesh;
            var b=new MeshBuild();
            build(b);
            return shapes[name]=CannonFinish.Create(b,name);
        }

        static Transform Part(Transform parent,string name,Action<MeshBuild> build,Vector3 position=default)
        {
            var go=new GameObject("VCS / 120 / "+name){hideFlags=HideFlags.DontSave,layer=parent.gameObject.layer};
            var t=go.transform;
            t.SetParent(parent,false);
            t.localPosition=position;
            var mesh=Shape(name,build);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials=CannonFinish.For(mesh);
            renderer.shadowCastingMode=ShadowCastingMode.On;
            renderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
            return t;
        }

        internal bool Bind(Member m)
        {
            if(owner==m&&Root&&nativeAxis&&baked&&station&&m?.Part!=null&&Root.parent==m.Part.transform)
                return true;
            Clear();
            if(m?.Part==null||!CannonRules.IsGun(m.Weapon))return false;
            var gun=m.Part.transform.Find("120mm field gun");
            if(!gun)return false;
            var axis=gun.Find("Elevating120mm barrel");
            if(!axis)return false;
            var tube=axis.Find("120mm cannon");
            if(!tube||!tube.TryGetComponent(out Renderer renderer))return false;
            Root=gun;owner=m;nativeAxis=axis;baked=renderer;
            wasForcedOff=baked.forceRenderingOff;
            baseModel=gun.Find("Split trail carriage")?.GetComponent<Renderer>();
            baseWasOff=baseModel&&baseModel.forceRenderingOff;
            try
            {
                station=Part(Root,"Gunner station and sight",Station);
                Display=Part(station,"Fire control terminal",PlotTerminal,terminalBase);
                Display.localRotation=terminalAngle;
                Part(station,"Carriage and split trails",Carriage);
                Part(station,"Wheels and brake drums",WheelSet);
                Part(station,"Formed armour and sight cutout",Shields);
                Part(station,"Open ammunition case",Stores);
                for(int i=0;i<rounds.Length;i++)
                {
                    rounds[i]=Part(station,"Unitary round",Shell,reserve[i]);
                    rounds[i].name="VCS / 120 / Spare "+(i+1);
                    rounds[i].localRotation=Quaternion.AngleAxis(47*i+20,Z);
                }
                cradle=Part(station,"Trunnions and hydraulic buffers",Buffers,axis.localPosition);
                slide=Part(cradle,"Sliding tube and breech ring",Receiver);
                block=Part(slide,"Vertical block",Wedge);
                lever=Part(slide,"Operating lever",LeverMesh,crankPivot);
                coupler=Part(slide,"Connecting rod",Link);
                Part(slide,"Brass catcher",Guide,guidePivot);
                stub=Part(slide,"Spent rim",Spent);
                cartridge=Part(station,"Unitary round",Shell);
                live=cartridge.GetComponent<MeshFilter>();
                shellMesh=live.sharedMesh;
                missileMesh=Shape("Guided round",Guided);
                baked.forceRenderingOff=true;
                if(baseModel)baseModel.forceRenderingOff=true;
                StationDetail.Attach(station,Root,1.1f,new List<(Renderer,bool)>{(baked,wasForcedOff),(baseModel,baseWasOff)});
                Pose(0,0,false,false,false,1);
                return true;
            }
            catch { Clear();throw; }
        }

        internal void Clear()
        {
            StationDetail.Drop(station);
            if(station)
            {
                station.gameObject.SetActive(false);
                UnityEngine.Object.Destroy(station.gameObject);
            }
            if(baked)baked.forceRenderingOff=wasForcedOff;
            if(baseModel)baseModel.forceRenderingOff=baseWasOff;
            baseModel=null;picked=fromLoader=false;
            Array.Clear(rounds,0,rounds.Length);
            Root=nativeAxis=station=cradle=slide=block=lever=coupler=cartridge=stub=null;
            owner=null;baked=null;live=null;shellMesh=missileMesh=null;
        }

        static void Visible(Transform t,bool show)
        {
            if(t.gameObject.activeSelf!=show)t.gameObject.SetActive(show);
        }

        // All progress comes from the same interaction state as the hand.
        // No timers here. A paused or reversed drag must also pause or reverse
        // the mechanism and keep the grasp/drag endpoints on its surfaces.
        internal void Pose(float phase,float recoil,bool spent,bool missile,bool available,float follow=0)
        {
            if(!station||!nativeAxis)return;
            float open=Mathf.Clamp01(phase)-Mathf.Clamp01(phase-5);
            float extract=Mathf.Clamp01(phase-1),take=Mathf.Clamp01(phase-2);
            float lift=Mathf.Clamp01(phase-3),seat=Mathf.Clamp01(phase-4);
            // Level the visible gun during work regardless of the previous shot.
            cradle.localRotation=Quaternion.Slerp(Quaternion.identity,nativeAxis.localRotation,follow);
            slide.localPosition=-Z*(.112f*Mathf.Clamp01(recoil));
            lever.localRotation=Lever(open);
            block.localPosition=-Y*(.187f*Mathf.SmoothStep(0,1,open));
            var a=crankPivot+lever.localRotation*P(-.016f,-.018f,.063f);
            var b=block.localPosition+P(-.193f,-.076f,-.401f);
            coupler.localPosition=a;
            coupler.localRotation=Quaternion.LookRotation(b-a,X);
            coupler.localScale=P(1,1,(b-a).magnitude);

            // The spent stub first clears the ring, then rolls over the
            // lower left lip into a cloth catcher beside the opening.
            float free=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.74f,1,open));
            var start=Z*(Head-.084f*free);
            float roll=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.14f,.94f,extract));
            float ejection=1-Mathf.Pow(1-extract,2.4f);
            var at=Vector3.Lerp(start,eject,ejection);
            at.x=eject.x*roll;at.y=eject.y*roll+.089f*Mathf.Sin(roll*Mathf.PI);
            stub.SetLocalPositionAndRotation(at,Quaternion.Euler(45*roll,-24*roll,107*roll));
            Visible(stub,spent&&extract<.999f);

            // A live loader presents the actual round. If the crew is absent
            // it rests on the open case until lifted by the player's hands.
            Supply(phase,missile,available,follow<.99f);
            var held=Vector3.Lerp(PickStart,PickEnd,take);
            var into=Vector3.Lerp(center,Z*(Head+Half),seat);
            float arc=Mathf.Sin(lift*Mathf.PI);
            var target=Vector3.Lerp(held,slide.TransformPoint(into),lift)+
                Root.rotation*P(0,.044f*arc,-.052f*arc);
            var rotation=Quaternion.Slerp(Root.rotation*offered,slide.rotation,lift)*
                Quaternion.Euler(-5*arc,0,10*arc);
            // On leaving a partial transfer the bearer keeps custody. A
            // solo round returns to the padding until the player resumes.
            if(phase>=2&&phase<5&&follow>0)
            {
                target=Vector3.Lerp(target,PickStart,follow);
                rotation=Quaternion.Slerp(rotation,Root.rotation*offered,follow);
            }
            cartridge.SetPositionAndRotation(target,rotation);
            Visible(cartridge,available&&(seat<.999f||open>.02f));
        }
    }
}
