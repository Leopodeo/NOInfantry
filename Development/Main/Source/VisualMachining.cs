using UnityEngine;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        // Small markings face the camera-side surface of the hardware. They
        // live in the same mesh and atlas as the gun, including a moving dial.
        static void Etch(MeshBuild b,Vector3 centre,Vector3 horizontal,Vector3 vertical,int swatch)
        {
            var a=horizontal*.5f;
            var v=vertical*.5f;
            b.Quad(centre-a-v,centre-a+v,centre+a+v,centre+a-v,swatch);
        }
        static void Numeral(MeshBuild b,Vector3 point,float unit,int n,int ink,Quaternion? plane=null)
        {
            var axes=plane??Quaternion.identity;
            // Top, upper-right, lower-right, bottom, lower-left, upper-left, middle.
            int mask=n switch {0=>63,1=>6,2=>91,3=>79,4=>102,5=>109,6=>125,7=>7,8=>127,9=>111,_=>0};
            for(int j=0;j<7;j++)
            {
                if((mask&(1<<j))==0)continue;
                bool across=j==0||j==3||j==6;
                float x=across?0:j<3?.55f:-.55f;
                float y=j==0?1:j==3?-1:j==6?0:j==1||j==5?.5f:-.5f;
                Etch(b,point+axes*P(x,y,0)*unit,axes*Vector3.right*(across?.96f:.25f)*unit,axes*Vector3.up*(across?.25f:.84f)*unit,ink);
            }
        }
        static void Stud(MeshBuild b,Vector3 point,float radius)
        {
            var rear=point+Vector3.back*.00045f;
            b.Cylinder(point+Vector3.forward*.0014f,rear,radius,15,12);
            b.Frustum(rear,rear+Vector3.back*.00075f,radius*.82f,radius*.68f,10,12);
            b.Cylinder(rear+Vector3.back*.00072f,rear+Vector3.back*.00083f,radius*.42f,2,6);
        }
        static void WindageScale(MeshBuild b,Vector3 centre,float width)
        {
            b.BevelBox(centre,P(width,.0095f,.0032f),2,.00115f);
            var zero=centre+P(0,-.00015f,-.00165f);
            for(int side=-1;side<=1;side+=2)
            {
                float dx=(width-.015f)/11;
                for(int j=0;j<5;j++)
                    Etch(b,zero+P(side*(.003f+j*dx),-.0007f,0),P(j==4?.0006f:.00043f,0,0),
                        P(0,j%2==0?.0032f:.0018f,0),j%2==0?12:6);
                Stud(b,centre+P((width*.5f-.0026f)*side,0,-.00145f),.0017f);
            }
            Numeral(b,zero+Vector3.up*.00075f,.00147f,0,14);
            Etch(b,zero+Vector3.up*-.0026f,P(.00055f,0,0),P(0,.00175f,0),9);
        }
        static void Housing(MeshBuild b,bool belt,bool heavy)
        {
            var rear=P(0,.035f,.138f);
            b.BevelBox(rear,P(.044f,.0128f,.019f),2,.002f);
            b.BevelBox(rear+P(0,.0004f,-.009f),P(.037f,.008f,.0028f),1,.00085f);
            var stamp=rear+P(0,.0005f,-.01049f);
            for(int i=-1;i<=1;i+=2)
            {
                Stud(b,stamp+Vector3.right*(.0149f*i),.00215f);
                for(int j=0;j<5;j++)
                {
                    float x=(.0094f+j*.0017f)*i;
                    b.Box(rear+P(x,.00645f,-.001f),P(.00075f,.00055f,.0095f),10);
                }
            }
            Catch(b,stamp);
            FeedGuide(b,belt);
            if(!belt&&!heavy)return;
            int panel=belt?0:1;
            for(int side=-1;side<=1;side+=2)
            {
                float x=side*.0355f;
                b.BevelBox(P(x,.021f,.259f),P(.009f,.026f,.199f),panel,.0035f);
                b.BevelBox(P(x,.034f,.234f),P(.008f,.006f,.128f),10,.00145f);
                b.Cylinder(P(x,.011f,.183f),P(x+side*.009f,.011f,.183f),.009f,2,16);
                b.Cylinder(P(x+side*.009f,.011f,.183f),P(x+side*.0098f,.011f,.183f),.006f,10,12);
                for(int i=0;i<7;i++)
                    b.Box(P(x,.037f,.196f+i*.012f),P(.005f,.0012f,.004f),2);
            }
        }
        static void ScopeFinish(MeshBuild b,bool heavy)
        {
            var eye=P(0,.087f,.105f);
            var zero=Quaternion.AngleAxis(47,Vector3.forward);
            b.Box(eye+zero*P(0,.0296f,-.0005f),P(.002f,.003f,.0095f),12,zero);
            // Recessed ocular with two nested bevels and a shaded internal ring.
            EquipmentGeometry.Ring(b,eye+Vector3.back*.006f,eye+Vector3.forward*.004f,.0295f,.0229f,2,15,48);
            EquipmentGeometry.Ring(b,eye+Vector3.back*.0066f,eye+Vector3.back*.0059f,.0271f,.0258f,10,2,48);
            EquipmentGeometry.Ring(b,eye+Vector3.back*.0053f,eye+Vector3.back*.0035f,.0232f,.0215f,15,10,48);
            b.Cylinder(eye,eye+Vector3.forward*.001f,.022f,15,48);
            b.Cylinder(eye+Vector3.back*.0006f,eye,.0195f,4,48);
            for(int i=0;i<20;i++)
            {
                float a=i*3+12;
                var q=Quaternion.AngleAxis(a,Vector3.forward);
                var p=eye+q*P(0,.0185f,-.0008f);
                Etch(b,p,q*P(.00112f,0,0),q*P(0,.00075f,0),7);
            }
            for(int j=0;j<3;j++)
            {
                var t=eye+P(0,0,.009f+j*.0037f);
                b.Cylinder(t,t+Vector3.forward*.00095f,.0308f,1,32);
            }
            b.Cylinder(P(0,.1325f,.254f),P(0,.136f,.254f),.0154f,1,32);
            b.Cylinder(P(0,.136f,.254f),P(0,.137f,.254f),.0118f,2,24);
            b.Cylinder(P(0,.137f,.254f),P(0,.1375f,.254f),.0042f,10,12);
            for(int i=0;i<20;i++)
            {
                var q=Quaternion.AngleAxis(18*i,Vector3.up);
                float y=i%5==0?.003f:.0016f;
                b.Box(P(0,.1205f,.254f)+q*P(0,0,-.016f),P(.0008f,y,.001f),i==0?9:12,q);
            }
            for(int i=0;i<2;i++)
            {
                float z=i==0?.208f:.304f;
                for(int side=-1;side<=1;side+=2)
                {
                    var p=P(side*.0205f,.097f,z);
                    b.BevelBox(p,P(.013f,.009f,.0195f),10,.002f);
                    b.Cylinder(p+P(0,.0045f,0),p+P(0,.0054f,0),.003f,15,6);
                }
            }
            if(heavy)
            {
                b.Cylinder(P(0,.087f,.43f),P(0,.087f,.436f),.03665f,10,32);
                b.Cylinder(P(0,.087f,.436f),P(0,.087f,.446f),.0371f,2,32);
            }
        }
    }
}
