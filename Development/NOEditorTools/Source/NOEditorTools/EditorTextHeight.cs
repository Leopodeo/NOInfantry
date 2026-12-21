using NuclearOption.MissionEditorScripts;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOEditorTools;

public sealed class EditorTextHeight : MonoBehaviour
{
	internal TMP_Text Text;

	internal bool Field;

	private LayoutElement layout;

	private bool requestedInitialLayout;

	private void LateUpdate()
	{
		if (Text == null)
		{
			return;
		}
		Text.enableAutoSizing = false;
		Text.fontSize = 16f;
		Text.enableWordWrapping = true;
		if (layout == null)
		{
			layout = GetComponent<LayoutElement>() ?? base.gameObject.AddComponent<LayoutElement>();
		}
		float width = Text.rectTransform.rect.width;
		if (width < 1f)
		{
			if (!requestedInitialLayout)
			{
				requestedInitialLayout = true;
				FixLayout.RebuildRootEndOfFrame(base.gameObject);
			}
			return;
		}
		float num = Mathf.Max(Field ? 32 : 22, Mathf.Ceil(Text.GetPreferredValues(Text.text, width, float.PositiveInfinity).y) + (float)(Field ? 8 : 4));
		RectTransform rectTransform = (RectTransform)base.transform;
		if (Mathf.Abs(layout.preferredHeight - num) > 0.5f || Mathf.Abs(rectTransform.rect.height - num) > 0.5f)
		{
			layout.layoutPriority = 10000;
			layout.ignoreLayout = false;
			layout.minHeight = num;
			layout.preferredHeight = num;
			layout.flexibleHeight = 0f;
			rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, num);
			if (Field)
			{
				Text.rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, num - 8f);
			}
			LayoutRebuilder.MarkLayoutForRebuild(rectTransform);
			FixLayout.RebuildRootEndOfFrame(base.gameObject);
		}
	}
}
