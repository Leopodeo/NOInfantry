using UnityEngine;
using static NOInfantry.Squads.FieldWeapons;

namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        // The tripod has its own rear silhouette, spade grips and belt tray.
        // These are view meshes only. Fire, traversing and crew checks stay on
        // the original NOInfantry station, even though its body is hidden here.
        internal static Vector3 StationPalm(int side)=>P(side*.093f,-.044f,.122f);
        internal static Vector3 StationBox=>P(-.173f,-.139f,.278f);
        internal static Vector3 CannonGrip=>P(.207f,-.046f,.162f);
        internal static Vector3 LauncherGrip=>P(0,-.091f,.403f);
        internal static Vector3 WheelCentre=>P(-.146f,-.045f,.265f);
        internal static Vector3 WheelHandle=>P(.051f,-.035f,-.060f);
        static void Spade(MeshBuild b,int side,Vector3 grip,Vector3 anchor)
        {
            var upper=grip+P(0,.059f,0);
            var lower=grip+P(0,-.058f,0);
            b.Cylinder(lower,upper,.0198f,2,20);
            for(int j=-5;j<=5;j++)
            {
                var start=grip+P(0,j*.0094f,0);
                b.Cylinder(start,start+P(0,.003f,0),.0208f,1,20);
            }
            b.Cylinder(upper-P(0,.007f,0),upper+P(0,.006f,0),.024f,10,20);
            b.Cylinder(lower-P(0,.006f,0),lower+P(0,.006f,0),.024f,10,20);
            var head=upper+P(0,.009f,0);
            b.Cylinder(upper,head,.02f,2,20);
            b.Cylinder(head,head+P(0,.0017f,0),.0118f,10,16);
            b.Cylinder(head+P(0,.0017f,0),head+P(0,.002f,0),.0057f,15,6);
            b.Beam(upper,anchor,.022f,1);
            b.Beam(lower,anchor-Vector3.up*.039f,.0175f,1);
            var lever=grip+P(-side*.029f,.054f,-.009f);
            b.BevelBox(lever,P(.028f,.012f,.026f),2,.003f);
            for(int j=-2;j<=2;j++)b.Box(lever+P(.005f*j,.006f,0),P(.002f,.002f,.019f),10);
        }

        // Separate pivot for the large breech controls. The wheel and the
        // support hand travel about the same axis as the sight elevates.
        internal static Mesh Handwheel()
        {
            var b=new MeshBuild();
            EquipmentGeometry.Ring(b,P(0,0,0),P(0,0,.019f),.069f,.056f,2,10,40);
            for(int i=0;i<3;i++)
            {
                var point=Quaternion.AngleAxis(i*120,Vector3.forward)*P(0,.061f,.009f);
                b.Beam(P(0,0,.009f),point,.011f,10);
                Stud(b,P(point.x,point.y,0),.0042f);
            }
            b.Cylinder(P(0,0,-.004f),P(0,0,.081f),.017f,1,16);
            Stud(b,P(0,0,-.004f),.009f);
            b.Cylinder(WheelHandle-Vector3.forward*.048f,WheelHandle+Vector3.forward*.071f,.016f,2,20);
            for(int i=0;i<9;i++)
            {
                var at=WheelHandle+P(0,0,-.04f+i*.01f);
                b.Cylinder(at,at+P(0,0,.003f),.0178f,1,20);
            }
            Stud(b,WheelHandle-Vector3.forward*.048f,.006f);
            return CloseMesh(b,"Breech handwheel");
        }
        // The padlock bar and split riser are part of the 23 mm top cover.
        // Leave the clear channel above the reflex seat unobstructed.
        static void ReceiverCatch(MeshBuild b)
        {
            var plate=P(0,.098f,.216f);
            b.BevelBox(plate,P(.044f,.014f,.005f),2,.0015f);
            for(int side=-1;side<=1;side+=2)
            {
                Stud(b,plate+P(.016f*side,0,-.0025f),.0033f);
                b.BevelBox(P(.0235f*side,.094f,.259f),P(.009f,.015f,.069f),1,.0025f);
                var pin=P(.0205f*side,.092f,.189f);
                b.BevelBox(pin,P(.012f,.013f,.02f),1,.002f);
                b.Cylinder(pin-P(.0069f,0,0),pin+P(.0069f,0,0),.0048f,10,14);
            }
            b.BevelBox(plate+P(0,0,-.0026f),P(.018f,.006f,.002f),15,.0008f);
            b.Box(plate+P(0,0,-.0037f),P(.011f,.0014f,.0004f),6);
            b.BevelBox(P(0,.089f,.173f),P(.054f,.006f,.058f),2,.0015f);
            b.BevelBox(P(0,.095f,.177f),P(.027f,.011f,.033f),1,.003f);
            b.BevelBox(P(0,.096f,.158f),P(.037f,.012f,.014f),10,.002f);
            for(int j=-4;j<=4;j++)b.Box(P(j*.0036f,.0965f,.1506f),P(.00165f,.007f,.0012f),2);
        }

        static void StationGun(MeshBuild b,float length)
        {
            void Tube(float z,float h,float r,int c,int sides=20)
                =>b.Cylinder(P(0,0,z),P(0,0,z+h),r,c,sides);
            b.BevelBox(P(0,-.013f,.34f),P(.077f,.052f,.399f),2,.008f);
            b.BevelBox(P(0,.026f,.34f),P(.077f,.02f,.398f),2,.004f);
            b.BevelBox(P(0,.009f,.422f),P(.084f,.056f,.246f),1,.0065f);
            b.BevelBox(P(0,.007f,.171f),P(.076f,.048f,.046f),1,.005f);
            b.Box(P(0,.008f,.252f),P(.049f,.019f,.133f),15);
            b.BevelBox(P(0,-.002f,.151f),P(.092f,.079f,.029f),10,.006f);
            b.Cylinder(P(0,-.008f,.138f),P(0,-.008f,.116f),.029f,2,24);
            b.Cylinder(P(0,-.008f,.117f),P(0,-.008f,.113f),.022f,1,24);
            b.Cylinder(P(0,-.008f,.115f),P(0,-.008f,.111f),.015f,10,16);
            Stud(b,P(0,-.008f,.111f),.009f);
            b.BevelBox(P(0,.037f,.334f),P(.033f,.008f,.350f),2,.002f);
            for(int j=0;j<24;j++)
                b.BevelBox(P(0,.0415f,.169f+j*.014f),P(.035f,.008f,.008f),2,.00165f);
            for(int side=-1;side<=1;side+=2)
            {
                float x=.045f*side;
                b.BevelBox(P(x,-.018f,.354f),P(.016f,.031f,.362f),1,.003f);
                for(int j=0;j<6;j++)
                {
                    var p=P(x+side*.008f,-.017f,.201f+.061f*j);
                    b.Cylinder(p,p+P(side*.002f,0,0),.0058f,10,14);
                    b.Cylinder(p+P(side*.002f,0,0),p+P(side*.0026f,0,0),.003f,15,6);
                }
                b.BevelBox(P(.046f*side,.019f,.414f),P(.008f,.028f,.153f),10,.003f);
                for(int j=0;j<9;j++)
                    b.Box(P(.05f*side,.019f,.358f+j*.014f),P(.001f,.017f,.007f),2,Quaternion.Euler(22,0,0));
                Spade(b,side,StationPalm(side),P(x,.013f,.149f));
                b.BevelBox(P(x,-.064f,.407f),P(.024f,.093f,.101f),1,.006f);
                b.Cylinder(P(x,-.03f,.407f),P(x+side*.021f,-.03f,.407f),.026f,2,20);
                b.Cylinder(P(x+side*.021f,-.03f,.407f),P(x+side*.025f,-.03f,.407f),.016f,10,16);
                b.Beam(P(x,-.082f,.391f),P(x,-.025f,.223f),.018f,10);
            }
            // The tray stays attached to the tripod as the ammunition can
            // and belt move away during reload.
            b.BevelBox(P(-.146f,-.161f,.311f),P(.131f,.011f,.159f),1,.0025f);
            for(int j=0;j<2;j++)
            {
                float z=.251f+.12f*j;
                b.Beam(P(-.046f,-.033f,z),P(-.105f,-.161f,z),.015f,10);
                b.Beam(P(-.046f,-.033f,z),P(-.097f,-.046f,z),.012f,2);
            }
            b.Box(P(0,-.106f,.407f),P(.112f,.023f,.081f),2);
            b.Cylinder(P(0,-.32f,.407f),P(0,-.11f,.407f),.038f,1,20);
            b.Cylinder(P(0,-.171f,.407f),P(0,-.122f,.407f),.052f,2,20);
            b.Cylinder(P(0,-.153f,.407f),P(0,-.142f,.407f),.053f,10,20);
            b.Frustum(P(0,0,.49f),P(0,0,.558f),.046f,.032f,1,24);
            Tube(.531f,.013f,.041f,2);
            Tube(.544f,.006f,.038f,10);
            Tube(.550f,.026f,.034f,2);
            Tube(.566f,.019f,.031f,10);
            Tube(.738f,.026f,.027f,2);
            Tube(.748f,.005f,.028f,10);
            Tube(.773f,.022f,.023f,1);
            Tube(length-.027f,.021f,.024f,2);
            Tube(length-.006f,.006f,.023f,10);
            b.Cylinder(P(-.050f,.021f,.397f),P(-.060f,.04f,.406f),.009f,10,12);
            b.Cylinder(P(-.060f,.04f,.406f),P(-.060f,.04f,.498f),.012f,2,16);
            b.Cylinder(P(-.060f,.04f,.498f),P(-.050f,.021f,.511f),.009f,10,12);
            for(int j=0;j<9;j++)
                b.Cylinder(P(-.060f,.04f,.412f+j*.009f),P(-.060f,.04f,.415f+j*.009f),.0127f,1,16);
        }

        static void StationFeed(MeshBuild b,int advance=0)
        {
            var centre=P(-.151f,-.092f,.311f);
            b.BevelBox(centre,P(.111f,.123f,.149f),3,.008f);
            b.BevelBox(centre+P(0,.058f,0),P(.116f,.016f,.154f),1,.003f);
            b.BevelBox(centre+P(0,-.060f,0),P(.114f,.009f,.151f),1,.003f);
            b.BevelBox(centre+P(0,.066f,0),P(.096f,.003f,.122f),2,.001f);
            for(int i=-1;i<=1;i+=2)
            {
                b.Box(centre+P(.039f*i,0,-.074f),P(.009f,.104f,.006f),1);
                b.Box(centre+P(.039f*i,.041f,-.078f),P(.012f,.017f,.004f),10);
                Stud(b,centre+P(.039f*i,.041f,-.08f),.0036f);
            }
            b.BevelBox(centre+P(0,.02f,-.077f),P(.052f,.023f,.006f),2,.002f);
            b.BevelBox(centre+P(0,.014f,-.080f),P(.039f,.012f,.006f),10,.001f);
            for(int i=-2;i<=2;i++)
                b.Box(centre+P(i*.006f,.014f,-.083f),P(.002f,.009f,.001f),2);
            // The arc enters the lid. Links follow the drop between adjacent
            // rounds, keeping the belt and its tray together during a change.
            Vector3 Link(int n)
            {
                n-=advance;
                return P(-.044f-Mathf.Min(n,7)*.0198f-Mathf.Max(n-7,0)*.006f,.012f-.000103f*n*n*n,.243f);
            }
            for(int i=0;i<9;i++)
            {
                var p=Link(i);
                void At(float z,float w,float r,int paint,int sides=14)=>
                    b.Cylinder(p+P(0,0,z),p+P(0,0,z+w),r,paint,sides);
                At(.0015f,.066f,.0087f,8);
                At(0,.0025f,.0091f,5);
                At(-.00035f,.00065f,.0074f,8);
                At(-.00045f,.0004f,.0032f,10);
                At(.0031f,.0018f,.00885f,5);
                At(.022f,.015f,.0099f,2);
                At(.027f,.005f,.0102f,10);
                At(.055f,.006f,.0095f,2);
                b.Frustum(p+P(0,0,.067f),p+P(0,0,.077f),.0087f,.0063f,8,14);
                At(.077f,.009f,.0063f,8);
                b.Frustum(p+P(0,0,.086f),p+P(0,0,.112f),.006f,.0012f,5,14);
                if(i==8)break;
                b.Beam(p+P(0,.0057f,.029f),Link(i+1)+P(0,.0057f,.029f),.008f,2);
                b.Beam(p+P(0,-.0052f,.058f),Link(i+1)+P(0,-.0052f,.058f),.006f,10);
            }
        }
    }
}
