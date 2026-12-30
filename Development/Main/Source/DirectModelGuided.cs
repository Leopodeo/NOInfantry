using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class DirectModel
    {
        // An optical tracker with a replaceable, sealed launch pack. The
        // collar swings to the left, clear of the starboard transfer rails.
        sealed class Guided : Rig
        {
            static readonly Vector3 pivot=P(-.137f,-.008f,-.341f);
            static readonly Vector3 latch=P(.271f,.092f,-.03f);
            static readonly Vector3 bail=P(0,.176f,-.236f);
            static readonly Vector3 atRest=P(.44f,-.105f,-.201f);
            static readonly Vector3 guide=P(0,0,-.201f);
            static readonly Vector3 rack=P(.493f,-.383f,-.034f);
            readonly Transform collar,spent,fresh,cover,backup,plug,interlock,shutter;
            static Quaternion Lift(float f)=>Quaternion.AngleAxis(61*f,Z);
            static Vector3 Transfer(float t)=>Vector3.Lerp(atRest,guide,t)+Y*(.081f*Mathf.Sin(t*Mathf.PI));
            internal Guided(Transform root,Transform tube,Vector3 port)
            {
                Stages=new[]{"FREE COLLAR","ROLL TUBE IN","SLIDE TO STOP","SECURE COLLAR"};
                Eye=P(-.246f,.331f,-.946f);Look=P(-.236f,.244f,.38f);Sight=P(-.245f,.093f,-.574f);
                Grips=P(-.225f,-.091f,-.566f);Width=.124f;
                var openEye=P(-.064f,.482f,-.783f);
                Eyes=new[]{openEye,P(.083f,.482f,-.886f),P(-.089f,.551f,-.721f),openEye};
                End=Z*(port.z>.68f&&port.z<1.46f?port.z:1.04f);
                Part(root,"AT yoke and director",b=>{
                    Pedestal(b,.369f,.246f,.169f);
                    Controls(b,Grips,Width,P(-.077f,-.184f,0),true);
                });
                Part(tube,"AT pack rails and saddle",Rails);
                Part(tube,"AT tracker and day channel",Tracker);
                collar=Part(tube,"AT over-centre collar",Collar,pivot);
                interlock=Part(tube,"AT lock pin",Lock);
                shutter=Part(tube,"AT indicator",b=>{
                    b.BevelBox(P(0,.009f,0),P(.018f,.018f,.006f),9,.002f);
                    b.BevelBox(P(0,-.009f,0),P(.018f,.018f,.006f),4,.002f);
                });
                spent=Tube(tube);
                fresh=Tube(tube);
                backup=Tube(tube);
                backup.localPosition=rack;
                cover=Part(spent,"AT sealed diaphragm",Seal);
                plug=Part(fresh,"AT sealed diaphragm",Seal);
                Part(backup,"AT sealed diaphragm",Seal);
            }
            Transform Tube(Transform parent)
            {
                var shell=Part(parent,"AT launcher fibre shell",Case);
                var nose=Part(shell,"AT forward tube",Fore);
                nose.localScale=P(1,1,End.z);
                return shell;
            }
            internal override bool UseLeft(int step)=>false;
            internal override Vector3 Point(int step,float t)=>step switch
            {
                1=>Transfer(t)+bail,
                2=>Vector3.Lerp(guide,Vector3.zero,t)+bail,
                _=>pivot+Lift(step==0?t:1-t)*latch
            };
            internal override void Move(float phase,float recoil,int loaded,int reserve,float advance,int shot)
            {
                float roll=Stroke(phase,1),slide=Stroke(phase,2),release=Stroke(phase,0)-Stroke(phase,3);
                float lift=Ease(.46f,1,phase);
                collar.localRotation=Lift(release);
                interlock.localPosition=X*.039f*Ease(0,.32f,release);
                bool engaged=loaded>0&&release<.038f;
                shutter.localPosition=P(-.189f,engaged?.037f:.019f,-.437f);
                // Empty pack rolls over the outboard stop automatically.
                // There is no separate gesture for removing an empty tube.
                spent.SetLocalPositionAndRotation(P(lift*1.03f,.381f*Mathf.Sin(Mathf.PI*lift)
                    -.378f*lift*lift,.164f*lift),Quaternion.Euler(7*lift,8*lift,-179*lift));
                Show(spent,lift<1);
                Show(cover,phase<=0&&loaded>0);
                fresh.localPosition=Transfer(roll)-guide*slide;
                Show(fresh,reserve>0||phase>0&&loaded>0);
                Show(plug,true);
                Show(backup,reserve>(phase>=2?0:1));
            }

            static void Rails(MeshBuild b)
            {
                b.BevelBox(P(0,-.138f,.028f),P(.264f,.053f,.929f),1,.009f);
                b.BevelBox(P(0,-.148f,-.252f),P(.314f,.063f,.338f),0,.013f);
                for(int s=-1;s<=1;s+=2)
                {
                    b.BevelBox(P(s*.091f,-.098f,.046f),P(.061f,.05f,.846f),10,.009f);
                    b.Box(P(s*.091f,-.069f,.046f),P(.048f,.011f,.812f),2);
                    Bolt(b,P(s*.114f,-.139f,-.422f),-Z,.01f);
                }
                for(int i=0;i<2;i++)
                {
                    float z=i==0?-.283f:.191f;
                    b.BevelBox(P(.338f,-.245f,z),P(.451f,.04f,.068f),1,.008f);
                    b.Beam(P(.077f,-.144f,z),P(.292f,-.244f,z),.045f,1);
                    b.Beam(P(.226f,-.244f,z),P(.226f,-.526f,z),.031f,10);
                    b.Beam(P(.227f,-.525f,z),P(.591f,-.525f,z),.041f,1);
                    b.BevelBox(P(.606f,-.384f,z),P(.031f,.302f,.046f),1,.007f);
                    for(int j=0;j<4;j++)
                    {
                        var a=P(.215f+j*.094f,-.218f,z);
                        b.Cylinder(a-Z*.031f,a+Z*.031f,.02f,10,16);
                        Bolt(b,a-Z*.032f,-Z,.006f);
                    }
                    for(int j=0;j<2;j++)
                    {
                        var p=P(j==0?.358f:.553f,-.215f,z);
                        b.BevelBox(p,P(.041f,.062f,.054f),2,.008f);
                        Bolt(b,p-Z*.027f,-Z,.01f);
                    }
                }
                b.Cylinder(pivot-Z*.053f,pivot+Z*.053f,.027f,10,20);
                b.Beam(pivot,P(-.131f,-.153f,-.342f),.048f,1);
                Bolt(b,pivot-Z*.054f,-Z,.013f);
                // A fixed bushing carries the sliding pin at full extension.
                b.BevelBox(P(.141f,-.054f,-.342f),P(.038f,.143f,.084f),1,.006f);
                var lockAxis=P(.122f,.012f,-.348f);
                b.BevelBox(lockAxis+P(.037f,-.023f,0),P(.052f,.055f,.057f),1,.006f);
                b.Cylinder(lockAxis+X*.028f,lockAxis+X*.054f,.0225f,10,20);
                Ring(b,lockAxis+X*.053f,lockAxis+X*.058f,.019f,.0113f,2,10,16);
                Bolt(b,lockAxis+P(.036f,-.031f,-.029f),-Z,.0058f);
                Bolt(b,lockAxis+P(.04f,-.031f,.029f),Z,.0058f);
                Bolt(b,P(.141f,-.084f,-.384f),-Z,.009f);
                Plate(b,P(0,-.135f,-.441f),"AT-145",.169f,.041f);
            }
            static void Collar(MeshBuild b)
            {
                var c=-pivot-Z*.342f;
                var previous=c+X*.133f;
                for(int i=1;i<=27;i++)
                {
                    var q=Quaternion.AngleAxis(i*180f/27,Z);
                    var at=c+q*X*.133f;
                    var cross=Quaternion.AngleAxis((i-.5f)*180f/27,Z);
                    b.Box((previous+at)*.5f,P(.023f,.0176f,.054f),1,cross);
                    b.Box((previous+at)*.5f+cross*X*.009f,P(.009f,.0178f,.026f),2,cross);
                    previous=at;
                }
                b.Cylinder(-Z*.031f,Z*.031f,.029f,1,20);
                b.BevelBox(P(.27f,.021f,0),P(.043f,.07f,.059f),10,.008f);
                b.Beam(P(.265f,.031f,0),latch,.025f,1);
                Grip(b,latch,Z,.109f,.017f);
                Bolt(b,latch-Z*.055f,-Z,.008f);
            }
            static void Lock(MeshBuild b)
            {
                var p=P(.122f,.012f,-.348f);
                b.Cylinder(p-X*.006f,p+X*.077f,.011f,6,16);
                CannonModel.Profile(b,p,X,20,(.06f,.011f,10),(.061f,.019f,10),(.064f,.022f,9),
                    (.078f,.022f,9),(.081f,.019f,9),(.081f,.012f,2),(.083f,.01f,10),(.083f,0,10));
                for(int i=0;i<10;i++)
                {
                    var q=Quaternion.AngleAxis(i*36,X);
                    b.Box(p+q*P(.071f,.0219f,0),P(.011f,.0011f,.002f),9,q);
                }
            }
            static void Case(MeshBuild b)
            {
                CannonModel.Profile(b,Vector3.zero,Z,32,(-.411f,.081f,15),(-.49f,.081f,15),
                    (-.49f,.105f,10),(-.486f,.119f,2),(-.477f,.124f,2),(-.439f,.124f,2),
                    (-.432f,.116f,2),(-.422f,.116f,1),(-.42f,.109f,10),(-.399f,.109f,8),
                    (-.393f,.112f,10),(-.371f,.112f,1),(-.364f,.109f,1),(-.31f,.109f,6),
                    (-.306f,.112f,1),(-.05f,.112f,0),(-.042f,.116f,1),(.009f,.116f,1));
                for(int i=0;i<16;i++)
                {
                    var q=Quaternion.AngleAxis(i*22.5f,Z);
                    b.Box(q*P(0,.124f,-.459f),P(.016f,.007f,.039f),2,q);
                }
                for(int s=-1;s<=1;s+=2)
                {
                    b.BevelBox(P(.063f*s,.102f,-.236f),P(.023f,.053f,.08f),1,.006f);
                    b.Beam(P(s*.063f,.113f,-.236f),bail+X*s*.065f,.013f,10);
                    Bolt(b,P(.063f*s,.109f,-.276f),-Z,.006f);
                }
                Grip(b,bail,X,.143f,.014f,11);
                Top(b,"AT-145",P(0,.1128f,-.118f),.021f,12);
                Top(b,"LOT 42",P(0,.1128f,-.08f),.014f);
                b.Cylinder(P(0,0,-.411f),P(0,0,-.402f),.082f,15,28);
            }
            static void Seal(MeshBuild b)
            {
                var c=-Z*.482f;
                b.Cylinder(c,c+Z*.014f,.081f,10,28);
                b.Cylinder(c-Z*.001f,c,.071f,1,28);
                for(int i=0;i<6;i++)b.Box(c-Z*.0015f,P(.135f,.002f,.001f),2,Quaternion.Euler(0,0,i*30));
                b.Cylinder(c-Z*.004f,c-Z*.0015f,.024f,0,20);
                b.Cylinder(c-Z*.005f,c-Z*.003f,.012f,9,16);
            }
            static void Fore(MeshBuild b)
            {
                CannonModel.Profile(b,Vector3.zero,Z,32,(.006f,.111f,0),(.342f,.111f,0),(.346f,.118f,1),
                    (.397f,.118f,1),(.402f,.111f,1),(.786f,.111f,0),(.825f,.111f,12),
                    (.853f,.111f,1),(.869f,.12f,2),(.892f,.12f,10),(.934f,.118f,2),(.948f,.129f,2),
                    (.99f,.129f,2),(1,.122f,10),(1,.089f,10),(.986f,.085f,15),(.8f,.085f,15),(.8f,0,15));
                for(int i=0;i<3;i++)b.Cylinder(Z*(.867f+.017f*i),Z*(.874f+.017f*i),.123f,2,28);
                for(int s=-1;s<=1;s+=2)
                    b.Box(P(s*.111f,0,.421f),P(.006f,.012f,.808f),1);
            }
            static void Tracker(MeshBuild b)
            {
                var optic=P(-.245f,.093f,-.307f);
                b.Beam(P(-.085f,-.138f,-.185f),P(-.255f,-.065f,-.174f),.078f,1);
                b.BevelBox(P(-.25f,.003f,-.162f),P(.194f,.218f,.48f),1,.024f);
                b.BevelBox(P(-.25f,.012f,-.409f),P(.188f,.162f,.035f),0,.01f);
                b.BevelBox(P(-.19f,.028f,-.431f),P(.033f,.057f,.007f),2,.002f);
                Plate(b,P(-.254f,-.037f,-.43f),"TRK",.109f,.031f);
                for(int j=0;j<8;j++)b.BevelBox(P(-.351f,.005f,-.31f+j*.041f),P(.015f,.126f,.019f),10,.004f);
                CannonModel.Profile(b,optic,Z,28,(-.202f,.03f,2),(-.202f,.048f,2),(-.197f,.054f,2),
                    (-.177f,.054f,2),(-.156f,.063f,2),(-.121f,.063f,10),(-.113f,.073f,1),(.213f,.073f,1),
                    (.254f,.087f,1),(.419f,.087f,0),(.422f,.071f,10),(.419f,.058f,2),(.357f,.058f,15));
                b.Cylinder(optic-Z*.19f,optic-Z*.14f,.041f,7,28);
                b.Cylinder(optic-Z*.191f,optic-Z*.19f,.028f,4,24);
                b.Cylinder(optic+Z*.361f,optic+Z*.375f,.059f,7,28);
                for(int j=0;j<5;j++)b.Cylinder(optic-Z*(.168f+j*.005f),optic-Z*(.17f+j*.005f),.057f,2,24);
                // One optical channel. Bonded pads, a bellows, a recessed
                // eyeglass and a focus ring all share the tracker's axis.
                CannonModel.Profile(b,optic,Z,36,
                    (-.127f,.060f,10),(-.135f,.069f,2),(-.147f,.069f,2),(-.151f,.066f,10),
                    (-.157f,.066f,10),(-.162f,.068f,2),(-.168f,.065f,2),(-.183f,.061f,15),
                    (-.185f,.063f,2),(-.188f,.063f,2),(-.192f,.06f,15),(-.197f,.06f,15),
                    (-.213f,.068f,2),(-.223f,.079f,15),(-.228f,.081f,2),(-.233f,.08f,2),
                    (-.236f,.075f,2),(-.236f,.068f,15),(-.23f,.065f,15),
                    (-.219f,.061f,15),(-.199f,.043f,15),(-.191f,.04f,15));
                for(int i=0;i<32;i++)
                {
                    var q=Quaternion.AngleAxis(i*11.25f,Z);
                    b.Box(optic+q*P(0,.0688f,-.141f),P(.0056f,.0028f,.011f),2,q);
                }
                // Clamp and key panel under the optical barrel. No secondary
                // reflector ring intrudes into the field of view.
                for(int s=-1;s<=1;s+=2)
                {
                    float z=s<0?.067f:.172f;
                    var at=optic+Z*z;
                    Ring(b,at-Z*.007f,at+Z*.007f,.077f,.0728f,1,2,36);
                    b.BevelBox(at-P(0,.057f,0),P(.16f,.034f,.037f),1,.005f);
                    for(int j=-1;j<=1;j+=2)Bolt(b,at+P(.074f*j,-.041f,0),Y,.0046f);
                }
                var datum=optic+P(0,.074f,.119f);
                b.BevelBox(datum,P(.082f,.009f,.056f),1,.003f);
                b.Box(datum+Y*.0048f,P(.073f,.001f,.045f),2);
                Top(b,"IR 04",datum+Y*.0055f,.013f,12);
                var knob=P(-.302f,-.004f,-.433f);
                Grip(b,knob-Z*.02f,Z,.057f,.019f,10);
                b.Box(knob-Z*.0487f,P(.003f,.019f,.001f),14,Quaternion.Euler(0,0,-23));
                Loom(b,P(-.311f,-.059f,-.292f),P(-.473f,-.17f,-.357f),
                    P(-.332f,-.337f,-.096f),P(-.093f,-.14f,-.092f),.009f);
            }
        }
    }
}
