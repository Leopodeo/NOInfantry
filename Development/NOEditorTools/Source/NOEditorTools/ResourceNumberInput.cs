using System;
using HarmonyLib;
using NuclearOption.MissionEditorScripts;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.Events;

namespace NOEditorTools;

public sealed class ResourceNumberInput : MonoBehaviour
{
	private TMP_InputField input;

	private UnityAction<string> commit;

	internal static void Install(FloatDataField field)
	{
		ResourceNumberInput resourceNumberInput = field.gameObject.AddComponent<ResourceNumberInput>();
		resourceNumberInput.input = Plugin.Field<TMP_InputField>(field, "text");
		UnityAction<string> parse = (UnityAction<string>)Delegate.CreateDelegate(typeof(UnityAction<string>), field, AccessTools.Method(typeof(FloatDataField), "Text_OnValueChanged"));
		Action<float> update = (Action<float>)Delegate.CreateDelegate(typeof(Action<float>), field, AccessTools.Method(typeof(FloatDataField), "UpdateFields"));
		resourceNumberInput.input.onValueChanged.RemoveListener(parse);
		resourceNumberInput.commit = delegate(string value)
		{
			parse(value);
			update(Plugin.Field<IValueWrapper<float>>(field, "wrapper").Value);
		};
		resourceNumberInput.input.onEndEdit.AddListener(resourceNumberInput.commit);
	}

	private void OnDestroy()
	{
		if (input != null && commit != null)
		{
			input.onEndEdit.RemoveListener(commit);
		}
	}
}
