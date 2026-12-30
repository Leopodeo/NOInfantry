using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class DirectModel
    {
        // Two independent feedways, one native simulation. The carrier bridge
        // lifts both covers together. Each cassette runs on its own side rail.
        sealed class Twin : Rig
        {
            static readonly Vector3 hinge=P(0,.122f,-.062f),catchBar=P(0,.048f,-.313f);
            static readonly Vector3 bail=P(0,.054f,-.127f);
            const float Pitch=.0325f;
            readonly Transform lids;
            readonly Transform[] guns=new Transform[2],installed=new Transform[2],spare=new Transform[2],
                strip=new Transform[2],dial=new Transform[2],feed=new Transform[14];
            static int Side(int i)=>i==0?-1:1;
            static Quaternion Lift(float t)=>Quaternion.AngleAxis(63*t,X);
            static Vector3 Box(int s,float t)=>Vector3.Lerp(P(.455f*s,-.183f,-.413f),P(.316f*s,-.001f,-.226f),t)
                +P(s*.018f,.049f,-.027f)*Mathf.Sin(Mathf.PI*t);
            internal Twin(Transform root,Transform tube,Vector3 port,bool portable)
            {
                Stages=new[]{"LIFT FEED BRIDGE","SEAT LEFT BOX","SEAT RIGHT BOX","LOCK FEED BRIDGE"};
                Eye=P(-.071f,.358f,-.985f);Look=P(0,.24f,.24f);Sight=P(0,.249f,-.663f);
                Grips=P(-.059f,-.046f,-.585f);Width=.141f;
                var openEye=P(-.077f,.542f,-.699f);
                Eyes=new[]{openEye,P(-.136f,.42f,-.835f),P(.136f,.42f,-.835f),openEye};
                End=Z*(port.z>.92f&&port.z<2.4f?port.z:1.26f);
                Part(root,portable?"23 air portable carriage":"23 bearing and pan",b=>{
                    Pedestal(b,portable?.84f:.392f,portable?.198f:.302f,.196f);
                    if(portable)
                    {
                        b.BevelBox(P(0,-.833f,0),P(.56f,.103f,.564f),1,.018f);
                        for(int i=0;i<3;i++)
                        {
                            var tip=Quaternion.Euler(0,60+120*i,0)*Z*.716f-Y*.931f;
                            b.Beam(-Y*.72f,tip,.074f,1);
                            b.BevelBox(tip,P(.174f,.067f,.165f),2,.009f);
                            Bolt(b,tip+Y*.035f,Y,.021f);
                        }
                    }
                    Controls(b,Grips,Width,P(0,-.181f,0),true);
                });
                Part(tube,"23 twin breech and transfer",Head);
                lids=Part(tube,"23 synchronized cover pair",Doors,hinge);
                for(int i=0;i<2;i++)
                {
                    int s=Side(i);
                    guns[i]=Part(tube,"23 fluted recoil group",Barrel,X*(s*.095f));
                    guns[i].localScale=P(1,1,End.z/1.26f);
                    installed[i]=Part(tube,"23 folded steel cassette",Cassette,Box(s,1));
                    spare[i]=Part(tube,"23 folded steel cassette",Cassette,Box(s,0));
                    strip[i]=Part(spare[i],"23 reserve strip "+i,b=>{
                        for(int j=0;j<4;j++)BeltCell(b,P(s*(j-1.5f)*Pitch,.084f,0),1,Pitch,s);
                    });
                    dial[i]=Part(tube,"23 needle",b=>Needle(b,.038f),P(s*.098f,.009f,-.413f));
                    for(int j=0;j<7;j++)feed[i*7+j]=Part(tube,"23 linked round "+i,
                        b=>BeltCell(b,Vector3.zero,1,Pitch,s));
                }
            }
            internal override bool UseLeft(int step)=>step==1;
            internal override Vector3 Point(int step,float t)=>step==1||step==2?Box(step==1?-1:1,t)+bail:
                hinge+Lift(step==0?t:1-t)*catchBar;
            internal override Vector3 Port(int shot)=>P(Throw(shot)*.196f,-.064f,-.112f);
            internal override float Throw(int shot)=>Side(shot&1);
            internal override void Move(float phase,float recoil,int loaded,int reserve,float advance,int shot)
            {
                float open=Stroke(phase,0)-Stroke(phase,3);
                lids.localRotation=Lift(open);
                for(int i=0;i<2;i++)
                {
                    int s=Side(i);
                    float replace=Stroke(phase,1+i);
                    float away=Ease(.26f,.96f,phase);
                    float cycle=(shot&1)==i?Mathf.Max(advance,recoil):0;
                    guns[i].localPosition=P(s*.095f,0,-.052f*cycle);
                    var end=Box(s,1);
                    installed[i].SetLocalPositionAndRotation(end+P(.146f*s*away,-.45f*away*away,.079f*away),
                        Quaternion.Euler(0,0,-s*36*away));
                    Show(installed[i],away<1);
                    spare[i].localPosition=Box(s,replace);
                    // A final odd round still leaves the other empty box and
                    // its bail on the rails for the gunner to re-seat.
                    bool extra=reserve>i||phase>0&&(loaded>0||reserve>0);
                    Show(spare[i],extra);
                    bool idle=phase<=0;
                    Show(strip[i],idle&&reserve>i);
                    int count=((idle?loaded:Mathf.Max(loaded,reserve))+(i==0?1:0))/2;
                    float run=idle?1:Ease(.655f,1,replace);
                    dial[i].localRotation=Quaternion.AngleAxis(Mathf.Lerp(123,-123,Mathf.Clamp01(count/25f)*run),Z);
                    // The pickup strip remains clipped to the moving box.
                    // As the guide engages, its inboard end draws across the
                    // tray. New links appear only at the cassette mouth.
                    var box=idle?end:spare[i].localPosition;
                    float lead=Mathf.Lerp(s*box.x-1.5f*Pitch,.116f,run);
                    float z=Mathf.Lerp(box.z,end.z,run);
                    float height=Mathf.Lerp(box.y+.084f,.079f,run);
                    float Rise(float t)=>height+run*.029f*Mathf.Sin(t*15);
                    for(int j=0;j<7;j++)
                    {
                        var link=feed[i*7+j];
                        float t=(j+(idle?cycle:0))*Pitch;
                        bool visible=j<count&&lead+t<=s*box.x+.065f;
                        Show(link,visible);if(!visible)continue;
                        var center=P(s*(lead+t),Rise(t),z);
                        float slope=Mathf.Atan2(Rise(t+Pitch)-center.y,Pitch);
                        link.SetLocalPositionAndRotation(center,Quaternion.AngleAxis(s*slope*Mathf.Rad2Deg,Z));
                    }
                }
            }
            static void Head(MeshBuild b)
            {
                b.BevelBox(P(0,-.074f,-.116f),P(.371f,.079f,.552f),1,.015f);
                b.BevelBox(P(0,.015f,-.374f),P(.354f,.187f,.058f),0,.017f);
                Plate(b,P(0,.083f,-.405f),"AA-23",.145f,.037f);
                b.BevelBox(P(0,0,-.399f),P(.06f,.118f,.021f),1,.007f);
                Bolt(b,P(0,.033f,-.41f),-Z,.012f);Bolt(b,P(0,-.033f,-.41f),-Z,.012f);
                for(int s=-1;s<=1;s+=2)
                {
                    var p=X*s*.095f;
                    b.BevelBox(p+P(0,-.005f,-.046f),P(.164f,.12f,.606f),1,.012f);
                    b.BevelBox(p+P(0,.027f,-.214f),P(.166f,.06f,.196f),10,.006f);
                    b.BevelBox(p+P(0,.045f,-.207f),P(.151f,.029f,.161f),2,.004f);
                    Raceway(b,s);
                    Gauge(b,P(.098f*s,.009f,-.413f),.038f,s<0?"L":"R");
                    for(int k=-1;k<=1;k+=2)Bolt(b,P(s*.15f,k*.059f+.016f,-.403f),-Z,.0085f);
                    b.Cylinder(p+P(0,.039f,.004f),p+P(0,.039f,.26f),.079f,1,24);
                    b.Cylinder(p+P(0,.091f,.004f),p+P(0,.091f,.302f),.037f,10,18);
                    b.Cylinder(p+P(0,.091f,.256f),p+P(0,.091f,.501f),.021f,6,16);
                    Rod(b,p+P(0,.091f,.479f),p+P(0,.091f,.558f),.027f);
                    b.Beam(p+P(0,.09f,.522f),p+P(0,.01f,.526f),.044f,10);
                    Bolt(b,p+P(0,.091f,.004f),-Z,.015f);
                    var c=Box(s,1);
                    for(int k=-1;k<=1;k+=2)
                    {
                        var lip=c+P(s*.096f*k,-.078f,0);
                        b.BevelBox(lip,P(.016f,.056f,.246f),10,.004f);
                        b.Beam(lip+Z*.108f,p+P(0,-.079f,-.097f),.033f,1);
                        b.Beam(lip-Z*.106f,p+P(0,-.079f,-.322f),.031f,1);
                        Bolt(b,lip-Z*.124f,-Z,.007f);
                    }
                    var store=Box(s,0);
                    b.BevelBox(store-Y*.092f,P(.208f,.02f,.233f),1,.005f);
                    for(int j=-1;j<=1;j+=2)
                    {
                        var rail=store+P(j*.093f,-.084f,0);
                        b.BevelBox(rail,P(.012f,.026f,.226f),10,.003f);
                        Bolt(b,rail-Z*.114f,-Z,.0046f,6);
                        Bolt(b,store+P(j*.081f,-.082f,-.105f),Y,.0046f);
                    }
                    b.Beam(store-Y*.099f,p+P(0,-.094f,-.263f),.027f,10);
                    b.Beam(store+P(0,-.098f,.091f),p+P(0,-.09f,-.146f),.024f,10);
                    Loom(b,p+P(s*.078f,-.063f,-.3f),p+P(s*.113f,-.166f,-.36f),
                        p+P(s*.161f,-.131f,-.09f),p+P(s*.115f,-.042f,-.058f));
                }
                // Open ring sight, with intermediate lead ring and four
                // narrow bridges. No opaque disc over the player's crosshair.
                var sight=P(0,.249f,.124f);
                b.BevelBox(P(0,.116f,.124f),P(.049f,.119f,.043f),10,.006f);
                Reflector(b,sight,.096f);
                Ring(b,sight-Z*.002f,sight+Z*.002f,.044f,.042f,2,2,40);
                for(int j=0;j<4;j++)
                {
                    var q=Quaternion.AngleAxis(45+j*90,Z);
                    b.Box(sight+q*Y*.064f,P(.0022f,.043f,.003f),2,q);
                }
            }
            static void Raceway(MeshBuild b,int s)
            {
                var axis=X*s;
                var datum=P(s*.095f,.059f,-.226f);
                // A dark milled recess between two narrow hardened raceways.
                // Keep the beds and opposed pawls visible on the empty side.
                b.BevelBox(datum,P(.162f,.006f,.169f),10,.002f);
                b.Box(datum+Y*.0031f,P(.143f,.001f,.152f),15);
                for(int j=-1;j<=1;j+=2)
                {
                    var rail=datum+P(0,.0045f,.054f*j);
                    b.BevelBox(rail,P(.15f,.006f,.016f),6,.0017f);
                    b.Box(rail+Y*.0031f,P(.142f,.001f,.004f),10);
                    var rim=datum+P(.012f*s,.008f,.087f*j);
                    b.BevelBox(rim,P(.183f,.024f,.013f),1,.003f);
                    for(int k=-1;k<=1;k+=2)Bolt(b,rim+P(.074f*k,.012f,0),Y,.0048f,10);
                    var shoe=datum+P(.09f*s,.008f,.082f*j);
                    b.Beam(shoe,shoe+P(.036f*s,.016f,0),.014f,10);
                    b.Beam(shoe-P(0,.036f,0),shoe+P(.038f*s,.014f,0),.012f,1);
                    var stop=datum+P(-.041f*s,.006f,.021f*j);
                    b.BevelBox(stop,P(.052f,.007f,.022f),10,.002f);
                    b.BevelBox(stop+P(.019f*s,.003f,0),P(.018f,.018f,.021f),6,.004f);
                    Bolt(b,stop-axis*.014f+Y*.004f,Y,.0042f);
                    var abutment=datum+P(-.07f*s,.011f,.037f*j);
                    b.BevelBox(abutment,P(.013f,.02f,.051f),10,.002f);
                    b.Box(abutment+Y*.0105f,P(.004f,.001f,.029f),6);
                }
                for(int n=0;n<3;n++)
                {
                    var finger=datum+P((-.018f+.032f*n)*s,.003f,0);
                    b.BevelBox(finger,P(.019f,.004f,.074f),10,.0015f);
                    b.Box(finger+Y*.002f,P(.005f,.001f,.064f),2);
                }
                var roller=datum+P(s*.126f,.023f,0);
                Rod(b,roller-Z*.087f,roller+Z*.087f,.0095f,6);
                for(int k=-1;k<=1;k+=2)
                {
                    b.Cylinder(roller+Z*(.063f*k),roller+Z*(.077f*k),.011f,10,16);
                    Bolt(b,roller+Z*(.088f*k),Z*k,.0056f);
                }
                // Pair of capped pins at the base of each hinged cover.
                var pivot=datum+P(0,-.006f,.118f);
                b.BevelBox(pivot,P(.14f,.02f,.039f),0,.005f);
                for(int j=-1;j<=1;j+=2)
                {
                    var hub=pivot+X*(.05f*j);
                    b.Cylinder(hub,hub+Y*.015f,.013f,10,16);
                    Bolt(b,hub+Y*.015f,Y,.0075f,6);
                }
                b.Box(pivot+Y*.0105f,P(.059f,.001f,.021f),2);
                Top(b,s<0?"L 13":"R 13",pivot+Y*.0113f,.011f);
            }
            static void Doors(MeshBuild b)
            {
                b.Cylinder(-X*.198f,X*.198f,.019f,10,20);
                for(int s=-1;s<=1;s+=2)
                {
                    var p=P(s*.095f,0,-.139f);
                    b.BevelBox(p,P(.169f,.048f,.294f),0,.013f);
                    b.BevelBox(p+Y*.021f,P(.072f,.025f,.246f),1,.007f);
                    b.BevelBox(p-Y*.025f,P(.116f,.016f,.214f),10,.005f);
                    b.BevelBox(p-Y*.032f,P(.083f,.009f,.196f),2,.003f);
                    var slide=p-Y*.039f;
                    Rod(b,slide-Z*.084f,slide+Z*.084f,.009f,6);
                    for(int i=0;i<7;i++)
                    {
                        var y=slide-Z*(.021f+i*.007f);
                        b.Cylinder(y-Z*.002f,y+Z*.002f,.012f,10,14);
                    }
                    var claw=slide+Z*.017f;
                    b.BevelBox(claw,P(.081f,.024f,.049f),1,.005f);
                    b.BevelBox(claw-Y*.012f,P(.053f,.009f,.031f),10,.002f);
                    b.Beam(claw+P(-.018f,-.016f,-.011f),claw+P(.018f,-.016f,.011f),.009f,6);
                    for(int j=-1;j<=1;j+=2)
                    {
                        var bearing=slide+Z*(.085f*j);
                        b.BevelBox(bearing,P(.053f,.026f,.025f),10,.004f);
                        Bolt(b,bearing-Y*.013f,-Y,.005f,6);
                        Bolt(b,claw+P(.027f*j,-.0125f,0),-Y,.0045f,6);
                        var edge=p+X*(.063f*j);
                        b.BevelBox(edge-Y*.026f,P(.016f,.017f,.224f),1,.003f);
                        b.Box(edge-Y*.0346f,P(.006f,.001f,.17f),10);
                        var trunnion=X*(s*.095f+.044f*j);
                        b.Cylinder(trunnion-X*.021f,trunnion+X*.021f,.024f,1,16);
                        for(int u=-1;u<=1;u+=2)
                        {
                            Bolt(b,p+P(.061f*j,.024f,.111f*u),Y,.007f);
                            Bolt(b,edge+P(0,-.035f,.099f*u),-Y,.004f);
                        }
                        b.Box(p+P(.053f*j,.024f,0),P(.005f,.002f,.148f),1);
                    }
                    var serial=p+P(0,-.026f,-.127f);
                    b.BevelBox(serial,P(.095f,.008f,.026f),2,.002f);
                    CannonModel.Mark(b,s<0?"L  038":"R  038",serial-Y*.0044f,X,-Z,.013f,14,0);
                    Bolt(b,X*(s*.199f),X*s,.012f,6);
                    b.Beam(p-Z*.125f,catchBar+X*s*.088f,.024f,1);
                    b.BevelBox(p+P(s*.094f,0,-.026f),P(.068f,.026f,.141f),1,.005f);
                    Top(b,s<0?"L":"R",p+Y*.034f,.028f);
                }
                Grip(b,catchBar,X,.198f,.018f);
            }
            static void Cassette(MeshBuild b)
            {
                b.BevelBox(P(0,-.01f,0),P(.174f,.15f,.192f),0,.008f);
                b.BevelBox(P(0,.058f,0),P(.18f,.02f,.198f),1,.004f);
                b.BevelBox(P(0,-.079f,0),P(.18f,.016f,.196f),1,.004f);
                b.Box(P(0,.068f,0),P(.159f,.002f,.175f),15);
                for(int j=-1;j<=1;j+=2)
                {
                    var rim=P(0,.071f,.086f*j);
                    b.BevelBox(rim,P(.168f,.016f,.011f),1,.002f);
                    for(int i=-1;i<=1;i+=2)
                    {
                        var at=rim+X*(i*.071f);
                        b.Cylinder(at-Y*.002f,at+Y*.007f,.0075f,10,12);
                        Bolt(b,at+Y*.008f,Y,.0045f,6);
                    }
                    var roller=P(j*.073f,.072f,0);
                    Rod(b,roller-Z*.075f,roller+Z*.075f,.007f,10);
                    b.Cylinder(roller-Z*.017f,roller+Z*.017f,.0076f,6,14);
                }
                for(int s=-1;s<=1;s+=2)
                {
                    var p=P(s*.074f,.034f,-.101f);
                    b.BevelBox(p,P(.019f,.048f,.014f),10,.003f);
                    b.Cylinder(p,p+P(0,.02f,-.026f),.005f,6,10);
                    b.Cylinder(p+P(0,.02f,-.026f),bail,.005f,10,10);
                    b.BevelBox(P(s*.065f,-.034f,-.096f),P(.017f,.074f,.009f),1,.003f);
                    Bolt(b,p-Z*.008f,-Z,.005f);
                    Bolt(b,P(s*.065f,-.057f,-.101f),-Z,.004f,6);
                    var wall=P(s*.087f,-.009f,0);
                    b.BevelBox(wall,P(.005f,.106f,.144f),1,.002f);
                    for(int j=-1;j<=1;j+=2)
                    {
                        var at=wall+Z*(.061f*j);
                        b.BevelBox(at,P(.011f,.125f,.016f),0,.003f);
                        Bolt(b,at+P(.006f*s,.047f,0),X*s,.0046f);
                        Bolt(b,at+P(.006f*s,-.047f,0),X*s,.0046f);
                        b.Beam(wall+P(.001f*s,.039f,.048f*j),wall+P(.001f*s,-.039f,-.048f*j),.008f,1);
                    }
                }
                Grip(b,bail,X,.115f,.012f,12);
                Text(b,"23 HE",P(0,-.013f,-.0968f),.018f);
                Text(b,"B 25",P(0,-.043f,-.0968f),.012f,12);
            }
            static void Barrel(MeshBuild b)
            {
                CannonModel.Profile(b,Vector3.zero,Z,24,(.16f,.064f,10),(.274f,.064f,10),(.302f,.055f,1),
                    (.531f,.055f,1),(.561f,.035f,10),(.61f,.033f,10),(.632f,.026f,6),(1.075f,.024f,10),
                    (1.091f,.045f,1),(1.217f,.045f,10),(1.248f,.054f,10),(1.26f,.052f,6),
                    (1.26f,.022f,10),(1.237f,.019f,15),(1.041f,.019f,15),(1.041f,0,15));
                for(int k=0;k<8;k++)b.Cylinder(Z*(.338f+.021f*k),Z*(.345f+.021f*k),.057f,10,20);
                for(int side=-1;side<=1;side+=2)
                for(int j=0;j<4;j++)
                    b.Box(P(side*.044f,0,1.116f+j*.027f),P(.003f,.023f,.015f),15);
            }
        }
    }
}
