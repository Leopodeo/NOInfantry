using System;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static Color32 phosphor=>deckGreen;
        static readonly Color32 inactive=new(135,154,129,255),
            plotBack=new(21,32,21,255),plotLine=new(61,84,55,255),plotText=new(232,244,218,255);
        static string Distance(float d)=>d<1000?d.ToString("0")+" M":(d*.001f).ToString("0.0")+" KM";
        static string Fit(string label,int length)
        {
            if(string.IsNullOrEmpty(label))return "—";
            return label.Length>length?label.Substring(0,Math.Max(0,length-2))+"..":label;
        }
        static string PlatformName()
        {
            string title=mine.Unit.definition.jsonKey=="AFV8_SAM"?"AFV8 SAM":mine.Unit.definition.unitName.ToUpperInvariant();
            if(FireDesk(mine))
            {
                if(title.EndsWith(" ARTILLERY",StringComparison.Ordinal))title=title.Substring(0,title.Length-10);
                else if(title.EndsWith(" SPAAG",StringComparison.Ordinal))title=title.Substring(0,title.Length-6);
            }
            if(title.Length>17&&title.StartsWith("MSV ",StringComparison.Ordinal))title=title.Substring(4);
            if(title.EndsWith(" LAUNCHER",StringComparison.Ordinal)&&title.Length>17)title=title.Substring(0,title.Length-9);
            return Fit(title,17);
        }
        static void KeyText(int i,bool enabled,out string label,out string note,out bool live,out Color32 tint)
        {
            live=false;
            tint=phosphor;
            label=note="";
            if(systemsPage&&SystemKey(i))SystemLegend(i,out label,out note,out live,ref tint);
            else if(operatorPage)
            {
                var op=mine.Order;
                switch(i)
                {
                    case 0:label="CREW";note="NAV";break;
                    case 1:label=AirDesk?"PICTURE":SurfaceDesk?"FILTER":"CURSOR";note=AirDesk?AirFilter:SurfaceDesk?SurfaceFilter:FreePick?filterTracks?"SNAP":"POINT":"UNIT";break;
                    case 2:label="NEXT";note=targets.Count>1?targets.Count+" MARKED":"TRACK";break;
                    case 3:label="CLEAR";note=targets.Count>1?"ALL":"MARK";break;
                    case 4:label="STORE";note=AlternateStore()?"CYCLE":"FIXED";break;
                    case 7:label="PARK";note=mine.ParkBrake?"HOLD":!BrakeAuthority?"CREW":Handling(mine.Ground)?"LOCK":"FREE";live=mine.ParkBrake;break;
                    case 11:label="ZOOM +";break;
                    case 6:label="ZOOM –";break;
                    case 5:label=mapPinned?"HOME":"CENTER";note=mapPinned?"OWN UNIT":op?.Track?"ON TRACK":"ON MARK";
                        live=mapPinned;break;
                    case 8:label=CurrentMount?.Missile==true?"LAUNCH":"FIRE";note=enabled?HeldStore?"HOLD":"READY":"INHIBIT";
                        tint=deckOrange;live=enabled;break;
                    case 9:label="SIGHT";note="HAND OFF";break;
                    case 10:label="EXIT";note="TO VIEW";break;
                }
                if(ArtilleryDesk&&!MultipleMissiles)SalvoLegend(i,ref label,ref note,ref live,ref tint);
                if(i==8&&(MultipleMissiles||volleyActive))
                {
                    label=volleyActive?"CEASE":"RIPPLE";live=volleyActive;
                    note=volleyActive?VolleyLeft+" LEFT":targets.Count+" TRACKS";
                }
            }
            else
            {
                switch(i)
                {
                    case 0:case 1:case 2:
                        label=i==0?"CMDR":i==1?"DRIVER":"GUNNER";
                        live=(int)Seat==i+1;
                        note=live?"SEATED":Crewed(mine.Unit,(VehicleSeat)(i+1))?"OCCUPIED":enabled?"SELECT":"N/A";break;
                    case 3:label="DRIVE";note=!CanRoute?"CREW":Handling(mine.Ground)?"LOCK":
                        !mine.Helm||mine.Input.AutoDrive?"AUTO":"MANUAL";live=mine.Helm&&!mine.Input.AutoDrive;break;
                    case 4:label="TURRET";note=mine.Mounts.Length==0?"N/A":!mine.Weapons?"CREW":mine.Input.AutoGun?"AUTO":"MANUAL";
                        live=mine.Weapons&&!mine.Input.AutoGun&&mine.Mounts.Length>0;break;
                    case 7:label="PARK";note=mine.ParkBrake?"HOLD":!BrakeAuthority?"CREW":Handling(mine.Ground)?"LOCK":"FREE";live=mine.ParkBrake;break;
                    case 11:label=FireDesk(mine)?DeskLabel:drivePage?"NAV":"DRIVE";
                        note=FireDesk(mine)?"FCS":"PAGE";tint=deckOrange;live=enabled;break;
                    case 6:
                        label="SCALE";note=Distance(span);
                        break;
                    case 5:label=systemsPage?"RETURN":"SYSTEMS";note=systemsPage?drivePage?"DRIVE":"NAV":systems.Role;
                        live=systemsPage;break;
                    case 8:label="MAP";note="TACTICAL";break;
                    case 9:label="RELEASE";note=mine.Borrowed?"TO BENCH":"TO AI";tint=deckOrange;break;
                    case 10:label="EXIT";note="TO VIEW";break;
                }
            }
        }
        static void Legend(int i)
        {
            var r=switches[i];
            bool left=keyRows[i]<6,enabled=Available(i),focus=cabHover==keyRows[i];
            KeyText(i,enabled,out string label,out string note,out bool live,out Color32 tint);
            // Edge index, status bar and legend only. Switches are outside
            // the active display, with a matching notch in the rubber cap.
            var align=left?TextAnchor.MiddleLeft:TextAnchor.MiddleRight;
            float x=left?r.x+14:r.x+3,edge=left?1:ScreenW-5;
            Color ink=!enabled?inactive:focus||live?tint:plotText;
            if(i==8&&operatorPage&&!enabled)
            {
                // A disabled trigger carries one readable inhibition cue.
                // The adjacent system row gives the precise cause. Keep
                // CEASE and an authorized launch on the normal live path.
                Tile(r.x+3,r.center.y-18,r.width-5,36,new Color32(68,44,21,240));
                Tile(edge,r.center.y-18,4,36,deckOrange);
                TypeAt(x,r.center.y,101,note=="LOW AMMO"?note:"INHIBIT",deckOrange,21,align,true);
                return;
            }
            if(focus&&enabled)
            {
                Tile(edge, r.center.y-16,4,32,tint);
                Tile(left?1:ScreenW-14,r.center.y-1,13,2,tint);
            }
            else Tile(edge,r.center.y-6,4,12,live?tint:plotLine);
            TypeAt(x,r.center.y-(note.Length==0?0:8),101,label,ink,16,align,true);
            if(note.Length!=0)TypeAt(x,r.center.y+11,101,note,live?tint:enabled?deckGrey:inactive,12,align,true);
        }
        // The hull number in the header identifies our own station. This
        // short identifier follows the selected report across all three views.
        static uint namedContact;
        static Unit namedUnit;
        static bool namedOwn;
        static string namedLabel,namedShort;
        static string MarkedName(Unit u,bool compact=false)
        {
            if(!u)return "POINT";
            uint id=u.persistentID.Id;
            bool own=u is Missile m&&DirectThreat(m);
            if(namedUnit!=u||namedContact!=id||namedLabel==null||own!=namedOwn)
            {
                namedUnit=u;namedContact=id;namedOwn=own;
                string tag="  #"+id.ToString("000");
                var name=TrackName(u);
                namedLabel=Fit(name,Mathf.Max(6,21-tag.Length))+tag;
                namedShort=Fit(name,Mathf.Max(5,17-tag.Length))+tag;
            }
            return compact?namedShort:namedLabel;
        }
        static void PlotMark()
        {
            PlotRounds();
            for(int i=1;i<targets.Count;i++)
            {
                if(!Report(mine,targets[i],out var at))continue;
                var m=ToChart(at);
                if(!chart.Contains(m))continue;
                m.x=Mathf.Clamp(m.x,chart.x+10,chart.xMax-10);
                m.y=Mathf.Clamp(m.y,chart.y+10,chart.yMax-10);
                Corners(m,8,8,5,deckOrange,2);
                PaintReceipt(targets[i],m);
            }
            var op=mine.Order;
            if(op==null)return;
            if(op.Contact!=0)
            {
                if(op.Lost||!Report(mine,op.Track,out var observed))return;
                op.Mark=observed.ToGlobalPosition();
            }
            var p=ToChart(op.Mark.ToLocalPosition());
            if(!chart.Contains(p))return;
            p.x=Mathf.Clamp(p.x,chart.x+11,chart.xMax-11);
            p.y=Mathf.Clamp(p.y,chart.y+11,chart.yMax-11);
            Color32 bracket=mine.Signal==VehicleSignal.Ready?deckGreen:deckOrange;
            for(int side=-1;side<=1;side+=2)
            {
                float x=p.x+side*10,y=p.y+side*10;
                Tile(x-1,p.y-10,2,20,bracket);
                Tile(p.x-10,y-1,6,2,bracket);
                Tile(p.x+4,y-1,6,2,bracket);
            }
            PaintReceipt(op.Track,p);
            if(!op.Track){Tile(p.x-3,p.y-1,6,2,deckOrange);Tile(p.x-1,p.y-3,2,6,deckOrange);}
        }
        static void DataRow(int row,string label,string value,Color tint,int size=18)
        {
            float y=46+57*row;
            Tile(478,y,212,1,plotLine);
            TypeAt(483,y+14,203,label,deckGrey,12,TextAnchor.MiddleLeft,true);
            TypeAt(483,y+37,203,value,tint,size,TextAnchor.MiddleLeft,true);
        }
        static void SupplyRow(int row)
        {
            bool cycling=ReloadProgress(mine,out var fraction,out var left);
            DataRow(row,cycling?"RELOAD   /   "+CycleLabel(left):LaserStation(mine)?"EMITTER":"LOADED   /   RESERVE",
                mine.Weapons?StoreState():"—",mine.Weapons&&mine.Loaded==0?deckOrange:plotText,20);
            if(!cycling)return;
            float y=46+57*row+50;
            Tile(483,y,203,4,plotLine);
            Tile(483,y,203*fraction,4,deckOrange);
        }
        static string PowerLabel(bool compact=false)
        {
            if(mine.ParkBrake)return compact?"PARK":"PARK BRAKE";
            if(!mine.Helm)
            {
                if(CanRoute)return compact?"AI":"AI DRIVER";
                return compact?"CREW":"CREW DRIVE";
            }
            if(mine.Input.AutoDrive)return compact?"AI":"AI DRIVE";
            return mine.Input.Brake?"BRAKING":"MANUAL";
        }
        // A dedicated gunner owns selection. Repeat the channel in the
        // commander's cabin without changing either crew member's authority.
        // Observer poses carry the store index but never private ammo counts.
        static Station FeedSeat(Station viewer)
        {
            if(viewer.Weapons||!viewer.Ground)return viewer;
            if(Host)
            {
                foreach(var crew in active)
                    if(crew.Unit==viewer.Unit&&crew.Weapons&&(crew.Role==VehicleSeat.Gunner||crew.Role==VehicleSeat.Commander))return crew;
            }
            else
            {
                foreach(var crew in observers.Values)
                    if(crew.Unit==viewer.Unit&&crew.Weapons&&(crew.Role==VehicleSeat.Gunner||crew.Role==VehicleSeat.Commander)&&
                        Time.unscaledTime-crew.Last<=.6f)return crew;
            }
            return viewer;
        }
        static bool SupplyCurrent=>mine.Door||mine.Input.Weapon==mine.SupplySlot;
        static string StoreState()=>LaserStation(mine)?LaserState(mine):!SupplyCurrent?"--  /  --":
            mine.Loaded.ToString("00")+"  /  "+mine.Reserve.ToString("00");
        static void CrewStatus()
        {
            DataRow(0,"CHASSIS   /   "+Bearing(Heading(mine.Unit.transform.forward)),Speed(mine).ToString("0")+" KM/H",plotText,21);
            DataRow(1,"MOBILITY",Handling(mine.Ground)?"RAMP LOCK":PowerLabel(),mine.ParkBrake?deckOrange:phosphor);
            var channel=FeedSeat(mine);
            DataRow(2,"SIGHT   /   "+Bearing(RingBearing(channel)),Fit(Armament(channel),20),plotText,16);
            if(channel!=mine)DataRow(3,"CREW STORE   /   "+(channel.Input.Weapon+1)+" OF "+channel.Mounts.Length,
                Title(channel.Role),phosphor,16);
            else SupplyRow(3);
            DataRow(4,"GUNNER",mine.Mounts.Length==0?"N/A":Indicator(mine),Status(mine),16);
            DataRow(5,"MAP WIDTH",Distance(span),phosphor);
        }
        static void FireStatus()
        {
            var op=mine.Order;
            bool lost=op!=null&&op.Contact!=0&&(op.Lost||!Report(mine,op.Track,out _));
            string name=op==null?"NO MARK":lost?"TRACK LOST":op.Track?
                MarkedName(op.Track):"GROUND POINT";
            var radar=AirDesk?LinkedRadar(mine,CurrentMount):null;
            string source=AirDesk?radar?LiveRadar(radar)?"RADAR + LINK":"SENSOR HOLD":"DATALINK":
                CurrentMount?.Missile==true?"GUIDED":"GUN";
            if(!lost&&op?.Track is Missile incoming)
            {
                if(DirectThreat(incoming))source="TARGETS US";
                else if(VcsDatalink.Approaching(incoming,mine.Unit,op.Mark.ToLocalPosition()))source="NEAR PASS?";
            }
            DataRow(0,source+"   /   "+Distance(Envelope),name,lost?deckRed:op==null?deckGrey:plotText,16);
            var d=op==null||lost?Vector3.zero:op.Mark.ToLocalPosition()-mine.Unit.transform.position;
            DataRow(1,"RANGE   /   BEARING",op==null||lost?"—":Distance(d.magnitude)+"   "+Bearing(Heading(d)),phosphor);
            if(AirDesk&&op?.Track is Missile missile&&!lost)
                DataRow(2,"THREAT   /   SPEED",missile.speed.ToString("0")+" M/S",deckOrange);
            else if(AirDesk&&!lost&&op?.Track is Aircraft craft&&CurrentMount?.Weapon&&CurrentMount.Weapon.info)
            {
                var cell=FiringPort(CurrentMount);
                float distance=cell?(op.Mark.ToLocalPosition()-FiringOrigin(CurrentMount,cell)).magnitude:d.magnitude;
                float floor=MinimumHeight(CurrentMount.Weapon.info.targetRequirements,distance);
                DataRow(2,"AGL   /   MIN NOW",craft.radarAlt.ToString("0")+" M   /   "+Mathf.CeilToInt(floor)+" M",
                    craft.radarAlt<floor?deckOrange:plotText,16);
            }
            else if(AirDesk||op?.Track is Aircraft)DataRow(2,"ALTITUDE   /   ASL",op==null||lost?"—":op.Mark.y.ToString("0")+" M",plotText);
            else if(SurfaceDesk)
                DataRow(2,"TURRET   /   HULL",Bearing(RingBearing(mine))+"   "+Bearing(Heading(mine.Unit.transform.forward)),plotText,16);
            else if(CurrentMount?.Missile==true&&CurrentMount.Weapon&&CurrentMount.Weapon.info)
            {
                var limits=CurrentMount.Weapon.info.targetRequirements;
                DataRow(2,"LAUNCH RANGE",Distance(Mathf.Max(10,limits.minRange))+" – "+Distance(limits.maxRange),plotText,16);
            }
            else
            {
                string area="—";
                if(op!=null&&!lost&&CurrentMount?.Weapon is Gun g&&g.info.muzzleVelocity>1)
                {
                    float spread=1.2f*Mathf.Abs(F.Get<float>(g,"bulletSpread"))*d.magnitude/g.info.muzzleVelocity;
                    area="~"+Mathf.Max(1,Mathf.CeilToInt(spread))+" M";
                }
                DataRow(2,"EST. DISPERSION",area,plotText);
            }
            string store=Armament(mine);
            if(CurrentMount?.Weapon&&CurrentMount.Weapon.info)
            {
                var full=CurrentMount.Weapon.info.weaponName;
                if(!string.IsNullOrEmpty(full)&&full.Length<=18)store=full.ToUpperInvariant();
            }
            DataRow(3,"STORE   "+(mine.Input.Weapon+1)+" / "+mine.Mounts.Length,Fit(store,19),plotText,16);
            SupplyRow(4);
            var s=mine.Input.AutoGun?"AI GUNNER":op==null?"SELECT MARK":lost?"TRACK LOST":Indicator(mine);
            if(ArtilleryDesk&&!MultipleMissiles&&SalvoStatus(op,lost,s))return;
            if(volleyActive)
            {
                string count=volleyFired+" FIRED"+(volleySkipped>0?"  /  "+volleySkipped+" SKIPPED":"  /  "+VolleyLeft+" LEFT");
                DataRow(5,count,awaitingShot?"CONFIRMING":s,Status(mine),16);
                return;
            }
            if(targets.Count>1)
            {
                DataRow(5,targets.Count+" SELECTED",s,Status(mine),16);
                return;
            }
            DataRow(5,"FIRE CONTROL",s,lost?deckRed:op==null?deckOrange:Status(mine),21);
        }
        static void DriveInstruments()
        {
            const float cx=302;
            float speed=Speed(mine);
            float hull=Heading(mine.Unit.transform.forward);
            float tilt=Vector3.Dot(mine.Unit.transform.forward,Vector3.up);
            float reference=Mathf.Floor(hull/5)*5;
            for(int i=-13;i<=13;i++)
            {
                float a=reference+5*i;
                float px=cx+Mathf.DeltaAngle(hull,a)*2.65f;
                if(Mathf.Abs(px-cx)>155)continue;
                bool major=Mathf.Abs(a%30)<.01f;
                Tile(px,72,major?2:1,major?17:8,major?phosphor:plotLine);
                if(major)CenterAt(px,60,48,Bearing(a),phosphor,14);
            }
            Tile(cx-1,78,2,18,deckOrange);
            CenterAt(cx,116,194,Bearing(hull),phosphor,25);
            CenterAt(cx,207,301,Mathf.Abs(speed).ToString("00"),plotText,87);
            CenterAt(cx,270,240,(speed<-.8f?"REV   /   ":speed>.8f?"FWD   /   ":"")+"KM/H",deckGrey,18);
            Tile(cx-143,310,286,3,plotLine);Tile(cx-1,298,2,25,plotText);
            float steering=mine.Manual?mine.Input.Turn:0;
            Tile(cx+137*steering-4,304,8,15,phosphor);
            CenterAt(cx,337,276,mine.Manual?"STEERING":"DRIVER   /   AUTO",phosphor,14);
            CenterAt(cx,373,307,PowerLabel(),mine.ParkBrake?deckOrange:plotText,22);
            DataRow(0,mine.Limiter==0?"DRIVE":"DRIVE   /   LIM "+LimitText,Handling(mine.Ground)?"RAMP LOCK":PowerLabel(),Handling(mine.Ground)?deckOrange:phosphor);
            DataRow(1,"THROTTLE INPUT",mine.Manual?Mathf.RoundToInt(mine.Input.Throttle*100)+" %":"—",plotText,21);
            DataRow(2,"HULL PITCH",(Mathf.Asin(Mathf.Clamp(tilt,-1,1))*Mathf.Rad2Deg).ToString("+0.0;-0.0;0.0")+"°",plotText);
            if(systems.Seats>0)DataRow(3,"PASSENGERS   /   CAPACITY",systems.Riders+" / "+systems.Seats+"   "+(systems.Interlock?"LOCK":systems.RampText),systems.Interlock?deckOrange:phosphor,16);
            else DataRow(3,"ROLE",systems.Role,phosphor);
            if(systems.Service!=null)DataRow(4,systems.Service,systems.Store,plotText);
            else if(systems.Sensor)DataRow(4,"RADAR",systems.RadarState,plotText);
            else if(mine.Mounts.Length!=0)DataRow(4,"TURRET",mine.Role==VehicleSeat.Driver?TurretOwner():Indicator(mine),plotText,16);
            else DataRow(4,"HULL ROLL",Pitch(mine.Unit.transform.right),plotText);
            DataRow(5,"DESTINATION",systems.Route,phosphor,16);
        }
        static void ScreenPlate()
        {
            Rect r=Face();
            var cursor=console&&(transition>.97f||reaching)?CursorPoint(r):new Vector2(-1,-1);
            string page=systemsPage?systemsTab==0?"SYSTEMS":systemsTab==1?"MOBILITY":DetailTitle:operatorPage?AirDesk?"AIR DEFENCE":SurfaceDesk?"DIRECT FIRE":systems?.Role=="MLRS"?"MLRS":"ARTILLERY":drivePage?"DRIVE":"NAVIGATION";
            TypeAt(126,21,330,page+"   /   "+PlatformName(),phosphor,16,TextAnchor.MiddleLeft,true);
            TypeAt(468,21,225,"#"+mine.Unit.persistentID.Id+"    "+Title(mine.Role),plotText,14,TextAnchor.MiddleRight,true);
            Tile(122,7,1,398,plotLine);Tile(697,7,1,398,plotLine);
            Tile(126,36,566,1,plotLine);Tile(126,392,566,1,plotLine);
            if(systemsPage)DrawSystemPage();
            else if(drivePage)DriveInstruments();
            else
            {
                Chart(cursor);
                if(operatorPage)FireStatus();else CrewStatus();
            }
            for(int i=0;i<switches.Length;i++)Legend(i);
            bool canBrake=BrakeAuthority;
            bool turret=mine.Weapons&&mine.Mounts.Length!=0;
            string weaponControl=mine.Mounts.Length==0?"GUN   /   N/A":!turret?"GUN   /   CREW":
                mine.Input.AutoGun?"GUN   /   AUTO":"GUN   /   MANUAL";
            CenterAt(116,411,206,!canBrake?"BRAKE   /   CREW":Handling(mine.Ground)?"BRAKE   /   LOCK":mine.ParkBrake?"BRAKE   /   HOLD":"BRAKE   /   FREE",mine.ParkBrake?deckOrange:canBrake?phosphor:inactive,13);
            CenterAt(704,411,216,weaponControl,turret?phosphor:inactive,13);
            string hint=systemsPage?SystemHint():operatorPage?mine.Order==null?AirDesk?missilePicture?"MISSILE   /   NEXT OR SELECT":"SELECT AIR TRACK":FreePick?"MARK TRACK OR GROUND":SurfaceDesk?"SELECT TRACK":"SELECT GROUND TRACK":
                "FIRE OR HAND OFF TO SIGHT":
                drivePage?"NAV   /   VIEW MAP":!CanMarkRoute?"CONTACT   /   SIGHT":
                mine.ParkBrake?"PARK   /   RELEASE TO MOVE":"GROUND   /   AUTO DRIVE";
            if(operatorPage&&ArtilleryDesk)hint=SalvoHint(hint);
            if(operatorPage&&HeldStore&&mine.Order!=null&&!mine.Order.Lost)
                hint=heldFireCard!=0?"RELEASE TO STOP":"HOLD FIRE KEY OR USE SIGHT";
            if(operatorPage&&targets.Count>1)
                hint=volleyActive?"X   CANCEL   /   "+VolleyLeft+" LEFT":
                    Time.unscaledTime<receiptsUntil&&rippleMarks.Count!=0?"SOLID  FIRED    /    SPLIT  SKIPPED":
                    MultipleMissiles?"SPACE   ONE PER TARGET":"HOLD SPACE   /   NEXT ON KILL";
            else if(operatorPage&&!ArtilleryDesk&&mine.Order!=null&&!mine.Order.Lost)hint="SPACE   FIRE     /     X   CLEAR";
            if(operatorPage&&mine.Order!=null&&!volleyActive&&mine.Order.Salvo?.Running!=true&&
                !Available(8)&&Time.unscaledTime>=receiptsUntil)
                hint=mine.Order.Lost?"X   CLEAR TRACK":"X   CLEAR MARK";
            if(VcsInterface.Tips&&!console&&mine.Order==null&&Time.unscaledTime-lastSeat<3.6f)
                hint=VcsInterface.KeyText+"  COMMANDS     ALT  REACH     F  FOCUS";
            bool dial=cabHover==-4||cabHover==-5;
            if(dial)hint=(cabHover==-4?"BACKLIGHT   ":"CABIN   ")+(cabHover==-4?brightness:illumination)+" / 6     SCROLL";
            bool notice=!dial&&Time.unscaledTime<Vcs.Until&&!string.IsNullOrEmpty(Vcs.Notice);
            CenterAt(410,411,370,notice?Fit(Vcs.Notice,42):hint,notice?deckOrange:deckGrey,notice?12:13);
        }
    }
}
