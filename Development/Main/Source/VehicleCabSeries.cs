using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        sealed partial class CabFrame
        {
            readonly CabSeries series;
            readonly string model;
            readonly VehicleSeat role;
            internal CabFrame(CabSeries series=default,string model=null,VehicleSeat role=VehicleSeat.Driver)
            {
                this.series=series;
                this.model=model??"";
                this.role=role;
            }
            bool ReinforcedPatrol=>model.StartsWith("LCV45",System.StringComparison.OrdinalIgnoreCase);
            bool EquipmentCab=>model.StartsWith("UGVDozer1",System.StringComparison.OrdinalIgnoreCase);
            bool Anvil=>model.StartsWith("SPAAG2",System.StringComparison.OrdinalIgnoreCase);

            // Only chassis parts vary here. Operable displays, keycaps and
            // selectors keep their common calibration across the entire fleet.
            int Fascia=>series switch
            {
                CabSeries.Type12 or CabSeries.Remote=>10,
                CabSeries.Linebreaker or CabSeries.AFV8 or CabSeries.Boltstrike=>0,
                CabSeries.AirDefense or CabSeries.HeavyTruck=>2,
                CabSeries.SixWheel or CabSeries.Patrol=>3,
                CabSeries.MRAP=>5,_=>1
            };
            bool CommercialWheel=>series==CabSeries.Truck||series==CabSeries.HeavyTruck||
                series==CabSeries.Patrol||series==CabSeries.Utility;

            // All window borders correspond to real holes in the mesh. The
            // existing world camera sees out of the side and front openings.
            void Glazing(float sill,float top,float lowerHalf,float upperHalf,float baseDepth,
                float headerDepth,float post,float crop=0,float divider=0,bool roofPort=false)
            {
                var a=P(-lowerHalf,sill,baseDepth);var c=P(lowerHalf,sill,baseDepth);
                var d=P(upperHalf,top,headerDepth);var e=P(-upperHalf,top,headerDepth);
                Vector3 Level(Vector3 p,float y)=>P(p.x,y,p.z);
                Vector3 Inset(Vector3 p,float k)=>P(p.x*k,p.y,p.z*k);
                void Seam(Vector3 bottom,Vector3 upper)
                {
                    b.Beam(bottom,upper,post,Fascia);
                    b.Beam(Inset(bottom,.969f),Inset(upper,.969f),post*.51f,2);
                    if(post<.05f)return;
                    for(int i=1;i<=3;i++)
                    {
                        var p=Vector3.Lerp(bottom,upper,i*.25f);
                        Rail(Inset(p,.971f),Inset(p,.939f),.0078f,10);
                        Rail(Inset(p,.941f),Inset(p,.936f),.0042f,15);
                    }
                }
                void Face(Vector3 lo,Vector3 hi,Vector3 topR,Vector3 topL,float clip)
                {
                    Skin(lo,hi,Level(hi,FloorY),Level(lo,FloorY),Fascia);
                    Skin(topL,topR,Level(topR,CeilingY),Level(topL,CeilingY),Fascia);
                    b.Beam(lo,hi,post*.85f,2);
                    b.Beam(topL,topR,post*.91f,2);
                    b.Beam(Level(topL,.334f),Level(topR,.334f),.032f,1);
                    float height=top-sill;
                    for(int edge=0;edge<2;edge++)
                    {
                        float y=edge==0?sill+post*.43f:top-post*.45f;
                        var u=Level(Inset(edge==0?lo:topL,.979f),y);
                        var v=Level(Inset(edge==0?hi:topR,.979f),y);
                        b.Beam(u,v,.013f,15);
                        if(post>.041f)b.Beam(u+Vector3.up*(edge==0?.006f:-.006f),
                            v+Vector3.up*(edge==0?.006f:-.006f),.006f,4);
                    }
                    if(clip<=0)return;
                    void Chamfer(Vector3 center,Vector3 side,Vector3 leg)
                    {
                        var u=Vector3.Lerp(center,side,clip/(center-side).magnitude);
                        var v=Vector3.Lerp(center,leg,clip/height);
                        b.Tri(center,u,v,Fascia);b.Tri(center,v,u,Fascia);
                        b.Beam(u,v,post*.65f,2);
                    }
                    Chamfer(lo,hi,topL);Chamfer(hi,lo,topR);
                    Chamfer(topR,topL,hi);Chamfer(topL,topR,lo);
                }
                Face(a,c,d,e,crop);
                Seam(a,e);Seam(c,d);
                if(divider!=0)Seam(Vector3.Lerp(a,c,divider),Vector3.Lerp(e,d,divider));
                var backL=P(-WallX,CeilingY,.49f);var backR=P(WallX,CeilingY,.49f);
                for(int s=-1;s<=1;s+=2)
                {
                    var r=P(s*WallX,top,.49f);
                    var low=Level(r,sill);
                    Face(s<0?a:c,low,r,s<0?e:d,crop*.7f);
                    Seam(low,r);
                }
                // The air-defense chassis has two additional roof windows.
                if(!roofPort)
                    Skin(backL,backR,Level(d,CeilingY),Level(e,CeilingY),1);
                else
                {
                    var tl=Level(e,CeilingY);var tr=Level(d,CeilingY);
                    var middle=Vector3.Lerp(tl,tr,.5f);
                    b.Beam(middle,P(0,CeilingY,.493f),.047f,1);
                    b.Beam(backL,tl,.052f,2);b.Beam(backR,tr,.052f,2);
                    b.Beam(backL,backR,.067f,2);b.Beam(tl,tr,.056f,2);
                    for(int s=-1;s<=1;s+=2)
                    {
                        var front=P(s*.468f,CeilingY,headerDepth);
                        var back=P(s*.468f,CeilingY,.49f);
                        b.Beam(front,back,.034f,10);
                        var edge=s<0?backL:backR;
                        Skin(back,front,s<0?tl:tr,edge,1);
                    }
                }
            }

            void Wiper(float x,float y,float depth,float width,float rise)
            {
                var pivot=P(x,y,depth);
                Rail(pivot,pivot+P(0,0,.045f),.017f,10);
                var tip=pivot+P(width,rise,.055f);
                b.Beam(pivot,Vector3.Lerp(pivot,tip,.54f),.013f,2);
                b.Beam(tip,pivot+P(width*.11f,.014f,.037f),.011f,15);
            }
            void HoldDown(float x,float y,float z,float width,int accent)
            {
                // A fixed hinge against the open header, with a folded latch.
                Plate(x,y,z,width,.061f,.063f,2,.006f);
                Plate(x,y,z-.033f,width*.80f,.034f,.009f,10,.002f);
                Bolt(x-width*.29f,y,z-.038f,.007f);
                Bolt(x+width*.29f,y,z-.038f,.007f);
                Plate(x,y,z-.044f,.020f,.043f,.015f,accent,.004f);
            }

            void FamilyFront(bool armored)
            {
                switch(series)
                {
                    case CabSeries.Boltstrike:
                        // An elevated armored station for the mobile SAM.
                        // Reinforced left inspection light, shielded wiring and
                        // a split cooling channel above the launch-control desk.
                        Glazing(-.201f,.236f,.646f,.588f,.883f,.934f,.053f,.050f,.201f);
                        Plate(0,.288f,.891f,1.235f,.102f,.127f,1,.014f);
                        Rail(P(-.545f,.245f,.811f),P(.55f,.245f,.811f),.012f,2);
                        for(int s=-1;s<=1;s+=2)
                        {
                            float x=.215f*s;
                            Plate(x,.293f,.806f,.339f,.087f,.090f,10,.010f);
                            Plate(x,.294f,.759f,.303f,.056f,.008f,15,.003f);
                            for(int i=-5;i<=5;i++)
                                b.Box(P(x+i*.025f,.294f,.748f),P(.010f,.051f,.021f),1,
                                    Quaternion.Euler(0,21*s,0));
                            HoldDown(s*.505f,.293f,.807f,.136f,8);
                            var a=P(s*.549f,.216f,.846f);
                            var c=P(s*.589f,-.163f,.817f);
                            Rail(a,c,.013f,10);
                            Rail(a,P(s*.589f,.234f,.911f),.012f,2);
                            Rail(c,P(s*.641f,-.197f,.859f),.012f,2);
                            for(int j=1;j<=3;j++)
                            {
                                var mount=Vector3.Lerp(a,c,.25f*j);
                                Rail(mount-P(0,.008f,0),mount+P(0,.008f,0),.018f,15);
                            }
                        }
                        Cable(P(-.379f,-.186f,.862f),P(-.323f,.007f,.804f),
                            P(-.369f,.256f,.815f),.011f,2);
                        Wiper(.542f,-.178f,.866f,-.764f,.039f);
                        return;
                    case CabSeries.Spearhead:
                        ArmoredFront();
                        // Heavy three-block brow with a pair of clamped lifting eyes.
                        for(int s=-1;s<=1;s+=2)
                        {
                            float x=s*.133f;
                            Plate(x,.209f,.659f,.046f,.024f,.012f,2,.002f);
                            Plate(x,.209f,.652f,.028f,.006f,.002f,10,0);
                            Rail(P(s*.259f,.277f,.727f),P(s*.355f,.277f,.731f),.013f,2);
                            Rail(P(s*.276f,.277f,.726f),P(s*.276f,.344f,.716f),.010f,10);
                            Rail(P(s*.34f,.277f,.731f),P(s*.34f,.344f,.716f),.010f,10);
                        }
                        return;
                    case CabSeries.Type12:
                        // Deep faceted optical well. The overhead traverse tube
                        // and the broad chamfered centre window share one casting.
                        Glazing(-.193f,.182f,.511f,.557f,.855f,.894f,.061f,.097f);
                        Plate(0,.255f,.836f,1.14f,.104f,.105f,10,.014f);
                        Rail(P(-.548f,.255f,.773f),P(.548f,.255f,.773f),.028f,2);
                        for(int n=-2;n<=2;n++)
                        {
                            float x=n*.226f;
                            Rail(P(x-.016f,.255f,.773f),P(x+.016f,.255f,.773f),.034f,10);
                            Bolt(x,.255f,.739f,.012f);
                        }
                        Plate(-.272f,.249f,.747f,.211f,.081f,.073f,1,.011f);
                        Plate(-.272f,.248f,.710f,.177f,.055f,.010f,2,.003f);
                        for(int i=0;i<8;i++)Panel(-.337f+i*.018f,.248f,.704f,.007f,.039f,.006f,10);
                        return;
                    case CabSeries.Linebreaker:
                        // Upright, thick-edged armored driving slit with paired
                        // reinforcing ribs and a protected opening handle.
                        Glazing(-.195f,.174f,.593f,.521f,.810f,.806f,.081f,.044f);
                        Plate(0,.258f,.772f,1.07f,.127f,.083f,1,.010f);
                        for(int n=-5;n<=5;n++)
                        {
                            float x=n*.093f;
                            Plate(x,.252f,.723f,.045f,.115f,.047f,2,.006f);
                            Bolt(x,.237f,.699f,.008f);
                        }
                        Rail(P(-.162f,.225f,.658f),P(.162f,.225f,.658f),.017f,15);
                        for(int s=-1;s<=1;s+=2)
                        {
                            Rail(P(s*.146f,.225f,.658f),P(s*.146f,.239f,.746f),.013f,10);
                            Rail(P(s*.092f,.225f,.658f),P(s*.123f,.225f,.658f),.018f,8);
                        }
                        return;
                    case CabSeries.AFV8:
                        // Reverse rake, broad shoulder lights and bar latches.
                        Glazing(-.202f,.231f,.556f,.436f,.873f,.804f,.052f,.073f);
                        Plate(0,.294f,.763f,.891f,.071f,.077f,1,.009f);
                        for(int s=-1;s<=1;s+=2)
                        {
                            HoldDown(s*.322f,.287f,.716f,.129f,6);
                            var a=P(s*.494f,.224f,.709f);var c=P(s*.674f,.224f,.548f);
                            Rail(a,c,.021f,2);
                            Rail(a,a+P(0,.121f,0),.012f,10);
                            Rail(c,c+P(0,.121f,0),.012f,10);
                            Wiper(.459f*s,-.183f,.831f,-.351f*s,.039f);
                        }
                        return;
                    case CabSeries.SixWheel:
                        // A narrow nose with a tall, forward-raked glass head.
                        Glazing(-.214f,.251f,.381f,.532f,.769f,1.016f,.053f,.033f);
                        Plate(0,.311f,.955f,1.075f,.088f,.131f,1,.013f);
                        for(int s=-1;s<=1;s+=2)
                        {
                            HoldDown(.365f*s,.305f,.891f,.157f,10);
                            Rail(P(s*.372f,-.17f,.707f),P(s*.486f,.198f,.921f),.010f,1);
                            Wiper(s*.314f,-.187f,.749f,-s*.299f,.043f);
                        }
                        // A cable loop passes through the lower corner on the service side.
                        Cable(P(-.432f,.294f,.864f),P(-.654f,.245f,.659f),P(-.768f,.216f,.463f),.014f,15);
                        return;
                    case CabSeries.MRAP:
                        // Asymmetric split ballistic windshield. The pillar
                        // sits clear of the driver's forward line of sight.
                        Glazing(-.225f,.266f,.589f,.683f,.801f,1.026f,.063f,.048f,.776f);
                        Plate(0,.302f,.977f,1.369f,.081f,.081f,0,.007f);
                        for(int j=0;j<4;j++)HoldDown(-.504f+j*.347f,.304f,.929f,.123f,j==2?8:1);
                        Wiper(-.521f,-.198f,.791f,.706f,.049f);
                        for(int s=-1;s<=1;s+=2)
                        {
                            var a=P(.531f*s,-.193f,.740f);var c=P(.623f*s,.246f,.94f);
                            Rail(a,c,.018f,2);Rail(a,a+P(s*.055f,0,.027f),.019f,10);
                            Rail(c,c+P(s*.051f,0,.062f),.019f,10);
                        }
                        return;
                    case CabSeries.Truck:
                        Windscreen();
                        // Folded sun visors sit above both windshield halves.
                        for(int s=-1;s<=1;s+=2)
                        {
                            Plate(s*.338f,.306f,.929f,.398f,.048f,.102f,11,.011f);
                            Rail(P(s*.159f,.284f,.888f),P(s*.513f,.284f,.888f),.009f,2);
                        }
                        return;
                    case CabSeries.HeavyTruck:
                        Glazing(-.236f,.301f,.741f,.732f,.821f,.989f,.041f,0,.699f);
                        Wiper(-.634f,-.209f,.811f,.789f,.050f);
                        Wiper(.652f,-.209f,.811f,-.278f,.043f);
                        Plate(0,.317f,.923f,1.45f,.069f,.144f,2,.009f);
                        // Overhead storage bins, split at the windshield post.
                        Plate(-.181f,.3f,.775f,.763f,.078f,.252f,1,.012f);
                        Plate(.431f,.3f,.775f,.373f,.078f,.252f,1,.012f);
                        HoldDown(-.181f,.301f,.636f,.118f,10);
                        HoldDown(.432f,.301f,.636f,.118f,10);
                        return;
                    case CabSeries.Patrol:
                        if(ReinforcedPatrol)
                        {
                            // The larger recon truck carries boxed glazing and
                            // inside pull handles instead of a welded tube hoop.
                            Glazing(-.221f,.245f,.568f,.464f,.785f,.882f,.047f,.060f);
                            Plate(0,.302f,.839f,.952f,.087f,.086f,11,.012f);
                            for(int s=-1;s<=1;s+=2)
                            {
                                HoldDown(s*.334f,.301f,.789f,.151f,10);
                                var a=P(s*.476f,.163f,.804f);
                                var c=P(s*.528f,-.085f,.756f);
                                Rail(a,c,.013f,15);
                                Rail(a,a+P(s*.01f,0,.063f),.010f,10);
                                Rail(c,c+P(s*.01f,0,.065f),.010f,10);
                                Wiper(s*.511f,-.195f,.779f,-s*.349f,.032f);
                            }
                            return;
                        }
                        Glazing(-.232f,.282f,.535f,.431f,.866f,.783f,.030f);
                        // Welded roll hoop with a sprung canvas rail.
                        Rail(P(-.488f,.269f,.743f),P(.488f,.269f,.743f),.024f,2);
                        for(int s=-1;s<=1;s+=2)
                        {
                            var high=P(s*.443f,.269f,.742f);
                            var foot=P(s*.539f,-.255f,.812f);
                            Rail(high,foot,.026f,1);Rail(high,P(s*.627f,.245f,-.83f),.026f,2);
                            for(int j=1;j<=3;j++)
                            {
                                var p=Vector3.Lerp(foot,high,j*.25f);
                                Rail(p,p+(high-foot).normalized*.017f,.028f,10);
                            }
                            Wiper(s*.466f,-.21f,.815f,-s*.375f,.043f);
                        }
                        return;
                    case CabSeries.AirDefense:
                        if(Anvil)
                        {
                            // Short armored observation hood. Hinges are
                            // recessed into a thicker crosspiece on the Anvil.
                            Glazing(-.188f,.244f,.527f,.512f,.845f,.812f,.058f,.082f,0,true);
                            Plate(0,.299f,.793f,1.077f,.094f,.088f,1,.009f);
                            for(int s=-1;s<=1;s+=2)
                            {
                                float x=s*.293f;
                                Disk(x,.291f,.749f,.052f,.058f,2,16);
                                Disk(x,.291f,.692f,.046f,.015f,10,16);
                                Disk(x,.291f,.678f,.035f,.011f,15,16);
                                for(int j=-1;j<=1;j++)Panel(x,.291f+j*.013f,.664f,.048f,.006f,.009f,10);
                                HoldDown(s*.435f,.291f,.737f,.105f,1);
                                Wiper(s*.453f,-.175f,.810f,-s*.284f,.032f);
                            }
                            return;
                        }
                        Glazing(-.194f,.281f,.539f,.602f,.826f,.956f,.044f,.055f,0,true);
                        // Clear upper ports let the crew follow overhead contacts.
                        for(int s=-1;s<=1;s+=2)
                        {
                            HoldDown(s*.34f,.303f,.949f,.104f,10);
                            var bottom=P(s*.481f,-.18f,.766f);var top=P(s*.552f,.284f,.898f);
                            Cable(bottom,Vector3.Lerp(bottom,top,.55f)+P(s*.014f,0,0),top,.012f,15);
                            b.Beam(bottom,P(s*.531f,-.18f,.808f),.020f,10);
                            b.Beam(top,P(s*.592f,.285f,.946f),.020f,10);
                        }
                        return;
                    case CabSeries.Remote:
                        if(EquipmentCab)
                        {
                            // A reinforced work console surrounds the dozer's
                            // wider camera view. Keep the centre unobstructed.
                            Glazing(-.211f,.246f,.594f,.596f,.865f,.856f,.042f,.037f);
                            Plate(0,.291f,.818f,1.215f,.084f,.138f,2,.014f);
                            for(int s=-1;s<=1;s+=2)
                            {
                                float x=s*.541f;
                                Rail(P(x,-.183f,.791f),P(x,.279f,.791f),.017f,10);
                                Rail(P(x,-.183f,.791f),P(s*.586f,-.183f,.861f),.016f,2);
                                Rail(P(x,.271f,.791f),P(s*.587f,.271f,.865f),.016f,2);
                                for(int j=0;j<4;j++)
                                {
                                    float p=s*(.365f+j*.05f);
                                    b.Beam(P(p,.271f,.745f),P(p+s*.025f,.307f,.745f),.013f,8);
                                }
                                HoldDown(s*.172f,.291f,.751f,.14f,1);
                            }
                            return;
                        }
                        // Separate camera-monitor surrounds and rack handles.
                        // Framing only, so the view remains live at full resolution.
                        Glazing(-.193f,.208f,.462f,.462f,.779f,.779f,.049f);
                        Plate(0,.258f,.757f,.969f,.058f,.095f,2,.007f);
                        for(int s=-1;s<=1;s+=2)
                        {
                            float x=s*.471f;
                            Plate(x,.004f,.755f,.054f,.536f,.065f,10,.006f);
                            for(int i=-2;i<=2;i++)
                                Plate(x,i*.074f,.721f,.028f,.013f,.004f,i==0?7:2,.001f);
                            var a=P(.495f*s,.244f,.720f);
                            var c=P(.730f*s,.231f,.482f);
                            Rail(a,c,.029f,2);
                            Cable(a,P(.701f*s,.279f,.637f),c,.008f,7);
                        }
                        for(int i=-4;i<=4;i++)Panel(i*.072f,.256f,.706f,.046f,.007f,.011f,i==0?7:10);
                        return;
                    default:
                        if(armored)ArmoredFront();else Windscreen();
                        return;
                }
            }

            // The common electronics package bolts into the same aperture.
            // These are passive housings, vents and looms beside it, never
            // another layer over any of the physical selector switches.
            void TerminateLoom(Vector3 plug,Vector3 path,float x,float width)
            {
                const float y=-.202f;
                Disk(x,y,-.008f,.017f,.009f,10);
                Disk(x,y,-.017f,.011f,.006f,15);
                Cable(plug,path,P(x,y,-.02f),width,15);
            }
            bool LeftPanel(float x)
            {
                if(SpecialistPanel(x))return true;
                void Socket(float h,int finish)
                {
                    Disk(x,h,.004f,.019f,.009f,10,16);
                    Disk(x,h,-.005f,.015f,.012f,2,12);
                    Disk(x,h,-.017f,.012f,.008f,finish,12);
                }
                switch(series)
                {
                    case CabSeries.Type12:
                    case CabSeries.Remote:
                    case CabSeries.Boltstrike:
                    case CabSeries.AirDefense:
                        // Ducted electronics cooling inlet, raised guard cage.
                        float y=.017f;
                        Disk(x,y,.004f,.039f,.007f,10,24);
                        Disk(x,y,-.003f,.035f,.002f,15,24);
                        for(int j=0;j<8;j++)
                        {
                            var q=Quaternion.AngleAxis(j*45,Vector3.forward);
                            b.Box(P(x,y,-.007f)+q*P(0,.022f,0),P(.005f,.028f,.004f),Fascia,q);
                        }
                        Disk(x,y,-.005f,.013f,.009f,2,16);
                        Bolt(x,y,-.014f);
                        for(int j=-2;j<=2;j++)
                        {
                            float w=.039f-.0031f*j*j;
                            Panel(x,y+j*.014f,-.015f,w*2,.002f,.003f,10);
                        }
                        if(series==CabSeries.AirDefense)
                        {
                            Plate(x,-.045f,.002f,.072f,.029f,.006f,15,.001f);
                            for(int j=0;j<6;j++)
                                Panel(x-.0275f+.011f*j,-.045f,-.003f,.007f,.024f,.005f,10);
                        }
                        else
                        {
                            Socket(-.045f,series==CabSeries.Remote?4:1);
                            TerminateLoom(P(x,-.045f,-.025f),P(x,-.109f,-.089f),-.46f,.006f);
                        }
                        return true;
                    case CabSeries.Linebreaker:
                    case CabSeries.SixWheel:
                        // Sealed intercom with a removable two-piece guard.
                        Plate(x,.019f,.003f,.076f,.068f,.011f,15,.002f);
                        for(int j=-3;j<=3;j++)
                            Plate(x+.0093f*j,.019f,-.004f,.0042f,.056f,.007f,10,0);
                        Panel(x,.019f,-.010f,.083f,.012f,.006f,Fascia);
                        Bolt(x-.034f,.019f,-.013f);Bolt(x+.034f,.019f,-.013f);
                        for(int s=-1;s<=1;s+=2)
                        {
                            var a=x+.02f*s;
                            Disk(a,-.041f,.004f,.016f,.007f,1);
                            Disk(a,-.041f,-.003f,.012f,.009f,15);
                            Disk(a,-.041f,-.012f,.008f,.009f,10,8);
                            Panel(a,-.041f,-.022f,.012f,.002f,.002f,2);
                        }
                        return true;
                    case CabSeries.HeavyTruck:
                    case CabSeries.MRAP:
                        // Two bulkhead connectors under a retaining bracket.
                        Plate(x,.001f,.002f,.059f,.123f,.008f,Fascia,.002f);
                        for(int j=-1;j<=1;j+=2)
                        {
                            Socket(j*.029f,2);
                            float dest=j<0?-.374f:-.509f;
                            TerminateLoom(P(x,j*.029f,-.024f),P(dest,-.004f,-.154f),
                                dest,.007f);
                            Disk(x,j*.029f,-.024f,.010f,.011f,10);
                        }
                        Panel(x,0,-.005f,.069f,.011f,.006f,10);
                        return true;
                    case CabSeries.Patrol:
                        // Flexible map case held by two canvas straps.
                        Plate(x,.004f,.007f,.078f,.121f,.029f,11,.007f);
                        Plate(x,.041f,-.007f,.081f,.034f,.007f,3,.003f);
                        for(int j=-1;j<=1;j+=2)
                        {
                            Plate(x+.022f*j,.01f,-.012f,.016f,.111f,.005f,1,.002f);
                            Bolt(x+.022f*j,.028f,-.015f,.005f);
                        }
                        Panel(x,-.026f,-.008f,.076f,.009f,.004f,3);
                        return true;
                    default:return false;
                }
            }

            // Closed lower rim on the wheeled cargo and patrol cabs. The upper
            // gap preserves the driver's sight line to the instrument panel.
            void RoadWheel()
            {
                for(int s=-1;s<=1;s+=2)
                {
                    var p=P(s*.161f,-.049f,-.014f);
                    for(int i=1;i<=9;i++)
                    {
                        float a=i*10f*Mathf.Deg2Rad;
                        var next=P(s*.161f*Mathf.Cos(a),-.049f-.101f*Mathf.Sin(a),-.014f);
                        var pad=(next-p).normalized*.0027f;
                        Rail(p-pad,next+pad,.017f,i==2||i==8?2:15);p=next;
                    }
                    var foot=P(.043f*s,-.147f,-.014f);
                    b.Beam(P(.021f*s,-.021f,0),foot,.022f,2);
                    Rail(foot-P(.011f,0,0),foot+P(.011f,0,0),.018f,10);
                }
                Plate(0,-.045f,-.002f,.062f,.027f,.037f,2,.006f);
            }

            void SideGlass(ref float top,ref float sill,ref float aft,ref float forward)
            {
                // Inset side blocks on tracked armor, broad door openings on
                // wheeled and elevated crew positions. Leave room aft for the
                // handset and its wall recess.
                switch(series)
                {
                    case CabSeries.Type12:top=.141f;sill=-.153f;aft=-.104f;forward=.339f;break;
                    case CabSeries.Linebreaker:top=.118f;sill=-.122f;aft=-.211f;forward=.307f;break;
                    case CabSeries.AFV8:top=.193f;sill=-.165f;aft=-.202f;forward=.388f;break;
                    case CabSeries.SixWheel:top=.213f;sill=-.179f;aft=-.241f;forward=.367f;break;
                    case CabSeries.MRAP:top=.219f;sill=-.194f;aft=-.271f;forward=.397f;break;
                    case CabSeries.Patrol:top=ReinforcedPatrol?.22f:.25f;aft=-.299f;forward=.427f;break;
                    case CabSeries.AirDefense:top=Anvil?.198f:.242f;sill=-.172f;aft=-.229f;forward=.405f;break;
                    case CabSeries.Remote:top=EquipmentCab?.226f:.204f;sill=-.17f;aft=-.211f;forward=.376f;break;
                    case CabSeries.Boltstrike:top=.197f;sill=-.174f;aft=-.162f;forward=.382f;break;
                    case CabSeries.HeavyTruck:aft=-.305f;forward=.46f;break;
                }
            }
        }
    }
}

