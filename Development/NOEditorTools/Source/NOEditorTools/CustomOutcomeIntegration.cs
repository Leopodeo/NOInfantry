using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx.Logging;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using NuclearOption.NodeGraph;
using NuclearOption.SavedMission;
using TMPro;

namespace NOEditorTools;

internal static class CustomOutcomeIntegration
{
	private sealed class Registration
	{
		internal int Id;

		internal string Caption;

		internal string DefaultName;

		internal Type SavedType;

		internal Func<string, SavedOutcome> SavedFactory;

		internal Func<SavedOutcome, Outcome> RuntimeFactory;
	}

	private static readonly Registration[] registrations = new Registration[3]
	{
		new Registration
		{
			Id = 1313821698,
			Caption = "Play Audio",
			DefaultName = "PlayAudio",
			SavedType = typeof(PlayAudioSavedOutcome),
			SavedFactory = (string name) => new PlayAudioSavedOutcome(name),
			RuntimeFactory = (SavedOutcome saved) => new PlayAudioOutcome((PlayAudioSavedOutcome)saved)
		},
		new Registration
		{
			Id = 1313821701,
			Caption = "Change Unit Faction",
			DefaultName = "ChangeUnitFaction",
			SavedType = typeof(ChangeFactionSavedOutcome),
			SavedFactory = (string name) => new ChangeFactionSavedOutcome(name),
			RuntimeFactory = (SavedOutcome saved) => new ChangeFactionOutcome((ChangeFactionSavedOutcome)saved)
		},
		new Registration
		{
			Id = 1313821702,
			Caption = "Rearm / Refuel",
			DefaultName = "RearmRefuel",
			SavedType = typeof(RearmSavedOutcome),
			SavedFactory = (string name) => new RearmSavedOutcome(name),
			RuntimeFactory = (SavedOutcome saved) => new RearmOutcome((RearmSavedOutcome)saved)
		}
	};

	internal static void Install(Harmony harmony, ManualLogSource log)
	{
		Patch(harmony, AccessTools.Method(typeof(SavedOutcome), "CreateSaved"), "CreateSaved", null);
		Patch(harmony, AccessTools.Method(typeof(SavedOutcome), "Create"), "CreateRuntime", null);
		Type baseType = typeof(NewOutcomePanel).BaseType;
		Patch(harmony, AccessTools.Method(baseType, "Start"), null, "AddMenu");
		Patch(harmony, AccessTools.Method(baseType, "Create"), "MenuCreate", null);
		Patch(harmony, AccessTools.Method(typeof(Outcome), "ToUIString"), null, "OutcomeLabel");
		Patch(harmony, AccessTools.Method(typeof(EditOutcomePanel), "SetOutcome"), null, "PanelLabel");
		Patch(harmony, AccessTools.Method(typeof(GraphNode), "Setup"), "GraphLabel", null);
		Registration[] array = registrations;
		foreach (Registration registration in array)
		{
			log.LogInfo(registration.Caption + " outcome registered. Persistent type id: " + registration.Id);
		}
	}

	internal static string Caption(SavedOutcome saved)
	{
		return registrations.FirstOrDefault((Registration r) => saved != null && r.SavedType.IsInstanceOfType(saved))?.Caption;
	}

	private static void Patch(Harmony h, MethodBase method, string prefix, string postfix)
	{
		if (method == null)
		{
			throw new MissingMethodException("Custom outcome hook unavailable.");
		}
		h.Patch(method, (prefix == null) ? null : new HarmonyMethod(typeof(CustomOutcomeIntegration), prefix), (postfix == null) ? null : new HarmonyMethod(typeof(CustomOutcomeIntegration), postfix));
	}

	private static bool CreateSaved(OutcomeType __0, string __1, ref SavedOutcome __result)
	{
		Registration registration = registrations.FirstOrDefault((Registration r) => r.Id == (int)__0);
		if (registration == null)
		{
			return true;
		}
		__result = registration.SavedFactory(__1);
		return false;
	}

	private static bool CreateRuntime(SavedOutcome __0, ref Outcome __result)
	{
		Registration registration = registrations.FirstOrDefault((Registration r) => __0 != null && r.SavedType.IsInstanceOfType(__0));
		if (registration == null)
		{
			return true;
		}
		__result = registration.RuntimeFactory(__0);
		return false;
	}

	private static void AddMenu(object __instance)
	{
		if (!(__instance is NewOutcomePanel))
		{
			return;
		}
		Plugin.Guard(delegate
		{
			List<string> list = Plugin.Field<List<string>>(__instance, "options");
			TMP_Dropdown tMP_Dropdown = Plugin.Field<TMP_Dropdown>(__instance, "typeDropdown");
			Registration[] array = registrations;
			foreach (Registration registration in array)
			{
				if (!list.Contains(registration.Caption))
				{
					list.Add(registration.Caption);
					tMP_Dropdown.AddOptions(new List<string> { registration.Caption });
				}
			}
		});
	}

	private static bool MenuCreate(object __instance)
	{
		if (!(__instance is NewOutcomePanel))
		{
			return true;
		}
		List<string> options = Plugin.Field<List<string>>(__instance, "options");
		TMP_Dropdown dropdown = Plugin.Field<TMP_Dropdown>(__instance, "typeDropdown");
		if (dropdown.value < 0 || dropdown.value >= options.Count)
		{
			return true;
		}
		Registration item = registrations.FirstOrDefault((Registration r) => r.Caption == options[dropdown.value]);
		if (item == null)
		{
			return true;
		}
		Plugin.Guard(delegate
		{
			TMP_InputField tMP_InputField = Plugin.Field<TMP_InputField>(__instance, "nameField");
			if (string.IsNullOrWhiteSpace(tMP_InputField.text))
			{
				tMP_InputField.SetTextWithoutNotify(item.DefaultName);
			}
			AccessTools.Method(typeof(NewOutcomePanel), "CreateItem").Invoke(__instance, new object[1] { (OutcomeType)item.Id });
		});
		return false;
	}

	private static void OutcomeLabel(Outcome __instance, ref string __result)
	{
		string text = Caption(__instance.SavedOutcome);
		if (text != null)
		{
			__result = __result.Replace(((int)__instance.SavedOutcome.OutcomeTypeEnum).ToString(), text);
		}
	}

	private static void PanelLabel(EditOutcomePanel __instance, Outcome __0)
	{
		string caption = Caption(__0?.SavedOutcome);
		if (caption != null)
		{
			Plugin.Guard(delegate
			{
				Plugin.Field<TextMeshProUGUI>(__instance, "typeText").text = caption;
			});
		}
	}

	private static void GraphLabel(GraphNodeData __0)
	{
		if (__0 != null)
		{
			Registration registration = registrations.FirstOrDefault((Registration r) => __0.TagText == r.Id.ToString());
			if (registration != null)
			{
				__0.TagText = registration.Caption;
			}
		}
	}
}
