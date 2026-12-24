using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Game cargo policy only. The existing Grasshopper supply delivery, model,
    // cargo release, and landing/cache mechanics are used unchanged.
    internal static class AICargoDemandRule
    {
        internal const float Radius = 15000f;
        // Match native rearm demand: a registered request with missing ammunition.
        // Unlike the previous separate policy, no independent 50% threshold is imposed.
        internal static bool Eligible(bool requested, bool friendly, bool active, bool ground, float squaredDistance, float missing)
            => requested && friendly && active && ground && squaredDistance >= 0f && squaredDistance <= Radius * Radius && missing > 0f;
    }

    internal static class AICargoLogistics0912
    {
        private sealed class Job
        {
            internal GlobalPosition Origin;
            internal bool HasOrigin;
            internal Unit Recipient;
            internal float NextSearch, NextRelease, WaitingUntil, NextDispatch;
            internal SupplyGlideStore WaitingStore;
            internal bool Routing;
            internal float PreparedAt;
            internal bool HasSupplyProfile;
            internal float NextProfile, SupplyAltitude, SupplySpeed;
        }

        private static readonly ConditionalWeakTable<Aircraft, Job> jobs = new();
        private static readonly List<WeakReference<Aircraft>> dispatch = new();
        private static float nextDispatchTick, nextSupplyProfileBudget;
        private static readonly ConditionalWeakTable<Unit, DeliveryCooldown> cooldowns = new();
        private sealed class DeliveryCooldown { internal float Until; }

        private static bool IsAI(Aircraft a) => a != null && a.Player == null && !a.disabled && a.NetworkHQ != null;
        private static bool Grasshopper(WeaponMount m) => m != null && SupplyGlideStore.IsStore(m.info);
        private static bool ReconCargo(WeaponMount m) => m != null && ReconDroneRack.IsStore(m.info);

        private static GlobalPosition SpawnPoint(Aircraft a, Airbase origin)
            => a.GlobalPosition(); // Hangar selects loadout after the aircraft has spawned.

        private static bool NeedsSupply(Unit unit, FactionHQ faction, GlobalPosition origin)
        {
            var controller = faction?.RearmMissionController;
            if(controller == null || unit == null || unit.disabled || unit.NetworkHQ != faction ||
                !(unit is GroundVehicle) || unit.radarAlt > 10f) return false;
            var delta = unit.GlobalPosition() - origin;
            delta.y = 0f;
            return AICargoDemandRule.Eligible(controller.UnitsNeedingRearm.Contains(unit),
                true, true, true, delta.sqrMagnitude, unit.GetAmmoValue().Missing);
        }

        private static bool ReadyRecipient(Unit unit, FactionHQ faction, GlobalPosition origin, bool includeCooldown)
            => NeedsSupply(unit, faction, origin) &&
                (includeCooldown || !cooldowns.TryGetValue(unit, out var cooldown) || Time.time >= cooldown.Until);

        // Stock LandSupply/TransportLandSupply use this native RearmMissionController
        // method to select the yellow ammo request displayed on the tactical map.
        // Keep the native choice whenever it is inside our previously requested 15 km radius.
        // If that choice is outside the radius or already served by a Grasshopper,
        // select the best remaining *registered native request*, using the same
        // missing-ammunition ordering and reverse list tie-break as the stock method.
        private static Unit FindNeed(FactionHQ faction, GlobalPosition origin, bool includeCooldown)
        {
            var controller = faction?.RearmMissionController;
            if(controller == null) return null;
            if(controller.TryGetUnitNeedingRearm(false, true, out var native) &&
                ReadyRecipient(native, faction, origin, includeCooldown)) return native;
            Unit best = null;
            float bestMissing = 0f;
            var requests = controller.UnitsNeedingRearm;
            for(int i = requests.Count - 1; i >= 0; i--)
            {
                var unit = requests[i];
                if(!ReadyRecipient(unit, faction, origin, includeCooldown)) continue;
                float missing = unit.GetAmmoValue().Missing;
                if(missing > bestMissing) { best = unit; bestMissing = missing; }
            }
            return best;
        }

        // If native AI has already picked a ground ammo pallet, use the same compatible
        // cargo slot for the glider. Never displace mixed passenger/vehicle/naval cargo.
        private static bool NativeGroundSupplyOnly(Loadout.Mount mount)
        {
            var carried = mount.CargoLoad?.CarriedUnits;
            if(carried == null || carried.Count != 1) return false; // Preserve multi-pallet stock capacity.
            foreach(var key in carried)
            {
                if(string.IsNullOrEmpty(key) || !Encyclopedia.Lookup.TryGetValue(key, out var definition) ||
                    definition?.unitPrefab == null || definition.unitPrefab.GetComponent<GroundVehicle>() == null) return false;
                var rearmer = definition.unitPrefab.GetComponentInChildren<Rearmer>(true);
                if(rearmer == null || rearmer.Naval) return false;
            }
            return true;
        }

        internal static bool HasNearbyDemand(Aircraft a)
        {
            if(!IsAI(a)) return false;
            var job = jobs.GetOrCreateValue(a);
            if(!job.HasOrigin){job.Origin=a.GlobalPosition();job.HasOrigin=true;} return Refresh(a,job);
        }

        private static bool TryFit(Aircraft aircraft, Airbase origin, Loadout loadout, WeaponMount option, bool replace, bool onlyNativeGroundSupply = false)
        {
            if(option == null || origin == null) return false;
            var sets = aircraft.weaponManager.hardpointSets;
            var mounts = loadout.WeaponSlots();
            var allowed = new List<WeaponMount>();
            for(int i = 0; i < Math.Min(sets.Length, mounts.Count); i++)
            {
                var set = sets[i]; var old = mounts[i];
                if(set == null || set.weaponOptions == null || !set.weaponOptions.Contains(option) ||
                    (!onlyNativeGroundSupply && (!replace && old != null || replace && (old == null || Grasshopper(old) ||
                    ReconCargo(old) || Catalog.InfantryMount(old) || old.Cargo || old.Troops))) ||
                    (onlyNativeGroundSupply && !NativeGroundSupplyOnly(loadout.mounts[i]))) continue;
                var previous = loadout.mounts[i];
                mounts[i] = null;
                try
                {
                    if(!WeaponChecker.MountAllowedConflict(set, loadout)) continue;
                    allowed.Clear();
                    WeaponChecker.GetAvailableWeaponsNonAlloc(null, set, origin, aircraft.NetworkHQ, false, allowed);
                    if(!allowed.Contains(option)) continue;
                    float cost = WeaponChecker.GetMountCost(option, set);
                    for(int j = 0; j < Math.Min(sets.Length, mounts.Count); j++)
                        if(mounts[j] != null) cost += WeaponChecker.GetMountCost(mounts[j], sets[j]);
                    if(cost > aircraft.NetworkHQ.factionFunds) continue;
                    mounts[i] = option;
                    return true;
                }
                finally
                {
                    if(mounts[i] != option) loadout.mounts[i] = previous;
                }
            }
            return false;
        }

        private static bool HasSupplyMount(System.Collections.Generic.IEnumerable<WeaponMount> mounts){foreach(var m in mounts)if(Grasshopper(m))return true;return false;}
        internal static void Prepare(Aircraft a, Airbase airbase, Loadout loadout)
        {
            // Native AI loadout generation must exclude all recon cargo, even when automatic infantry loading is disabled.
            // Explicit player loadouts do not pass through this filter.
            if(a == null || a.Player != null || loadout == null) return;
            var mounts = loadout.WeaponSlots();
            for(int i = 0; i < mounts.Count; i++) if(ReconCargo(mounts[i])) mounts[i] = null;
            if(!IsAI(a) || !Plugin.AllowAIInfantryLoadouts.Value ||
                !AIAircraftPolicy.AllowsRelease(a) || a.weaponManager == null) return;
            bool hasSlot=false; foreach(var set in a.weaponManager.hardpointSets) if(set?.weaponOptions!=null) foreach(var opt in set.weaponOptions) if(Grasshopper(opt)) hasSlot=true; if(!hasSlot)return;
            var origin = airbase ?? a.NetworkHQ.GetNearestAirbase(a.transform.position, float.MaxValue, default(RunwayQuery));
            if(origin != null && origin.CurrentHQ != a.NetworkHQ) origin = null;
            var job = jobs.GetOrCreateValue(a);
            job.Origin = SpawnPoint(a, origin); job.HasOrigin = true;
            job.Recipient = FindNeed(a.NetworkHQ, job.Origin, false);
            job.PreparedAt = Time.time; job.NextSearch = Time.time + 2f; job.NextRelease = job.WaitingUntil = job.NextDispatch = 0f; job.WaitingStore = null; job.Routing = false;
            job.NextProfile = 0f; job.HasSupplyProfile = false;
            if(job.Recipient == null)
            {
                for(int i = 0; i < mounts.Count; i++)
                    if(Grasshopper(mounts[i])) mounts[i] = null;
            }
            else if(!HasSupplyMount(mounts))
            {
                // Use a compatible slot, leave native vehicle/passenger cargo intact.
                if(!TryFit(a, origin, loadout, SupplyGlideStore.Mount, true, true) &&
                   !TryFit(a, origin, loadout, SupplyGlideStore.Mount, false) &&
                   !TryFit(a, origin, loadout, SupplyGlideStore.PylonMount, false))
                    TryFit(a, origin, loadout, SupplyGlideStore.PylonMount, true);
            }

            bool listed=false; foreach(var w in dispatch)if(w.TryGetTarget(out var existing)&&existing==a)listed=true; if(HasSupplyMount(mounts)&&!listed)
                dispatch.Add(new WeakReference<Aircraft>(a));
        }

        private static WeaponStation LoadedSupply(Aircraft a)
            => a?.weaponStations?.FirstOrDefault(s => s != null && SupplyGlideStore.IsStore(s.WeaponInfo) &&
                s.Weapons.Any(w => w is SupplyGlideStore store && store.GetAmmoTotal() > 0 && store.IsAttached()));

        private static bool Active(Aircraft a)
            => IsAI(a) && a.IsServer && AIAircraftPolicy.AllowsRelease(a) && Plugin.AllowAIInfantryLoadouts.Value &&
                LoadedSupply(a) != null;

        private static Job GetJob(Aircraft a)
        {
            var j = jobs.GetOrCreateValue(a);
            if(!j.HasOrigin) { j.Origin = a.GlobalPosition(); j.HasOrigin = true; }
            return j;
        }

        private static bool Refresh(Aircraft a, Job j)
        {
            if(Time.time >= j.NextSearch)
            {
                j.NextSearch = Time.time + 2f;
                if(!NeedsSupply(j.Recipient, a.NetworkHQ, j.Origin) ||
                   (cooldowns.TryGetValue(j.Recipient, out var c) && Time.time < c.Until))
                {
                    var previous = j.Recipient;
                    j.Recipient = FindNeed(a.NetworkHQ, j.Origin, false);
                    if(previous != j.Recipient) { j.HasSupplyProfile = false; j.NextProfile = 0f; }
                }
            }
            return j.Recipient != null && !j.Recipient.disabled;
        }

        // Stock aircraft create these native transport states lazily only for recognized cargo.
        // Existing custom supply cargo is not recognized at that decision, so initialize the
        // same native carrier transport state when dispatching a Grasshopper delivery.
        private static PilotBaseState SupplyTransportState(Pilot pilot, Aircraft a)
        {
            if(AIAircraftPolicy.FixedWing(a))
            {
                var state = F.Get<AIPilotTransportState>(pilot,"AITransportState");
                if(state == null){state = new AIPilotTransportState(a);F.Set(pilot,"AITransportState",state);}
                return state;
            }
            var helo = F.Get<AIHeloTransportState>(pilot,"AIHeloTransportState");
            if(helo == null){helo = new AIHeloTransportState(a);F.Set(pilot,"AIHeloTransportState",helo);}
            return helo;
        }
        [HarmonyPatch(typeof(Pilot), nameof(Pilot.SwitchState))]
        private static class SupplyTransition
        {
            [HarmonyPriority(Priority.Last)]
            private static void Prefix(Pilot __instance, ref PilotBaseState __0)
            {
                var a = F.Get<Aircraft>(__instance, "aircraft");
                if(!Active(a) || a.IsLanded() || a.radarAlt < 25f || a.GetMissileWarningSystem()?.IsWarning() == true ||
                   !(__0 is AIHeloCombatState || __0 is AIPilotCombatModes ||
                     __0 is AIHeloTransportState || __0 is AIPilotTransportState)) return;
                var job = GetJob(a);
                if(!Refresh(a, job)) return;
                var next = SupplyTransportState(__instance,a);
                if(next != null) __0 = next;
            }
        }

        private static bool SelectMission(PilotBaseState state)
        {
            var a = F.Get<Aircraft>(state, "aircraft");
            if(!Active(a)) return true;
            var job = GetJob(a);
            if(!Refresh(a, job)) return true;
            F.Set(state, "cargoWeaponStation", LoadedSupply(a));
            var mode = AccessTools.Field(state.GetType(), "transportMode");
            if(mode == null) return true;
            mode.SetValue(state, Enum.Parse(mode.FieldType, state is AIHeloTransportState ? "LandSupply" : "AirdropCargo"));
            F.Set(state, "stateDisplayName", "Delivering Grasshopper supplies");
            job.Routing = true;
            Navigate(state, a, job);
            return false;
        }

        private static void Return(PilotBaseState state, Aircraft a, Job job)
        {
            job.Routing = false;
            var pilot = F.Get<Pilot>(state, "pilot");
            if(pilot == null) return;
            var home = AIAircraftPolicy.FixedWing(a) ?
                (PilotBaseState)F.Get<AIPilotLandingState>(pilot, "AILandingState") :
                F.Get<AIHeloLandingState>(pilot, "AIHeloLandingState");
            if(home != null) pilot.SwitchState(home);
        }

        private static void Navigate(PilotBaseState state, Aircraft a, Job job)
        {
            if(job.Recipient == null) return;
            var point = job.Recipient.GlobalPosition();
            var delta = point - a.GlobalPosition(); delta.y = 0f;
            F.Set(state, "destination", point);
            F.Set(state, "transportPosition", point);
            // Query only the existing fictional supply-glider simulation. A profile
            // is advisory: the real cargo exit and release plan are still checked.
            if(job.WaitingStore == null && Time.time >= job.NextProfile &&
                (Time.time >= nextSupplyProfileBudget || Time.time < nextSupplyProfileBudget - 1f))
            {
                nextSupplyProfileBudget = Time.time + .25f; // Stagger expensive game previews across AI carriers.
                job.NextProfile = Time.time + 5f;
                job.HasSupplyProfile = SupplyGlideDelivery.TryAIApproachProfile(
                    a, point, AIAircraftPolicy.FixedWing(a), out job.SupplyAltitude, out job.SupplySpeed);
            }
            if(job.HasSupplyProfile) F.Set(state, "targetAlt", job.SupplyAltitude);
            else
            {
                float nativeAltitude = F.Get<float>(state, "targetAlt");
                if(float.IsNaN(nativeAltitude) || float.IsInfinity(nativeAltitude) || nativeAltitude < 45f)
                    F.Set(state, "targetAlt", Mathf.Max(a.radarAlt, 60f));
            }
            if(state is AIHeloTransportState)
                F.Set(state, "targetDist", delta.magnitude);
            else
            {
                var controls = F.Get<ControlInputs>(state, "controlInputs");
                if(controls != null)
                {
                    // Match native cargo cruise control, not the supply glider's flight.
                    float cruise = job.HasSupplyProfile ? job.SupplySpeed :
                        Mathf.Clamp(a.GetAircraftParameters().takeoffSpeed * 1.5f, 65f, 115f);
                    controls.throttle = Mathf.Clamp01(.5f - (a.speed - cruise) * .1f);
                    controls.customAxis1 = 1f;
                }
            }
        }

        private static bool RunMission(PilotBaseState state)
        {
            var a = F.Get<Aircraft>(state, "aircraft");
            if(!IsAI(a) || !a.IsServer || !jobs.TryGetValue(a, out var job) || !job.Routing) return true;
            if(job.WaitingStore != null)
            {
                if(job.WaitingStore.GetAmmoTotal() == 0)
                {
                    if(job.Recipient != null) cooldowns.GetOrCreateValue(job.Recipient).Until = Time.time + 90f;
                    job.WaitingStore = null; job.Recipient = null; job.NextSearch = 0f;
                    job.HasSupplyProfile = false; job.NextProfile = 0f;
                }
                else if(Time.time < job.WaitingUntil)
                {
                    Navigate(state, a, job);
                    return false;
                }
                else job.WaitingStore = null;
            }
            var station = LoadedSupply(a);
            if(!Active(a) || station == null || !Refresh(a, job))
            {
                Return(state, a, job);
                return false;
            }
            Navigate(state, a, job);
            if(Time.time < job.NextRelease || a.IsLanded() || a.radarAlt < 45f) return false;
            // Do not impose a separate distance cap: the real supply release
            // planner is authoritative at the current altitude and velocity.
            job.NextRelease = Time.time + 2f;
            SupplyGlideStore store=null; foreach(var w in station.Weapons) if(w is SupplyGlideStore candidate && candidate.GetAmmoTotal()>0 && candidate.IsAttached()){store=candidate;break;}
            if(store == null) return false;
            SupplyGlideStore.QueueLaunch(a, station.Number, job.Recipient.GlobalPosition(), out bool queued, true);
            if(queued) { job.WaitingStore = store; job.WaitingUntil = Time.time + 18f; }
            return false;
        }

        [HarmonyPatch(typeof(AIHeloTransportState), "ChooseMission")]
        private static class HeloSelect { private static bool Prefix(AIHeloTransportState __instance) => SelectMission(__instance); }
        [HarmonyPatch(typeof(AIPilotTransportState), "ChooseMission")]
        private static class PlaneSelect { private static bool Prefix(AIPilotTransportState __instance) => SelectMission(__instance); }
        [HarmonyPatch(typeof(AIHeloTransportState), "TransportLandSupply")]
        private static class HeloRun { private static bool Prefix(AIHeloTransportState __instance) => RunMission(__instance); }
        [HarmonyPatch(typeof(AIPilotTransportState), "AirdropCargo")]
        private static class PlaneRun { private static bool Prefix(AIPilotTransportState __instance) => RunMission(__instance); }
        // Catch takeoff-to-cruise transitions on a bounded list of provisioned supply aircraft.
        // Do not add a per-frame callback to every pilot in a large mission.
        internal static void Tick()
        {
            if(Time.time < nextDispatchTick && Time.time > nextDispatchTick - 5f) return;
            nextDispatchTick = Time.time + 2f;
            for(int i = dispatch.Count-1; i >= 0; i--)
            {
                if(!dispatch[i].TryGetTarget(out var a) || a == null || a.disabled || !jobs.TryGetValue(a,out var job))
                { dispatch.RemoveAt(i); continue; }
                if(LoadedSupply(a) == null)
                {
                    if(Time.time - job.PreparedAt > 45f) dispatch.RemoveAt(i);
                    continue;
                }
                if(!Active(a) || a.IsLanded() || a.radarAlt < 25f || a.GetMissileWarningSystem()?.IsWarning() == true || !Refresh(a,job)) continue;
                if(a.pilots == null) continue;
                foreach(var pilot in a.pilots)
                {
                    if(pilot == null) continue;
                    var state = F.Get<PilotBaseState>(pilot, "currentState");
                    if(!(state is AIHeloCombatState || state is AIPilotCombatModes)) continue;
                    var next = SupplyTransportState(pilot,a);
                    if(next != null) pilot.SwitchState(next);
                    break;
                }
            }
        }
    }
}