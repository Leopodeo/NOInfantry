using NuclearOption.MissionEditorScripts;
using TMPro;
using UnityEngine;

namespace NOEditorTools;

internal static class EditorLayout
{
	internal static T Field<T>(DataDrawer drawer, T prefab) where T : Component
	{
		T val = drawer.InstantiateWithParent(prefab);
		DataField dataField = val as DataField;
		if (dataField != null)
		{
			TextMeshProUGUI textMeshProUGUI = Plugin.Field<TextMeshProUGUI>(dataField, "label");
			if (textMeshProUGUI != null)
			{
				textMeshProUGUI.fontSize = 16f;
				textMeshProUGUI.enableAutoSizing = false;
				textMeshProUGUI.enableWordWrapping = true;
				if (dataField.LabelLayout != null)
				{
					dataField.LabelLayout.minWidth = 140f;
					dataField.LabelLayout.preferredWidth = 180f;
					dataField.LabelLayout.flexibleWidth = 0f;
				}
				if (dataField.FieldLayout != null)
				{
					dataField.FieldLayout.minWidth = 32f;
					dataField.FieldLayout.preferredWidth = -1f;
					dataField.FieldLayout.flexibleWidth = 1f;
				}
				EditorTextHeight editorTextHeight = val.gameObject.AddComponent<EditorTextHeight>();
				editorTextHeight.Text = textMeshProUGUI;
				editorTextHeight.Field = true;
			}
		}
		return val;
	}

	internal static TextMeshProUGUI Label(DataDrawer drawer, string text)
	{
		return Size(drawer.DrawLabel(text));
	}

	internal static TextMeshProUGUI Warning(DataDrawer drawer, string text)
	{
		return Size(drawer.DrawLabelWarning(text));
	}

	private static TextMeshProUGUI Size(TextMeshProUGUI text)
	{
		text.enableWordWrapping = true;
		text.enableAutoSizing = false;
		text.fontSize = 16f;
		text.gameObject.AddComponent<EditorTextHeight>().Text = text;
		return text;
	}
}
