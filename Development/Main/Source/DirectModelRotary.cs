using UnityEngine;

namespace NOInfantry.Squads
{
    internal sealed partial class DirectModel
    {
        // PIVADS has a separate electric drive, rotating six-tube cluster,
        // vertical drum carrier and overhead belt guide. All read the same
        // confirmed burst and the same paused/reversible mechanical stroke.
        sealed class Rotary : Rig
        {
            static readonly Vector3 pivot=P(-.374f,.184f,-.104f);
            static readonly Vector3 grip=P(.028f,.037f,-.302f);
            static readonly Vector3 handle=P(-.035f,.206f,.016f);
            static readonly Vector3 dial=P(-.091f,.004f,-.497f);
            static readonly Vector3 tach=P(.083f,.004f,-.497f);
            readonly Transform rotor,shroud,door,oldDrum,replacement,remaining,speed,drive,leader;
            readonly Transform[] belt=new Transform[12];
            float spin,clock;
            static Quaternion Lift(float f)=>Quaternion.AngleAxis(67*f,X);
            static Vector3 Slide(float t)=>Vector3.Lerp(P(-.548f,-.141f,-.544f),P(-.374f,-.039f,-.205f),t)
                +P(-.027f,.036f,0)*Mathf.Sin(Mathf.PI*t);
            static Vector3 Feed(float i)
            {
                float bend=Mathf.Clamp01((i-8)/3.2f);
                return P(-.045f-.028f*Mathf.Min(i,8)-.054f*Mathf.Sin(1.5708f*bend),
                    .166f+.018f*Mathf.Sin(Mathf.Clamp01(i/8)*Mathf.PI)-.056f*(1-Mathf.Cos(bend*1.5708f)),
                    -.276f);
            }
            static Vector3 HandleAt(float lay)=>Feed(9.7f*(1-lay))+P(0,.019f,-.067f);
            internal Rotary(Transform root,Transform tube)
            {
                Stages=new[]{"OPEN DRUM YOKE","SWING IN DRUM","FEED THE CHUTE","LOCK DRUM YOKE"};
                Eye=P(-.109f,.38f,-1.012f);Sight=P(-.081f,.289f,-.724f);Look=P(-.06f,.258f,.31f);
                Grips=P(-.069f,-.041f,-.626f);Width=.142f;End=Z*1.557f;
                var openEye=P(-.191f,.575f,-.731f);
                Eyes=new[]{openEye,P(-.333f,.478f,-.768f),P(-.073f,.529f,-.748f),openEye};
                Part(root,"20 pan and linked grips",b=>{
                    Pedestal(b,.302f,.202f,.183f);
                    Controls(b,Grips,Width,P(0,-.17f,-.08f),true);
                });
                shroud=Part(tube,"20 stator and feed throat",Stator);
                Part(tube,"20 directional receiver and sight",Tracker);
                rotor=Part(tube,"20 six barrel rotor",Rotor);
                drive=Part(tube,"20 spindle and generator",Motor,P(.254f,-.021f,-.351f));
                door=Part(tube,"20 overarm and retention pawls",Yoke,pivot);
                oldDrum=Part(tube,"20 corrugated drum",Drum,Slide(1));
                replacement=Part(tube,"20 corrugated drum",Drum,Slide(0));
                remaining=Part(shroud,"20 count pointer",b=>Needle(b,.052f),dial);
                speed=Part(shroud,"20 drive pointer",b=>Needle(b,.052f),tach);
                leader=Part(tube,"20 chute pull tab",Tab);
                for(int j=0;j<belt.Length;j++)belt[j]=Part(tube,"20 AP belt",b=>Cartridge(b,.86f,true));
            }
            internal override bool UseLeft(int step)=>step!=2;
            internal override Vector3 Point(int step,float t)=>step switch
            {
                1=>Slide(t)+handle,
                2=>HandleAt(t),
                _=>pivot+Lift(step==0?t:1-t)*grip
            };
            internal override Vector3 Port(int shot)=>P(.264f,-.083f,-.253f);
            internal override void Move(float phase,float recoil,int loaded,int reserve,float advance,int shot)
            {
                float opening=Stroke(phase,0)-Stroke(phase,3);
                float discard=Ease(.25f,.99f,phase),insert=Stroke(phase,1),lay=Stroke(phase,2);
                float delta=Mathf.Min(.075f,Time.deltaTime);
                spin=Mathf.MoveTowards(spin,phase<=0&&(advance>.14f||recoil>.018f)?1:0,delta*(advance>0?14:2.5f));
                clock=Mathf.Repeat(clock+3000*spin*delta,360);
                rotor.SetLocalPositionAndRotation(-Z*.018f*recoil,Quaternion.AngleAxis(clock,Z));
                drive.localRotation=Quaternion.AngleAxis(clock*.5f,Z);
                door.localRotation=Lift(opening);
                oldDrum.SetLocalPositionAndRotation(Slide(1)+P(-.425f*discard,-.515f*discard*discard,.024f*discard),
                    Quaternion.Euler(0,0,75*discard));
                Show(oldDrum,discard<1);
                replacement.localPosition=Slide(insert);
                Show(replacement,reserve>0||phase>0&&loaded>0);
                int count=phase<=0?loaded:Mathf.Max(loaded,reserve);
                float ready=phase<=0?1:lay;
                remaining.localRotation=Quaternion.AngleAxis(Mathf.Lerp(123,-123,ready*count/500f),Z);
                speed.localRotation=Quaternion.AngleAxis(Mathf.Lerp(123,-123,spin),Z);
                var shift=phase>0?Slide(insert)-Slide(1):Vector3.zero;
                leader.localPosition=HandleAt(lay)+shift-Z*.013f*Ease(3.88f,4,phase);
                Show(leader,phase>0&&phase<3.86f&&count>0);
                for(int i=0;i<belt.Length;i++)
                {
                    float slot=i+(phase<=0?advance:9.7f*(1-ready));
                    var link=belt[i];
                    Show(link,i<count&&slot<11.6f);
                    if(!link.gameObject.activeSelf)continue;
                    link.SetLocalPositionAndRotation(Feed(slot)+shift,Quaternion.AngleAxis(89*Mathf.Clamp01((slot-8)/3.2f),Z));
                }
            }
            static void Stator(MeshBuild b)
            {
                CannonModel.Cast(b,-Z*.469f,X,Y,.544f,.018f,1,0,
                    (-.206f,-.109f),(-.157f,-.166f),(.149f,-.166f),(.212f,-.114f),
                    (.212f,.089f),(.169f,.141f),(-.163f,.141f),(-.206f,.094f));
                b.BevelBox(P(0,.014f,-.472f),P(.358f,.16f,.034f),0,.011f);
                Gauge(b,dial,.052f,"AP");
                Gauge(b,tach,.052f,"RPM");
                Plate(b,P(0,-.104f,-.472f),"PIVADS",.203f,.043f);
                for(int s=-1;s<=1;s+=2)
                {
                    for(int j=-1;j<=1;j+=2)Bolt(b,P(s*.157f,.014f+j*.059f,-.489f),-Z,.0075f);
                    Bolt(b,P(s*.124f,-.106f,-.47f),-Z,.009f);
                    b.BevelBox(P(s*.158f,.143f,-.113f),P(.059f,.033f,.185f),0,.007f);
                    b.BevelBox(P(s*.158f,.143f,-.393f),P(.059f,.033f,.083f),0,.007f);
                }
                for(int j=0;j<3;j++)
                {
                    var p=P(0,.05f-.038f*j,-.49f);
                    b.Cylinder(p,p-Z*.018f,.012f,2,16);
                    b.Cylinder(p-Z*.018f,p-Z*.021f,.008f,j==2?9:j==1?12:4,14);
                }
                CannonModel.Profile(b,Vector3.zero,Z,32,(.054f,.169f,1),(.083f,.174f,1),(.112f,.173f,10),
                    (.232f,.141f,1),(.244f,.138f,1),(.259f,.138f,10),(.275f,.128f,10),(.375f,.128f,2),
                    (.386f,.124f,10),(.39f,.104f,10),(.238f,.104f,15));
                EquipmentGeometry.Fasteners(b,Z*.387f,Z,.115f,.006f,12,10);
                for(int j=0;j<13;j++)
                {
                    var q=Quaternion.Euler(0,0,j*(360f/13));
                    b.Box(q*P(.129f,0,.323f),P(.012f,.02f,.069f),10,q);
                }
                b.BevelBox(P(-.098f,.14f,-.276f),P(.31f,.022f,.151f),10,.006f);
                b.BevelBox(P(.068f,.159f,-.271f),P(.148f,.061f,.186f),0,.011f);
                for(int j=0;j<2;j++)
                {
                    float z=j==0?-.353f:-.198f;
                    b.Beam(P(-.023f,.156f,z),P(-.269f,.161f,z),.014f,6);
                    b.Beam(P(-.265f,.157f,z),P(-.293f,.135f,z),.013f,10);
                }
                b.Beam(P(-.103f,.116f,-.103f),pivot,.047f,1);
                b.Cylinder(pivot-X*.086f,pivot+X*.094f,.026f,1,20);
                for(int j=0;j<2;j++)
                {
                    var baseAt=Slide(j==0?1:0)-Y*.166f;
                    b.Cylinder(baseAt-Y*.025f,baseAt,.167f,1,28);
                    b.Cylinder(baseAt-Y*.032f,baseAt-Y*.023f,.141f,10,28);
                    b.Beam(baseAt-Y*.024f,P(-.142f,-.129f,-.281f-j*.12f),.048f,1);
                    for(int k=-1;k<=1;k+=2)
                    {
                        var lug=baseAt+X*.163f*k;
                        b.BevelBox(lug,P(.029f,.083f,.061f),10,.006f);
                        Bolt(b,lug-Z*.032f,-Z,.01f);
                    }
                }
                Loom(b,P(.153f,-.117f,-.411f),P(.287f,-.188f,-.492f),
                    P(.352f,-.26f,-.341f),P(.313f,-.082f,-.139f),.012f);
                Loom(b,P(-.18f,-.093f,-.412f),P(-.27f,-.219f,-.542f),
                    P(-.241f,-.316f,-.126f),P(-.111f,-.159f,-.074f),.01f);
            }
            static void Rotor(MeshBuild b)
            {
                b.Cylinder(Z*.267f,Z*.481f,.052f,10,24);
                for(int i=0;i<6;i++)
                {
                    var q=Quaternion.AngleAxis(i*60,Z);
                    var p=q*X*.079f;
                    CannonModel.Profile(b,p,Z,16,(.288f,.026f,10),(.428f,.026f,10),(.434f,.022f,6),
                        (.638f,.022f,10),(.721f,.023f,6),(.731f,.021f,10),(1.417f,.021f,10),
                        (1.465f,.026f,10),(1.476f,.029f,6),(1.55f,.029f,10),
                        (1.557f,.024f,6),(1.557f,.012f,10),(1.454f,.012f,15),(1.454f,0,15));
                    foreach(float z in new[]{.671f,1.202f})
                    {
                        b.Box(q*P(.112f,0,z),P(.041f,.043f,.061f),1,q);
                        b.Box(q*P(.041f,0,z),P(.058f,.025f,.034f),10,q);
                        Bolt(b,q*P(.111f,0,z-.031f),-Z,.007f);
                    }
                }
                foreach(float z in new[]{.671f,1.202f})
                {
                    Ring(b,Z*(z-.021f),Z*(z+.021f),.12f,.1f,10,2,36);
                    b.Cylinder(Z*(z-.023f),Z*(z+.023f),.042f,10,18);
                }
            }
            static void Tracker(MeshBuild b)
            {
                // Offset rangefinder beside an unobstructed backup sight.
                var p=P(.261f,.234f,.062f);
                b.Beam(P(.159f,.079f,-.04f),p-Y*.029f,.087f,1);
                b.BevelBox(p,P(.195f,.144f,.318f),0,.019f);
                b.BevelBox(p+Y*.069f,P(.203f,.024f,.322f),1,.008f);
                b.Cylinder(p-Z*.155f,p-Z*.195f,.051f,2,22);
                Ring(b,p-Z*.218f,p-Z*.193f,.049f,.035f,10);
                b.Cylinder(p-Z*.204f,p-Z*.195f,.036f,7,24);
                Ring(b,p+Z*.153f,p+Z*.221f,.064f,.052f,10);
                b.Cylinder(p+Z*.166f,p+Z*.182f,.052f,4,24);
                for(int s=-1;s<=1;s+=2)Bolt(b,p+P(.07f*s,.038f,-.16f),-Z,.007f);
                Loom(b,p-Y*.07f,p+P(.052f,-.217f,-.082f),P(.163f,.18f,-.243f),P(.138f,.105f,-.35f),.008f);
                b.BevelBox(P(-.081f,.174f,-.056f),P(.058f,.162f,.058f),1,.006f);
                Reflector(b,P(-.081f,.289f,-.056f),.062f);
                var housing=P(.254f,-.021f,-.097f);
                b.Cylinder(housing-Z*.259f,housing+Z*.192f,.087f,1,24);
                for(int i=0;i<8;i++)
                {
                    var q=Quaternion.AngleAxis(i*45,Z);
                    b.Box(housing+q*P(0,.085f,.006f),P(.019f,.013f,.283f),10,q);
                }
                Ring(b,housing-Z*.267f,housing-Z*.234f,.092f,.063f,10);
                b.Cylinder(housing-Z*.246f,housing-Z*.24f,.064f,15,20);
            }
            static void Motor(MeshBuild b)
            {
                b.Cylinder(-Z*.008f,Z*.009f,.016f,6,16);
                for(int j=0;j<10;j++)
                {
                    var q=Quaternion.AngleAxis(36*j,Z);
                    b.Box(q*P(0,.035f,0),P(.012f,.047f,.011f),10,q*Quaternion.Euler(0,38,-21));
                }
            }
            static void Yoke(MeshBuild b)
            {
                b.Cylinder(-X*.074f,X*.074f,.029f,10,20);
                for(int s=-1;s<=1;s+=2)
                {
                    float x=.028f+s*.077f;
                    b.BevelBox(P(x,.006f,-.128f),P(.036f,.039f,.272f),1,.008f);
                    b.Beam(P(x,.003f,-.245f),grip+X*s*.077f,.021f,10);
                    b.BevelBox(P(x,-.018f,-.223f),P(.029f,.028f,.036f),2,.004f);
                    Bolt(b,P(x,.026f,-.223f),Y,.009f);
                }
                b.BevelBox(P(.184f,.031f,-.174f),P(.226f,.034f,.17f),0,.008f);
                b.BevelBox(P(.192f,.019f,-.174f),P(.184f,.024f,.149f),10,.006f);
                Top(b,"20 AP",P(.192f,.0487f,-.176f),.024f);
                for(int s=-1;s<=1;s+=2)
                    b.Box(P(.192f,.0484f,-.174f+s*.047f),P(.148f,.0015f,.007f),12);
                Grip(b,grip,X,.177f,.017f);
            }
            static void Drum(MeshBuild b)
            {
                CannonModel.Profile(b,Vector3.zero,Y,32,(-.166f,0,1),(-.166f,.151f,10),(-.16f,.16f,1),
                    (-.147f,.16f,1),(-.142f,.154f,10),(.117f,.154f,0),(.125f,.162f,1),(.14f,.162f,1),
                    (.144f,.156f,10),(.144f,.137f,10),(.149f,.134f,0),(.149f,.09f,0),(.157f,.086f,1),
                    (.157f,0,10));
                for(int i=0;i<24;i++)
                {
                    if(i>=11&&i<=13)continue;
                    var q=Quaternion.AngleAxis(15*i,Y);
                    b.Box(q*P(0,-.015f,.154f),P(.018f,.253f,.009f),1,q);
                }
                for(int s=-1;s<=1;s+=2)
                {
                    b.Cylinder(Y*(.089f*s),Y*(.089f*s+.012f),.161f,1,32);
                    var p=handle+Z*(s*.074f);
                    b.Beam(p,p-Y*.065f,.016f,10);
                    Bolt(b,p-Y*.048f-X*.01f,-X,.0075f);
                }
                Grip(b,handle,Z,.16f,.015f,12);
                Plate(b,P(0,.007f,-.156f),"20 AP",.117f,.042f);
                b.BevelBox(P(.059f,.15f,-.069f),P(.061f,.024f,.139f),2,.004f);
                b.Box(P(.059f,.162f,-.069f),P(.047f,.001f,.126f),15);
                EquipmentGeometry.Fasteners(b,Y*.149f,Y,.119f,.0065f,12,10);
            }
            static void Tab(MeshBuild b)
            {
                b.BevelBox(P(0,-.008f,.043f),P(.025f,.012f,.094f),10,.003f);
                b.BevelBox(Vector3.zero,P(.048f,.018f,.028f),9,.004f);
                for(int s=-1;s<=1;s++)b.Box(P(.012f*s,.009f,0),P(.004f,.002f,.021f),2);
            }
        }
    }
}
