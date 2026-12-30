using UnityEngine;
using static NOInfantry.Squads.FieldWeapons;
namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        // The carried view is visual only. Gun emission, ammunition and hit
        // detection always belong to the stock unit in the scene.
        internal static Mesh Equipment(Member m,byte slot)
        {
            if(slot==2&&VcsRecoilless.Gunner(m))return PackedRifle();
            var b=new MeshBuild();
            void Ring(float z,float r,float width,int color,float y=.028f)=>
                b.Cylinder(P(0,y,z),P(0,y,z+width),r,color,28);
            void Grip()
            {
                b.BevelBox(P(0,-.041f,.186f),P(.035f,.138f,.054f),2,.008f);
                b.BevelBox(P(0,-.012f,.387f),P(.054f,.055f,.151f),1,.009f);
                for(int i=0;i<8;i++)b.Box(P(0,-.012f,.339f+i*.014f),P(.058f,.057f,.004f),2);
                b.Box(P(0,-.066f,.23f),P(.012f,.008f,.061f),10);
                b.Box(P(0,-.034f,.254f),P(.012f,.069f,.008f),10);
            }
            if(slot==5||m.Secondary is DemolitionWeapon&&slot==1)
            {
                bool kit=slot==5;
                Grip();
                b.BevelBox(P(0,.01f,.31f),P(.167f,.094f,.28f),kit?1:3,.015f);
                for(int i=-1;i<=1;i+=2)
                {
                    b.BevelBox(P(.068f*i,.01f,.31f),P(.015f,.102f,.281f),2,.004f);
                    b.Box(P(0,.012f,.31f+i*.096f),P(.173f,.1f,.025f),11);
                    b.BevelBox(P(.04f*i,.06f,.217f),P(.022f,.018f,.03f),10,.003f);
                }
                b.BevelBox(P(0,.065f,.321f),P(.115f,.028f,.153f),2,.006f);
                if(kit)
                {
                    b.Box(P(0,.08f,.32f),P(.1f,.003f,.133f),4);
                    for(int i=-3;i<=3;i++)
                    {
                        b.Box(P(.013f*i,.082f,.32f),P(.001f,.001f,.133f),7);
                        b.Box(P(0,.082f,.32f+.017f*i),P(.098f,.001f,.001f),7);
                    }
                    b.Box(P(0,.084f,.32f),P(.022f,.001f,.028f),14);
                }
                else
                {
                    for(int x=-1;x<=1;x++)for(int z=-1;z<=1;z++)
                        b.BevelBox(P(.021f*x,.081f,.308f+.019f*z),P(.016f,.007f,.014f),x==1&&z==-1?9:10,.002f);
                    b.Box(P(0,.082f,.36f),P(.073f,.007f,.022f),4);
                    b.Cylinder(P(.04f,.068f,.387f),P(.04f,.11f,.443f),.004f,9);
                    b.Cylinder(P(.04f,.11f,.443f),P(.072f,.033f,.451f),.004f,9);
                }
            }
            else if(slot==2&&m.Role==Role.Mortar&&!CannonRules.IsGun(m.Weapon))
            {
                Grip();
                // Packed carry only. The deployed tube, bipod and console are
                // the same world models as the squad's third-person equipment.
                Ring(.087f,.054f,.68f,3);
                Ring(.080f,.062f,.031f,1);
                Ring(.105f,.063f,.026f,2);
                for(int i=0;i<4;i++)Ring(.182f+i*.154f,.059f,.023f,11);
                Ring(.734f,.063f,.051f,2);
                EquipmentGeometry.Ring(b,P(0,.028f,.779f),P(0,.028f,.815f),.066f,.041f,10,15,28);
                for(int s=-1;s<=1;s+=2)
                {
                    float x=s*.05f;
                    b.Cylinder(P(x,-.018f,.172f),P(x,-.018f,.662f),.014f,1,16);
                    b.Cylinder(P(x,-.018f,.600f),P(x,-.018f,.725f),.009f,10,14);
                    b.BevelBox(P(x,-.015f,.718f),P(.044f,.028f,.033f),2,.003f);
                }
                b.BevelBox(P(-.052f,.015f,.277f),P(.036f,.12f,.191f),1,.009f);
                b.Box(P(-.071f,.015f,.277f),P(.005f,.106f,.175f),11);
                b.Box(P(-.075f,.015f,.277f),P(.004f,.02f,.089f),10);
            }
            else if((slot==1||slot==2)&&CannonRules.IsGun(m.Weapon))
            {
                // Handwheels, recoil cylinders and the breech of the 120 mm gun
                // stay distinct from automatic weapons and the folding mortar.
                b.BevelBox(P(.068f,.007f,.338f),P(.18f,.18f,.396f),1,.023f);
                b.BevelBox(P(.071f,.007f,.137f),P(.161f,.155f,.032f),10,.009f);
                b.Cylinder(P(.071f,.009f,.119f),P(.071f,.009f,.138f),.065f,2,36);
                b.Cylinder(P(.071f,.009f,.115f),P(.071f,.009f,.123f),.058f,1,36);
                b.Cylinder(P(.071f,.009f,.111f),P(.071f,.009f,.119f),.028f,10,24);
                for(int j=0;j<8;j++)
                {
                    var q=Quaternion.AngleAxis(j*45,Vector3.forward);
                    Stud(b,P(.071f,.009f,.115f)+q*P(0,.048f,0),.005f);
                }
                b.Frustum(P(.068f,.007f,.502f),P(.068f,.007f,.611f),.089f,.072f,1,32);
                b.Cylinder(P(.068f,.007f,.61f),P(.068f,.007f,1.411f),.072f,1,36);
                for(int side=-1;side<=1;side+=2)
                {
                    float x=.068f+side*.105f;
                    b.Cylinder(P(x,.021f,.23f),P(x,.021f,.59f),.032f,2,24);
                    b.Cylinder(P(x,.021f,.55f),P(x,.021f,.784f),.022f,10,24);
                    b.Cylinder(P(x,.021f,.222f),P(x,.021f,.244f),.034f,1,24);
                    Stud(b,P(x,.021f,.221f),.017f);
                }
                b.BevelBox(P(0,.074f,.286f),P(.072f,.055f,.184f),2,.008f);
                b.Box(P(.021f,.098f,.192f),P(.067f,.002f,.041f),10);
                for(int i=0;i<8;i++)b.Box(P(.05f-i*.008f,.1f,.19f),P(.003f,.002f,.026f),i==0?8:2);
                var axle=WheelCentre+Vector3.forward*.072f;
                b.Cylinder(axle,P(0,axle.y,axle.z),.018f,10,20);
                b.Cylinder(axle-P(0,0,.024f),axle+P(0,0,.02f),.029f,1,20);
                Spade(b,1,CannonGrip,P(.144f,.017f,.173f));
                Sight(b,.057f);
            }
            else if(slot==2)
            {
                for(int side=-1;side<=1;side+=2)
                    Spade(b,side,StationPalm(side),P(.051f*side,.013f,.131f));
                b.BevelBox(P(0,.013f,.308f),P(.129f,.126f,.408f),1,.013f);
                b.BevelBox(P(0,.075f,.315f),P(.111f,.025f,.363f),2,.006f);
                Ring(.487f,.032f,.30f,10);Ring(.757f,.048f,.057f,2);
                ReceiverCatch(b);
                for(int i=0;i<9;i++)
                {
                    b.Box(P(0,.089f,.345f+i*.016f),P(.109f,.006f,.009f),10);
                    float x=-.068f-i*.0157f,y=.038f-.00027f*i*i;
                    b.Cylinder(P(x,y,.242f),P(x,y,.327f),.0072f,8,16);
                    b.Cylinder(P(x,y,.24f),P(x,y,.244f),.0076f,5,16);
                    b.Cylinder(P(x,y,.2399f),P(x,y,.24f),.0064f,8,16);
                    b.Cylinder(P(x,y,.2398f),P(x,y,.24f),.0032f,10,12);
                    b.Cylinder(P(x,y,.268f),P(x,y,.285f),.0084f,2,12);
                    b.Cylinder(P(x,y,.301f),P(x,y,.305f),.0082f,2,12);
                    b.Frustum(P(x,y,.327f),P(x,y,.355f),.0067f,.002f,0,14);
                }
                b.BevelBox(P(-.145f,-.034f,.307f),P(.122f,.118f,.147f),3,.009f);
                b.BevelBox(P(-.145f,.013f,.307f),P(.126f,.013f,.152f),1,.002f);
                b.BevelBox(P(-.145f,-.028f,.232f),P(.071f,.032f,.009f),2,.002f);
                for(int j=0;j<6;j++)b.Box(P(-.121f-.01f*j,-.027f,.227f),P(.006f,.015f,.0019f),j==0?8:10);
                for(int j=0;j<2;j++)Stud(b,P(-.193f+.096f*j,.004f,.234f),.005f);
                b.BevelBox(P(0,.032f,.101f),P(.093f,.028f,.018f),2,.004f);
                WindageScale(b,P(0,.032f,.0913f),.063f);
                for(int side=-1;side<=1;side+=2)
                {
                    b.BevelBox(P(.046f*side,.089f,.224f),P(.019f,.009f,.143f),10,.003f);
                    for(int i=0;i<5;i++)
                        b.BevelBox(P(.046f*side,.094f,.177f+i*.024f),P(.014f,.002f,.01f),2,.0007f);
                    var cap=P(.046f*side,.0935f,.163f);
                    b.Cylinder(cap,cap+P(0,.0011f,0),.005f,1,16);
                    b.Cylinder(cap+P(0,.0011f,0),cap+P(0,.0014f,0),.0025f,15,6);
                }
                Sight(b,.057f);
            }
            else if(slot==1&&m.Role==Role.Grenadier)
            {
                RotaryFrame(b,true);
            }
            else
            {
                Grip();
                bool seeker=m.Secondary is MissileLauncher;
                bool light=LightTube(m);
                float r=seeker?(m.Role==Role.Manpads?.064f:light?.049f:.071f):light?.038f:.044f;
                float z=TubeLength(m);
                Ring(.092f,r,z-.092f,light?5:3);
                LauncherFittings(b,m,r,z);
                b.Cylinder(LauncherGrip-Vector3.up*.058f,LauncherGrip+Vector3.up*.078f,.0205f,2,18);
                b.BevelBox(LauncherGrip+Vector3.up*.057f,P(.054f,.027f,.069f),1,.003f);
                for(int i=-5;i<=5;i++)
                {
                    var p=LauncherGrip+Vector3.up*(i*.009f);
                    b.Cylinder(p,p+Vector3.up*.003f,.0215f,1,18);
                }
                Ring(.081f,r+.004f,.035f,2);Ring(.080f,r-.008f,.003f,15);
                for(int i=0;i<4;i++)
                {
                    float at=Mathf.Lerp(.154f,z-.066f,i/3f);
                    Ring(at,r+.005f,.023f,1);Ring(at+.003f,r+.006f,.004f,10);
                }
                Ring(z-.032f,r+.003f,.012f,8);
                Ring(z-.012f,r+.005f,.022f,2);
                if(seeker)
                {
                    var eye=SightLine(m,slot,false);
                    // An open ocular means that sighting through the seeker no
                    // longer paints an opaque turquoise disk over the target.
                    b.BevelBox(P(-.086f,.015f,.329f),P(.101f,.081f,.224f),1,.011f);
                    b.BevelBox(P(-.096f,.012f,.285f),P(.096f,.084f,.089f),2,.008f);
                    void Collar(float z,float r,float w,int c)=>EquipmentGeometry.Ring(b,
                        eye+Vector3.forward*z,eye+Vector3.forward*(z+w),r,.025f,c,15,28);
                    Collar(.178f,.035f,.055f,2);Collar(.188f,.036f,.005f,10);
                    Collar(.231f,.033f,.14f,1);Collar(.37f,.039f,.046f,2);
                    for(int j=0;j<5;j++)Collar(.198f+j*.006f,.0365f,.003f,1);
                    EquipmentGeometry.Ring(b,eye+P(0,0,.175f),eye+P(0,0,.179f),.0341f,.0254f,10,15,32);
                    EquipmentGeometry.Ring(b,eye+P(0,0,.174f),eye+P(0,0,.1755f),.0301f,.027f,2,15,32);
                    for(int i=-2;i<=2;i++)
                    {
                        var q=Quaternion.AngleAxis(i*15,Vector3.forward);
                        Etch(b,eye+q*P(0,.032f,.1748f),q*P(.0008f,0,0),q*P(0,.0028f,0),i==0?9:12);
                    }
                    // The rear plate bridges the narrower housing. The bottom of
                    // the sight channel remains clear along the entire tube.
                    b.BevelBox(eye+P(0,-.047f,.215f),P(.070f,.016f,.008f),2,.002f);
                    WindageScale(b,eye+P(0,-.045f,.210f),.068f);
                    var latch=eye+P(.001f,-.069f,.2154f);
                    b.BevelBox(latch,P(.056f,.019f,.005f),2,.0014f);
                    b.BevelBox(latch+P(0,0,-.0027f),P(.032f,.0095f,.002f),15,.0009f);
                    b.BevelBox(latch+P(-.006f,0,-.005f),P(.017f,.012f,.006f),10,.0015f);
                    for(int i=-2;i<=2;i++)
                        b.Box(latch+P(-.006f+.0026f*i,0,-.008f),P(.001f,.009f,.0009f),2);
                    Etch(b,latch+P(.011f,0,-.0038f),P(.003f,0,0),P(0,.0013f,0),9);
                    for(int side=-1;side<=1;side+=2)
                    {
                        b.BevelBox(eye+P(.0315f*side,-.027f,.318f),P(.012f,.026f,.108f),10,.003f);
                        Stud(b,latch+P(.0223f*side,0,-.0025f),.0032f);
                    }
                    Knurled(b,eye+P(-.036f,.001f,.304f),Vector3.left,.013f,.014f,16);
                    b.Box(eye+P(0,-.045f,.216f),P(.029f,.008f,.003f),15);
                    b.Box(eye+P(0,-.044f,.214f),P(.019f,.002f,.001f),7);
                    for(int j=0;j<7;j++)b.Box(P(-.145f,.017f,.248f+.012f*j),P(.005f,.041f,.005f),1);
                }
                else
                {
                    float nose=light?.037f:.050f,neck=light?.078f:.119f;
                    b.Frustum(P(0,.028f,z),P(0,.028f,z+neck),.028f,nose,0,20);
                    b.Frustum(P(0,.028f,z+neck),P(0,.028f,z+neck+(light?.103f:.146f)),nose,.009f,5,20);
                    Ring(z+neck+.011f,nose-.001f,.008f,8);
                }
                if(!seeker)Sight(b,.027f);
                // Securing straps, keeper lugs and manufacturer's colour bars.
                for(int side=-1;side<=1;side+=2)
                {
                    float x=side*(r+.004f);
                    b.BevelBox(P(x,.021f,.17f),P(.012f,.032f,.037f),1,.003f);
                    Retainer(b,P(x,.021f,.15f),.0045f);
                }
                Ring(.126f,r+.0008f,.008f,8);
                Ring(.139f,r+.0008f,.0025f,14);
                for(int j=0;j<8;j++)
                    b.Box(P(0,.0282f+r,.20f+.008f*j),P(j%3==0?.021f:.015f,.001f,.0026f),j==0?8:12);
                b.Box(P(0,.0286f+r,.278f),P(.028f,.001f,.037f),2);
                for(int j=0;j<5;j++)b.Box(P(0,.0292f+r,.265f+.006f*j),P(.021f-j*.001f,.0009f,.001f),12);
            }
            return CloseMesh(b,VcsKit.Name(m,slot));
        }
    }
}
