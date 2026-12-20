using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NuclearOption.MissionEditorScripts;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOInfantry.Squads
{
    internal static class GroundTransportEditor
    {
        private const string ManifestKey = "noInfantryGroundTransport";
        private const string Infantry = "STANDARD_SQUAD";
        private const string Rifle = "RIFLE_SQUAD";
        private const string Empty = "NONE";
        internal const string MechanizedSquad = "MECH_SQUAD";
        internal const string MechanizedTeam = "MECH_TEAM";

        private sealed class Manifest { internal string SquadKey; }
        private static readonly ConditionalWeakTable<SavedVehicle, Manifest> manifests = new ConditionalWeakTable<SavedVehicle, Manifest>();
        private static readonly Queue<GroundVehicle> pendingSpawns = new Queue<GroundVehicle>();
        private static readonly Dictionary<GroundVehicle, string> spawnTypes = new Dictionary<GroundVehicle, string>();
        private static Button choice;
        private static TMP_Text label;
        private static SavedVehicle selected;

        internal static string StartingSquad(SavedVehicle vehicle) =>
            vehicle != null && manifests.TryGetValue(vehicle, out var manifest) ? manifest.SquadKey : null;

        internal static bool Mechanized(TeamSpec spec) => spec.Key == MechanizedSquad || spec.Key == MechanizedTeam;

        private static string DefaultSquad(int seats) => seats >= 9 ? MechanizedSquad : seats >= 6 ? MechanizedTeam : null;

        internal static bool SetStartingSquad(SavedVehicle vehicle, string squad)
        {
            if (vehicle == null) return false;
            if (squad == null)
            {
                manifests.Remove(vehicle);
                return true;
            }
            var definition = vehicle.Unit != null ? vehicle.Unit.definition :
                Encyclopedia.i?.vehicles.FirstOrDefault(v => v.jsonKey == vehicle.type);
            int seats = GroundTransport.Capacity(definition);
            if (seats == 0) return false;
            if (squad != Empty)
            {
                if (squad != Rifle && squad != Infantry && squad != MechanizedSquad && squad != MechanizedTeam) return false;
                var spec = Array.Find(Catalog.Specs, s => s.Key == squad);
                if (spec == null || spec.Members.Length > seats) return false;
            }
            manifests.GetOrCreateValue(vehicle).SquadKey = squad;
            return true;
        }

        internal static void Tick()
        {
            if (pendingSpawns.Count == 0 || !Catalog.Ready || Spawner.i == null) return;
            // Keep mission-start batches from instantiating every passenger on the same frame.
            for (int i = 0; i < 8 && pendingSpawns.Count > 0; i++)
            {
                var carrier = pendingSpawns.Dequeue();
                string key = spawnTypes[carrier];
                spawnTypes.Remove(carrier);
                if (carrier == null || !carrier.IsServer || carrier.disabled || !(carrier.HQ.Value is FactionHQ faction) ||
                    key == Empty || GroundTransport.Passenger(carrier) != null) continue;
                int index = Array.FindIndex(Catalog.Specs, s => s.Key == key);
                if (index < 0 || Catalog.Specs[index].Members.Length > GroundTransport.Capacity(carrier.definition)) continue;
                var unit = Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,
                    carrier.transform.position.ToGlobalPosition(), carrier.transform.rotation, Vector3.zero,
                    faction, $"Embarked infantry {carrier.persistentID.Id}", 1f, false, null);
                if (unit == null) continue;
                var squad = unit.GetComponent<Squad>();
                squad.Initialize();
                if (!GroundTransport.Load(carrier, squad, startingEmbarked: true))
                    Spawner.i.ServerObjectManager.Destroy(unit.gameObject);
            }
        }

        [HarmonyPatch(typeof(Spawner), nameof(Spawner.SpawnVehicle))]
        private static class QueueDefaultPassengers
        {
            private static void Postfix(GroundVehicle __result)
            {
                if (__result == null || !__result.IsServer || GameManager.gameState == GameState.Editor) return;
                string key = DefaultSquad(GroundTransport.Capacity(__result.definition));
                if (key == null || spawnTypes.ContainsKey(__result)) return;
                spawnTypes.Add(__result, key);
                pendingSpawns.Enqueue(__result);
            }
        }

        [HarmonyPatch(typeof(Spawner), "TrySpawnVehicle")]
        private static class OverrideStartingPassengers
        {
            private static void Postfix(SavedVehicle __0, ref GroundVehicle __1, bool __result)
            {
                if (__result && __1 != null && spawnTypes.ContainsKey(__1) && StartingSquad(__0) is string key)
                    spawnTypes[__1] = key;
            }
        }

        internal static string WriteManifest(Mission mission, string json, bool indented)
        {
            if (mission == null || json == null) return json;
            var values = new JObject();
            foreach (var vehicle in Vehicles(mission))
            {
                var type = StartingSquad(vehicle);
                if (type != null && !string.IsNullOrEmpty(vehicle.UniqueName)) values[vehicle.UniqueName] = type;
            }
            if (!values.HasValues) return json;
            var root = JObject.Parse(json);
            root[ManifestKey] = values;
            return root.ToString(indented ? Formatting.Indented : Formatting.None);
        }

        internal static void ReadManifest(Mission mission, string json)
        {
            if (mission == null || string.IsNullOrEmpty(json) ||
                json.IndexOf(ManifestKey, StringComparison.Ordinal) < 0) return;
            try
            {
                if (!(JObject.Parse(json)[ManifestKey] is JObject entries)) return;
                foreach (var vehicle in Vehicles(mission))
                    if (entries.TryGetValue(vehicle.UniqueName, StringComparison.Ordinal, out var token) && token.Type == JTokenType.String)
                        SetStartingSquad(vehicle, token.Value<string>());
            }
            catch (JsonException ex) { Plugin.Log.LogWarning("Optional ground transport manifest ignored. " + ex.Message); }
        }

        private static IEnumerable<SavedVehicle> Vehicles(Mission mission)
        {
            var units = new List<SavedUnit>();
            MissionManager.GetAllSavedUnitsNonAlloc(mission, units, true);
            return units.OfType<SavedVehicle>().Distinct();
        }

        [HarmonyPatch(typeof(NewtonsoftHelper), "ToJson")]
        private static class WriteMission
        {
            private static void Postfix(object __0, bool __1, ref string __result)
            {
                if (__0 is Mission mission) __result = WriteManifest(mission, __result, __1);
            }
        }

        [HarmonyPatch(typeof(MissionSaveLoad), "TryReadJson")]
        private static class ReadMission
        {
            private static void Postfix(string __1, ref Mission __2, bool __result)
            {
                if (__result) ReadManifest(__2, __1);
            }
        }

        [HarmonyPatch(typeof(VehicleOptions), "OnTargetsChanged")]
        private static class UpdateInspector
        {
            private static void Postfix(VehicleOptions __instance)
            {
                if (GameManager.gameState != GameState.Editor || UnitSelection.i == null) return;
                var vehicles = UnitSelection.i.GetSelectedSavedUnits()?.Take(2).ToArray();
                selected = vehicles?.Length == 1 ? vehicles[0] as SavedVehicle : null;
                if (GroundTransport.Capacity(selected?.Unit?.definition) == 0)
                {
                    if (choice != null) choice.gameObject.SetActive(false);
                    return;
                }
                if (choice != null && !choice.transform.IsChildOf(__instance.transform))
                {
                    UnityEngine.Object.Destroy(choice.gameObject);
                    choice = null;
                }
                if (choice == null && !CreateButton(__instance)) return;
                RefreshLabel();
                choice.gameObject.SetActive(true);
            }
        }

        private static bool CreateButton(VehicleOptions options)
        {
            var slider = F.Get<Slider>(options,"skillSlider");
            var panel = options.GetComponentInParent<UnitPanel>();
            var button = panel == null ? null : F.Get<Button>(panel,"inventoryButton");
            var text = button?.GetComponentInChildren<TMP_Text>(true);
            if (slider == null || text == null) return false;
            Transform row = slider.transform;
            while (row.parent != null && row.parent.IsChildOf(options.transform) &&
                row.parent.GetComponent<VerticalLayoutGroup>() == null) row = row.parent;
            var host = row.parent;
            if (host == null || host.GetComponent<VerticalLayoutGroup>() == null) return false;
            var factory = new NativeCargoView { template = button, textTemplate = text };
            choice = factory.Button(host, "Starting infantry", Cycle);
            choice.transform.SetSiblingIndex(row.GetSiblingIndex()+1);
            var layout = choice.GetComponent<LayoutElement>() ?? choice.gameObject.AddComponent<LayoutElement>();
            layout.minHeight=32f;layout.preferredHeight=36f;
            label = choice.GetComponentInChildren<TMP_Text>(true);
            label.fontSize=17f;
            LayoutRebuilder.MarkLayoutForRebuild((RectTransform)host);
            return true;
        }

        private static void Cycle()
        {
            if (selected == null) return;
            string current = StartingSquad(selected);
            bool standard = GroundTransport.Capacity(selected.Unit?.definition) >= 8;
            string next = current == null || current == MechanizedSquad || current == MechanizedTeam
                ? (standard ? Infantry : Rifle) : current == Infantry ? Rifle : current == Rifle ? Empty : null;
            SetStartingSquad(selected, next);
            RefreshLabel();
        }

        private static void RefreshLabel()
        {
            string key = StartingSquad(selected) ?? DefaultSquad(GroundTransport.Capacity(selected?.Unit?.definition));
            label.text = key == MechanizedSquad ? "STARTING INFANTRY  ·  MECHANIZED (9)" :
                key == MechanizedTeam ? "STARTING INFANTRY  ·  MECHANIZED (6)" :
                key == Infantry ? "STARTING INFANTRY  ·  8-MAN SQUAD" :
                key == Rifle ? "STARTING INFANTRY  ·  6-MAN RIFLE SQUAD" : "STARTING INFANTRY  ·  NONE";
        }
    }
}
