using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using HarmonyLib;
using Newtonsoft.Json.Serialization;
using NuclearOption.MissionEditorScripts;
using NuclearOption.SavedMission;
using UnityEngine;

namespace NOEditorTools;

internal static class ObjectiveAIIgnore
{
	[ThreadStatic]
	private static int depth;

	internal static readonly string[] Consumers = new string[10] { "AssaultCarrierAI.ChooseDestination", "LandingCraftAI.ChooseTarget", "ShipAI.ChooseTarget", "AIHeloCombatState.NoTarget", "AIHeloTransportState.SearchForLandingSpot", "AIPilotCombatModes.NoTarget", "FactionHQ.SortAirbases", "FactionHQ.SortDepots", "FactionHQ.GetDistance", "GroundVehicle.CheckObstacles" };

	internal static void Install(Harmony harmony)
	{
		Type nestedType = typeof(NewtonsoftHelper).GetNestedType("FieldsOnlyContractResolver", BindingFlags.Public | BindingFlags.NonPublic);
		harmony.Patch(AccessTools.Method(nestedType, "CreateProperties"), null, Hook("Properties"));
		Assembly[] array = new Assembly[2]
		{
			typeof(SavedObjective).Assembly,
			typeof(Plugin).Assembly
		};
		for (int i = 0; i < array.Length; i++)
		{
			foreach (Type item in from t in array[i].GetTypes()
				where !t.IsAbstract && typeof(SavedObjective).IsAssignableFrom(t)
				select t)
			{
				if (NewtonsoftHelper.Default.ContractResolver.ResolveContract(item) is JsonObjectContract jsonObjectContract)
				{
					ObjectiveAISettings.Extend(item, jsonObjectContract.Properties);
				}
			}
		}
		harmony.Patch(AccessTools.Method(typeof(EditObjectivePanel), "DrawData"), null, Hook("Draw"));
		array = new Assembly[2]
		{
			typeof(Objective).Assembly,
			typeof(Plugin).Assembly
		};
		for (int i = 0; i < array.Length; i++)
		{
			foreach (Type item2 in from t in array[i].GetTypes()
				where typeof(Objective).IsAssignableFrom(t) && !t.ContainsGenericParameters
				select t)
			{
				MethodInfo method = item2.GetMethod("DuplicateFrom", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public);
				if (method != null && !method.IsAbstract)
				{
					harmony.Patch(method, null, Hook("Copy"));
				}
			}
		}
		Assembly assembly = typeof(Unit).Assembly;
		string[] consumers = Consumers;
		for (int i = 0; i < consumers.Length; i++)
		{
			string[] array2 = consumers[i].Split('.');
			Scope(harmony, AccessTools.Method(assembly.GetType(array2[0], throwOnError: true), array2[1]));
		}
		Type type = assembly.GetType("MobileArtilleryAI", throwOnError: true).GetNestedTypes(BindingFlags.Public | BindingFlags.NonPublic).Single((Type t) => t.Name.StartsWith("<TargetSearch>"));
		Scope(harmony, AccessTools.Method(type, "MoveNext"));
		harmony.Patch(AccessTools.Method(assembly.GetType("MissionPosition", throwOnError: true), "TryGetActiveObjectives"), null, Hook("Filter"));
		harmony.Patch(AccessTools.Method(typeof(GroundVehicle), "Vehicle_OnObjectiveStarted"), Hook("Waypoint"));
	}

	private static HarmonyMethod Hook(string name)
	{
		return new HarmonyMethod(typeof(ObjectiveAIIgnore), name);
	}

	private static void Scope(Harmony harmony, MethodBase method)
	{
		if (method == null)
		{
			throw new MissingMethodException("AI objective consumer unavailable.");
		}
		harmony.Patch(method, Hook("Enter"), null, null, Hook("Exit"), null);
	}

	private static void Enter(out int __state)
	{
		__state = depth;
		depth++;
	}

	private static Exception Exit(Exception __exception, int __state)
	{
		depth = __state;
		return __exception;
	}

	private static void Filter(ref List<Objective> __1, ref bool __result)
	{
		if (depth != 0 && __result)
		{
			__1 = ObjectiveAISettings.Filter(__1);
			__result = __1 != null && __1.Count > 0;
		}
	}

	private static bool Waypoint(Objective __0)
	{
		if (__0 != null)
		{
			return !ObjectiveAISettings.Get(__0.SavedObjective);
		}
		return true;
	}

	private static void Properties(Type __0, ref IList<JsonProperty> __result)
	{
		ObjectiveAISettings.Extend(__0, __result);
	}

	private static void Copy(Objective __instance, Objective __0)
	{
		ObjectiveAISettings.Set(__instance.SavedObjective, ObjectiveAISettings.Get(__0.SavedObjective));
	}

	private static void Draw(EditObjectivePanel __instance)
	{
		Plugin.Guard(delegate
		{
			Objective objective = Plugin.Field<Objective>(__instance, "objective");
			if (objective != null)
			{
				DataDrawer dataDrawer = Plugin.Field<DataDrawer>(__instance, "dataDrawer");
				ValueWrapperBool valueWrapperBool = new ValueWrapperBool(ObjectiveAISettings.Get(objective.SavedObjective));
				valueWrapperBool.RegisterOnChange(dataDrawer, delegate(bool ignored)
				{
					ObjectiveAISettings.Set(objective.SavedObjective, ignored);
				});
				EditorLayout.Field(dataDrawer, dataDrawer.Prefabs.BoolFieldPrefab).Setup("Ignore by AI", valueWrapperBool);
				dataDrawer.TrackChanges(valueWrapperBool);
				Plugin.Field<GameObject>(__instance, "dataPlaceholder").SetActive(value: false);
				FixLayout.RebuildRootEndOfFrame(__instance.gameObject);
			}
		});
	}
}
