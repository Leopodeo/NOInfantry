using UnityEngine;

namespace NOInfantry.Squads
{
    // Share the same revolved profiles, welds and lettering as the 120.
    // Keep the gun-specific pivots and geometry separate.
    internal sealed partial class CannonModel
    {
        internal static void Profile(MeshBuild b,Vector3 c,Vector3 axis,int sides,
            params (float position,float radius,int paint)[] points)=>Turn(b,c,axis,sides,points);
        internal static void Wire(MeshBuild b,float r,int col,Vector3 a,Vector3 t,Vector3 v,Vector3 d)
            =>Cable(b,r,col,a,t,v,d);
        internal static void Mark(MeshBuild b,string s,Vector3 c,Vector3 right,Vector3 up,float h,int col,float r)
            =>Stamp(b,s,c,right,up,h,col,r);
        internal static void Cast(MeshBuild b,Vector3 c,Vector3 right,Vector3 up,float depth,float lip,
            int col,int edge,params (float u,float v)[] points)=>Casting(b,c,right,up,depth,lip,col,edge,points);
    }

    internal sealed partial class DirectModel
    {
        static void Text(MeshBuild b,string s,Vector3 c,float h,int col=14,float radius=0)
            =>CannonModel.Mark(b,s,c,X,Y,h,col,radius);
        static void Top(MeshBuild b,string s,Vector3 c,float h,int col=14,float radius=0)
            =>CannonModel.Mark(b,s,c,X,Z,h,col,radius);
        static void Ring(MeshBuild b,Vector3 back,Vector3 front,float ro,float ri,int paint,int inner=15,int n=24)
            =>EquipmentGeometry.Ring(b,back,front,ro,ri,paint,inner,n);
        static void Bolt(MeshBuild b,Vector3 at,Vector3 axis,float r=.008f,int color=10)
        {
            b.Cylinder(at-axis*r*.12f,at+axis*r*.16f,r*1.14f,2,12);
            b.Cylinder(at+axis*r*.14f,at+axis*r*.67f,r*.9f,color,6);
            b.Cylinder(at+axis*r*.667f,at+axis*r*.682f,r*.42f,15,6);
        }
        static void Plate(MeshBuild b,Vector3 center,string name,float width,float height,int color=14)
        {
            b.BevelBox(center,P(width,height,.007f),10,.0025f);
            b.Box(center-Z*.0037f,P(width-.006f,height-.006f,.0009f),15);
            Text(b,name,center-Z*.0045f,Mathf.Min(height*.58f,(width-.024f)/(.77f*name.Length)),color);
            float r=Mathf.Min(.003f,height*.096f);
            for(int s=-1;s<=1;s+=2)
            {
                var p=center+X*(s*(width*.5f-.0065f))-Z*.004f;
                b.Cylinder(p,p-Z*.0014f,r,6,9);
                b.Box(p-Z*.0015f,P(r*1.28f,r*.32f,.0005f),15,Quaternion.Euler(0,0,s*26));
            }
        }
        static void Rod(MeshBuild b,Vector3 a,Vector3 d,float r,int col=1)
        {
            var axis=(d-a).normalized;
            b.Cylinder(a,d,r,col,16);
            b.Cylinder(a-axis*r*.15f,a+axis*r*.75f,r*1.21f,10,16);
            b.Cylinder(d-axis*r*.72f,d+axis*r*.15f,r*1.21f,10,16);
        }
        static void Grip(MeshBuild b,Vector3 center,Vector3 axis,float length,float r,int trim=9)
        {
            float h=length*.5f;
            CannonModel.Profile(b,center,axis,18,(-h,0,10),(-h,r*.81f,10),
                (-h+.004f,r*1.06f,10),(-h+.011f,r*1.06f,trim),(-h+.014f,r,2),
                (h-.014f,r,2),(h-.011f,r*1.06f,2),(h-.004f,r*1.06f,10),(h,r*.78f,10),(h,0,10));
            for(int i=1;i<=9;i++)
            {
                var p=center+axis*Mathf.Lerp(-h+.012f,h-.012f,.1f*i);
                b.Cylinder(p-axis*.0009f,p+axis*.0009f,r+.0008f,15,16);
            }
        }
        // A flexible insulated cable with crimp collars, kept away from
        // operator contacts. End lengths are tangent to their sockets.
        static void Loom(MeshBuild b,Vector3 a,Vector3 t,Vector3 v,Vector3 d,float r=.006f,int color=2)
        {
            CannonModel.Wire(b,r,color,a,t,v,d);
            var f=(t-a).normalized;
            var g=(v-d).normalized;
            b.Cylinder(a,a+f*r*2.35f,r*1.67f,10,10);
            b.Cylinder(d,d+g*r*2.35f,r*1.67f,10,10);
            b.Cylinder(a+f*r*2.1f,a+f*r*3.1f,r*1.29f,2,10);
            b.Cylinder(d+g*r*2.1f,d+g*r*3.1f,r*1.29f,2,10);
        }
        static void Gauge(MeshBuild b,Vector3 p,float r,string name)
        {
            CannonModel.Profile(b,p,Z,32,(-.005f,r*.9f,10),(-.003f,r,6),
                (.004f,r,10),(.022f,r*.85f,2),(.026f,0,10));
            b.Cylinder(p-Z*.0042f,p+Z*.013f,r*.907f,15,32);
            for(int j=0;j<=20;j++)
            {
                var q=Quaternion.AngleAxis(123-j*12.3f,Z);
                bool major=j%5==0;
                b.Box(p+q*Y*(r*(major?.668f:.739f))-Z*.0045f,
                    P(r*(major?.048f:.026f),r*(major?.283f:.136f),.0005f),j<4?9:14,q);
            }
            Text(b,name,p-Y*r*.48f-Z*.0047f,r*.22f,12);
        }
        static void Needle(MeshBuild b,float r)
        {
            b.Cylinder(Z*-.008f,Z*-.005f,r*.122f,8,14);
            b.Box(P(0,.248f*r,-.006f),P(.044f*r,.99f*r,.001f),14);
            b.Box(P(0,.636f*r,-.0065f),P(.052f*r,.23f*r,.001f),9);
        }
        static void Bearing(MeshBuild b,Vector3 p,Vector3 axis,float r)
        {
            CannonModel.Profile(b,p,axis,28,(-r*.36f,r*.89f,1),(-r*.21f,r,1),(-.006f,r,1),
                (0,r*.92f,0),(0,r*.74f,0),(.002f,r*.73f,2),(.002f,r*.55f,2),
                (.009f,r*.50f,10),(.009f,r*.32f,10),(.012f,r*.30f,6),(.012f,0,10));
            EquipmentGeometry.Fasteners(b,p,axis,r*.838f,r*.067f,8,10);
            Bolt(b,p+axis*.012f,axis,r*.14f);
        }
        static void Reflector(MeshBuild b,Vector3 p,float r,int paint=1)
        {
            // The centre is a real aperture. Through it the live HUD, target
            // and simulated tracers stay on the weapon's sight axis.
            Ring(b,p-Z*.017f,p+Z*.022f,r,r*.86f,paint,2,36);
            Ring(b,p-Z*.02f,p-Z*.0165f,r*.95f,r*.85f,10,2,36);
            for(int i=0;i<4;i++)
            {
                var q=Quaternion.AngleAxis(90*i,Z);
                b.Box(p+q*Y*(r*.75f)-Z*.016f,P(.0019f,.22f*r,.0014f),i==2?9:14,q);
            }
        }
        // Sidewall, bottleneck, primer and rim are distinct, including the
        // hollow neck of an expelled casing. Both use the same local datum.
        static void Cartridge(MeshBuild b,float scale,bool live)
        {
            float s=scale;
            CannonModel.Profile(b,Vector3.zero,Z,12,
                (-.078f*s,0,8),(-.078f*s,.0136f*s,8),(-.076f*s,.0145f*s,8),
                (-.073f*s,.0145f*s,8),(-.073f*s,.0122f*s,8),(-.070f*s,.0122f*s,5),
                (-.068f*s,.0144f*s,8),(.014f*s,.0131f*s,8),(.022f*s,.011f*s,5),
                (.03f*s,.011f*s,8),(.03f*s,.0098f*s,8),(.011f*s,.0098f*s,15),(.011f*s,0,15));
            b.Cylinder(-Z*.0788f*s,-Z*.0778f*s,.006f*s,10,11);
            b.Cylinder(-Z*.0794f*s,-Z*.0784f*s,.0046f*s,live?5:15,10);
            if(!live)return;
            CannonModel.Profile(b,Vector3.zero,Z,12,(.025f*s,.0096f*s,6),(.038f*s,.0101f*s,0),
                (.043f*s,.0101f*s,9),(.048f*s,.0098f*s,0),(.064f*s,.0074f*s,0),(.076f*s,.0026f*s,5),(.078f*s,0,5));
            for(int j=0;j<2;j++)
            {
                float u=(-.055f+j*.047f)*s;
                b.Cylinder(Z*u,Z*(u+.012f*s),.0154f*s,10,12);
                b.Box(P(-.013f*s,0,u+.006f*s),P(.012f*s,.012f*s,.009f*s),2);
            }
        }
        static void Controls(MeshBuild b,Vector3 g,float width,Vector3 anchor,bool triggers)
        {
            var hub=g+P(0,-.071f,.043f);
            b.Cylinder(hub-X*width,hub+X*width,.018f,1,16);
            b.Beam(hub,anchor,.048f,1);
            b.BevelBox(hub,P(.085f,.06f,.065f),10,.009f);
            Bolt(b,hub-Z*.032f,-Z,.012f);
            for(int s=-1;s<=1;s+=2)
            {
                var hand=g+X*(s*width);
                Grip(b,hand,Y,.146f,.0215f,s<0?1:9);
                b.Cylinder(hand-Y*.072f,hub+X*(s*width),.016f,1,16);
                b.Cylinder(hand+Y*.068f,hand+Y*.085f,.021f,10,16);
                b.Cylinder(hand+Y*.085f,hand+Y*.09f,.013f,s>0&&triggers?9:2,16);
                b.Beam(hand+P(0,.078f,.006f),hand+P(0,.066f,.065f),.023f,1);
                if(triggers)
                {
                    b.Beam(hand+P(0,.059f,.054f),hand+P(0,.012f,.044f),.011f,2);
                    b.Beam(hand+P(0,.012f,.044f),hand+P(0,.008f,.061f),.011f,2);
                }
                Loom(b,hand+P(0,.068f,.061f),hand+P(0,.043f,.151f),
                    hand+P(-s*.055f,-.062f,.171f),hub+P(s*.022f,0,.033f));
            }
        }
        static void Pedestal(MeshBuild b,float height,float outer,float width)
        {
            CannonModel.Profile(b,Vector3.zero,Y,32,(-height,outer,1),(-height+.025f,outer,1),
                (-height+.03f,.87f*outer,0),(-.196f,.139f,1),(-.175f,.144f,10),
                (-.161f,.144f,10),(-.157f,0,2));
            EquipmentGeometry.Fasteners(b,Y*(-height+.025f),Y,.936f*outer,.008f,16,10);
            b.BevelBox(P(0,-.177f,0),P(width*2,.087f,.235f),1,.023f);
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*width;
                b.BevelBox(P(x,-.09f,0),P(.046f,.235f,.168f),0,.017f);
                b.Beam(P(x,-.175f,-.082f),P(x,0,-.022f),.049f,1);
                b.Cylinder(P(x,0,0),P(x-s*.089f,0,0),.057f,10,24);
                Bearing(b,P(x+s*.033f,0,0),X*s,.079f);
                Bolt(b,P(x,-.14f,-.085f),-Z,.013f);
            }
        }
    }
}
