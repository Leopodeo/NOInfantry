using UnityEngine;

namespace NOInfantry.Squads
{
    // Geometry shared by native soldier skins and the optional shoulder camera.
    // Origin and forward axis come from the original rig's two bore locators.
    internal static partial class FieldWeapons
    {
        const int Steel=10,Black=2,Case=1,Inset=15,Bright=6;

        // A loft across two chamfered sections keeps the same swatch across
        // bends. The flat lands and the cut edges catch different lighting.
        static void Profile(MeshBuild b,Vector3 start,Vector3 finish,float w0,float h0,float w1,float h1,
            float chamfer,int surface,int sides=-1,bool vertical=false)
        {
            Vector3 Corner(int n,Vector3 center,float width,float height)
            {
                float x=width*.5f,y=height*.5f;
                float r=Mathf.Min(Mathf.Min(x,y)*.72f,chamfer);
                n&=7;
                float h=n<2||n>5?x:-x;
                float v=n<4?y:-y;
                if(n==0||n==3||n==4||n==7)v+=v>0?-r:r;
                else h+=h>0?-r:r;
                return center+(vertical?P(h,0,v):P(h,v,0));
            }
            for(int i=0;i<8;i++)
            {
                var a=Corner(i,start,w0,h0);
                var c=Corner(i+1,start,w0,h0);
                var d=Corner(i+1,finish,w1,h1);
                var e=Corner(i,finish,w1,h1);
                b.Quad(a,c,d,e,(i&1)==0&&sides>=0?sides:surface);
                b.Tri(start,c,a,surface);
                b.Tri(finish,e,d,surface);
            }
        }

        static void Furniture(MeshBuild b,Body style,int colour)
        {
            bool heavy=style==Body.Heavy;
            bool light=style==Body.Patrol||style==Body.Carbine;
            float width=heavy?.050f:.041f;
            // Shoulder pad, toe, comb and two independent slides. The opening
            // under the cheek piece goes all the way through the stock.
            Profile(b,P(0,-.027f,.001f),P(0,-.024f,.018f),width,.112f,width+.004f,.123f,.009f,Black);
            Profile(b,P(0,-.024f,.018f),P(0,-.024f,.025f),width+.004f,.123f,width-.001f,.113f,.01f,colour,Black);
            for(int j=0;j<7;j++)
            {
                var p=P(0,-.065f+.013f*j,.001f);
                b.Box(p,P(width+.001f,.005f,.004f),Inset);
            }
            Profile(b,P(0,-.002f,.021f),P(0,-.003f,.114f),width+.003f,.055f,.041f,.043f,.009f,colour,Case);
            Profile(b,P(0,.022f,.016f),P(0,.022f,.086f),width,.021f,width+.002f,.020f,.006f,Black);
            Profile(b,P(0,.022f,.086f),P(0,.014f,.125f),width+.002f,.020f,.038f,.012f,.004f,Black);
            b.Cylinder(P(0,-.003f,.113f),P(0,-.003f,.172f),.017f,Steel,12);
            b.Cylinder(P(0,-.003f,.149f),P(0,-.003f,.162f),.021f,Black,12);
            b.Cylinder(P(0,-.003f,.146f),P(0,-.003f,.148f),.0186f,Steel,12);
            float drop=light?.067f:.073f;
            for(int s=-1;s<=1;s+=2)
            {
                float x=s*.012f;
                b.Beam(P(x,-drop,.019f),P(x,-.018f,.114f),.0105f,colour);
                b.Beam(P(x,-drop+.006f,.019f),P(x,-.014f,.114f),.006f,Black);
                b.Beam(P(x,-.026f,.027f),P(x,-.057f,.042f),.009f,Case);
                for(int j=0;j<4;j++)
                {
                    var q=Quaternion.Euler(27,0,0);
                    b.Box(P(s*(width*.5f+.0001f),.002f,.036f+.012f*j),P(.0028f,.018f,.005f),Case,q);
                }
            }
            b.Box(P(0,-.028f,.105f),P(.026f,.010f,.042f),Black,Quaternion.Euler(-14,0,0));
            EquipmentGeometry.Ring(b,P(-.025f,-.0205f,.033f),P(.025f,-.0205f,.033f),.0085f,.0055f,Black,Inset,10);
            if(heavy)
            {
                b.Cylinder(P(0,-.032f,.037f),P(0,-.032f,.14f),.008f,Steel,10);
                b.Cylinder(P(0,-.032f,.059f),P(0,-.032f,.08f),.011f,Black,10);
                b.Beam(P(0,-.072f,.016f),P(0,-.032f,.095f),.011f,Case);
            }
        }

        static void TriggerAndWell(MeshBuild b,bool belt,bool heavy,int colour)
        {
            // Contoured front/back straps meet the original moving right hand.
            Vector3 At(float y)=>P(0,y,.1885f+(y+.081f)*.225f);
            Profile(b,At(-.039f),At(-.059f),.041f,.058f,.036f,.039f,.009f,Black,Case,true);
            Profile(b,At(-.059f),At(-.112f),.036f,.039f,.037f,.043f,.008f,Black,Case,true);
            Profile(b,At(-.112f),At(-.132f),.037f,.043f,.040f,.046f,.008f,Black,Case,true);
            Profile(b,At(-.132f),At(-.137f),.040f,.046f,.036f,.041f,.006f,Case,Black,true);
            for(int j=0;j<6;j++)
            {
                float y=-.069f-j*.0095f;
                b.Box(At(y),P(.038f,.002f,.031f),Case,Quaternion.Euler(13,0,0));
            }
            var a=P(0,-.065f,.207f);
            var d=P(0,-.074f,.226f);
            var e=P(0,-.074f,.249f);
            var f=P(0,-.064f,.261f);
            b.Beam(a,d,.006f,Case);b.Beam(d,e,.006f,Case);b.Beam(e,f,.006f,Case);
            b.Beam(f,P(0,-.043f,.262f),.006f,Case);
            b.Beam(P(0,-.043f,.229f),P(0,-.054f,.226f),.005f,Steel);
            b.Beam(P(0,-.054f,.226f),P(0,-.067f,.233f),.005f,Steel);
            float width=belt?.064f:heavy?.059f:.052f;
            float depth=belt||heavy?.102f:.085f;
            Profile(b,P(0,-.028f,.303f),P(0,-.060f,.303f),width+.002f,depth+.005f,width,depth,.006f,colour,Case,true);
            Profile(b,P(0,-.060f,.303f),P(0,-.070f,.303f),width,depth,width+.007f,depth+.008f,.006f,Black,Case,true);
            b.Box(P(0,-.0704f,.303f),P(width-.007f,.0011f,depth-.009f),Inset);
            for(int side=-1;side<=1;side+=2)
            {
                var p=P(side*(width*.5f+.00035f),-.045f,.311f);
                b.Box(p,P(.002f,.018f,depth*.53f),Black);
                for(int n=0;n<6;n++)b.Box(p+P(.001f*side,0,-.0175f+n*.007f),P(.0014f,.013f,.0035f),Case);
            }
        }

        static void ActionHousing(MeshBuild b,Body style,int panel)
        {
            bool mg=style==Body.Belt||style==Body.Light,heavy=style==Body.Heavy;
            float width=mg?.073f:heavy?.067f:.059f;
            float half=width*.5f;
            // Upper and lower halves meet around a real opening for the moving
            // action. The side bolt surface remains visible during recoil.
            Profile(b,P(0,.001f,.143f),P(0,.001f,.177f),width-.013f,.056f,width,.071f,.007f,Black,Case);
            Profile(b,P(0,.027f,.177f),P(0,.027f,.341f),width,.019f,width,.019f,.004f,Black,Case);
            Profile(b,P(0,-.018f,.177f),P(0,-.018f,.341f),width,.033f,width,.033f,.004f,Black,Case);
            b.Box(P(0,.008f,.259f),P(width-.019f,.023f,.164f),Inset);
            b.BevelBox(P(0,.008f,.1885f),P(width,.026f,.024f),Black,.003f);
            b.BevelBox(P(0,.008f,.319f),P(width,.026f,.046f),Black,.003f);
            Profile(b,P(0,.001f,.341f),P(0,.001f,.363f),width,.071f,.054f,.059f,.007f,panel,Case);
            Profile(b,P(0,-.029f,.162f),P(0,-.028f,.205f),width-.010f,.012f,width-.005f,.036f,.0042f,panel,Case);
            Profile(b,P(0,-.028f,.205f),P(0,-.029f,.349f),width-.005f,.036f,width-.005f,.034f,.005f,panel,Case);
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*half;
                b.Box(P(x-side*.006f,.009f,.248f),P(.0012f,.020f,.094f),Inset);
                b.Box(P(x+side*.001f,.020f,.250f),P(.003f,.004f,.101f),Steel);
                b.Box(P(x+side*.001f,-.002f,.250f),P(.004f,.003f,.101f),Case);
                b.BevelBox(P(x+side*.001f,.007f,.194f),P(.007f,.028f,.015f),panel,.002f);
                b.BevelBox(P(x+side*.001f,.007f,.302f),P(.007f,.029f,.018f),panel,.002f);
                for(int j=0;j<2;j++)
                {
                    var at=P(x,.001f,j==0?.176f:.329f);
                    b.Cylinder(at,at+Vector3.right*(.0028f*side),.0058f,Steel,10);
                    b.Cylinder(at+Vector3.right*(.0026f*side),at+Vector3.right*(.003f*side),.0028f,Inset,6);
                }
                var pivot=P(x,-.027f,.211f);
                b.Cylinder(pivot-Vector3.right*side*.004f,pivot+Vector3.right*side*.003f,.008f,Black,10);
                b.Cylinder(pivot+Vector3.right*side*.0025f,pivot+Vector3.right*side*.004f,.0043f,Steel,10);
                b.Box(pivot+P(side*.003f,.002f,-.013f),P(.005f,.006f,.027f),Black,Quaternion.Euler(9,0,0));
                b.Box(pivot+P(side*.006f,.0038f,-.018f),P(.001f,.0027f,.0065f),9);
            }
            b.Cylinder(P(-half-.004f,-.003f,.211f),P(-half-.004f,-.003f,.286f),.003f,Steel,8);
            b.BevelBox(P(-half-.003f,-.010f,.250f),P(.004f,.014f,.067f),Case,.0011f);
            b.Box(P(-half-.005f,-.010f,.250f),P(.001f,.0075f,.054f),Black);
            TriggerAndWell(b,mg,heavy,panel);
        }

        static float HandguardLength(Body style,float length)
        {
            bool mg=style==Body.Belt||style==Body.Light,heavy=style==Body.Heavy;
            float end=Mathf.Min(length-(style==Body.Patrol?.137f:heavy?.104f:.073f),
                heavy?.64f:mg?.536f:style==Body.Carbine?.446f:style==Body.Marksman?.566f:.501f);
            return Mathf.Max(.389f,end);
        }
        static float Handguard(MeshBuild b,Body style,float length,int panel)
        {
            bool heavy=style==Body.Heavy;
            float end=HandguardLength(style,length);
            // Slotted shroud. A stepped centre tube and a separate upper crest
            // are visible through each actual opening on both sides.
            b.Cylinder(P(0,0,.346f),P(0,0,end+.009f),heavy?.019f:.0138f,Black,12);
            b.Cylinder(P(0,.017f,.351f),P(0,.017f,end),.006f,Steel,9);
            Profile(b,P(0,.021f,.350f),P(0,.020f,end),.053f,.023f,.049f,.021f,.006f,panel,Case);
            Profile(b,P(0,-.019f,.352f),P(0,-.016f,end),.053f,.024f,.049f,.023f,.005f,panel,Case);
            int slots=Mathf.Max(1,Mathf.RoundToInt((end-.371f)/.033f));
            float step=(end-.364f)/slots;
            for(int side=-1;side<=1;side+=2)
            {
                for(int i=0;i<=slots;i++)
                {
                    float f=(float)i/slots,z=.358f+step*i;
                    var post=P(side*(.024f-.002f*f),.001f,z);
                    b.Box(post,P(.005f,.023f,.009f),panel,Quaternion.Euler(12,0,0));
                    b.Box(post+P(.0028f*side,.003f,0),P(.0012f,.012f,.002f),Case,Quaternion.Euler(12,0,0));
                    if(i<slots)b.Box(post+P(0,-.017f,step*.5f),P(.006f,.004f,step*.56f),Black);
                }
                b.BevelBox(P(side*.0245f,-.010f,end-.016f),P(.008f,.013f,.024f),Black,.002f);
                b.Cylinder(P(side*.025f,-.010f,end-.016f),P(side*.0293f,-.010f,end-.016f),.004f,Steel,8);
            }
            float stop=Mathf.Min(end-.014f,.459f);
            b.BevelBox(P(0,-.030f,(.352f+stop)*.5f),P(.034f,.009f,stop-.352f),Black,.002f);
            b.BevelBox(P(0,-.040f,.359f),P(.037f,.026f,.014f),Case,.004f);
            b.Box(P(0,.034f,(end+.154f)*.5f),P(.026f,.011f,end-.154f),Black);
            // Edge-lit top rail and small anti-glare grooves. Each rib is an
            // extruded profile with flat lands and short shoulders.
            for(float z=.169f;z<end-.005f;z+=.016f)
            {
                Profile(b,P(0,.0418f,z-.0046f),P(0,.0418f,z+.0046f),.035f,.0072f,.035f,.0072f,.002f,Black,Case);
                b.Box(P(0,.04545f,z),P(.030f,.00032f,.0063f),Steel);
            }
            return end;
        }

        // One continuous sight housing on the distant and nearby rifle.
        static void ReflexWindow(MeshBuild b)
        {
            Vector3 At(float x,float y,float z)=>P(x,.093f+y,.197f+z);
            Profile(b,At(0,-.044f,-.027f),At(0,-.044f,.061f),.041f,.011f,.041f,.011f,.002f,Black);
            b.Box(At(0,-.0378f,.019f),P(.045f,.006f,.095f),Steel);
            Profile(b,At(0,-.030f,-.028f),At(0,-.030f,.053f),.046f,.018f,.047f,.018f,.003f,Black);
            Profile(b,At(0,-.0205f,-.024f),At(0,-.0205f,.031f),.044f,.015f,.044f,.015f,.003f,Case);
            b.Box(At(0,-.027f,-.028f),P(.036f,.013f,.003f),Case);

            Vector3 Frame(int i,bool inner,float depth)
            {
                int q=(i/4)&3;
                float a=(q*90+i%4*30)*Mathf.Deg2Rad;
                float r=inner?.0038f:.0109f;
                float x=(q==1||q==2?-.0112f:.0112f)+r*Mathf.Cos(a);
                float y=(q>=2?-.0077f:.0077f)+r*Mathf.Sin(a);
                return At(x,y,depth+y*.075f);
            }
            for(int i=0;i<16;i++)
            {
                const float back=-.0138f,front=.0224f;
                void Edge(bool a,float z0,bool c,float z1,int swatch)=>
                    b.Quad(Frame(i,a,z0),Frame(i+1,a,z0),Frame(i+1,c,z1),Frame(i,c,z1),swatch);
                Edge(false,back,false,front,Black);
                Edge(false,front,true,front,Case);
                Edge(true,front,true,back,Inset);
                Edge(true,back,false,back,Black);
            }
            b.Cylinder(At(-.021f,-.028f,.0555f),At(.022f,-.028f,.0555f),.0128f,Black,10);
            b.Cylinder(At(-.029f,-.028f,.0555f),At(-.020f,-.028f,.0555f),.0136f,Case,10);
            b.Box(At(-.025f,-.042f,.009f),P(.007f,.009f,.064f),Black);
            b.Box(At(-.027f,-.042f,-.020f),P(.008f,.009f,.021f),Case);
            b.Box(At(-.025f,-.025f,.004f),P(.007f,.019f,.044f),Black);
            for(int i=-1;i<=1;i++)
                b.Box(At(-.028f,-.025f,.004f+i*.013f),P(.0034f,.012f,.0118f),Case);
            for(int i=0;i<2;i++)
            {
                var point=At(.024f,-.023f,-.005f+i*.019f);
                b.Cylinder(point,point+P(.003f,0,0),.007f,Steel,7);
            }
        }

        static void BarrelFurniture(MeshBuild b,Body style,float length,float end)
        {
            bool mg=style==Body.Belt||style==Body.Light,heavy=style==Body.Heavy;
            float cap=length-(heavy?.089f:style==Body.Patrol?.124f:mg?.047f:.051f);
            void Tube(float from,float to,float radius,int swatch,int sides=12)
            {
                if(to>from+.00005f)b.Cylinder(P(0,0,from),P(0,0,to),radius,swatch,sides);
            }
            Tube(end-.006f,cap+.004f,heavy?.018f:mg?.0154f:.011f,Black,14);
            Tube(end-.006f,end+.010f,.026f,Steel,12);
            Tube(end+.010f,end+.014f,.021f,Black,12);
            if(heavy)
            {
                for(int i=0;i<3;i++)
                {
                    float z=cap+i*.029f;
                    Profile(b,P(0,0,z),P(0,0,z+.011f),.078f,.057f,.078f,.057f,.007f,Black,Steel);
                    for(int side=-1;side<=1;side+=2)
                        b.Box(P(.033f*side,0,z-.001f),P(.006f,.038f,.003f),Steel);
                }
                for(int side=-1;side<=1;side+=2)
                {
                    b.Box(P(0,.026f*side,cap+.035f),P(.043f,.007f,.074f),Case);
                }
                Tube(cap,length-.006f,.018f,Black,16);
                Tube(length-.014f,length-.003f,.023f,Black,16);
            }
            else if(style==Body.Patrol)
            {
                Tube(cap,length-.004f,.0245f,Black,20);
                Tube(cap,cap+.013f,.0258f,Case,18);
                Tube(length-.015f,length-.006f,.0254f,Case,18);
                for(int j=0;j<4;j++)Tube(cap+.022f+j*.018f,cap+.024f+j*.018f,.025f,Case,18);
            }
            else
            {
                Tube(cap,length-.004f,mg?.0187f:.015f,Black,16);
                Tube(cap-.003f,cap+.009f,mg?.020f:.017f,Steel,14);
                Tube(length-.013f,length-.005f,.0195f,Steel,14);
                for(int j=0;j<6;j++)
                {
                    var q=Quaternion.Euler(0,0,j*60f);
                    b.Box(q*P(mg?.018f:.0145f,0,length-.025f),P(.002f,.009f,.021f),Inset,q);
                }
            }
            float lip=heavy?.021f:style==Body.Patrol?.0245f:.0185f;
            float bore=heavy?.011f:mg?.0075f:.0054f;
            EquipmentGeometry.Ring(b,P(0,0,length-.006f),P(0,0,length),lip,bore,Case,Inset,14);
            Tube(length-.004f,length-.003f,bore+.001f,Inset);
        }

        static void BoxFeed(MeshBuild b,Body style)
        {
            bool heavy=style==Body.Heavy,wide=heavy||style==Body.Marksman;
            float width=heavy?.044f:wide?.041f:.032f;
            float depth=wide?.086f:.069f;
            int n=heavy?3:wide?4:5;
            Vector3 Neck(int i)=>P(0,-.052f-i*(heavy?.0365f:.026f),.303f+(wide?.00022f:.00082f)*i*i);
            for(int i=0;i<n;i++)
            {
                var a=Neck(i);var c=Neck(i+1);
                Profile(b,a,c,width,depth,width,depth,.0056f,Black,Case,true);
                for(int side=-1;side<=1;side+=2)
                    for(int j=-1;j<=1;j++)
                    {
                        var st=P(side*width*.5f,0,j*(depth*.265f));
                        b.Beam(a+st,c+st,.0025f,Steel);
                    }
            }
            var end=Neck(n);
            Profile(b,end,end-P(0,.009f,0),width+.005f,depth+.005f,width+.004f,depth+.004f,.006f,Case,Black,true);
            b.Cylinder(P(-.004f,-.054f,.279f),P(-.004f,-.054f,.319f),.0055f,8,10);
            b.Frustum(P(-.004f,-.054f,.319f),P(-.004f,-.054f,.331f),.0042f,.0006f,12,10);
            b.Box(Neck(2)+P(0,0,-depth*.51f),P(.015f,.008f,.0016f),Case);
        }
    }
}
