using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // The camera is at chassis-space zero. Use metres here and transform
        // this part of the shared mesh into display space just once on creation.
        sealed partial class CabFrame
        {
            const float FloorY=-1.110f,WallX=.815f,RearZ=-1.022f,CeilingY=.344f;
            void Room(bool driver,bool armored)
            {
                int start=b.vertices.Count;
                if(driver)
                {
                    FamilyFront(armored);
                    Sidewalls(armored);
                    Overhead(true,armored||series==CabSeries.AirDefense);
                }
                else OperatorRoom();
                Footwell(driver);
                CrewSeat(driver);
                Stowage(driver,armored);
                var turn=Quaternion.Inverse(faceTilt);
                for(int n=start;n<b.vertices.Count;n++)
                    b.vertices[n]=turn*(b.vertices[n]-faceOrigin);
            }
            void Panel(float x,float y,float z,float w,float h,float d,int paint)=>
                b.Box(P(x,y,z),P(w,h,d),paint);
            void Skin(Vector3 a,Vector3 c,Vector3 d,Vector3 e,int paint)
            {
                b.Quad(a,c,d,e,paint);b.Quad(e,d,c,a,paint);
            }
            void Rail(Vector3 a,Vector3 c,float r,int color)=>b.Cylinder(a,c,r,color,10);
            void Strap(Vector3 a,Vector3 c,float w,int color)
            {
                var d=Vector3.right*(.5f*w);
                Skin(a-d,a+d,c+d,c-d,color);
            }
            void Windscreen()
            {
                // Sloped, full width truck windshield and corner lights.
                // All apertures show the active battlefield with no proxy image.
                const float end=.624f,top=.307f,roof=1.056f,bottom=-.225f,sill=.767f;
                Panel(0,.329f,roof,1.299f,.055f,.071f,1);
                Panel(0,top-.004f,roof-.005f,1.262f,.019f,.044f,15);
                Panel(0,bottom,sill,1.290f,.045f,.093f,2);
                Panel(0,-.685f,sill+.018f,1.304f,.899f,.081f,1);
                Skin(P(-WallX,CeilingY,.481f),P(WallX,CeilingY,.481f),
                    P(end,CeilingY,roof+.015f),P(-end,CeilingY,roof+.015f),1);
                for(int s=-1;s<=1;s+=2)
                {
                    var a=P(s*end,bottom,sill);var c=P(s*end,top,roof);
                    var d=P(s*WallX,top,.488f);var e=P(s*WallX,bottom,.488f);
                    b.Beam(a,c,.052f,1);
                    b.Beam(a-P(.020f*s,0,.023f),c-P(.020f*s,0,.023f),.018f,2);
                    b.Beam(d,c,.065f,1);b.Beam(a,e,.072f,2);
                    b.Beam(d,e,.060f,1);
                    Skin(d,c,c+Vector3.up*.053f,d+Vector3.up*.053f,1);
                    Skin(e,a,P(a.x,FloorY,a.z),P(e.x,FloorY,e.z),2);
                    // Laminated seals around the two fixed quarter windows.
                    var liner=P(.016f*s,.008f,.009f);
                    b.Beam(c-liner,d-liner,.018f,15);
                    b.Beam(a-liner,e-liner,.013f,15);
                    for(int i=1;i<=3;i++)
                    {
                        var mount=Vector3.Lerp(a,c,i*.25f);
                        b.Box(mount,P(.056f,.018f,.063f),10,Quaternion.Euler(28.5f,0,0));
                    }
                    var pull=P(.613f*s,.226f,.842f);
                    Rail(pull,pull-P(0,0,.19f),.013f,2);
                    for(int i=0;i<2;i++)
                    {
                        var point=pull-P(0,0,.19f*i);
                        Rail(point,point+P(0,.126f,0),.012f,2);
                    }
                    // Blades parked along the lower edge. Keep the driver's
                    // sight line and both of the front corner windows clear.
                    float x=s*.48f;
                    var shaft=P(x,-.201f,.755f);
                    Rail(shaft,shaft+P(0,.008f,.052f),.016f,10);
                    b.Beam(shaft,P(x*.58f,-.167f,.793f),.012f,2);
                    b.Beam(P(.054f*s,-.159f,.804f),P(.513f*s,-.181f,.79f),.010f,15);
                }
            }

            void ArmoredFront()
            {
                // Three separately framed direct-view blocks. The central
                // opening is continuous and the outer two wrap around the seat.
                void Port(Vector3 left,Vector3 right)
                {
                    Vector3 On(Vector3 at,float y,float k=1)=>P(at.x*k,y,at.z*k);
                    const float top=.182f,baseY=-.181f;
                    var a=On(left,top);var d=On(right,top);
                    var f=On(left,baseY);var g=On(right,baseY);
                    Skin(a,d,On(right,CeilingY),On(left,CeilingY),1);
                    Skin(f,g,On(right,FloorY),On(left,FloorY),1);
                    b.Beam(a,d,.048f,2);b.Beam(f,g,.050f,2);
                    // Overlap the sloped armor seam at the header to keep
                    // bright sky from leaking through when the hull rolls.
                    b.Beam(On(left,.335f),On(right,.335f),.038f,1);
                    b.Beam(a,f,.058f,1);b.Beam(d,g,.058f,1);
                    for(int sign=-1;sign<=1;sign+=2)
                    {
                        float y=sign>0?top-.022f:baseY+.023f;
                        b.Beam(On(left,y,.97f),On(right,y,.97f),.017f,15);
                        b.Beam(On(left,y,.982f),On(right,y,.982f),.021f,4);
                    }
                    var insetL=Vector3.Lerp(left,right,.039f);
                    var insetR=Vector3.Lerp(right,left,.039f);
                    b.Beam(On(insetL,top,.97f),On(insetL,baseY,.97f),.023f,2);
                    b.Beam(On(insetR,top,.97f),On(insetR,baseY,.97f),.023f,2);
                    b.Beam(On(left,.254f,.96f),On(right,.254f,.96f),.081f,10);
                    b.Beam(On(left,.254f,.92f),On(right,.254f,.92f),.061f,2);
                    for(int j=0;j<2;j++)
                    {
                        var p=Vector3.Lerp(left,right,.13f+.74f*j);
                        Rail(On(p,.25f,.87f),On(p,.25f,.961f),.017f,1);
                        Rail(On(p,.25f,.864f),On(p,.25f,.89f),.011f,10);
                        b.Beam(On(p,.249f,.859f),On(p,.215f,.859f),.009f,6);
                    }
                }
                var front=P(.387f,0,.869f);
                Port(P(-front.x,0,front.z),front);
                for(int side=-1;side<=1;side+=2)
                {
                    var turn=P(front.x*side,0,front.z);
                    var corner=P(WallX*side,0,.49f);
                    Port(turn,corner);
                    b.Beam(turn+P(0,.348f,0),turn-P(0,.647f,0),.070f,2);
                    var clip=turn+P(-.035f*side,.252f,-.088f);
                    Plate(clip.x,clip.y,clip.z,.07f,.041f,.029f,1,.004f);
                    Bolt(clip.x,clip.y,clip.z-.016f,.009f);
                }
                Skin(P(-WallX,CeilingY,.485f),P(WallX,CeilingY,.485f),
                    P(front.x,CeilingY,front.z),P(-front.x,CeilingY,front.z),1);
                // Suspended brow pad below the main optical head.
                Plate(0,.219f,.738f,.405f,.064f,.123f,2,.014f);
                Plate(0,.208f,.680f,.363f,.049f,.035f,15,.010f);
                for(int s=-1;s<=1;s+=2)
                    Plate(s*.214f,.261f,.747f,.044f,.137f,.062f,1,.005f);
            }
            void Sidewalls(bool armored)
            {
                float glassTop=armored?.153f:.245f,sill=armored?-.149f:-.213f;
                float near=armored?-.171f:-.352f,far=armored?.345f:.455f;
                SideGlass(ref glassTop,ref sill,ref near,ref far);
                float middle=(near+far)*.5f,span=far-near;
                for(int s=-1;s<=1;s+=2)
                {
                    float x=WallX*s;
                    // Inside surfaces, deep return at the glass and hinge pillar.
                    Panel(x,(FloorY+sill)*.5f,-.265f,.075f,sill-FloorY,1.56f,Fascia);
                    Panel(x,(CeilingY+glassTop)*.5f,-.265f,.075f,CeilingY-glassTop,1.56f,Fascia);
                    Panel(x,0,(RearZ+near)*.5f,.077f,.73f,near-RearZ,Fascia);
                    Panel(x,0,(far+.49f)*.5f,.077f,.73f,.501f-far,Fascia);
                    float inside=s*.779f;
                    Panel(inside,glassTop,middle,.065f,.049f,span+.054f,2);
                    Panel(inside,sill,middle,.075f,.052f,span+.063f,2);
                    for(int e=-1;e<=1;e+=2)
                    {
                        float z=e<0?near:far;
                        Panel(inside,(glassTop+sill)*.5f,z,.061f,glassTop-sill,.051f,2);
                        Panel(s*.755f,(glassTop+sill)*.5f,z-e*.027f,.035f,glassTop-sill,.014f,15);
                        Panel(s*.75f,e<0?sill+.024f:glassTop-.025f,middle,
                            .032f,.012f,span,armored?4:15);
                        for(int j=0;j<2;j++)
                            Rail(P(s*.747f,j==0?sill:glassTop,z),P(s*.739f,j==0?sill:glassTop,z),.009f,10);
                    }
                    // Reinforced door card, impact pad and recessed grab handle.
                    Plate(s*.764f,-.618f,.028f,.049f,.659f,.775f,10,.014f);
                    Plate(s*.737f,-.605f,.035f,.023f,.544f,.719f,2,.007f);
                    Plate(s*.716f,-.622f,.023f,.029f,.355f,.637f,Fascia,.008f);
                    for(int j=0;j<5;j++)
                        Panel(s*.697f,-.674f,.230f-j*.103f,.012f,.177f,.008f,2);
                    Plate(s*.688f,-.434f,.019f,.103f,.066f,.537f,2,.011f);
                    Plate(s*.655f,-.408f,.011f,.083f,.043f,.431f,11,.011f);
                    var handleA=P(s*.676f,-.318f,-.077f);
                    var handleB=P(s*.676f,-.318f,.117f);
                    Rail(handleA,handleB,.016f,15);
                    Rail(handleA,handleA+P(s*.077f,0,0),.013f,10);
                    Rail(handleB,handleB+P(s*.077f,0,0),.013f,10);
                    // Recessed latch lever ahead of the side handle.
                    Plate(s*.732f,-.308f,.244f,.067f,.088f,.131f,1,.009f);
                    Rail(P(s*.717f,-.30f,.276f),P(s*.676f,-.30f,.276f),.019f,2);
                    b.Beam(P(s*.684f,-.30f,.276f),P(s*.676f,-.32f,.187f),.019f,10);
                    Panel(s*.675f,-.32f,.195f,.023f,.024f,.025f,8);
                    // A pillar-mounted intercom receiver with two padded cups
                    // and a cable retained against the frame.
                    float handsetZ=near-.101f;
                    Panel(s*.755f,-.01f,handsetZ,.066f,.336f,.132f,2);
                    Panel(s*.719f,.01f,handsetZ,.028f,.218f,.079f,10);
                    b.Beam(P(s*.667f,-.082f,handsetZ),P(s*.667f,.107f,handsetZ),.031f,2);
                    for(int e=-1;e<=1;e+=2)
                    {
                        var ear=P(s*.711f,e*.11f,handsetZ);
                        Rail(ear,ear-P(s*.058f,0,0),.043f,2);
                        Rail(ear-P(s*.056f,0,0),ear-P(s*.067f,0,0),.037f,15);
                        Rail(ear-P(s*.066f,0,0),ear-P(s*.069f,0,0),.026f,1);
                    }
                    Panel(s*.644f,.019f,handsetZ,.015f,.075f,.020f,10);
                    if(s>0)
                    {
                        // Integrated keypad on the right-side intercom.
                        Plate(.646f,.006f,handsetZ,.032f,.121f,.068f,2,.006f);
                        Panel(.626f,.039f,handsetZ,.007f,.028f,.055f,4);
                        for(int row=0;row<4;row++)for(int col=0;col<3;col++)
                            Panel(.628f,.012f-row*.016f,handsetZ+(col-1)*.018f,.012f,.011f,.013f,
                                row==3&&col!=1?col==0?7:9:10);
                    }
                    var receiver=P(s*.721f,-.275f,handsetZ-.067f);
                    Rail(receiver,receiver+P(s*.061f,0,0),.018f,10);
                    Rail(receiver,receiver-P(s*.008f,0,0),.014f,2);
                    Cable(P(s*.689f,-.140f,handsetZ),P(s*.603f,-.445f,handsetZ-.019f),
                        receiver-P(s*.006f,0,0),.006f,15);
                    // Fixed stanchion and visible cable clips aft of each door.
                    Panel(s*.747f,-.367f,-.555f,.091f,1.438f,.067f,2);
                    Rail(P(s*.688f,-.813f,-.556f),P(s*.688f,.339f,-.556f),.014f,15);
                    for(int j=0;j<4;j++)
                        Plate(s*.702f,.269f-.303f*j,-.555f,.068f,.026f,.047f,10,.006f);
                }
            }

            void Overhead(bool driver,bool armored)
            {
                Panel(0,.381f,-.27f,1.688f,.074f,1.574f,1);
                Panel(0,.326f,-.653f,1.566f,.053f,.089f,2);
                for(int side=-1;side<=1;side+=2)
                {
                    float x=side*.649f;
                    Panel(x,.319f,-.245f,.189f,.054f,1.479f,2);
                    // Long cable trays and protective emergency light strips.
                    for(int j=0;j<3;j++)
                        Rail(P(x+side*j*.030f,.277f,-.962f),P(x+side*j*.030f,.277f,.492f),
                            j==0?.014f:.009f,j==0?15:10);
                    for(int j=0;j<5;j++)
                        Panel(x+side*.027f,.272f,.391f-.301f*j,.118f,.041f,.022f,1);
                    float lamp=side*.476f;
                    Plate(lamp,.333f,-.068f,.124f,.046f,.373f,2,.008f);
                    Plate(lamp,.308f,-.068f,.091f,.016f,.331f,10,.004f);
                    Panel(lamp,.299f,-.068f,.063f,.005f,.292f,armored?7:14);
                    for(int j=0;j<5;j++)
                        Panel(lamp,.296f,-.190f+.063f*j,.081f,.006f,.009f,1);
                    for(int n=0;n<2;n++)
                    {
                        var start=P(side*.559f,.239f,.291f-n*.777f);
                        Rail(start,start+P(0,0,.177f),.013f,15);
                        for(int j=0;j<2;j++)
                        {
                            var at=start+P(0,0,.177f*j);
                            Rail(at,at+P(0,.099f,0),.011f,10);
                            Plate(at.x,.319f,at.z,.041f,.032f,.041f,2,.005f);
                        }
                    }
                }
                if(armored)
                {
                    // A concentric hatch liner, retaining dogs, hinges and two
                    // transverse release bars distinguish the armored station.
                    var hub=P(0,.329f,-.072f);
                    void Layer(float y,float r,int paint)=>b.Cylinder(hub,hub+P(0,y,0),r,paint,36);
                    Layer(-.011f,.379f,10);Layer(-.026f,.354f,2);Layer(-.029f,.309f,15);
                    Layer(-.031f,.286f,1);Layer(-.036f,.203f,2);Layer(-.041f,.044f,10);
                    for(int j=0;j<12;j++)
                    {
                        var q=Quaternion.AngleAxis(j*30,Vector3.up);
                        var bolt=hub+q*P(0,-.026f,.333f);
                        b.Cylinder(bolt,bolt-P(0,.007f,0),.009f,6,6);
                        if((j&1)==0)
                            b.Box(hub+q*P(0,-.042f,.259f),P(.044f,.031f,.107f),10,q);
                    }
                    for(int s=-1;s<=1;s+=2)
                    {
                        var handle=hub+P(s*.102f,-.094f,-.125f);
                        Rail(handle,handle+P(0,0,.25f),.014f,2);
                        Rail(handle,handle+P(0,.066f,0),.012f,10);
                        Rail(handle+P(0,0,.25f),handle+P(0,.066f,.25f),.012f,10);
                        Rail(handle+P(0,0,.036f),handle+P(0,0,.062f),.015f,8);
                    }
                }
                else
                {
                    // Truck headlining, folding visor and windshield header.
                    for(int i=-1;i<=1;i++)
                        Plate(i*.253f,.345f,-.176f,.233f,.041f,.873f,11,.008f);
                    Plate(0,.324f,.608f,1.238f,.045f,.141f,2,.007f);
                    if(series==CabSeries.Truck||series==CabSeries.Utility)
                    {
                        Plate(0,.311f,.818f,.437f,.042f,.258f,1,.006f);
                        Rail(P(-.246f,.283f,.92f),P(.246f,.283f,.92f),.013f,10);
                    }
                }
                // Independent systems panel over the forward sight line.
                Plate(0,.314f,.501f,.473f,.079f,.156f,2,.009f);
                Plate(0,.311f,.422f,.424f,.052f,.009f,10,.002f);
                for(int i=0;i<6;i++)
                {
                    float x=-.145f+.058f*i;
                    Plate(x,.31f,.414f,.034f,.037f,.024f,2,.005f);
                    Panel(x,.318f,.401f,.018f,.006f,.003f,i==(driver?1:4)?7:6);
                    Panel(x,.302f,.401f,.021f,.003f,.002f,15);
                }
                Bolt(-.192f,.311f,.417f,.007f);Bolt(.192f,.311f,.417f,.007f);
            }
            void Footwell(bool driver)
            {
                Panel(0,FloorY-.034f,-.076f,1.688f,.073f,1.976f,2);
                // Anti-slip mat, two seat tracks, lower dash bracket and loom.
                Plate(0,FloorY+.003f,.35f,1.1f,.022f,.759f,15,.003f);
                for(int s=-1;s<=1;s+=2)
                {
                    Plate(s*.194f,FloorY+.026f,-.146f,.059f,.036f,.623f,10,.005f);
                    Panel(s*.194f,FloorY+.043f,-.146f,.025f,.009f,.609f,15);
                    for(int i=0;i<11;i++)
                        Panel(.301f*s,FloorY+.016f,.105f+.052f*i,.442f,.009f,.012f,2);
                    Panel(s*.487f,-.812f,.589f,.048f,.543f,.067f,10);
                    b.Beam(P(s*.486f,-.902f,.624f),P(s*.419f,-.65f,.413f),.031f,2);
                    Rail(P(s*.473f,-.97f,.514f),P(s*.473f,-.542f,.514f),.015f,15);
                    Plate(s*.489f,-.52f,.450f,.044f,.225f,.255f,2,.008f);
                }
                Panel(0,-.725f,.681f,1.04f,.179f,.073f,2);
                for(int n=-1;n<=1;n+=2)
                {
                    var p=PedalPoint(n<0?14:15);
                    if(driver)
                    {
                        Plate(p.x,p.y-.018f,p.z,.149f,.054f,.090f,2,.009f);
                        Rail(p-Vector3.right*.071f,p+Vector3.right*.071f,.015f,10);
                        b.Beam(p+P(0,0,.033f),p+P(0,.103f,.137f),.020f,10);
                    }
                    else
                    {
                        // Station footrests instead of duplicated driver pedals.
                        var at=P(n*.151f,-1.017f,.331f);
                        b.Box(at,P(.168f,.031f,.288f),10,Quaternion.Euler(-17,0,0));
                        for(int i=0;i<7;i++)
                            b.Box(at+P(0,.019f+.0096f*(i-3),.0315f*(i-3)),
                                P(.154f,.014f,.012f),15,Quaternion.Euler(-17,0,0));
                        b.Beam(at,at+P(0,-.089f,.108f),.048f,1);
                    }
                }
            }

            void CrewSeat(bool driver)
            {
                // Compact head restraint leaves both aft corners visible when
                // the occupant looks over either shoulder.
                Plate(0,-.969f,-.083f,.411f,.208f,.401f,2,.016f);
                Plate(0,-.837f,-.068f,.473f,.060f,.447f,10,.011f);
                Plate(0,-.779f,-.053f,.441f,.092f,.392f,11,.026f);
                Plate(0,-.434f,-.317f,.444f,.661f,.070f,2,.019f);
                Plate(0,-.431f,-.258f,.396f,.586f,.095f,11,.022f);
                Plate(0,-.031f,-.316f,.237f,.168f,.107f,2,.025f);
                Plate(0,-.022f,-.275f,.184f,.147f,.069f,11,.019f);
                for(int n=0;n<5;n++)Plate(0,-.211f-.101f*n,-.204f,.233f,.091f,.035f,3,.009f);
                for(int s=-1;s<=1;s+=2)
                {
                    Rail(P(.07f*s,-.175f,-.309f),P(.07f*s,-.098f,-.309f),.011f,10);
                    Plate(.194f*s,-.407f,-.236f,.078f,.49f,.123f,2,.021f);
                    Plate(.196f*s,-.744f,-.047f,.079f,.111f,.361f,2,.018f);
                    Plate(.194f*s,-.712f,.019f,.072f,.062f,.172f,1,.016f);
                    // The restraints are hung on the edges of the seat.
                    var mount=P(.163f*s,-.146f,-.231f);
                    var lower=P(.183f*s,-.623f,-.147f);
                    Strap(mount,mount+P(0,0,.073f),.042f,3);
                    Strap(mount+P(0,0,.073f),lower,.042f,3);
                    Plate(.166f*s,-.281f,-.153f,.051f,.064f,.021f,2,.005f);
                    Plate(.166f*s,-.281f,-.142f,.034f,.015f,.005f,10,.001f);
                    Plate(.185f*s,-.659f,-.137f,.048f,.081f,.045f,2,.005f);
                    Panel(.185f*s,-.65f,-.113f,.031f,.028f,.005f,s<0?10:9);
                    if(driver)
                    {
                        Rail(P(.263f*s,-.726f,-.192f),P(.263f*s,-.473f,-.174f),.020f,10);
                        Plate(.263f*s,-.465f,-.044f,.086f,.056f,.297f,11,.015f);
                    }
                }
            }

            void Stowage(bool driver,bool armored)
            {
                Panel(0,-.367f,RearZ,1.681f,1.465f,.079f,1);
                Panel(0,.269f,-.972f,1.544f,.087f,.069f,2);
                Panel(0,-.882f,-.972f,1.548f,.069f,.071f,10);
                Plate(0,-.302f,-.97f,.609f,.989f,.049f,10,.013f);
                Plate(0,-.298f,-.941f,.527f,.925f,.033f,1,.010f);
                Plate(0,-.254f,-.912f,.428f,.686f,.047f,2,.010f);
                for(int i=0;i<5;i++)
                    Plate(0,.014f-.13f*i,-.887f,.370f,.093f,.017f,11,.007f);
                for(int s=-1;s<=1;s+=2)
                {
                    Panel(s*.295f,-.362f,-.898f,.041f,1.212f,.052f,2);
                    Rail(P(s*.347f,.282f,-.911f),P(s*.347f,-.869f,-.911f),.016f,10);
                    for(int n=0;n<4;n++)Panel(s*.347f,.136f-.282f*n,-.903f,.057f,.033f,.054f,2);
                }

                // An equipment rack on the left and a folded jump seat on the
                // right give a different silhouette over each shoulder.
                Panel(-.57f,-.286f,-.836f,.427f,.984f,.231f,2);
                for(int level=0;level<4;level++)
                {
                    float y=.080f-level*.218f;
                    Plate(-.565f,y,-.730f,.39f,.187f,.189f,1,.012f);
                    Plate(-.565f,y,-.628f,.352f,.156f,.026f,10,.006f);
                    Plate(-.635f,y+.022f,-.61f,.127f,.063f,.014f,2,.004f);
                    Panel(-.635f,y+.022f,-.601f,.103f,.041f,.005f,level==0?4:15);
                    if(level==0)
                    {
                        // Short receive meter and status lights on the upper radio.
                        for(int j=0;j<7;j++)
                            Panel(-.677f+j*.0136f,y+.02f,-.597f,.0095f,.007f+j*.002f,.002f,j<4?7:1);
                        Rail(P(-.452f,y+.043f,-.61f),P(-.452f,y+.043f,-.604f),.008f,7);
                        Rail(P(-.481f,y+.043f,-.61f),P(-.481f,y+.043f,-.604f),.008f,8);
                    }
                    else if(level==1)
                    {
                        for(int n=0;n<5;n++)Panel(-.635f,y+.007f+n*.0075f,-.597f,.09f,.004f,.003f,10);
                    }
                    for(int n=0;n<4;n++)
                    {
                        Panel(-.679f+n*.029f,y-.041f,-.611f,.019f,.015f,.019f,n==0?7:2);
                        Panel(-.479f,y-.031f+n*.019f,-.614f,.109f,.010f,.008f,2);
                    }
                    Rail(P(-.53f,y,-.619f),P(-.53f,y,-.585f),.024f,2);
                    Rail(P(-.53f,y,-.586f),P(-.53f,y,-.579f),.017f,1);
                    for(int edge=-1;edge<=1;edge+=2)
                    {
                        float x=-.566f+.165f*edge;
                        Rail(P(x,y-.056f,-.572f),P(x,y+.056f,-.572f),.009f,2);
                        for(int n=-1;n<=1;n+=2)
                            Rail(P(x,y+.055f*n,-.572f),P(x,y+.055f*n,-.626f),.009f,10);
                    }
                }
                for(int n=0;n<3;n++)
                {
                    float x=-.684f+.089f*n;
                    Cable(P(x,.136f,-.725f),P(x+.022f,.337f,-.473f),
                        P(x+.024f,.332f,-.337f),.009f,n==1?10:15);
                }

                Plate(.574f,-.326f,-.86f,.371f,.683f,.114f,2,.019f);
                Plate(.576f,-.305f,-.797f,.331f,.572f,.075f,armored?3:11,.013f);
                Plate(.576f,-.388f,-.722f,.347f,.386f,.103f,2,.017f);
                Plate(.576f,-.390f,-.678f,.292f,.324f,.046f,1,.010f);
                Plate(.58f,.065f,-.833f,.255f,.142f,.133f,11,.023f);
                for(int side=-1;side<=1;side+=2)
                {
                    float x=.576f+.112f*side;
                    Rail(P(x,-.592f,-.824f),P(x,-.611f,-.668f),.021f,10);
                    Strap(P(x,.006f,-.755f),P(x,-.203f,-.641f),.038f,2);
                    Strap(P(x,-.203f,-.641f),P(x,-.552f,-.64f),.038f,2);
                    Plate(x,-.175f,-.654f,.051f,.047f,.036f,10,.004f);
                    Panel(x,-.175f,-.635f,.029f,.017f,.004f,15);
                }
                Rail(P(.405f,-.601f,-.676f),P(.747f,-.601f,-.676f),.019f,2);
                Plate(.591f,-.831f,-.72f,.339f,.194f,.254f,driver?3:1,.015f);
                Plate(.591f,-.732f,-.72f,.353f,.035f,.267f,2,.005f);
                Panel(.591f,-.814f,-.592f,.154f,.042f,.017f,10);

                // Bracketed extinguisher, valve, pressure gauge and short hose.
                var foot=P(-.574f,-.997f,.227f);
                Rail(foot,foot+P(0,.324f,0),.059f,9);
                b.Frustum(foot+P(0,.324f,0),foot+P(0,.364f,0),.059f,.024f,9,16);
                Rail(foot+P(0,.364f,0),foot+P(0,.398f,0),.021f,10);
                b.Beam(foot+P(0,.392f,0),foot+P(0,.421f,.104f),.019f,2);
                Rail(foot+P(0,.378f,0),foot+P(.044f,.378f,0),.023f,10);
                Rail(foot+P(.044f,.378f,0),foot+P(.046f,.378f,0),.017f,12);
                for(int i=0;i<2;i++)
                {
                    var ring=foot+P(0,.048f+i*.205f,0);
                    Rail(ring,ring+P(0,.033f,0),.062f,2);
                    b.Beam(ring,ring-P(.135f,0,0),.034f,10);
                }
                Cable(foot+P(0,.383f,0),foot+P(.126f,.432f,-.132f),foot+P(.029f,.112f,-.073f),.009f,15);
            }
        }

        static Vector3 PedalPoint(int i)=>new Vector3(i==14?-.113f:.141f,-1.052f,.374f);
        static void BuildPedal(MeshBuild b,int i)
        {
            int start=b.vertices.Count;
            var pivot=PedalPoint(i);
            bool brake=i==14;
            float w=brake?.122f:.078f;
            var rake=Quaternion.Euler(23f,0,0);
            Vector3 On(float x,float y,float z)=>pivot+rake*new Vector3(x,y,z);
            b.Box(On(0,.087f,0),new Vector3(w,.164f,.027f),10,rake);
            b.Box(On(0,.087f,-.014f),new Vector3(w-.011f,.151f,.009f),2,rake);
            for(int j=0;j<7;j++)
                b.Box(On(0,.029f+.019f*j,-.021f),new Vector3(w-.017f,.009f,.0055f),15,rake);
            b.Cylinder(On(-.057f,0,0),On(.057f,0,0),.017f,2,12);
            var turn=Quaternion.Inverse(faceTilt);
            for(int n=start;n<b.vertices.Count;n++)
                b.vertices[n]=turn*(b.vertices[n]-faceOrigin);
        }
    }
}
