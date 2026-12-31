using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Reflection.Emit;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
using static NOInfantry.Squads.AIAircraftPolicy;

namespace NOInfantry.Squads
{
    // Attach passenger state only to a stop we requested or an assisted flight.
    // The pilot and all approach, boarding and unloading mechanics remain stock.
    internal sealed partial class VcsPilotRide
    {
        static readonly ConditionalWeakTable<InfantryTransportPilotState,VcsPilotRide> rides=new();
        readonly InfantryTransportPilotState state;
        readonly Pilot pilot;
        readonly Aircraft aircraft;
        internal InfantrySortiePlan Route=>state.plan;
        VcsPilotRide(InfantryTransportPilotState state,Pilot pilot)
        {
            this.state=state;
            this.pilot=pilot;
            aircraft=pilot.aircraft;
        }
        internal static VcsPilotRide Attach(InfantryTransportPilotState state,Pilot pilot)
        {
            var ride=new VcsPilotRide(state,pilot);
            rides.Add(state,ride);
            return ride;
        }
        internal static bool TryGet(InfantryTransportPilotState state,out VcsPilotRide ride)=>rides.TryGetValue(state,out ride);

        internal void RideFly(GlobalPosition position)
        {
            var delta=ParaFlight.Horizontal(state.site-position);
            // The shared arrival controller also damps the last metres of
            // rope flight. Keep a single continuous aim through the handoff.
            state.Fly(position,delta,delta.magnitude);
        }

        [HarmonyPatch(typeof(InfantryTransportPilotState),nameof(InfantryTransportPilotState.EnterState))]
        static class Enter
        {
            static void Postfix(InfantryTransportPilotState __instance,Pilot __0)
            {
                var a=__0.aircraft;
                if(!a)return;
                // The core seeds its glide from actual height above the new LZ.
                // Keep that reference through ferry and passenger handoffs.
                if(VcsAirPolicy.Passenger(a,__instance.plan))
                    __instance.deadline=Mathf.Max(__instance.deadline,
                        Time.time+Mathf.Max(150f,110f+VcsFerry.Range(a,__instance.site)/28f));
            }
        }

        [HarmonyPatch(typeof(InfantryTransportPilotState),nameof(InfantryTransportPilotState.FixedUpdateState))]
        static class Tick
        {
            static bool Prefix(InfantryTransportPilotState __instance,Pilot __0)
            {
                var a=__0.aircraft;
                if(!a||a.disabled||a.Player!=null||a.autopilot==null||__instance.finished)return true;
                if(!VcsMedicalEvac.ContinuePassenger(__instance,__0)||!VcsTransport.ContinuePassenger(__instance,__0))return false;
                if(TryGet(__instance,out var ride)&&ride.exitHold!=null)
                {
                    ride.TickExit();
                    return false;
                }
                if(__instance.releaseStarted||Time.time<__instance.nextAssessment||!VcsAirPolicy.Passenger(a,__instance.plan))return true;
                VcsAirPolicy.RenewSite(a);
                if(__instance.TotalLoad()==0)
                {
                    if(!__instance.CabinOccupied())__instance.Finish(__instance.initialLoad>0,"passengers no longer aboard");
                    else
                    {
                        var here=a.GlobalPosition();
                        var delta=ParaFlight.Horizontal(__instance.site-here);
                        __instance.Fly(here,delta,delta.magnitude);
                    }
                    return false;
                }
                if(VcsFerry.Range(a,__instance.site)<250f&&!SiteSafe(a,__instance.site.ToLocalPosition()))
                {
                    __instance.Finish(false,"passenger landing zone unsafe");
                    return false;
                }
                return true;
            }
        }
    }

    internal static partial class VcsAirPolicy
    {
        // Associate a player order with the exact stock assignment. An editor or
        // commander replacement must never be cleared when this sortie ends.
        sealed class Request
        {
            internal AircraftLandingZones.Order Order;
            internal InfantrySortiePlan Plan;
        }
        static readonly ConditionalWeakTable<Aircraft,Request> requests=new();
        internal static AircraftLandingZones.Order Pending(Aircraft a)=>
            a&&AircraftLandingZones.assigned.TryGetValue(a,out var job)&&!job.Released?job.Order:null;
        static void Register(Aircraft a,InfantrySortiePlan plan)
        {
            requests.Remove(a);
            requests.Add(a,new Request{Order=Pending(a),Plan=plan});
        }
        internal static bool Passenger(Aircraft a,InfantrySortiePlan plan)=>
            requests.TryGetValue(a,out var request)&&request.Plan==plan;
        internal static void RenewSite(Aircraft a)
        {
            if(assignments.TryGetValue(a,out var job)&&job.Plan!=null)job.ReservationUntil=Time.time+480f;
        }

        internal static string Board(Player player,uint carrierId,HashSet<uint> ids,out int accepted,Aircraft a)
        {
            accepted=0;
            if(!a||!a.IsServer||a.disabled||player?.HQ==null||a.HQ.Value!=player.HQ||a.persistentID.Id!=carrierId)
                return "Select a friendly transport.";
            if(SquadNet.Controls(player,a))
                return AircraftBoardingOrder.Apply(player,carrierId,ids,out accepted);
            // Stock Apply addresses only a player's own aircraft. Walk-in pickup
            // on an AI aircraft is one local team, already within reach.
            if(ids.Count!=1||!Transport.Supported(a.definition)||
                PrimroseCompatibility.Is(a.definition)||KarTransport.Is(a.definition)||!Transport.GroundSafe(a))
                return "Wait for a friendly transport to land and stop.";
            if(FieldCabin.BlocksTroopRamp(a))return FieldCabin.BlockedTroopRampMessage;
            var s=Squad.Live.FirstOrDefault(t=>t&&t.Vehicle&&ids.Contains(t.Vehicle.persistentID.Id));
            if(!s||!s.Initialized||!s.Server||s.Vehicle.disabled||s.Mode!=SquadMode.Ground||s.AliveCount==0||
                !SquadOwnership.CanCommand(s,player)||!VcsLink.Controls(player,s)||!AircraftBoardingOrder.Near(s,a))
                return "Regroup beside the aircraft.";
            if(a.Player==null&&(!VcsTransport.SharesCabin(a,s,player)||VcsTransport.ParkedDoor(a)||
                VcsAirMission.ExitState(a)!=null))
                return "Another squad has this AI transport. Press U to request a pickup.";
            if(a.Player!=null&&!VcsTransport.BoardingPermit(s,a,player))
                return "Ask the pilot for pickup through Request Transport";
            if(s.AfterShelterPickup!=null||s.F7PickupAircraft&&s.F7PickupRevision==s.GroundOrderRevision)
                return "Squad already has a pending pickup order.";
            if(!AircraftBoardingOrder.HasSeats(s,a))return "Not enough seats.";
            if(!Embark.Begin(s,a))return "Wait for a clear entrance.";
            accepted=1;
            return "Squad boarding.";
        }

        [HarmonyPatch(typeof(AIAircraftPolicy),nameof(AIAircraftPolicy.SortieEnded))]
        static class End
        {
            static void Prefix(Aircraft __0)
            {
                if(!__0||!requests.TryGetValue(__0,out var request))return;
                if(AircraftLandingZones.assigned.TryGetValue(__0,out var job)&&job.Order==request.Order)
                    AircraftLandingZones.assigned.Remove(__0);
                requests.Remove(__0);
            }
        }

        [HarmonyPatch(typeof(AIAircraftPolicy),nameof(AIAircraftPolicy.SiteReserved))]
        static class Reserved
        {
            static void Postfix(Aircraft __0,Vector3 __1,ref bool __result)
            {
                if(!__result)__result=VcsFerry.OtherApproach(__0,__1);
            }
        }

        [HarmonyPatch(typeof(AIAircraftPolicy),nameof(AIAircraftPolicy.UsesInfantry))]
        static class ConvertedCargo
        {
            static void Postfix(Aircraft __0,MountedUnit[] __1,ref bool __result)
            {
                if(!__result&&__1.Length==0&&Transport.Carried(__0).Any(VcsCabin.Converted)&&
                    !NativeLogisticsNeeded(__0,__0.loadout))__result=true;
            }
        }

        [HarmonyPatch(typeof(AircraftLandingZones),nameof(AircraftLandingZones.Compatible))]
        static class Compatible
        {
            static void Postfix(Aircraft __0,Insertion __1,MountedUnit[] __2,ref bool __result)
            {
                if(!__result&&__2.Length>0)return;
                var seated=Transport.Carried(__0);
                if(seated.Length==0)return;
                if(__1==Insertion.Parachute)
                    __result=Plugin.IndividualAirdrop.Value&&DoorRouting.Mask(__0,DoorOperation.Air)!=0&&seated.All(ParachuteKit.Available);
                else if(__1==Insertion.Rope)
                    __result=Plugin.FastRopeEnabled.Value&&DoorRouting.Mask(__0,DoorOperation.Rope)!=0&&seated.All(s=>!Motorbikes.Is(s.Spec));
                else __result=DoorRouting.Mask(__0,DoorOperation.Ground)!=0;
            }
        }

        // Preserve the stock pause timer, fuel checks and warning response.
        // The two pause predicates only count unspent rails. Count seated
        // passengers too, without adding any fake cargo to the launch array.
        [HarmonyPatch]
        static class RetainSeatedPassengers
        {
            static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                yield return AccessTools.Method(typeof(AIAircraftPolicy),nameof(AIAircraftPolicy.EndOrPause));
                yield return AccessTools.Method(typeof(AIAircraftPolicy),nameof(AIAircraftPolicy.TryRetainPausedTransport));
            }

            static UIntPtr Count(MountedUnit[] cargo,Aircraft carrier)
            {
                if(cargo.Length!=0)return (UIntPtr)(uint)cargo.Length;
                if(!assignments.TryGetValue(carrier,out var job)||job.Plan==null)return UIntPtr.Zero;
                if(job.Plan.Authored&&Pending(carrier)==null)return UIntPtr.Zero;
                var seated=Transport.Carried(carrier);
                if(!Passenger(carrier,job.Plan)&&!seated.Any(VcsCabin.Converted))return UIntPtr.Zero;
                if(job.Plan.Method==Insertion.Rope&&seated.Any(s=>Motorbikes.Is(s.Spec)))return UIntPtr.Zero;
                return (UIntPtr)(uint)seated.Length;
            }

            // A paused parachute pass also tests fresh.Any(ParachuteKit.Available).
            // Preserve that test and include the actual seated manifest on a
            // registered passenger jump, just as the core release code does.
            static bool Jumpers(IEnumerable<MountedUnit> cargo,Func<MountedUnit,bool> test,Aircraft a)
            {
                if(cargo.Any(test))return true;
                return assignments.TryGetValue(a,out var job)&&job.Plan?.Method==Insertion.Parachute&&
                    Passenger(a,job.Plan)&&Pending(a)!=null&&Transport.Carried(a).Any(ParachuteKit.Available);
            }

            static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
            {
                var code=instructions.ToList();
                var fresh=AccessTools.Method(typeof(Transport),nameof(Transport.Fresh));
                int index=code.FindIndex(op=>op.opcode==OpCodes.Ldlen);
                int start=code.FindIndex(op=>op.Calls(fresh));
                if(start<0||index<=start||code.Count(op=>op.opcode==OpCodes.Ldlen)!=1)return code;
                // Confirm the array is the same local that received Fresh().
                if(index!=start+1&&!SameSlot(code[start+1],code[index-1]))return code;
                var length=code[index];
                length.opcode=OpCodes.Ldarg_0;
                length.operand=null;
                code.Insert(index+1,new CodeInstruction(OpCodes.Call,
                    AccessTools.Method(typeof(RetainSeatedPassengers),nameof(Count))));
                int any=code.FindIndex(op=>op.opcode==OpCodes.Call&&op.operand is System.Reflection.MethodInfo method&&
                    method.DeclaringType==typeof(Enumerable)&&method.Name==nameof(Enumerable.Any)&&
                    method.GetParameters().Length==2&&method.GetGenericArguments()[0]==typeof(MountedUnit));
                if(any>=0)
                {
                    code[any].opcode=OpCodes.Ldarg_0;
                    code[any].operand=null;
                    code.Insert(any+1,new CodeInstruction(OpCodes.Call,
                        AccessTools.Method(typeof(RetainSeatedPassengers),nameof(Jumpers))));
                }
                return code;
            }

            static bool SameSlot(CodeInstruction store,CodeInstruction load)=>
                store.opcode==OpCodes.Stloc_0&&load.opcode==OpCodes.Ldloc_0||
                store.opcode==OpCodes.Stloc_1&&load.opcode==OpCodes.Ldloc_1||
                store.opcode==OpCodes.Stloc_2&&load.opcode==OpCodes.Ldloc_2||
                store.opcode==OpCodes.Stloc_3&&load.opcode==OpCodes.Ldloc_3||
                (store.opcode==OpCodes.Stloc_S||store.opcode==OpCodes.Stloc)&&
                (load.opcode==OpCodes.Ldloc_S||load.opcode==OpCodes.Ldloc)&&Equals(store.operand,load.operand);
        }

        [HarmonyPatch(typeof(AircraftLandingZones),nameof(AircraftLandingZones.TryPlan))]
        static class RestoreRoute
        {
            static bool Prefix(Aircraft __0,ref MountedUnit[] __1,ref InfantrySortiePlan __2,ref bool __result)
            {
                var order=Pending(__0);
                if(order==null)return true;
                if(requests.TryGetValue(__0,out var request)&&request.Order==order)
                {
                    var site=request.Plan.Site.ToLocalPosition();
                    __result=request.Plan.Method==Insertion.Parachute?RestoreJump(__0,request.Plan,__1):
                        AircraftLandingZones.Compatible(__0,request.Plan.Method,__1)&&SiteSafe(__0,site)&&
                        (request.Plan.Method==Insertion.Rope?AIAircraftPolicy.GroundFootprint(__0,site,true):
                            VcsTransport.RestoreFootprint(__0,request.Plan,site));
                    __2=__result?request.Plan:null;
                    if(!__result)SortieEnded(__0,false,false);
                    return false;
                }
                // The editor's stock insertion planner reads mount definitions.
                // Supply converted mounts only during planning, never during release.
                var converted=Transport.Carried(__0).Where(VcsCabin.Converted)
                    .Select(t=>t.GetComponent<VcsCabinOrigin>().Mount).Where(m=>m).ToArray();
                if(converted.Length>0)__1=__1.Concat(converted).ToArray();
                return true;
            }
        }
    }
}
