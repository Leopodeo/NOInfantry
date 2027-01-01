using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        sealed partial class CabTerminal
        {
            // Heading-up air picture driven by the very same faction reports
            // as the map. A plot cell shows the most important return at that
            // resolution. A distinct contact stays selectable on the FCS map.
            struct Blip
            {
                internal Unit Unit;
                internal Vector2 Point;
                internal int Priority;
                internal float Distance;
                internal bool Friend,Round,Edge,Memory;
            }
            const int Grid=19;
            static readonly Vector2 pole=new(139,181);
            const float Radius=115;
            readonly Blip[] plots=new Blip[Grid*Grid];
            int range,filter;
            Unit preview;
            int previewFrame=-1;
            float RadiusMetres=>range switch {1=>20000,2=>40000,3=>5000,_=>10000};
            string ClassLabel=>filter==1?"MISSILE":filter==2?"AIRCRAFT":"ALL";

            void AirPicture()
            {
                var frame=mine.Unit.transform;
                float course=Heading(frame.forward);
                float metres=RadiusMetres;
                var forward=Ray(course);
                var own=frame.position;
                var gun=FeedSeat(mine);
                var op=gun==mine?mine.Order:null;
                Unit lockOn=op!=null&&!op.Lost?op.Track:null;
                bool lockReported=false,urgent=false;
                int aircraft=0,missiles=0;
                System.Array.Clear(plots,0,plots.Length);
                var priority=new Blip();
                Circle(pole,Radius,rule);
                Circle(pole,Radius*.5f,faint,2,38);
                TickRing(pole,Radius+11,course);
                for(int n=0;n<4;n++)
                {
                    var r=Ray(n*90);
                    Plot.Stroke(pole+r*11,pole+r*Radius,2,faint);
                }
                // Unit-relative turret index. Do not invent a search sweep
                // for a passive or disconnected sensor.
                var exit=DisplayAxis(gun);
                if(exit.sqrMagnitude>.5f)
                {
                    var bore=Ray(Heading(exit)-course);
                    for(int j=1;j<=6;j++)
                        Plot.Stroke(pole+bore*(16*j),pole+bore*(16*j+9),2,grey);
                }
                Plot.Stroke(pole+P(-6,6),pole+P(0,-7),4,chalk);
                Plot.Stroke(pole+P(6,6),pole+P(0,-7),4,chalk);
                foreach(var c in PlotReports())
                {
                    if(!c.Unit||c.Unit==mine.Unit)continue;
                    if(c.Threat)urgent=true;
                    if(!c.Air)continue;
                    bool locked=!c.LastKnown&&c.Unit==lockOn;
                    if(locked)lockReported=true;
                    if(!locked&&!c.Threat&&(filter==1&&!c.Missile||filter==2&&c.Missile))continue;
                    var d=c.Point-own;
                    var delta=P(-forward.y*d.x-forward.x*d.z,forward.y*d.z-forward.x*d.x);
                    bool off=delta.sqrMagnitude>metres*metres;
                    if(off)
                    {
                        if(!locked&&!c.Threat)continue;
                        delta=delta.normalized*metres;
                    }
                    else if(!c.Friendly&&!c.LastKnown)
                    {
                        if(c.Missile)missiles++;
                        else aircraft++;
                    }
                    var p=pole+delta*(Radius/metres);
                    int rank=c.LastKnown?1:locked?7:c.Threat?6:!c.Friendly&&targets.Count>1&&targets.Contains(c.Unit)?5:
                        c.Closing?4:c.Friendly?1:c.Missile?3:2;
                    var blip=new Blip{Unit=c.Unit,Point=p,Priority=rank,Distance=c.Metres,
                        Round=c.Missile,Friend=c.Friendly,Edge=off,Memory=c.LastKnown};
                    int cell=Cell(p.x-pole.x)+Cell(p.y-pole.y)*Grid;
                    if(Better(blip,plots[cell]))plots[cell]=blip;
                    if(!c.Friendly&&Better(blip,priority))priority=blip;
                }
                bool pointing=console&&hover<0&&previewFrame>=Time.frameCount-1&&preview;
                bool pointed=false;
                foreach(var b in plots)
                {
                    if(b.Priority==0)continue;
                    bool cursor=pointing&&b.Unit==preview;
                    if(cursor){pointed=true;priority=b;}
                    ReturnSymbol(b,cursor,course);
                }
                string title=urgent?"INBOUND":systems.Role=="LASER"?"LASER":"AIR PICTURE";
                Title(title,systems.Sensor?systems.RadarState:systems.Director?"LINK":"DATALINK",
                    urgent?warning:screenGreen);
                Box(272,66,2,234,rule);
                Readout(83,"RADIUS",((int)(metres/1000))+" KM",chalk);
                Readout(163,"PICTURE",ClassLabel,screenGreen,26);
                Readout(243,"AIR / MSL",aircraft+" / "+missiles,urgent?warning:chalk,28);
                if(!pointed&&op!=null&&op.Contact!=0&&(op.Lost||!lockReported))
                {
                    // A gun following a valid surface mark can be on the air
                    // page. This repeater never decides that a lock was lost.
                    if(!op.Lost&&Report(mine,lockOn,out var mark))
                        Footer(MarkedName(lockOn,true),"TRACK "+Distance((mark-own).magnitude),screenGreen);
                    else Footer(op.Lost?"TRACK LOST":"CHECK REPORT","--",warning);
                }
                else if(priority.Unit)
                {
                    string detail=priority.Memory?"LAST":pointed?"PICK":priority.Priority==7?"TRACK":priority.Priority==6?"ALERT":"NEAR";
                    Footer(MarkedName(priority.Unit,true),detail+" "+Distance(priority.Distance),
                        priority.Priority==6?warning:priority.Priority==7?screenGreen:amber);
                }
                else Footer("NO CONTACT","HDG "+Az(course)+"\u00B0",grey);
                LoadStrip(gun);
            }

            // The selected return has a separate identification page. Distances
            // use the current game report, and the band is the native store's
            // declared range, not a second or guessed permission-to-fire test.
            void Identification()
            {
                var gun=FeedSeat(mine);
                var w=gun.Selected?.Weapon;
                var op=gun==mine?mine.Order:null;
                Unit u=op!=null&&!op.Lost?op.Track:null;
                Vector3 contact=default;
                bool identified=u&&Report(mine,u,out contact);
                var delta=identified?contact-mine.Unit.transform.position:Vector3.zero;
                float distance=delta.magnitude;
                float max=w&&w.info?w.info.targetRequirements.maxRange:0;
                float min=max>0?Mathf.Max(10f,w.info.targetRequirements.minRange):0;
                bool valid=max>min;
                bool inbound=identified&&u is Missile threat&&DirectThreat(threat);
                bool emitter=LaserStation(gun);
                string name=identified?MarkedName(u):op?.Lost==true?"TRACK LOST":
                    op?.Contact>0?"CHECK REPORT":"NO TRACK";
                string source=inbound?"INBOUND":gun!=mine?"CREW":
                    emitter?"BEAM":w is MissileLauncher?"LAUNCHER":"CANNON";
                Title(name,source,inbound?warning:op?.Lost==true?amber:screenGreen);
                Box(272,66,2,237,rule);
                var origin=P(137,193);
                float start=valid?min/max:0;
                var previous=origin+Ray(-122)*111;
                for(int i=0;i<=60;i++)
                {
                    float d=i/60f;
                    var axis=Ray(-122+244*d);
                    var current=origin+axis*111;
                    if(i!=0)Plot.Stroke(previous,current,7,!valid?rule:d<start?amber:screenGreen);
                    if(i%3==0)Plot.Stroke(origin+axis*100,origin+axis*(i%15==0?83:92),i%15==0?4:2,grey);
                    previous=current;
                }
                bool limited=identified&&valid&&(distance>max||distance<min);
                if(identified&&valid)
                {
                    var needle=Ray(-122+244*Mathf.Clamp01(distance/max));
                    Plot.Stroke(origin+needle*91,origin+needle*126,8,limited?amber:chalk);
                }
                Label(49,153,176,"RANGE",19,grey);
                Label(43,190,188,identified?Distance(distance):"--",32,limited?amber:chalk);
                Label(48,229,178,valid?"MAX "+Distance(max):"NO LIMIT DATA",19,grey);
                string state=gun!=mine?Mode(gun):emitter?LaserState(gun):Indicator(gun);
                Label(21,291,231,state,24,limited||gun==mine&&gun.Signal!=VehicleSignal.Ready?amber:screenGreen);
                if(identified)
                {
                    Readout(83,"BEARING",Bearing(Heading(delta)),chalk);
                    Readout(162,"SPEED",Mathf.RoundToInt(u.speed)+" M/S",inbound?warning:chalk,26);
                    Readout(240,"ALTITUDE",Mathf.RoundToInt(op.Mark.y)+" M",chalk,26);
                }
                else
                {
                    // With no target, give the operator actual orientation.
                    // Keep the labels distinct from tracked bearing and height.
                    var axis=DisplayAxis(gun);
                    bool usable=axis.sqrMagnitude>.5f;
                    Readout(83,"HULL",Bearing(Heading(mine.Unit.transform.forward)),chalk);
                    Readout(162,"MOUNT AZ",usable?Bearing(Heading(axis)):"--",screenGreen);
                    Readout(240,"MOUNT EL",usable?Pitch(axis):"--",chalk,28);
                }
                Footer(Armament(gun),emitter&&gun==mine?Mode(gun):StoreText(gun),screenGreen);
                LoadStrip(gun);
            }

            static int Cell(float offset)=>Mathf.Clamp(Mathf.FloorToInt((offset/Radius+1f)*.5f*Grid),0,Grid-1);
            static bool Better(Blip a,Blip b)=>a.Priority>b.Priority||a.Priority==b.Priority&&a.Distance<b.Distance;

            void ReturnSymbol(Blip b,bool under,float course)
            {
                var p=b.Point;
                bool selected=b.Priority==5||b.Priority==7;
                Color32 colour=b.Friend||b.Memory?grey:selected?screenGreen:b.Priority==6?warning:amber;
                if(!Plot.Symbol(b.Unit,p,b.Round?14:18,colour,b.Friend,b.Memory,course))
                {
                if(b.Friend&&!b.Round)
                {
                    Plot.Stroke(p+P(-5,3),p+P(-5,-4),2,colour);
                    Plot.Stroke(p+P(5,3),p+P(5,-4),2,colour);
                    Plot.Stroke(p+P(-5,-4),p+P(5,-4),2,colour);
                }
                else if(b.Round)
                {
                    for(int j=0;j<4;j++)Plot.Stroke(p+Ray(90*j)*7,p+Ray(90*(j+1))*7,3,colour);
                    if(b.Priority==6)Box(p.x-2,p.y-2,4,4,colour);
                }
                else
                {
                    Plot.Stroke(p+P(-7,4),p+P(0,-7),3,colour);
                    Plot.Stroke(p+P(7,4),p+P(0,-7),3,colour);
                    Plot.Stroke(p+P(-7,4),p+P(7,4),3,colour);
                }
                }
                if(b.Edge)
                {
                    var d=(p-pole).normalized;
                    var r=P(-d.y,d.x);
                    Plot.Stroke(p+d*7+r*6,p+d*14,3,colour);
                    Plot.Stroke(p+d*7-r*6,p+d*14,3,colour);
                }
                if(!selected&&!under)return;
                for(int a=-1;a<=1;a+=2)for(int c=-1;c<=1;c+=2)
                {
                    var corner=p+P(a*11,c*11);
                    var ink=under?chalk:screenGreen;
                    Plot.Stroke(corner,corner+P(-a*6,0),2,ink);
                    Plot.Stroke(corner,corner+P(0,-c*6),2,ink);
                }
            }

            // Select the exact symbol from the last rendered picture, not a
            // freshly resampled neighbour. Host validation remains authoritative.
            bool ScopePointer()
            {
                if(!RectTransformUtility.ScreenPointToLocalPointInRectangle(mission.Screen,
                    Input.mousePosition,VcsView.Camera,out var local))return false;
                var pos=P(local.x+228,221-local.y);
                if((pos-pole).sqrMagnitude>133*133)return false;
                CabFocus(-1);
                var last=preview;
                preview=null;previewFrame=Time.frameCount;
                float best=18*18;
                foreach(var b in plots)
                {
                    if(b.Priority==0||b.Friend||!b.Unit)continue;
                    float d=(pos-b.Point).sqrMagnitude;
                    if(d>=best)continue;
                    best=d;preview=b.Unit;
                }
                if(preview!=last)nextPanel=0;
                if(!Input.GetMouseButtonDown(0))return true;
                if(!preview){Deny("No hostile return under cursor.");return true;}
                if(!HasFcs){Deny("Use the gunner station to designate.");return true;}
                if(Pending||ProgramActive){Deny("Station busy.");return true;}
                if(!Report(mine,preview,out _))
                {
                    Deny(CompatibleStore(preview)>=0?"Check the report or select a compatible store.":"No compatible weapon.");
                    return true;
                }
                ToggleTrack(preview);nextPanel=0;
                return true;
            }
        }
    }
}
