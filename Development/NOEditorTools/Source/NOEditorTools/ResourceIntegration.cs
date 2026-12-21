using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using Newtonsoft.Json.Serialization;
using NuclearOption.MissionEditorScripts;
using NuclearOption.MissionEditorScripts.MultiSelect;
using NuclearOption.Networking;
using NuclearOption.SavedMission;

namespace NOEditorTools;

internal static class ResourceIntegration
{
	private sealed class Applied
	{
		internal bool Done;

		internal uint NetId;
	}

	private static ConditionalWeakTable<Unit, Applied> applied = new ConditionalWeakTable<Unit, Applied>();

	internal static void Install(Harmony harmony)
	{
		harmony.Patch(AccessTools.Method(typeof(Gun), "Awake"), null, new HarmonyMethod(typeof(ResourceAdapter), "GunAwoke"));
		harmony.Patch(AccessTools.Method(typeof(Gun), "LoadAmmunition"), null, new HarmonyMethod(typeof(ResourceAdapter), "GunLoadoutChanged"));
		Type nestedType = typeof(NewtonsoftHelper).GetNestedType("FieldsOnlyContractResolver", BindingFlags.Public | BindingFlags.NonPublic);
		Patch(harmony, AccessTools.Method(nestedType, "CreateProperties"), null, "Properties");
		foreach (Type item in from t in typeof(SavedUnit).Assembly.GetTypes()
			where !t.IsAbstract && typeof(SavedUnit).IsAssignableFrom(t)
			select t)
		{
			if (NewtonsoftHelper.Default.ContractResolver.ResolveContract(item) is JsonObjectContract jsonObjectContract)
			{
				UnitResourceData.Extend(item, jsonObjectContract.Properties);
			}
		}
		Patch(harmony, AccessTools.Method(typeof(UnitPanel), "OnTargetsChanged"), null, "Editor");
		Patch(harmony, AccessTools.Method(typeof(UnitCopyPaste), "CopyPaste"), null, "Copy");
		Patch(harmony, AccessTools.Method(typeof(Unit), "LinkSavedUnit"), null, "Linked");
		Patch(harmony, AccessTools.Method(typeof(Unit), "InitializeUnit"), null, "Initialized");
		Patch(harmony, AccessTools.Method(typeof(MissionRunner), "OnMissionStart"), "Begin", null);
		Patch(harmony, AccessTools.Method(typeof(MissionManager), "UnloadMission"), "Reset", null);
		string[] array = new string[2] { "OnServerStarted", "ClientStarted" };
		foreach (string name in array)
		{
			Patch(harmony, AccessTools.Method(typeof(NetworkManagerNuclearOption), name), null, "Bind");
		}
		ResourceNetwork.RegisterCodecs();
		ResourceNetwork.Bind();
	}

	private static void Patch(Harmony harmony, MethodBase method, string prefix, string postfix)
	{
		if (method == null)
		{
			throw new MissingMethodException("Resource integration hook is unavailable.");
		}
		HarmonyMethod harmonyMethod = ((prefix == null) ? null : new HarmonyMethod(typeof(ResourceIntegration), prefix));
		if (harmonyMethod != null && prefix == "Begin")
		{
			harmonyMethod.priority = 0;
		}
		harmony.Patch(method, harmonyMethod, (postfix == null) ? null : new HarmonyMethod(typeof(ResourceIntegration), postfix));
	}

	private static void Properties(Type __0, ref IList<JsonProperty> __result)
	{
		UnitResourceData.Extend(__0, __result);
	}

	private static void Editor(UnitPanel __instance)
	{
		Plugin.Guard(delegate
		{
			SavedUnit[] selection = Plugin.Field<MultiSelect<SavedUnit>>(__instance, "targets").Targets.ToArray();
			(__instance.GetComponent<StartingAmmoPanel>() ?? __instance.gameObject.AddComponent<StartingAmmoPanel>()).Setup(__instance, selection);
		});
	}

	private static void Copy(SavedUnit __1, SavedUnit __3)
	{
		UnitResourceData.Copy(__1, __3);
	}

	private static void Linked(Unit __instance)
	{
		Plugin.Guard(delegate
		{
			ApplyStarting(__instance);
		});
	}

	private static void Initialized(Unit __instance)
	{
		Plugin.Guard(delegate
		{
			ApplyStarting(__instance);
			ResourceNetwork.Initialized(__instance);
		});
	}

	private static void Begin()
	{
		applied = new ConditionalWeakTable<Unit, Applied>();
		Plugin.Guard(delegate
		{
			List<SavedUnit> list = new List<SavedUnit>();
			MissionManager.GetAllSavedUnitsNonAlloc(MissionManager.CurrentMission, list, includeBuiltIn: true);
			foreach (SavedUnit item in list)
			{
				if (item.Unit != null)
				{
					ApplyStarting(item.Unit);
				}
			}
		});
	}

	private static void Bind()
	{
		Plugin.Guard(delegate
		{
			ResourceNetwork.Bind(force: true);
		});
	}

	private static void Reset()
	{
		applied = new ConditionalWeakTable<Unit, Applied>();
		ResourceNetwork.Reset();
	}

	private static void ApplyStarting(Unit unit)
	{
		if (!MissionManager.IsRunning || unit == null || unit is Aircraft || !unit.IsServer || unit.disabled || unit.unitState != Unit.UnitState.Active || unit.SavedUnit == null)
		{
			return;
		}
		StartingAmmoSettings startingAmmoSettings = UnitResourceData.Get(unit.SavedUnit);
		if (!startingAmmoSettings.Enabled || UnitResourceData.Future(unit.SavedUnit))
		{
			return;
		}
		Applied orCreateValue = applied.GetOrCreateValue(unit);
		if (!orCreateValue.Done || orCreateValue.NetId != unit.NetId)
		{
			orCreateValue.NetId = unit.NetId;
			orCreateValue.Done = true;
			string text = startingAmmoSettings.Validate();
			if (text != null)
			{
				Report("Starting ammunition", unit.SavedUnit.UniqueName + ": " + text, warning: true);
			}
			else if (ApplyAmmo(unit, startingAmmoSettings, "Starting ammunition"))
			{
				ResourceNetwork.Publish(unit, ammunition: true, fuel: false);
			}
		}
	}

	internal static bool ApplyAmmo(Unit unit, StartingAmmoSettings settings, string source, Objective objective = null)
	{
		bool flag = false;
		if (unit.weaponStations == null)
		{
			return false;
		}
		foreach (WeaponStation weaponStation in unit.weaponStations)
		{
			if (weaponStation != null && weaponStation.Weapons != null && weaponStation.Weapons.Any(ResourceAdapter.Supported))
			{
				try
				{
					int num = ResourceAdapter.Capacities(weaponStation).Sum();
					int num2 = settings?.Target(weaponStation.Number, ResourceAdapter.Key(weaponStation), num) ?? num;
					flag = true;
					ResourceAdapter.SetStation(weaponStation, num2);
					int ammoTotal = weaponStation.GetAmmoTotal();
					Report(source, unit.UniqueName + " / " + ResourceAdapter.Key(weaponStation) + ": " + ammoTotal + " rounds; target " + num2 + " / capacity " + num + ".", ammoTotal != num2, objective);
				}
				catch (Exception ex)
				{
					Report(source, unit.UniqueName + ", station " + weaponStation.Number + ": " + ex.GetBaseException().Message, warning: true, objective);
				}
			}
		}
		if (settings != null)
		{
			foreach (StationAmmoSetting entry in settings.Stations)
			{
				if (!unit.weaponStations.Any((WeaponStation s) => s.Number == entry.Station && ResourceAdapter.Key(s) == entry.WeaponKey))
				{
					Report(source, unit.UniqueName + ": override for station " + entry.Station + " / " + entry.WeaponKey + " does not match the current loadout; default percentage used.", warning: true, objective);
				}
			}
		}
		if (flag)
		{
			if (unit.weaponStations.All((WeaponStation s) => s == null || s.GetAmmoTotal() >= s.FullAmmo) && unit.NetworkHQ != null)
			{
				try
				{
					bool hasRequestedRearm = unit.HasRequestedRearm;
					unit.HasRequestedRearm = false;
					unit.NetworkHQ.RearmMissionController?.DeregisterNeedsRearm(unit);
					if (hasRequestedRearm)
					{
						(ResourceAdapter.Read(unit, "OnRearmUnit") as Action)?.Invoke();
					}
				}
				catch (Exception ex2)
				{
					Report(source, unit.UniqueName + ": ammo changed, but rearm notification failed: " + ex2.GetBaseException().Message, warning: true, objective);
				}
			}
			Report(source, unit.UniqueName + ": ammunition processed for installed guns, launchers and missile/bomb racks.", warning: false, objective);
		}
		else
		{
			Report(source, unit.UniqueName + ": no supported installed armament.", warning: true, objective);
		}
		return flag;
	}

	internal static void Report(string source, string detail, bool warning, Objective objective = null)
	{
		Plugin.ResourceLog(source + ": " + detail, warning);
		Plugin.Guard(delegate
		{
			TriggerHistoryPanel.Instance?.Record(warning ? TriggerEventKind.Error : TriggerEventKind.Result, source, "Unit resources", objective?.SavedObjective.UniqueName ?? "", detail, objective);
		});
	}
}
