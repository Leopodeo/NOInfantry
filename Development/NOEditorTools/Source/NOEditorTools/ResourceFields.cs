using NuclearOption.MissionEditorScripts;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOEditorTools;

internal static class ResourceFields
{
	internal static T FullWidth<T>(DataDrawer drawer, T prefab, string title) where T : DataField
	{
		TextMeshProUGUI textMeshProUGUI = EditorLayout.Label(drawer, title);
		FlexibleWidth(textMeshProUGUI.gameObject);
		ResourceWidth.Fit(textMeshProUGUI);
		T val = EditorLayout.Field(drawer, prefab);
		val.HideLabel();
		FlexibleWidth(val.gameObject);
		ResourceWidth.Fit(val);
		if (val.FieldLayout != null)
		{
			FlexibleWidth(val.FieldLayout.gameObject);
		}
		HorizontalLayoutGroup component = val.GetComponent<HorizontalLayoutGroup>();
		if (component != null)
		{
			component.childControlWidth = true;
			component.childForceExpandWidth = true;
		}
		TMP_Dropdown componentInChildren = val.GetComponentInChildren<TMP_Dropdown>();
		if (componentInChildren != null && componentInChildren.captionText != null)
		{
			componentInChildren.captionText.enableWordWrapping = false;
			componentInChildren.captionText.overflowMode = TextOverflowModes.Ellipsis;
		}
		return val;
	}

	private static void FlexibleWidth(GameObject go)
	{
		LayoutElement obj = go.GetComponent<LayoutElement>() ?? go.AddComponent<LayoutElement>();
		obj.layoutPriority = 10000;
		obj.minWidth = 0f;
		obj.preferredWidth = 0f;
		obj.flexibleWidth = 1f;
	}
}
