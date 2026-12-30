using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    internal sealed partial class CannonModel
    {
        internal static Transform PullHandle(Transform parent)
        {
            return Part(parent,"Braided pull handle",b=>
            {
                Knob(b,Vector3.zero,X,.118f,.013f,Web);
                for(int sign=-1;sign<=1;sign+=2)
                {
                    var p=X*sign;
                    b.Cylinder(p*.059f,p*.064f,.014f,Brass,14);
                    b.Cylinder(p*.064f,p*.065f,.0095f,Dark,12);
                }
                var knot=X*.047f;
                b.Cylinder(knot,knot+Z*.022f,.008f,Dark,10);
                Rim(b,knot+Z*.028f-Y*.003f,knot+Z*.028f+Y*.003f,.011f,.006f,Brass,Iron,12);
                b.Cylinder(knot+Z*.024f,knot+Z*.052f,.0057f,Canvas,12);
                for(int i=0;i<4;i++)
                {
                    var at=knot+Z*(.035f+.004f*i);
                    b.Cylinder(at,at+Z*.002f,.0061f,Web,10);
                }
            });
        }
    }

    // A round has already left the *native* weapon when the server counter
    // advances. Dry presses, rejected orders and renderer changes never fire it.
    internal static class VcsLanyard
    {
        static Transform mount,rig,grip;
        static VcsCannonLoad.Hand hand;
        static Member operatorAt;
        const int Segments=16,Sides=8,N=(Segments+1)*Sides;
        static readonly Vector3[] positions=new Vector3[N],normals=new Vector3[N];
        static readonly Vector4[] tangents=new Vector4[N];
        static readonly Vector2[] edge=new Vector2[Sides];
        static Mesh line;
        static int previous;
        static float time;
        internal static float Pull{get;private set;}
        internal static int Count{get;private set;}
        internal static bool Firing=>rig&&Time.time-time<.52f;
        internal static Transform Rig=>rig;
        static void Build(Transform root,Member m)
        {
            mount=root;operatorAt=m;previous=VcsLink.Shots;time=-100f;
            rig=new GameObject("VCS / Gunner lanyard"){hideFlags=HideFlags.DontSave}.transform;
            grip=CannonModel.PullHandle(rig);
            hand=VcsCannonLoad.MakeHand(FactionUniform.For(m.Owner.Vehicle)==InfantryFactionLook.PALA,false,rig);
            line=new Mesh{name="VCS / Cotton cord",hideFlags=HideFlags.DontSave};
            line.MarkDynamic();
            var uv=new Vector2[N];var ix=new int[Segments*Sides*6];
            for(int j=0;j<Sides;j++)
            {
                float a=j*Mathf.PI*2/Sides;
                edge[j]=new Vector2(Mathf.Cos(a),Mathf.Sin(a));
            }
            for(int i=0,k=0;i<=Segments;i++)
            for(int j=0;j<Sides;j++)
            {
                int a=i*Sides+j,b=i*Sides+(j+1)%Sides;
                uv[a]=new Vector2(.836f+.015f*edge[j].x,.136f+.18f*i/Segments-.093f);
                if(i==Segments)continue;
                ix[k++]=a;ix[k++]=b;ix[k++]=a+Sides;
                ix[k++]=a+Sides;ix[k++]=b;ix[k++]=b+Sides;
            }
            line.vertices=positions;line.uv=uv;line.triangles=ix;
            rig.gameObject.AddComponent<MeshFilter>().sharedMesh=line;
            var renderer=rig.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials=CannonFinish.For(line);
            renderer.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            StationDetail.Hands(rig);
        }
        static void Curve(Vector3 a,Vector3 b,float slack)
        {
            rig.position=a;
            Vector3 chord=b-a;
            var axis=Vector3.Cross(Vector3.up,chord);
            if(axis.sqrMagnitude<.000001f)axis=mount.right;
            axis.Normalize();
            for(int i=0;i<=Segments;i++)
            {
                float t=(float)i/Segments;
                Vector3 p=chord*t-Vector3.up*(slack*4*t*(1-t));
                var along=(chord-Vector3.up*(slack*4*(1-2*t))).normalized;
                var radial=Vector3.Cross(along,axis);
                for(int j=0;j<Sides;j++)
                {
                    int k=i*Sides+j;
                    var n=axis*edge[j].x+radial*edge[j].y;
                    normals[k]=n;
                    tangents[k]=new Vector4(along.x,along.y,along.z,1);
                    positions[k]=p+n*(i<2?.0047f:.0038f);
                }
            }
            line.vertices=positions;line.normals=normals;line.tangents=tangents;
            line.RecalculateBounds();
        }
        internal static void Clear()
        {
            if(rig){rig.gameObject.SetActive(false);Object.Destroy(rig.gameObject);}
            if(line)Object.Destroy(line);
            line=null;grip=rig=mount=null;hand=null;operatorAt=null;Count=0;Pull=0;
        }
        internal static void Tick(Transform eye,Member m)
        {
            bool large=VcsHowitzer.Station;
            var root=large?VcsHowitzer.Body.Root:VcsCannonLoad.Station?VcsCannonLoad.Body.Root:null;
            if(!root||m==null||!m.Part||m.Model.Dead||VcsVehicle.Active)
            {if(operatorAt!=null)Clear();return;}
            if(mount!=root||m!=operatorAt||!rig){Clear();Build(root,m);}
            int shots=VcsLink.Shots;
            if(shots>previous)
            {
                time=Time.time;Count++;
                VcsSoundPack.Play("Lanyard",Recording.Buckle,.65f,-.27f,.76f);
            }
            previous=shots;
            float age=Time.time-time;
            Pull=Mathf.SmoothStep(0,1,age/.106f)*(1-Mathf.SmoothStep(0,1,(age-.132f)/.237f));
            bool show=(large?!VcsHowitzer.Active&&VcsTube.Focus<.02f:!VcsCannonLoad.Active&&Vcs.Aim<.145f)&&
                (age<.41f||(large?VcsIndirect.Loaded(m):VcsCannonLoad.Ready))&&!VcsView.Blocked&&!Vcs.Roster;
            var origin=large?VcsHowitzer.Body.Cord:VcsCannonLoad.Body.Cord;
            if((eye.position-origin).sqrMagnitude>4f)show=false;
            if(rig.gameObject.activeSelf!=show)rig.gameObject.SetActive(show);
            if(!show)return;
            // Shift the root before setting its children's world poses, so
            // recoil and floating-origin updates cannot separate glove and grip.
            rig.position=origin;
            // The hand clears the bottom of the view at both low and high
            // elevation. Keep the elbow inside its normal work envelope even
            // when the gunner is looking away from the trunnion.
            var seat=Quaternion.RotateTowards(root.rotation,eye.rotation,large?62:36);
            var held=large?new Vector3(-.138f,-.10f,.495f):new Vector3(-.121f,-.132f,.522f);
            var at=eye.position+seat*(held+new Vector3(-.043f,.009f,-.136f)*Pull);
            var roll=Quaternion.Euler(-9-16*Pull,-13,4+10*Pull);
            var rot=root.rotation*roll;
            VcsCannonLoad.Fit(hand,eye,root,at,rot*Quaternion.Euler(0,-90,0),1,.86f+.14f*Pull,true,true);
            grip.SetPositionAndRotation(hand.hand.position,rot);
            Curve(origin,grip.TransformPoint(.047f,0,.048f),.006f+.107f*(1-Pull));
        }
    }
}
