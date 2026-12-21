using System;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using NuclearOption.SavedMission;
using NuclearOption.SavedMission.Objectives;
using NuclearOption.NodeGraph;
using TMPro;
using UnityEngine;

namespace NOEditorTools;

internal static class RandomWaitIntegration
{
	private const int DurationPacket = 1313821699;

	private static readonly ConditionalWeakTable<Objective, RandomTimerRun> runs = new ConditionalWeakTable<Objective, RandomTimerRun>();

	private static readonly Type Native = typeof(WaitTimeSavedObjective).Assembly.GetType("NuclearOption.SavedMission.Objectives.WaitTimeObjective", throwOnError: true);

	private static readonly FieldInfo StartField = AccessTools.Field(Native, "startTime");

	internal static void Install(Harmony harmony)
	{
		Patch(harmony, typeof(SavedObjective), "CreateSavedObjective", "CreateSaved", null);
		Patch(harmony, Native, "OnStart", "BeforeStart", "Started");
		Patch(harmony, Native, "UpdateAndCheck", "Check", null);
		Patch(harmony, Native, "get_CompletePercent", "Progress", null);
		Patch(harmony, Native, "ReceiveNetworkData", null, "Receive");
		Patch(harmony, Native, "DrawData", null, "Draw");
		Patch(harmony, Native, "DuplicateFrom", null, "Copy");
		Patch(harmony, Native, "AddPins", null, "Pins");
	}

	private static void Patch(Harmony h, Type type, string name, string prefix, string postfix)
	{
		MethodInfo methodInfo = AccessTools.Method(type, name);
		if (methodInfo == null)
		{
			throw new MissingMethodException(type.FullName, name);
		}
		h.Patch(methodInfo, (prefix == null) ? null : new HarmonyMethod(typeof(RandomWaitIntegration), prefix), (postfix == null) ? null : new HarmonyMethod(typeof(RandomWaitIntegration), postfix));
	}

	private static bool CreateSaved(ObjectiveType __0, string __1, ref SavedObjective __result)
	{
		if (__0 != new WaitTimeSavedObjective().ObjectiveTypeEnum)
		{
			return true;
		}
		__result = new RandomWaitSavedObjective(__1);
		return false;
	}

	private static RandomWaitSavedObjective Settings(Objective objective)
	{
		return objective.SavedObjective as RandomWaitSavedObjective;
	}

	private static float Clock(Objective objective)
	{
		if (GameManager.gameState != GameState.SinglePlayer)
		{
			return (float)objective.MissionManager.NetworkTime.Time;
		}
		return Time.timeSinceLevelLoad;
	}

	private static void BeforeStart(Objective __instance)
	{
		if (__instance.MissionManager != null && __instance.MissionManager.IsServer)
		{
			runs.Remove(__instance);
		}
	}

	private static void Started(Objective __instance)
	{
		RandomWaitSavedObjective randomWaitSavedObjective = Settings(__instance);
		if (randomWaitSavedObjective != null && randomWaitSavedObjective.RandomizeDuration && !(__instance.MissionManager == null) && __instance.MissionManager.IsServer)
		{
			RandomTimerRun value = runs.GetValue(__instance, (Objective objective) => new RandomTimerRun());
			value.Start(randomWaitSavedObjective.MinimumSeconds, randomWaitSavedObjective.MaximumSeconds, UnityEngine.Random.value, (float)StartField.GetValue(__instance));
			if (!value.Valid)
			{
				Debug.LogWarning("Invalid random WaitSeconds bounds on " + randomWaitSavedObjective.UniqueName + "; the objective will not complete.");
				return;
			}
			__instance.MissionManager.UpdateNetworkData(__instance, new List<int>
			{
				Math.Max(1, (int)(value.StartedAt * 10000f)),
				1313821699,
				RandomTimerPolicy.Encode(value.ChosenSeconds)
			});
		}
	}

	private static bool Check(Objective __instance, ref bool __result)
	{
		RandomWaitSavedObjective randomWaitSavedObjective = Settings(__instance);
		if (randomWaitSavedObjective == null || !randomWaitSavedObjective.RandomizeDuration)
		{
			return true;
		}
		__result = runs.TryGetValue(__instance, out var value) && value.Complete(Clock(__instance));
		return false;
	}

	private static bool Progress(Objective __instance, ref float __result)
	{
		RandomWaitSavedObjective randomWaitSavedObjective = Settings(__instance);
		if (randomWaitSavedObjective == null || !randomWaitSavedObjective.RandomizeDuration)
		{
			return true;
		}
		__result = (runs.TryGetValue(__instance, out var value) ? value.Progress(Clock(__instance)) : 0f);
		return false;
	}

	private static void Receive(Objective __instance, List<int> __0)
	{
		RandomWaitSavedObjective randomWaitSavedObjective = Settings(__instance);
		if (randomWaitSavedObjective == null || !randomWaitSavedObjective.RandomizeDuration || __0 == null || __0.Count < 3 || __0[1] != 1313821699)
		{
			return;
		}
		float num = RandomTimerPolicy.Decode(__0[2]);
		if (RandomTimerPolicy.ValidRange(num, num))
		{
			runs.GetValue(__instance, (Objective objective) => new RandomTimerRun()).Start(num, num, 0.0, (float)StartField.GetValue(__instance));
		}
	}

	private static void Copy(Objective __instance, Objective __0)
	{
		RandomWaitSavedObjective randomWaitSavedObjective = Settings(__instance);
		if (randomWaitSavedObjective != null)
		{
			RandomWaitSavedObjective randomWaitSavedObjective2 = Settings(__0);
			randomWaitSavedObjective.RandomizeDuration = randomWaitSavedObjective2?.RandomizeDuration ?? false;
			if (randomWaitSavedObjective2 != null)
			{
				randomWaitSavedObjective.MinimumSeconds = randomWaitSavedObjective2.MinimumSeconds;
				randomWaitSavedObjective.MaximumSeconds = randomWaitSavedObjective2.MaximumSeconds;
			}
		}
	}

	private static void Pins(Objective __instance, GraphNodeData __0)
	{
		var settings = Settings(__instance);
		if (settings == null) return;
		__0.InputElements.Add(new GraphBoolFieldData { PinId = new PinId("Random duration"), DisplayName = "Random duration", ValueWrapper = new ValueWrapperDelegate<bool>(() => settings.RandomizeDuration, v => settings.RandomizeDuration = v) });
		__0.InputElements.Add(new GraphFloatFieldData { PinId = new PinId("Minimum seconds"), DisplayName = "Minimum seconds", ValueWrapper = new ValueWrapperDelegate<float>(() => settings.MinimumSeconds, v => settings.MinimumSeconds = v) });
		__0.InputElements.Add(new GraphFloatFieldData { PinId = new PinId("Maximum seconds"), DisplayName = "Maximum seconds", ValueWrapper = new ValueWrapperDelegate<float>(() => settings.MaximumSeconds, v => settings.MaximumSeconds = v) });
	}

	private static void Draw(Objective __instance, DataDrawer __0)
	{
		RandomWaitSavedObjective settings = Settings(__instance);
		if (settings != null)
		{
			Plugin.Guard(delegate
			{
				DrawFields(settings, __0);
			});
		}
	}

	private static void DrawFields(RandomWaitSavedObjective settings, DataDrawer drawer)
	{
		FloatDataField fixedField = drawer.Parent.GetComponentInChildren<FloatDataField>(includeInactive: true);
		TextMeshProUGUI warning = EditorLayout.Warning(drawer, "Use finite values with 0 <= minimum <= maximum. Invalid random timers cannot complete.");
		Action validate = delegate
		{
			warning.gameObject.SetActive(settings.RandomizeDuration && !RandomTimerPolicy.ValidRange(settings.MinimumSeconds, settings.MaximumSeconds));
		};
		validate();
		ValueWrapperFloat valueWrapperFloat = new ValueWrapperFloat(settings.MinimumSeconds);
		valueWrapperFloat.RegisterOnChange(settings, delegate(float value)
		{
			settings.MinimumSeconds = value;
			validate();
		});
		ValueWrapperFloat valueWrapperFloat2 = new ValueWrapperFloat(settings.MaximumSeconds);
		valueWrapperFloat2.RegisterOnChange(settings, delegate(float value)
		{
			settings.MaximumSeconds = value;
			validate();
		});
		ValueWrapperBool valueWrapperBool = new ValueWrapperBool(settings.RandomizeDuration);
		EditorLayout.Field(drawer, drawer.Prefabs.BoolFieldPrefab).Setup("Random duration", valueWrapperBool);
		FloatDataField minField = EditorLayout.Field(drawer, drawer.Prefabs.FloatFieldPrefab);
		minField.Setup("Minimum seconds", valueWrapperFloat);
		FloatDataField maxField = EditorLayout.Field(drawer, drawer.Prefabs.FloatFieldPrefab);
		maxField.Setup("Maximum seconds", valueWrapperFloat2);
		Action<bool> enable = delegate(bool value)
		{
			if (fixedField != null)
			{
				fixedField.Interactable = !value;
			}
			minField.Interactable = value;
			maxField.Interactable = value;
		};
		valueWrapperBool.RegisterOnChange(settings, delegate(bool value)
		{
			settings.RandomizeDuration = value;
			enable(value);
			validate();
		});
		enable(settings.RandomizeDuration);
		drawer.TrackChanges(valueWrapperFloat);
		drawer.TrackChanges(valueWrapperFloat2);
		drawer.TrackChanges(valueWrapperBool);
		EditorLayout.Label(drawer, "One duration is chosen per activation. Fixed Seconds is preserved when randomness is disabled.");
	}
}
