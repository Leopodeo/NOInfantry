using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOEditorTools;

internal static class TriggerHistoryIntegration
{
	[ThreadStatic]
	private static Stack<string> sourceStack;

	private static string Source
	{
		get
		{
			if (sourceStack == null || sourceStack.Count <= 0)
			{
				return "";
			}
			return sourceStack.Peek();
		}
	}

	internal static void Install(Harmony harmony)
	{
		Patch(harmony, typeof(MissionRunner), "OnMissionStart", "Begin", null);
		Patch(harmony, typeof(MissionRunner), "StartObjective", "Activate", "ObjectiveFinished");
		Patch(harmony, typeof(MissionRunner), "CompleteObjective", "Complete", "ObjectiveFinished");
		Patch(harmony, typeof(MissionRunner), "StopObjective", "Stop", "ObjectiveFinished");
		Patch(harmony, typeof(MissionManager), "StopMission", "End", null);
		Patch(harmony, typeof(MissionManager), "UnloadMission", "End", null);
		// 0.35 executes outcomes through RandomExecutionSettings.ExecuteList and a generated callback.
		MethodInfo original = typeof(Objective).GetMethods(BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.NonPublic)
			.Single(m => m.Name.StartsWith("<Complete>", StringComparison.Ordinal) && m.ReturnType == typeof(void) && m.GetParameters().Length == 1 && m.GetParameters()[0].ParameterType == typeof(Outcome));
		harmony.Patch(original, null, null, new HarmonyMethod(typeof(TriggerHistoryIntegration), "Dispatch"));
		string[] array = new string[2] { "ShowObjectiveList", "ShowOutcomeList" };
		foreach (string name in array)
		{
			harmony.Patch(AccessTools.Method(typeof(ObjectiveEditorV2), name), null, new HarmonyMethod(typeof(TriggerHistoryIntegration), "EditorButton"));
		}
	}

	private static void Patch(Harmony h, Type type, string name, string prefix, string finalizer)
	{
		MethodInfo methodInfo = AccessTools.Method(type, name);
		if (methodInfo == null)
		{
			throw new MissingMethodException(type.FullName, name);
		}
		h.Patch(methodInfo, new HarmonyMethod(typeof(TriggerHistoryIntegration), prefix), null, null, (finalizer == null) ? null : new HarmonyMethod(typeof(TriggerHistoryIntegration), finalizer), null);
	}

	private static IEnumerable<CodeInstruction> Dispatch(IEnumerable<CodeInstruction> instructions)
	{
		MethodInfo target = typeof(Outcome).GetMethod("Complete", BindingFlags.Instance | BindingFlags.Public);
		MethodInfo wrapper = typeof(TriggerHistoryIntegration).GetMethod("ExecuteOutcome", BindingFlags.Static | BindingFlags.Public);
		int found = 0;
		foreach (CodeInstruction instruction in instructions)
		{
			if (instruction.opcode == OpCodes.Callvirt && object.Equals(instruction.operand, target))
			{
				instruction.opcode = OpCodes.Call;
				instruction.operand = wrapper;
				found++;
			}
			yield return instruction;
		}
		if (found == 0)
		{
			throw new MissingMethodException("Native objective outcome dispatch was not found; outcome history could not be installed.");
		}
	}

	private static void Begin()
	{
		Plugin.Guard(delegate
		{
			TriggerHistoryPanel.Instance?.BeginSession();
		});
	}

	private static void End()
	{
		Plugin.Guard(delegate
		{
			TriggerHistoryPanel.Instance?.EndSession();
		});
	}

	private static void Activate(Objective __0, out TriggerRecord __state)
	{
		__state = ((__0.Status == ObjectiveStatus.NotStarted) ? Record(__0, TriggerEventKind.Activated) : null);
	}

	private static void Complete(Objective __0, out TriggerRecord __state)
	{
		__state = ((__0.Status != ObjectiveStatus.Complete) ? Record(__0, TriggerEventKind.Completed) : null);
	}

	private static void Stop(Objective __0, out TriggerRecord __state)
	{
		__state = ((__0.Status != ObjectiveStatus.Complete) ? Record(__0, TriggerEventKind.Stopped) : null);
	}

	private static Exception ObjectiveFinished(Objective __0, TriggerRecord __state, Exception __exception)
	{
		if (__exception != null && __state != null)
		{
			Error(__0, __state.Name, __state.Sequence, __exception);
		}
		return __exception;
	}

	private static TriggerRecord Record(Objective objective, TriggerEventKind kind)
	{
		TriggerRecord record = null;
		Plugin.Guard(delegate
		{
			record = TriggerHistoryPanel.Instance?.Record(kind, objective.SavedObjective.UniqueName, objective.SavedObjective.ObjectiveTypeEnum.ToString(), Source, "", objective);
		});
		return record;
	}

	private static void Error(Objective objective, string name, long sequence, Exception exception)
	{
		Plugin.Guard(delegate
		{
			TriggerHistoryPanel.Instance?.Record(TriggerEventKind.Error, name, exception.GetType().Name, "Event #" + sequence, exception.Message, objective);
		});
	}

	public static void ExecuteOutcome(Outcome outcome, Objective objective)
	{
		TriggerRecord record = null;
		Plugin.Guard(delegate
		{
			record = TriggerHistoryPanel.Instance?.Record(TriggerEventKind.Outcome, outcome.SavedOutcome.UniqueName, outcome.SavedOutcome.OutcomeTypeEnum.ToString(), objective?.SavedObjective.UniqueName ?? "", "", objective);
		});
		if (sourceStack == null)
		{
			sourceStack = new Stack<string>();
		}
		sourceStack.Push((outcome?.SavedOutcome.UniqueName ?? "<null outcome>") + " from " + (objective?.SavedObjective.UniqueName ?? "<unknown objective>"));
		try
		{
			outcome.Complete(objective);
		}
		catch (Exception exception)
		{
			if (record != null)
			{
				Error(objective, record.Name, record.Sequence, exception);
			}
			throw;
		}
		finally
		{
			sourceStack.Pop();
		}
	}

	private static void EditorButton(ObjectiveEditorV2 __instance)
	{
		Plugin.Guard(delegate
		{
			ReferenceList referenceList = Plugin.Field<ReferenceList>(__instance, "activeList");
			Button button = Plugin.Field<Button>(__instance, "showObjectivesButton");
			if (!(referenceList == null) && !(button == null))
			{
				Button button2 = UnityEngine.Object.Instantiate(button, referenceList.transform);
				button2.name = "NOEditorTools_TriggerHistory";
				button2.transform.SetSiblingIndex(1);
				button2.interactable = true;
				button2.onClick = new Button.ButtonClickedEvent();
				button2.onClick.AddListener(delegate
				{
					TriggerHistoryPanel.Instance?.ToggleVisible();
				});
				LayoutElement obj = button2.GetComponent<LayoutElement>() ?? button2.gameObject.AddComponent<LayoutElement>();
				obj.preferredHeight = 30f;
				obj.flexibleWidth = 1f;
				TMP_Text componentInChildren = button2.GetComponentInChildren<TMP_Text>(includeInactive: true);
				if (componentInChildren != null)
				{
					componentInChildren.text = "Trigger History";
				}
			}
		});
	}
}
