using System;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class ModCompatibility
    {
        private static Func<Unit, bool> controlled;
        private static PropertyInfo state;
        private static Encyclopedia pending;
        private static float started;
        private static int previousCount;

        internal static void Install(Harmony patches)
        {
            if (Chainloader.PluginInfos.TryGetValue("com.nikkorap.blueprinter", out var bp) && bp.Instance != null)
                state = bp.Instance.GetType().Assembly.GetType("Blueprinter.Api")?.GetProperty("CurrentState");

            if (!Chainloader.PluginInfos.TryGetValue("PlayableVehicles", out var pv) || pv.Instance == null) return;
            var asm = pv.Instance.GetType().Assembly;
            Hook(patches, asm, "VehicleCatalog", "Process", nameof(Process), typeof(VehicleDefinition));
            Hook(patches, asm, "VehicleShop", "TryGet", nameof(Shop), typeof(int), typeof(VehicleDefinition).MakeByRefType());
            Hook(patches, asm, "VehicleSession", "AsVehicle", nameof(Select), typeof(Unit));
            Hook(patches, asm, "VehicleAccess", "CanDrive", nameof(Drive), typeof(NuclearOption.Networking.Player), typeof(GroundVehicle), typeof(bool));
            var check = asm.GetType("PlayableVehicles.ControlRegistry")?.GetMethod("IsControlled", new[]{typeof(Unit)});
            if (check != null && check.IsStatic && check.ReturnType == typeof(bool))
                controlled = (Func<Unit, bool>)check.CreateDelegate(typeof(Func<Unit, bool>));
            PassengerDeployCompatibility.Install(patches,asm);
            Plugin.Log.LogInfo("Playable Vehicles integration active.");
        }

        private static void Hook(Harmony patches, Assembly asm, string type, string method, string prefix, params Type[] args)
        {
            try
            {
                var owner = asm.GetType("PlayableVehicles." + type);
                var target = owner == null ? null : AccessTools.Method(owner, method, args);
                if (target == null) { Plugin.Log.LogWarning("Optional hook unavailable: " + type + "." + method); return; }
                patches.Patch(target, prefix: new HarmonyMethod(typeof(ModCompatibility), prefix));
            }
            catch (Exception ex) { Plugin.Log.LogWarning("Playable Vehicles hook failed for " + type + "." + method + ": " + ex.Message); }
        }

        internal static bool PlayerDriving(GroundVehicle vehicle) => controlled != null && controlled(vehicle);

        // These use native vehicle templates for simulation and cannot be purchased or driven.
        private static bool InfantryOwned(UnitDefinition definition)
        {
            if (definition == null) return false;
            if (Catalog.Is(definition) || definition == FieldEmplacements.Definition) return true;
            foreach (var item in FieldStructures.Definitions) if (definition == item) return true;
            if (FieldVariants.Extension && definition == FieldVariants.Extension) return true;
            foreach (var item in FieldVariants.Definitions) if (definition == item) return true;
            return false;
        }

        static bool Process(VehicleDefinition __0) => !InfantryOwned(__0);

        // Keep the original indices. Both purchase paths consume the out parameter even on failure.
        static bool Shop(int __0, ref VehicleDefinition __1)
        {
            var list = Encyclopedia.i?.vehicles;
            if (list == null || __0 < 0 || __0 >= list.Count || !InfantryOwned(list[__0])) return true;
            __1 = null;
            return false;
        }
        static bool Select(Unit __0) => !(__0 is GroundVehicle vehicle) || vehicle == null || !InfantryOwned(vehicle.definition);
        static bool Drive(GroundVehicle __1) => Select(__1);

        internal static void CatalogueLoaded(Encyclopedia catalogue)
        {
            if (state == null || !Catalog.Ready || state.GetValue(null)?.ToString()=="Failed") return;
            if (pending == null)
            {
                started = Time.realtimeSinceStartup;
                Plugin.Log.LogInfo("Waiting for Blueprinter and late catalogue entries.");
            }
            pending = catalogue;
            previousCount = -1;
            Catalog.Ready = false;
        }

        static bool Indexed(Encyclopedia e, INetworkDefinition item)
        {
            int i = item.LookupIndex ?? -1;
            return i >= 0 && i < e.IndexLookup.Count && ReferenceEquals(e.IndexLookup[i],item);
        }

        static bool Complete(Encyclopedia e)
        {
            if (e.IndexLookup == null || Encyclopedia.Lookup == null || Encyclopedia.WeaponLookup == null) return false;
            foreach (var ship in e.ships)
                if (ship != null && !string.IsNullOrEmpty(ship.jsonKey) &&
                    (!Indexed(e,ship) || !Encyclopedia.Lookup.TryGetValue(ship.jsonKey,out var def) || def != ship)) return false;
            foreach (var mount in e.weaponMounts)
                if (mount != null && !string.IsNullOrEmpty(mount.jsonKey) &&
                    (!Indexed(e,mount) || !Encyclopedia.WeaponLookup.TryGetValue(mount.jsonKey,out var entry) || entry != mount)) return false;
            return true;
        }

        internal static void Tick()
        {
            if (pending == null) return;
            var phase = state.GetValue(null)?.ToString();
            bool fallback = phase == "Failed" || Time.realtimeSinceStartup-started > 60f;
            if (!fallback)
            {
                if (phase != "Ready" || !Complete(pending)) { previousCount = -1; return; }
                int count = pending.IndexLookup.Count;
                if (previousCount != count) { previousCount = count; return; }
            }
            Release(fallback);
        }

        private static void Release(bool fallback)
        {
            pending = null;
            if (fallback) Plugin.Log.LogWarning("Pack registration incomplete. Checking infantry independently.");
            var list = Catalog.Definitions;
            if (list == null || list.Count == 0 || Encyclopedia.Lookup == null) return;
            foreach (VehicleDefinition team in list)
                if (team == null || !Encyclopedia.Lookup.TryGetValue(team.jsonKey,out var item) || item != team)
                { Plugin.Log.LogWarning("Infantry registration incomplete."); return; }
            Catalog.Ready = true;
            Plugin.Log.LogInfo("Infantry catalogue ready with "+list.Count+" squads.");
        }
    }
}
