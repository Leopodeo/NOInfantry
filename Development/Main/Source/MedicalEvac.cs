using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
using static NOInfantry.Squads.AIAircraftPolicy;

namespace NOInfantry.Squads
{
    // The host owns the assignment, patient manifest and payment. AI flights
    // use NOInfantry's transport pilot. A human pilot is never handed to AI
    // while still in the aircraft, even on an expired or declined request.
    [HarmonyPatch]
    internal static partial class VcsMedicalEvac
    {
        internal enum Stage:byte { None,Inbound,Boarding,Returning,Complete,Aborted }
        sealed class Flight
        {
            internal Aircraft Aircraft;
            internal Squad Squad,Lift;
            internal Player Requester,Pilot;
            internal Mirage.INetworkPlayer PilotPeer;
            internal float ReturnToSeatBy;
            internal bool PilotGone,CareOnly;
            internal ulong Owner;
            internal uint Revision,Manifest;
            internal FactionHQ Side;
            internal Airbase Base,Landed;
            internal InfantrySortiePlan Plan;
            internal GlobalPosition Home,Pickup,LoadedAt;
            internal Stage Phase;
            internal float Deadline,NextCheck,Settled,NextBoard,RemoveAt,NextSite,OfferUntil;
            internal bool WaitingForSite,Diverting,Human,Offered,Loading,Departed,Delivered;
            // Present only until the native AI pilot accepts the first leg.
            internal MedicalOffer Starting;
            internal uint StartupNet;
            internal Action ResumeFollow;
            internal int Count,Attempts;
            internal readonly HashSet<Aircraft> Tried=new();
        }
        const float MaximumRange=18000f, OfferWindow=30f;
        static readonly Dictionary<Aircraft,Flight> flights=new();
        static readonly Dictionary<Squad,Flight> byTeam=new();
        static readonly List<Squad> expired=new();
        static float nextTick;
        static bool Active(Flight t)=>t.Phase==Stage.Inbound||t.Phase==Stage.Boarding||t.Phase==Stage.Returning;
        internal static bool Assigned(Aircraft a)=>a&&flights.ContainsKey(a);
        internal static bool Assigned(Squad s)
        {
            if(!s)return false;
            if(byTeam.TryGetValue(s,out var t)&&Active(t)&&(!t.Lift||t.Lift==s))return true;
            foreach(var flight in flights.Values)if(flight.Lift==s)return true;
            return false;
        }
        internal static bool Waiting(Squad s)=>s&&byTeam.TryGetValue(s,out var t)&&
            t.Phase==Stage.Inbound&&Time.time<t.Deadline;
        internal static bool CanCancel(Squad s)=>s&&(s.Server?Waiting(s):VcsSquadTactics.Find(s)?.Evac==(byte)Stage.Inbound);
        internal static void Status(Squad s,out byte phase,out uint carrier)
        {
            phase=0;carrier=0;
            if(!byTeam.TryGetValue(s,out var t))
            {
                foreach(var f in flights.Values)if(f.Lift==s){t=f;break;}
                if(t==null)return;
            }
            phase=(byte)t.Phase;
            if(t.Aircraft)carrier=t.Aircraft.persistentID.Id;
        }
        static bool Seats(Aircraft a,Squad s,int count)=>count>0&&a&&s&&
            Transport.SeatsUsed(a)+AircraftBoardingOrder.PendingSeats(a,s)+count*Motorbikes.Stride(s.Spec)<=
                CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.ForLoadout(a));
        static bool Ready(Aircraft a,Squad s,int patients)=>ReadyFor(a,s,patients,null);
        static bool ReadyFor(Aircraft a,Squad s,int patients,Flight reserved)
        {
            if(!a||!a.IsServer||a.disabled||!a.isActiveAndEnabled||a.HasEjected()||
               a.NetworkHQ!=s.Vehicle.NetworkHQ||!VcsAirPolicy.LiftPilot(a)||!a.rb||!a.definition||
               !Transport.Supported(a.definition)||KarTransport.Is(a.definition)||PrimroseCompatibility.Is(a.definition)||
               a.GetFuelLevel()<.12f||a.pilots==null||(flights.TryGetValue(a,out var otherFlight)&&otherFlight!=reserved)||
               VcsTransport.Assigned(a)||
               VcsRecon.Assigned(a)||VcsFerry.Assigned(a)||VcsAirPolicy.Pending(a)!=null||
               VcsAirPolicy.Trip(a,out _,out _,out _)||!CompactAirTransport.Usable(a,s.Spec)||
               FieldCabin.BlocksTroopRamp(a)||DoorRouting.Mask(a,DoorOperation.Pickup)==0||
               DoorRouting.Mask(a,DoorOperation.Ground)==0||!Seats(a,s,patients))return false;
            if(Squad.Live.Any(other=>other&&(other.F7PickupAircraft==a||other.CarrierId==a.persistentID.Id&&
               (other.Mode==SquadMode.Boarding||other.Mode==SquadMode.Deploying))))return false;
            if(a.Player!=null)return Online(a.Player,a.NetworkHQ)&&VcsTransport.MedicalOperator(a,a.Player);
            if(!AllowsRelease(a)||!CanApproach(a)||a.GetControlsFilter()==null||a.GetFuelLevel()<.25f||
               NativeLogisticsNeeded(a,a.loadout)||AICargoLogistics0912.LoadedSupply(a)!=null||
               Transport.Fresh(a).Length!=0||Transport.Carried(a).Length!=0)return false;
            var pilot=a.pilots.FirstOrDefault(p=>p!=null);
            if(pilot==null||!Autonomous(a)||
               !(pilot.currentState is AIHeloCombatState||pilot.currentState is PilotParkedState||
                 pilot.currentState is AIHeloTakeoffState))return false;
            if(a.IsLanded()?(!Transport.GroundSafe(a)||F.Get<AIHeloTakeoffState>(pilot,"AIHeloTakeoffState")==null):
               pilot.currentState is PilotParkedState)return false;
            return a.weaponStations==null||!a.weaponStations.Any(w=>w!=null&&w.Ammo>0&&w.Cargo);
        }
        internal static bool OccupiedPad(Aircraft a,Vector3 point)
        {
            if(SiteReserved(a,point))return true;
            // Human pilots and aircraft still starting have no AI plan yet.
            // Respect the same 100 m spacing when assigning their markers.
            foreach(var flight in flights.Values)
            {
                if((!flight.Human&&flight.Starting==null)||flight.Aircraft==a||flight.Side!=a.NetworkHQ)continue;
                var marker=flight.Phase==Stage.Returning?flight.Home:flight.Pickup;
                if(ParaFlight.Horizontal(marker.ToLocalPosition()-point).sqrMagnitude<100f*100f)return true;
            }
            return false;
        }
        // DispatchPassenger treats a pad within 28 m as already reached.
        // Leave an additional approach margin for a rescue near an airbase
        // so unloading does not begin back at the original pickup.
        static bool ClearOfPickup(Vector3 point,GlobalPosition? pickup)=>!pickup.HasValue||
            ParaFlight.Horizontal(point-pickup.Value.ToLocalPosition()).sqrMagnitude>=56f*56f;
        static bool FindSite(Aircraft a,Vector3 center,float inner,float outer,out GlobalPosition site,
                             GlobalPosition? pickup=null)
        {
            site=default;
            for(int i=0;i<24;i++)
            {
                float angle=i*2.399963f;float radius=Mathf.Lerp(inner,outer,i/23f);
                var sample=center+new Vector3(Mathf.Cos(angle),0,Mathf.Sin(angle))*radius;
                if(!ClearOfPickup(sample,pickup)||!TryLandSurface(sample,a,out var point)||
                   OccupiedPad(a,point)||!SiteSafe(a,point)||!GroundFootprint(a,point))continue;
                site=point.ToGlobalPosition();return true;
            }
            return false;
        }
        static Vector3 Centre(Airbase b)=>b.center?b.center.position:b.transform.position;
        static bool Receiving(Airbase b,FactionHQ side)=>
            b&&!b.disabled&&!b.AttachedAirbase&&b.CurrentHQ==side;
        static bool HomeSite(Aircraft a,Airbase b,GlobalPosition? pickup,out GlobalPosition site)
        {
            // Keep proposed receiving pads inside even a small field.
            float outer=Mathf.Min(b.GetRadius()*.72f,260f);
            site=default;
            return outer>0&&FindSite(a,Centre(b),Mathf.Min(25f,outer*.7f),outer,out site,pickup);
        }
        internal static bool FindHome(Aircraft a,Vector3 at,Airbase preferred,out Airbase home,out GlobalPosition site)=>
            ChooseHome(a,at,preferred,null,out home,out site);
        static bool ChooseHome(Aircraft a,Vector3 at,Airbase preferred,GlobalPosition? pickup,out Airbase home,out GlobalPosition site)
        {
            home=preferred;site=default;
            var side=a.NetworkHQ;
            if(Receiving(home,side)&&HomeSite(a,home,pickup,out site))return true;
            // A captured, moving or obstructed field must not prevent use
            // of another friendly field. Keep a fixed world point per leg.
            var bases=MissionManager.CurrentMission?.airbases;
            if(bases==null)return false;
            foreach(var b in bases.Where(f=>f!=null&&!f.Disabled&&f.Airbase!=preferred&&Receiving(f.Airbase,side))
                .Select(f=>f.Airbase).OrderBy(f=>(Centre(f)-at).sqrMagnitude))
            {
                if(!HomeSite(a,b,pickup,out site))continue;
                home=b;return true;
            }
            return false;
        }
        static bool Inside(Airbase b,Vector3 position)
        {
            float radius=b.GetRadius();
            return ParaFlight.Horizontal(Centre(b)-position).sqrMagnitude<=radius*radius;
        }
        static Airbase ReceivingAt(Flight t,Vector3 at)
        {
            if(Receiving(t.Base,t.Side)&&Inside(t.Base,at))return t.Base;
            var fields=MissionManager.CurrentMission?.airbases;
            if(fields!=null)foreach(var entry in fields)
                if(entry!=null&&!entry.Disabled&&Receiving(entry.Airbase,t.Side)&&Inside(entry.Airbase,at))
                    return entry.Airbase;
            return null;
        }
        static bool Available(Squad s)
        {
            if(!s||!s.Server||!s.Vehicle||s.Vehicle.disabled||s.Mode!=SquadMode.Ground||
               s.GroundPickupCarrier||s.F7PickupAircraft||s.AfterShelterPickup||SFRescue.Owns(s)||
               s.Passage!=null||s.ShelterSlots!=null||Motorbikes.Riding(s)||s.ChargeOrder!=null||
               s.Members==null)return false;
            foreach(var m in s.Members)if(FieldOperators.Detached(m))return false;
            return true;
        }
        static bool PickupReady(Flight t)=>Available(t.Squad)&&t.Squad.CommandOwner==t.Owner&&
            t.Squad.Vehicle.NetworkHQ==t.Side&&t.Squad.GroundOrderRevision==t.Revision&&
            Online(t.Requester,t.Side)&&SquadOwnership.CanCommand(t.Squad,t.Requester)&&VcsMedical.NeedsEvac(t.Squad);
        static bool Autonomous(Aircraft a)
        {
            if(!a||a.Player!=null||a.pilots==null)return false;
            foreach(var p in a.pilots)if(p!=null&&p.currentState is PilotPlayerState)return false;
            return true;
        }
        static bool SamePilot(Flight t)=>!t.PilotGone&&t.Aircraft&&!t.Aircraft.disabled&&t.Aircraft.IsServer&&
            t.Aircraft.NetworkHQ==t.Side&&!t.Aircraft.HasEjected()&&t.Aircraft.rb&&
            Online(t.Pilot,t.Side)&&ReferenceEquals(t.Pilot.Owner,t.PilotPeer)&&t.Pilot==t.Aircraft.Player&&
            VcsTransport.MedicalOwner(t.Aircraft,t.Pilot);
        static bool Crew(Flight t)=>SamePilot(t)&&VcsTransport.MedicalDesk(t.Aircraft,t.Pilot,t.Lift?t.Lift:t.Squad);

        // Enumerate once per dispatch. Try available human pilots first,
        // nearest first, then fall back to a suitable AI aircraft.
        static bool Dispatch(Flight t,out string message)
        {
            message=NoLift;
            var s=t.Squad;var at=s.transform.position;
            int patients=VcsMedical.CountForEvac(s);
            if(patients==0){message="No serious casualties remain";return false;}
            var choices=new List<Aircraft>();
            foreach(var id in t.Side.factionUnits)
            {
                if(!id.TryGetUnit(out var unit)||!(unit is Aircraft a)||!a||t.Tried.Contains(a)||
                   a.Player==t.Requester||(at-a.transform.position).sqrMagnitude>MaximumRange*MaximumRange)continue;
                if(Ready(a,s,patients))choices.Add(a);
            }
            choices.Sort((x,y)=>
            {
                if((x.Player!=null)!=(y.Player!=null))return x.Player!=null?-1:1;
                return (at-x.transform.position).sqrMagnitude.CompareTo((at-y.transform.position).sqrMagnitude);
            });
            var home=t.Side.GetNearestAirbase(at,float.MaxValue,default(RunwayQuery));
            foreach(var a in choices)
            {
                if(!FindSite(a,at,19f,34f,out var lz))
                {message=NoPickup;continue;}
                if(!ChooseHome(a,at,home,lz,out var receiving,out var destination))
                {message=NoBase;continue;}
                bool human=a.Player!=null;
                InfantrySortiePlan plan=null;
                if(human)
                {
                    if(!VcsTransport.OfferMedical(a,s,patients,lz))continue;
                }
                else
                {
                    message=VcsAirPolicy.DispatchPassenger(a,lz.ToLocalPosition(),out bool accepted);
                    if(!accepted||!VcsAirPolicy.Trip(a,out plan,out _,out _))continue;
                }
                t.Aircraft=a;t.Pilot=a.Player;t.Human=human;t.Offered=human;t.OfferUntil=Time.time+OfferWindow;
                t.PilotPeer=human?t.Pilot.Owner:null;t.ReturnToSeatBy=0;t.PilotGone=false;
                t.Plan=plan;t.Base=receiving;t.Pickup=lz;t.Home=destination;t.Phase=Stage.Inbound;
                t.Count=patients;t.Attempts=0;t.Settled=t.NextBoard=t.NextCheck=0;
                t.Deadline=Time.time+Mathf.Clamp(135f+Vector3.Distance(at,a.transform.position)/34f,155f,TacticalRules.MaxEvacPause);
                t.Tried.Add(a);
                flights.Add(a,t);SetOffer(s,human,lz);
                message=human?"MEDEVAC   /   Pilot request sent":"MEDEVAC   /   "+patients+" wounded   /   Inbound";
                return true;
            }
            return false;
        }
        internal static string Order(Player p,Squad s,bool cancel,out bool ok)
        {
            ok=false;
            if(!s||!s.Server||!p||!SquadOwnership.CanCommand(s,p))return "Squad unavailable";
            Revoke(p);
            if(byTeam.TryGetValue(s,out var prior))
            {
                if(cancel&&prior.Phase==Stage.Inbound&&s.Mode==SquadMode.Ground)
                {
                    bool starting=prior.Starting!=null;
                    End(prior,false,true,"Pickup cancelled");ok=true;
                    return starting?"Medical flight cancelled  /  Refunded":"Medical flight recalled";
                }
                if(Active(prior))return "Medical flight already assigned";
                byTeam.Remove(s);
            }
            if(cancel)return "No incoming medical flight";
            if(!VcsMedical.NeedsEvac(s))return "No serious casualties in this squad";
            if(!Available(s)||Assigned(s)||VcsTransport.Assigned(s))
                return "Squad unavailable during transport, field duty or another task";
            var t=new Flight{Squad=s,Requester=p,Side=s.Vehicle.NetworkHQ,Owner=s.CommandOwner};
            if(!Dispatch(t,out string result))return OfferFallback(t,result);
            HoldForPickup(t);ok=true;
            return result;
        }
        static void HoldForPickup(Flight t)
        {
            var s=t.Squad;
            t.ResumeFollow=VcsFollow.PauseForPickup(s);
            t.Revision=s.GroundOrderRevision;
            byTeam.Add(s,t);
        }
        static void ResumeFieldTeam(Flight t)
        {
            var resume=t.ResumeFollow;t.ResumeFollow=null;
            if(t.Lift!=t.Squad)resume?.Invoke();
        }
        internal static void Answer(Player p,Aircraft a,bool accept)
        {
            if(!a||!a.IsServer||!p||!flights.TryGetValue(a,out var t)||t.Pilot!=p||
               !t.Offered||!t.Human||t.Phase!=Stage.Inbound||!Crew(t))return;
            if(!PickupReady(t)){End(t,false,false,"Pickup no longer required");return;}
            int count=VcsMedical.CountForEvac(t.Squad);
            if(!accept||Time.time>t.OfferUntil||!Seats(a,t.Squad,count))
            {Replace(t,accept?"Flight unavailable":"Request declined");return;}
            t.Offered=false;t.Count=count;SetOffer(t.Squad,false,t.Pickup);
            VcsTransport.MedicalStatus(a,count,t.Pickup,false);
            VcsSquadTactics.Report(t.Squad,"MEDEVAC   /   Pilot accepted");
        }
        static void Replace(Flight t,string reason)
        {
            var a=t.Aircraft;
            if(!ReferenceEquals(a,null))flights.Remove(a);
            if(t.Human)VcsTransport.EndMedical(a,reason);
            t.Aircraft=null;t.Human=t.Offered=false;t.Pilot=null;
            SetOffer(t.Squad,false);
            if(PickupReady(t))
            {
                if(Dispatch(t,out string text)){VcsSquadTactics.Report(t.Squad,text);return;}
                End(t,false,false,OfferFallback(t,text));return;
            }
            End(t,false,false,"No replacement aircraft");
        }
        [HarmonyPostfix,HarmonyPatch(typeof(AircraftLandingZones),"Compatible")]
        static void Compatible(Aircraft __0,Insertion __1,MountedUnit[] __2,ref bool __result)
        {
            if(!__result&&__0&&__1==Insertion.Ground&&__2!=null&&__2.Length==0&&
               flights.TryGetValue(__0,out var t)&&!t.Human&&t.Phase==Stage.Inbound&&t.Squad&&
               t.Squad.Mode==SquadMode.Ground&&Seats(__0,t.Squad,t.Count))__result=true;
        }
        static bool Owns(Flight t)=>t.Aircraft&&t.Aircraft.IsServer&&!t.Human&&Autonomous(t.Aircraft)&&
            !t.Aircraft.disabled&&t.Aircraft.NetworkHQ==t.Side&&
            VcsAirPolicy.Trip(t.Aircraft,out var plan,out _,out _)&&plan==t.Plan;
        static void End(Flight t,bool delivered,bool recall,string text)
        {
            if(!Active(t))return;
            var a=t.Aircraft;
            if(!ReferenceEquals(a,null))flights.Remove(a);
            t.Phase=delivered?Stage.Complete:Stage.Aborted;t.RemoveAt=Time.time+6;
            if(t.Starting!=null)text+=RollbackStart(t);
            SetOffer(t.Squad,false);
            if(t.Human)VcsTransport.EndMedical(a,text);
            ResumeFieldTeam(t);
            VcsSquadTactics.Report(t.Squad,"MEDEVAC   /   "+text);
            if(!recall||!Owns(t))return;
            foreach(var p in a.pilots)
                if(p!=null&&p.currentState is InfantryTransportPilotState state&&state.plan==t.Plan&&!state.finished)
                {state.Finish(false,"Medical pickup ended",!CanApproach(a));return;}
            SortieEnded(a,false,false);
        }

        // Every entry (including E and aircraft walk-in orders) reaches Begin.
        // Only the verified patient manifest may use the reserved door.
        [HarmonyPrefix,HarmonyPatch(typeof(Embark),nameof(Embark.Begin))]
        static bool ReservedSeats(Squad __0,Aircraft __1)
        {
            return !__1||!flights.TryGetValue(__1,out var t)||t.Loading&&__0==t.Lift;
        }

        // Fly the empty pickup leg and stay landed during the door queue.
        // Once carrying patients the ordinary NOInfantry insertion pilot
        // controls takeoff, approach, door opening and unloading again.
        internal static bool ContinuePassenger(InfantryTransportPilotState __instance,Pilot __0)
        {
            var a=__0.aircraft;
            if(!a||!flights.TryGetValue(a,out var t)||t.Human||t.Plan!=__instance.plan||__instance.finished||
               t.Phase==Stage.Returning||!Owns(t))return true;
            if(a.HasEjected()||a.rb==null||a.autopilot==null)
            {End(t,false,false,"Aircraft unavailable");return true;}
            var here=a.GlobalPosition();
            var delta=ParaFlight.Horizontal(t.Pickup-here);
            __instance.Fly(here,delta,delta.magnitude);
            return false;
        }

        static bool ShiftPickup(Flight t)
        {
            var a=t.Aircraft;
            var order=VcsAirPolicy.PickupOrder(a,t.Plan);
            if(order==null||t.Plan.AlternateAttempts>=2||a.radarAlt<8f||a.pilots==null||
               !FindSite(a,t.Squad.transform.position,19f,34f,out var site)||
               (site-t.Pickup).sqrMagnitude>80f*80f)return false;
            foreach(var p in a.pilots)
            {
                if(!p||!(p.currentState is InfantryTransportPilotState state)||state.finished||state.plan!=t.Plan)continue;
                t.Plan.AlternateAttempts++;
                state.SetAlternate(a.GlobalPosition(),site,Insertion.Ground);
                order.Point=t.Pickup=site;t.Settled=0;
                VcsAirPolicy.RenewSite(a);
                SetOffer(t.Squad,false,site);
                VcsSquadTactics.Report(t.Squad,"MEDEVAC   /   Pickup moved to clear ground");
                return true;
            }
            return false;
        }
        static void Inbound(Flight t)
        {
            var s=t.Squad;var a=t.Aircraft;
            if(t.Starting!=null&&Time.time>=t.Deadline)
            {End(t,false,false,"Unable to depart");return;}
            if(Time.time>=t.Deadline||!PickupReady(t))
            {End(t,false,true,"Pickup cancelled");return;}
            if(t.Starting!=null){StartMedical(t);return;}
            if(t.Human)
            {
                if(!Crew(t)||t.Offered&&Time.time>t.OfferUntil)
                {Replace(t,"Pilot unavailable");return;}
                if(t.Offered)return;
            }
            else if(!Owns(t)||a.HasEjected()||!a.rb)
            {End(t,false,false,"Aircraft unavailable");return;}
            float distance=ParaFlight.Horizontal(t.Pickup-a.GlobalPosition()).magnitude;
            if(Time.time>=t.NextCheck)
            {
                t.NextCheck=Time.time+1;
                int count=VcsMedical.CountForEvac(s);
                if(!Seats(a,s,count)||FieldCabin.BlocksTroopRamp(a))
                {End(t,false,true,"Insufficient cabin space");return;}
                if(!t.Human)
                {
                    VcsAirPolicy.RenewSite(a);
                    if(!CanApproach(a)||a.GetFuelLevel()<.14f||!AllowsRelease(a)||
                       distance<350&&!SiteSafe(a,t.Pickup.ToLocalPosition()))
                    {End(t,false,true,"Pickup unsafe");return;}
                    // The empty pickup leg bypasses the normal insertion
                    // check. A vehicle may have occupied the marked pad.
                    if(distance<250f&&!a.IsLanded()&&!GroundFootprint(a,t.Pickup.ToLocalPosition()))
                    {
                        if(!ShiftPickup(t))End(t,false,true,"Pickup obstructed");
                        return;
                    }
                }
                else if(count!=t.Count)VcsTransport.MedicalStatus(a,count,t.Pickup,false);
                t.Count=count;
            }
            bool stopped=distance<=(t.Human?40f:28f)&&Transport.GroundSafe(a)&&a.rb.linearVelocity.sqrMagnitude<1;
            if(!stopped){t.Settled=0;return;}
            if(t.Settled<=0)t.Settled=Time.time;
            if(Time.time-t.Settled<.8f||Time.time<t.NextBoard)return;
            t.NextBoard=Time.time+2f;
            if(!Board(t))
            {
                if(++t.Attempts==1)VcsSquadTactics.Report(s,"MEDEVAC   /   Clear the pickup doors");
                if(t.Attempts>=5)End(t,false,true,"Pickup doors blocked");
                return;
            }
            if(t.Human)VcsTransport.MedicalStatus(a,t.Lift.AliveCount,t.Pickup,false,t.Lift);
            // The pilot's booking now belongs only to the patient manifest.
            ResumeFieldTeam(t);
        }
        static void QueueDiversion(Flight t)
        {
            // Do not change the pilot state from inside TryRelease. Leave
            // the doors sealed and let the next host sweep issue a new leg.
            if(t.Diverting)return;
            t.Diverting=true;t.Landed=null;t.Settled=0;t.NextSite=Time.time;
            t.Deadline=Mathf.Min(t.Deadline,Time.time+60f);
        }
        static bool Destination(Flight t)
        {
            var a=t.Aircraft;
            var at=t.Home.ToLocalPosition();
            GlobalPosition? pickup=t.Departed?null:t.LoadedAt;
            // An off-field touchdown just inside the native arrival radius
            // must not be reissued as an already completed landing.
            if(t.Diverting&&Transport.GroundSafe(a))pickup=a.GlobalPosition();
            if(Receiving(t.Base,t.Side)&&Inside(t.Base,at)&&ClearOfPickup(at,pickup)&&
               !OccupiedPad(a,at)&&SiteSafe(a,at)&&GroundFootprint(a,at))return true;
            if(!ChooseHome(a,a.transform.position,t.Base,pickup,out var nextBase,out var nextSite))return false;
            t.Base=nextBase;t.Home=nextSite;
            return true;
        }
        static bool SendHome(Flight t)
        {
            if(!Destination(t))
            {
                if(!t.WaitingForSite)VcsSquadTactics.Report(t.Squad,"MEDEVAC   /   Waiting for a safe base");
                t.WaitingForSite=true;t.NextBoard=Time.time+5;
                return false;
            }
            t.WaitingForSite=false;
            if(t.Human)VcsTransport.MedicalStatus(t.Aircraft,t.Lift.AliveCount,t.Home,true);
            else
            {
                VcsAirPolicy.DispatchPassenger(t.Aircraft,t.Home.ToLocalPosition(),out bool accepted);
                if(!accepted||!VcsAirPolicy.Trip(t.Aircraft,out var plan,out _,out _)||plan==t.Plan)return false;
                t.Plan=plan;RememberReturn(t);
            }
            t.Diverting=false;t.Phase=Stage.Returning;t.Deadline=Time.time+850f;
            return true;
        }

        static bool Handover(Flight t)
        {
            // A pilot who disconnects after collection can leave an intact
            // transport behind. Only let a real, unoccupied AI take it home.
            var a=t.Aircraft;
            if(a.Player!=null||!a.autopilot||a.pilots==null||!t.Lift||
               t.Lift.Mode!=SquadMode.Carried&&t.Lift.Mode!=SquadMode.Boarding)return false;
            VcsTransport.EndMedical(a,"Pilot left the aircraft");
            t.Human=false;t.Pilot=null;t.PilotPeer=null;t.Plan=null;t.ReturnToSeatBy=0;
            t.NextBoard=Time.time+1;
            // Keep the native door queue alive if the pilot disconnected
            // while casualties were still walking up the ramp.
            if(t.Lift.Mode!=SquadMode.Boarding)t.Deadline=Time.time+45;
            t.Phase=Stage.Boarding;
            VcsSquadTactics.Report(t.Squad,"MEDEVAC   /   AI return requested");
            return true;
        }
        // The aircraft can remain paired to a player who has left the
        // controls to play infantry or armour. Before pickup this means a
        // replacement flight. Once aboard we preserve the real passengers
        // and allow the same authenticated pilot a short return window.
        static void PilotAway(Flight t)
        {
            var a=t.Aircraft;var team=t.Lift;
            if(Handover(t))return; // vacant aircraft only, never a human's controls
            if(team.Mode==SquadMode.Boarding&&team.CarrierId==a.persistentID.Id)
            {
                if(team.Boarding!=null&&Transport.GroundSafe(a))team.Boarding.Abort(team,a);
                End(t,false,false,"Pilot unavailable   /   Boarding stopped");
                return;
            }
            if(team.Mode!=SquadMode.Carried||team.CarrierId!=a.persistentID.Id||a.Player!=t.Pilot)
            {End(t,false,false,"Pilot unavailable");return;}
            bool retained=SamePilot(t);
            if(t.ReturnToSeatBy==0)
            {
                t.ReturnToSeatBy=Time.time+OfferWindow;
                if(retained)
                {
                    VcsTransport.ParkedMedical(a,t.Pilot,"Return to the cockpit within 30 s to continue MEDEVAC");
                    VcsSquadTactics.Report(t.Squad,"MEDEVAC   /   Waiting for pilot   /   30 s");
                }
                else VcsTransport.EndMedical(a,"Pilot left the aircraft");
            }
            if(!retained)
            {
                // A disconnect can leave the old player reference on the
                // aircraft briefly. Only AI handover can resume after this.
                t.PilotGone=true;
                t.ReturnToSeatBy=Mathf.Min(t.ReturnToSeatBy,Time.time+3f);
            }
            if(Time.time>=t.ReturnToSeatBy||Time.time>=t.Deadline)
            {
                const string reason="Flight ended   /   Use normal cargo controls";
                if(retained)VcsTransport.ParkedMedical(a,t.Pilot,reason);
                End(t,false,false,reason);return;
            }
            bool returning=t.Phase==Stage.Returning;
            if(t.PilotGone||!VcsTransport.ResumeMedical(a,t.Pilot,team,returning?t.Home:t.Pickup,returning))return;
            t.ReturnToSeatBy=0;t.Settled=0;
            VcsSquadTactics.Report(t.Squad,"MEDEVAC   /   Pilot back at controls");
        }
        static void Boarding(Flight t)
        {
            var a=t.Aircraft;var team=t.Lift;
            if(team.CarrierId!=a.persistentID.Id||
               team.Mode!=SquadMode.Boarding&&team.Mode!=SquadMode.Carried)
            {End(t,false,true,"Boarding interrupted");return;}
            if(Time.time>=t.Deadline)
            {End(t,false,true,"No safe return leg");return;}
            if(team.Mode==SquadMode.Boarding)return;
            if(t.NextSite==0)
            {
                t.LoadedAt=a.GlobalPosition();
                t.NextSite=Time.time+1f;
                t.NextBoard=0;
                t.Deadline=Time.time+(!t.Human&&t.Plan==null?45f:100f);
            }
            if(Time.time<t.NextBoard)return;
            t.NextBoard=Time.time+1f;
            // The player reference can clear before the pilot state on a
            // disconnect. Dispatch only once an AI can legitimately resume.
            if(!t.Human&&!Autonomous(a))return;
            // A departing pilot may already have landed at a valid base
            // other than the proposed return marker. Let the native pilot
            // hold this touchdown and its ramp rather than taking off for
            // a second flight. Destination still validates the footprint,
            // contacts and pad reservation before the order is committed.
            if(!t.Human&&t.Plan==null&&t.Departed&&Transport.GroundSafe(a)&&
               a.rb.linearVelocity.sqrMagnitude<1f&&TryLandSurface(a.transform.position,a,out var pad))
            {
                var field=ReceivingAt(t,pad);
                if(field){t.Base=field;t.Home=pad.ToGlobalPosition();}
            }
            if(SendHome(t))VcsSquadTactics.Report(t.Squad,"MEDEVAC   /   Airlift to friendly base");
        }
        static void Returning(Flight t)
        {
            var a=t.Aircraft;var team=t.Lift;
            if(!a.IsLanded()&&(a.radarAlt>8f||ParaFlight.Horizontal(t.LoadedAt-a.GlobalPosition()).sqrMagnitude>625f))
                t.Departed=true;
            bool steady=t.Departed&&Transport.GroundSafe(a)&&a.rb.linearVelocity.sqrMagnitude<2.25f;
            if(steady)
            {
                // Capture a genuine landed handoff, even if the player uses
                // the standard cargo control just before automatic unloading.
                t.Landed=ReceivingAt(t,a.transform.position);
                if(t.Landed&&t.Human&&team.Mode==SquadMode.Carried&&Time.time>=t.NextBoard)
                {
                    if(t.Settled<=0)t.Settled=Time.time;
                    if(Time.time-t.Settled>=.8f)
                    {
                        t.NextBoard=Time.time+1;
                        var result=VcsOrders.AirExitRequest(team,a);
                        if(result.Accepted==0&&++t.Attempts==1)
                            VcsSquadTactics.Report(t.Squad,"MEDEVAC   /   Clear the unloading ramp");
                    }
                }
            }
            else if(team.Mode==SquadMode.Carried){t.Settled=0;t.Landed=null;}
            if(team.Mode==SquadMode.Ground)
            {
                int count=Deliver(t);
                End(t,count>0,false,count>0?count+" treated at base":"Outside friendly handover area");
                return;
            }
            if(team.CarrierId!=a.persistentID.Id||
               team.Mode!=SquadMode.Deploying&&team.Mode!=SquadMode.Carried||Time.time>t.Deadline)
            {End(t,false,t.Diverting,"Medical delivery interrupted");return;}
            if(team.Mode==SquadMode.Deploying||Time.time<t.NextSite)return;
            t.NextSite=Time.time+2f;
            if(t.Diverting||!Receiving(t.Base,t.Side))
            {
                if(t.Human&&steady&&Receiving(t.Landed,t.Side))return;
                // Never overwrite another flight. The original pilot may
                // have ended the old approach while a threat was active.
                if(!t.Human&&VcsAirPolicy.Trip(a,out var current,out _,out _)&&current!=t.Plan)
                {End(t,false,false,"Medical return replaced");return;}
                QueueDiversion(t);
                t.NextSite=Time.time+3f;
                // A warning or a temporarily blocked pad can reject a single
                // dispatch. Retry within the bounded diversion window, even
                // when Destination has already found a replacement field.
                if(SendHome(t))VcsSquadTactics.Report(t.Squad,"MEDEVAC   /   Diverting to friendly base");
            }
            else if(!t.Human&&!Owns(t))
                End(t,false,false,"Medical return interrupted");
        }
        // A crew change after a verified touchdown cannot revoke an
        // unloading already committed by the pilot. Let the native ramp
        // finish, but no departed or replacement pilot earns the payment.
        static void FinishRamp(Flight t)
        {
            if(!t.CareOnly)
            {
                t.CareOnly=true;t.Deadline=Time.time+60f;
                if(t.Human)VcsTransport.EndMedical(t.Aircraft,"Patients handed to ground crew");
            }
            if(t.Lift.Mode==SquadMode.Deploying&&Time.time<t.Deadline&&Receiving(t.Landed,t.Side))return;
            int count=Deliver(t);
            End(t,count>0,false,count>0?count+" treated at base":"Ground handoff interrupted");
        }
        static void Process(Flight t)
        {
            if(t.Phase==Stage.Inbound){Inbound(t);return;}
            var a=t.Aircraft;var team=t.Lift;
            if(!team||!team.Vehicle||team.Vehicle.disabled||team.AliveCount==0||team.Vehicle.NetworkHQ!=t.Side)
            {End(t,false,true,"No surviving patients");return;}
            bool lost=!a||a.disabled||a.NetworkHQ!=t.Side||!a.rb||!a.IsServer||a.HasEjected();
            bool away=!lost&&t.Human&&!Crew(t);
            if(t.CareOnly||t.Phase==Stage.Returning&&t.Departed&&Receiving(t.Landed,t.Side)&&
               (team.Mode==SquadMode.Deploying||team.Mode==SquadMode.Ground)&&
               (lost||away||!t.Human&&a.Player!=null))
            {FinishRamp(t);return;}
            if(lost){End(t,false,false,"Medical transport lost");return;}
            // A new human pilot must opt in. Never redirect, release cargo
            // or issue a rescue payment for a flight they did not accept.
            if(!t.Human&&a.Player!=null)
            {End(t,false,false,"Aircraft taken over");return;}
            if(away){PilotAway(t);return;}
            if(t.Phase==Stage.Boarding)
            {
                if(!t.Human&&t.Plan!=null&&!Owns(t)){End(t,false,false,"Pickup interrupted");return;}
                Boarding(t);
            }
            else Returning(t);
        }
        internal static void Tick()
        {
            if(Time.time<nextTick)return;
            nextTick=Time.time+.10f;
            RefreshRolls();
            if(byTeam.Count==0)return;
            expired.Clear();
            foreach(var pair in byTeam)
            {
                var t=pair.Value;
                if(!Active(t))
                {if(Time.time>t.RemoveAt||!pair.Key)expired.Add(pair.Key);continue;}
                try{Process(t);}
                catch(Exception e)
                {
                    Debug.LogException(e);
                    End(t,false,true,"Medical flight interrupted");
                }
            }
            foreach(var s in expired)byTeam.Remove(s);
        }
        internal static void Clear()
        {
            flights.Clear();byTeam.Clear();expired.Clear();ClearRolls();ClearOffers();returnPermits=new();nextTick=0;
        }
    }

    // Keep the pilot check and its private job ledger together. The
    // transport service already resolves real crew, including parked
    // aircraft whose owner is currently using a VCS seat.
    internal static partial class VcsTransport
    {
        internal static bool MedicalOwner(Aircraft a,Player p)=>a&&a.IsServer&&Reachable(p)&&
            p.HQ==a.NetworkHQ&&p==a.Player&&SquadNet.Controls(p,a);
        internal static bool MedicalOperator(Aircraft a,Player p)=>MedicalOwner(a,p)&&Operator(a)==p;
        internal static bool MedicalDesk(Aircraft a,Player p,Squad team)=>Operator(a)==p&&
            jobs.TryGetValue(a,out var j)&&j.Kind==Task.Medical&&j.Crew==p&&j.Net==a.NetId&&
            j.Team==team&&team&&team.Vehicle&&team.Vehicle.NetId==j.TeamNet;
        internal static void ParkedMedical(Aircraft a,Player p,string notice)
        {
            // The transport sweep can close its card just before the
            // medical sweep. Keep the guidance visible in either order.
            if(jobs.TryGetValue(a,out var j)&&j.Kind==Task.Medical&&j.Crew==p)End(j,notice);
            else if(MedicalOwner(a,p))Message(p,notice);
        }
        internal static bool ResumeMedical(Aircraft a,Player p,Squad team,GlobalPosition mark,bool returning)
        {
            if(!Server||!MedicalOperator(a,p)||!Visible(p,a)||Occupied(p)||Assigned(a)||Assigned(team)||
               !team||!team.Vehicle||team.Vehicle.NetworkHQ!=a.NetworkHQ||team.Mode!=SquadMode.Carried||
               team.CarrierId!=a.persistentID.Id||!VcsMedicalEvac.Assigned(a))return false;
            // Restore the accepted leg directly. A fresh offer would ask
            // the returning pilot to confirm a pickup that already happened.
            Register(new Job{Vehicle=a,Crew=p,Team=team,Point=mark,Count=team.AliveCount,Kind=Task.Medical,
                State=returning?Phase.Returning:Phase.Boarding,Name=team.Spec.Name,
                Status=returning?"DELIVER TO BASE":"BOARDING CASUALTIES"});
            return true;
        }
        internal static void RecordPatients(Squad s,Player p,Aircraft a)
        {
            // The same handoff ledger as normal carried squads binds the
            // exact player on shared IDs, then releases a disconnected
            // holder to the active carrier or the faction after recovery.
            if(s&&s.Server&&s.Vehicle&&Reachable(p)&&s.Vehicle.NetworkHQ==p.HQ)RememberHandoff(s,p,a);
        }
    }
}
