using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class DirectModel
    {
        // A pressed steel belt cell. A pair of narrow ears on one round
        // straddles the central tongue on the next. The receiver carries
        // the entire strip as rigid cartridges, each rotating on its own
        // axis. The side plates move with the ammunition, including the
        // short lengths still visible in the spare cassettes.
        static void BeltCell(MeshBuild b,Vector3 c,float scale,float pitch,int side=-1,bool linked=true)
        {
            float s=scale;
            CannonModel.Profile(b,c,Z,14,(-.078f*s,0,8),(-.078f*s,.0136f*s,8),
                (-.076f*s,.0145f*s,8),(-.073f*s,.0145f*s,8),(-.073f*s,.0122f*s,8),
                (-.070f*s,.0122f*s,5),(-.068f*s,.0144f*s,8),(.014f*s,.0131f*s,8),
                (.022f*s,.011f*s,5),(.029f*s,.011f*s,8),(.030f*s,.0098f*s,10),
                (.038f*s,.0101f*s,0),(.043f*s,.0101f*s,9),(.048f*s,.0098f*s,0),
                (.062f*s,.0081f*s,0),(.074f*s,.0033f*s,5),(.078f*s,0,5));
            b.Cylinder(c-Z*.0788f*s,c-Z*.0778f*s,.006f*s,10,12);
            b.Cylinder(c-Z*.0794f*s,c-Z*.0784f*s,.0046f*s,5,12);
            for(int j=0;j<2;j++)
            {
                var at=c+Z*((-.049f+.047f*j)*s);
                CannonModel.Profile(b,at,Z,12,(-.008f*s,.0127f*s,2),
                    (-.007f*s,.0155f*s,10),(-.0055f*s,.0159f*s,6),(.006f*s,.0159f*s,10),
                    (.0075f*s,.0151f*s,2),(.008f*s,.0127f*s,10));
                if(linked)
                {
                    var middle=at+X*(side*pitch*.5f);
                    b.Box(middle,P(pitch*.72f,.011f*s,.010f*s),2);
                    for(int a=-1;a<=1;a+=2)
                    {
                        var lug=middle+Y*(a*.0087f*s);
                        b.Box(lug,P(pitch*.67f,.004f*s,.013f*s),10);
                        b.Box(lug+Y*(a*.0023f*s),P(.004f*s,.0012f*s,.011f*s),6);
                    }
                }
            }
            // Formed spine joining both cuffs, with the stamped recess.
            b.Box(c+P(.0056f*s,.0131f*s,-.025f*s),P(.009f*s,.0044f*s,.054f*s),10);
            b.Box(c+P(.0057f*s,.01545f*s,-.025f*s),P(.0033f*s,.0007f*s,.027f*s),2);
        }

        // The squad MG has a short spade-grip receiver, a left-hand tin and
        // a top cover. Individual links follow the curved route out of the tin.
        sealed class Heavy : Rig
        {
            static readonly Vector3 hinge=P(0,.067f,.018f),latch=P(.073f,.028f,-.262f);
            static readonly Vector3 handle=P(0,.063f,-.115f);
            const float Pitch=.0194f;
            readonly Transform lid,tin,newTin,action,starter;
            readonly Transform[] rounds=new Transform[13];
            static Quaternion Lift(float f)=>Quaternion.AngleAxis(69*f,X);
            static Vector3 Supply(float t)=>Vector3.Lerp(P(-.342f,-.236f,-.295f),P(-.176f,-.077f,-.139f),t)
                +Y*(.068f*Mathf.Sin(t*Mathf.PI));
            static Vector3 Belt(float slot)
            {
                float bend=Mathf.Clamp01((slot-6.15f)/3.3f);
                float x=.014f-Mathf.Min(slot,6.15f)*.0185f-.048f*Mathf.Sin(bend*1.5708f);
                return P(x,.043f+.015f*Mathf.Sin(Mathf.Clamp01((slot-2)/6)*Mathf.PI)
                    -.061f*(1-Mathf.Cos(bend*1.5708f))-.018f*Mathf.Max(0,slot-9.45f),-.139f);
            }
            // Preserve the original handle path exactly. Equal parameter
            // steps are not equal distances on its bend and separated the
            // rounds over the lip. Walk it in link-sized chords instead.
            static float Next(float slot,Vector3 at)
            {
                float d=1;
                for(int i=0;i<3;i++)
                    d*=Pitch/Mathf.Max(.001f,(Belt(slot+d)-at).magnitude);
                return slot+d;
            }
            static Quaternion Bend(Vector3 d)=>Quaternion.AngleAxis(Mathf.Atan2(-d.y,-d.x)*Mathf.Rad2Deg,Z);
            internal Heavy(Transform root,Transform tube)
            {
                Eye=HeavyEye;Look=P(0,.118f,.25f);Sight=HeavyAperture;
                Grips=P(0,-.038f,-.389f);Width=.108f;End=Z*.85f;
                Stages=new[]{"LIFT TOP COVER","FIT AMMO CAN","DRAW BELT","CLOSE TOP COVER"};
                var openEye=P(.048f,.404f,-.563f);
                Eyes=new[]{openEye,P(-.126f,.275f,-.681f),P(-.094f,.372f,-.526f),openEye};
                Part(root,"HMG tripod and traverse screw",Tripod);
                Part(tube,"HMG plates and spades",Receiver);
                Part(tube,"HMG rear aperture and post",Sights);
                action=Part(tube,"HMG recoil tube and charging handle",Slide);
                lid=Part(tube,"HMG hinged top cover",Cover,hinge);
                tin=Part(tube,"HMG pressed can",Can,Supply(1));
                newTin=Part(tube,"HMG pressed can",Can,Supply(0));
                for(int i=0;i<rounds.Length;i++)rounds[i]=Part(tube,"HMG ball and link",
                    b=>BeltCell(b,Vector3.zero,.54f,Pitch));
                var start=Belt(8f);
                starter=Part(newTin,"HMG ball and link",b=>BeltCell(b,Vector3.zero,.54f,Pitch),start-Supply(1));
                starter.localRotation=Bend(Belt(Next(8f,start))-start);
            }
            internal override bool UseLeft(int step)=>step==1||step==2;
            internal override Vector3 Point(int step,float t)=>step switch
            {
                1=>Supply(t)+handle,
                2=>Belt(8f*(1-t)),
                _=>hinge+Lift(step==0?t:1-t)*latch
            };
            internal override Vector3 Port(int shot)=>P(.07f,.01f,-.158f);
            internal override void Move(float phase,float recoil,int loaded,int reserve,float advance,int shot)
            {
                float open=Stroke(phase,0)-Stroke(phase,3);
                float remove=Ease(.25f,.96f,phase),insert=Stroke(phase,1),lay=Stroke(phase,2);
                lid.localRotation=Lift(open);
                tin.SetLocalPositionAndRotation(Supply(1)+P(-.023f*remove,-.39f*remove*remove,.155f*remove),
                    Quaternion.Euler(0,0,remove*32));
                Show(tin,remove<1);
                newTin.localPosition=Supply(insert);
                Show(newTin,reserve>0||phase>0&&loaded>0);
                Show(starter,phase<=0&&reserve>0);
                action.localPosition=-Z*(Mathf.Max(advance,recoil)*.033f);
                int count=phase<=0?loaded:Mathf.Max(loaded,reserve);
                float slot=phase<=0?advance:8*(1-lay);
                var path=Belt(slot);
                var offset=phase>0?newTin.localPosition-Supply(1):Vector3.zero;
                for(int j=0;j<rounds.Length;j++)
                {
                    var link=rounds[j];
                    bool live=j<count&&slot<9.72f;
                    Show(link,live);if(!live)continue;
                    slot=Next(slot,path);
                    var next=Belt(slot);
                    link.SetLocalPositionAndRotation(path+offset,Bend(next-path));
                    path=next;
                }
            }
            static void Tripod(MeshBuild b)
            {
                var journal=P(0,-.226f,0);
                CannonModel.Profile(b,Vector3.zero,Y,24,(-.326f,.028f,10),(-.308f,.04f,1),
                    (-.239f,.042f,1),(-.227f,.072f,10),(-.192f,.073f,1),
                    (-.182f,.052f,10),(-.101f,.044f,10),(-.088f,.063f,1),(-.071f,.063f,1));
                for(int i=0;i<3;i++)
                {
                    var foot=P(i==2?0:i==0?-.406f:.406f,-1.19f,i==2?-.552f:.291f);
                    var axis=(foot-journal).normalized;
                    var mid=Vector3.Lerp(journal,foot,.63f);
                    Rod(b,journal,mid,.027f);
                    Rod(b,mid,foot,.021f,10);
                    b.BevelBox(foot,P(.126f,.037f,.105f),2,.008f);
                    Bolt(b,foot+P(.037f,.02f,0),Y,.009f);
                    b.Cylinder(mid-axis*.059f,mid+axis*.017f,.032f,10,16);
                    b.Beam(mid, P(0,-.44f,0),.017f,1);
                }
                b.Cylinder(Y*-.453f,Y*-.281f,.027f,10,16);
                b.BevelBox(P(0,-.076f,0),P(.157f,.042f,.107f),1,.008f);
                for(int s=-1;s<=1;s+=2)
                {
                    b.BevelBox(P(.068f*s,-.029f,0),P(.02f,.114f,.083f),1,.006f);
                    Bearing(b,P(.078f*s,0,0),X*s,.033f);
                }
                b.Cylinder(P(0,-.19f,-.032f),P(0,-.19f,-.272f),.012f,10,16);
                var c=P(0,-.19f,-.26f);
                Ring(b,c-Z*.008f,c+Z*.01f,.06f,.052f,10);
                for(int i=0;i<3;i++)b.Beam(c,c+Quaternion.Euler(0,0,120*i)*Y*.055f,.009f,10);
                Grip(b,c+P(.047f,-.026f,-.039f),Z,.075f,.012f,1);
            }
            static void Receiver(MeshBuild b)
            {
                b.BevelBox(P(0,-.023f,-.112f),P(.107f,.065f,.416f),2,.006f);
                b.BevelBox(P(0,.005f,-.087f),P(.108f,.031f,.305f),10,.006f);
                b.BevelBox(P(0,.019f,-.139f),P(.152f,.019f,.125f),6,.004f);
                FeedTray(b);
                b.BevelBox(P(0,-.001f,-.305f),P(.121f,.106f,.033f),10,.006f);
                b.Cylinder(P(0,-.007f,-.321f),P(0,-.007f,-.355f),.038f,2,24);
                Bearing(b,P(0,-.007f,-.351f),-Z,.033f);
                for(int s=-1;s<=1;s+=2)
                {
                    b.BevelBox(P(s*.05f,-.018f,-.104f),P(.013f,.064f,.391f),10,.003f);
                    b.BevelBox(P(s*.054f,.014f,-.255f),P(.012f,.056f,.083f),2,.003f);
                    for(int i=0;i<7;i++)Bolt(b,P(s*.057f,-.028f,-.276f+i*.054f),X*s,.006f);
                    b.BevelBox(P(0,.032f,-.139f+s*.052f),P(.15f,.018f,.012f),10,.003f);
                    b.Beam(P(s*.042f,.029f,-.304f),P(s*.108f,.026f,-.378f),.024f,10);
                    b.Beam(P(s*.042f,-.038f,-.307f),P(s*.108f,-.105f,-.382f),.024f,10);
                    Grip(b,P(s*.108f,-.038f,-.389f),Y,.147f,.0195f,1);
                    Bolt(b,P(s*.108f,.029f,-.396f),-Z,.008f);
                }
                b.BevelBox(P(0,-.027f,-.376f),P(.062f,.034f,.028f),2,.006f);
                for(int j=-3;j<=3;j++)b.Box(P(.007f*j,-.027f,-.39f),P(.003f,.025f,.002f),10);
                b.BevelBox(P(.055f,.023f,-.142f),P(.012f,.021f,.086f),15,.003f);
                // Front trunnion, vented jacket and rows of cooling holes.
                b.BevelBox(P(0,-.002f,.06f),P(.119f,.112f,.082f),2,.007f);
                CannonModel.Profile(b,Vector3.zero,Z,24,(.086f,.05f,2),(.119f,.05f,10),(.13f,.043f,10),
                    (.303f,.043f,2),(.312f,.046f,10),(.329f,.046f,10),(.333f,.03f,10),(.321f,.027f,15));
                for(int i=0;i<9;i++)
                {
                    var q=Quaternion.AngleAxis(i*40,Z);
                    for(int j=0;j<6;j++)
                    {
                        var p=q*P(0,.042f,.147f+j*.026f+.009f*(i%2));
                        b.Cylinder(p,p+q*Y*.002f,.009f,15,12);
                    }
                }
                b.BevelBox(P(-.176f,-.167f,-.139f),P(.16f,.011f,.21f),1,.003f);
                b.BevelBox(P(-.342f,-.326f,-.295f),P(.154f,.012f,.211f),1,.003f);
                for(int s=-1;s<=1;s+=2)
                {
                    b.Beam(P(-.036f,-.037f,-.151f+.079f*s),P(-.114f,-.163f,-.14f+s*.078f),.017f,10);
                    b.Beam(P(-.176f,-.167f,-.139f+s*.072f),P(-.342f,-.326f,-.295f+s*.08f),.019f,1);
                }
            }
            static void FeedTray(MeshBuild b)
            {
                var c=P(0,.029f,-.139f);
                b.BevelBox(c,P(.145f,.004f,.084f),10,.0013f);
                b.Box(c+Y*.002f,P(.121f,.001f,.063f),2);
                // A dished carrier with two running surfaces, a stop and
                // the articulated inlet shoe at the left of the receiver.
                for(int s=-1;s<=1;s+=2)
                {
                    var rail=c+P(-.009f,.003f,.0235f*s-.010f);
                    b.BevelBox(rail,P(.119f,.004f,.007f),6,.0012f);
                    b.Box(rail+Y*.0021f,P(.108f,.0006f,.002f),10);
                    var shoe=c+P(-.078f,.002f,.041f*s);
                    b.Beam(shoe,shoe+P(-.025f,.012f,0),.009f,10);
                    b.Beam(shoe,shoe+P(.037f,-.022f,0),.008f,2);
                    b.Cylinder(shoe+P(-.023f,.011f,-.006f),shoe+P(-.023f,.011f,.006f),.006f,2,12);
                    Bolt(b,shoe+P(-.023f,.011f,.006f*s),Z*s,.0033f,6);
                    for(int j=-1;j<=1;j+=2)
                        Bolt(b,c+P(.061f*j,.012f,.052f*s),Y,.0036f);
                    var fork=c+P(.038f,.004f,s*.015f);
                    b.BevelBox(fork,P(.033f,.0095f,.011f),10,.0016f);
                    b.Box(fork+P(-.01f,.005f,0),P(.006f,.002f,.012f),6);
                    Bolt(b,fork+P(.009f,.005f,0),Y,.003f,6);
                }
                var roller=c+P(-.101f,.013f,0);
                Rod(b,roller-Z*.041f,roller+Z*.041f,.0059f,6);
                b.Cylinder(roller-Z*.016f,roller+Z*.016f,.0065f,10,14);
                b.BevelBox(P(0,.021f,-.026f),P(.092f,.014f,.063f),2,.003f);
                for(int s=-1;s<=1;s+=2)
                {
                    var a=P(s*.032f,.032f,-.025f);
                    b.BevelBox(a,P(.013f,.012f,.071f),10,.002f);
                    for(int j=-1;j<=1;j+=2)Bolt(b,a+P(0,.006f,j*.023f),Y,.0032f,6);
                }
                b.BevelBox(P(0,.028f,-.027f),P(.039f,.009f,.053f),15,.003f);
                Rod(b,P(-.012f,.033f,-.047f),P(-.012f,.033f,-.006f),.004f,6);
                Rod(b,P(.012f,.033f,-.047f),P(.012f,.033f,-.006f),.004f,6);
            }
            static void Slide(MeshBuild b)
            {
                CannonModel.Profile(b,Vector3.zero,Z,20,(.245f,.024f,15),(.37f,.024f,10),(.394f,.019f,10),
                    (.743f,.016f,10),(.754f,.018f,6),(.803f,.018f,10),(.805f,.02f,10),(.846f,.02f,10),
                    (.85f,.017f,6),(.85f,.008f,10),(.793f,.008f,15),(.793f,0,15));
                b.Cylinder(P(.05f,-.002f,-.062f),P(.143f,-.002f,-.062f),.008f,6,12);
                Grip(b,P(.124f,-.002f,-.062f),X,.067f,.015f,10);
                b.Box(P(.061f,-.003f,-.039f),P(.013f,.021f,.122f),2);
            }
            static void Cover(MeshBuild b)
            {
                b.Cylinder(-X*.064f,X*.064f,.014f,10,18);
                b.BevelBox(P(0,-.002f,-.124f),P(.114f,.027f,.25f),2,.006f);
                b.BevelBox(P(0,.012f,-.113f),P(.086f,.017f,.204f),10,.004f);
                for(int side=-1;side<=1;side+=2)
                {
                    b.BevelBox(P(.046f*side,-.018f,-.111f),P(.009f,.018f,.186f),10,.002f);
                    for(int i=0;i<3;i++)Bolt(b,P(.048f*side,.011f,-.051f-.075f*i),Y,.0046f);
                    b.Beam(P(.039f,0,-.222f+side*.015f),latch+X*.028f*side,.015f,2);
                    var rail=P(side*.024f,-.019f,-.049f);
                    Rod(b,rail,rail-Z*.169f,.0051f,6);
                    for(int j=0;j<2;j++)
                    {
                        var shoe=rail-Z*(j*.16f+.0045f);
                        b.BevelBox(shoe,P(.022f,.018f,.017f),10,.003f);
                        Bolt(b,shoe-Y*.009f,-Y,.0041f,6);
                    }
                    for(int j=0;j<4;j++)Bolt(b,P(.046f*side,-.027f,-.043f-j*.046f),-Y,.0032f);
                    b.Cylinder(X*(side*.043f),X*(side*.063f),.017f,2,16);
                    Bolt(b,X*(side*.064f),X*side,.007f,6);
                }
                b.BevelBox(P(0,-.021f,-.119f),P(.063f,.016f,.044f),10,.003f);
                b.BevelBox(P(0,-.029f,-.119f),P(.047f,.009f,.032f),2,.002f);
                b.Beam(P(.018f,-.034f,-.114f),P(-.018f,-.034f,-.131f),.008f,6);
                for(int s=-1;s<=1;s+=2)
                {
                    var tip=P(.017f*s,-.033f,-.122f+.008f*s);
                    b.Cylinder(tip,tip-Y*.008f,.006f,10,12);
                    Bolt(b,tip-Y*.008f,-Y,.0037f);
                }
                for(int i=0;i<8;i++)
                    b.Cylinder(P(-.024f,-.019f,-.149f-.005f*i),P(-.024f,-.019f,-.152f-.005f*i),.0072f,10,14);
                b.BevelBox(P(0,-.017f,-.061f),P(.031f,.006f,.043f),10,.0015f);
                CannonModel.Mark(b,"27",P(0,-.0205f,-.061f),X,-Z,.012f,14,0);
                b.BevelBox(latch,P(.078f,.02f,.036f),10,.004f);
                for(int j=-4;j<=4;j++)b.Box(latch+P(j*.007f,.01f,0),P(.003f,.0025f,.031f),2);
                Top(b,"M-50",P(0,.021f,-.132f),.017f);
                Top(b,"12-7",P(0,.021f,-.164f),.009f,12);
                b.Box(P(0,.02f,-.227f),P(.036f,.003f,.009f),9);
            }
            static void Can(MeshBuild b)
            {
                b.BevelBox(P(0,-.005f,0),P(.131f,.153f,.184f),0,.005f);
                b.BevelBox(P(0,.065f,0),P(.135f,.015f,.189f),1,.003f);
                b.BevelBox(P(0,-.078f,0),P(.136f,.013f,.189f),1,.003f);
                b.Box(P(.03f,.073f,0),P(.043f,.002f,.111f),15);
                b.BevelBox(P(-.031f,.073f,0),P(.057f,.007f,.154f),0,.002f);
                b.Box(P(-.031f,.077f,0),P(.041f,.001f,.108f),1);
                Top(b,"50",P(-.031f,.078f,.023f),.019f,12);
                Top(b,"B 7",P(-.031f,.078f,-.013f),.011f,12);
                // The curved belt exits over the upper roller. Its tangent
                // supports the first exposed round on a replacement can.
                var inlet=P(.052f,.0875f,0);
                Rod(b,inlet-Z*.057f,inlet+Z*.057f,.0084f,10);
                b.Cylinder(inlet-Z*.018f,inlet+Z*.018f,.0089f,6,14);
                Rod(b,P(.013f,.077f,-.055f),P(.013f,.077f,.055f),.006f,10);
                for(int side=-1;side<=1;side+=2)
                {
                    var flange=P(.035f,.079f,side*.057f);
                    b.BevelBox(flange,P(.061f,.023f,.007f),1,.002f);
                    b.Cylinder(inlet+Z*(.053f*side),inlet+Z*(.061f*side),.011f,1,16);
                    Bolt(b,inlet+Z*(.061f*side),Z*side,.0044f,6);
                    for(int j=-1;j<=1;j+=2)
                    {
                        var clip=P(.061f*side,-.001f,j*.059f);
                        b.BevelBox(clip,P(.016f,.129f,.015f),1,.003f);
                        Bolt(b,clip+Y*.051f+X*(side*.008f),X*side,.0035f);
                        Bolt(b,P(.052f*j,.073f,side*.081f),Y,.004f);
                    }
                    var end=P(side*.046f,.043f,-.096f);
                    b.BevelBox(end,P(.015f,.031f,.009f),10,.002f);
                    b.Cylinder(end,handle+X*.049f*side,.004f,6,10);
                    b.BevelBox(P(side*.054f,-.025f,-.092f),P(.008f,.084f,.007f),1,.003f);
                    Bolt(b,end-Z*.004f,-Z,.004f);
                }
                Grip(b,handle,X,.102f,.011f,11);
                Text(b,"50 CAL",P(0,.006f,-.0926f),.016f,12);
                Text(b,"LINK",P(0,-.024f,-.0926f),.012f,12);
                b.Box(P(0,-.056f,-.0924f),P(.073f,.007f,.001f),12);
            }
            static void Sights(MeshBuild b)
            {
                var p=P(0,.129f,-.285f);
                Reflector(b,p,.027f,2);
                b.BevelBox(P(0,.077f,-.285f),P(.021f,.072f,.016f),2,.003f);
                for(int s=-1;s<=1;s+=2)
                {
                    b.Beam(P(.039f*s,.049f,-.288f),P(s*.026f,.12f,-.288f),.011f,10);
                    b.Box(P(s*.023f,.115f,.245f),P(.005f,.06f,.021f),2);
                }
                b.BevelBox(P(0,.07f,.245f),P(.054f,.059f,.029f),2,.004f);
                b.Box(P(0,.111f,.245f),P(.004f,.027f,.006f),10);
                b.Box(P(0,.124f,.245f),P(.0045f,.005f,.0065f),9);
            }
        }
    }
}
