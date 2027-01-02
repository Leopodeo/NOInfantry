using static NOInfantry.Squads.AIAircraftPolicy;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // The pilot owns the flight. Passenger selection, member changes and F9
    // must never start, restart or cancel it. Only Assign changes a route.
    internal static partial class VcsAirMission
    {
        internal static bool Plan(Aircraft a,out GlobalPosition point,out string status)
        {
            point=default;
            status=null;
            if(!a||!a.IsServer||a.disabled||a.Player!=null||!Transport.Supported(a.definition))return false;
            if(ExitState(a) is VcsPilotRide stop)
            {
                point=stop.Route.Site;
                status=stop.ExitStatus;
                return true;
            }
            if(VcsAirPolicy.Trip(a,out var plan,out var paused,out var unloading))
            {
                point=plan.Site;
                float range=ParaFlight.Horizontal(point.ToLocalPosition()-a.transform.position).magnitude;
                status=unloading?"DEPLOYING":paused?"FLIGHT PAUSED":
                    plan.Method==Insertion.Rope?"FAST ROPE":
                    plan.Method==Insertion.Parachute?
                        (plan.Authored?(plan.AuthoredJumpMode==0?"STRAIGHT DROP":plan.AuthoredJumpMode==1?"HALO":"HAHO"):"PARADROP"):
                    a.IsLanded()?(range<28f?"TOUCHDOWN":"TAKEOFF"):
                    range<45f?"LANDING":range<250f?"APPROACH":"IN TRANSIT";
                return true;
            }
            var order=VcsAirPolicy.Pending(a);
            if(order==null)return false;
            point=order.Point;
            status=AircraftLandingZones.Name(order.Mode);
            return true;
        }

        internal static string AssignJump(Player p,Squad s,Aircraft a,GlobalPosition mark,byte mode,out bool accepted)
        {
            accepted=false;
            if(p?.HQ==null||!s||!s.Server||!s.Initialized||s.AliveCount==0||
                !SquadOwnership.CanCommand(s,p)||!VcsLink.Controls(p,s)&&!VcsDeployment.LiftPermit(p,s,a)||
                !a||!a.IsServer||a.disabled||a.HQ.Value!=p.HQ||a.NetworkHQ!=p.HQ||
                s.Mode!=SquadMode.Carried||s.CarrierId!=a.persistentID.Id)
                return "This passenger assignment ended.";
            if(a.Player!=null||p.Aircraft==a)return "The pilot controls airborne release.";
            if(VcsJourney.Reserved(s,a))return VcsJourney.MedicalNotice(s);
            if(ExitState(a)!=null||VcsTransport.ParkedDoor(a))return "Finish or cancel the pending exit first.";
            if(!Plugin.IndividualAirdrop.Value||!ParachuteKit.Available(s))return ParachuteKit.Missing;
            if(mode!=0&&!ParachutePlan.Capable(s.Spec))return "This team has straight chutes only.";
            if(!VcsTransport.SharesCabin(a,s,p))return "Another player shares the cabin. The pilot controls release.";
            if(a.GetFuelLevel()<.2f)return "Insufficient fuel for a new trip.";
            if(!AircraftLandingZones.Surface(mark,out var surface)||
                ParaFlight.Horizontal(surface.ToLocalPosition()-a.transform.position).sqrMagnitude>60000f*60000f)
                return "Mark open ground inside the transport service area.";
            return VcsAirPolicy.DispatchJump(s,a,surface.ToLocalPosition(),mode,out accepted);
        }
        internal static string Assign(Player player,Squad s,Aircraft a,GlobalPosition mark,out bool accepted,bool rope=false,RotorStyle style=RotorStyle.Auto)
        {
            accepted=false;
            if(player?.HQ==null||!s||!s.Server||!s.Initialized||s.AliveCount==0||
                !SquadOwnership.CanCommand(s,player)||!VcsLink.Controls(player,s)&&!VcsDeployment.LiftPermit(player,s,a)||
                !a||!a.IsServer||a.disabled||a.HQ.Value!=player.HQ||a.NetworkHQ!=player.HQ||
                s.Mode!=SquadMode.Carried||s.CarrierId!=a.persistentID.Id)
                return "Take control of a friendly passenger first.";
            if(VcsJourney.Reserved(s,a))return VcsJourney.MedicalNotice(s);
            if(a.Player!=null||player.Aircraft==a)return "The pilot controls this flight.";
            if(VcsTransport.StartingLift(a))return "Wait for all assigned squads to board.";
            if(ExitState(a)!=null||VcsTransport.ParkedDoor(a))return "Wait for the requested exit or cancel it first.";
            if(!Transport.Supported(a.definition)||KarTransport.Is(a.definition)||
                AIAircraftPolicy.FixedWing(a)||!AIAircraftPolicy.AllowsRelease(a)||
                DoorRouting.Mask(a,rope?DoorOperation.Rope:DoorOperation.Ground)==0)
                return rope?"This pilot cannot fast rope.":"AI ground delivery is unavailable for this aircraft.";
            if(rope&&(!TransportPolicy.FastRopeEnabled||Motorbikes.Is(s.Spec)||Stabo.Attached(a)!=null))
                return "Fast rope unavailable for this team or aircraft.";
            if(!a.isActiveAndEnabled||a.HasEjected()||a.autopilot==null||a.rb==null||a.GetControlsFilter()==null||a.pilots==null||
                a.pilots.Any(p=>p!=null&&F.Get<PilotBaseState>(p,"currentState") is PilotPlayerState))
                return "No available AI pilot.";
            if(!VcsAirPolicy.CanChangeCabin(a))return "Wait until the current flight operation ends.";
            if(a.GetFuelLevel()<.2f)return "Insufficient fuel for a new trip.";
            if(FieldCabin.BlocksTroopRamp(a))return FieldCabin.BlockedTroopRampMessage;
            if(CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a))==0)
                return "Cargo is blocking the troop compartment.";
            var conflict=InfantryManifest.Conflict(a,rope?Insertion.Rope:Insertion.Ground);
            if(conflict!=null)return conflict;
            if(Squad.Live.Any(t=>t&&t!=s&&(t.F7PickupAircraft==a||t.AfterShelterPickup==a||
                t.CarrierId==s.CarrierId&&(t.Mode==SquadMode.Deploying||t.Mode==SquadMode.Boarding))))
                return "Wait for boarding or dismounting to finish.";
            if(!VcsTransport.SharesCabin(a,s,player))return "Another squad shares this flight. Exit once parked.";
            if(rope&&!AircraftLandingZones.Compatible(a,Insertion.Rope,Transport.Fresh(a)))
                return "The current manifest cannot fast rope.";
            foreach(var team in Transport.Carried(a))
                if(Motorbikes.Is(team.Spec)&&(rope||!Motorbikes.RampAvailable(a)))
                    return "Motorbike squad needs a clear rear ramp.";
            if(!AircraftLandingZones.Surface(mark,out var surface))return "Choose a point on land.";
            var site=surface.ToLocalPosition();
            if(rope)
            {
                if(!AIAircraftPolicy.GroundFootprint(a,site,true))return "Choose clear ground below the hover point.";
            }
            else if(!AIAircraftPolicy.TryLandSurface(surface.ToLocalPosition(),a,out site)||
                !AIAircraftPolicy.GroundFootprint(a,site))
                return "Choose open, level ground for the landing zone.";
            var distance=ParaFlight.Horizontal(site-a.transform.position).magnitude;
            if(distance>60000f)return "Landing zone is beyond the transport's service area.";
            return VcsAirPolicy.DispatchPassenger(a,site,out accepted,rope,style);
        }
    }

    internal static partial class VcsAirPolicy
    {
        internal static bool Trip(Aircraft a,out InfantrySortiePlan plan,out bool paused,out bool unloading)
        {
            paused=unloading=false;
            if(a.pilots!=null)
                foreach(var pilot in a.pilots)
                    if(pilot!=null&&F.Get<PilotBaseState>(pilot,"currentState") is InfantryTransportPilotState state&&state.KeepAssignedTask)
                    {
                        plan=state.plan;
                        unloading=state.ReleaseStarted;
                        return true;
                    }
            if(assignments.TryGetValue(a,out var existing)&&existing.Plan!=null)
            {
                plan=existing.Plan;
                paused=existing.Paused;
                return true;
            }
            plan=null;
            return false;
        }

        internal static string DispatchPassenger(Aircraft a,Vector3 site,out bool accepted,bool rope=false,RotorStyle style=RotorStyle.Auto)
        {
            accepted=false;
            if(!CanApproach(a))return "Wait for the pilot to clear the missile warning.";
            if(SiteReserved(a,site))return "Another aircraft is using this landing zone.";
            if(!SiteSafe(a,site))return "The pilot reports hostile contacts at this landing zone.";
            if(NativeLogisticsNeeded(a,a.loadout)||AICargoLogistics0912.LoadedSupply(a)!=null)
                return "This pilot is assigned to a supply flight.";
            if(Trip(a,out var previous,out var paused,out var deploying)&&
                (paused||deploying||previous.Purpose==InfantrySortiePlan.Intent.Rescue))
                return "The current delivery cannot be redirected.";
            var pilot=a.pilots.FirstOrDefault(p=>p!=null);
            if(pilot==null)return "No available AI pilot.";
            var state=F.Get<PilotBaseState>(pilot,"currentState");
            if(!(state is InfantryTransportPilotState||state is AIHeloCombatState||
                state is AIHeloTakeoffState||state is PilotParkedState))
                return "The pilot is busy. Wait until the current maneuver ends.";
            var takeoff=F.Get<AIHeloTakeoffState>(pilot,"AIHeloTakeoffState");
            bool grounded=a.IsLanded();
            if(grounded&&(!Transport.GroundSafe(a)||takeoff==null))
                return "Wait until the aircraft is ready for takeoff.";
            if(state is PilotParkedState&&!grounded)return "No airborne pilot available.";

            var point=site.ToGlobalPosition();
            var plan=new InfantrySortiePlan{ArrivalStyle=style,Goal=point,Site=point,Method=rope?Insertion.Rope:Insertion.Ground,
                Purpose=InfantrySortiePlan.Intent.Reinforce,Authored=true};
            // Flight state is committed only after all permission, seat, pilot
            // and surface checks. A takeoff already in progress keeps its RPM
            // and attitude until the normal combat handoff picks up this order.
            AircraftLandingZones.AttachSpawnOrder(a,new AircraftLandingZones.Order{
                Point=point,Mode=rope?EditorInsertion.FastRope:EditorInsertion.Ground});
            Register(a,plan);
            Remember(a,plan);
            assignments.GetOrCreateValue(a).ReturnAfterTakeoff=false;
            bool arrived=!rope&&grounded&&ParaFlight.Horizontal(site-a.transform.position).sqrMagnitude<28f*28f;
            if(!arrived&&(grounded||state is AIHeloTakeoffState))
            {
                if(!(state is AIHeloTakeoffState))pilot.SwitchState(takeoff);
            }
            else pilot.SwitchState(new InfantryTransportPilotState(plan));
            accepted=true;
            return rope?"Pilot confirmed fast rope.":"Pilot confirmed landing zone.";
        }
    }
}
