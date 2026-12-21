using NuclearOption.MissionEditorScripts;
using UnityEngine;
using UnityEngine.UI;

namespace NOEditorTools;

public sealed class ResourceWidth : MonoBehaviour
{
	internal static void Fit(Component component)
	{
		(component.GetComponent<ResourceWidth>() ?? component.gameObject.AddComponent<ResourceWidth>()).Resize();
	}

	private void LateUpdate()
	{
		Resize();
	}

	private void Resize()
	{
		RectTransform rectTransform = base.transform as RectTransform;
		RectTransform rectTransform2 = base.transform.parent as RectTransform;
		if (!(rectTransform == null) && !(rectTransform2 == null) && !(rectTransform2.rect.width <= 0f))
		{
			VerticalLayoutGroup component = rectTransform2.GetComponent<VerticalLayoutGroup>();
			float num = Mathf.Max(0f, rectTransform2.rect.width - (float)((!(component == null)) ? component.padding.horizontal : 0));
			if (!(Mathf.Abs(rectTransform.rect.width - num) <= 0.5f))
			{
				rectTransform.SetSizeWithCurrentAnchors(RectTransform.Axis.Horizontal, num);
				LayoutRebuilder.MarkLayoutForRebuild(rectTransform);
				FixLayout.RebuildRootEndOfFrame(base.gameObject);
			}
		}
	}
}
