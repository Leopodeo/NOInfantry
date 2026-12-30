using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        sealed partial class CabFrame
        {
            internal float SideCant=>Turret?22:Shelter?7:13;
            internal int Eyecups=>role==VehicleSeat.Driver?0:Equipment==Outfit.Optical?1:Equipment==Outfit.Director?2:0;
            bool LeaderSeat=>role==VehicleSeat.Commander;
            bool Turret=>series==CabSeries.Spearhead||series==CabSeries.Type12||
                series==CabSeries.AirDefense||series==CabSeries.Armor;
            bool Shelter=>series==CabSeries.Truck||series==CabSeries.HeavyTruck||
                series==CabSeries.Utility||series==CabSeries.Remote||series==CabSeries.Boltstrike;

            // Built once with the stationary dashboard mesh. The overlapping
            // structural plates form a closed shell, including behind the live
            // optic, so even an offline sight cannot become a hole in the hull.
            void OperatorRoom()
            {
                Panel(0,-.38f,.948f,1.79f,1.65f,.076f,Fascia);
                Panel(0,-.38f,-1.055f,1.79f,1.65f,.076f,1);
                Panel(0,-1.153f,-.05f,1.79f,.075f,2.14f,2);
                Panel(0,.394f,-.05f,1.79f,.076f,2.14f,1);
                for(int s=-1;s<=1;s+=2)
                    Panel(.85f*s,-.38f,-.05f,.078f,1.65f,2.14f,Fascia);

                SightCase();
                for(int s=-1;s<=1;s+=2)
                {
                    // Independent padded rests below both controller sticks.
                    Plate(s*.333f,-.468f,.032f,.107f,.065f,.31f,2,.012f);
                    Plate(s*.333f,-.437f,.032f,.106f,.04f,.31f,11,.011f);
                    b.Beam(P(s*.335f,-.451f,.132f),P(s*.306f,-.454f,.421f),.038f,10);
                    b.Beam(P(s*.335f,-.455f,-.066f),P(s*.239f,-.774f,-.134f),.036f,10);
                    CrewLiner(s);
                }
                CrewStation();
            }

            // The same calibration is used by the world-space screen and the
            // six separate key caps. No triangles cross the active rectangle.
            void SightCase()
            {
                const float y=.014f;
                Plate(0,y,.854f,.795f,.416f,.14f,1,.016f);
                Plate(0,y,.792f,.747f,.376f,.093f,2,.015f);
                Plate(0,y,.747f,.616f,.322f,.018f,15,.003f);
                for(int s=-1;s<=1;s+=2)
                {
                    // A 74 mm flange has its front face at z = .718 m.
                    Plate(.333f*s,y,.755f,.074f,.349f,.074f,2,.006f);
                    Plate(.296f*s,y,.735f,.005f,.301f,.012f,15,.001f);
                    Plate(.367f*s,y,.721f,.010f,.256f,.036f,10,.003f);
                    for(int e=-1;e<=1;e+=2)
                    {
                        float at=y+e*.145f;
                        Plate(.335f*s,at,.747f,.069f,.069f,.074f,1,.010f);
                        Disk(.335f*s,at,.712f,.014f,.004f,15,12);
                        Disk(.335f*s,at,.708f,.0095f,.003f,10,6);
                    }
                    var end=P(.385f*s,.139f,.768f);
                    Rail(end,P(.385f*s,-.111f,.768f),.013f,15);
                    for(int j=0;j<2;j++)
                    {
                        var mount=end-P(0,j*.25f,0);
                        Rail(mount,mount+P(0,0,.117f),.013f,10);
                        Rail(mount,mount+P(0,0,.029f),.016f,2);
                    }
                }
                Plate(0,.183f,.753f,.642f,.036f,.060f,2,.005f);
                Plate(0,-.155f,.753f,.642f,.036f,.060f,2,.005f);
                Panel(0,.168f,.727f,.591f,.006f,.009f,10);
                Panel(0,-.140f,.727f,.591f,.006f,.009f,10);
                // Replace a plain lower lip with the bolted converter rail.
                Plate(0,-.156f,.721f,.557f,.020f,.010f,1,.002f);
                Plate(0,-.156f,.7155f,.219f,.017f,.002f,2,.0007f);
                Engrave(LeaderSeat?"COMMANDER SIGHT":"GUNNER SIGHT",0,-.156f,.714f,.0115f);
                for(int s=-1;s<=1;s+=2)
                {
                    Bolt(s*.262f,-.156f,.716f,.005f);
                    for(int j=0;j<9;j++)
                        Panel(s*(.130f+.013f*j),-.156f,.715f,.008f,.009f,.0025f,15);
                }
                // The gunner has a deep brow pad, the commander a short hood
                // with two hinged folds to improve headroom under the cupola.
                if(LeaderSeat)
                {
                    Plate(0,.192f,.717f,.616f,.024f,.081f,1,.006f);
                    for(int s=-1;s<=1;s+=2)
                        Rail(P(s*.114f,.195f,.675f),P(s*.234f,.195f,.675f),.010f,10);
                }
                else
                {
                    Plate(0,.200f,.678f,.623f,.045f,.141f,2,.008f);
                    Plate(0,.204f,.599f,.349f,.057f,.055f,11,.016f);
                    Plate(0,.204f,.576f,.340f,.047f,.023f,15,.008f);
                }
            }

            void CrewLiner(int s)
            {
                // Three removable liner cassettes with an air gap, steel spines
                // and retained wiring, continuous across the former side ports.
                int padding=Shelter?10:series==CabSeries.MRAP?5:11;
                for(int i=0;i<3;i++)
                {
                    float z=.405f-.389f*i;
                    Plate(s*.788f,-.328f,z,.065f,1.302f,.377f,padding,.013f);
                    Plate(s*.750f,-.147f,z,.033f,.804f,.341f,Fascia,.009f);
                    for(int j=0;j<2;j++)
                        Panel(s*.732f,.176f-.598f*j,z,.010f,.013f,.308f,1);
                    Panel(s*.742f,-.361f,z-.189f,.086f,1.367f,.020f,2);
                }
                for(int j=0;j<2;j++)
                    Rail(P(s*(.658f+j*.030f),.251f,-.769f),P(s*(.658f+j*.030f),.251f,.746f),.013f,j==0?15:10);
                for(int n=0;n<4;n++)
                    Plate(s*.682f,.257f,.559f-n*.366f,.132f,.061f,.037f,1,.008f);
                Plate(s*.467f,-.145f,.844f,.123f,.875f,.135f,2,.011f);
                Plate(s*.646f,-.009f,.883f,.311f,.63f,.076f,1,.009f);
                Panel(s*.778f,-.232f,.746f,.092f,1.018f,.362f,2);
            }
            enum Fixture {Intercom,Stabilizer,Reference,Chart,Cassette,Blower,Patch,Stow,Bus,Couplers,Spool}
            void CrewStation()
            {
                Overhead(false,Turret||!Shelter);
                Fixture system,locker;
                // The center of a weapons station remains consistent between
                // variants. Side modules and load paths follow the base hull.
                switch(series)
                {
                    case CabSeries.Spearhead:
                        Race(24,.625f);system=Fixture.Cassette;locker=Fixture.Stow;break;
                    case CabSeries.Type12:
                        Race(8,.647f);system=Fixture.Blower;locker=Fixture.Cassette;break;
                    case CabSeries.Linebreaker:
                        BeamRack(5);system=Fixture.Stow;locker=Fixture.Bus;break;
                    case CabSeries.AFV8:
                        BeamRack(3);system=Fixture.Patch;locker=Fixture.Couplers;break;
                    case CabSeries.SixWheel:
                        Hoop(.020f);system=Fixture.Bus;locker=Fixture.Stow;break;
                    case CabSeries.MRAP:
                        BeamRack(2);system=Fixture.Chart;locker=Fixture.Blower;break;
                    case CabSeries.Truck:
                        Stack(2);system=Fixture.Couplers;locker=Fixture.Chart;break;
                    case CabSeries.HeavyTruck:
                        Stack(3);system=Fixture.Spool;locker=Fixture.Patch;break;
                    case CabSeries.Patrol:
                        Hoop(ReinforcedPatrol?.031f:.017f);
                        system=ReinforcedPatrol?Fixture.Couplers:Fixture.Stow;
                        locker=ReinforcedPatrol?Fixture.Stow:Fixture.Chart;break;
                    case CabSeries.AirDefense:
                        Race(Anvil?12:18,Anvil?.599f:.647f);
                        system=Anvil?Fixture.Cassette:Fixture.Spool;
                        locker=Anvil?Fixture.Stabilizer:Fixture.Bus;break;
                    case CabSeries.Remote:
                        Stack(EquipmentCab?2:4);
                        system=EquipmentCab?Fixture.Bus:Fixture.Patch;
                        locker=EquipmentCab?Fixture.Spool:Fixture.Blower;break;
                    case CabSeries.Boltstrike:
                        Stack(5);system=Fixture.Blower;locker=Fixture.Spool;break;
                    case CabSeries.Armor:
                        Race(16,.629f);system=Fixture.Bus;locker=Fixture.Cassette;break;
                    default:Stack(2);system=Fixture.Stow;locker=Fixture.Patch;break;
                }

                float cant=SideCant;
                // Port display, starboard equipment and elbow-height crew modules.
                MissionCase();
                if(!SpecialistStation(cant))
                {
                    if(Fitting==CabFitting.Selectors)ChannelBlock();
                    else Module(system,P(.547f,.012f,.702f),cant);
                    Module(LeaderSeat?Fixture.Intercom:Fixture.Stabilizer,P(-.659f,-.020f,.213f),-90);
                    Module(Fitting==CabFitting.Selectors&&Turret?system:locker,P(.659f,-.020f,.213f),90);
                }
                for(int s=-1;s<=1;s+=2)
                {
                    // Shock-isolated case mounts, keyed cable boots and a
                    // restrained service loop between the sight and each rack.
                    Plate(.534f*s,.182f,.770f,.255f,.044f,.137f,10,.006f);
                    Plate(.534f*s,-.174f,.770f,.255f,.044f,.137f,2,.006f);
                    for(int i=0;i<2;i++)
                    {
                        var from=P(s*(.408f+.041f*i),.171f,.744f);
                        Cable(from,P(s*(.389f+.079f*i),.290f,.631f),
                            P(s*(.302f+.055f*i),.196f,.747f),.009f,i==0?15:10);
                    }
                    var lead=P(.717f*s,.153f,.252f);
                    Cable(lead,P(.594f*s,.218f,.223f),P(.674f*s,.254f,.034f),.010f,15);
                    // Soft bag in the aft recess, retained by two straps.
                    Plate(.679f*s,-.064f,-.251f,.120f,.453f,.392f,LeaderSeat?3:11,.036f);
                    Plate(.607f*s,-.041f,-.251f,.045f,.282f,.335f,11,.016f);
                    for(int i=-1;i<=1;i+=2)
                    {
                        float z=-.251f+i*.113f;
                        Plate(.583f*s,-.066f,z,.021f,.404f,.039f,2,.006f);
                        Plate(.575f*s,.012f,z,.023f,.061f,.052f,10,.005f);
                        Panel(.561f*s,.012f,z,.006f,.029f,.032f,15);
                    }
                    Rail(P(.656f*s,-.33f,-.431f),P(.656f*s,-.33f,.377f),.016f,15);
                    for(int j=0;j<3;j++)
                    {
                        var p=P(.656f*s,-.33f,-.424f+.395f*j);
                        Rail(p,p+P(.095f*s,0,0),.015f,10);
                    }
                }
            }

            // Segmented race, keeper wheels and vertical basket members.
            void Race(int count,float r)
            {
                for(int i=0;i<count;i++)
                {
                    var q=Quaternion.AngleAxis(i*360f/count,Vector3.up);
                    var a=q*P(0,.277f,r);
                    var c=Quaternion.AngleAxis((i+1)*360f/count,Vector3.up)*P(0,.277f,r);
                    var pad=(c-a).normalized*.009f;
                    b.Beam(a-pad,c+pad,.070f,1);
                    b.Beam(a-pad-P(0,.037f,0),c+pad-P(0,.037f,0),.024f,10);
                    b.Beam((a-pad)-P(0,.981f,0),(c+pad)-P(0,.981f,0),.043f,2);
                    if((i&1)==0)
                    {
                        var keeper=Vector3.Lerp(a,c,.5f);
                        Rail(keeper-P(0,.041f,0),keeper-P(0,.064f,0),.024f,2);
                        Rail(keeper-P(0,.064f,0),keeper-P(0,.073f,0),.010f,6);
                    }
                }
                for(int s=-1;s<=1;s+=2)
                {
                    var q=Quaternion.AngleAxis(54*s,Vector3.up);
                    var shaft=q*P(0,.274f,r);
                    b.Beam(shaft,shaft-P(0,.964f,0),.046f,10);
                    b.Beam(shaft,shaft+q*P(0,-.153f,.182f),.039f,2);
                    for(int j=0;j<3;j++)
                        b.Box(shaft-P(0,.085f+.174f*j,0),P(.065f,.029f,.065f),1,q);
                }
            }
            void BeamRack(int ribs)
            {
                for(int s=-1;s<=1;s+=2)
                {
                    // Outboard of the removable tray and its handset cradle.
                    var top=P(s*.679f,.279f,.637f);
                    var basePoint=P(s*.728f,-.207f,.505f);
                    b.Beam(top,basePoint,.043f,Fascia);
                    Plate(s*.722f,-.204f,.523f,.064f,.067f,.118f,10,.008f);
                    Disk(s*.717f,-.206f,.465f,.011f,.006f,2,6);
                    b.Beam(top,P(s*.476f,.284f,-.711f),.043f,10);
                    Plate(s*.538f,.229f,.745f,.337f,.058f,.109f,2,.007f);
                    for(int i=0;i<ribs;i++)
                    {
                        float x=s*(.397f+.269f*i/(ribs-1));
                        Plate(x,.269f,.704f,.034f,.121f,.107f,10,.004f);
                        Disk(x,.242f,.652f,.008f,.009f,2,6);
                    }
                }
            }
            void Hoop(float r)
            {
                Rail(P(-.659f,.269f,.549f),P(.659f,.269f,.549f),r,1);
                for(int s=-1;s<=1;s+=2)
                {
                    var high=P(s*.645f,.269f,.549f);
                    var foot=P(s*.692f,-.613f,.435f);
                    Rail(high,foot,r,2);
                    Rail(high,P(s*.583f,.253f,-.612f),r,10);
                    for(int j=0;j<4;j++)
                    {
                        var p=Vector3.Lerp(high,foot,.047f+j*.225f);
                        Rail(p,p-P(0,.043f,0),r+.004f,10);
                    }
                    Plate(s*.455f,.251f,.609f,.167f,.063f,.105f,11,.010f);
                    Rail(P(s*.344f,.221f,.546f),P(s*.579f,.221f,.546f),.010f,2);
                }
            }
            void Stack(int racks)
            {
                for(int s=-1;s<=1;s+=2)
                {
                    float x=s*.558f;
                    var post=P(.694f*s,.308f,.587f);
                    b.Beam(post,post-P(0,.91f,0),.054f,10);
                    Plate(x,.254f,.727f,.335f,.117f,.154f,1,.008f);
                    float step=.292f/racks;
                    for(int i=0;i<racks;i++)
                    {
                        float at=s*(.411f+step*(.5f+i));
                        Plate(at,.255f,.644f,step-.005f,.084f,.018f,2,.004f);
                        Panel(at,.26f,.634f,step*.65f,.008f,.006f,10);
                        Panel(at,.243f,.634f,step*.65f,.006f,.006f,i==0?7:15);
                    }
                    for(int j=0;j<4;j++)
                    {
                        float y=.181f-j*.095f;
                        Panel(s*.696f,y,.556f,.022f,.015f,.011f,
                            EquipmentCab||series==CabSeries.HeavyTruck?8:2);
                    }
                }
            }

            // A common removable tray fits either a forward angled pedestal
            // or the inner panel at the operator's elbow. Orient the finished
            // local mesh once, before the cab's conversion into display space.
            void Module(Fixture gear,Vector3 position,float yaw)
            {
                int start=b.vertices.Count;
                Plate(0,0,.033f,.267f,.329f,.123f,1,.012f);
                Plate(0,0,-.027f,.253f,.307f,.019f,10,.004f);
                Plate(0,0,-.037f,.234f,.297f,.011f,2,.003f);
                for(int s=-1;s<=1;s+=2)
                {
                    Disk(s*.111f,.138f,-.042f,.007f,.004f,6,6);
                    Disk(s*.111f,-.138f,-.042f,.007f,.004f,6,6);
                }
                switch(gear)
                {
                    case Fixture.Reference:
                        ReferenceBoard(Equipment!=Outfit.Gun&&Equipment!=Outfit.Rockets&&Equipment!=Outfit.Link);
                        break;
                    case Fixture.Intercom:
                        // The sprung cradle projects beyond both earpieces.
                        Plate(-.058f,.005f,-.054f,.089f,.224f,.036f,Fascia,.007f);
                        Rail(P(-.059f,-.089f,-.108f),P(-.059f,.089f,-.108f),.018f,15);
                        for(int s=-1;s<=1;s+=2)
                        {
                            Disk(-.058f,.092f*s,-.067f,.037f,.052f,2,12);
                            Disk(-.058f,.092f*s,-.119f,.035f,.011f,15,12);
                            Disk(-.058f,.092f*s,-.130f,.026f,.003f,10,12);
                        }
                        Plate(.052f,.044f,-.051f,.082f,.158f,.031f,1,.005f);
                        Panel(.052f,.095f,-.068f,.061f,.034f,.006f,4);
                        for(int j=0;j<4;j++)for(int k=-1;k<=1;k++)
                            Panel(.052f+.021f*k,.060f-j*.022f,-.071f,.015f,.014f,.012f,
                                j==3&&k!=0?k<0?7:9:2);
                        Cable(P(-.058f,-.118f,-.102f),P(-.023f,-.219f,-.092f),
                            P(.064f,-.078f,-.061f),.006f,15);
                        Disk(.064f,-.078f,-.040f,.016f,.026f,10);
                        break;
                    case Fixture.Stabilizer:
                    case Fixture.Spool:
                        bool reel=gear==Fixture.Spool;
                        Disk(0,.026f,-.042f,.104f,.019f,1,24);
                        Disk(0,.026f,-.061f,.094f,.040f,15,24);
                        Disk(0,.026f,-.101f,.081f,.024f,reel?2:10,24);
                        Disk(0,.026f,-.125f,.066f,.009f,2,20);
                        Disk(0,.026f,-.134f,.032f,.015f,reel?8:1,12);
                        Disk(0,.026f,-.149f,.019f,.007f,15,8);
                        for(int j=0;j<8;j++)
                        {
                            var q=Quaternion.AngleAxis(j*45,Vector3.forward);
                            var a=P(0,.026f,-.135f)+q*P(0,.053f,0);
                            b.Box(a,P(reel?.016f:.025f,.039f,.012f),reel?10:1,q);
                            b.Box(P(0,.026f,-.126f)+q*P(0,.077f,0),P(.005f,.011f,.006f),6,q);
                        }
                        if(reel)
                            Cable(P(-.087f,.006f,-.087f),P(-.135f,-.166f,-.104f),
                                P(.081f,-.108f,-.054f),.010f,15);
                        else
                        {
                            Plate(0,-.108f,-.056f,.174f,.039f,.046f,10,.005f);
                            for(int i=-4;i<=4;i++)Panel(i*.017f,-.108f,-.083f,.008f,.026f,.012f,2);
                        }
                        break;
                    case Fixture.Chart:
                        // Laminated card with a spring clip, a folding crease,
                        // diagram columns and the edge of a grease pencil.
                        Plate(0,0,-.048f,.195f,.275f,.018f,11,.006f);
                        Panel(-.007f,.006f,-.059f,.157f,.217f,.006f,12);
                        Panel(-.007f,.081f,-.063f,.132f,.015f,.002f,3);
                        Panel(-.013f,-.011f,-.063f,.002f,.151f,.002f,5);
                        for(int i=0;i<8;i++)
                        {
                            Panel(-.047f,.055f-i*.018f,-.063f,.045f,.004f,.003f,3);
                            Panel(.021f,.055f-i*.018f,-.063f,i%3==0?.049f:.033f,.004f,.003f,5);
                        }
                        Plate(-.002f,.116f,-.066f,.119f,.028f,.018f,10,.005f);
                        Rail(P(.082f,-.091f,-.067f),P(.082f,.063f,-.067f),.007f,2);
                        Rail(P(.082f,.063f,-.067f),P(.082f,.093f,-.067f),.008f,8);
                        break;
                    case Fixture.Cassette:
                        // Retained ready stowage with a hinged locking bar.
                        for(int i=-1;i<=1;i++)
                        {
                            float x=i*.069f;
                            Rail(P(x,-.116f,-.083f),P(x,.070f,-.083f),.031f,3);
                            Rail(P(x,.069f,-.083f),P(x,.112f,-.083f),.027f,10);
                            Rail(P(x,.068f,-.083f),P(x,.079f,-.083f),.032f,8);
                        }
                        for(int s=-1;s<=1;s+=2)
                        {
                            Plate(0,-.053f+s*.039f,-.112f,.233f,.022f,.022f,2,.003f);
                            Plate(s*.110f,-.053f,-.087f,.021f,.110f,.093f,1,.004f);
                        }
                        Plate(0,-.052f,-.124f,.043f,.103f,.019f,10,.004f);
                        break;
                    case Fixture.Blower:
                        for(int s=-1;s<=1;s+=2)
                        {
                            float y=.066f*s;
                            Disk(0,y,-.041f,.065f,.021f,10,20);
                            Disk(0,y,-.062f,.059f,.015f,15,20);
                            for(int j=-3;j<=3;j++)
                                Panel(0,y+.014f*j,-.079f,.12f-j*j*.0047f,.006f,.009f,1);
                            Panel(0,y,-.087f,.009f,.129f,.015f,2);
                            Disk(0,y,-.093f,.015f,.007f,10,8);
                        }
                        break;
                    case Fixture.Stow:
                        Plate(0,0,-.072f,.219f,.236f,.096f,11,.018f);
                        Plate(0,.074f,-.122f,.217f,.086f,.021f,3,.009f);
                        for(int s=-1;s<=1;s+=2)
                        {
                            Plate(s*.056f,0,-.134f,.033f,.224f,.012f,1,.003f);
                            Plate(s*.056f,.019f,-.142f,.048f,.042f,.017f,10,.003f);
                            Panel(s*.056f,.019f,-.152f,.029f,.013f,.004f,15);
                        }
                        break;
                    case Fixture.Patch:
                    case Fixture.Bus:
                    case Fixture.Couplers:
                        for(int n=-1;n<=1;n++)
                        {
                            float y=n*.09f;
                            Plate(0,y,-.048f,.212f,.080f,.024f,Fascia,.004f);
                            if(gear==Fixture.Bus)
                            {
                                for(int i=-3;i<=3;i++)
                                    Panel(i*.024f,y,-.065f,.013f,.058f,.014f,2);
                                Panel(0,y,-.076f,.196f,.012f,.011f,10);
                                continue;
                            }
                            Disk(-.064f,y,-.061f,.023f,.019f,2,12);
                            Disk(-.064f,y,-.080f,.016f,.011f,10,8);
                            if(gear==Fixture.Patch)
                            {
                                Panel(.029f,y+.014f,-.063f,.104f,.019f,.009f,15);
                                for(int i=0;i<5;i++)
                                    Panel(-.009f+.019f*i,y-.015f,-.066f,.012f,.014f,.012f,i==0?7:2);
                            }
                            else
                            {
                                Disk(.062f,y,-.06f,.024f,.024f,10,12);
                                Cable(P(-.064f,y,-.088f),P(0,y-.064f,-.179f),
                                    P(.062f,y,-.079f),.008f,15);
                            }
                        }
                        break;
                }
                var rotation=Quaternion.AngleAxis(yaw,Vector3.up);
                for(int i=start;i<b.vertices.Count;i++)
                    b.vertices[i]=position+rotation*b.vertices[i];
            }
        }
    }
}

