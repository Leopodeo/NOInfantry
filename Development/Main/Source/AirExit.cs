using System;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsAirMission
    {
        // The native hover controller has to bleed forward speed before it
        // can descend. Keep the same short-hop prediction at low speed, but
        // allow a cruising transport enough room to brake on the inbound leg.
        static float BrakingDistance(float speed)=>speed*(.65f+.095f*speed);

        internal static float ApproachRemaining(Aircraft a,GlobalPosition mark)
        {
            float range=(a.GlobalPosition()-mark).magnitude;
            if(!a.rb)return range;
            // A high-speed pass directly over the mark is not a close hover.
            // Otherwise that pass can set an unreachable progress record and
            // expire the stop while the pilot is descending at the correct LZ.
            return Mathf.Max(range,BrakingDistance(ParaFlight.Horizontal(a.rb.linearVelocity).magnitude));
        }

        internal static bool NearbySite(Aircraft a,bool rope,out GlobalPosition site,GlobalPosition? route=null)
        {
            site=default;
            if(!a||a.disabled||!a.rb||!Transport.Supported(a.definition)||
                AIAircraftPolicy.FixedWing(a)||KarTransport.Is(a.definition)||
                DoorRouting.Mask(a,rope?DoorOperation.Rope:DoorOperation.Ground)==0)return false;
            if(rope&&(!TransportPolicy.FastRopeEnabled||a.IsLanded()||Stabo.Attached(a)!=null))return false;
            var start=a.transform.position;
            var movement=ParaFlight.Horizontal(a.rb.linearVelocity);
            float speed=movement.magnitude;
            var forward=movement.normalized;
            bool landed=a.IsLanded();
            float lead=landed?0f:Mathf.Min(1800f,BrakingDistance(speed));
            if(lead>425f&&route.HasValue)
            {
                var ahead=Vector3.Dot(route.Value-a.GlobalPosition(),forward);
                if(ahead>0)lead=Mathf.Min(lead,Mathf.Max(425f,ahead));
            }
            var center=start+forward*lead;
            // If the predicted stopping area is obstructed, sample back
            // along the same path before falling back to the current spot.
            int backups=lead>425f?6:0;
            // Test the most natural spot first, then the nearby alternatives.
            // A request made on the ground must never cause a new takeoff.
            for(int i=0;i<(landed?1:34+backups);i++)
            {
                var sample=i==0?center:i==33+backups?start:
                    i>32?start+forward*Mathf.Lerp(lead,425f,(i-32)/(float)backups):
                    center+Quaternion.Euler(0,45f*((i-1)%8),0)*Vector3.forward*(24f*(1+(i-1)/8));
                if(!AIAircraftPolicy.TryLandSurface(sample,a,out var foot)||
                    AIAircraftPolicy.SiteReserved(a,foot)||!AIAircraftPolicy.SiteSafe(a,foot)||
                    !AIAircraftPolicy.GroundFootprint(a,foot,rope))continue;
                site=foot.ToGlobalPosition();
                return true;
            }
            return false;
        }

        private static string CabinCheck(Squad s,Aircraft a,bool rope)
        {
            if(!s||!s.Server||!s.Initialized||!s.Vehicle||s.Vehicle.disabled||s.AliveCount==0||
                !a||!a.IsServer||a.disabled||!a.rb||a.HasEjected()||s.Mode!=SquadMode.Carried||
                s.CarrierId!=a.persistentID.Id||!a.NetworkHQ||s.Vehicle.HQ.Value!=a.NetworkHQ)
                return "This team is no longer aboard.";
            if(!Transport.Supported(a.definition)||rope&&(KarTransport.Is(a.definition)||AIAircraftPolicy.FixedWing(a))||
                !AIAircraftPolicy.AllowsRelease(a))return "This flight cannot perform that insertion.";
            if(rope&&(!TransportPolicy.FastRopeEnabled||Motorbikes.Is(s.Spec)||Stabo.Attached(a)!=null))
                return "Fast rope unavailable for this team or aircraft.";
            if(!rope&&Motorbikes.Is(s.Spec)&&!Motorbikes.RampAvailable(a))return "A clear rear ramp is required.";
            if(FieldCabin.BlocksTroopRamp(a))return FieldCabin.BlockedTroopRampMessage;
            if(CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a))==0||
                DoorRouting.Mask(a,rope?DoorOperation.Rope:DoorOperation.Ground)==0)
                return "Cargo is blocking the troop exit.";
            var conflict=InfantryManifest.Conflict(a,rope?Insertion.Rope:Insertion.Ground);
            if(conflict!=null)return conflict;
            if(Squad.Live.Any(o=>o&&o!=s&&(o.F7PickupAircraft==a||o.AfterShelterPickup==a||
                o.CarrierId==s.CarrierId&&(o.Mode==SquadMode.Boarding||o.Mode==SquadMode.Deploying||o.Mode==SquadMode.Paradropping&&o.Flight!=null&&
                    (o.Flight.Waiting>0||o.Flight.Roping>0)))))return "Wait for the other team to clear the doors.";
            return null;
        }

        // The host calls this while holding, and once more immediately before
        // release. Opening doors never calls Deploy, spends a rail or creates a rope.
        internal static string ExitCheck(Squad s,Aircraft a,bool rope,out bool opening)
        {
            opening=false;
            string error=CabinCheck(s,a,rope);
            if(error!=null)return error;
            if(a.GetMissileWarningSystem()?.IsWarning()==true)return "Wait for the missile warning to clear.";
            if(rope)
            {
                if(!FastRope.Validate(a,out error))return error;
                if(Mathf.Abs(a.rb.linearVelocity.y)>1f)return "Wait for a steady hover.";
                opening=!FastRope.DoorsReady(a);
            }
            else
            {
                if(!Transport.GroundSafe(a)||Mathf.Abs(a.rb.linearVelocity.y)>.6f||
                    ParaFlight.Horizontal(a.rb.linearVelocity).sqrMagnitude>1f)return "Wait for a safe landing.";
                foreach(int portal in DoorRouting.Options(a,DoorOperation.Ground))
                {
                    DoorRouting.Open(a,portal);
                    opening|=!DoorRouting.Ready(a,portal);
                }
                if(!opening)
                {
                    try{PassengerExit.Position(a,0,s.SeatOffset,s.Members.Length,Motorbikes.Is(s.Spec),s,out _);}
                    catch(InvalidOperationException ex){return ex.Message;}
                }
            }
            return opening?"Opening doors.":null;
        }

        internal static string ReleaseTeam(Squad s,Aircraft a,bool rope,out bool accepted)
        {
            accepted=false;
            var issue=ExitCheck(s,a,rope,out _);
            if(issue!=null)return issue;
            try
            {
                if(rope)s.BeginFastRope(a);
                else s.Deploy(a,false,Transport.NextDropSlot(a));
            }
            catch(InvalidOperationException ex){return ex.Message;}
            accepted=true;
            CargoSelectionRefresh.Request(a);
            return rope?"Hover steady. Deploying ropes.":"Squad dismounting.";
        }

        internal static VcsPilotRide ExitState(Aircraft a)
        {
            if(a&&a.pilots!=null)
                foreach(var pilot in a.pilots)
                    if(pilot&&F.Get<PilotBaseState>(pilot,"currentState") is InfantryTransportPilotState state&&
                        state.KeepAssignedTask&&VcsPilotRide.TryGet(state,out var ride)&&ride.ExitStatus!=null)return ride;
            return null;
        }

        internal static bool ControlsExit(Player p,Squad s,Aircraft a) =>
            p?.HQ!=null&&s&&s.Server&&a&&a.IsServer&&!a.disabled&&a.Player==null&&p.Aircraft!=a&&
            a.NetworkHQ==p.HQ&&s.Mode==SquadMode.Carried&&s.CarrierId==a.persistentID.Id&&
            SquadOwnership.CanCommand(s,p)&&VcsLink.Controls(p,s)&&!VcsJourney.Reserved(s,a);

        internal static string PrepareExit(Player p,Squad s,Aircraft a,bool rope,out bool accepted)
        {
            accepted=false;
            if(!ControlsExit(p,s,a))return "Only a passenger aboard a friendly AI transport can request this stop.";
            if(ExitState(a)!=null||VcsTransport.ParkedDoor(a))return "An exit is already being prepared.";
            if(AIAircraftPolicy.FixedWing(a)||KarTransport.Is(a.definition))
                return "This pilot cannot divert to a helicopter landing site.";
            var issue=CabinCheck(s,a,rope);
            if(issue!=null)return issue;
            if(!VcsAirPolicy.CanChangeCabin(a)||!a.LocalSim||a.autopilot==null||a.GetControlsFilter()==null||
                a.pilots==null||a.pilots.Any(q=>q&&F.Get<PilotBaseState>(q,"currentState") is PilotPlayerState))
                return "Wait for the current flight operation to finish.";
            if(a.GetMissileWarningSystem()?.IsWarning()==true||a.GetFuelLevel()<.09f&&!a.IsLanded())
                return "The pilot cannot divert now.";
            if(rope&&a.IsLanded())return "Fast rope requires an airborne helicopter.";
            if(AIAircraftPolicy.NativeLogisticsNeeded(a,a.loadout)||AICargoLogistics0912.LoadedSupply(a)!=null)
                return "This pilot is assigned to a supply flight.";
            if(VcsAirPolicy.Trip(a,out var mission,out var paused,out var unloading)&&
                (paused||unloading||mission.Purpose==InfantrySortiePlan.Intent.Rescue))
                return "The pilot cannot interrupt the current delivery.";
            // A diversion moves the entire cabin and needs permission over
            // every squad. A stopped, unassigned AI can instead open the door
            // for just this team without taking control of its pilot.
            if(!VcsTransport.SharesCabin(a,s,p))
            {
                if(!rope&&mission==null&&VcsTransport.IdleCabin(a))
                    return VcsTransport.OpenParkedDoor(p,s,a,out accepted);
                return "Another squad shares this flight. Exit once parked.";
            }
            var pilot=a.pilots.FirstOrDefault(q=>q!=null);
            var prior=pilot?F.Get<PilotBaseState>(pilot,"currentState"):null;
            if(!(prior is InfantryTransportPilotState||prior is AIHeloCombatState||
                prior is PilotParkedState&&Transport.GroundSafe(a)||prior is AIHeloTakeoffState&&Transport.GroundSafe(a)))
                return "Wait until the pilot finishes the current maneuver.";
            if(!NearbySite(a,rope,out var here,mission?.Site))return "No safe nearby site. Try again over open ground.";
            var stop=new InfantrySortiePlan{Goal=here,Site=here,Method=rope?Insertion.Rope:Insertion.Ground,Authored=true};
            var state=new InfantryTransportPilotState(stop);
            VcsPilotRide.Attach(state,pilot).HoldForPassenger(p,s,prior);
            pilot.SwitchState(state);
            accepted=ReferenceEquals(F.Get<PilotBaseState>(pilot,"currentState"),state);
            return !accepted?"Pilot could not accept this stop.":rope?"Moving to hover. Wait for the doors.":"Landing nearby. Wait for the doors.";
        }

        internal static string ConfirmExit(Player p,Squad s,Aircraft a,out bool accepted)
        {
            accepted=false;
            if(VcsTransport.ParkedDoor(a))return VcsTransport.ParkedExit(p,s,a,false,out accepted);
            var state=ExitState(a);
            if(!ControlsExit(p,s,a)||state==null||!state.OwnsStop(p,s))return "No requested exit for this squad.";
            return state.ConfirmStop(out accepted);
        }

        internal static string CancelExit(Player p,Squad s,Aircraft a,out bool accepted)
        {
            accepted=false;
            if(VcsTransport.ParkedDoor(a))return VcsTransport.ParkedExit(p,s,a,true,out accepted);
            var state=ExitState(a);
            if(!ControlsExit(p,s,a)||state==null||!state.OwnsStop(p,s))return "No requested exit for this squad.";
            state.ResumeTrip();
            accepted=true;
            return "Exit cancelled. Pilot resuming.";
        }
    }

    internal static partial class VcsTransport
    {
        internal static bool ParkedDoor(Aircraft a)=>a&&jobs.TryGetValue(a,out var j)&&j.DoorOnly;

        internal static bool IdleCabin(Aircraft a)
        {
            if(!a||!a.IsServer||a.Player||a.HasEjected()||!Steady(a,false)||!a.LocalSim||a.autopilot==null||
                a.GetControlsFilter()==null||!VcsAirPolicy.CanChangeCabin(a)||VcsAirPolicy.Pending(a)!=null||
                VcsAirPolicy.Trip(a,out _,out _,out _)||VcsFerry.Assigned(a)||VcsRecon.Assigned(a)||
                VcsMedicalEvac.Assigned(a)||AIAircraftPolicy.NativeLogisticsNeeded(a,a.loadout)||
                AICargoLogistics0912.LoadedSupply(a)!=null)return false;
            foreach(var pilot in a.pilots)if(pilot)return pilot.aircraft==a&&pilot.currentState is PilotParkedState;
            return false;
        }

        static bool DoorValid(Job j)=>Valid(j)&&j.Vehicle is Aircraft a&&IdleCabin(a)&&
            VcsAirMission.ControlsExit(j.Customer,j.Team,a)&&VcsLink.Assignment(j.Team)==j.Revision&&
            Time.time<j.Deadline&&ParaFlight.Horizontal(a.GlobalPosition()-j.Point).sqrMagnitude<4f;

        internal static string OpenParkedDoor(Player p,Squad s,Aircraft a,out bool accepted)
        {
            accepted=false;
            if(Assigned(a)||Assigned(s)||Occupied(p))return "Wait for the other request to finish.";
            if(!VcsAirMission.NearbySite(a,false,out var site))return "No safe ground at this exit.";
            // Use the ordinary door checks and per-team reports. No flight
            // order, pilot state change, peer-wide marker or cargo selection.
            Register(new Job{Vehicle=a,Team=s,Customer=p,Kind=Task.Landing,State=Phase.Opening,
                Revision=VcsLink.Assignment(s),Point=site,Status="OPENING DOORS",Deadline=Time.time+90f});
            accepted=true;
            return "Opening doors for your squad.";
        }

        internal static string ParkedExit(Player p,Squad s,Aircraft a,bool cancel,out bool accepted)
        {
            accepted=false;
            if(!jobs.TryGetValue(a,out var j)||!j.DoorOnly||j.Customer!=p||j.Team!=s)
                return "No requested exit for this squad.";
            if(cancel){End(j,null);accepted=true;return "Exit cancelled.";}
            if(!DoorValid(j)){End(j,null);return "Exit cancelled. Flight or cabin changed.";}
            if(j.State!=Phase.Ready)return "Wait for the doors.";
            if(!AIAircraftPolicy.SiteSafe(a,j.Point.ToLocalPosition()))return "Hostile contacts near the exit.";
            var result=VcsAirMission.ReleaseTeam(s,a,false,out accepted);
            if(accepted)End(j,null);
            else Status(j,Phase.Blocked,"EXIT BLOCKED");
            return result;
        }
    }

    internal sealed partial class VcsPilotRide
    {
        private sealed class ExitHold
        {
            internal Player Controller;
            internal Squad Team;
            internal PilotBaseState Previous;
            internal string Status;
            internal float NextCheck,SettledAt,OpeningAt;
            internal float Closest=float.PositiveInfinity;
        }

        private ExitHold exitHold;

        internal string ExitStatus=>exitHold?.Status;
        internal void HoldForPassenger(Player controller,Squad team,PilotBaseState previous)
        {
            exitHold=new ExitHold{Controller=controller,Team=team,Previous=previous,
                Status=state.plan.Method==Insertion.Rope?"MOVING TO HOVER":"LANDING HERE"};
        }

        internal bool OwnsStop(Player p,Squad s)=>exitHold!=null&&!state.finished&&!state.releaseStarted&&
            exitHold.Controller==p&&exitHold.Team==s;

        private bool AtStop()
        {
            var velocity=aircraft.rb.linearVelocity;
            var distance=ParaFlight.Horizontal(state.site-aircraft.GlobalPosition()).magnitude;
            return state.method==Insertion.Rope?
                distance<12f&&Mathf.Abs(velocity.y)<1f&&ParaFlight.Horizontal(velocity).magnitude<=TransportPolicy.FastRopeHoverSpeed&&
                !aircraft.IsLanded()&&aircraft.radarAlt<TransportPolicy.FastRopeMaxHeight+2f&&
                Vector3.Angle(aircraft.transform.up,Vector3.up)<=TransportPolicy.FastRopeMaxTilt:
                distance<28f&&Transport.GroundSafe(aircraft)&&Mathf.Abs(velocity.y)<.6f&&ParaFlight.Horizontal(velocity).sqrMagnitude<1f;
        }

        private void TickExit()
        {
            var hold=exitHold;
            var now=Time.time;
            if(state.releaseStarted)
            {
                // Once the first soldier moves, even an F9 release or loss of
                // command must leave the pilot in position until the last clears.
                if(!state.CabinOccupied()){ResumeTrip();return;}
                RideFly(aircraft.GlobalPosition());
                if(state.method==Insertion.Ground&&now-state.releasedAt>80f&&now>=state.nextAssessment)
                {
                    state.nextAssessment=now+3f;
                    if(state.ReseatUnexited()&&!state.CabinOccupied())ResumeTrip();
                }
                return;
            }
            if(!hold.Team||hold.Team.Mode!=SquadMode.Carried||hold.Team.CarrierId!=aircraft.persistentID.Id)
            {
                if(state.CabinOccupied()){RideFly(aircraft.GlobalPosition());return;}
                ResumeTrip();
                return;
            }
            if(now>=hold.NextCheck)
            {
                hold.NextCheck=now+.16f;
                if(!VcsAirMission.ControlsExit(hold.Controller,hold.Team,aircraft)||
                    !AIAircraftPolicy.AllowsRelease(aircraft)||aircraft.HasEjected())
                {ResumeTrip();return;}
                if(aircraft.GetMissileWarningSystem()?.IsWarning()==true||aircraft.GetFuelLevel()<.09f&&!aircraft.IsLanded())
                {state.Finish(false,"passenger stop interrupted",aircraft.GetMissileWarningSystem()?.IsWarning()==true);return;}
                if(now>=state.nextAssessment)
                {
                    state.nextAssessment=now+1.5f;
                    VcsAirPolicy.RenewSite(aircraft);
                    if(!Transport.GroundSafe(aircraft)&&(!AIAircraftPolicy.SiteSafe(aircraft,state.site.ToLocalPosition())||
                        !AIAircraftPolicy.GroundFootprint(aircraft,state.site.ToLocalPosition(),state.method==Insertion.Rope)))
                    {ResumeTrip();return;}
                }
                bool rope=state.method==Insertion.Rope;
                string approachText=rope?"MOVING TO HOVER":"LANDING HERE";
                // A high approach can outlast the normal sortie timer. Count
                // actual descent as progress even at zero horizontal range.
                float remaining=VcsAirMission.ApproachRemaining(aircraft,state.site);
                if(remaining<hold.Closest-1f)
                {
                    hold.Closest=remaining;
                    state.deadline=Mathf.Max(state.deadline,now+35f);
                }
                if(!AtStop())
                {
                    hold.SettledAt=hold.OpeningAt=0f;
                    hold.Status=now>state.deadline?"EXIT BLOCKED":approachText;
                }
                else
                {
                    state.deadline=Mathf.Max(state.deadline,now+35f);
                    if(hold.SettledAt==0f)hold.SettledAt=now;
                    if(now-hold.SettledAt>=.65f)
                    {
                        var issue=VcsAirMission.ExitCheck(hold.Team,aircraft,rope,out bool opening);
                        if(opening&&hold.OpeningAt==0f)hold.OpeningAt=now;
                        if(!opening)hold.OpeningAt=0f;
                        hold.Status=issue==null?(rope?"READY TO ROPE":"READY TO EXIT"):
                            opening&&now-hold.OpeningAt<12f?"OPENING DOORS":"EXIT BLOCKED";
                    }
                    else hold.Status=approachText;
                }
            }
            RideFly(aircraft.GlobalPosition());
        }

        internal string ConfirmStop(out bool accepted)
        {
            accepted=false;
            var hold=exitHold;
            bool rope=state.method==Insertion.Rope;
            if(hold==null||state.releaseStarted||hold.Status!=(rope?"READY TO ROPE":"READY TO EXIT")||!AtStop())
                return "Wait for the pilot and a clear exit.";
            if(!AIAircraftPolicy.SiteSafe(aircraft,state.site.ToLocalPosition()))
            {hold.Status="EXIT BLOCKED";return "Hostile contacts near the exit.";}
            var result=VcsAirMission.ReleaseTeam(hold.Team,aircraft,rope,out accepted);
            if(!accepted){hold.Status="EXIT BLOCKED";return result;}
            state.releaseStarted=true;
            state.releasedAt=Time.time;
            hold.Status="DEPLOYING";
            return result;
        }

        internal void ResumeTrip()
        {
            if(state.finished||exitHold==null)return;
            var prior=exitHold.Previous;
            if(state.releaseStarted&&state.TotalLoad()==0)
            {
                if(prior is PilotParkedState)
                {
                    state.finished=true;
                    pilot.SwitchState(prior);
                    return;
                }
                state.Finish(true,"requested team clear");
                return;
            }
            // The held route was never replaced in the assignment table.
            // Restart its approach from here, preserving destination and cargo.
            state.finished=true;
            if(prior is InfantryTransportPilotState original)
            {
                if(aircraft.IsLanded()&&ParaFlight.Horizontal(original.plan.Site-aircraft.GlobalPosition()).magnitude>=28f&&
                    F.Get<AIHeloTakeoffState>(pilot,"AIHeloTakeoffState") is AIHeloTakeoffState takeoff)
                    pilot.SwitchState(takeoff);
                else pilot.SwitchState(new InfantryTransportPilotState(original.plan));
            }
            else pilot.SwitchState(prior);
        }
    }
}
