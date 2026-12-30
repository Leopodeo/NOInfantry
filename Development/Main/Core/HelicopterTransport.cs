using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Optional airframes can appear on either side of Encyclopedia.AfterLoad.
    // Register by prefab identity and never append infantry to a native weapon set.
    internal static class HelicopterTransport
    {
        internal static bool Behemoth(AircraftDefinition d) => d != null && d.jsonKey == "Behemoth_BigVepr";
        internal static bool Super(AircraftDefinition d) => d != null && d.jsonKey == "SolFaith_TankHelo1";
        internal static bool RampOnly(AircraftDefinition d) =>
            Behemoth(d) || (d != null && d.jsonKey == "HeavyLiftTandem1");

        // Match the native passenger banks. The Imp retains the Ibis cabin and
        // the two 62s retain the Tarantula's split hold and side hatches.
        internal static int Seats(AircraftDefinition d)
        {
            switch (d?.jsonKey)
            {
                case "SolFaith_TankHelo1": return 8;
                case "Behemoth_BigVepr": return 32;
                case "HeavyLiftTandem1": return 40;
                case "AL62": case "VL62": return CargoSlotLayout.TarantulaMaximum;
                case "AH90": return CargoSlotLayout.IbisMaximum;
                default: return 0;
            }
        }

        // Coordinates measured in the installed blueprints, relative to the root.
        // Leave the Super Ibis forward missile launcher and Behemoth ramp clear.
        internal static Cabin.Layout Layout(AircraftDefinition d)
        {
            if (Super(d)) return new Cabin.Layout { Floor=-2.005f, HalfWidth=.96f, Rear=-3.33f, Front=-1.05f, Pitch=.64f };
            if (Behemoth(d)) return new Cabin.Layout { Floor=-.54f, HalfWidth=1.75f, Rear=-6.93f, Front=3.98f, Pitch=.70f };
            return null;
        }

        static readonly HashSet<AircraftDefinition> registered = new HashSet<AircraftDefinition>();
        static readonly HashSet<AircraftDefinition> warned = new HashSet<AircraftDefinition>();
        static float next;
        internal static bool Available(AircraftDefinition d) => d != null && registered.Contains(d);
        internal static void Tick()
        {
            if (!Catalog.Ready || Time.realtimeSinceStartup < next || Encyclopedia.i == null) return;
            next = Time.realtimeSinceStartup + 1.5f;
            foreach (var d in Encyclopedia.i.aircraft)
            {
                if (d == null || Seats(d) == 0 || registered.Contains(d)) continue;
                try
                {
                    if (Register(d)) registered.Add(d);
                }
                catch (Exception ex)
                {
                    if (warned.Add(d)) Plugin.Log.LogWarning("Optional transport " + d.jsonKey + ": " + ex.Message);
                }
            }
        }

        static bool Register(AircraftDefinition d)
        {
            var a = d.unitPrefab?.GetComponent<Aircraft>();
            var sets = a?.weaponManager?.hardpointSets;
            if (sets == null) return false;
            string bay = Super(d) ? "Infantry Bay" : d.jsonKey == "AH90" ? "Cargo Bay (Rear)" : "Cargo Bay";
            var set = sets.FirstOrDefault(s => s?.name == bay);
            if (set?.weaponOptions == null || !set.weaponOptions.Any(w => w != null && (w.Troops || w.Cargo))) return false;
            var seed = set.hardpoints?.FirstOrDefault(h => h?.part != null && h.transform != null);
            if (seed == null || !Dismount.TryAnchors(a, out _, out _) || Dismount.RampDoors(a).Length == 0 ||
                !Cabin.TryLayout(a, out var layout)) return false;
            int capacity = Math.Min(Seats(d), layout.PackedSeats);
            var options = Catalog.InfantryMounts.Where(m => {
                var team = m?.prefab?.GetComponent<MountedUnit>()?.definition?.unitPrefab?.GetComponent<Squad>();
                return team != null && Allows(d, team.Spec) && Motorbikes.Spaces(team.Spec) <= capacity;
            }).ToArray();
            if (options.Length == 0 || !CargoConfiguration.Extend(d, seed, options, 4)) return false;
            Plugin.Log.LogInfo(d.unitName + ": infantry ready, " + CargoConfiguration.Limit(a) +
                " seats, " + (RampOnly(d) ? "rear ramp." : "ramp and side doors."));
            return true;
        }

        internal static bool Allows(AircraftDefinition d, TeamSpec spec) =>
            Seats(d) == 0 || (Motorbikes.Is(spec) ? Super(d) && Motorbikes.Spaces(spec) <= Seats(d) : spec.Members.Length <= Seats(d));
    }
}
