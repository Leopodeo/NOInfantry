using System;
using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One skin per pair of hands, shared meshes. Wrists follow the sleeve
    // while fingers can turn independently around the object being held.
    internal sealed class GloveFit : MonoBehaviour
    {
        private enum Shape { Relaxed, Rail, Trigger, Handle, Magazine, Tube, Cable }
        private readonly Transform[] cuff=new Transform[2], palm=new Transform[2];
        private static readonly Dictionary<int,Mesh> pairs=new Dictionary<int,Mesh>();
        private SkinnedMeshRenderer skin;
        private int current=-1;
        private Transform primary,front,back,support,trigger;

        internal static void Attach(GameObject model,Transform[] bones,Transform[] all)
        {
            var fit=model.AddComponent<GloveFit>();
            Transform Bone(string name)=>Array.Find(all,x=>x!=null&&x.name==name);
            fit.primary=Bone("Weapon");fit.front=Bone("MuzzleVisual");fit.back=Bone("BoreRear");
            fit.support=Bone("Grip_L");fit.trigger=Bone("Grip_R");
            var pivots=new Transform[4];
            for(int i=0;i<2;i++)
            {
                var joint=Bone(i==0?"Palm_L":"Palm_R");
                var axis=joint.position-bones[3+i*2].position;
                var wrist=new GameObject(i==0?"Left knitted cuff":"Right knitted cuff").transform;
                wrist.SetParent(model.transform,false);
                wrist.SetPositionAndRotation(joint.position,Quaternion.LookRotation(axis,model.transform.up));
                wrist.SetParent(joint,true);
                var digits=new GameObject(i==0?"Left glove":"Right glove").transform;
                digits.SetParent(wrist,false);
                fit.palm[i]=pivots[i+2]=digits; fit.cuff[i]=pivots[i]=wrist;
            }
            var go=new GameObject("Articulated field gloves");
            go.layer=model.layer;
            go.transform.SetParent(model.transform,false);
            var view=go.AddComponent<SkinnedMeshRenderer>();
            fit.skin=view;
            view.bones=pivots;view.rootBone=model.transform;
            ModelAssets.Init();
            view.sharedMaterial=ModelAssets.Material;
            fit.Free();
            view.localBounds=new Bounds(Vector3.up,Vector3.one*3.3f);
        }

        private void Pose(Shape left,Shape right)
        {
            int key=(int)left*16+(int)right;
            if(key==current)return;
            if(!pairs.TryGetValue(key,out var result)||result==null)
            {
                var combined=new CombineInstance[4];
                var weights=new List<BoneWeight>();
                for(int i=0;i<4;i++)
                {
                    bool isLeft=i%2==0;
                    var shape=isLeft?left:right;
                    var part=i<2?ModelAssets.Get("Knit guard",Cuff):
                        ModelAssets.Get("Glove "+shape+(isLeft?" L":" R"),b=>Glove(b,shape,isLeft?-1:1));
                    combined[i]=new CombineInstance{mesh=part,transform=Matrix4x4.identity};
                    for(int j=0;j<part.vertexCount;j++)weights.Add(new BoneWeight{boneIndex0=i,weight0=1f});
                }
                result=new Mesh{name="Gloves "+left+" and "+right};
                result.CombineMeshes(combined,true,false);
                result.bindposes=new[]{Matrix4x4.identity,Matrix4x4.identity,Matrix4x4.identity,Matrix4x4.identity};
                result.boneWeights=weights.ToArray();
                result.bounds=new Bounds(Vector3.up,Vector3.one*3.3f);
                pairs[key]=result;
            }
            skin.sharedMesh=result;
            current=key;
        }

        internal void Free()
        {
            Pose(Shape.Relaxed,Shape.Relaxed);
            palm[0].localRotation=Quaternion.identity;
            palm[1].localRotation=Quaternion.identity;
        }
        internal void Brace(Quaternion firing)
        {
            Pose(Shape.Relaxed,Shape.Trigger);
            palm[0].localRotation=Quaternion.identity;
            palm[1].rotation=firing;
        }
        internal void Headset(Quaternion facing,float weight)
        {
            if(weight>.32f)Pose(Shape.Relaxed,Shape.Trigger);
            palm[0].rotation=Quaternion.Slerp(palm[0].rotation,facing,weight);
        }
        internal void Handles(Quaternion facing)
        {
            Pose(Shape.Handle,Shape.Handle);
            palm[0].rotation=facing;palm[1].rotation=facing;
        }
        internal void Steering(Quaternion frame)
        {
            Pose(Shape.Handle,Shape.Handle);
            palm[0].rotation=frame*Quaternion.Euler(0,0,-90);
            palm[1].rotation=frame*Quaternion.Euler(0,0,90);
        }
        internal void Rope(Vector3 down,Vector3 outward)
        {
            Pose(Shape.Cable,Shape.Cable);
            var facing=Quaternion.LookRotation(Vector3.ProjectOnPlane(outward,down),-down);
            palm[0].rotation=palm[1].rotation=facing;
        }
        internal void Authored()
        {
            if(primary==null || back==null || front==null || support==null || trigger==null ||
               (palm[0].position-support.position).sqrMagnitude>.012f ||
               (palm[1].position-trigger.position).sqrMagnitude>.012f ||
               (front.position-back.position).sqrMagnitude<.02f){Free();return;}
            var pose=Quaternion.LookRotation(front.position-back.position,transform.up);
            Equipped(pose,pose,0,0,0);
        }
        internal void Equipped(Quaternion rifle,Quaternion tube,float offhand,float firing,float removal)
        {
            Pose(removal>.35f?Shape.Magazine:offhand>.55f?Shape.Tube:Shape.Rail,Shape.Trigger);
            palm[0].rotation=Quaternion.Slerp(rifle,tube,offhand);
            palm[1].rotation=Quaternion.Slerp(rifle,tube,firing);
        }

        private static void Cuff(MeshBuild m)
        {
            var z=Vector3.forward;
            m.Frustum(-z*.133f,-z*.078f,.058f,.044f,1,12);
            m.Frustum(-z*.08f,-z*.035f,.043f,.036f,2,12);
            m.Frustum(-z*.102f,-z*.078f,.055f,.051f,2,12);
            m.Cylinder(-z*.085f,-z*.078f,.052f,1,12);
            m.Box(new Vector3(0,.049f,-.092f),new Vector3(.04f,.009f,.021f),15);
            m.Ellipsoid(-z*.045f,new Vector3(.037f,.034f,.037f),2,8,4);
        }

        // Continuous tapered finger loops, with individual fingertips, raised
        // knuckle guards, contrasting reinforcement and an opposing thumb.
        private static void Digit(MeshBuild b,float width,Vector3 a,Vector3 mid,Vector3 end,Vector3 tip)
        {
            var path=new[]{a,Vector3.Lerp(a,mid,.82f),mid,Vector3.Lerp(mid,end,.25f),end,tip,tip+(tip-end).normalized*(width*.68f)};
            var sizes=new[]{1f,1,.97f,.92f,.86f,.77f,.25f};
            Vector3 tangent=(mid-a).normalized;
            var u=Vector3.Cross(tangent,Mathf.Abs(tangent.y)>.92f?Vector3.right:Vector3.up).normalized;
            var last=new Vector3[7];var ring=new Vector3[7];
            for(int i=0;i<path.Length;i++)
            {
                Vector3 t=(path[Math.Min(i+1,path.Length-1)]-path[Math.Max(i-1,0)]).normalized;
                u=Quaternion.FromToRotation(tangent,t)*u;
                var v=Vector3.Cross(t,u);
                for(int j=0;j<7;j++)
                {
                    float angle=j*Mathf.PI*2f/7;
                    ring[j]=path[i]+(u*Mathf.Cos(angle)+v*Mathf.Sin(angle))*width*sizes[i];
                }
                if(i>0)for(int j=0;j<7;j++)
                {
                    int k=(j+1)%7;
                    b.Quad(last[j],last[k],ring[k],ring[j],i==2||i>4?15:2);
                    if(i==path.Length-1)b.Tri(path[i],ring[j],ring[k],15);
                }
                var swap=last;last=ring;ring=swap;
                tangent=t;
            }
            b.Ellipsoid(a,Vector3.one*(width*1.14f),1,6,3);
        }

        private static void Glove(MeshBuild b,Shape shape,int sign)
        {
            Vector3 P(float x,float y,float z)=>new Vector3(x*sign,y,z);
            if(shape==Shape.Rail || shape==Shape.Tube)
            {
                // In the handguard frame the palm sits below the rail,
                // the four fingers curl up its far side and the thumb stays near.
                float gap=shape==Shape.Tube?.015f:0;
                b.Ellipsoid(P(.015f,-.019f-gap,-.008f),new Vector3(.048f,.025f,.061f),2,10,5);
                b.Ellipsoid(P(.021f,-.038f-gap,-.009f),new Vector3(.032f,.009f,.043f),1,8,4);
                for(int finger=0;finger<4;finger++)
                {
                    float z=.031f-finger*.022f;
                    float edge=gap+(.05f-finger*.001f);
                    Digit(b,.0117f-finger*.00048f,P(.002f,-.023f-gap,z),P(-.035f,-.013f-gap,z+.002f),
                        P(-edge,.012f,z+.003f),P(-edge,.035f-finger*.004f,z+.002f));
                }
                Digit(b,.014f,P(.041f,-.014f-gap,-.025f),P(.051f+gap,.012f,-.021f),P(.049f+gap,.035f,-.003f),P(.05f+gap,.048f,.022f));
                return;
            }
            if(shape==Shape.Relaxed)
            {
                b.Ellipsoid(P(.003f,0,-.013f),new Vector3(.023f,.047f,.054f),2,10,5);
                b.Ellipsoid(P(.02f,0,-.008f),new Vector3(.009f,.034f,.039f),1,8,4);
                for(int i=0;i<4;i++)
                {
                    float y=.031f-.021f*i;
                    Digit(b,.0115f-.0005f*i,P(.009f,y,.018f),P(.005f,y,.042f),P(-.007f,y,.063f-.003f*i),P(-.024f,y,.075f-.004f*i));
                }
                Digit(b,.013f,P(-.005f,.031f,-.023f),P(-.024f,.041f,-.006f),P(-.037f,.037f,.018f),P(-.041f,.029f,.033f));
                return;
            }
            float radius=shape==Shape.Magazine?.038f:shape==Shape.Cable?.026f:.025f;
            float depth=shape==Shape.Magazine?.049f:.027f;
            // The previous closed hand had five fewer surface quads than
            // Relaxed and Rail. Switching between differently sized vertex
            // buffers mid-frame could invalidate Unity's skinned render job
            // when a passenger let go of their rifle. Keep every combination
            // on identical topology, stride and skin weights.
            b.Ellipsoid(P(radius+.009f,-.012f,-.017f),new Vector3(.022f,.051f,.048f),2,10,5);
            b.Ellipsoid(P(radius+.025f,-.009f,-.017f),new Vector3(.009f,.036f,.036f),1,8,4);
            for(int finger=0;finger<4;finger++)
            {
                float y=.023f-finger*.021f;
                bool index=finger==0&&shape==Shape.Trigger;
                float z=depth-finger*.005f;
                Digit(b,.0118f-.00055f*finger,P(radius+.012f,y,z-.014f),
                    P(radius+.002f,y,z+.012f),P(.001f,y-.003f,z+(index?.02f:.013f)),P(-radius,y-.004f,z-.003f));
            }
            Digit(b,.014f,P(.024f,.017f,-.044f),P(-.006f,.03f,-.042f),P(-radius-.005f,.029f,-.022f),P(-radius-.006f,.032f,.007f));
        }
    }
}