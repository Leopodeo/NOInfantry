using System;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static partial class VcsHud
    {
        static Color Ink=>VcsInterface.P.Ink;
        static Color Wash=>VcsInterface.P.Panel;
        static Color Line=>VcsInterface.P.Line;
        static Color Bright=>VcsInterface.P.Text;
        static Color Soft=>VcsInterface.P.Dim;
        static Color Mint=>VcsInterface.P.Key;
        static Color Amber=>VcsInterface.P.Signal;
        static readonly Color Danger=new Color32(255,113,88,255);
        static GUIStyle style;
        static float w,h;
        // Compose in the current HUD space. Unity's screen-space helper
        // offsets the pivot twice when UI scale differs from one.
        internal static void Rotate(float degrees,Vector2 pivot)
        {
            var c=new Vector3(pivot.x,pivot.y,0);
            GUI.matrix=GUI.matrix*Matrix4x4.TRS(c,Quaternion.Euler(0,0,degrees),Vector3.one)*Matrix4x4.Translate(-c);
        }
        static void Box(float x,float y,float a,float b,Color c)
        {
            GUI.color=c; GUI.DrawTexture(new Rect(x,y,a,b),Texture2D.whiteTexture);
        }
        static void Text(float x,float y,float width,string str,Color c,int size=14,
            TextAnchor align=TextAnchor.MiddleLeft,bool bold=false)
        {
            style.fontSize=size;style.alignment=align;
            style.fontStyle=bold?FontStyle.Bold:FontStyle.Normal;
            style.normal.textColor=c;
            GUI.color=Color.white;
            GUI.Label(new Rect(x,y-size*.5f-3,width,size+6),str,style);
        }
        static void Center(float mid,float y,string str,Color c,int size=14)=>
            Text(mid-310,y,620,str,c,size,TextAnchor.MiddleCenter,true);
        internal static string RoleName(Member m)=>VcsRecoilless.Gunner(m)?"VR-96 gunner":CannonRules.IsGun(m.Weapon)?"120 mm gunner":RoleName(m.Role);
        internal static string RoleName(Role r)=>r switch
        {
            Role.MachineGun=>"Machine gunner",Role.AntiTank=>"Anti-tank",Role.Manpads=>"Air defence",
            Role.LightMachineGun=>"Automatic rifle",Role.Rifle=>"Rifleman",Role.GuidedAntiTank=>"Guided AT",
            _=>r.ToString()
        };
        static string Order(Squad s,out string destination)
        {
            destination="No waypoint";
            if(s.Mode!=SquadMode.Ground)
            {
                if(new PersistentID{Id=s.CarrierId}.TryGetUnit(out var unit)&&unit)
                    destination=unit.definition.unitName;
                if(s==VcsLink.Local&&VcsJourney.Tracking)
                {
                    destination=VcsJourney.Relative();
                    return VcsJourney.Transit?"TRANSIT":VcsJourney.Alert?"CHECK LZ":VcsJourney.Phase;
                }
                if(s.Mode==SquadMode.Paradropping)return s.Flight?.RopeMode==true?"FAST ROPE":"PARADROP";
                return s.Mode==SquadMode.Carried?"ABOARD":s.Mode.ToString().ToUpperInvariant();
            }
            if(s.GroundPickupCarrier||s.F7PickupAircraft)return "PICKUP";
            if(VcsFollow.Active(s))
            {
                int caller=VcsLink.ControlledMember(s);
                destination=s==VcsLink.Local?"On you":caller>=0?"On soldier "+(caller+1):"On squad";
                return "FOLLOW";
            }
            var points=VcsOrders.DisplayRoute(s);
            bool moving=s.Server?s.HasDestination:s.RemoteHasDestination;
            if(points.Length!=0||s.Server&&moving)
            {
                var goal=points.Length!=0?points[0]:s.Destination;
                var d=goal.ToLocalPosition()-(s==VcsLink.Local?VcsLink.Feet:s.transform.position);
                d.y=0;
                destination=Estimate(s.Vehicle,goal,d,s.WalkingSpeed)+(points.Length>1?"  +"+(points.Length-1):"");
                return VcsOrders.IsRally(s,goal)?"REGROUP":"MOVE";
            }
            if(moving){destination="En route";return "MOVE";}
            return s.AutonomousObjectives?"OBJECTIVES":"HOLD";
        }
        static Color FocusRow=>VcsInterface.P.Select;
        static Color PanelEdge=>VcsInterface.P.Line;
        static void Vital(float x,float y,float width,Member member)
        {
            bool wounded=VcsMedical.Down(member);
            float hp=member?.Part?Mathf.Clamp01(member.Part.hitPoints*.01f):0;
            Box(x,y,width,4,Line);
            if(hp>0)Box(x,y,Mathf.Max(2,width*hp),4,wounded||hp<=.3f?Danger:hp<.65f?Amber:Mint);
            for(int i=1;i<4;i++)Box(x+width*i*.25f,y,1,4,Ink);
        }
        // Draw and hit-test in the same HUD space. Preserve map input and
        // never send a member request directly from an IMGUI repaint.
        const float RosterHeader=60, RosterFooter=28;
        static Rect RosterBounds(int count,bool map,out float step)
        {
            float scale=VcsDismount.Scale, sw=Screen.width/scale, sh=Screen.height/scale;
            step=Mathf.Min(26,Mathf.Floor((sh-202)/Mathf.Max(1,count)));
            float height=RosterHeader+RosterFooter+count*step;
            const float wide=392;
            return new Rect(Mathf.Round(map?(sw-wide)*.5f:sw*.034f),Mathf.Round((sh-height)*.5f),wide,height);
        }
        internal static int RosterSlot(int count,Vector3 position)
        {
            var r=RosterBounds(count,false,out float step);
            var point=new Vector2(position.x,Screen.height-position.y)/VcsDismount.Scale;
            int slot=Mathf.FloorToInt((point.y-r.y-RosterHeader)/step);
            return r.Contains(point)&&slot>=0&&slot<count?slot:-1;
        }
        static void Panel(Squad s,bool map)
        {
            int leader=VcsRules.Leader(s),n=s.Members.Length,down=VcsMedical.Count(s);
            var r=RosterBounds(n,map,out float step);
            float x=r.x,y=r.y,wid=r.width;
            VcsInterface.Surface(r,.98f);
            string title=s.Spec.Name.Replace("Infantry ","");
            Text(x+12,y+15,wid-134,title,Bright,title.Length>28?13:15,TextAnchor.MiddleLeft,true);
            Text(x+wid-120,y+15,108,$"{Mathf.Max(0,s.AliveCount-down)} / {n}   Active",down>0?Amber:Soft,12,TextAnchor.MiddleRight,true);
            string order=Order(s,out var dest);
            bool passenger=s==VcsLink.Local&&VcsJourney.Tracking;
            string state=s.Combat.UnderFire?"In contact":s.HoldFire?"Hold fire":s.DugIn?"Dug in":
                passenger?TripHint():s.WalkingSpeed>.1f?"Moving":"";
            Text(x+12,y+31,148,order,Mint,12,TextAnchor.MiddleLeft,true);
            if(dest!="No waypoint")Text(x+155,y+31,wid-167,dest,Soft,12,TextAnchor.MiddleRight);
            if(!string.IsNullOrEmpty(state))Text(x+12,y+47,wid-24,state,s.Combat.UnderFire||s.HoldFire?Amber:Soft,12);
            Box(x+10,y+RosterHeader-2,wid-20,1,Line);
            y+=RosterHeader;
            for(int j=0;j<n;j++,y+=step)
            {
                var m=s.Members[j];bool live=m.Part&&m.Part.hitPoints>0&&!m.Model.Dead;
                bool eligible=VcsRules.Eligible(s,j),here=s==VcsLink.Local&&VcsLink.Index==j;
                bool focused=!map&&j==Vcs.CursorIndex;
                var wound=VcsMedical.Patient(m);
                if(focused)Box(x,y,wid,step,FocusRow);
                if(focused||here)Box(x,y,2,step,focused?Mint:Soft);
                float mid=y+step*.5f;
                Text(x+11,mid,20,(j+1).ToString(),eligible?Mint:Soft,12,TextAnchor.MiddleLeft,true);
                string role=RoleName(m);
                Text(x+32,mid,114,role,live?Bright:Soft,role.Length>15?12:13,TextAnchor.MiddleLeft,here);
                if(leader==j)Text(x+141,mid,18,"★",Amber,12,TextAnchor.MiddleCenter);
                string equipment=live?VcsKit.Name(m,VcsKit.Available(m,1)?(byte)1:VcsKit.Default(m)):"";
                Text(x+165,mid,106,equipment,Soft,equipment.Length>15?10:12);
                Vital(x+272,mid-1,36,m);
                string status=!live?VcsMedicalEvac.Absence(m):wound!=null?"Down "+wound.Seconds+"s":here?"You":
                    VcsLink.Active(s,j)?"Player":!eligible?"Assigned":VcsMedical.Treating(m)?"Treating":leader==j?"Lead":"";
                Text(x+310,mid,70,status,!live?Danger:wound!=null?Amber:here?Mint:Soft,12,TextAnchor.MiddleRight,here);
            }
            Box(x+10,y+1,wid-20,1,Line);
            string hint=map?(VcsManifest.Current==null?"E   Join leader":ManifestKey())+"       Tab   Close":VcsPad.Last?"D-pad   Select      A   Switch       View   Close":
                "Click or Enter   Switch       Tab   Close       "+VcsInterface.KeyText+"   Orders";
            Text(x+12,y+14,wid-24,hint,Soft,12);
        }
        static string TripHint()=>VcsJourney.Alert?VcsJourney.Phase:VcsJourney.Transit?"Existing route":
            VcsJourney.Direct?VcsJourney.Ready?"Exit ready":"Crew preparing exit":
            VcsJourney.StandBy?"Stand by for exit":
            VcsJourney.Phase=="PARADROP"||VcsJourney.Phase=="FAST ROPE"?"Crew deployment":"Automatic exit";

        static string FlightHint(Squad s,string fallback)
        {
            int index=VcsLink.Index;
            if(VcsTransit.Supported&&(s.Mode==SquadMode.Deploying||s.Mode==SquadMode.Boarding))
            {
                string move=VcsPad.Last?"LS":"WASD",act=VcsPad.Last?"X":"F";
                if(VcsTransit.TowardsSeat(s,index))return move+"    Keep walking to your seat";
                if(VcsTransit.Walking(s,index))
                {
                    if(s.Mode==SquadMode.Boarding&&VcsTransit.Cabin(s,index))return move+"    Walk aisle       "+act+"    Sit";
                    return (s.Mode==SquadMode.Boarding?"Walk to open door":"Walk out")+"       "+act+"    Auto";
                }
                if(s.Mode==SquadMode.Deploying)return move+"    Walk out or wait for auto exit";
                if(s.Boarding?.Phases!=null&&(uint)index<s.Boarding.Phases.Length)
                    return s.Boarding.Phases[index]==4?act+"    Stand       Waiting for squad":move+"    Walk aboard or wait to board";
            }
            if(s.Mode==SquadMode.Boarding&&s.Boarding?.Phases!=null&&(uint)index<s.Boarding.Phases.Length)
                return s.Boarding.Phases[index] switch
                {
                    1=>"Waiting at the door",
                    2 or 3 or 5=>"Moving inside",
                    4=>"Seated, waiting for squad",
                    _=>"Moving to the transport"
                };
            if(s.Mode==SquadMode.Deploying&&s.Deployment?.ReleaseTimes!=null&&
               (uint)index<s.Deployment.ReleaseTimes.Length)
                return s.Deployment.Outside(index)?"Outside":
                    VcsView.Seated?"Waiting for your turn":"Moving to the exit";
            var flight=s.Flight;
            if(s.Mode!=SquadMode.Paradropping||flight?.Members==null||
                (uint)VcsLink.Index>=flight.Members.Length)return fallback;
            var m=flight.Members[index];
            if(m==null)return fallback;
            switch(m.Phase)
            {
                case FlightPhase.Waiting:return m.CabinSpeed<.1f?"Waiting for your turn":
                    flight.RopeMode?"Moving to the rope":"Moving to the door";
                // The live descent readout already identifies each phase.
                case FlightPhase.Roping:
                case FlightPhase.Falling:
                case FlightPhase.Chute:return "";
                case FlightPhase.Landing:return "Touchdown";
                case FlightPhase.Assembling:
                case FlightPhase.Ready:return "Forming up";
                default:return fallback;
            }
        }
        static void RideCaption(float x,float y,float width,string text,Color color,int size,
            TextAnchor align=TextAnchor.MiddleLeft,bool bold=true)
        {
            if(string.IsNullOrEmpty(text))return;
            while(size>11&&TypeWidth(text,size,bold)>width)size--;
            Caption(x,y,width,text,color,size,align,bold);
        }
        static void TransportPanel(string title,string state,string value,string detail,string note,Color accent,bool airborne=false)
        {
            bool tracking=VcsJourney.Tracking;
            bool activity=airborne||tracking||state!="Aboard"&&state!="Parked";
            bool detailed=activity||VcsInterface.Section||Time.unscaledTime-seatReminder<3.25f;
            if(!detailed&&VcsInterface.Quiet)return;
            bool extra=detailed&&!string.IsNullOrEmpty(note)&&(airborne||VcsInterface.Section||
                VcsJourney.Alert||VcsJourney.StandBy||VcsJourney.Direct);
            float edge=w-Edge,y=h-Edge-10;
            string heading=airborne?title+"     "+state:state;
            if(!airborne&&detailed&&!string.IsNullOrEmpty(note))extra=true;
            float width=TypeWidth(value,18);
            if(detailed)width=Mathf.Max(width,TypeWidth(heading,13)+16+TypeWidth(detail,13,false));
            if(extra)width=Mathf.Max(width,TypeWidth(note,12));
            width=Mathf.Clamp(width,72,285);
            float pad=8+width*.112f;
            float rise=extra?55:detailed?37:16;
            ShadeUnder(edge-width-pad,y-rise,width+pad*2,rise+18,.77f);
            RideCaption(edge-width,y,width,value,Bright,18,TextAnchor.MiddleRight);
            if(detailed)
            {
                float head=Mathf.Min(width*.68f,TypeWidth(heading,13));
                RideCaption(edge-width,y-22,head,heading,accent,13);
                RideCaption(edge-width+head+9,y-22,width-head-9,detail,Soft,13,TextAnchor.MiddleRight,false);
            }
            if(extra)RideCaption(edge-width,y-40,width,note,Bright,12,TextAnchor.MiddleRight);
        }
        static void Journey(Squad s,string range)
        {
            if(Vcs.Roster||VcsTransport.Menu)return;
            int index=VcsLink.Index;
            LandingZoneMarker(s,index);
            if(VcsPassengerTerminal.Visible)return;
            if(seatVehicle!=s.CarrierId){seatVehicle=s.CarrierId;seatReminder=Time.unscaledTime;}
            if(s.Mode==SquadMode.Paradropping&&s.Flight?.Members!=null&&(uint)index<s.Flight.Members.Length)
            {
                var m=s.Flight.Members[index];
                if(m==null||!s.Members[index].Part)return;
                if(m.Phase==FlightPhase.Roping||m.Phase==FlightPhase.Falling||m.Phase==FlightPhase.Chute)
                {
                    var foot=s.Members[index].Part.transform.position;
                    var velocity=s.transform.TransformDirection(m.Velocity);
                    bool ground=Physics.Raycast(foot+Vector3.up*.15f,Vector3.down,out var hit,20000f,
                        PhysicsLayers.StaticsMask|PhysicsLayers.WaterMask,QueryTriggerInteraction.Ignore);
                    string height=ground?$"{Mathf.Max(0,hit.distance-.15f):0} m AGL":"-- m AGL";
                    string descent=velocity.y>0?$"{velocity.y:0.0} m/s up":$"{-velocity.y:0.0} m/s down";
                    int clear=0;
                    foreach(var drop in s.Flight.Members)
                        if(drop!=null&&drop.Phase!=FlightPhase.Waiting&&drop.Phase!=FlightPhase.Dead)clear++;
                    bool rope=m.Phase==FlightPhase.Roping;
                    bool guided=!rope&&s.Flight.JumpMode!=0;
                    string kind=rope?"Fast rope":guided?"Guided chute":"Straight chute";
                    string line=m.Phase==FlightPhase.Falling?"Free fall":rope?"Descending":"Canopy";
                    string assist=guided&&m.Phase==FlightPhase.Chute?(VcsPad.Last?"LS   Guide     Release for auto":"WASD   Guide     Release for auto"):
                        $"{clear} of {s.AliveCount} clear of aircraft";
                    TransportPanel(kind,line,height,descent,assist,Mint,true);
                    return;
                }
                if(m.Phase!=FlightPhase.Waiting)return;
            }
            if(s.CarrierId==0||!new PersistentID{Id=s.CarrierId}.TryGetUnit(out var u)||!u||!u.definition)return;
            bool tracking=VcsJourney.Tracking;
            var a=u as Aircraft;var v=u as GroundVehicle;
            var body=a?a.rb:v?v.rb:null;
            string motion=body?$"{body.linearVelocity.magnitude*3.6f:0} km/h":"";
            if(a)motion+=$"     {Mathf.Max(0,a.radarAlt):0} m AGL";
            if(tracking)
            {
                var delta=VcsJourney.Point.ToLocalPosition()-u.transform.position;
                int bearing=TacticalRules.Bearing(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg);
                string fix=VcsJourney.Transit?"WP":a?"LZ":"Stop";
                string state=fix+(delta.x*delta.x+delta.z*delta.z<4?"   Here":$"   {bearing:000}°");
                bool attention=VcsJourney.Alert||VcsJourney.StandBy&&!VcsJourney.Ready;
                var crew=VcsManifest.CrewName(u);
                float x=w-Edge-285,y=h-Edge-10;
                var color=attention?Amber:Mint;
                ShadeUnder(x-24,y-73,333,91,.79f);
                RideCaption(x,y-59,285,VcsManifest.VehicleName(u),Bright,13,TextAnchor.MiddleRight);
                RideCaption(x,y-41,164,crew,Soft,12,TextAnchor.MiddleLeft,false);
                RideCaption(x+168,y-41,117,VcsJourney.Phase,color,12,TextAnchor.MiddleRight);
                RideCaption(x,y-22,95,state,color,13);
                RideCaption(x+100,y-22,185,motion,Soft,13,TextAnchor.MiddleRight,false);
                RideCaption(x,y,285,range,Bright,17,TextAnchor.MiddleRight);
                return;
            }
            string stage=s.Mode==SquadMode.Boarding?"Boarding":s.Mode==SquadMode.Deploying?"Exit":
                s.Mode==SquadMode.Paradropping?"Staging":VcsJourney.AtRest?"Parked":"Aboard";
            string note=s.Mode==SquadMode.Carried?VcsManifest.CrewName(u):
                s.Mode==SquadMode.Boarding?"Boarding in progress":
                s.Mode==SquadMode.Paradropping?"Wait for release":"Squad disembarking";
            TransportPanel(null,stage,motion,VcsManifest.VehicleName(u),note,Mint);
        }
        static float CabinHint(float x,float y,string key,string action,bool ready,bool draw)
        {
            if(string.IsNullOrEmpty(key)||string.IsNullOrEmpty(action))return 0;
            float cap=Mathf.Max(22,TypeWidth(key,13)+12),label=TypeWidth(action,15)+6;
            if(draw)
            {
                Box(x,y-10,cap,20,ready?Mint:new Color(.83f,.90f,.78f,.95f));
                Text(x,y,cap,key,new Color(.038f,.066f,.055f),13,TextAnchor.MiddleCenter,true);
                RideCaption(x+cap+8,y,label,action,ready?Mint:Bright,15);
            }
            return cap+label+24;
        }
        static void SeatActions()
        {
            if(!VcsDismount.InSeat||VcsDismount.Pointer||VcsCommand.Busy||VcsPad.Wheel||VcsTactical.Open)return;
            var a=new VcsDismount.Legend(VcsPad.Last);
            bool useful=Time.unscaledTime-seatReminder<5f&&VcsInterface.Tips;
            string primary=a.MainLive?a.MainKey:"";
            string secondary=a.OtherLive?a.OtherKey:"";
            string zone=a.RouteKey;
            float width=CabinHint(0,0,primary,a.MainAction,false,false)+
                CabinHint(0,0,secondary,a.OtherAction,false,false)+CabinHint(0,0,zone,"Set LZ",false,false);
            if(width>0)
            {
                float x=(w-width+16)*.5f,y=h-(VcsInterface.LiveControls?85:35);
                ShadeUnder(x-28,y-20,width+40,40,.87f);
                x+=CabinHint(x,y,primary,a.MainAction,a.Ready,true);
                x+=CabinHint(x,y,secondary,a.OtherAction,false,true);
                CabinHint(x,y,zone,"Set LZ",false,true);
            }
            if(VcsInterface.LiveControls)return;
            string help="";
            if(useful)
            {
                string walk=VcsTransit.Supported?(a.Pad?"X":"F")+(VcsTransit.Cabin(VcsLink.Local,VcsLink.Index)?"  Sit     ":"  Stand     "):"";
                help=walk+(a.Pad?"Y  Seats":VcsSettings.SeatLabel+"  Seats     Alt  Handset     U  Transport");
            }
            if(!a.Pad&&VcsJourney.OtherPilot)help+="     MMB  Ping cabin";
            if(!a.Pad&&VcsJourney.JumpOption)help+=(help.Length>0?"     ":"")+"P  Drop";
            if(help.Length>0)
            {
                float span=Mathf.Min(w-480,TypeWidth(help,12,false)+6);
                ShadeUnder((w-span)*.5f-16,h-74,span+32,26,.76f);
                RideCaption((w-span)*.5f,h-61,span,help,Soft,12,TextAnchor.MiddleCenter,false);
            }
        }

        static string ManifestKey()=>VcsManifest.Pending?Vcs.ReturnKey+"   Cancel request":
            VcsLink.Pending?"Joining squad":VcsManifest.Current==null?"Select a squad":
            !VcsManifest.Current.Takeable?VcsManifest.Current.Status:
            (VcsPad.Last?"A":"E")+(VcsManifest.Current.State==VcsManifest.Access.Ask?"   Request squad":"   Join squad");
        static void ManifestPanel(VcsManifest.Row row)
        {
            var cargo=row.Cargo;
            if(!cargo||!cargo.definition||!cargo.definition.unitPrefab||!VcsManifest.Carrier||!VcsManifest.Carrier.definition)return;
            var team=cargo.definition.unitPrefab.GetComponent<Squad>();
            if(!team||team.Members==null)return;
            int count=team.Members.Length,columns=count>12?2:1,rows=(count+columns-1)/columns;
            float width=columns==1?352:424;
            float x=(w-width)*.5f,y=112,step=Mathf.Min(25,(h-225)/Mathf.Max(rows,1));
            VcsInterface.Surface(new Rect(x,y,width,91+step*rows),.98f);
            Box(x,y,width,28,new Color(1,1,1,.065f));
            RideCaption(x+12,y+14,width-128,row.Name,Mint,15);
            RideCaption(x+width-111,y+14,99,count+" aboard",Bright,13,TextAnchor.MiddleRight);
            Box(x+12,y+27,81,1,Mint);
            string status="In cabin";
            if(VcsManifest.Carrier is Aircraft a)
                status=VcsAirMission.Plan(a,out _,out var phase)?phase:a.IsLanded()?"On ground":"In flight";
            RideCaption(x+12,y+41,width-162,VcsManifest.Carrier.definition.unitName,Soft,13,TextAnchor.MiddleLeft,false);
            RideCaption(x+width-147,y+41,135,status,Soft,12,TextAnchor.MiddleRight,false);
            Box(x+12,y+54,width-24,1,VcsInterface.P.Rule);
            y+=56;
            float col=(width-12)/columns;
            for(int i=0;i<count;i++)
            {
                float left=x+12+i/rows*col,mid=y+(i%rows+.5f)*step;
                RideCaption(left,mid,24,(i+1).ToString("00"),Mint,12);
                RideCaption(left+31,mid,col-42,RoleName(team.Members[i]),Bright,13,TextAnchor.MiddleLeft,false);
            }
            if(columns==2)Box(x+width*.5f,y+4,1,rows*step-8,VcsInterface.P.Rule);
            y+=rows*step;
            Box(x+12,y+2,width-24,1,VcsInterface.P.Rule);
            RideCaption(x+12,y+18,width-24,ManifestKey()+(VcsPad.Last?"       View   Close":"       Tab   Close")+
                (VcsManifest.Count>1?"       ←  →   Cycle":""),Mint,12);
        }
        static void MapCard()
        {
            if(VcsManifest.ShowList){PassengerMap();return;}
            var row=VcsManifest.Current;
            bool ride=VcsJourney.Aboard,tracking=VcsJourney.Tracking;
            bool join=row!=null&&(!row.Live||row.Live!=VcsLink.Local);
            if(!ride&&!join&&row==null)return;
            bool human=ride&&VcsJourney.OtherPilot;
            string title,keys;
            if(join)
            {
                if(!VcsManifest.Carrier||!VcsManifest.Carrier.definition)return;
                string count=VcsManifest.Count>1?$"     {VcsManifest.Number} of {VcsManifest.Count}":"";
                title=VcsManifest.Carrier.definition.unitName+"     "+row.Name+"     "+row.Count+" aboard"+count;
                keys=ManifestKey()+(VcsPad.Last?"       View   Details":"       Q   Details")+
                    (VcsManifest.Count>1?"       ←  →   Cycle squads":"");
            }
            else
            {
                title=tracking?(VcsJourney.Transit?"Route":VcsJourney.AircraftSeat?"LZ":"Stop")+"     "+VcsJourney.Phase+"     "+VcsJourney.Relative():
                    human?"Aboard with player crew":"Select a drop-off";
                keys=VcsPad.Last?(VcsJourney.Direct?"View   Squad":"D-pad up   Destination      View   Squad"):
                    VcsJourney.Direct?"Ctrl+Tab   Switch":VcsInterface.KeyText+"   Orders   ›   "+(human?"Request drop-off":"Destination")+"       Ctrl+Tab    Switch";
                if(VcsJourney.PlannedDrop!=0)
                {
                    title=VcsJourney.PlannedDrop==VcsJourney.Straight?
                        "Straight drop     Mark open ground":"Guided drop     Mark landing area";
                    keys=VcsPad.Last?"D-pad up   Send order      Close map   Cancel":"Click to place      Right-click to cancel";
                }
                else if(VcsJourney.JumpOption&&!VcsPad.Last)keys=VcsJourney.ZoneHint+"     Ctrl+Tab   Switch";
                else if(VcsManifest.Count>1)keys+="       ←  →   Cycle";
            }
            float width=Mathf.Min(536,Mathf.Max(TypeWidth(title,14),TypeWidth(keys,13,false)));
            float x=(w-width)*.5f,pad=width*.112f+7;
            ShadeUnder(x-pad,h-123,width+2*pad,54,.77f);
            RideCaption(x,h-107,width,title,Bright,14,TextAnchor.MiddleCenter);
            RideCaption(x,h-86,width,keys,!join&&tracking&&VcsJourney.Alert?Amber:Mint,13,TextAnchor.MiddleCenter,false);
        }
        static void Field(Squad s)
        {
            float cx=w*.5f,cy=h*.5f;
            bool foot=VcsTransit.OnFoot(s,VcsLink.Index);
            bool reload=VcsLink.Reloading;
            bool assisting=foot&&VcsMedical.Assisting(s.Members[VcsLink.Index]);
            bool reticle=foot&&!assisting&&!Vcs.Roster&&Sights(s);
            if(foot&&!assisting&&!reticle&&!(VcsKit.Slot==2&&VcsKit.FireScreen(s.Members[VcsLink.Index]))&&(!Vcs.Current.Sprint||Vcs.Current.Aim)&&!reload&&!Vcs.Roster)
            {
                if(Vcs.Aim>.8f&&VcsVisualMotion.Iron(s.Members[VcsLink.Index])){}
                else if(Vcs.Aim>.8f&&VcsHologram.Draw(s.Members[VcsLink.Index],cx,cy,h)){}
                else if(Vcs.Aim>.8f)
                    VcsReticle.Point(cx,cy,h,true);
                else VcsReticle.Point(cx,cy,h);
            }
            if(Vcs.Hurt>0)
            {
                var c=Danger;c.a=Vcs.Hurt*.8f;
                Box(0,0,w,5,c);Box(0,h-5,w,5,c);Box(0,0,5,h,c);Box(w-5,0,5,h,c);
            }
            string order=Order(s,out var dest);
            if(!Vcs.Roster)StatusLine(s,order,dest,foot);
            if(foot&&!Vcs.Roster)
            {
                seatVehicle=0;
                var operatorAt=s.Members[VcsLink.Index];
                if(VcsKit.Slot==2&&VcsKit.PanelCapable(operatorAt))SmallScreen(s,operatorAt);
                KitPanel(s);
            }
            if(!foot)
            {
                Journey(s,dest);
                if(s.Mode==SquadMode.Carried){SeatActions();return;}
            }
            bool specialist=false;
            string hint=foot?KitHint(s,out specialist):FlightHint(s,order);
            if(!assisting&&!VcsLanyard.Firing&&hint!=""&&(Vcs.Aim<.35f||VcsKit.Optical)&&!Vcs.Roster&&!VcsTactical.Open&&!VcsPad.Wheel)
            {
                bool interact=VcsKit.Nearby||VcsOrders.Nearby||specialist||VcsLink.Ammo==0||VcsGrenades.Charging;
                bool sustained=!foot||interact||VcsInterface.Section&&VcsKit.Slot!=0;
                Prompt(hint,cx,h-(VcsInterface.LiveControls?90:49),Mathf.Min(460,w-554),sustained?1:BriefOpacity);
            }
        }
        internal static void Draw(Squad selected)
        {
            bool map=DynamicMap.mapMaximized,toast=Time.unscaledTime<Vcs.Until&&Vcs.Notice!=null;
            var s=VcsLink.Local;
            if(!toast&&!s&&!selected&&!map)return;
            if(style==null)style=new GUIStyle(GUI.skin.label){padding=new RectOffset(),clipping=TextClipping.Clip,wordWrap=false,richText=false};
            style.font=VcsInterface.ListFace;
            var old=GUI.matrix;var tint=GUI.color;int depth=GUI.depth;
            float scale=VcsDismount.Scale;
            GUI.matrix=Matrix4x4.Scale(new Vector3(scale,scale,1));GUI.depth=-25;
            w=Screen.width/scale;h=Screen.height/scale;
            try
            {
                if(!map&&s&&!VcsVehicle.Active&&!VcsView.InMenu&&
                    (uint)VcsLink.Index<s.Members.Length)
                {
                    if(VcsCannonLoad.Active){CannonHud(scale);return;}
                    if(VcsDirectLoad.Active){DirectHud(scale);return;}
                    if(VcsThermal.Active){GUI.matrix=Matrix4x4.identity;VcsThermal.Draw(s);return;}
                    if(VcsHowitzer.Active){HowitzerHud(scale);return;}
                    if(VcsScout.Open)ScoutHud(s);
                    else if(VcsMotorcycle.Active)MotorcycleHud(s);
                    else if(VcsFirePanel.Open)FireDisplay(s);
                    else
                    {
                        Field(s);
                        if(!Vcs.Roster){CombatOverlay(s);Tactical(s);VcsPad.Draw();MotorcycleHint(s);}
                    }
                }
                if(map&&s&&VcsScout.Open&&!VcsView.InMenu)ScoutMapHud(s);
                if(s&&!VcsView.InMenu)AirSupportMark(s,map);
                if(!map&&s&&!VcsTransport.Menu&&!VcsRosterBlocked()&&!VcsView.InMenu&&!VcsScout.Open&&!VcsFirePanel.Open&&!VcsVehicle.Active&&!VcsTactical.Open)MissionStrip.Draw(w,h);
                var target=selected?selected:s;
                if(VcsCommand.Marking){if(toast)Center(w*.5f,66,Vcs.Notice,Amber,15);return;}
                if(map&&Vcs.Roster&&VcsManifest.Current?.Cargo&&!VcsView.InMenu)ManifestPanel(VcsManifest.Current);
                else if(target&&Vcs.Roster&&!VcsView.InMenu)Panel(target,map);
                else if(map&&(VcsManifest.Current!=null||VcsJourney.Aboard&&!selected))MapCard();
                else if(map&&selected&&!toast)
                {Box(w/2-210,h-83,420,32,Ink);Center(w/2,h-67,"E    Take lead      "+VcsInterface.KeyText+"    Commands",Mint);}
                if((map||Vcs.Roster)&&!VcsView.InMenu&&!VcsCommand.Open)VcsDeployment.GroupCard(w,h,map);
                bool feed=!map&&s&&VcsScout.Open&&VcsFpv.Team(s);
                // Keep the receiver's channel and link bar clear. Only the old
                // soldier handover hint is irrelevant here, never a new alert.
                if(toast&&(!feed||!Vcs.RoleNotice)&&(map||Vcs.Roster||!VcsVehicle.Active||VcsVehicle.Door))
                    Prompt(Vcs.Notice,w*.5f,feed?Mathf.Max(102,h*.155f):58,Mathf.Min(725,w-120));
            }
            finally{GUI.color=tint;GUI.matrix=old;GUI.depth=depth;}
        }
    }
}

