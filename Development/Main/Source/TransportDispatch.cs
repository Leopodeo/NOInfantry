using System;
using System.Collections.Generic;
using System.IO;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
using static NOInfantry.Squads.AIAircraftPolicy;
using Result=NOInfantry.Squads.MapOrderReceipt.Result;

namespace NOInfantry.Squads
{
    internal static partial class VcsAirPolicy
    {
        // VL-49 uses the helicopter pilot state machine with a tiltwing autopilot.
        // Match that airframe alone. Other VTOLs still need an explicit flight path.
        internal static bool LiftPilot(Aircraft a)=>a&&(a.autopilot is AutopilotHelo||
            a.autopilot is AutopilotTiltwing&&PayloadStructure.Tarantula(a));
        // AttachSpawnOrder copies its input. Pending, RestoreRoute and
        // SortieEnded all rely on that copy's identity, including through
        // takeoff. Do not edit an LZ that has since been replaced.
        internal static AircraftLandingZones.Order PickupOrder(Aircraft a,InfantrySortiePlan plan)
        {
            if(!a||plan==null||!requests.TryGetValue(a,out var ticket)||ticket.Plan!=plan||
               ticket.Order==null||ticket.Order!=Pending(a)||ticket.Order.Mode!=EditorInsertion.Ground||
               !assignments.TryGetValue(a,out var assigned)||assigned.Plan!=plan)return null;
            return ticket.Order;
        }
    }

    internal static partial class VcsTransport
    {
        sealed class Quote
        {
            internal uint Id,Token;
            internal Squad Team;
            internal float Until;
            internal readonly List<Option> Options=new();
        }
        sealed class Option
        {
            internal Unit Vehicle;
            internal Player Pilot;
            internal uint Net;
            internal Purchase Sale;
            internal bool New=>Sale!=null;
            internal bool Air;
            internal int Seats;
            internal float Distance;
        }
        static bool ReadyTeam(Squad s,Player p,out string reason)
        {
            reason="Take control of a deployed infantry squad";
            if(!s||!p||!s.Server||!s.Vehicle||s.Vehicle.disabled||s.Mode!=SquadMode.Ground||
               !s.Initialized||!s.Vehicle.NetworkHQ||s.Vehicle.NetworkHQ!=p.HQ||s.AliveCount<1||
               !SquadOwnership.CanCommand(s,p))return false;
            reason="This squad already has an assignment";
            if(Assigned(s)||Occupied(p)||VcsMedicalEvac.Assigned(s)||s.GroundPickupCarrier||s.F7PickupAircraft||
               s.AfterShelterPickup||s.ChargeOrder!=null)return false;
            reason="Exit cover, dismount bikes and recover operators first";
            return VcsFollow.TaskAvailable(s)&&FieldOperators.Count(s)==0;
        }

        static bool AirAvailable(Aircraft a,Squad s,Player pilot,out int seats,bool atDoor=false)
        {
            seats=0;
            if(!a.rb||!a.isActiveAndEnabled||!a.weaponManager||a.weaponStations==null||
               a.weaponStations.Count>=250||a.HasEjected()||a.pilots==null||
               (atDoor?(!pilot||!Transport.GroundSafe(a)):(a.GetFuelLevel()<(pilot ? .15f : .24f)||FixedWing(a)))||
               !Transport.Supported(a.definition)||PrimroseCompatibility.Is(a.definition)||
               KarTransport.Is(a.definition)||!CompactAirTransport.Usable(a,s.Spec)||
               FieldCabin.BlocksTroopRamp(a)||DoorRouting.Mask(a,DoorOperation.Pickup)==0||
               DoorRouting.Mask(a,DoorOperation.Ground)==0||Motorbikes.Is(s.Spec)&&!Motorbikes.RampAvailable(a)||
               VcsMedicalEvac.Assigned(a)||VcsRecon.Assigned(a)||VcsFerry.Assigned(a)||
               Stabo.Attached(a)!=null||!AircraftBoardingOrder.HasSeats(s,a)||Transport.ReturnSeat(a,s)<0)return false;
            if(pilot)
            {
                if(!SquadNet.Controls(pilot,a))return false;
            }
            else
            {
                if(a.Player||!a.LocalSim||!VcsAirPolicy.LiftPilot(a)||a.GetControlsFilter()==null||
                   !AllowsRelease(a)||!CanApproach(a)||VcsAirPolicy.Pending(a)!=null||
                   VcsAirPolicy.Trip(a,out _,out _,out _)||NativeLogisticsNeeded(a,a.loadout)||
                   AICargoLogistics0912.LoadedSupply(a)!=null||Transport.SeatsUsed(a)>0)return false;
                Pilot first=null;
                foreach(var candidate in a.pilots)
                {
                    if(!candidate)continue;
                    if(candidate.currentState is PilotPlayerState)return false;
                    if(!first)first=candidate;
                }
                if(!first||!(first.currentState is AIHeloCombatState||first.currentState is AIHeloTakeoffState||
                    first.currentState is PilotParkedState)||a.IsLanded()&&(!Transport.GroundSafe(a)||
                    F.Get<AIHeloTakeoffState>(first,"AIHeloTakeoffState")==null)||
                    !a.IsLanded()&&first.currentState is PilotParkedState)return false;
                foreach(var w in a.weaponStations)if(w!=null&&w.Cargo&&w.Ammo>0)return false;
            }
            // A pilot can accept a second team while the first walks up the
            // ramp. Native seat occupancy already includes everyone boarding.
            if(!pilot)foreach(var team in Squad.Live)
                if(team&&(team.F7PickupAircraft==a||team.CarrierId==a.persistentID.Id&&
                   (team.Mode==SquadMode.Boarding||team.Mode==SquadMode.Deploying||
                    team.Mode==SquadMode.Paradropping||team.Mode==SquadMode.Carried)))return false;
            seats=(CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a))-Transport.SeatsUsed(a)-
                AircraftBoardingOrder.PendingSeats(a,s))/
                Mathf.Max(1,Motorbikes.Stride(s.Spec));
            return seats>=s.AliveCount;
        }
        static bool GroundAvailable(GroundVehicle v,Squad s,Player player,Player driver,out int seats)
        {
            seats=GroundTransport.Capacity(v.definition);
            if(seats<s.AliveCount||!v.rb||!v.isActiveAndEnabled||!v.UnitCommand||v.IsSlung()||
                Motorbikes.Is(s.Spec)||VcsDeployment.Escorting(v)||GroundTransport.active.ContainsKey(v.persistentID.Id)||
                GroundTransport.escorts.ContainsKey(v)||GroundTransport.Passenger(v))return false;
            if(driver)return true;
            if(!VcsVehicle.TransportFree(v,player)||v.GetHoldOrderedByPlayer()||
               !VcsVehicle.CanDirectGroup(v,player,null))return false;
            var path=F.Get<PathfindingAgent>(v,"pathfinder");
            if(path==null||path.IsOnBridge())return false;
            var cmd=v.UnitCommand.GetCommandCached();
            if(cmd.FromPlayer&&cmd.player&&VcsFerry.Range(v,cmd.position)>12f)return false;
            return true;
        }

        static bool Available(Unit u,Squad s,Player p,out Player crew,out int seats,bool atDoor=false)
        {
            crew=null;seats=0;
            if(!u||!u.IsServer||u.disabled||!u.definition||!u.persistentID.IsValid||u.NetId==0||
               u.HQ.Value!=p.HQ||u.NetworkHQ!=p.HQ||!Visible(p,u))return false;
            crew=Operator(u);
            // A piloted aircraft may still carry other requests. Dispatching
            // an empty AI carrier or booking a single-squad ground vehicle
            // remains exclusive. Acceptance rechecks the exact carrier.
            if(crew&&u is Aircraft?CrewExclusive(u):Assigned(u))return false;
            if(crew&&(crew==p||crew.HQ!=p.HQ||!Reachable(crew)||Occupied(crew)||!Visible(crew,u)))return false;
            return u is Aircraft a?AirAvailable(a,s,crew,out seats,atDoor):
                u is GroundVehicle v&&GroundAvailable(v,s,p,crew,out seats);
        }
        static Result Catalogue(Player p,Squad s,Result r)
        {
            if(quotes.TryGetValue(p,out var prior)&&Time.unscaledTime<prior.Until-44f)
                return Reject(r,"Allow a moment before refreshing");
            var q=new Quote{Team=s,Token=VcsLink.Assignment(s),Id=Serial(),Until=Time.unscaledTime+45f};
            Vector3 at=s.transform.position;
            Option ground=null,air=null;
            var flights=new List<Option>();
            float bestGround=float.PositiveInfinity,bestAir=float.PositiveInfinity;
            // Rank player-piloted aircraft and the nearest AI flight together.
            // Inspect other AI candidates only if they could improve the quote.
            // The host refreshes this list solely on explicit input.
            foreach(var id in p.HQ.factionUnits)
            {
                if(!id.TryGetUnit(out var unit)||!unit||unit.disabled||!unit.definition)continue;
                bool flight=unit is Aircraft;
                if(flight?!Transport.Supported(unit.definition as AircraftDefinition):!(unit is GroundVehicle)||
                    GroundTransport.Capacity(unit.definition)<s.AliveCount)continue;
                float sq=(at-unit.transform.position).sqrMagnitude;
                bool human=unit is Aircraft a&&a.Player;
                if(float.IsInfinity(sq)||float.IsNaN(sq)||(!human&&sq>=(flight?bestAir:bestGround))||
                   !Available(unit,s,p,out var operatorAt,out int capacity))continue;
                var entry=new Option{Vehicle=unit,Net=unit.NetId,Pilot=operatorAt,Seats=capacity,Distance=Mathf.Sqrt(sq),Air=flight};
                if(flight&&operatorAt)flights.Add(entry);
                else if(flight){air=entry;bestAir=sq;}
                else{ground=entry;bestGround=sq;}
            }
            if(ground!=null)q.Options.Add(ground);
            if(air!=null)flights.Add(air);
            flights.Sort((x,y)=>x.Distance!=y.Distance?x.Distance.CompareTo(y.Distance):x.Net.CompareTo(y.Net));
            if(flights.Count>0)q.Options.Add(flights[0]);
            SaleOptions(q,p,s);
            // Preserve all existing purchase options and their quoted indices.
            for(int i=1;i<flights.Count&&q.Options.Count<96;i++)q.Options.Add(flights[i]);
            quotes[p]=q;
            using var stream=new MemoryStream();
            using var w=new BinaryWriter(stream);
            w.Write((byte)Wire.Options);w.Write(r.Id);w.Write(q.Id);w.Write(q.Token);
            w.Write(p.Allocation);w.Write((byte)q.Options.Count);
            foreach(var offer in q.Options)
            {
                w.Write(offer.Air);w.Write(offer.New);w.Write((bool)offer.Pilot);
                w.Write((ushort)offer.Seats);w.Write(offer.Distance);
                w.Write(offer.New?offer.Sale.Definition.unitName:offer.Vehicle.definition.unitName);
                if(offer.Pilot)w.Write(Callsign(offer.Pilot));
                if(!offer.New)continue;
                w.Write(offer.Sale.Price);w.Write(offer.Sale.Package);w.Write(offer.Sale.BaseName);
                string key=offer.Sale.Definition.jsonKey;
                w.Write(offer.Air?key:key.Replace("_APC","").Replace("_IFV",""));
            }
            SendTo(p,stream.ToArray());
            return OK(r,q.Options.Count==0?"No transports available at present":"Transport list ready");
        }

        static bool PickupSite(Unit u,Squad team,out GlobalPosition site)
        {
            if(u is Aircraft ai&&!ai.Player)return AirPickupSite(ai,team,out site);
            site=default;
            Vector3 center=team.transform.position;
            // A pilot already on the ground within boarding distance should
            // receive the same request at their aircraft as an E request.
            // No second landing site is required. Consent and normal door,
            // obstacle and occupancy checks still run before boarding.
            if(u is Aircraft parked&&parked.Player&&Transport.GroundSafe(parked)&&
               (parked.transform.position-center).sqrMagnitude<=30f*30f)
            {site=parked.GlobalPosition();return true;}
            if(u is Aircraft aircraft&&!SiteSafe(aircraft,center,219f))return false;
            var direction=ParaFlight.Horizontal(u.transform.position-center);
            float bearing=Mathf.Atan2(direction.x,direction.z);
            for(int i=0;i<24;i++)
            {
                float radius=(u is Aircraft?21f:15f)+i*.8f;
                float angle=bearing+i*2.39996323f;
                var sample=center+new Vector3(Mathf.Sin(angle),0f,Mathf.Cos(angle))*radius;
                if(u is Aircraft a)
                {
                    if(!TryLandSurface(sample,a,out var point)||VcsMedicalEvac.OccupiedPad(a,point)||!SiteSafe(a,point)||
                       !GroundFootprint(a,point))continue;
                    site=point.ToGlobalPosition();return true;
                }
                var v=(GroundVehicle)u;
                if(!SquadCommandUI.TryMapGround(sample.ToGlobalPosition(),out var ground)||
                    !WalkSurface.GroundNear(ground.ToLocalPosition(),team.Vehicle,v,.04f,1f,1f,out var foot)||
                    !WalkSurface.Free(foot,team.Vehicle,v)||
                    !ValidStop(v,team,foot,center))continue;
                site=ground;return true;
            }
            return false;
        }
        static bool ValidStop(GroundVehicle v,Squad team,Vector3 foot,Vector3 center)
        {
            // A map point includes the user's infantry height offset. Validate
            // the actual supporting surface under the wheel tracks, not the
            // spawn-only pivot test that expects an unoffset chassis position.
            if(foot.y<=Datum.LocalSeaY+.16f)return false;
            var forward=ParaFlight.Horizontal(center-foot).normalized;
            var side=Vector3.Cross(Vector3.up,forward)*Mathf.Max(.8f,v.definition.width*.42f);
            var extent=forward*Mathf.Max(1f,v.definition.length*.42f);
            for(int i=0;i<4;i++)
            {
                var point=foot+(i<2?extent:-extent)+(i%2==0?side:-side);
                if(!WalkSurface.GroundNear(point,team.Vehicle,v,.04f,1.1f,1.1f,out var floor)||
                   floor.y<=Datum.LocalSeaY+.16f||!WalkSurface.Free(floor,team.Vehicle,v)||
                   !WalkSurface.Segment(foot,floor,team.Vehicle,v))return false;
            }
            return true;
        }

        static Result Request(Player p,Squad s,Option option,Result r)
        {
            var unit=option.Vehicle;
            if(!unit||unit.NetId!=option.Net||!Available(unit,s,p,out var pilot,out _)||pilot!=option.Pilot)
                return Reject(r,"Transport no longer available   /   Refresh the list");
            if(!PickupSite(unit,s,out var site))return Reject(r,"No accessible pickup site   /   Move to open ground");
            var j=new Job{Vehicle=unit,Team=s,Customer=p,Crew=pilot,Kind=Task.Pickup,Count=s.AliveCount,Point=site,
                Deadline=Time.time+30f,State=Phase.Offered,Status="PICKUP REQUEST"};
            if(pilot)
            {
                Register(j);
                return OK(r,"Pickup sent   /   "+Callsign(pilot));
            }
            string issue=Dispatch(j);
            if(issue!=null)return Reject(r,issue);
            Register(j);
            return OK(r,WalkNotice(j)??"Pickup dispatched   /   U for status");
        }

        static void HoldForTransport(Job j)
        {
            if(!VcsFollow.TaskAvailable(j.Team))return;
            if(VcsFollow.Active(j.Team))
            {
                if(PickupWalk(j)<=60f)j.ResumeFollow=VcsFollow.PauseForPickup(j.Team);
            }
            else VcsFollow.HoldForTask(j.Team);
        }

        static string Dispatch(Job j)
        {
            var u=j.Vehicle;
            if(!u||u.disabled||!j.Team||!j.Customer||!VcsFollow.TaskAvailable(j.Team))
                return "Squad or transport unavailable";
            float range=VcsFerry.Range(u,j.Point);
            if(u is Aircraft a)
            {
                if(a.Player||!AircraftBoardingOrder.HasSeats(j.Team,a))return "Air transport unavailable";
                string result=VcsAirPolicy.DispatchPassenger(a,j.Point.ToLocalPosition(),out bool accepted);
                if(!accepted)return result;
                if(!VcsAirPolicy.Trip(a,out j.Plan,out _,out _))return "No AI pilot available";
            }
            else
            {
                var v=(GroundVehicle)u;
                if(!VcsVehicle.TransportFree(v,j.Customer)||!v.UnitCommand||v.GetHoldOrderedByPlayer())
                    return "Driver unavailable";
                if(range>20f||v.rb.linearVelocity.sqrMagnitude>1f)
                {
                    if(v.GetHoldPosition())v.SetHoldPosition(false);
                    var route=GroundTransport.destinations.GetOrCreateValue(v);
                    uint revision=route.MapRevision;
                    if(!NativeDestinationApi.TrySend(v.UnitCommand,j.Point,j.Customer)||
                       v.UnitCommand.GetCommandCached().player!=j.Customer||route.MapRevision==revision||
                       v.GetDestination()!=route.Target)return "Driver could not accept this route";
                    j.GroundRoute=true;j.Revision=route.MapRevision;
                    j.Point=route.Target;
                }
            }
            // A squad already following its player must be able to walk to a
            // distant pickup. End that order normally when boarding begins.
            HoldForTransport(j);
            j.State=Phase.Inbound;j.Status="INBOUND";j.LastMotion=Time.time;
            j.Deadline=Time.time+Mathf.Max(170f,range/(u is Aircraft?24f:5f)+140f);
            // An aircraft can arrive well before infantry walking from a
            // distant request. Budget for the walk down to boarding range.
            j.Deadline+=Mathf.Max(0,PickupWalk(j)-60f)/2f;
            j.LastPosition=u.transform.position.ToGlobalPosition();
            if(u is GroundVehicle ground&&j.GroundRoute)NudgeRoute(j,ground);
            return null;
        }

        // A successful network command is not proof of a drivable route:
        // native NoNetwork/NoConnection can leave the destination with zero
        // steering points. Give that same pathfinder one checked local leg.
        // Leave the native road graph, obstacle avoidance and wheel AI in charge.
        static bool Lane(GroundVehicle v,Unit owner,Vector3 heading,float length,out GlobalPosition waypoint)
        {
            waypoint=default;
            var at=v.transform.position;
            if(!WalkSurface.GroundNear(at,owner,v,.04f,1.4f,3.8f,out var floor)||
               floor.y<=Datum.LocalSeaY+.16f)return false;
            var right=Vector3.Cross(Vector3.up,heading)*Mathf.Max(1f,v.definition.width*.56f);
            int steps=Mathf.CeilToInt(length/4f);
            for(int lane=0;lane<3;lane++)
            {
                var origin=floor+(lane==0?Vector3.zero:lane==1?right:-right);
                var from=origin;
                for(int i=1;i<=steps;i++)
                {
                    var p=origin+heading*(i*length/steps);p.y=from.y;
                    if(!WalkSurface.GroundNear(p,owner,v,.04f,1.45f,1.45f,out var next)||
                       next.y<=Datum.LocalSeaY+.16f||!WalkSurface.Free(next,owner,v)||
                       !WalkSurface.Segment(from,next,owner,v))return false;
                    from=next;
                }
                if(lane==0)waypoint=from.ToGlobalPosition();
            }
            return true;
        }

        static void NudgeRoute(Job j,GroundVehicle v)
        {
            if(j.GroundRoute)RecoverRoute(v,j.Point,ref j.TurnAt,ref j.Turns,j.LastMotion,j.Team);
        }

        // Call with the last position-change time on a confirmed AI assignment.
        // Caller owns its order revision and the recovery timers for this vehicle.
        internal static void RecoverRoute(GroundVehicle v,GlobalPosition mark,ref float turnAt,ref int turns,
            float lastMotion,Squad squad=null)
        {
            if(!v||!v.IsServer||v.disabled||!v.rb||!v.isActiveAndEnabled||v.GetHoldPosition()||
               v.GetHoldOrderedByPlayer()||v.IsSlung()||ModCompatibility.PlayerDriving(v))return;
            Unit owner=squad?squad.Vehicle:null;
            var path=F.Get<PathfindingAgent>(v,"pathfinder");
            if(path==null||path.IsOnBridge()||F.Get<Transform>(path,"movingTarget"))return;
            var waypoints=F.Get<List<GlobalPosition>>(path,"waypoints");
            if(waypoints==null)return;
            var at=v.transform.position;
            var delta=ParaFlight.Horizontal(mark.ToLocalPosition()-at);
            if(delta.sqrMagnitude<=24f*24f)return;
            var heading=ParaFlight.Horizontal(v.transform.forward).normalized;
            if(waypoints.Count==0&&Time.time>=turnAt)
            {
                var length=Mathf.Min(72f,delta.magnitude);
                if(Lane(v,owner,delta.normalized,length,out var leg))
                {
                    path.AddWaypoint(leg);
                    F.Set(v,"resetStationary",true);
                }
                else if(Time.time-lastMotion<8f)
                {
                    turnAt=Time.time+3f;
                    return;
                }
            }
            if(v.rb.linearVelocity.sqrMagnitude>1f||Time.time<turnAt)return;
            var first=waypoints.Count==0?delta:ParaFlight.Horizontal(waypoints[0].ToLocalPosition()-at);
            bool boxed=Vector3.Dot(heading,first.normalized)<-.91f;
            if(!boxed&&Time.time-lastMotion<8f)return;
            turnAt=Time.time+13f;
            int side=Vector3.Dot(first,v.transform.right)<0?-1:1;
            if(turns++%2==1)side=-side;
            for(int i=0;i<2;i++,side=-side)
            {
                // In particular a wheeled carrier facing exactly away from
                // the requested point has no steering sign until it turns.
                var toward=Quaternion.AngleAxis(side*(boxed?72f:44f),Vector3.up)*heading;
                // Native steering looks ahead 20 m toward the second
                // node. A 21 m turn can be consumed before a wheel moves.
                float length=boxed?35f:29f;
                if(!Lane(v,owner,toward,length,out var spot))continue;
                path.InsertWaypoints(new List<GlobalPosition>{spot});
                F.Set(v,"resetStationary",true);
                return;
            }
        }

        static bool OurRoute(Job j,GroundVehicle v)
        {
            if(!v||v.disabled||!v.UnitCommand||VcsVehicle.Driving(v)||VcsDeployment.Escorting(v)||!j.GroundRoute||
                v.UnitCommand.GetCommandCached().player!=j.Customer||
                v.GetHoldOrderedByPlayer()||v.GetDestination()!=j.Point)return false;
            return GroundTransport.destinations.TryGetValue(v,out var route)&&route.MapRevision==j.Revision;
        }
        static bool OurFlight(Job j,Aircraft a)=>a&&!a.disabled&&!a.Player&&VcsAirPolicy.PickupOrder(a,j.Plan)!=null&&
            VcsAirPolicy.Trip(a,out var mission,out _,out _)&&mission==j.Plan;
        static void Recall(Job j)
        {
            if(j.UserPilot||!j.Vehicle||j.Vehicle.disabled||j.Vehicle.HQ.Value!=j.Side||Operator(j.Vehicle)||
               j.Team&&(j.Team.Mode==SquadMode.Boarding||j.Team.GroundPickupCarrier))return;
            if(j.Vehicle is Aircraft a&&OurFlight(j,a))
            {
                foreach(var p in a.pilots)
                    if(p&&p.currentState is InfantryTransportPilotState state&&state.plan==j.Plan&&!state.finished)
                    {state.Finish(false,"Pickup cancelled",!CanApproach(a));return;}
                SortieEnded(a,true,false);
            }
            else if(j.Vehicle is GroundVehicle v&&OurRoute(j,v))
                v.UnitCommand.SetDestination(v.transform.position.ToGlobalPosition(),false);
        }

        static bool Committed(Job j)
        {
            if(j.Kind!=Task.Pickup||j.State==Phase.Offered||j.State==Phase.Starting||
               !j.Vehicle||j.Vehicle.disabled||j.Vehicle.NetId!=j.Net||j.Vehicle.NetworkHQ!=j.Side||
               !j.Team||!j.Team.Vehicle||j.Team.Vehicle.disabled||j.Team.Vehicle.NetId!=j.TeamNet||
               j.Team.AliveCount==0||j.Team.Vehicle.NetworkHQ!=j.Side)return false;
            return (j.Team.Mode==SquadMode.Carried||j.Team.Mode==SquadMode.Boarding)&&
                   j.Team.CarrierId==j.Vehicle.persistentID.Id||j.Vehicle is GroundVehicle v&&j.Team.GroundPickupCarrier==v;
        }

        // Cargo, the available ramps and the squad itself can change between
        // the quote, the pilot's answer and touchdown. Recheck on the host
        // without walking the manifest every frame. Once boarding starts the
        // native transfer owns its seats and handles interruption/death.
        static string PickupConflict(Job j)
        {
            var s=j.Team;
            if(!VcsFollow.TaskAvailable(s)||!SquadOwnership.CanCommand(s,j.Customer)||
               s.AfterShelterPickup||s.ChargeOrder!=null||FieldOperators.Count(s)>0||VcsMedicalEvac.Assigned(s))
                return "Squad has another assignment";
            j.Count=s.AliveCount;
            if(j.Vehicle is Aircraft a)
            {
                if(!a.isActiveAndEnabled||!a.rb||!a.weaponManager||a.weaponStations==null||
                   VcsRecon.Assigned(a)||VcsMedicalEvac.Assigned(a)||VcsFerry.Assigned(a)||Stabo.Attached(a)!=null)
                    return "Aircraft no longer available";
                if(FieldCabin.BlocksTroopRamp(a)||DoorRouting.Mask(a,DoorOperation.Pickup)==0||
                   Motorbikes.Is(s.Spec)&&!Motorbikes.RampAvailable(a))return "Boarding entrance no longer available";
                if(!AircraftBoardingOrder.HasSeats(s,a)||Transport.ReturnSeat(a,s)<0)
                    return "Aircraft no longer has room for this squad";
            }
            else if(!(j.Vehicle is GroundVehicle v)||!v.isActiveAndEnabled||!v.rb||v.IsSlung()||
                GroundTransport.Capacity(v.definition)<j.Count||GroundTransport.active.ContainsKey(v.persistentID.Id)||
                GroundTransport.escorts.ContainsKey(v)||GroundTransport.Passenger(v)||VcsDeployment.Escorting(v))
                return "Vehicle occupied or reassigned";
            return null;
        }

        static bool AlternatePickup(Job j,Aircraft a)
        {
            var order=VcsAirPolicy.PickupOrder(a,j.Plan);
            if(order==null||j.Plan.AlternateAttempts>=2||a.radarAlt<8f||a.pilots==null||
                !AirPickupSite(a,j.Team,out var alternate,j)||(alternate-j.Point).sqrMagnitude>80f*80f)return false;
            foreach(var pilot in a.pilots)
            {
                if(!pilot||!(pilot.currentState is InfantryTransportPilotState state)||state.finished||state.plan!=j.Plan)continue;
                // Keep the pilot's existing approach and deceleration. Only
                // the touchdown point changes, never the passenger manifest.
                j.Plan.AlternateAttempts++;
                state.SetAlternate(a.GlobalPosition(),alternate,Insertion.Ground);
                var previous=PickupWalk(j);
                order.Point=j.Point=alternate;
                j.Deadline+=Mathf.Max(0,PickupWalk(j)-Mathf.Max(60f,previous))/2f;
                VcsAirPolicy.RenewSite(a);
                Publish(j,true);
                Message(j.Customer,WalkNotice(j)??"Landing area obstructed   /   Pilot moved the pickup nearby");
                return true;
            }
            return false;
        }

        static void AdvancePickup(Job j)
        {
            if(j.State==Phase.Starting){Launch(j);return;}
            var s=j.Team;
            var u=j.Vehicle;
            var a=u as Aircraft;
            var v=u as GroundVehicle;
            if(s.Mode!=SquadMode.Ground||j.State==Phase.Boarding||s.GroundPickupCarrier||s.F7PickupAircraft)
            {End(j,"Boarding cancelled",true);return;}
            if(Time.time>=j.FitAt)
            {
                j.FitAt=Time.time+1.25f;
                string conflict=PickupConflict(j);
                if(conflict!=null){End(j,conflict,true);return;}
            }
            if(Time.time>=j.Deadline)
            {End(j,"Pickup timed out   /   Select another site",true);return;}
            if(!j.UserPilot)
            {
                // The standard passenger destination command needs 20%
                // fuel. Preserve that reserve through boarding.
                if(a&&a.GetFuelLevel()<.21f)
                {End(j,"Low fuel   /   Request another aircraft",true);return;}
                if(a&&(!OurFlight(j,a)||!CanApproach(a)||!AllowsRelease(a))||
                   v&&(v.IsSlung()||ModCompatibility.PlayerDriving(v)||j.GroundRoute&&!OurRoute(j,v)||
                        !j.GroundRoute&&VcsDeployment.Escorting(v)))
                {End(j,"Transport unavailable or reassigned",true);return;}
                if(a&&Time.time>=j.CheckAt)
                {
                    j.CheckAt=Time.time+1f;
                    VcsAirPolicy.RenewSite(a);
                    float remaining=VcsFerry.Range(a,j.Point);
                    if(remaining<280f&&!SiteSafe(a,j.Point.ToLocalPosition()))
                    {End(j,"Pickup site under threat",true);return;}
                    // Empty-inbound flights use the native Fly routine, but
                    // bypass its cargo-release logic. Keep the final approach
                    // footprint check if a vehicle has driven onto the site.
                    if(remaining<250f&&!a.IsLanded()&&!PickupFootprint(a,j.Point.ToLocalPosition())&&
                        !AlternatePickup(j,a))
                    {End(j,"Landing area blocked   /   Request another pickup",true);return;}
                }
            }
            var here=u.transform.position.ToGlobalPosition();
            float distance=VcsFerry.Range(u,j.Point);
            float squadDistance=(u.transform.position-s.transform.position).sqrMagnitude;
            float speedSq=(a?a.rb:v.rb).linearVelocity.sqrMagnitude;
            bool stopped=v&&j.UserPilot?CrewStopped(v):speedSq<.42f&&(!a||Transport.GroundSafe(a));
            // The suggested site guides a human pilot. A safe touchdown
            // beside the actual team also counts if they moved off the mark.
            bool rendezvous=a&&j.UserPilot&&stopped&&squadDistance<=60f*60f;
            bool close=rendezvous||distance<(j.UserPilot?65f:a?30f:24f);
            if(rendezvous&&distance>8f)j.Point=here;
            if(!stopped||!close)
            {
                j.StillSince=0;
                if(v&&!j.UserPilot)
                {
                    if((here-j.LastPosition).sqrMagnitude>9f){j.LastMotion=Time.time;j.LastPosition=here;}
                    if(j.GroundRoute&&Time.time>=j.CheckAt)
                    {
                        j.CheckAt=Time.time+1.5f;
                        NudgeRoute(j,v);
                    }
                    if(Time.time>j.LastMotion+50f)
                    {End(j,"Driver cannot reach the pickup   /   Try another site",true);return;}
                }
                Status(j,Phase.Inbound,close?a?"LANDING":"STOPPING":
                    v&&!j.UserPilot&&j.GroundRoute&&Time.time>j.LastMotion+8f?"REROUTING":"INBOUND");
                return;
            }
            if(a&&j.UserPilot&&ExitInUse(a,s))
            {
                // An unloading squad keeps its physical exit. Do not spend
                // the blocked-door retry budget while the native ramp is busy.
                j.StillSince=0;
                Status(j,Phase.Waiting,"WAIT FOR EXIT TO CLEAR");return;
            }
            if(j.StillSince==0)j.StillSince=Time.time;
            if(Time.time<j.StillSince+.6f||Time.time<j.BoardAt)return;
            j.BoardAt=Time.time+1f;
            if(squadDistance>(a?3600f:8100f))
            {
                if(a&&!j.UserPilot)j.StillSince=Time.time;
                Status(j,Phase.Waiting,"MOVE SQUAD TO PICKUP");return;
            }
            if(VcsFollow.Active(s))j.ResumeFollow=VcsFollow.PauseForPickup(s);
            else VcsFollow.EndForTask(s);
            bool accepted=false;
            if(a)
            {
                if(!AircraftBoardingOrder.HasSeats(s,a)||Transport.ReturnSeat(a,s)<0)
                {End(j,"No free seats remaining",true);return;}
                accepted=Embark.Begin(s,a);
            }
            else
            {
                GroundTransport.Board(v,s,out accepted);
                if(accepted&&j.GroundRoute&&GroundTransport.destinations.TryGetValue(v,out var route)&&route.MapRevision==j.Revision)
                {
                    // The pickup point was a drive order, never a drop-off.
                    route.Used=true;
                    if(GroundTransport.active.TryGetValue(v.persistentID.Id,out var transfer))
                        transfer.ResumeVehicleRoute=false;
                    j.GroundRoute=false;
                }
            }
            Status(j,accepted?Phase.Boarding:Phase.Waiting,accepted?"BOARDING   /   HOLD STEADY":"ENTRANCE BLOCKED   /   RETRYING");
            if(!accepted&&Time.time>j.StillSince+36f)End(j,"Doorway blocked   /   Try a new pickup site",true);
        }

        internal static bool BoardingPermit(Squad s,Aircraft a,Player p)=>a&&s&&p&&
            bookings.TryGetValue(s,out var j)&&j.Kind==Task.Pickup&&j.Vehicle==a&&
            (j.State==Phase.Inbound||j.State==Phase.Waiting)&&j.Customer==p&&j.Crew==a.Player&&
            j.Running&&j.Deadline>Time.time&&Valid(j)&&!ExitInUse(a,s);

        // Reserve only the actual pickup. Empty AI flights must not trigger the
        // delivery state's no-cargo exit while on the way to collect passengers.
        [HarmonyPatch(typeof(AircraftLandingZones),"Compatible")]
        static class EmptyInbound
        {
            static void Postfix(Aircraft __0,Insertion __1,MountedUnit[] __2,ref bool __result)
            {
                if(!__result&&__0&&__1==Insertion.Ground&&__2!=null&&__2.Length==0&&
                   jobs.TryGetValue(__0,out var j)&&j.Kind==Task.Pickup&&!j.UserPilot&&j.Team&&
                   VcsAirPolicy.PickupOrder(__0,j.Plan)!=null&&j.Team.Mode==SquadMode.Ground&&
                   AircraftBoardingOrder.HasSeats(j.Team,__0))__result=true;
            }
        }
        static bool Reserved(Unit u,Squad s)
        {
            if(!u||!u.IsServer||!s)return false;
            if(Returning(u)||u is Aircraft supply&&supplyJobs.ContainsKey(supply)||LiftReserved(u,s))return true;
            if(bookings.TryGetValue(s,out var other)&&other.Kind==Task.Pickup&&
               (other.Vehicle!=u||other.State==Phase.Offered||other.State==Phase.Starting||
                other.FlightDesk&&!BoardingPermit(s,u as Aircraft,other.Customer)))return true;
            if(u is Aircraft a&&HeldSeats(a,s)>0&&!AircraftBoardingOrder.HasSeats(s,a))return true;
            return jobs.TryGetValue(u,out var j)&&j.Kind==Task.Pickup&&
                (j.Team!=s||j.State==Phase.Offered||j.State==Phase.Starting);
        }
        // Only a player who could move all current passengers may walk
        // another team into an AI cabin. A pilot's own consent flow remains
        // separate. Check teams already on the ramp as well as those seated.
        internal static bool SharesCabin(Aircraft a,Squad s,Player p)
        {
            foreach(var other in Squad.Live)
            {
                if(!other||other==s||!other.Vehicle||other.Vehicle.disabled)continue;
                if(other.AfterShelterPickup!=a&&other.F7PickupAircraft!=a&&
                   (other.CarrierId!=a.persistentID.Id||
                    other.Mode!=SquadMode.Boarding&&other.Mode!=SquadMode.Carried))continue;
                if(VcsLink.Assignment(other)!=0||VcsLink.PassengerReserved(other)||
                   VcsMedicalEvac.Assigned(other)||!CanOrderPassengers(other,p))return false;
            }
            return true;
        }

        [HarmonyPatch(typeof(Embark),nameof(Embark.Begin))]
        static class AirReservation
        {
            static bool Prefix(Squad __0,Aircraft __1)
            {
                if(Reserved(__1,__0))return false;
                if(!__0||!__1||!__1.IsServer||VcsMedicalEvac.Assigned(__1))return true;
                var rider=VcsLink.Controller(__0);
                if(!__1.Player)return !ParkedDoor(__1)&&VcsAirMission.ExitState(__1)==null&&
                    (!rider||SharesCabin(__1,__0,rider));
                return !rider||rider==__1.Player||BoardingPermit(__0,__1,rider);
            }
            static void Postfix(Squad __0,Aircraft __1,bool __result)
            {
                if(__result)WatchBoarding(__0,__1);
            }
        }
        [HarmonyPatch(typeof(GroundTransport),nameof(GroundTransport.Board))]
        static class GroundReservation
        {
            static bool Prefix(GroundVehicle __0,Squad __1,ref bool __2,ref string __result)
            {
                if(Reserved(__0,__1))
                {__2=false;__result="Transport or squad reserved for a pickup";return false;}
                if(!__0||!__0.IsServer||!__1)return true;
                var crew=VcsVehicle.TransportCrew(__0);
                var rider=VcsLink.Controller(__1);
                if(CrewPickup(__0,__1,rider,crew))
                {
                    if(CrewStopped(__0))return true;
                    __2=false;__result="Wait for the driver to stop";return false;
                }
                // Public squad ownership must not let two players force
                // boarding (and therefore the parking brake) on one another.
                if((!rider||crew==rider||!crew&&!ModCompatibility.PlayerDriving(__0))&&
                    VcsVehicle.CrewAllowsBoarding(__0,__1))return true;
                __2=false;__result="Request a pickup from the crew before boarding";return false;
            }
            static void Postfix(GroundVehicle __0,Squad __1,bool __2)
            {
                if(!__2||!__0||!__1)return;
                WatchBoarding(__1,__0);
                if(!jobs.TryGetValue(__0,out var j)||
                    j.Kind!=Task.Pickup||j.Team!=__1||!j.UserPilot||
                    !GroundTransport.active.TryGetValue(__0.persistentID.Id,out var ride)||
                    ride.Vehicle!=__0||ride.Squad!=__1)return;
                VcsVehicle.RecordCrew(__0,crewRights.GetOrCreateValue(ride));
            }
        }

        [HarmonyPatch(typeof(GroundTransport),nameof(GroundTransport.Unload))]
        static class AgreedStop
        {
            static bool Prefix(GroundVehicle __0,ref bool __1,ref string __result)
            {
                // In a two-player ride a moving driver's brake belongs to
                // the driver. A passenger may dismount only at a safe stop.
                if(!__0||!__0.IsServer||!GroundTransport.active.TryGetValue(__0.persistentID.Id,out var ride)||
                    !crewRights.TryGetValue(ride,out _)||!VcsVehicle.TransportCrew(__0)||
                    CrewStopped(__0))return true;
                __1=false;__result="Wait for the driver to stop";return false;
            }
        }

        internal static bool ContinuePassenger(InfantryTransportPilotState state,Pilot pilot)
        {
            var a=pilot.aircraft;
            if(a&&ContinueReturn(a,state))return false;
            if(!a||jobs.Count==0||!jobs.TryGetValue(a,out var j)||j.Kind!=Task.Pickup||
               j.UserPilot||state.plan!=j.Plan||state.finished||VcsAirPolicy.PickupOrder(a,j.Plan)==null)return true;
            if(j.Team&&j.Team.Mode==SquadMode.Carried&&j.Team.CarrierId==a.persistentID.Id)
            {
                Park(j,a,state,pilot);
                End(j,"Squad aboard   /   Choose Destination in Commands");
                return false;
            }
            var here=a.GlobalPosition();
            var delta=ParaFlight.Horizontal(j.Point-here);
            state.Fly(here,delta,delta.magnitude);
            return false;
        }

        sealed class WaitingFlight
        {
            internal Aircraft Aircraft;
            internal Pilot Pilot;
            internal Squad Team;
            internal FactionHQ Side;
            internal uint Net;
            internal float After;
        }
        static readonly List<WaitingFlight> waitingFlights=new();
        // A second squad can be present after a pilot handoff or a compatible
        // boarding. An unattended pickup returns only once every soldier is
        // clear of the doors and no passenger still has control or a claim.
        static bool CabinReleased(Aircraft a,out bool loaded)
        {
            loaded=false;
            foreach(var t in Squad.Live)
            {
                if(!t||!t.Vehicle||t.Vehicle.disabled)continue;
                if(t.F7PickupAircraft==a||t.AfterShelterPickup==a)return false;
                if(t.CarrierId!=a.persistentID.Id)continue;
                if(t.Mode==SquadMode.Boarding||t.Mode==SquadMode.Deploying||t.Mode==SquadMode.Paradropping)return false;
                if(t.Mode!=SquadMode.Carried)continue;
                if(t.Vehicle.NetworkHQ!=a.NetworkHQ||VcsLink.Assignment(t)!=0||VcsLink.PassengerReserved(t)||
                    Assigned(t)||VcsMedicalEvac.Assigned(t))return false;
                loaded=true;
            }
            return CSAR.Count(a)==0&&Transport.Fresh(a).Length==0;
        }

        static void ReturnFlights()
        {
            // A requested pickup has no implicit destination. Give the
            // passenger time to set one. F9 or disconnect cannot strand a
            // loaded AI helicopter at the pickup indefinitely.
            for(int i=waitingFlights.Count-1;i>=0;i--)
            {
                var flight=waitingFlights[i];
                var a=flight.Aircraft;var pilot=flight.Pilot;var s=flight.Team;
                if(!a||a.disabled||a.NetId!=flight.Net||a.Player||a.NetworkHQ!=flight.Side||
                   !pilot||pilot.aircraft!=a||Assigned(a)&&!ParkedDoor(a)||VcsMedicalEvac.Assigned(a)||
                   VcsRecon.Assigned(a)||VcsFerry.Assigned(a))
                {waitingFlights.RemoveAt(i);continue;}
                bool ours=s&&s.Vehicle&&!s.Vehicle.disabled&&s.CarrierId==a.persistentID.Id;
                // Opening a door installs a temporary flight state. The old
                // parked pilot resumes on cancel or after the last passenger
                // leaves, so retain the return assignment during that stop.
                if(ParkedDoor(a)||pilot.currentState is InfantryTransportPilotState&&VcsAirMission.ExitState(a)!=null)
                {flight.After=Time.time+12f;continue;}
                if(!(pilot.currentState is PilotParkedState)||VcsAirPolicy.Pending(a)!=null||
                    VcsAirPolicy.Trip(a,out _,out _,out _))
                {waitingFlights.RemoveAt(i);continue;}
                if(ours&&(VcsLink.Assignment(s)!=0||s.Mode==SquadMode.Deploying||
                   s.Mode==SquadMode.Paradropping||s.Mode==SquadMode.Boarding))
                {flight.After=Time.time+12f;continue;}
                if(Time.time<flight.After)continue;
                flight.After=Time.time+15f;
                if(!Transport.GroundSafe(a)||!CanApproach(a)||!CabinReleased(a,out bool loaded))continue;
                if(FixedWing(a))
                {
                    if(loaded){Transport.Execute(a,1);continue;}
                    var taxi=F.Get<AIPilotTaxiState>(pilot,"AITaxiState");
                    if(taxi==null)continue;
                    SortieEnded(a,true,false);
                    pilot.SwitchState(taxi);
                    waitingFlights.RemoveAt(i);continue;
                }
                if(loaded)
                {
                    if(!IdleCabin(a))continue;
                    if(!VcsMedicalEvac.FindHome(a,a.transform.position,null,out _,out var site))continue;
                    VcsAirPolicy.DispatchPassenger(a,site.ToLocalPosition(),out bool accepted);
                    if(!accepted)continue;
                }
                else if(Transport.SeatsUsed(a)==0&&F.Get<AIHeloTakeoffState>(pilot,"AIHeloTakeoffState") is AIHeloTakeoffState takeoff)
                {
                    SortieEnded(a,true,false);
                    pilot.SwitchState(takeoff);
                }
                waitingFlights.RemoveAt(i);
            }
        }

        static void Park(Job j,Aircraft a,InfantryTransportPilotState state,Pilot pilot)
        {
            // Do not let the delivery state immediately drop the newly boarded
            // squad at its pickup site. The next passenger T order can launch
            // a parked pilot using the existing takeoff and landing controls.
            if(state.finished||!OurFlight(j,a)||!Transport.GroundSafe(a))return;
            var parked=F.Get<PilotParkedState>(pilot,"parkedState")??new PilotParkedState();
            state.CancelForReplacement();
            SortieEnded(a,false,false);
            pilot.SwitchState(parked);
            waitingFlights.Add(new WaitingFlight{Aircraft=a,Pilot=pilot,Net=a.NetId,Team=j.Team,Side=j.Side,After=Time.time+16f});
            var input=a.GetInputs();
            if(input!=null){input.throttle=0;input.brake=1;}
        }
        static void OnBoard(Job j)
        {
            WatchBoarding(j.Team,j.Vehicle,j.Customer);
            if(j.Vehicle is Aircraft a&&!j.UserPilot&&OurFlight(j,a))
                foreach(var p in a.pilots)
                    if(p&&p.currentState is InfantryTransportPilotState state&&state.plan==j.Plan)
                    {Park(j,a,state,p);break;}
            End(j,"Squad aboard   /   Choose Destination in Commands");
        }
    }

}
