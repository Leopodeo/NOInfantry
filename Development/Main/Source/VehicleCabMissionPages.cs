using TMPro;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        sealed partial class CabTerminal
        {
            // Use the main display's green on the smaller crew screens too.
            // Keep limits, movement and actual threat reports distinct.
            static Color32 screenGreen=>deckGreen;
            static readonly Color32 black=new(7,13,8,255),window=new(17,26,16,255),
                chalk=new(232,244,218,255),grey=new(177,199,164,255),
                rule=new(61,84,55,255),faint=new(37,53,35,255),
                amber=new(255,194,88,255),warning=new(255,104,75,255);
            const TextAlignmentOptions L=TextAlignmentOptions.MidlineLeft;
            const TextAlignmentOptions R=TextAlignmentOptions.MidlineRight;
            const TextAlignmentOptions C=TextAlignmentOptions.Midline;
            VehicleGlassInk Plot=>mission.Plot;
            static Vector2 P(float x,float y)=>new(x,y);
            static Vector2 Ray(float angle)
            {
                float t=angle*Mathf.Deg2Rad;
                return new Vector2(Mathf.Sin(t),-Mathf.Cos(t));
            }
            void Circle(Vector2 center,float size,Color32 tint,float width=2,int segments=56)
            {
                var old=center+Vector2.down*size;
                for(int i=1;i<=segments;i++)
                {
                    var p=center+Ray(360f*i/segments)*size;
                    Plot.Stroke(old,p,width,tint);old=p;
                }
            }
            void TickRing(Vector2 origin,float radius,float heading)
            {
                for(int i=0;i<36;i++)
                {
                    var q=Ray(i*10-heading);
                    Plot.Stroke(origin+q*(radius-(i%9==0?13:5)),origin+q*radius,i%9==0?4:2,
                        i==0?amber:i%9==0?grey:rule);
                }
            }
            void Box(float x,float y,float w,float h,Color32 c)=>Plot.RectAt(x,y,w,h,c);
            void Label(float x,float y,float w,string value,int size,Color32 tint,
                TextAlignmentOptions align=C)=>mission.Label(x,y,w,value,size,tint,align);

            void Title(string name,string state,Color32 tint)
            {
                Box(0,0,456,47,window);
                Box(0,0,6,47,tint);
                Label(17,23,259,name,26,chalk,L);
                Label(285,23,159,state,23,tint,R);
                Box(0,46,456,2,rule);
            }

            void Readout(float y,string heading,string value,Color32 tint,int size=32)
            {
                Label(289,y,156,heading,19,grey,L);
                Label(288,y+34,158,value,size,tint,L);
            }

            void Footer(string a,string c,Color32 tint)
            {
                Box(0,321,456,58,window);
                Box(0,321,456,2,rule);
                Label(13,351,267,a,25,chalk,L);
                Label(284,351,160,c,25,tint,R);
            }

            static string Legend(Key k)=>k switch
            {
                Key.Page=>"PAGE",Key.Hull=>"HULL",Key.Rear=>systemsPage&&systemsTab==1&&rearView?"FWD":"REAR",
                Key.Limit=>"LIM",Key.Stores=>"STORES",Key.FCS=>"FCS",Key.Nav=>"MAP",
                Key.Cycle=>"WPN",Key.Manual=>"MAN",Key.Auto=>"AUTO",Key.Platoon=>"PLT",
                Key.Filter=>"TYPE",Key.Radius=>"RNG",Key.Tracks=>"TRK",Key.Next=>"NEXT",
                Key.Clear=>"CLR",Key.Size=>"QTY",Key.Cease=>"STOP",Key.Manifest=>"LIST",
                Key.Pickup=>"PICK",Key.Lower=>"OPEN",Key.Raise=>"SHUT",Key.Deploy=>"DROP",
                Key.Condition=>"COND",Key.Service=>"SVC",Key.Mobility=>"DRV",
                Key.Drive=>mine.Input.AutoDrive?"MAN":"AI",_=>""
            };

            void FunctionStrip(CabLCD panel,int first,int count,int width,int y,int h,int size)
            {
                for(int j=0;j<count;j++)
                {
                    int i=first+j;
                    Key key=issued[i]=Function(i);
                    bool hot=press==i||hover==i;
                    bool caution=key==Key.Deploy||key==Key.Cease||key==Key.Clear;
                    Color32 c=caution?amber:screenGreen;
                    panel.Plot.RectAt(j*width+2,y,width-4,h,hot?c:window);
                    panel.Plot.RectAt(j*width+6,y+h-3,width-12,3,hot?black:rule);
                    panel.Label(j*width+3,y+h*.5f-2,width-6,Legend(key),size,hot?black:c);
                }
            }

            void PaintDrive()
            {
                float kph=Speed(mine);
                bool limit=mine.Helm&&mine.Limiter>0&&mine.Limiter<limits.Length;
                string gear=mine.ParkBrake?"P":kph<-.8f?"R":kph>.8f?"D":"N";
                pod.Begin(black);
                pod.Plot.RectAt(5,9,29,53,mine.ParkBrake?amber:faint);
                pod.Label(5,36,29,gear,27,mine.ParkBrake?black:chalk);
                pod.Label(36,37,71,Mathf.Abs(kph).ToString("00"),44,chalk);
                pod.Label(106,21,52,"KM/H",18,grey);
                pod.Label(106,47,52,limit?limits[mine.Limiter].ToString():
                    !mine.Helm?CanRoute?"AI":"CREW":mine.Input.AutoDrive?"AI":"MAN",21,limit?amber:screenGreen);
                FunctionStrip(pod,4,2,81,73,37,21);
                pod.End();
            }

            void PaintPage()
            {
                mission.Begin(black);
                // One segment per fitted mode. The same key cycles every suite.
                for(int n=0;n<pageCount;n++)Box(5+n*(446/pageCount),382,446/pageCount-4,4,n==slot?chalk:faint);
                switch(Current)
                {
                    case Page.Defence:AirPicture();break;
                    case Page.Identification:Identification();break;
                    case Page.Armour:GunRepeater();break;
                    case Page.Artillery:GunLaying();break;
                    case Page.Bay:PassengerBay();break;
                    case Page.Supply:Services();break;
                    default:March();break;
                }
                FunctionStrip(mission,0,4,114,392,50,24);
                mission.End();
            }

            // Do not infer the contents of another player's magazine. The
            // observer channel gives us the weapon itself and its actual bore.
            static string StoreText(Station gun)
            {
                if(gun!=mine||!gun.Weapons)return mine.Mounts.Length==0?"NO STORE":"CREW";
                return ReloadProgress(gun,out _,out float remaining)?"LOAD "+CycleLabel(remaining):StoreState();
            }
            static string Mode(Station gun)
            {
                if(!gun.Weapons)return "STANDBY";
                if(gun!=mine)return gun.Role==VehicleSeat.Gunner?"GUNNER":"CREW";
                return gun.Input.AutoGun?"AUTO":"MANUAL";
            }

            void LoadStrip(Station gun)
            {
                if(!ReloadProgress(gun,out float fraction,out _))return;
                Box(12,310,432,8,faint);
                Box(12,310,432*fraction,8,amber);
            }

            // The elevation yoke and the actual exit axis differ on canted
            // launch rails. Display the same selected tube as STORES. Keep
            // the yoke for stabilization and for a missing-transform fallback.
            static Vector3 DisplayAxis(Station gun)
            {
                var mount=gun.Input.Weapon<gun.Mounts.Length?gun.Mounts[gun.Input.Weapon]:null;
                return mount?.Muzzle?mount.Muzzle.forward:gun.PhysicalBore;
            }

            void GunRepeater()
            {
                var gun=FeedSeat(mine);
                var axis=DisplayAxis(gun);
                var frame=mine.Unit.transform;
                float course=Heading(frame.forward);
                bool bore=axis.sqrMagnitude>.5f;
                float az=bore?Heading(axis):RingBearing(gun);
                float rel=Mathf.DeltaAngle(course,az);
                Title("TRAVERSE",Mode(gun),gun.Input.AutoGun?amber:screenGreen);
                var origin=P(140,184);
                TickRing(origin,125,course);Circle(origin,112,rule);
                Circle(origin,78,faint,2,40);
                // Up is the actual hull. The open pointer is true north, the
                // solid needle is the physical gun, the amber caret is a mark.
                var n=Ray(-course);var normal=P(-n.y,n.x);
                Plot.Stroke(origin+n*88-normal*7,origin+n*102,3,amber);
                Plot.Stroke(origin+n*88+normal*7,origin+n*102,3,amber);
                for(int s=-1;s<=1;s+=2)
                {
                    Box(origin.x+s*36-7,origin.y-54,14,108,rule);
                    Box(origin.x+s*36-4,origin.y-51,8,102,black);
                    for(int j=-4;j<=4;j++)Box(origin.x+s*36-4,origin.y+j*11-2,8,4,rule);
                }
                Box(origin.x-27,origin.y-47,54,94,faint);
                Box(origin.x-25,origin.y+23,50,19,rule);
                for(int j=0;j<4;j++)Box(origin.x-20,origin.y+25+4*j,40,2,black);
                Plot.Stroke(origin+P(-27,-47),origin+P(0,-57),3,grey);
                Plot.Stroke(origin+P(27,-47),origin+P(0,-57),3,grey);
                if(bore)
                {
                    var f=Ray(rel);var r=P(-f.y,f.x);
                    Plot.Stroke(origin-f*16,origin+f*10,41,black);
                    Plot.Stroke(origin-f*16,origin+f*10,31,screenGreen);
                    Plot.Stroke(origin-f*11,origin+f*8,22,window);
                    Plot.Stroke(origin+f*9,origin+f*58,10,screenGreen);
                    Plot.Stroke(origin+f*60,origin+f*104,3,screenGreen);
                    Plot.Stroke(origin+f*96-r*7,origin+f*96+r*7,4,screenGreen);
                }
                if(gun==mine&&mine.Order is {Lost:false} op)
                {
                    float target=Heading(op.Mark.ToLocalPosition()-frame.position)-course;
                    var m=Ray(target);var u=P(-m.y,m.x);
                    Plot.Stroke(origin+m*116-u*8,origin+m*104,5,amber);
                    Plot.Stroke(origin+m*116+u*8,origin+m*104,5,amber);
                }
                Box(273,65,2,232,rule);
                Readout(83,"HULL",Az(course)+"\u00B0",chalk);
                Readout(163,"AZIMUTH",bore?Az(az)+"\u00B0":"--",screenGreen);
                Readout(243,gun.Selected?.Missile==true?"TUBE EL":"BORE EL",bore?Pitch(axis):"--",chalk);
                Footer(Armament(gun),StoreText(gun),screenGreen);
                LoadStrip(gun);
            }

            static float Elevation(Vector3 axis)=>Mathf.Atan2(axis.y,
                Mathf.Sqrt(axis.x*axis.x+axis.z*axis.z))*Mathf.Rad2Deg;
            static string Signed(float degrees)=>degrees.ToString("+0.0;-0.0;0.0")+"\u00B0";

            // Elevation follows the active tube. A dotted command vector is
            // added only while a valid native fire-control solution exists.
            void GunLaying()
            {
                var gun=FeedSeat(mine);
                var op=gun==mine?mine.Order:null;
                bool rockets=systems.Role=="MLRS"||systems.Strategic;
                var director=DisplayAxis(gun);
                bool bore=director.sqrMagnitude>.5f;
                float pitch=Elevation(director);
                bool laid=op is {Lost:false,HasVector:true}&&op.Axis.sqrMagnitude>.01f;
                var state=op?.Salvo;
                string status=gun!=mine?"CREW":state?.Running==true?"FIRING":op?.Lost==true?"LOST":
                    mine.ParkBrake?"PARK":"FREE";
                Title(rockets?"LAUNCH FRAME":"GUN LAY",status,state?.Running==true?amber:screenGreen);
                var pivot=P(61,251);
                Box(14,250,242,2,rule);
                Box(37,278,155,8,rule);Box(37,266,77,11,grey);
                var old=pivot+P(167,0);
                for(int i=0;i<=18;i++)
                {
                    var axis=Ray(90-5*i);
                    var tip=pivot+axis*167;
                    Plot.Stroke(old,tip,2,rule);
                    Plot.Stroke(tip,pivot+axis*(i%3==0?149:160),i%3==0?4:2,i%3==0?grey:rule);
                    old=tip;
                }
                if(laid)
                {
                    var predicted=Ray(90-Elevation(op.Axis));
                    for(int i=1;i<=9;i++)Plot.Stroke(pivot+predicted*(17*i),pivot+predicted*(17*i+9),4,amber);
                }
                if(bore)
                {
                    // Nothing reaches past the physical rim even at depression.
                    var f=Ray(90-Mathf.Clamp(pitch,-15,90));
                    var r=P(-f.y,f.x);
                    Plot.Stroke(pivot-f*18,pivot+f*(rockets?120:41),rockets?34:29,screenGreen);
                    if(rockets)
                    {
                        for(int i=-1;i<=1;i++)Plot.Stroke(pivot+f*8+r*i*9,pivot+f*117+r*i*9,4,window);
                    }
                    else
                    {
                        Plot.Stroke(pivot+f*23,pivot+f*135,10,screenGreen);
                        Plot.Stroke(pivot+f*125,pivot+f*140,17,chalk);
                    }
                }
                Circle(pivot,10,black,6,14);
                Box(271,62,2,240,rule);
                Readout(79,"AZIMUTH",bore?Az(Heading(director))+"\u00B0":"--",chalk);
                Readout(158,"ELEVATION",bore?Signed(pitch):"--",screenGreen);
                if(SalvoControl(mine))
                    Readout(238,state?.Running==true?"REMAIN":"QUANTITY",
                        (state?.Running==true?state.Remaining:state?.Size??1).ToString("00"),
                        state?.Running==true?amber:chalk);
                else if(gun==mine&&operatorPage)
                    Readout(238,"DIRECTOR",op==null?"NO MARK":op.Lost?"LOST":Indicator(mine),
                        op==null||op.Lost?amber:chalk,23);
                else Readout(238,"CHANNEL",Mode(gun),grey,23);
                if(op!=null&&!op.Lost)
                    Footer(op.Track?MarkedName(op.Track,true):"GROUND POINT",
                        Distance((op.Mark.ToLocalPosition()-mine.Unit.transform.position).magnitude),screenGreen);
                else Footer(Armament(gun),StoreText(gun),screenGreen);
                LoadStrip(gun);
            }

            void PassengerBay()
            {
                shownSection=systems.Section;
                bool inMotion=GateBusy;
                bool open=GateOpen||systems.Ramp>.02f;
                Title("TROOP BAY",systems.Transfer,inMotion?amber:screenGreen);
                int capacity=systems.Seats,aboard=systems.Riders;
                int cols=capacity>20?4:2;
                int rows=Mathf.Max(1,(capacity+cols-1)/cols);
                float gap=Mathf.Min(42,177f/rows);
                float w=cols==2?56:33;
                float start=154-(rows-1)*gap*.5f;
                // This depicts live occupancy, not invented assignments in an
                // otherwise empty vehicle. The ramp repeats the actual actuator.
                for(int i=0;i<capacity;i++)
                {
                    int side=i%cols;
                    float x=128+(side-(cols-1)*.5f)*(w+7)+(side<cols/2?-14:14);
                    float y=start+i/cols*gap;
                    Box(x-w*.5f,y-gap*.39f,w,gap*.78f,i<aboard?screenGreen:rule);
                    Box(x-w*.5f+6,y-gap*.29f,w-12,gap*.49f,i<aboard?rule:black);
                }
                for(int s=-1;s<=1;s+=2)
                {
                    float x=128+s*108f;
                    Plot.Stroke(P(x,72),P(x,253),5,grey);
                    Plot.Stroke(P(x,72),P(x-s*16,60),5,grey);
                    float travel=systems.Ramp*72;
                    Plot.Stroke(P(x,253),P(128+s*(3+travel),253+44*systems.Ramp),8,open?amber:grey);
                }
                Box(261,63,2,234,rule);
                Readout(82,"SEATS",aboard+" / "+capacity,chalk);
                Readout(160,"RAMP",systems.RampText,open?amber:grey);
                Readout(239,"DRIVE",systems.Interlock?"LOCKED":PowerLabel(true),systems.Interlock?amber:screenGreen,26);
                string squad=systems.Section&&systems.Section.Spec!=null?systems.Section.Spec.Key.Replace('_',' '):"NO SQUAD";
                Footer(squad,HasTeam?systems.Section.GroundAutoDismount?"AUTO EXIT":"MANUAL":mine.Helm?"DRIVER":"OBSERVER",grey);
            }

            void Services()
            {
                Title("FIELD SERVICE",systems.Role,screenGreen);
                bool stock=systems.Magazine&&systems.Magazine.GetMaxCapacity()>0;
                float ratio=stock?Mathf.Clamp01(systems.Magazine.Capacity/systems.Magazine.GetMaxCapacity()):0;
                string kind=systems.Service??"SERVICE";
                Label(20,88,416,kind,25,grey,L);
                Label(20,152,416,systems.Store??"--",58,stock&&ratio<.15f?amber:chalk,L);
                if(stock)for(int j=0;j<30;j++)Box(20+14*j,204,10,32,(j+.5f)<=ratio*30?screenGreen:rule);
                else
                {
                    Box(20,204,416,32,faint);
                    if((systems.Fuel&&systems.Fuel.isActiveAndEnabled)||(systems.Repairs&&systems.Repairs.isActiveAndEnabled))
                        Box(20,204,416,32,screenGreen);
                }
                Label(20,273,416,systems.Route,26,grey,L);
                Footer(PowerLabel(),Mathf.RoundToInt(Speed(mine))+" KM/H",grey);
            }

            void March()
            {
                var frame=mine.Unit.transform;
                float hdg=Heading(frame.forward);
                float pitch=Elevation(frame.forward);
                float roll=Elevation(frame.right);
                var dest=mine.Ground.GetDestination();
                var delta=dest.ToLocalPosition()-frame.position;delta.y=0;
                bool valid=dest!=default&&delta.sqrMagnitude>25&&!mine.Ground.GetHoldPosition();
                Title("CROSS COUNTRY",PowerLabel(true),mine.ParkBrake?amber:screenGreen);
                var center=P(138,180);
                Circle(center,112,rule);
                var toRight=Ray(90+roll);
                var up=Ray(roll);
                var horizon=center-up*Mathf.Clamp(pitch*1.35f,-66,66);
                for(int i=-3;i<=3;i++)
                {
                    var p=horizon+up*20*i;
                    if((p-center).sqrMagnitude>95*95)continue;
                    float d=i==0?87:i%2==0?37:16;
                    Plot.Stroke(p-toRight*d,p+toRight*d,i==0?4:2,i==0?screenGreen:rule);
                }
                TickRing(center,125,hdg);
                if(valid)
                {
                    var arrow=Ray(Heading(delta)-hdg);
                    var right=P(-arrow.y,arrow.x);
                    Plot.Stroke(center+arrow*105-right*11,center+arrow*119,5,amber);
                    Plot.Stroke(center+arrow*105+right*11,center+arrow*119,5,amber);
                }
                Plot.Stroke(center+P(-57,0),center+P(-12,0),5,chalk);
                Plot.Stroke(center+P(57,0),center+P(12,0),5,chalk);
                Plot.Stroke(center+P(-12,0),center+P(0,12),5,chalk);
                Plot.Stroke(center+P(12,0),center+P(0,12),5,chalk);
                Box(273,64,2,231,rule);
                Readout(82,"HEADING",Az(hdg)+"\u00B0",chalk);
                Readout(160,"PITCH",Signed(pitch),Mathf.Abs(pitch)>25?amber:chalk);
                Readout(239,"ROLL",Signed(roll),Mathf.Abs(roll)>22?amber:chalk);
                Footer(systems.Route,Mathf.RoundToInt(Speed(mine))+" KM/H",screenGreen);
            }
        }
    }
}
