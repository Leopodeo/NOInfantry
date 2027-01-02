using System;
using System.IO;
using System.Text;
using Mirage;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // The carrier owns the journey. A soldier only observes it or issues an
    // authenticated order. No waypoint is sent on acquisition, switch or death.
    internal static class VcsJourney
    {
        internal const byte Destination=33,Prepare=35,Rope=36,Confirm=37,Cancel=38,Report=85;
        internal static bool IsExit(byte action)=>action>=Prepare&&action<=Cancel;
        internal static bool Ready=>Tracking&&(Phase=="READY TO EXIT"||Phase=="READY TO ROPE"||Phase=="READY TO JUMP");
        internal static string ExitLabel=>Phase=="READY TO ROPE"?"Fast rope":Phase=="READY TO JUMP"?"Jump":"Dismount";
        internal static string PilotName=>Vehicle(VcsLink.Local,out var u)?VcsTransport.PilotName(u):"";
        internal static bool Direct=>Tracking&&(Ready||Phase=="BRAKING"||Phase=="LANDING HERE"||
            Phase=="MOVING TO HOVER"||Phase=="OPENING DOORS"||Phase=="OPENING RAMP"||Phase=="EXIT BLOCKED");
        internal static bool AircraftSeat=>Vehicle(VcsLink.Local,out var carrier)&&carrier is Aircraft;
        internal static bool RopeOption=>Vehicle(VcsLink.Local,out var carrier)&&carrier is Aircraft a&&
            !a.IsLanded()&&InsertionBlock(Fast)==null;
        internal static GlobalPosition Point {get; private set;}
        internal static string Phase {get; private set;}
        internal static Squad Passenger {get; private set;}
        internal static Unit Carrier {get; private set;}
        internal static bool Tracking=>Passenger&&Carrier&&Passenger==VcsLink.Local&&
            Passenger.CarrierId==Carrier.persistentID.Id&&Passenger.Mode==SquadMode.Carried&&Phase!=null;
        static float next,expires;
        static bool warned;
        static GroundVehicle mirrored;
        static float requestAfter;
        internal static bool StandBy=>Tracking&&warned&&!Transit&&!Alert;

        static bool Coordinate(float v)=>Mathf.Abs(v)<10000000;
        static bool Finite(GlobalPosition point)=>Coordinate(point.x)&&Coordinate(point.y)&&Coordinate(point.z);
        static bool Vehicle(Squad s,out Unit unit)
        {
            unit=null;
            return s&&s.Mode==SquadMode.Carried&&s.CarrierId!=0&&
                new PersistentID{Id=s.CarrierId}.TryGetUnit(out unit)&&unit&&!unit.disabled&&
                s.Vehicle&&unit.HQ.Value==s.Vehicle.HQ.Value;
        }
        internal static bool Aboard=>Vehicle(VcsLink.Local,out _);
        // Keep the 37-byte ground order unchanged. An airborne order carries an
        // explicit trailing mode. Older hosts reject its length rather than
        // silently substituting a landing. The host resolves the actual kit.
        internal const byte Ground=0,Guided=1,Straight=2,Halo=3,Fast=4,PilotPing=5,ClearPilotPing=6;
        static float nextPing;
        internal static void Ping(bool map)
        {
            if(!OtherPilot||!Vehicle(VcsLink.Local,out var u)||Time.unscaledTime<nextPing)return;
            GlobalPosition mark;
            if(map)
            {
                if(!DynamicMap.mapMaximized||!DynamicMap.i||NativeInfantryPage.HasActiveTool||
                   NativeInfantryPage.BlocksScreenPoint(Input.mousePosition)||
                   !DynamicMap.i.TryGetCursorCoordinates(out mark))return;
            }
            else
            {
                var cam=VcsView.Camera;
                if(!cam||!Physics.Raycast(cam.transform.position,cam.transform.forward,out var hit,60000,
                    PhysicsLayers.StaticsMask|PhysicsLayers.WaterMask,QueryTriggerInteraction.Ignore))
                {Vcs.Notify("Look at the ground or ping on the map");return;}
                mark=hit.point.ToGlobalPosition();
            }
            if(!Finite(mark))return;
            var data=Packet(VcsLink.Local,u,mark);
            Array.Resize(ref data,38);data[37]=PilotPing;
            nextPing=Time.unscaledTime+.25f;
            VcsOrders.Send(data,"Ping crew");
        }
        static byte planned;
        static uint planningToken,planningAircraft;
        internal static bool JumpOption
        {
            get
            {
                var s=VcsLink.Local;
                return !Direct&&Vehicle(s,out var carrier)&&carrier is Aircraft a&&(!a.Player||OtherPilot)&&
                    Plugin.IndividualAirdrop.Value&&ParachuteKit.Available(s)&&!VcsMedicalEvac.Assigned(s);
            }
        }
        internal static bool GuidedOption=>JumpOption&&ParachutePlan.Capable(VcsLink.Local.Spec);
        internal static byte PlannedDrop=>planned!=0&&DynamicMap.mapMaximized&&VcsLink.Local&&
            VcsLink.Local.CarrierId==planningAircraft&&VcsLink.Assignment(VcsLink.Local)==planningToken?planned:(byte)0;
        internal static string ZoneHint=>VcsInterface.KeyText+"   Orders    /    Destination      Pin, then select insertion";
        internal static void StopPlanning(){planned=0;planningToken=planningAircraft=0;}
        internal static void OpenDropMap(byte kind)
        {
            if(!DynamicMap.i||!Aboard||VcsCommand.Marking)return;
            if(kind!=0&&InsertionBlock(kind) is string issue){Vcs.Notify(issue);return;}
            planned=kind;planningToken=VcsLink.Assignment(VcsLink.Local);planningAircraft=VcsLink.Local.CarrierId;
            bool closeAfter=!DynamicMap.mapMaximized;
            if(closeAfter)DynamicMap.i.Maximize();
            VcsCommand.Begin(VcsCommand.Mark.Drop,0,closeAfter);
            if(!VcsCommand.Marking)StopPlanning();
        }
        internal static void OrderJump(Vector3 localSite,bool straight)=>
            SendInsertion(localSite.ToGlobalPosition(),straight?Straight:Guided);
        internal static string InsertionBlock(byte kind)
        {
            var s=VcsLink.Local;
            if(!Vehicle(s,out var u))return "No longer aboard";
            if(Direct)return "Cancel the current stop first";
            if(!(u is Aircraft a))return kind==Ground?null:"Aircraft only";
            if(Reserved(s,a))return "Medical flight";
            if(kind==Ground)return AIAircraftPolicy.FixedWing(a)&&!a.Player?"Requires a landing aircraft":
                DoorRouting.Mask(a,DoorOperation.Ground)==0?"No ground exit":null;
            // An assisted Ibis keeps the owner in the pilot slot while the
            // same player operates the squad. Only offer supported exits.
            if(a.Player&&!OtherPilot&&(kind!=Fast||!VcsFerry.Supports(a)))return "Use the aircraft cargo controls";
            if(kind==Fast)
            {
                if(AIAircraftPolicy.FixedWing(a)||KarTransport.Is(a.definition)||DoorRouting.RearRampOnly(a.definition)||PrimroseCompatibility.Is(a.definition))return "Helicopter only";
                if(!TransportPolicy.FastRopeEnabled)return "Fast rope disabled";
                if(Motorbikes.Is(s.Spec))return "Motorbikes need a ramp";
                return DoorRouting.Mask(a,DoorOperation.Rope)==0?"No rope exit":null;
            }
            if(kind!=Guided&&kind!=Halo&&kind!=Straight)return "Unknown insertion";
            if(!Plugin.IndividualAirdrop.Value)return "Airdrops disabled";
            if(!ParachuteKit.Available(s))return "Squad has no parachutes";
            if(kind!=Straight&&!ParachutePlan.Capable(s.Spec))return "Requires steerable parachutes";
            return DoorRouting.Mask(a,DoorOperation.Air)==0?"No airborne exit":null;
        }
        static bool CanPlanApproach(Aircraft a,Player owner)=>a&&!AIAircraftPolicy.FixedWing(a)&&
            (a.autopilot is AutopilotHelo||a.autopilot is AutopilotTiltwing)&&
            (!a.Player||a.Player==owner&&VcsFerry.Supports(a));
        internal static Aircraft ApproachAircraft=>Vehicle(VcsLink.Local,out var u)&&u is Aircraft a&&
            GameManager.GetLocalPlayer<Player>(out var p)&&CanPlanApproach(a,p)?a:null;

        internal static bool SendInsertion(GlobalPosition mark,byte kind,bool fromPicker=false,RotorStyle style=RotorStyle.Auto)
        {
            string problem=InsertionBlock(kind);
            if(problem!=null){Vcs.Notify(problem);return false;}
            var s=VcsLink.Local;
            if(!Vehicle(s,out var u)||!Finite(mark))return false;
            if(Time.unscaledTime<requestAfter){Vcs.Notify("Wait a moment before sending another order.");return false;}
            requestAfter=Time.unscaledTime+.55f;
            var data=Packet(s,u,mark);
            if(style!=RotorStyle.Auto&&(kind==Ground||kind==Fast))
            {
                Array.Resize(ref data,39);
                data[37]=kind;data[38]=(byte)style;
            }
            else if(kind!=Ground)
            {
                Array.Resize(ref data,38);
                data[37]=kind;
            }
            if(fromPicker)VcsCommand.AwaitZone(BitConverter.ToUInt32(data,0));
            else planned=0;
            VcsOrders.Send(data,kind switch {Fast=>"Fast rope",Halo=>"HALO",Guided=>"HAHO",Straight=>"Airdrop",_=>"Ground drop-off"});
            return true;
        }
        internal static bool Transit=>Tracking&&Phase=="EXISTING ROUTE";
        internal static bool Alert=>Tracking&&(Phase.Contains("BLOCKED")||Phase.Contains("STALLED")||
            Phase.Contains("OBSTRUCTED")||Phase.Contains("TIMEOUT")||Phase.Contains("PAUSED")||Phase.Contains("FUEL"));
        internal static bool AtRest=>Vehicle(VcsLink.Local,out var u)&&
            (u is Aircraft a?Transport.GroundSafe(a):u is GroundVehicle v&&v.rb&&
                v.rb.linearVelocity.sqrMagnitude<=.42f&&v.rb.angularVelocity.sqrMagnitude<.25f);
        internal static string Relative()
        {
            if(!Tracking)return "";
            var delta=Point.ToLocalPosition()-Carrier.transform.position;
            delta.y=0;
            var body=Carrier is Aircraft a?a.rb:Carrier is GroundVehicle v?v.rb:null;
            return VcsHud.Estimate(Carrier,Point,delta,body?Vector3.Dot(body.linearVelocity,delta.normalized):0);
        }
        internal static bool OtherPilot
        {
            get
            {
                if(!Vehicle(VcsLink.Local,out var carrier))return false;
                return carrier is Aircraft a?a.Player!=null&&!GameManager.IsLocalAircraft(a):
                    carrier is GroundVehicle v&&(VcsVehicle.CrewedTransport(v)||ModCompatibility.PlayerDriving(v));
            }
        }
        internal static void Clear()
        {
            ClearMirror();
            planned=0;planningToken=planningAircraft=0;next=expires=requestAfter=nextPing=0;Passenger=null;Carrier=null;Phase=null;warned=false;
            VcsFerry.Clear();VcsTransport.Clear();
        }
        static void ClearMirror()
        {
            if(mirrored)VcsGroundTransport.MirrorExit(mirrored,false);
            mirrored=null;
        }
        // The separate, reliable closed ticket can arrive before the next
        // periodic route snapshot. Never leave a stale exit hot in that gap.
        internal static void PassengerRequestEnded(uint team,uint unit,uint net,GlobalPosition mark)
        {
            if(!Tracking||!Passenger.Vehicle||Passenger.Vehicle.persistentID.Id!=team||
               Carrier.persistentID.Id!=unit||Carrier.NetId!=net||(mark-Point).sqrMagnitude>1f)return;
            ClearMirror();Passenger=null;Carrier=null;Phase=null;warned=false;next=0;
        }
        internal static void Cancelled()
        {
            // A parked transport may have no route to report after cancel.
            // Clear the old button and the replica hatch on acknowledgement.
            // An active pilot keeps steering until the resumed fix arrives.
            if(!Direct||VcsFerry.Steering(Carrier as Aircraft))return;
            ClearMirror();Passenger=null;Carrier=null;Phase=null;warned=false;
        }
        internal static void Tick()
        {
            if(planned!=0&&PlannedDrop==0)planned=0;
            VcsTransport.Tick();VcsFerry.Update();
            if(NetworkManagerNuclearOption.i.Server.Active)
            {
                VcsFerry.ServerTick();
                if(Time.unscaledTime>=next)
                {
                    next=Time.unscaledTime+.4f;
                    VcsLink.ForControllers(Observe);
                }
            }
            if(Phase!=null&&(!Tracking||Time.unscaledTime>expires))
            {ClearMirror();Passenger=null;Carrier=null;Phase=null;warned=false;VcsFerry.EndObservation();}
        }
        static void Observe(INetworkPlayer peer,Player p,Squad s)
        {
            if(!Vehicle(s,out var u)||u.HQ.Value!=p.HQ||
                peer!=null&&(!SquadNet.VisibleTo(peer,u)||!SquadNet.VisibleTo(peer,s.Vehicle)))return;
            bool steer=false,has=false,rope=false;
            GlobalPosition point=default;
            string status=null;
            has=VcsTransport.CrewPlan(p,s,u,out point,out status);
            if(!has&&u is GroundVehicle)has=VcsGroundTransport.PassengerPlan(s,out point,out status);
            else if(!has&&u is Aircraft a)
            {
                has=a.Player==null?VcsAirMission.Plan(a,out point,out status):
                    VcsFerry.Plan(p,a,s,out point,out status,out steer);
                rope=steer&&VcsFerry.Roping(a);
                // Pilot-designated team points take precedence over the aircraft plan.
                if(!has&&a.Player&&a.Player!=p&&ParachuteKit.Available(s))
                {
                    var plan=TeamLandingZones.For(s,a);
                    if(plan.HasLZ)
                    {
                        has=true;point=plan.LZ;
                        status=ParachutePlan.Capable(s.Spec)&&plan.Mode!=0?ParachutePlan.Name(plan.Mode):"PILOT LZ";
                    }
                }
            }
            if(!has||!Finite(point)||string.IsNullOrEmpty(status))return;
            var style=steer&&u is Aircraft flown?VcsFerry.Style(flown):RotorStyle.Auto;
            if(peer==null){Display(s,u,point,status,steer,rope,style);return;}
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write(VcsLink.Assignment(s));w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);
            w.Write(u.persistentID.Id);w.Write(u.NetId);w.Write((byte)((rope?3:steer?1:0)|((int)style<<2)));
            w.Write(point.x);w.Write(point.y);w.Write(point.z);
            w.Write(Encoding.UTF8.GetBytes(status));
            SquadNet.SendAuthenticated(peer,Report,stream.ToArray());
        }
        internal static void Receive(byte[] b)
        {
            var s=VcsLink.Local;
            if(b==null||b.Length<34||b.Length>289||!Vehicle(s,out var carrier)||
                BitConverter.ToUInt32(b,0)!=VcsLink.Assignment(s)||BitConverter.ToUInt32(b,4)!=s.Vehicle.persistentID.Id||
                BitConverter.ToUInt32(b,8)!=s.Vehicle.NetId||BitConverter.ToUInt32(b,12)!=s.CarrierId||
                BitConverter.ToUInt32(b,16)!=carrier.NetId||b[20]>31||(b[20]!=0&&(b[20]&1)==0))return;
            var point=new GlobalPosition(BitConverter.ToSingle(b,21),BitConverter.ToSingle(b,25),BitConverter.ToSingle(b,29));
            if(!Finite(point))return;
            Display(s,carrier,point,Encoding.UTF8.GetString(b,33,b.Length-33),b[20]!=0,(b[20]&3)==3,(RotorStyle)(b[20]>>2));
        }
        static void Display(Squad s,Unit carrier,GlobalPosition mark,string status,bool steer,bool rope,RotorStyle style)
        {
            bool fresh=!Tracking||(Point-mark).sqrMagnitude>4;
            bool wasReady=Ready&&!fresh;
            Passenger=s;Carrier=carrier;Point=mark;Phase=status.ToUpperInvariant();
            expires=Time.unscaledTime+2.25f;
            if(carrier is GroundVehicle v&&!v.IsServer&&(Ready||Phase=="OPENING DOORS"))
            {
                if(mirrored!=v)ClearMirror();
                mirrored=v;VcsGroundTransport.MirrorExit(v,true);
            }
            else ClearMirror();
            if(carrier is Aircraft heli&&!heli.IsServer&&Transport.IsIbis(heli.definition)&&
                (Ready||Phase=="OPENING DOORS"||Phase=="OPENING RAMP"))
            {
                var operation=heli.IsLanded()?DoorOperation.Ground:
                    Phase=="READY TO JUMP"||Phase=="OPENING RAMP"?DoorOperation.Air:DoorOperation.Rope;
                foreach(int portal in DoorRouting.Options(heli,operation))
                    if(portal!=0)IbisDoors.Hold(heli,portal);
            }
            if(steer&&carrier is Aircraft a)VcsFerry.Follow(s,a,mark,rope,style);
            else if(VcsFerry.Steering(carrier as Aircraft))
            {
                VcsFerry.Stop();
                Vcs.Notify("Flight paused   /   "+status);
            }
            if(fresh)warned=false;
            // A helicopter can still be high over its landing spot for a
            // while. Wait for the final descent before sounding the intercom.
            if(!wasReady&&Ready){VcsAudio.Cue(5);warned=true;}
            if(!warned&&!Direct&&!Transit&&!Alert&&Phase!="PARADROP"&&Phase!="HAHO"&&Phase!="HALO"&&Phase!="STRAIGHT DROP"&&Phase!="FAST ROPE"&&
                VcsFerry.Range(carrier,mark)<(carrier is Aircraft?45:30)&&
                (!(carrier is Aircraft helo)||helo.radarAlt<22f))
            {warned=true;VcsAudio.Cue(5);}
        }
        internal static void MarkAtCursor()=>MarkDropAtCursor(0);
        internal static void MarkDropAtCursor(byte requested)
        {
            if(!DynamicMap.mapMaximized||!DynamicMap.i||NativeInfantryPage.HasActiveTool)return;
            if(NativeInfantryPage.BlocksScreenPoint(Input.mousePosition)||
                !DynamicMap.i.TryGetCursorCoordinates(out var mark))
            {Vcs.Notify("Point at clear ground on the map.");return;}
            if(requested==0)Order(mark);
            else SendInsertion(mark,requested);
        }
        internal static void Order(GlobalPosition mark)
        {
            var s=VcsLink.Local;
            if(!Vehicle(s,out var carrier)||!Finite(mark))
            {Vcs.Notify("Wait until your squad is aboard.");return;}
            if(Direct){Vcs.Notify("Cancel the direct stop in your seat before choosing a new LZ.");return;}
            byte choice=PlannedDrop;
            if(choice!=0){SendInsertion(mark,choice);return;}
            VcsOrders.Send(Packet(s,carrier,mark),"Landing zone");
        }
        internal static void Door(bool rope=false,bool cancel=false)
        {
            var s=VcsLink.Local;
            if(!Vehicle(s,out var u)||Time.unscaledTime<requestAfter)return;
            if(cancel&&!Direct)return;
            if(!cancel&&Direct&&!Ready)
            {Vcs.Notify(Phase=="EXIT BLOCKED"?"Exit blocked. Cancel and choose a different site.":"Wait for the crew's signal.");return;}
            if(!cancel&&!Ready&&rope&&!RopeOption)
            {Vcs.Notify("Fast rope needs a compatible helicopter in flight.");return;}
            byte intent=cancel?Cancel:Ready?Confirm:rope?Rope:Prepare;
            requestAfter=Time.unscaledTime+.26f;
            var packet=Packet(s,u,default);
            packet[4]=intent;
            Array.Resize(ref packet,25);
            VcsOrders.Send(packet,cancel?"Cancel stop":Ready?"Dismount":rope?"Prepare ropes":"Prepare exit");
        }
        internal static byte[] Packet(Squad s,Unit carrier,GlobalPosition mark)
        {
            using var stream=new MemoryStream(37);
            using var w=new BinaryWriter(stream);
            w.Write(MapOrderReceipt.NextId());w.Write(Destination);w.Write(VcsLink.Assignment(s));
            w.Write(s.Vehicle.persistentID.Id);w.Write(s.Vehicle.NetId);
            w.Write(carrier.persistentID.Id);w.Write(carrier.NetId);
            w.Write(mark.x);w.Write(mark.y);w.Write(mark.z);
            return stream.ToArray();
        }
        // An evacuation can use a native reinforcement plan. The medical
        // reservation, not the native order name, owns the route and unload.
        internal const string MedicalDelivery="MEDEVAC in progress. Automatic unloading at base.";
        internal static bool Reserved(Squad s,Aircraft a)=>VcsMedicalEvac.Assigned(a)||VcsMedicalEvac.Assigned(s);
        internal static string MedicalNotice(Squad s)=>VcsMedicalEvac.Assigned(s)?MedicalDelivery:"Aircraft on MEDEVAC. Ask the pilot.";
        internal static MapOrderReceipt.Result Apply(Player p,INetworkPlayer peer,byte[] b,MapOrderReceipt.Result r)
        {
            r.Requested=1;
            r.Text="Transport unavailable. Select your passenger again.";
            // The sender can remove their own mark after leaving the aircraft.
            if(b!=null&&b.Length==38&&b[4]==Destination&&b[37]==ClearPilotPing)
                return VcsTransport.ClearPilotMark(p,peer,b,r);
            bool custom=b!=null&&b.Length==39&&b[4]==Destination&&(b[37]==Ground||b[37]==Fast)&&
                b[38]>0&&b[38]<=(byte)RotorStyle.Rolling;
            var style=custom?(RotorStyle)b[38]:RotorStyle.Auto;
            bool drop=custom?b[37]==Fast:b!=null&&b.Length==38&&b[4]==Destination&&(b[37]==Guided||b[37]==Straight||b[37]==Halo||b[37]==Fast||b[37]==PilotPing);
            if(b==null||b.Length<5||!custom&&!drop&&b.Length!=(IsExit(b[4])?25:37)||p?.HQ==null||
                !new PersistentID{Id=BitConverter.ToUInt32(b,9)}.TryGetUnit(out var unit)||!unit||
                unit.NetId!=BitConverter.ToUInt32(b,13)||!unit.TryGetComponent<Squad>(out var s)||
                !VcsLink.Controls(p,s)||VcsLink.Assignment(s)!=BitConverter.ToUInt32(b,5)||
                !Vehicle(s,out var carrier)||carrier.persistentID.Id!=BitConverter.ToUInt32(b,17)||
                carrier.NetId!=BitConverter.ToUInt32(b,21)||carrier.HQ.Value!=p.HQ||
                peer!=null&&(!SquadNet.VisibleTo(peer,unit)||!SquadNet.VisibleTo(peer,carrier)))return r;
            if(custom&&(!(carrier is Aircraft craft)||!CanPlanApproach(craft,p)))return r;
            if(drop&&b[37]==PilotPing)return VcsTransport.PingPilot(p,s,carrier,b,r);
            if(carrier is Aircraft heli&&Reserved(s,heli))
            {r.Text=MedicalNotice(s);return r;}
            if(IsExit(b[4]))
            {
                bool ok=false;
                byte intent=b[4];
                if(carrier is Aircraft crew&&crew.Player!=null&&crew.Player!=p)
                    r.Text=VcsTransport.CrewOrder(p,s,carrier,intent,default,out ok);
                else if(carrier is Aircraft flight)
                {
                    if(flight.Player==null)
                        r.Text=intent==Confirm?VcsAirMission.ConfirmExit(p,s,flight,out ok):
                            intent==Cancel?VcsAirMission.CancelExit(p,s,flight,out ok):
                            VcsAirMission.PrepareExit(p,s,flight,intent==Rope,out ok);
                    else r.Text=VcsFerry.RequestExit(p,s,flight,intent,out ok);
                }
                else if(carrier is GroundVehicle bus&&intent!=Rope)
                    r.Text=intent==Confirm?VcsGroundTransport.ConfirmExit(p,s,bus,out ok):
                        intent==Cancel?VcsGroundTransport.CancelExit(p,s,bus,out ok):
                        VcsGroundTransport.PrepareExit(p,s,bus,out ok);
                r.Accepted=ok?1:0;
                if(ok)next=0;
                return r;
            }
            if(b[4]!=Destination)return r;
            var mark=new GlobalPosition(BitConverter.ToSingle(b,25),BitConverter.ToSingle(b,29),BitConverter.ToSingle(b,33));
            if(!Finite(mark)){r.Text="Choose a valid map position.";return r;}
            bool accepted=false;
            if(drop)
            {
                if(!(carrier is Aircraft aircraft))return r;
                if(aircraft.Player&&aircraft.Player!=p)
                    r.Text=VcsTransport.CrewOrder(p,s,aircraft,Destination,mark,out accepted,b[37]);
                else if(aircraft.Player&&aircraft.Player==p&&b[37]==Fast)
                    r.Text=VcsFerry.Assign(p,s,aircraft,mark,out accepted,true,style);
                else r.Text=b[37]==Fast?VcsAirMission.Assign(p,s,aircraft,mark,out accepted,true,style):
                    VcsAirMission.AssignJump(p,s,aircraft,mark,b[37]==Straight?(byte)0:b[37]==Halo?(byte)1:(byte)2,out accepted);
            }
            else if(carrier is Aircraft crewed&&crewed.Player!=null&&crewed.Player!=p||
               carrier is GroundVehicle driven&&VcsVehicle.TransportCrew(driven))
                r.Text=VcsTransport.CrewOrder(p,s,carrier,Destination,mark,out accepted);
            else if(carrier is Aircraft a)
                r.Text=a.Player==null?VcsAirMission.Assign(p,s,a,mark,out accepted,false,style):
                    VcsFerry.Assign(p,s,a,mark,out accepted,false,style);
            else if(carrier is GroundVehicle v)r.Text=VcsGroundTransport.PassengerLz(p,s,v,mark,out accepted);
            r.Accepted=accepted?1:0;
            if(accepted)next=0;
            return r;
        }
    }
}
