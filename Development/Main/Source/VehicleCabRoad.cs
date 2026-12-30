using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // Driver-only dash strips sit on the two shoulders of the lower MFD.
        // Leave the entire central windshield and the steering arc unobstructed.
        const int RoadKeys=28;
        const float RoadGauge=.3455f,RoadLevel=.120f,RoadGlassZ=-.0148f;
        static Vector3 RoadKey(int side)=>new(side*.441f,RoadLevel,-.031f);

        static void BuildRoadKey(MeshBuild b,int side)
        {
            var c=RoadKey(side);
            b.BevelBox(c+new Vector3(0,0,.011f),new Vector3(.034f,.043f,.022f),2,.004f);
            b.BevelBox(c+new Vector3(0,0,.0007f),new Vector3(.029f,.038f,.005f),10,.002f);
            b.BevelBox(c+new Vector3(0,0,-.0017f),new Vector3(.025f,.034f,.003f),2,.001f);
            for(int j=-1;j<=1;j+=2)
            {
                b.Box(c+new Vector3(0,.0045f*j,-.0033f),new Vector3(.013f,.0025f,.001f),
                    14,Quaternion.AngleAxis(j*side*43f,Vector3.forward));
                b.Box(c+new Vector3(0,.013f*j,-.0033f),new Vector3(.016f,.0016f,.0011f),1);
            }
        }

        sealed partial class CabFrame
        {
            void RoadCase(int s)
            {
                float x=.364f*s;
                Plate(x,RoadLevel,.032f,.219f,.083f,.071f,Fascia,.007f);
                Plate(x,RoadLevel,.001f,.216f,.078f,.018f,10,.004f);
                Plate(x,RoadLevel,-.007f,.207f,.070f,.008f,2,.002f);
                Plate(RoadGauge*s,RoadLevel,-.011f,.151f,.060f,.005f,15,.0012f);
                Plate(x,RoadLevel+.037f,-.008f,.213f,.009f,.034f,2,.002f);
                Plate(x,RoadLevel+.039f,-.015f,.186f,.004f,.024f,1,.001f);
                var p=RoadKey(s);
                Plate(p.x,p.y,-.012f,.040f,.052f,.007f,15,.001f);
                for(int j=-1;j<=1;j+=2)
                {
                    Plate(p.x,p.y+.029f*j,-.018f,.040f,.005f,.023f,1,.001f);
                    Bolt(x-s*.101f,p.y+.026f*j,-.009f,.004f);
                    Plate(x+.106f*s,p.y+.024f*j,.014f,.014f,.023f,.047f,1,.003f);
                }
            }
        }

        sealed partial class CabTerminal
        {
            readonly CabLCD route,task;
            readonly float[] dashboardTravel=new float[2];
            float nextRoad;
            Key taskKey,routeKey;

            static CabLCD DashLCD(int side)=>
                new CabLCD(side<0?"Driver route cue":"Driver station repeater",face,
                    new Vector3(RoadGauge*side,RoadLevel,RoadGlassZ),Quaternion.identity,284,108,4);

            int RoadIndex(UnityEngine.Ray ray)
            {
                if(route==null)return -1;
                var point=face.InverseTransformPoint(ray.origin);
                var axis=face.InverseTransformDirection(ray.direction);
                if(axis.z<.08f||point.z>=RoadKey(1).z)return -1;
                var hit=point+axis*((RoadKey(1).z-point.z)/axis.z);
                for(int i=0;i<2;i++)
                {
                    if(!(i==0?route:task).On)continue;
                    var d=hit-RoadKey(i*2-1);
                    if(Mathf.Abs(d.x)<.020f&&Mathf.Abs(d.y)<.026f)return 9+i;
                }
                return -1;
            }

            Key LeftDrive=>operatorPage||systemsPage||drivePage?Key.Nav:Key.Mobility;
            Key RightDrive
            {
                get
                {
                    if(systems.Seats>0)return Key.Manifest;
                    if(System.Array.IndexOf(systems.Pages,"SERVICE")>=0)return Key.Service;
                    if(System.Array.IndexOf(systems.Pages,"TRACKS")>=0)return Key.Tracks;
                    if(Inventory)return Key.Stores;
                    return Key.Condition;
                }
            }
            void PressRoad(int i)
            {
                if(route==null||!(i==9?route:task).On)return;
                nextRoad=0;
                if(Pending||routeKey!=LeftDrive||taskKey!=RightDrive)
                {Deny("Driver display changed.");return;}
                if(i==9)
                {
                    if(routeKey==Key.Nav)
                    {
                        CancelPan();rearView=operatorPage=systemsPage=drivePage=false;
                        nextPaint=0;CabCue();
                    }
                    else Main(1);
                    return;
                }
                switch(taskKey)
                {
                    case Key.Manifest: Main(2,"MANIFEST");break;
                    case Key.Service: Main(2,"SERVICE");break;
                    case Key.Tracks: Main(2,"TRACKS");break;
                    case Key.Stores: Main(2,"STORES");break;
                    default: Main(2,"CONDITION");break;
                }
            }

            void TickRoad(bool visible,Camera eye,float now)
            {
                if(route==null)return;
                for(int i=0;i<2;i++)
                {
                    float d=press==9+i?.004f:hover==9+i?.0012f:0;
                    if(dashboardTravel[i]==d)continue;
                    dashboardTravel[i]=Mathf.MoveTowards(dashboardTravel[i],d,Time.unscaledDeltaTime*.085f);
                    cabParts[i+RoadKeys].localPosition=RoadKey(2*i-1)+Vector3.forward*dashboardTravel[i];
                }
                bool showRoute=route.Illuminate(eye,visible),showTask=task.Illuminate(eye,visible);
                if(!showRoute&&!showTask){nextRoad=0;return;}
                if(now<nextRoad&&routeKey==LeftDrive)return;
                nextRoad=now+.14f;
                routeKey=LeftDrive;taskKey=RightDrive;
                if(showRoute)RouteWindow();
                if(showTask)TaskWindow();
            }

            void RouteWindow()
            {
                bool focus=hover==9||press==9;
                var pose=mine.Unit.transform;
                var point=mine.Ground.GetDestination();
                var d=point.ToLocalPosition()-pose.position;d.y=0;
                bool active=point!=default&&!mine.Ground.GetHoldPosition()&&d.sqrMagnitude>25;
                float course=Heading(pose.forward);
                route.Begin(black);
                var p=route.Plot;
                p.RectAt(2,4,66,100,focus?screenGreen:faint);
                route.Label(3,55,64,routeKey==Key.Nav?"NAV":"DRV",23,focus?black:chalk);
                var origin=P(113,54);
                var north=Ray(-course);
                for(int i=0;i<12;i++)
                {
                    var r=Ray(30*i-course);
                    p.Stroke(origin+r*32,origin+r*37,3,i==0?amber:rule);
                }
                var axis=active?Ray(Heading(d)-course):north;
                var across=P(-axis.y,axis.x);
                Color32 tint=active?amber:screenGreen;
                p.Stroke(origin-axis*22,origin+axis*24,5,tint);
                p.Stroke(origin+axis*24,origin+axis*5-across*12,5,tint);
                p.Stroke(origin+axis*24,origin+axis*5+across*12,5,tint);
                route.Label(157,31,116,Az(course)+"\u00B0",34,chalk,L);
                route.Label(157,77,118,active?Distance(d.magnitude):mine.Ground.GetHoldPosition()?"HOLD":"NORTH",22,tint,L);
                route.End();
            }

            void TaskWindow()
            {
                task.Begin(black);
                bool focus=hover==10||press==10;
                task.Plot.RectAt(212,4,69,100,focus?screenGreen:faint);
                string key,title,text;
                Color32 colour=chalk;
                switch(taskKey)
                {
                    case Key.Manifest:
                        key="BAY";title=systems.Riders+" / "+systems.Seats+"  ABOARD";
                        bool transferring=systems.Section&&systems.Section.Mode is SquadMode.Boarding or SquadMode.Deploying;
                        text=transferring?systems.Transfer:"RAMP "+systems.RampText;
                        if(systems.Interlock||systems.Ramp>.02f)colour=amber;break;
                    case Key.Service:
                        key="SVC";title=systems.Role;text=systems.Store??"--";break;
                    case Key.Tracks:
                        key="TRK";title=systems.Role;
                        text=systems.Sensor?systems.RadarState:"DATALINK";
                        if(systems.Sensor&&!systems.Scanning)colour=amber;
                        break;
                    case Key.Stores:
                        key="WPN";title=systems.Role;
                        var gun=FeedSeat(mine);
                        var bearing=DisplayAxis(gun);
                        text=bearing.sqrMagnitude>.5f?"AZ "+Az(Heading(bearing))+"\u00B0":"NO CHANNEL";
                        break;
                    default:
                        key="SYS";title=systems.Role;text=PowerLabel(true);break;
                }
                task.Label(215,55,63,key,23,focus?black:chalk);
                task.Label(12,30,192,title,23,grey,L);
                task.Label(12,74,192,text,26,colour,L);
                task.End();
            }
        }
    }
}
