using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using NuclearOption.NodeGraph;
using NuclearOption.SavedMission;
using TMPro;

namespace NOEditorTools.Transport;

internal static class TransportIntegration
{
	private const string Caption = "Transport / Move Unit";

	internal static void Install(Harmony harmony, ManualLogSource log)
	{
		Patch(harmony, AccessTools.Method(typeof(SavedObjective), "CreateSavedObjective"), "CreateSaved", null);
		Patch(harmony, AccessTools.Method(typeof(SavedObjective), "Create"), "CreateRuntime", null);
		Type baseType = typeof(NewObjectivePanel).BaseType;
		Patch(harmony, AccessTools.Method(baseType, "Start"), null, "AddMenu");
		Patch(harmony, AccessTools.Method(baseType, "Create"), "MenuCreate", null);
		Patch(harmony, AccessTools.Method(typeof(Objective), "ToUIString"), null, "ObjectiveLabel");
		Patch(harmony, AccessTools.Method(typeof(EditObjectivePanel), "SetObjective"), null, "PanelLabel");
		Patch(harmony, AccessTools.Method(typeof(GraphNode), "Setup"), "GraphLabel", null);
		Patch(harmony, AccessTools.Method(typeof(CarriedUnit), "Initialize"), null, "Mounted");
		Patch(harmony, AccessTools.Method(typeof(CarriedUnit), "Deploy"), "Firing", null);
		Patch(harmony, AccessTools.Method(typeof(Spawner), "SpawnUnit"), null, "Spawned");
		Type[] types = typeof(Unit).Assembly.GetTypes();
		foreach (Type type in types)
		{
			if (typeof(Unit).IsAssignableFrom(type))
			{
				MethodInfo method = type.GetMethod("AttachOrDetachSlingHook", BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public);
				if (method != null)
				{
					Patch(harmony, method, null, "Sling");
				}
			}
		}
		Patch(harmony, AccessTools.Method(typeof(MissionManager), "SetMission"), "Clear", null);
		Patch(harmony, AccessTools.Method(typeof(MissionManager), "UnloadMission"), "Clear", null);
		log.LogInfo("Transport / Move Unit objective registered. Persistent type id: " + 1313821697);
	}

	private static void Patch(Harmony h, MethodBase method, string prefix, string postfix)
	{
		if (method == null)
		{
			throw new MissingMethodException("Transport objective hook unavailable.");
		}
		h.Patch(method, (prefix == null) ? null : new HarmonyMethod(typeof(TransportIntegration), prefix), (postfix == null) ? null : new HarmonyMethod(typeof(TransportIntegration), postfix));
	}

	private static bool CreateSaved(ObjectiveType __0, string __1, ref SavedObjective __result)
	{
		if (__0 != (ObjectiveType)1313821697)
		{
			return true;
		}
		__result = new TransportSavedObjective(__1);
		return false;
	}

	private static bool CreateRuntime(SavedObjective __0, ref Objective __result)
	{
		if (!(__0 is TransportSavedObjective saved))
		{
			return true;
		}
		__result = new TransportObjective(saved);
		return false;
	}

	private static void AddMenu(object __instance)
	{
		if (!(__instance is NewObjectivePanel))
		{
			return;
		}
		Plugin.Guard(delegate
		{
			List<string> list = Plugin.Field<List<string>>(__instance, "options");
			TMP_Dropdown tMP_Dropdown = Plugin.Field<TMP_Dropdown>(__instance, "typeDropdown");
			if (!list.Contains("Transport / Move Unit"))
			{
				list.Add("Transport / Move Unit");
				tMP_Dropdown.AddOptions(new List<string> { "Transport / Move Unit" });
			}
		});
	}

	private static bool MenuCreate(object __instance)
	{
		if (!(__instance is NewObjectivePanel))
		{
			return true;
		}
		List<string> list = Plugin.Field<List<string>>(__instance, "options");
		TMP_Dropdown tMP_Dropdown = Plugin.Field<TMP_Dropdown>(__instance, "typeDropdown");
		if (tMP_Dropdown.value < 0 || tMP_Dropdown.value >= list.Count || list[tMP_Dropdown.value] != "Transport / Move Unit")
		{
			return true;
		}
		Plugin.Guard(delegate
		{
			TMP_InputField tMP_InputField = Plugin.Field<TMP_InputField>(__instance, "nameField");
			if (string.IsNullOrWhiteSpace(tMP_InputField.text))
			{
				tMP_InputField.SetTextWithoutNotify("Transport");
			}
			AccessTools.Method(typeof(NewObjectivePanel), "CreateItem").Invoke(__instance, new object[1] { (ObjectiveType)1313821697 });
		});
		return false;
	}

	private static void ObjectiveLabel(Objective __instance, ref string __result)
	{
		if (__instance is TransportObjective)
		{
			__result = __result.Replace(1313821697.ToString(), "Transport");
		}
	}

	private static void PanelLabel(EditObjectivePanel __instance, Objective __0)
	{
		if (__0 is TransportObjective)
		{
			Plugin.Guard(delegate
			{
				Plugin.Field<TextMeshProUGUI>(__instance, "typeText").text = "Transport / Move Unit";
			});
		}
	}

	private static void GraphLabel(GraphNodeData __0)
	{
		if (__0 != null && __0.TagText == 1313821697.ToString())
		{
			__0.TagText = "Transport";
		}
	}

	private static void Mounted(CarriedUnit __instance, UnitPart __1)
	{
		Plugin.Guard(delegate
		{
			TransportEvidence.Mounted(__instance, __1.parentUnit as Aircraft);
		});
	}

	private static void Firing(CarriedUnit __instance)
	{
		Plugin.Guard(delegate
		{
			if (__instance != null)
			{
				TransportEvidence.Fired(__instance);
			}
		});
	}

	private static void Spawned(UnitDefinition __0, Unit __4, Unit __result)
	{
		Plugin.Guard(delegate
		{
			TransportEvidence.Spawned(__result, __0, __4);
		});
	}

	private static void Sling(Unit __instance, Aircraft __0, bool __1)
	{
		Plugin.Guard(delegate
		{
			TransportEvidence.Sling(__instance, __0, __1);
		});
	}

	private static void Clear()
	{
		TransportEvidence.Clear();
	}
}
