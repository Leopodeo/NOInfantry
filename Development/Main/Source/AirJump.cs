using System.Linq;
using UnityEngine;
using static NOInfantry.Squads.AIAircraftPolicy;

namespace NOInfantry.Squads
{
    internal static partial class VcsAirPolicy
    {
        // A passenger order uses the core's whole-cabin release. Validate both
        // live passengers and unopened rails before committing a new route.
        static string JumpManifest(Aircraft a,MountedUnit[] fresh,Squad[] seated,byte mode)
        {
            if(!Plugin.IndividualAirdrop.Value||!AllowsRelease(a)||DoorRouting.Mask(a,DoorOperation.Air)==0)
                return "This aircraft has no available airborne exit.";
            if(FieldCabin.BlocksTroopRamp(a))return FieldCabin.BlockedTroopRampMessage;
            if(CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a))==0)
                return "Cargo is blocking the troop compartment.";
            if(seated.Length==0||!seated.All(ParachuteKit.Available)||!fresh.All(ParachuteKit.Available))
                return "All squads aboard need parachutes for this flight.";
            if(mode!=0&&!seated.Any(t=>ParachutePlan.Capable(t.Spec)))return "No guided parachute team aboard.";
            if(!AircraftLandingZones.Compatible(a,Insertion.Parachute,fresh))
                return "The current manifest cannot make an airborne insertion.";
            return null;
        }

        // Recheck the accepted route on the ordinary takeoff handoff. The
        // actual pilot still computes and checks its own release solution.
        static bool RestoreJump(Aircraft a,InfantrySortiePlan plan,MountedUnit[] fresh)
        {
            var site=plan.Site.ToLocalPosition();
            return JumpManifest(a,fresh,Transport.Carried(a),plan.AuthoredJumpMode)==null&&
                ParachutePlan.LandingZone(plan.Site,out _)&&!SiteReserved(a,site)&&SiteSafe(a,site);
        }

        // Match InfantryTransportPilotState.ConfigureJump without publishing a
        // jump plan or changing pilot, destination or cargo during validation.
        static bool JumpPass(Aircraft a,GlobalPosition mark,byte mode,MountedUnit[] fresh,Squad[] seated)
        {
            bool guided=mode!=0;
            if(!AIInsertionRelease.RampForecast(a,fresh,guided,out float lag,out _,out float span))
            {
                int count=seated.Where(t=>!guided||ParachutePlan.Capable(t.Spec)).Sum(t=>t.AliveCount);
                foreach(var rail in fresh)
                {
                    var team=rail.definition.unitPrefab.GetComponent<Squad>();
                    if(!guided||ParachutePlan.Capable(team.Spec))count+=team.Members.Length;
                }
                lag=DeploymentTempo.Duration(PrimroseCompatibility.Is(a.definition)?.7f:
                    (Transport.IsIbis(a.definition)?2.4f:3.1f)+Mathf.Min(6f,count*.25f*Plugin.AirdropPairInterval.Value));
                span=0f;
            }
            return AIInsertionRelease.Plan(a,a.GlobalPosition(),mark,mode,ParaFlight.Horizontal(a.transform.forward),
                lag,out var solution,false,span)&&solution.Valid;
        }

        internal static string DispatchJump(Squad s,Aircraft a,Vector3 site,byte mode,out bool accepted)
        {
            accepted=false;
            if(mode>2)return "Unknown parachute mode.";
            bool straight=mode==0;
            var rider=VcsLink.Controller(s)??VcsDeployment.LiftCommander(s,a);
            if(!rider||!rider.HQ||!s||!s.Server||!s.Initialized||!s.Vehicle||s.Vehicle.disabled||s.AliveCount==0||
                !a||!a.IsServer||!a.LocalSim||a.disabled||!a.isActiveAndEnabled||!a.persistentID.IsValid||
                a.NetworkHQ!=rider.HQ||a.HQ.Value!=rider.HQ||s.Vehicle.NetworkHQ!=rider.HQ||
                s.Mode!=SquadMode.Carried||s.CarrierId!=a.persistentID.Id||!SquadOwnership.CanCommand(s,rider))
                return "Take control of a friendly passenger first.";
            if(a.Player||rider.Aircraft==a)return "The pilot controls this flight.";
            if(!Transport.Supported(a.definition)||KarTransport.Is(a.definition)||a.HasEjected()||
                !a.rb||a.autopilot==null||a.GetControlsFilter()==null||!CanChangeCabin(a))
                return "No available AI transport pilot.";
            if(VcsJourney.Reserved(s,a))return VcsJourney.MedicalNotice(s);
            if(VcsAirMission.ExitState(a)!=null||VcsTransport.Assigned(a)||VcsTransport.Assigned(s)||
                VcsTransport.ParkedDoor(a)||VcsFerry.Assigned(a)||VcsRecon.Assigned(a)||Stabo.Attached(a)!=null||
                NativeLogisticsNeeded(a,a.loadout)||AICargoLogistics0912.LoadedSupply(a)!=null)
                return "Wait for the current transport operation to finish.";
            if(!VcsTransport.SharesCabin(a,s,rider))return "Another squad shares this flight.";
            if(Squad.Live.Any(t=>t&&(t.F7PickupAircraft==a||t.AfterShelterPickup==a||
                t.CarrierId==s.CarrierId&&(t.Mode==SquadMode.Boarding||t.Mode==SquadMode.Deploying||
                t.Mode==SquadMode.Paradropping))))return "Wait for boarding or the current insertion to finish.";
            if(!CanApproach(a)||a.GetFuelLevel()<.2f)return "The pilot cannot start a new jump run now.";
            if(Trip(a,out var previous,out var paused,out var deploying)&&
                (paused||deploying||previous.Purpose==InfantrySortiePlan.Intent.Rescue))
                return "The pilot cannot interrupt the current delivery.";

            var seated=Transport.Carried(a);
            var fresh=Transport.Fresh(a);
            if(!seated.Contains(s)||!ParachuteKit.Available(s))return ParachuteKit.Missing;
            if(!straight&&!ParachutePlan.Capable(s.Spec))return "This squad can only use a straight parachute drop.";
            var issue=JumpManifest(a,fresh,seated,mode);
            if(issue!=null)return issue;
            if(!ParachutePlan.LandingZone(site.ToGlobalPosition(),out var mark))
                return "Choose clear, walkable land for the jump.";
            var surface=mark.ToLocalPosition();
            if(ParaFlight.Horizontal(surface-a.transform.position).sqrMagnitude>60000f*60000f)
                return "Landing zone is beyond the transport's service area.";
            if(SiteReserved(a,surface))return "Another aircraft is using this landing zone.";
            if(!SiteSafe(a,surface))return "The pilot reports hostile contacts at this landing zone.";

            var pilot=a.pilots.FirstOrDefault(p=>p);
            if(!pilot)return "No available AI pilot.";
            var current=F.Get<PilotBaseState>(pilot,"currentState");
            bool plane=FixedWing(a);
            bool departing=plane?current is AIPilotTakeoffState:current is AIHeloTakeoffState;
            bool landed=a.IsLanded();
            if(!departing&&!(current is InfantryTransportPilotState||
                (plane?current is AIPilotCombatModes:current is AIHeloCombatState)||landed&&current is PilotParkedState))
                return "Wait until the pilot finishes the current maneuver.";
            PilotBaseState takeoff=!landed?null:plane?(PilotBaseState)F.Get<AIPilotTaxiState>(pilot,"AITaxiState"):
                F.Get<AIHeloTakeoffState>(pilot,"AIHeloTakeoffState");
            if(!departing&&landed&&(takeoff==null||!Transport.GroundSafe(a)))
                return "Wait until the pilot can take off.";
            if(!JumpPass(a,mark,mode,fresh,seated))return "No safe release pass reaches that landing zone.";

            var plan=new InfantrySortiePlan{Goal=mark,Site=mark,Method=Insertion.Parachute,AuthoredJumpMode=mode,
                Purpose=InfantrySortiePlan.Intent.Reinforce,Authored=true};
            // Leave a running takeoff alone. A refused state switch must not
            // replace an existing commander order or its reservation.
            if(!departing)
            {
                PilotBaseState next=landed?(PilotBaseState)takeoff:new InfantryTransportPilotState(plan);
                pilot.SwitchState(next);
                if(!ReferenceEquals(F.Get<PilotBaseState>(pilot,"currentState"),next))
                    return "The pilot could not accept this jump run.";
                if(next is InfantryTransportPilotState flight)
                {
                    if(!flight.DropPlan.Valid)
                    {
                        flight.CancelForReplacement();
                        pilot.SwitchState(current);
                        return "The pilot could not establish a safe release pass.";
                    }
                    // Registration follows acknowledgement, so EnterState's
                    // ordinary passenger extension has not run on this branch.
                    flight.deadline=Mathf.Max(flight.deadline,Time.time+110f+VcsFerry.Range(a,mark)/28f);
                }
            }
            AircraftLandingZones.AttachSpawnOrder(a,new AircraftLandingZones.Order{
                Point=mark,Mode=straight?EditorInsertion.Parachute:mode==1?EditorInsertion.Halo:EditorInsertion.Haho});
            Register(a,plan);
            Remember(a,plan);
            // The core sets the aircraft plan on entering the pass. A saved
            // team override would otherwise steer this rider to the old LZ.
            TeamLandingZones.Assign(s,null);
            accepted=true;
            return straight?"Pilot confirmed straight parachute drop.":mode==1?"Pilot confirmed HALO.":"Pilot confirmed HAHO.";
        }
    }
}
