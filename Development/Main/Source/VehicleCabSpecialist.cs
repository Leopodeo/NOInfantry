using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        sealed partial class CabFrame
        {
            // Physical starboard hardware. Status, track symbols and ammunition
            // are reported on the matching port instrument and primary displays.
            enum Outfit { Standard, Gun, Rockets, Link, Optical, Search, Director, Feed, Cooling, Array, Service }
            Outfit Equipment=>model switch
            {
                "HLT-MART"=>Outfit.Gun,
                "Truck2-MLRS"=>Outfit.Rockets,
                "HLT-TBM" or "HLT-TBM-N" or "Truck2-TBM" or "Truck2-TBM-N"=>Outfit.Link,
                "Linebreaker_SAM" or "AFV8_SAM" or "6x6_1_AA" or "LightTruck1_AA" or "UGV1_SAM"=>Outfit.Optical,
                "RadarSAM1" or "Truck2-RSAM"=>Outfit.Search,
                "SPAAG1"=>Outfit.Director,
                "SPAAG2" or "Truck2-CRAM"=>Outfit.Feed,
                "Truck2-LADS"=>Outfit.Cooling,
                "Truck2-R" or "HLT-R" or "Truck2-FC" or "HLT-FC"=>Outfit.Array,
                "Truck2-M" or "HLT-M" or "Truck2-FT" or "HLT-FT" or "HLT-E" or "UGVDozer1"=>Outfit.Service,
                _=>Outfit.Standard
            };

            // Marking strokes sit a fraction of a millimetre proud of a plate.
            // These share the interior material and take the same cabin light.
            void Inlay(float x,float y,float a,float c,float z,float width,int paint)
            {
                var from=P(x,y,z);var to=P(a,c,z);
                var edge=P(y-c,a-x,0).normalized*(width*.5f);
                b.Quad(from-edge,from+edge,to+edge,to-edge,paint);
            }
            void ArcMark(float x,float y,float r,float z,float width,int paint,float start=0,float extent=360,int n=40)
            {
                Vector3 At(float t)=>P(x+Mathf.Sin(t*Mathf.Deg2Rad)*r,y+Mathf.Cos(t*Mathf.Deg2Rad)*r,z);
                var p=At(start);
                for(int i=1;i<=n;i++)
                {
                    var q=At(start+extent*i/n);
                    Inlay(p.x,p.y,q.x,q.y,z,width,paint);
                    p=q;
                }
            }
            void Digit(int digit,float x,float y,float h,float z,int paint)
            {
                int mask=digit switch {0=>63,1=>6,2=>91,3=>79,4=>102,5=>109,6=>125,7=>7,8=>127,_=>111};
                float w=h*.29f,dy=h*.5f;
                void Stroke(int i,float u,float v,float a,float c)
                {
                    if((mask&(1<<i))!=0)Inlay(x+u,y+v,x+a,y+c,z,h*.139f,paint);
                }
                Stroke(0,-w,dy,w,dy);Stroke(1,w,dy,w,0);Stroke(2,w,0,w,-dy);
                Stroke(3,-w,-dy,w,-dy);Stroke(4,-w,-dy,-w,0);
                Stroke(5,-w,0,-w,dy);Stroke(6,-w,0,w,0);
            }
            void AngleScale(float x,float y,float radius,float z,int color,int accent,bool numbers)
            {
                int count=numbers?72:24;
                for(int i=0;i<count;i++)
                {
                    float t=i*(360f/count)*Mathf.Deg2Rad;
                    float a=Mathf.Sin(t),c=Mathf.Cos(t);
                    bool cardinal=i%(count/4)==0,major=i%(count/12)==0;
                    float inner=radius*(cardinal?.822f:major?.867f:.936f);
                    Inlay(x+a*radius,y+c*radius,x+a*inner,y+c*inner,z,
                        radius*(cardinal?.041f:major?.028f:.016f),cardinal?accent:color);
                    if(!major||!numbers)continue;
                    float u=x+a*radius*.71f,v=y+c*radius*.71f;
                    int tens=i*36/count;
                    Digit(tens/10,u-radius*.047f,v,.118f*radius,z,cardinal?accent:color);
                    Digit(tens%10,u+radius*.047f,v,.118f*radius,z,cardinal?accent:color);
                }
            }

            // Every tray lands between the same upper and lower stops. The
            // optic hood, lens switches and crew handrests stay on the inboard
            // side of the tray. Move the original intercom to the elbow rail.
            bool SpecialistStation(float cant)
            {
                var kit=Equipment;
                if(kit==Outfit.Standard||kit==Outfit.Service)return false;
                void Tray(int side)
                {
                    int start=b.vertices.Count;
                    Plate(0,0,.033f,.267f,.329f,.123f,1,.012f);
                    Plate(0,0,-.028f,.250f,.312f,.020f,10,.005f);
                    Plate(0,0,-.039f,.235f,.302f,.011f,2,.003f);
                    for(int i=-1;i<=1;i+=2)
                    {
                        Panel(.115f*i,0,-.045f,.004f,.245f,.005f,15);
                        for(int j=-1;j<=1;j+=2)
                        {
                            float x=i*.108f,y=j*.139f;
                            Disk(x,y,-.044f,.008f,.002f,15,10);
                            Disk(x,y,-.046f,.0058f,.003f,6,6);
                            Inlay(x-.003f,y-.002f,x+.003f,y+.002f,-.04935f,.00135f,15);
                        }
                    }
                    switch(kit)
                    {
                        case Outfit.Gun:ElevationCase();break;
                        case Outfit.Rockets:PodLoom();break;
                        case Outfit.Link:SealedLink();break;
                        case Outfit.Optical:SightHead(false);break;
                        case Outfit.Director:SightHead(true);break;
                        case Outfit.Search:ReceiverRack(true);break;
                        case Outfit.Array:ReceiverRack(false);break;
                        case Outfit.Feed:FeedDrive();break;
                        case Outfit.Cooling:Cooler();break;
                    }
                    var q=Quaternion.AngleAxis(side*cant,Vector3.up);
                    var center=SightTray;
                    for(int i=start;i<b.vertices.Count;i++)b.vertices[i]=center+q*b.vertices[i];
                }
                Tray(1);
                Module(Fixture.Reference,
                    P(-.659f,-.020f,.213f),-90);
                var rack=kit switch
                {
                    Outfit.Gun=>Fixture.Stow,Outfit.Rockets=>Fixture.Couplers,Outfit.Link=>Fixture.Bus,
                    Outfit.Director or Outfit.Cooling=>Fixture.Blower,Outfit.Feed=>Fixture.Cassette,
                    Outfit.Optical=>Fixture.Patch,_=>Fixture.Spool
                };
                Module(rack,P(.659f,-.020f,.213f),90);
                return true;
            }

            // A fixed relative-bearing reference, graduated every five degrees.
            // The commander's insert is a laminated chart with a pencil held
            // in two sprung clips. A gunner gets a recessed engraved ring.
            void ReferenceBoard(bool air)
            {
                // Allow for the spring clip on the paper version. The dial
                // keeps its normal center where the carrying grip sits below.
                float y=LeaderSeat?.008f:.014f;
                const float r=.092f,inner=.052f;
                int ink=LeaderSeat?1:14;
                int mark=LeaderSeat?9:8;
                if(LeaderSeat)
                {
                    Plate(0,.002f,-.051f,.213f,.265f,.021f,11,.007f);
                    Panel(0,.002f,-.062f,.196f,.238f,.003f,12);
                    Panel(0,.002f,-.064f,.192f,.229f,.002f,14);
                    Plate(0,.118f,-.071f,.129f,.028f,.023f,10,.004f);
                    Rail(P(-.078f,.121f,-.079f),P(.078f,.121f,-.079f),.006f,1);
                    Panel(0,.113f,-.084f,.064f,.004f,.004f,6);
                    Rail(P(-.088f,-.112f,-.079f),P(.072f,-.112f,-.079f),.006f,3);
                    Rail(P(.072f,-.112f,-.079f),P(.087f,-.112f,-.079f),.0066f,8);
                    for(int s=-1;s<=1;s+=2)
                        Plate(s*.055f,-.112f,-.075f,.014f,.022f,.027f,10,.003f);
                }
                else
                {
                    Disk(0,y,-.044f,.109f,.018f,10,32);
                    Disk(0,y,-.062f,.104f,.011f,15,32);
                    Disk(0,y,-.073f,.100f,.007f,1,32);
                    Disk(0,y,-.080f,.096f,.003f,2,32);
                    for(int j=0;j<20;j++)
                    {
                        var q=Quaternion.AngleAxis(j*18f,Vector3.forward);
                        b.Box(P(0,y,-.071f)+q*P(0,.104f,0),P(.009f,.006f,.020f),1,q);
                    }
                    // Reinforced connector sockets and the rolled carrying grip.
                    for(int s=-1;s<=1;s+=2)
                    {
                        Plate(s*.080f,-.111f,-.066f,.034f,.037f,.047f,1,.005f);
                        Disk(s*.080f,-.088f,-.044f,.007f,.005f,6,6);
                    }
                    Rail(P(-.082f,-.110f,-.087f),P(.082f,-.110f,-.087f),.010f,10);
                    Rail(P(-.057f,-.110f,-.087f),P(.057f,-.110f,-.087f),.012f,2);
                }
                float z=LeaderSeat?-.0655f:-.0835f;
                AngleScale(0,y,r,z,ink,mark,true);
                ArcMark(0,y,inner,z,.0014f,ink);
                if(air)
                {
                    // Concentric guides with radial sector marks, no contacts.
                    ArcMark(0,y,inner*2/3,z,.00125f,ink);
                    ArcMark(0,y,inner/3,z,.0015f,mark);
                    for(int i=0;i<8;i++)
                    {
                        float t=45*i*Mathf.Deg2Rad;
                        float x=Mathf.Sin(t),dy=Mathf.Cos(t);
                        Inlay(x*.008f,y+dy*.008f,x*inner,y+dy*inner,z-.0003f,.0014f,ink);
                    }
                }
                else
                {
                    // Printed square correction grid. The ground-axis lines
                    // carry the accent, with the grid cropped inside the circle.
                    for(int i=-4;i<=4;i++)
                    {
                        float p=.0109f*i,a=.0505f-.00157f*i*i;
                        float width=i==0?.002f:.0011f;
                        Inlay(-a,y+p,a,y+p,z,width,i==0?mark:ink);
                        Inlay(p,y-a,p,y+a,z-.0003f,width,i==0?mark:ink);
                    }
                }
            }

            // Dust-proof bayonet fitting. The flat and the opposed lugs
            // distinguish a connector from a pushbutton on the main bezel.
            void Plug(float x,float y,float z,float r,int band,bool lead)
            {
                Disk(x,y,z,r,.011f,10,10);
                Disk(x,y,z-.011f,r*.89f,.009f,band,12);
                Disk(x,y,z-.020f,r*.82f,.014f,2,12);
                for(int s=-1;s<=1;s+=2)
                    Panel(x+r*.76f*s,y,z-.026f,.006f,r*.59f,.015f,1);
                if(lead)Disk(x,y,z-.034f,r*.54f,.010f,15,10);
                else Panel(x,y,z-.035f,r*1.15f,r*.26f,.006f,10);
            }

            // Travelling quadrant. A driven shaft in the control rig moves a
            // needle over the ruled elevation arc above the milled drum.
            void ElevationCase()
            {
                Plate(0,.071f,-.060f,.208f,.125f,.036f,3,.007f);
                Disk(-.018f,.040f,-.078f,.087f,.007f,1,28);
                Disk(-.018f,.040f,-.085f,.078f,.006f,10,28);
                Disk(-.018f,.040f,-.091f,.074f,.004f,2,28);
                ArcMark(-.018f,.040f,.065f,-.0955f,.002f,12,-78,156,32);
                for(int i=-15;i<=15;i++)
                {
                    float t=i*5*Mathf.Deg2Rad;
                    float a=Mathf.Sin(t),c=Mathf.Cos(t),r=i%3==0?.052f:.058f;
                    Inlay(-.018f+a*.065f,.040f+c*.065f,-.018f+a*r,.040f+c*r,-.096f,
                        i%3==0?.0028f:.00155f,i==0?8:14);
                }
                for(int n=-2;n<=2;n++)
                {
                    float t=n*30f*Mathf.Deg2Rad;
                    float x=-.018f+Mathf.Sin(t)*.042f,y=.040f+Mathf.Cos(t)*.042f;
                    Digit(Mathf.Abs(n)*3,x-.0043f,y,.010f,-.0962f,14);
                    Digit(0,x+.0043f,y,.010f,-.0962f,14);
                }
                Disk(-.018f,.040f,-.095f,.023f,.015f,10,18);
                Disk(-.018f,.040f,-.110f,.016f,.007f,1,12);
                Disk(-.018f,.040f,-.117f,.009f,.003f,6,6);
                Plate(.082f,.060f,-.089f,.030f,.120f,.046f,1,.005f);
                Panel(.082f,.061f,-.113f,.018f,.079f,.005f,15);
                Panel(.082f,.061f,-.117f,.010f,.071f,.004f,7);
                for(int i=-1;i<=1;i++)Panel(.082f,.060f+.018f*i,-.120f,.022f,.002f,.003f,12);
                for(int s=-1;s<=1;s+=2)
                {
                    Plate(.090f*s,-.067f,-.071f,.031f,.080f,.056f,10,.006f);
                    Disk(.090f*s,-.067f,-.099f,.008f,.004f,15,8);
                }
                var axis=P(0,-.067f,-.077f);
                void Roller(float x,float a,float radius,int color)=>
                    b.Cylinder(axis+P(x,0,0),axis+P(a,0,0),radius,color,20);
                Roller(-.092f,.092f,.022f,15);
                Roller(-.047f,.047f,.032f,12);
                for(int s=-1;s<=1;s+=2)
                {
                    Roller(s*.049f,s*.074f,.036f,2);
                    for(int i=0;i<16;i++)
                    {
                        var q=Quaternion.AngleAxis(i*22.5f,Vector3.right);
                        b.Box(axis+P(s*.0615f,0,0)+q*P(0,.036f,0),P(.019f,.004f,.005f),1,q);
                    }
                }
                for(int i=-8;i<=8;i++)
                {
                    float x=.005f*i,h=i%4==0?.019f:.011f;
                    Panel(x,-.067f,-.1091f,.0018f,h,.001f,i==0?9:2);
                }
                Plate(0,-.119f,-.060f,.158f,.026f,.020f,1,.005f);
                Panel(0,-.119f,-.071f,.129f,.015f,.004f,2);
                Engrave("GUN ELEV",0,-.119f,-.0734f,.010f);
            }

            // Paired removable wiring looms routed around a central strain
            // relief. Cable plugs indicate physical banks, not rounds left.
            void PodLoom()
            {
                for(int s=-1;s<=1;s+=2)
                {
                    float x=s*.059f;
                    Plate(x,.042f,-.058f,.095f,.176f,.032f,3,.005f);
                    Plate(x,.116f,-.077f,.086f,.021f,.005f,1,.001f);
                    int band=s<0?8:7;
                    // Identifying rings and one or two raised indexing ribs.
                    for(int i=0;i<(s<0?1:2);i++)
                        Panel(x-.020f+i*.014f,.116f,-.081f,.006f,.014f,.004f,band);
                    for(int i=0;i<3;i++)
                    {
                        float y=.079f-i*.049f;
                        Plug(x,y,-.073f,.022f,band,true);
                        float join=s*(.013f+i*.012f);
                        Cable(P(x,y,-.114f),P(join,y+.001f,-.143f),
                            P(join,y-.023f,-.115f),.0055f,15);
                        Rail(P(join,y-.023f,-.115f),P(join,-.089f,-.115f),.0055f,15);
                    }
                    Plate(s*.027f,-.098f,-.082f,.054f,.062f,.077f,10,.006f);
                    Panel(s*.027f,-.091f,-.122f,.045f,.021f,.005f,2);
                    Panel(s*.027f,-.092f,-.125f,.028f,.004f,.003f,band);
                    Rail(P(.093f*s,-.114f,-.056f),P(.093f*s,-.114f,-.102f),.010f,1);
                }
                Rail(P(-.094f,-.114f,-.102f),P(.094f,-.114f,-.102f),.010f,1);
            }

            // A transit-sealed service case, with retained connectors below.
            void SealedLink()
            {
                Plate(0,.049f,-.070f,.211f,.156f,.057f,3,.009f);
                Plate(0,.049f,-.099f,.188f,.127f,.009f,1,.003f);
                for(int i=-3;i<=3;i++)
                    Panel(i*.022f,.056f,-.106f,.009f,.101f,.008f,3);
                for(int s=-1;s<=1;s+=2)
                {
                    Plate(.070f*s,-.012f,-.113f,.035f,.043f,.025f,10,.005f);
                    Panel(.070f*s,-.017f,-.127f,.019f,.011f,.006f,15);
                    Plug(.065f*s,-.088f,-.043f,.031f,10,false);
                }
                Panel(0,-.012f,-.112f,.070f,.021f,.006f,8);
                for(int i=-2;i<=2;i++)
                    Inlay(.012f*i-.004f,-.021f,.012f*i+.004f,-.003f,-.1155f,.005f,2);
            }

            // Optical alignment head in its sprung yoke. The short tracked
            // launcher has one large eyecup. AeroSentry uses a binocular head.
            void SightHead(bool pair)
            {
                Plate(0,.045f,-.065f,.200f,.156f,.056f,1,.012f);
                for(int side=-1;side<=1;side+=2)
                {
                    Plate(side*.096f,.040f,-.075f,.024f,.109f,.066f,10,.004f);
                    Disk(side*.096f,.040f,-.108f,.008f,.006f,6,6);
                }
                float r=pair?.041f:.066f;
                for(int n=0;n<(pair?2:1);n++)
                {
                    float x=pair?(2*n-1)*.044f:0;
                    const float y=.044f;
                    Disk(x,y,-.090f,r,.014f,10,24);
                    Disk(x,y,-.104f,r*.94f,.005f,8,24);
                    Disk(x,y,-.109f,r*.90f,.014f,15,24);
                    Disk(x,y,-.123f,r*.80f,.005f,2,24);
                    Disk(x,y,-.128f,r*.68f,.003f,4,24);
                    ArcMark(x,y,r*.54f,-.1314f,.0022f,7,-54,62,12);
                    ArcMark(x,y,r*.45f,-.1314f,.0014f,10,110,60,10);
                    for(int i=0;i<12;i++)
                    {
                        var q=Quaternion.AngleAxis(30*i,Vector3.forward);
                        b.Box(P(x,y,-.115f)+q*P(0,.90f*r,0),P(.006f,.004f,.012f),1,q);
                    }
                }
                // Narrow annunciator below the eyecup. The rubber viewing
                // port itself is the shortcut to this station's optical head.
                Plate(0,-.035f,-.083f,.155f,.032f,.037f,1,.003f);
                Plate(0,-.035f,-.099f,.144f,.028f,.009f,2,.002f);
                Plate(0,-.083f,-.055f,.205f,.087f,.025f,10,.005f);
                Plug(-.065f,-.077f,-.067f,.024f,7,true);
                Cable(P(-.065f,-.077f,-.109f),P(-.052f,-.147f,-.145f),P(.012f,-.121f,-.064f),.008f,15);
                for(int i=0;i<6;i++)Panel(.037f,-.103f+i*.010f,-.069f,.103f,.005f,.006f,15);
            }

            // Separate waveguide and receiver boxes with identification
            // bands carried over to the matching feed-throughs.
            void ReceiverRack(bool linked)
            {
                for(int i=0;i<2;i++)
                {
                    float y=.073f-.145f*i;
                    int band=i==0?7:8;
                    Plate(0,y,-.066f,.208f,.128f,.047f,1,.007f);
                    Plate(0,y,-.089f,.195f,.105f,.008f,10,.003f);
                    Panel(-.013f,y,-.095f,.007f,.085f,.006f,band);
                    Plug(-.056f,y,-.092f,.029f,band,linked);
                    if(linked)
                    {
                        var p=P(-.056f,y,-.132f);
                        Cable(p,P(-.122f,y,-.145f),P(-.111f,y-.046f,-.062f),.008f,15);
                    }
                    for(int j=0;j<7;j++)
                        Panel(.042f,y+.014f*(j-3),-.098f,.088f,.008f,.016f,2);
                    for(int s=-1;s<=1;s+=2)
                        Plate(.043f+.036f*s,y,-.107f,.010f,.106f,.009f,1,.002f);
                }
            }

            // Ready-use feed drive under its transport guard. The two idlers
            // are visible between the ribs of the housing.
            void FeedDrive()
            {
                Plate(0,0,-.061f,.186f,.247f,.037f,10,.010f);
                Plate(0,0,-.079f,.169f,.227f,.015f,1,.006f);
                for(int s=-1;s<=1;s+=2)
                {
                    float y=.063f*s;
                    Disk(0,y,-.086f,.056f,.015f,15,20);
                    Disk(0,y,-.101f,.044f,.017f,10,20);
                    Disk(0,y,-.118f,.035f,.004f,2,20);
                    Disk(0,y,-.122f,.016f,.007f,6,6);
                    for(int i=0;i<10;i++)
                    {
                        var q=Quaternion.AngleAxis(i*36f,Vector3.forward);
                        b.Box(P(0,y,-.113f)+q*P(0,.044f,0),P(.013f,.009f,.016f),6,q);
                    }
                    Plate(s*.086f,0,-.097f,.024f,.235f,.046f,3,.006f);
                    Panel(s*.086f,0,-.122f,.014f,.166f,.006f,2);
                }
                Plate(0,0,-.124f,.208f,.033f,.017f,1,.004f);
                Panel(0,0,-.134f,.092f,.018f,.006f,8);
                for(int i=-2;i<=2;i++)
                    Inlay(.017f*i-.004f,-.009f,.017f*i+.004f,.009f,-.1374f,.006f,2);
                for(int s=-1;s<=1;s+=2)Disk(s*.086f,0,-.132f,.009f,.006f,6,6);
            }

            void Cooler()
            {
                Plate(0,.046f,-.064f,.204f,.163f,.046f,10,.007f);
                Plate(0,.046f,-.087f,.188f,.152f,.017f,2,.003f);
                for(int i=-6;i<=6;i++)
                    Panel(i*.014f,.046f,-.099f,.005f,.135f,.015f,10);
                for(int s=-1;s<=1;s+=2)
                {
                    float x=s*.059f;
                    // The cold loop keeps the blue service marking independent of the key lamps.
                    var tint=s<0?4:9;
                    Plug(x,-.088f,-.044f,.027f,tint,true);
                    Cable(P(x,-.088f,-.085f),P(x,-.088f,-.151f),P(x,-.014f,-.122f),.009f,15);
                    Rail(P(x,-.014f,-.122f),P(x,.122f,-.122f),.009f,10);
                    Rail(P(x,.110f,-.122f),P(x,.127f,-.122f),.012f,tint);
                    Rail(P(x,.118f,-.122f),P(x,.118f,-.085f),.010f,10);
                }
                Panel(0,.054f,-.120f,.193f,.016f,.027f,1);
            }

            // Replace the small fixed left insert on applicable chassis.
            // These have no input or emissive layer. The dimmer to its right
            // and the upper pair of panel screws are left unobstructed.
            bool SpecialistPanel(float x)
            {
                var fit=Equipment;
                switch(fit)
                {
                    case Outfit.Standard:return false;
                    case Outfit.Gun:
                    case Outfit.Rockets:
                    case Outfit.Link:
                        Plate(x,.019f,.001f,.071f,.073f,.009f,1,.003f);
                        Disk(x,.019f,-.003f,.033f,.007f,10,20);
                        Disk(x,.019f,-.010f,.029f,.003f,2,20);
                        AngleScale(x,.019f,.026f,-.0135f,14,8,false);
                        Inlay(x-.013f,.019f,x+.013f,.019f,-.0135f,.002f,8);
                        Inlay(x,.006f,x,.032f,-.0135f,.002f,8);
                        if(fit==Outfit.Gun)Plug(x,-.035f,.0035f,.016f,8,false);
                        else for(int s=-1;s<=1;s+=2)
                            Plug(x+s*.018f,-.035f,.0035f,.013f,fit==Outfit.Link?10:s<0?8:7,false);
                        break;
                    case Outfit.Service:
                        // Cargo and services carry a clipped circuit key.
                        Plate(x,.003f,.000f,.070f,.097f,.016f,11,.003f);
                        Panel(x,.003f,-.009f,.061f,.086f,.003f,12);
                        Plate(x,.047f,-.010f,.046f,.013f,.012f,10,.002f);
                        for(int i=0;i<5;i++)
                        {
                            float y=.027f-.013f*i;
                            Inlay(x-.021f,y,x-.015f,y,-.011f,.006f,1);
                            Inlay(x-.010f,y,x+(i%2==0?.019f:.013f),y,-.011f,.003f,i==0?9:1);
                        }
                        break;
                    default:
                        bool cooled=fit==Outfit.Cooling||fit==Outfit.Feed;
                        Plate(x,.017f,.001f,.073f,.071f,.009f,10,.003f);
                        Panel(x,.017f,-.005f,.065f,.060f,.004f,15);
                        for(int i=-3;i<=3;i++)
                            Panel(x,.017f+.008f*i,-.008f,.064f,.004f,.007f,1);
                        for(int s=-1;s<=1;s+=2)
                        {
                            Panel(x+.023f*s,.017f,-.010f,.005f,.065f,.008f,10);
                            Plug(x+.018f*s,-.035f,.0035f,.014f,s<0?(cooled?4:7):cooled?9:10,false);
                        }
                        break;
                }
                return true;
            }
        }
    }
}
