using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.Networking;
using UnityEngine;

namespace NOInfantry.Squads
{
    // KAR implements its player-drivable vehicles as Aircraft. Use its real cargo
    // hardpoints as anchors but keep troop mounts separate from its ammo boxes.
    internal static class KarTransport
    {
        internal const string StopMessage = "Stop the carrier on solid ground before unloading infantry.";
        internal const string GroundOnlyMessage = "KAR APCs and IFVs use their rear access for ground transport.";
        private static readonly HashSet<AircraftDefinition> registered = new HashSet<AircraftDefinition>();
        private static float nextScan;

        internal static bool Is(AircraftDefinition definition) =>
            definition != null && (definition.jsonKey == "kar_afv8" || definition.jsonKey == "kar_tonk3");

        internal static bool Available(AircraftDefinition definition) =>
            definition != null && registered.Contains(definition);

        internal static bool Carries(uint carrierId) =>
            carrierId != 0 && new PersistentID { Id = carrierId }.TryGetUnit(out var unit) &&
            unit is Aircraft aircraft && Is(aircraft.definition);

        private static string TurretSet(AircraftDefinition definition) =>
            definition.jsonKey == "kar_afv8" ? "Main Turret" : "turret mount";

        internal static bool IsRoleSelector(Aircraft aircraft, HardpointSet set) =>
            string.Equals(set?.name, TurretSet(aircraft.definition), StringComparison.OrdinalIgnoreCase);

        internal static int Seats(Aircraft aircraft, WeaponMount turret)
        {
            if (turret == null) return 9;
            string name = aircraft.definition.jsonKey == "kar_afv8" ? "kar_afv8_ifvturret" : "tonk3_IFV_turret";
            return string.Equals(turret.name, name, StringComparison.OrdinalIgnoreCase) ? 6 : 0;
        }

        internal static int Seats(Aircraft aircraft)
        {
            var sets = aircraft.weaponManager.hardpointSets;
            int role = Array.FindIndex(sets, set => IsRoleSelector(aircraft, set));
            if (role < 0) return 0;
            return Seats(aircraft, aircraft.loadout?.WeaponSlots().Count > role ? aircraft.loadout.WeaponSlots()[role] : null);
        }

        internal static bool CanCarry(TeamSpec spec) => !Motorbikes.Is(spec);

        internal static void Tick()
        {
            if (!Catalog.Ready || Encyclopedia.i == null || Time.realtimeSinceStartup < nextScan) return;
            nextScan = Time.realtimeSinceStartup + 2f;
            foreach (var definition in Encyclopedia.i.aircraft)
            {
                if (!Is(definition) || registered.Contains(definition)) continue;
                var aircraft = definition.unitPrefab?.GetComponent<Aircraft>();
                var sets = aircraft?.weaponManager?.hardpointSets;
                if (sets == null || !sets.Any(set => IsRoleSelector(aircraft, set))) continue;
                var cargo = sets.FirstOrDefault(set => string.Equals(set.name, "Cargo 2x", StringComparison.OrdinalIgnoreCase));
                var seed = cargo?.hardpoints?.FirstOrDefault(point => point?.part != null && point.transform != null);
                if (seed == null) continue;
                var options = Catalog.CargoMounts.Where((mount, index) => CanCarry(Catalog.Specs[index])).ToArray();
                if (!CargoConfiguration.Extend(definition, seed, options, 4)) continue;
                registered.Add(definition);
                Plugin.Log.LogInfo(definition.unitName + ": KAR infantry cargo enabled for APC and IFV configurations.");
            }
        }

        // Both models have a closed troop hull and an aft tow point. Use a hidden
        // seat layout and show soldiers only when they reach the rear clearance.
        internal static Cabin.Layout CabinLayout() =>
            new Cabin.Layout { Floor = -.25f, Rear = -2.95f, Front = -.35f, HalfWidth = 1.05f, Pitch = .52f };

        internal static bool Anchors(Aircraft aircraft, out Vector3 inside, out Vector3 outside)
        {
            float rear = aircraft.definition.length * -.5f;
            inside = aircraft.transform.TransformPoint(new Vector3(0f, -.25f, rear + .35f));
            outside = aircraft.transform.TransformPoint(new Vector3(0f, -.25f, rear - .55f));
            return true;
        }

        internal static bool SolidGround(Aircraft aircraft) =>
            Physics.Raycast(aircraft.transform.position + Vector3.up * .25f, Vector3.down, out var hit,
                3f, PhysicsLayers.StaticsMask | PhysicsLayers.ShipsMask, QueryTriggerInteraction.Ignore) &&
            hit.normal.y > .7f && hit.point.y >= Datum.LocalSeaY - .05f;
    }
}
