using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class AIAircraftPolicy
    {
        private sealed class Assignment
        {
            internal InfantrySortiePlan Plan;
            internal bool ReturnAfterTakeoff,ReturnAfterWarning;
            internal float TryAgain, ReservationUntil, NextProbe;
            internal float ClearSince, PauseUntil;
            internal bool Paused;
        }

        private sealed class RescueReservation
        {
            internal Aircraft Aircraft;
            internal float Deadline;
        }

        private static readonly ConditionalWeakTable<Aircraft,Assignment> assignments =
            new ConditionalWeakTable<Aircraft,Assignment>();
        private static readonly List<Aircraft> reservedSites=new List<Aircraft>();
        private static readonly ConditionalWeakTable<PilotDismounted,RescueReservation> rescueReservations =
            new ConditionalWeakTable<PilotDismounted,RescueReservation>();

        internal static bool AllowsRelease(Aircraft carrier) =>
            carrier==null || carrier.Player!=null || Plugin.AllowAIAircraftInfantry.Value;

        private static bool RescueClaimed(PilotDismounted pilot,Aircraft carrier) =>
            rescueReservations.TryGetValue(pilot,out var reservation) && reservation.Aircraft!=null &&
            reservation.Aircraft!=carrier && !reservation.Aircraft.disabled && Time.time<reservation.Deadline;

        internal static void Remember(Aircraft aircraft, InfantrySortiePlan plan)
        {
            var assignment=assignments.GetOrCreateValue(aircraft);
            assignment.Plan=plan;
            assignment.ReturnAfterWarning=false;
            assignment.Paused=false;
            assignment.ClearSince=0f;
            assignment.TryAgain=0f;
            assignment.ReservationUntil=Time.time+480f;
            if(!reservedSites.Contains(aircraft))reservedSites.Add(aircraft);
            if(plan.Pilot!=null)
            {
                var reservation=rescueReservations.GetOrCreateValue(plan.Pilot);
                reservation.Aircraft=aircraft;
                reservation.Deadline=Time.time+300f;
            }
        }

        private static bool SiteReserved(Aircraft aircraft,Vector3 position)
        {
            for(int i=reservedSites.Count-1;i>=0;i--)
            {
                var other=reservedSites[i];
                if(other==null||other.disabled||!assignments.TryGetValue(other,out var assignment)||
                    assignment.Plan==null||Time.time>assignment.ReservationUntil||Time.time<assignment.ReservationUntil-485f)
                {reservedSites.RemoveAt(i);continue;}
                if(other==aircraft||other.NetworkHQ!=aircraft.NetworkHQ)continue;
                var difference=assignment.Plan.Site.ToLocalPosition()-position;
                difference.y=0f;
                if(difference.sqrMagnitude<100f*100f)return true;
            }
            return false;
        }
        internal static TeamSpec[] Priorities(InfantrySortiePlan plan)
        {
            var keys=new List<string>();
            if(plan.Purpose==InfantrySortiePlan.Intent.Rescue)
            {
                keys.AddRange(new[] {"SAR_TEAM","RIFLE_SQUAD","MANPADS"});
                return keys.Select(key=>Catalog.Specs.First(s=>s.Key==key)).ToArray();
            }

            bool parachute=plan.Method==Insertion.Parachute;
            if(parachute)
            {
                keys.Add("PARATROOPER");
                if(plan.Armor)keys.Add("PARA_AT");
                if(plan.AirThreat)keys.Add("PARA_AA");
                keys.Add("MORTAR");
                if(!plan.Armor)keys.Add("PARA_AT");
                if(!plan.AirThreat)keys.Add("PARA_AA");
                keys.Add("RIFLE_SQUAD");
                keys.Add("MANPADS");
            }
            else
            {
                keys.Add(plan.Purpose==InfantrySortiePlan.Intent.Assault?"ASSAULT_SQUAD":"STANDARD_SQUAD");
                if(plan.Armor)keys.Add("AT_SQUAD");
                if(plan.AirThreat)keys.Add("MANPADS");
                keys.Add("RIFLE_SQUAD");
                keys.Add("GROUND_MORTAR");
                if(!plan.Armor)keys.Add("AT_SQUAD");
                if(!plan.AirThreat)keys.Add("MANPADS");
                keys.Add("RECON");
                keys.Add("MG_TEAM");
            }
            return keys.Select(key=>Catalog.Specs.First(s=>s.Key==key)).ToArray();
        }

        private static bool MountWithinBudget(WeaponMount mount,HardpointSet slot,ref float budget)
        {
            float cost=WeaponChecker.GetMountCost(mount,slot);
            if(cost>budget)return false;
            budget-=cost;
            return true;
        }

        internal static int Fill(Aircraft a,Airbase origin,Loadout loadout,InfantrySortiePlan plan)
        {
            var sets=a.weaponManager.hardpointSets;
            var mounts=loadout.WeaponSlots();
            int slots=Math.Min(sets.Length,mounts.Count);
            bool heavyLift=MercatorCompatibility.Is(a.definition)&&plan.Method==Insertion.Parachute&&
                plan.Purpose!=InfantrySortiePlan.Intent.Rescue;
            int seats=CargoBayOccupancy.MaxInfantry(a,CargoBayOccupancy.NativeLoadout(a,loadout));
            if(!heavyLift)seats=Mathf.Min(Transport.IsIbis(a.definition)?20:32,seats);
            var picks=Priorities(plan);
            if(heavyLift)
            {
                // Add line infantry after the specialist package. A single
                // steerable manifest avoids a needless second pass over the LZ.
                var line=Catalog.Specs.First(s=>s.Key=="PARATROOPER");
                var supply=Catalog.Specs.First(s=>s.Key=="PARA_SUPPLY");
                picks=picks.Where(ParachutePlan.Capable).Concat(new[]{supply})
                    .Concat(Enumerable.Repeat(line,seats/line.Members.Length)).ToArray();
            }
            var allowed=new List<WeaponMount>();
            float budget=a.NetworkHQ.factionFunds;
            for(int i=0;i<slots;i++)
                if(mounts[i]!=null && !MountWithinBudget(mounts[i],sets[i],ref budget))
                    return 0;
            int count=0;
            foreach(var spec in picks)
            {
                if((!heavyLift&&count>=5) || Motorbikes.Spaces(spec)>seats)continue;
                int index=Array.IndexOf(Catalog.Specs,spec);
                bool needsKit=plan.Method==Insertion.Parachute&&!ParachutePlan.Capable(spec);
                var option=Catalog.MountFor(index,needsKit);
                if(needsKit&&Catalog.MountIndex(option,out var parachutes)>=0&&!parachutes)continue;
                for(int slot=0;slot<slots;slot++)
                {
                    if(mounts[slot]!=null || sets[slot].hardpoints.Count!=1 ||
                        !sets[slot].weaponOptions.Contains(option) || !WeaponChecker.MountAllowedConflict(sets[slot],loadout))
                        continue;
                    allowed.Clear();
                    WeaponChecker.GetAvailableWeaponsNonAlloc(null,sets[slot],origin,a.NetworkHQ,false,allowed);
                    if(!allowed.Contains(option) || !MountWithinBudget(option,sets[slot],ref budget))continue;
                    mounts[slot]=option;
                    seats-=Motorbikes.Spaces(spec);count++;
                    break;
                }
                // A failed rescue seat allocation must not produce an escort-only rescue flight.
                if(spec.Key=="SAR_TEAM" && count==0)return 0;
            }
            return count;
        }

        internal static bool NativeLogisticsNeeded(Aircraft a,Loadout loadout)
        {
            var supply=a.NetworkHQ?.RearmMissionController;
            if(supply==null||loadout==null)return false;
            foreach(var mount in loadout.WeaponSlots())
            {
                var info=mount?.info;
                // A Grasshopper is an optional occupied cargo slot, not a reason to block other normal infantry slots.
                if(SupplyGlideStore.IsStore(info))continue;
                if(ReconDroneRack.IsStore(info))continue;
                if(info!=null&&(info.rearmShip||info.rearmGround)&&
                    supply.TryGetUnitNeedingRearm(info.rearmShip,info.rearmGround,out _)) return true;
            }
            return false;
        }

        [HarmonyPatch(typeof(WeaponManager),"SelectAIAircraftWeapons")]
        private static class SelectLoadout
        {
            private static void Postfix(WeaponManager __instance,Airbase __0,Loadout __result)
            {
                if(__result==null)return;
                for(int i=0;i<__result.WeaponSlots().Count;i++)
                    if(Catalog.InfantryMount(__result.WeaponSlots()[i]))__result.WeaponSlots()[i]=null;

                var aircraft=F.Get<Aircraft>(__instance,"aircraft");
                AICargoLogistics0912.Prepare(aircraft,__0,__result);
                if(!Plugin.AllowAIInfantryLoadouts.Value||!AllowsRelease(aircraft)||!Catalog.Ready||aircraft==null||
                    aircraft.Player!=null||aircraft.NetworkHQ==null||KarTransport.Is(aircraft.definition)||!Transport.Supported(aircraft.definition)||
                    NativeLogisticsNeeded(aircraft,__result)) return;
                var origin=__0??aircraft.NetworkHQ.GetNearestAirbase(aircraft.transform.position,float.MaxValue,default(RunwayQuery));
                if(origin==null||origin.CurrentHQ!=aircraft.NetworkHQ||
                    !FindPlan(aircraft,true,true,out var plan))return;
                if(Fill(aircraft,origin,__result,plan)>0)
                {Remember(aircraft,plan);return;}

                // Idle stock cargo can fill the cabin before we know the sortie.
                // Keep it if no legal replacement can be assembled.
                var sets=aircraft.weaponManager.hardpointSets;
                var displaced=new List<(int,Loadout.Mount)>();
                for(int i=0;i<Math.Min(sets.Length,__result.WeaponSlots().Count);i++)
                {
                    var mount=__result.WeaponSlots()[i];
                    if(HelicopterTransport.Seats(aircraft.definition)>0 && mount!=null && !mount.Cargo && !mount.Troops)continue;
                    if(ReconDroneRack.IsStore(mount?.info)||SupplyGlideStore.IsStore(mount?.info)||!CargoBayOccupancy.Native(sets[i],__result.mounts[i]))continue;
                    displaced.Add((i,__result.mounts[i]));
                    __result.WeaponSlots()[i]=null;
                }
                if(displaced.Count==0)return;
                if(Fill(aircraft,origin,__result,plan)>0)Remember(aircraft,plan);
                else foreach(var entry in displaced)__result.mounts[entry.Item1]=entry.Item2;
            }
        }

        private static bool UsesInfantry(Aircraft aircraft, MountedUnit[] cargo) =>
            cargo.Length>0 && !NativeLogisticsNeeded(aircraft,aircraft.loadout);

        // The fixed-wing combat pilot also calls SwitchState when it notices a
        // mounted unit. Its native transport state picks a station and fires it
        // independently of the infantry manifest, just like the helicopter's.
        private static bool NativeCargoState(PilotBaseState state) =>
            state is AIHeloTransportState || state is AIPilotTransportState;

        private static bool StockDeliveryState(PilotBaseState state) =>
            state is AIHeloCombatState || state is AIPilotCombatModes || NativeCargoState(state);

        private static PilotBaseState AwaitDelivery(Pilot pilot,PilotBaseState requested)
        {
            var current=F.Get<PilotBaseState>(pilot,"currentState");
            if(current is AIHeloCombatState || current is AIPilotCombatModes)return current;
            PilotBaseState combat=requested is AIPilotTransportState
                ? (PilotBaseState)F.Get<AIPilotCombatModes>(pilot,"AICombatState")
                : F.Get<AIHeloCombatState>(pilot,"AIHeloCombatState");
            return combat ?? current ?? requested;
        }

        [HarmonyPatch(typeof(Pilot),nameof(Pilot.SwitchState))]
        private static class PilotTransition
        {
            private static void Prefix(Pilot __instance,ref PilotBaseState __0)
            {
                bool landing=__0 is AIHeloLandingState||__0 is AIPilotLandingState;
                if(!landing&&!StockDeliveryState(__0))return;
                var aircraft=F.Get<Aircraft>(__instance,"aircraft");
                if(aircraft==null||!aircraft.IsServer||aircraft.Player!=null||aircraft.disabled||
                    KarTransport.Is(aircraft.definition)||!Transport.Supported(aircraft.definition)||!AllowsRelease(aircraft))return;
                // A native pilot may finish its temporary combat task by requesting
                // landing instead of another combat update. Only intercept that handoff
                // for a valid interrupted delivery. Retain the return if the trip cannot be completed.
                if(landing)
                {
                    if(!assignments.TryGetValue(aircraft,out var pending))return;
                    pending.ReturnAfterWarning=false;
                    if(!pending.Paused)return;
                    var prior=F.Get<PilotBaseState>(__instance,"currentState");
                    if(!StockDeliveryState(prior))return;
                    if(TryRetainPausedTransport(aircraft,pending,__instance,ref __0) &&
                        !(__0 is InfantryTransportPilotState))__0=prior;
                    return;
                }
                var assignment=assignments.GetOrCreateValue(aircraft);
                // A fuel or damage abort can happen while the native warning
                // still owns flight. Remember the return until evasion is over.
                if(assignment.ReturnAfterWarning)
                {
                    if(aircraft.IsLanded())assignment.ReturnAfterWarning=false;
                    else if(!CanApproach(aircraft))
                    {
                        if(NativeCargoState(__0))__0=AwaitDelivery(__instance,__0);
                        return;
                    }
                    else
                    {
                        PilotBaseState home=FixedWing(aircraft)?(PilotBaseState)F.Get<AIPilotLandingState>(__instance,"AILandingState"):
                            F.Get<AIHeloLandingState>(__instance,"AIHeloLandingState");
                        if(home!=null){assignment.ReturnAfterWarning=false;__0=home;}
                        return;
                    }
                }
                if(assignment.ReturnAfterTakeoff)
                {
                    assignment.ReturnAfterTakeoff=false;
                    __0=F.Get<AIHeloLandingState>(__instance,"AIHeloLandingState")??__0;
                    return;
                }
                if(F.Get<PilotBaseState>(__instance,"currentState") is InfantryTransportPilotState active)
                {
                    if(active.KeepAssignedTask) __0=active;
                    return;
                }
                // A native warning response may request ordinary cargo transport before the
                // infantry retry timer elapses. Intercept that request before the retry guard.
                bool retrying=assignment.Paused;
                if(TryRetainPausedTransport(aircraft,assignment,__instance,ref __0))return;
                // EndPause relinquished a failed or expired sortie. A native cargo
                // request must not immediately spend the passengers at a different LZ.
                if(retrying && !aircraft.IsLanded() && CanApproach(aircraft))
                {
                    PilotBaseState home=FixedWing(aircraft)
                        ? (PilotBaseState)F.Get<AIPilotLandingState>(__instance,"AILandingState")
                        : F.Get<AIHeloLandingState>(__instance,"AIHeloLandingState");
                    if(home!=null){__0=home;return;}
                }
                if(Time.time<assignment.TryAgain||!CanApproach(aircraft))
                {
                    // A warning can precede the very first approach, before Paused
                    // has ever been set. Let combat keep control until a new probe.
                    if(NativeCargoState(__0)&&UsesInfantry(aircraft,Transport.Fresh(aircraft)))
                        __0=AwaitDelivery(__instance,__0);
                    return;
                }
                var cargo=Transport.Fresh(aircraft);
                if(AircraftLandingZones.Assigned(aircraft))
                {
                    if(!AircraftLandingZones.TryPlan(aircraft,cargo,out var authored))
                    {
                        assignment.TryAgain=Time.time+12f;
                        if(NativeCargoState(__0)&&UsesInfantry(aircraft,cargo))__0=AwaitDelivery(__instance,__0);
                        return;
                    }
                    Remember(aircraft,authored);
                    __0=new InfantryTransportPilotState(authored);
                    return;
                }
                if(!UsesInfantry(aircraft,cargo))return;
                bool air=cargo.All(ParachuteKit.Available);
                bool rescue=cargo.Any(c=>c.definition.unitPrefab.GetComponent<Squad>().Spec.Key=="SAR_TEAM");
                var plan=assignment.Plan;
                if(plan==null||plan.Method==Insertion.Parachute&&!air||
                    plan.Purpose==InfantrySortiePlan.Intent.Rescue&&(!rescue||!ValidPilot(plan.Pilot,aircraft))||
                    plan.Objective!=null&&plan.Objective.Status!=ObjectiveStatus.Running)
                {
                    if(!FindPlan(aircraft,rescue,air,out plan))
                    {
                        assignment.TryAgain=Time.time+12f;
                        if(NativeCargoState(__0)&&UsesInfantry(aircraft,cargo))__0=AwaitDelivery(__instance,__0);
                        return;
                    }
                    Remember(aircraft,plan);
                }
                __0=new InfantryTransportPilotState(plan);
            }
        }

        private static void EndPause(Aircraft aircraft,string reason)
        {
            Plugin.Log.LogInfo($"AI infantry sortie {aircraft.persistentID.Id}: returning with cargo, {reason}, fuel={aircraft.GetFuelLevel():P1}.");
            SortieEnded(aircraft,false,false);
            var assignment=assignments.GetOrCreateValue(aircraft);
            assignment.ReturnAfterWarning=!aircraft.IsLanded()&&!CanApproach(aircraft);
        }

        private static bool TryRetainPausedTransport(Aircraft aircraft, Assignment assignment, Pilot pilot,
            ref PilotBaseState requested)
        {
            var plan = assignment.Plan;
            if (!assignment.Paused || plan == null) return false;

            var cargo = Transport.Fresh(aircraft);
            bool validOrder = (!plan.Authored || AircraftLandingZones.Assigned(aircraft)) &&
                (plan.Objective == null || plan.Objective.Status == ObjectiveStatus.Running &&
                    plan.Objective.FactionHQ == aircraft.NetworkHQ) &&
                (plan.Purpose != InfantrySortiePlan.Intent.Rescue || ValidPilot(plan.Pilot,aircraft)) &&
                (plan.Purpose != InfantrySortiePlan.Intent.Assault || plan.Contact != null && !plan.Contact.disabled);
            if (!validOrder || cargo.Length == 0 || aircraft.IsLanded() ||
                plan.Method == Insertion.Parachute && !cargo.Any(ParachuteKit.Available))
            {
                EndPause(aircraft,"order, carrier or passengers no longer eligible");
                return false;
            }
            if(Time.time>=assignment.PauseUntil || !plan.CanFinish(aircraft))
            {
                EndPause(aircraft,Time.time>=assignment.PauseUntil?"interruption timeout":"insufficient fuel for delivery and return");
                return false;
            }

            // Keep the reservation alive for the assigned point. This does not bypass
            // the active warning or the existing checks for an eligible landing/release.
            assignment.ReservationUntil = Time.time + 480f;
            if (!reservedSites.Contains(aircraft)) reservedSites.Add(aircraft);
            var alert = aircraft.GetMissileWarningSystem();
            bool warning = alert != null && alert.IsWarning();
            var step = TransportPauseProgress.Update(Time.time,assignment.TryAgain,warning,ref assignment.ClearSince);
            if (step == TransportPauseProgress.Step.Resume &&
                (plan.Authored || plan.CanRelocate || SiteSafe(aircraft,plan.Site.ToLocalPosition()) &&
                    !SiteReserved(aircraft,plan.Site.ToLocalPosition())))
            {
                // Hand back navigation before the combat pilot takes a new job.
                // Keep the full clear interval before a passenger can depart.
                plan.MayUnloadAt=assignment.ClearSince+TransportPauseProgress.ClearForRelease;
                Remember(aircraft,plan);
                requested = new InfantryTransportPilotState(plan);
                Plugin.Log.LogInfo($"AI infantry sortie {aircraft.persistentID.Id}: resuming the same {(plan.Authored ? "editor LZ" : "AI transport assignment")}.");
                return true;
            }

            // The game still owns its warning response. Do not let it turn that
            // temporary handoff into a new cargo assignment or rerun the planner.
            if (NativeCargoState(requested)) requested=AwaitDelivery(pilot,requested);
            return true;
        }

        internal static void RefreshAuthoredOrder(Aircraft aircraft)
        {
            if(aircraft.pilots==null||!AllowsRelease(aircraft))return;
            foreach(var pilot in aircraft.pilots)
            {
                if(pilot==null)continue;
                var state=F.Get<PilotBaseState>(pilot,"currentState");
                if(state is InfantryTransportPilotState active && !active.ReleaseStarted)
                {
                    if(AircraftLandingZones.TryPlan(aircraft,Transport.Fresh(aircraft),out var authored))
                    {
                        Remember(aircraft,authored);
                        pilot.SwitchState(new InfantryTransportPilotState(authored));
                    }
                    else
                    {
                        active.CancelForReplacement();
                        SortieEnded(aircraft,false,false);
                        var fallback=FixedWing(aircraft)
                            ?(PilotBaseState)F.Get<AIPilotCombatModes>(pilot,"AICombatState")
                            :F.Get<AIHeloCombatState>(pilot,"AIHeloCombatState");
                        if(fallback!=null)pilot.SwitchState(fallback);
                    }
                }
                else if(StockDeliveryState(state))
                {
                    assignments.GetOrCreateValue(aircraft).TryAgain=0f;
                    pilot.SwitchState(state);
                }
            }
        }
        private static void ProbeStockPilot(Pilot pilot,PilotBaseState state)
        {
            var aircraft=F.Get<Aircraft>(pilot,"aircraft");
            if(aircraft==null||!aircraft.IsServer||aircraft.Player!=null||aircraft.disabled||
                !AllowsRelease(aircraft)||KarTransport.Is(aircraft.definition)||!Transport.Supported(aircraft.definition)||
                !ReferenceEquals(state,F.Get<PilotBaseState>(pilot,"currentState")))return;
            var assignment=assignments.GetOrCreateValue(aircraft);
            if(Time.time<assignment.NextProbe||!assignment.ReturnAfterWarning&&Time.time<assignment.TryAgain)return;
            // Check a paused task more frequently so a warning between two
            // five-second probes cannot be mistaken for a clear interval.
            assignment.NextProbe=Time.time+(assignment.Paused||assignment.ReturnAfterWarning?.25f:5f);
            // Native SwitchState ignores identical states if the prefix
            // cannot assign an infantry sortie. That preserves stock combat.
            pilot.SwitchState(state);
        }

        // Stock helo combat clamps its desired radar altitude to 1,000 m,
        // even on entering combat several kilometres above a delivery site.
        // Keep native heading, threat response and countermeasures. Limit the
        // height error sent to the rotor controller while carrying a paused
        // parachute mission. Recover sooner if a dive is already in progress.
        internal static float EvasionHeight(float requested,float radar,float vertical)
        {
            if(radar<=350f)return requested;
            float lead=Mathf.Clamp(68f+Mathf.Min(0f,vertical)*3.2f,-60f,68f);
            return Mathf.Max(requested,radar-lead);
        }

        [HarmonyPatch]
        private static class HeloDeliveryAltitude
        {
            private static IEnumerable<System.Reflection.MethodBase> TargetMethods()
            {
                var signature=new[]{typeof(GlobalPosition),typeof(float),typeof(Vector3),typeof(Vector3),typeof(bool)};
                foreach(var type in new[]{typeof(AutopilotHelo),typeof(AutopilotTiltwing)})
                {
                    var aim=AccessTools.DeclaredMethod(type,"AutoAim",signature);
                    if(aim!=null)yield return aim;
                }
            }

            private static void Prefix(Aircraft ___aircraft,ref float __1,bool __4)
            {
                var carrier=___aircraft;
                if(!__4||carrier==null||carrier.radarAlt<=350f||!carrier.IsServer||carrier.Player!=null||
                    carrier.disabled||carrier.rb==null||!assignments.TryGetValue(carrier,out var a)||
                    !a.Paused||a.Plan==null||a.Plan.Method!=Insertion.Parachute||Time.time>=a.PauseUntil)return;
                __1=EvasionHeight(__1,carrier.radarAlt,carrier.rb.velocity.y);
            }
        }

        [HarmonyPatch(typeof(AIHeloCombatState),nameof(AIHeloCombatState.UpdateState))]
        private static class RecheckHelicopter
        {
            private static void Postfix(AIHeloCombatState __instance,Pilot __0) => ProbeStockPilot(__0,__instance);
        }

        [HarmonyPatch(typeof(AIPilotCombatModes),nameof(AIPilotCombatModes.UpdateState))]
        private static class RecheckAirplane
        {
            private static void Postfix(AIPilotCombatModes __instance,Pilot __0) => ProbeStockPilot(__0,__instance);
        }
        private static void ProbeInterruptedCargo(Pilot pilot,PilotBaseState state)
        {
            var aircraft=F.Get<Aircraft>(pilot,"aircraft");
            if(aircraft!=null && assignments.TryGetValue(aircraft,out var a) && a.Paused && a.Plan!=null)
                ProbeStockPilot(pilot,state);
        }

        [HarmonyPatch(typeof(AIHeloTransportState),nameof(AIHeloTransportState.UpdateState))]
        private static class RecheckInterruptedCargo
        {
            private static void Postfix(AIHeloTransportState __instance,Pilot __0) => ProbeInterruptedCargo(__0,__instance);
        }

        [HarmonyPatch(typeof(AIPilotTransportState),nameof(AIPilotTransportState.UpdateState))]
        private static class RecheckInterruptedPlaneCargo
        {
            private static void Postfix(AIPilotTransportState __instance,Pilot __0) => ProbeInterruptedCargo(__0,__instance);
        }

        // Let the stock pilot handle an interruption. Only intact, airborne, pre-release
        // deliveries may resume. Do not mark a paused flight as delivered or discard its goal.
        internal static void EndOrPause(Aircraft carrier, bool takeoff, bool delivered, bool interrupted, ref string reason)
        {
            var assignment = assignments.GetOrCreateValue(carrier);
            if (interrupted && !delivered && !takeoff && assignment.Plan != null &&
                carrier.GetFuelLevel() >= .09f && Transport.Fresh(carrier).Length > 0)
            {
                assignment.Plan.Interruptions++;
                assignment.Plan.WarningAt=Time.time;
                assignment.Paused = true;
                assignment.PauseUntil = Time.time + 90f;
                assignment.ClearSince = -1f;
                assignment.TryAgain = Time.time + 1f;
                assignment.NextProbe = assignment.TryAgain;
                reason = assignment.Plan.Authored ? "warning pause, keeping editor LZ" : "warning pause, keeping AI transport assignment";
                return;
            }
            SortieEnded(carrier,takeoff,delivered);
        }

        private static bool CanApproach(Aircraft carrier)
        {
            var alert = carrier.GetMissileWarningSystem();
            return alert == null || !alert.IsWarning();
        }

        internal static void SortieEnded(Aircraft carrier, bool takeoff,bool delivered)
        {
            var assignment=assignments.GetOrCreateValue(carrier);
            var pilot=assignment.Plan?.Pilot;
            if(!delivered&&pilot!=null&&rescueReservations.TryGetValue(pilot,out var reservation)&&reservation.Aircraft==carrier)
                rescueReservations.Remove(pilot);
            assignment.Plan=null;
            assignment.Paused=false;
            assignment.ClearSince=0f;
            reservedSites.Remove(carrier);
            assignment.TryAgain=Time.time+60f;
            assignment.ReturnAfterTakeoff=takeoff;
            assignment.ReturnAfterWarning=false;
        }
    }
}
