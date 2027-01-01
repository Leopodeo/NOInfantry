using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // Shared presentation only. The hand pose, live aircraft and encyclopedia
    // use the same local datum and none of these parts add physics or scripts.
    internal static partial class FpvQuadArt
    {
        static Mesh chassis,positive,negative,middle,distant;
        static Mesh MeshOf(ref Mesh cache,string name,System.Action<MeshBuild> build)
        {
            if(cache)return cache;
            var m=new MeshBuild();
            build(m);
            var mesh=m.Finish("FPV / "+name);
            Map(mesh);
            return cache=mesh;
        }
        internal static Transform Create(Transform parent,bool flight=false)
        {
            var frame=new GameObject("FPV / carbon chassis").transform;
            frame.SetParent(parent,false);
            var paint=Finish();
            MeshRenderer Part(string name,Vector3 pos,Mesh mesh)
            {
                var part=ModelAssets.MeshObject(name,frame,pos,mesh);
                part.sharedMaterial=paint;
                return part;
            }
            var close=flight?new Renderer[5]:null;
            var body=Part("Airframe",Vector3.zero,MeshOf(ref chassis,"cut laminate",Body));
            if(flight)close[0]=body;
            for(int i=0;i<4;i++)
            {
                var rotor=Part("Rotor "+i,Hub(i),i==0||i==3?
                    MeshOf(ref positive,"rotor R",m=>Rotor(m,1)):
                    MeshOf(ref negative,"rotor L",m=>Rotor(m,-1)));
                rotor.transform.localRotation=Quaternion.Euler(0,i*24f,0);
                if(flight)close[i+1]=rotor;
            }
            if(!flight)return frame;
            var mid=Part("Airframe mid",Vector3.zero,MeshOf(ref middle,"mid",m=>Simple(m,false)));
            var far=Part("Silhouette",Vector3.zero,MeshOf(ref distant,"far",m=>Simple(m,true)));
            far.shadowCastingMode=ShadowCastingMode.Off;
            var lod=frame.gameObject.AddComponent<LODGroup>();
            lod.SetLODs(new[]{new LOD(.058f,close),new LOD(.010f,new Renderer[]{mid}),
                new LOD(.00005f,new Renderer[]{far})});
            lod.RecalculateBounds();
            return frame;
        }
        static Vector3 V(float x,float y,float z)=>new Vector3(x,y,z)*.001f;
        static Vector3 Hub(int i)=>V(i%2==0?178:-178,52,i<2?151:-151);
        static void Body(MeshBuild m)
        {
            Frame(m); Optics(m); Power(m);
            for(int i=0;i<4;i++)Arm(m,i);
        }
        // The rails and individual bridges leave the electronics visible
        // through open slots. Each vertical runs between the two rails.
        static void Frame(MeshBuild m)
        {
            m.BevelBox(V(0,-29,-6),V(96,7,231),Carbon,.002f);
            m.BevelBox(V(0,-19,-7),V(90,5,157),Carbon,.0015f);
            m.BevelBox(V(0,26,-18),V(65,5,175),Carbon,.0015f);
            for(int s=-1;s<=1;s+=2)
            {
                m.BevelBox(V(41*s,26,-5),V(14,6,226),Carbon,.002f);
                m.Box(V(0,26,s*81-11),V(84,5,15),Carbon);
                for(int p=-1;p<=1;p+=2)
                {
                    var c=V(41*s,0,94*p-6);
                    m.Cylinder(c+V(0,-26,0),c+V(0,24,0),.0053f,Gunmetal,10);
                    m.Cylinder(c+V(0,13,0),c+V(0,22,0),.0058f,Ochre,10);
                    m.Cylinder(c+V(0,28,0),c+V(0,31,0),.005f,Steel,8);
                    m.Cylinder(c+V(0,31,0),c+V(0,31.3f,0),.0025f,Rubber,6);
                    var standoff=V(29*s,0,44*p-14);
                    m.Cylinder(standoff+V(0,-17,0),standoff+V(0,21,0),.003f,Steel,7);
                }
            }
            for(int j=0;j<2;j++)
            {
                int y=j*16-10;
                m.BevelBox(V(0,y,-14),V(70,4,125),Board,.0012f);
                m.Box(V(0,y+6,-21),V(43,9,83),Polymer);
                for(int s=-1;s<=1;s+=2)
                {
                    for(int i=0;i<5;i++)
                    {
                        m.Box(V(31*s,y+4,18*i-51),V(7,5,12),Rubber);
                        m.Box(V(34*s,y+2,18*i-51),V(3,3,7),Steel);
                    }
                    m.Box(V(33*s,y+6,37),V(7,9,16),Bone);
                    m.Box(V(36*s,y+6,37),V(3,4,12),Polymer);
                }
            }
            for(int s=-1;s<=1;s+=2)
            {
                // Flexible antenna roots and short sleeves, clear of the rotor arcs.
                var a=V(18*s,-4,-106);var b=V(31*s,92,-170);
                m.Cylinder(a,b,.0038f,Rubber,8);
                m.Cylinder(a,a+(b-a)*.31f,.006f,Gunmetal,8);
                m.Cylinder(b-(b-a)*.245f,b,.009f,Polymer,10);
                m.Cylinder(b-(b-a)*.055f,b-(b-a)*.027f,.0095f,Ochre,10);
            }
            m.BevelBox(V(0,-3,-102),V(64,39,23),Carbon,.005f);
            m.Box(V(0,-2,-114),V(48,9,3),Gunmetal);
            for(int i=-2;i<=2;i++)m.Box(V(8*i,-2,-116),V(5,5,2),i==0?Red:Rubber);
        }
        static void Optics(MeshBuild m)
        {
            m.BevelBox(V(0,4,87),V(59,49,42),Polymer,.007f);
            for(int s=-1;s<=1;s+=2)
            {
                m.BevelBox(V(31*s,5,92),V(6,43,59),Carbon,.0025f);
                m.Box(V(35*s,17,93),V(4,8,50),Gunmetal);
                m.Cylinder(V(28*s,7,95),V(38*s,7,95),.008f,Steel,12);
                m.Cylinder(V(37*s,7,95),V(39*s,7,95),.0045f,Polymer,6);
                m.BevelBox(V(33*s,-17,108),V(15,15,34),Rubber,.004f);
                m.Box(V(33*s,-16,125),V(10,4,2),Ochre);
            }
            m.BevelBox(V(0,-20,113),V(63,12,23),Carbon,.003f);
            Vector3 P(float z)=>V(0,9,z);
            m.Cylinder(P(104),P(119),.022f,Gunmetal,20);
            m.Cylinder(P(114),P(130),.023f,Rubber,24);
            m.Cylinder(P(119),P(121),.0235f,Ochre,24);
            m.Frustum(P(130),P(135),.023f,.0205f,Polymer,24);
            m.Cylinder(P(135),P(136),.018f,Gunmetal,24);
            m.Frustum(P(136),P(139),.0165f,.012f,Lens,24);
            m.Frustum(P(139),P(140),.012f,.008f,Rubber,20);
            m.Cylinder(V(-5,17,138.9f),V(-5,17,139.5f),.0027f,Sky,10);
            m.Cylinder(V(-1,15,139.4f),V(-1,15,140.1f),.0014f,Bone,8);
        }
        // One continuous faceted strap, including the back and the underside.
        static void Band(MeshBuild m,float x,float y,float h,float z,float w,int swatch,float b=6)
        {
            var line=new[]{V(x,y-h+b,z),V(x,y+h-b,z),V(x-b,y+h,z),V(b-x,y+h,z),
                V(-x,y+h-b,z),V(-x,y-h+b,z),V(b-x,y-h,z),V(x-b,y-h,z)};
            var edge=V(0,0,w*.5f);
            for(int i=0;i<8;i++)
            {
                var a=line[i];var c=line[(i+1)&7];
                m.Quad(a-edge,c-edge,c+edge,a+edge,swatch);
                if(w<=2)continue;
                var inside=V(0,y,z);
                var u=a+(inside-a)*.084f;
                var v=c+(inside-c)*.084f;
                m.Quad(a+edge,c+edge,v+edge,u+edge,swatch);
                m.Quad(u-edge,v-edge,c-edge,a-edge,swatch);
            }
        }
        // Sweep one continuous cable along a curved centre line. The ring
        // normals follow the tangent and keep every joint watertight.
        static void Cable(MeshBuild m,int s)
        {
            int paint=s>0?Red:Rubber;
            var a=V(10*s,57,-95);var b=V(11*s,60,-155);
            var c=V(8*s,9,-146);var d=V(8*s,10,-109);
            const int sides=9;
            var ring=new Vector3[sides*2];
            for(int j=0;j<=12;j++)
            {
                float u=j/12f,v=1-u;
                var center=a*(v*v*v)+b*(3*u*v*v)+c*(3*u*u*v)+d*(u*u*u);
                var tangent=((b-a)*(v*v)+(c-b)*(2*v*u)+(d-c)*(u*u)).normalized;
                var x=Vector3.Cross(tangent,Vector3.right).normalized;
                var y=Vector3.Cross(tangent,x);
                int k=(j%2)*sides,prev=sides-k;
                for(int r=0;r<sides;r++)
                {
                    float t=r*2*Mathf.PI/sides;
                    ring[k+r]=center+x*(.004f*Mathf.Cos(t))+y*(.004f*Mathf.Sin(t));
                }
                if(j==0)continue;
                for(int r=0;r<sides;r++)
                {
                    int next=(r+1)%sides;
                    m.Quad(ring[prev+r],ring[prev+next],ring[k+next],ring[k+r],paint);
                }
            }
            m.Cylinder(V(10*s,57,-102),a,.0065f,Polymer,10);
        }
        static void Power(MeshBuild m)
        {
            m.BevelBox(V(0,55,-16),V(76,51,156),Pack,.006f);
            m.BevelBox(V(0,55,-90),V(73,48,15),Carbon,.005f);
            m.BevelBox(V(0,55,59),V(73,48,14),Polymer,.005f);
            m.Box(V(0,80.8f,-16),V(57,1,49),Polymer);
            // Unbranded charge label with a row of individual contact bars.
            m.Box(V(-19,81.6f,-17),V(6,1,34),Ochre);
            m.Box(V(4,81.6f,-4),V(29,1,3),Bone);
            for(int j=0;j<5;j++)m.Box(V(j*6-8,81.6f,-20),V(4,1,18),j<4?Steel:Gunmetal);
            m.BevelBox(V(0,-71,-4),V(87,79,224),Sleeve,.015f);
            m.BevelBox(V(0,-71,102),V(80,72,17),Gunmetal,.006f);
            m.BevelBox(V(0,-71,-113),V(78,70,17),Polymer,.006f);
            m.BevelBox(V(0,-71,-122),V(64,54,4),Carbon,.0012f);
            m.Box(V(0,-66,-124.4f),V(39,20,1),Rubber);
            m.Box(V(-14,-66,-125),V(3,14,1),Ochre);
            for(int k=0;k<8;k++)
                m.Box(V(k*3-8,-66,-125),V((k%3==0)?2:1,12,1),Steel);
            for(int k=0;k<3;k++)
                m.Box(V(0,-82-5*k,-124),V(38-5*k,2.4f,3),Gunmetal);
            for(int s=-1;s<=1;s+=2)
            {
                for(int j=-1;j<=1;j+=2)
                {
                    var mount=V(25*s,-71+20*j,-124);
                    m.Cylinder(mount,mount+V(0,0,-1.7f),.0033f,Gunmetal,8);
                    m.Cylinder(mount+V(0,0,-1.7f),mount+V(0,0,-2),.0018f,Rubber,6);
                }
                int z=s*44-16;
                Band(m,40,53,30,z,21,Webbing);
                Band(m,40.5f,53,30.5f,z-8,1.3f,Pack);
                Band(m,40.5f,53,30.5f,z+8,1.3f,Pack);
                m.Box(V(19,84,z),V(12,3,25),Polymer);
                m.Box(V(19,85.6f,z),V(7,1,20),Webbing);
                m.Box(V(19,86,z),V(2,2,24),Gunmetal);
                for(int j=0;j<7;j++)m.Box(V(j*5-24,83.5f,z+6),V(3,.8f,1),Bone);
                int t=s*56-4;
                Band(m,45,-71,41,t,23,Rubber,16);
                m.Box(V(45*s,-69,t),V(3,22,27),Gunmetal);
                m.Box(V(47*s,-69,t),V(2,14,21),Rubber);
                Cable(m,s);
            }
            m.BevelBox(V(0,11,-119),V(31,15,14),Ochre,.0025f);
        }
        static void Arm(MeshBuild m,int i)
        {
            var h=Hub(i);
            int sx=i%2==0?1:-1,sz=i<2?1:-1;
            var a=V(26*sx,-22,38*sz);
            var b=h+V(0,-74,0);
            var q=Quaternion.LookRotation(b-a);
            var side=q*Vector3.right;
            var up=V(0,5,0);
            // Tapered laminated stock. Chamfer the exposed ends at the motor pad.
            Vector3 At(float t)=>a+(b-a)*t;
            void Lamina(float start,float end,float left,float right)
            {
                var p=At(start)-side*left;var r=At(start)+side*left;
                var s=At(end)+side*right;var t=At(end)-side*right;
                m.Quad(p+up,t+up,s+up,r+up,Carbon);
                m.Quad(p-up,r-up,s-up,t-up,Carbon);
                m.Quad(p-up,t-up,t+up,p+up,Gunmetal);
                m.Quad(r-up,r+up,s+up,s-up,Gunmetal);
            }
            Lamina(0,.27f,.023f,.015f);Lamina(.27f,.86f,.015f,.012f);Lamina(.86f,1,.012f,.022f);
            for(int wire=-1;wire<=1;wire++)
            {
                var p=side*(wire*.005f)+V(0,7,0);
                var from=At(.115f)+p;var to=At(.824f)+p;
                m.Cylinder(from,At(.03f)+p+V(0,15,0),.0025f,Rubber,6);
                m.Cylinder(from,to,.0025f,wire==1?Red:Rubber,6);
                m.Cylinder(to,b+p+V(0,6,0),.0025f,Rubber,6);
            }
            for(int j=0;j<2;j++)
            {
                var tie=At(.305f+j*.405f)+V(0,2,0);
                m.Box(tie,V(33-j*3,17,11),Polymer,q);
                m.Box(tie+V(0,9,0),V(25-j*4,2,4),Sleeve,q);
            }
            m.Cylinder(b-up,b+up,.026f,Carbon,14);
            m.Cylinder(b+V(0,-11,0),b-up,.024f,Rubber,14);
            for(int j=0;j<4;j++)
            {
                var p=b+Quaternion.Euler(0,j*90+45,0)*V(0,-11,13);
                m.Cylinder(p-V(0,2,0),p,.004f,Gunmetal,6);
            }
            // Segmented bell above a copper stator. Narrow vents reveal the
            // inner ring instead of painting black stripes on the housing.
            Vector3 C(float y)=>b+V(0,y+22,0);
            m.Cylinder(C(-17),C(-9),.0215f,Polymer,14);
            m.Cylinder(C(-9),C(-6),.022f,Steel,14);
            m.Cylinder(C(-6),C(12),.0185f,Copper,20);
            for(int j=0;j<10;j++)
            {
                var qj=Quaternion.Euler(0,j*36,0);
                m.Box(C(2)+qj*V(0,0,20),V(6,17,5),Polymer,qj);
            }
            m.Cylinder(C(10),C(27),.023f,Gunmetal,20);
            m.Cylinder(C(13),C(16),.0235f,sz==1?Ochre:Steel,20);
            m.Frustum(C(27),C(33),.023f,.018f,Polymer,20);
            m.Cylinder(C(33),C(36),.013f,Steel,12);
            m.Cylinder(C(36),C(46),.010f,Rubber,12);
        }
        static void Rotor(MeshBuild m,int hand)
        {
            m.Cylinder(V(0,-7,0),V(0,6,0),.013f,Smoke,16);
            m.Cylinder(V(0,6,0),V(0,13,0),.008f,Steel,6);
            m.Cylinder(V(0,13,0),V(0,14,0),.004f,Rubber,8);
            for(int j=0;j<3;j++)
            {
                var q=Quaternion.Euler(0,j*120,0);
                Vector3 a=Vector3.zero,b=Vector3.zero,c=Vector3.zero,d=Vector3.zero;
                void Station(float r,float offset,float width,float rise,int paint=Smoke)
                {
                    var left=q*V(r,-rise*hand,offset*hand-width);
                    var right=q*V(r,rise*hand,offset*hand+width);
                    var top=V(0,1.3f,0);
                    var p=left+top;var l=right+top;var n=right-top;var t=left-top;
                    if(r>10)
                    {
                        m.Quad(a,b,l,p,paint);m.Quad(b,c,n,l,paint);
                        m.Quad(c,d,t,n,paint);m.Quad(d,a,p,t,paint);
                    }
                    a=p;b=l;c=n;d=t;
                }
                Station(9,0,6,3);Station(23,-1,9,4);Station(47,1,13,4);
                Station(75,4,14,3);Station(101,9,12,2);
                Station(107,11,11,2,Ochre);Station(115,15,8,1.6f);Station(119,17,4,1);
                m.Quad(a,b,c,d,Smoke);
            }
        }
        static void Simple(MeshBuild m,bool far)
        {
            m.Box(V(0,0,-3),V(94,59,228),Carbon);
            m.Box(V(0,55,-16),V(76,51,156),Pack);
            m.Box(V(0,-70,-4),V(87,82,224),Sleeve);
            if(!far)
            {
                m.Cylinder(V(0,9,108),V(0,9,138),.023f,Polymer,10);
                m.Cylinder(V(0,9,138),V(0,9,140),.016f,Lens,10);
                for(int s=-1;s<=1;s+=2)
                {
                    m.Box(V(0,53,44*s-16),V(80,60,21),Webbing);
                    m.Box(V(0,-68,56*s-4),V(90,87,23),Rubber);
                    m.Cylinder(V(18*s,-4,-106),V(31*s,92,-170),.006f,Rubber,5);
                }
            }
            for(int i=0;i<4;i++)
            {
                var h=Hub(i);
                var span=h-V(0,52,0);
                m.Box(span*.5f-V(0,22,0),V(30,14,236),Carbon,Quaternion.LookRotation(span));
                if(far)m.Box(h-V(0,39,0),V(46,84,46),Gunmetal);
                else
                {
                    m.Cylinder(h-V(0,83,0),h,.022f,Gunmetal,9);
                    m.Cylinder(h-V(0,39,0),h-V(0,32,0),.023f,i<2?Ochre:Steel,8);
                    for(int j=0;j<3;j++)
                    {
                        var q=Quaternion.Euler(0,i*24+120*j,0);
                        m.Box(h+q*V(58,0,0),V(117,4,19),Smoke,q);
                    }
                }
            }
        }
    }
}
