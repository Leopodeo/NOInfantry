using UnityEngine;
using UnityEngine.Rendering;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        // Receiver-space lens seats. These are also the sight-picture mask
        // and eye-relief references used during the change of aiming point.
        static readonly Vector3 prismEye=P(0,.093f,.165f),longEye=P(0,.087f,.101f);
        internal static Vector3 DotEye=>P(0,.1415f,.209f);
        internal static Vector3 Ocular(Member m)=>m.Role==Role.Sniper?longEye:prismEye;
        internal static float Aperture(Member m)=>m.Role==Role.Sniper?.024f:.0172f;

        // Shared by all roles, so the detailed close-up assemblies need not
        // be rebuilt and retained in every receiver, skin and handedness mesh.
        static readonly Mesh[] scopeBodies=new Mesh[3];
        internal static void FitGlassBody(Transform receiver,Member m)
        {
            bool sniper=m.Role==Role.Sniper;
            int id=sniper?VcsVisualMotion.Heavy(m)?2:1:0;
            string name=sniper?"Variable optic":"Prism and upper reflex";
            if(!scopeBodies[id])
            {
                var b=new MeshBuild();
                if(sniper)VariableBody(b,id==2);else PrismBody(b);
                var mesh=CloseMesh(b,name);
                mesh.UploadMeshData(true);
                scopeBodies[id]=mesh;
            }
            var go=new GameObject("VCS / "+name){layer=receiver.gameObject.layer};
            go.transform.SetParent(receiver,false);
            go.AddComponent<MeshFilter>().sharedMesh=scopeBodies[id];
            var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=HandMaterial;
            r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;
            r.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
        }

        // All turned and milled profiles below are in millimetres. Each row
        // in a turned contour supplies the finish of the face to the next row.
        // Return through the bore instead of stacking capped cylinders across
        // the eye. The high segment count is reserved for the near ocular.
        static Vector3 MM(float x,float y,float z)=>P(x*.001f,y*.001f,z*.001f);
        static void Turned(MeshBuild b,float height,int steps,
            params (float r,float z,int finish)[] profile)
        {
            var a=Vector3.right;
            for(int i=1;i<=steps;i++)
            {
                float t=2*Mathf.PI*i/steps;
                var c=i==steps?Vector3.right:P(Mathf.Cos(t),Mathf.Sin(t),0);
                Vector3 At(int n,Vector3 unit)=>MM(unit.x*profile[n].r,height+unit.y*profile[n].r,profile[n].z);
                for(int n=0;n<profile.Length;n++)
                {
                    int m=n+1==profile.Length?0:n+1;
                    b.Quad(At(n,a),At(n,c),At(m,c),At(m,a),profile[n].finish);
                }
                a=c;
            }
        }

        // Cross-section of a forged part, anticlockwise in the rear view.
        static void Milled(MeshBuild b,float back,float front,int face,int edge,
            params (float x,float y)[] section)
        {
            Vector3 At(int n,float z)=>MM(section[n].x,section[n].y,z);
            for(int i=0;i<section.Length;i++)
            {
                int j=(i+1)%section.Length;
                b.Quad(At(i,back),At(j,back),At(j,front),At(i,front),edge);
                if(i==0||j==0)continue;
                b.Tri(At(0,back),At(j,back),At(i,back),face);
                b.Tri(At(0,front),At(i,front),At(j,front),face);
            }
        }

        // Axis points out of the seat. The outer step embeds in the surrounding
        // casting while the six-sided socket is recessed in a dark head.
        static void SocketCap(MeshBuild b,Vector3 centre,Vector3 axis,float r)
        {
            var h=axis*r;
            b.Cylinder(centre-h*.45f,centre+h*.12f,r,15,12);
            b.Frustum(centre+h*.10f,centre+h*.29f,r*.87f,r*.72f,10,12);
            b.Cylinder(centre+h*.28f,centre+h*.31f,r*.43f,15,6);
        }

        // Shallow knurling cut across the drum in two directions. Angular
        // flutes break the specular response at grazing angles. The circumferential
        // grooves cross them, so the grip has real relief in silhouette.
        static void Drum(MeshBuild b,Vector3 bottom,Vector3 axis,
            float radius,float length,int teeth,int bands,bool scale)
        {
            float r=radius*.001f,h=length*.001f;
            Vector3 Point(float t)=>bottom+axis*h*t;
            b.Frustum(Point(-.08f),Point(.04f),r*.84f,r*.94f,2,32);
            b.Cylinder(Point(.03f),Point(.95f),r*.939f,15,36);
            b.Frustum(Point(.947f),Point(1),r*.968f,r*.89f,2,36);
            b.Cylinder(Point(.998f),Point(1.015f),r*.66f,1,24);
            b.Cylinder(Point(1.012f),Point(1.02f),r*.30f,2,20);
            var zero=Vector3.back;
            var side=Vector3.Cross(axis,zero);
            Vector3 Along(float turn)=>zero*Mathf.Cos(turn*2*Mathf.PI)+side*Mathf.Sin(turn*2*Mathf.PI);
            float first=scale?.275f:.055f;
            if(scale)
            {
                b.Cylinder(Point(.035f),Point(first),r*.967f,2,40);
                for(int n=-12;n<=12;n++)
                {
                    var normal=Along(n/40f);var tangent=Vector3.Cross(axis,normal);
                    float high=n%5==0?.173f:.095f;
                    Etch(b,Point(first-.036f-high*.5f)+normal*(r*.969f),
                        -tangent*(n==0?.00085f:.00045f),axis*(high*h),n==0?9:n%5==0?14:12);
                }
            }
            float stride=(.95f-first)/bands;
            for(int i=0;i<teeth;i++)
            {
                Vector3 p=Along(i/(float)teeth)*r*.932f,q=Along((i+.20f)/teeth)*r;
                Vector3 s=Along((i+.820f)/teeth)*r,t=Along((i+1f)/teeth)*r*.932f;
                for(int band=0;band<bands;band++)
                {
                    var a=Point(first+stride*(band+.04f));var c=Point(first+stride*(band+.932f));
                    b.Quad(a+p,a+q,c+q,c+p,15);
                    b.Quad(a+q,a+s,c+s,c+q,2);
                    b.Quad(a+s,a+t,c+t,c+s,15);
                    b.Quad(a+p,a+t,a+s,a+q,2);
                    b.Quad(c+p,c+q,c+s,c+t,1);
                }
            }
        }

        // Each rail shoulder is held by two captive socket screws.
        static void ScopeShoe(MeshBuild b,float z0,float z1,bool longBody=false)
        {
            float mid=(z0+z1)*.5f,length=z1-z0;
            float camZ=z0+(longBody?10:27);
            Milled(b,z0,z1,2,2,(16,44.7f),(18,46),(18,51),(15,54),(-15,54),(-18,51),(-18,46),(-16,44.7f));
            for(int s=-1;s<=1;s+=2)
            {
                b.BevelBox(MM(s*18.6f,45.2f,mid),MM(6.6f,11.8f,length-3),2,.00135f);
                b.BevelBox(MM(s*16.5f,40.5f,mid),MM(7.7f,3.8f,length-4),1,.00085f);
                b.Box(MM(s*21.84f,47.5f,mid),MM(.38f,.84f,length-12),15);
                for(int j=0;j<2;j++)
                {
                    var p=MM(s*21,46,j==0?camZ:z1-11);
                    var axis=Vector3.right*s;
                    b.Cylinder(p-axis*.001f,p+axis*.0032f,.0062f,2,12);
                    SocketCap(b,p+axis*.0032f,axis,.00435f);
                }
            }
            for(int side=-1;side<=1;side+=2)
                Stud(b,MM(side*12.3f,49.4f,z0),.00204f);
        }
    }
}
