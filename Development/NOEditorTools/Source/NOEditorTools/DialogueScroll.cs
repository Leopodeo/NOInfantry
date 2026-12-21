using NuclearOption.MissionEditorScripts;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOEditorTools;

public sealed class DialogueScroll : MonoBehaviour
{
	private TMP_Text text;

	private RectTransform root;

	private RectTransform content;

	private RectTransform viewport;

	private RectTransform barRect;

	private RectTransform nativeTemplate;

	private ScrollRect scroll;

	private bool reset;

	private float nativeWidth;

	private float nativeScale;

	internal static void Install(DialogueBox box)
	{
		Component component = Plugin.Field<Component>(box, "bodyText");
		TMP_Text tMP_Text = component.GetComponent<TMP_Text>();
		if (tMP_Text == null)
		{
			tMP_Text = component.GetComponentInChildren<TMP_Text>(includeInactive: true);
		}
		if (tMP_Text == null)
		{
			return;
		}
		DialogueScroll componentInParent = tMP_Text.GetComponentInParent<DialogueScroll>();
		if (componentInParent != null)
		{
			componentInParent.reset = true;
			return;
		}
		RectTransform rectTransform = tMP_Text.rectTransform;
		Transform parent = rectTransform.parent;
		GameObject gameObject = new GameObject("NOEditorTools_DialogueScroll", typeof(RectTransform), typeof(ScrollRect), typeof(DialogueScroll));
		gameObject.layer = rectTransform.gameObject.layer;
		RectTransform component2 = gameObject.GetComponent<RectTransform>();
		component2.SetParent(parent, worldPositionStays: false);
		component2.SetSiblingIndex(rectTransform.GetSiblingIndex());
		component2.anchorMin = rectTransform.anchorMin;
		component2.anchorMax = rectTransform.anchorMax;
		component2.pivot = rectTransform.pivot;
		component2.anchoredPosition = rectTransform.anchoredPosition;
		component2.sizeDelta = rectTransform.sizeDelta;
		component2.localRotation = rectTransform.localRotation;
		component2.localScale = rectTransform.localScale;
		LayoutElement component3 = rectTransform.GetComponent<LayoutElement>();
		LayoutElement layoutElement = gameObject.AddComponent<LayoutElement>();
		if (component3 != null)
		{
			layoutElement.minWidth = component3.minWidth;
			layoutElement.minHeight = component3.minHeight;
			layoutElement.preferredWidth = component3.preferredWidth;
			layoutElement.preferredHeight = component3.preferredHeight;
			layoutElement.flexibleWidth = component3.flexibleWidth;
			layoutElement.flexibleHeight = component3.flexibleHeight;
			layoutElement.ignoreLayout = component3.ignoreLayout;
		}
		else
		{
			layoutElement.preferredHeight = Mathf.Max(40f, rectTransform.rect.height);
			layoutElement.flexibleHeight = 0f;
		}
		GameObject obj = new GameObject("Text viewport", typeof(RectTransform), typeof(Image), typeof(RectMask2D))
		{
			layer = gameObject.layer
		};
		RectTransform component4 = obj.GetComponent<RectTransform>();
		component4.SetParent(component2, worldPositionStays: false);
		component4.anchorMin = Vector2.zero;
		component4.anchorMax = Vector2.one;
		component4.offsetMin = Vector2.zero;
		component4.offsetMax = Vector2.zero;
		obj.GetComponent<Image>().color = new Color(0f, 0f, 0f, 0.001f);
		RectTransform component5 = new GameObject("Content", typeof(RectTransform))
		{
			layer = gameObject.layer
		}.GetComponent<RectTransform>();
		component5.SetParent(component4, worldPositionStays: false);
		component5.anchorMin = new Vector2(0f, 1f);
		component5.anchorMax = Vector2.one;
		component5.pivot = new Vector2(0.5f, 1f);
		component5.anchoredPosition = Vector2.zero;
		component5.sizeDelta = Vector2.zero;
		rectTransform.SetParent(component5, worldPositionStays: false);
		rectTransform.localScale = Vector3.one;
		rectTransform.localRotation = Quaternion.identity;
		rectTransform.anchorMin = Vector2.zero;
		rectTransform.anchorMax = Vector2.one;
		rectTransform.offsetMin = Vector2.zero;
		rectTransform.offsetMax = Vector2.zero;
		ContentSizeFitter component6 = rectTransform.GetComponent<ContentSizeFitter>();
		if (component6 != null)
		{
			component6.enabled = false;
		}
		tMP_Text.enableAutoSizing = false;
		tMP_Text.enableWordWrapping = true;
		tMP_Text.overflowMode = TextOverflowModes.Overflow;
		tMP_Text.raycastTarget = true;
		ScrollRect component7 = gameObject.GetComponent<ScrollRect>();
		component7.content = component5;
		component7.viewport = component4;
		component7.horizontal = false;
		component7.vertical = true;
		component7.movementType = ScrollRect.MovementType.Clamped;
		component7.scrollSensitivity = 35f;
		component7.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
		Scrollbar scrollbar = FindNativeScrollbar();
		Scrollbar scrollbar2 = ((scrollbar != null) ? Object.Instantiate(scrollbar, component2) : Fallback(component2));
		scrollbar2.name = "NOEditorTools_DialogueScrollbar";
		scrollbar2.onValueChanged = new Scrollbar.ScrollEvent();
		scrollbar2.interactable = true;
		scrollbar2.direction = Scrollbar.Direction.BottomToTop;
		Navigation navigation = scrollbar2.navigation;
		navigation.mode = Navigation.Mode.None;
		scrollbar2.navigation = navigation;
		scrollbar2.gameObject.SetActive(value: true);
		component7.verticalScrollbar = scrollbar2;
		DialogueScroll component8 = gameObject.GetComponent<DialogueScroll>();
		component8.text = tMP_Text;
		component8.root = component2;
		component8.content = component5;
		component8.viewport = component4;
		component8.scroll = component7;
		component8.barRect = (RectTransform)scrollbar2.transform;
		component8.nativeTemplate = ((scrollbar != null) ? ((RectTransform)scrollbar.transform) : null);
		component8.nativeWidth = ((scrollbar != null) ? Mathf.Max(1f, ((RectTransform)scrollbar.transform).rect.width) : 6f);
		component8.nativeScale = ((scrollbar != null) ? Mathf.Max(0.001f, Mathf.Abs(scrollbar.transform.lossyScale.x)) : 1f);
		component8.barRect.anchorMin = new Vector2(1f, 0.5f);
		component8.barRect.anchorMax = new Vector2(1f, 0.5f);
		component8.barRect.pivot = new Vector2(1f, 0.5f);
		component8.barRect.anchoredPosition = Vector2.zero;
		component8.reset = true;
	}

	private static bool Usable(Scrollbar bar)
	{
		if (bar == null || bar.handleRect == null || bar.GetComponentInParent<DialogueScroll>() != null)
		{
			return false;
		}
		if (bar.direction != Scrollbar.Direction.BottomToTop && bar.direction != Scrollbar.Direction.TopToBottom)
		{
			return false;
		}
		float width = ((RectTransform)bar.transform).rect.width;
		float num = Mathf.Abs(bar.transform.lossyScale.x);
		if (bar.gameObject.scene.IsValid() && !bar.gameObject.activeInHierarchy)
		{
			return false;
		}
		if (width > 0f && width <= 40f && num >= 0.05f)
		{
			return width * num >= 2f;
		}
		return false;
	}

	private static Scrollbar FindNativeScrollbar()
	{
		ScrollRect[] array = Resources.FindObjectsOfTypeAll<ScrollRect>();
		foreach (ScrollRect scrollRect in array)
		{
			if (scrollRect.gameObject.scene.IsValid() && scrollRect.isActiveAndEnabled && scrollRect.GetComponentInParent<DialogueScroll>() == null && Usable(scrollRect.verticalScrollbar))
			{
				return scrollRect.verticalScrollbar;
			}
		}
		UIPrefabs[] array2 = Resources.FindObjectsOfTypeAll<UIPrefabs>();
		foreach (UIPrefabs uIPrefabs in array2)
		{
			if (uIPrefabs == null || uIPrefabs.ReferenceListPrefab == null)
			{
				continue;
			}
			array = uIPrefabs.ReferenceListPrefab.GetComponentsInChildren<ScrollRect>(includeInactive: true);
			foreach (ScrollRect scrollRect2 in array)
			{
				if (Usable(scrollRect2.verticalScrollbar))
				{
					return scrollRect2.verticalScrollbar;
				}
			}
		}
		Scrollbar[] array3 = Resources.FindObjectsOfTypeAll<Scrollbar>();
		foreach (Scrollbar scrollbar in array3)
		{
			if (Usable(scrollbar))
			{
				return scrollbar;
			}
		}
		return null;
	}

	private static Scrollbar Fallback(Transform parent)
	{
		GameObject gameObject = new GameObject("Scrollbar", typeof(RectTransform), typeof(Image), typeof(Scrollbar));
		gameObject.transform.SetParent(parent, worldPositionStays: false);
		gameObject.layer = parent.gameObject.layer;
		gameObject.GetComponent<Image>().color = new Color(0.1f, 0.1f, 0.1f, 0.35f);
		GameObject gameObject2 = new GameObject("Handle", typeof(RectTransform), typeof(Image));
		gameObject2.transform.SetParent(gameObject.transform, worldPositionStays: false);
		gameObject2.layer = parent.gameObject.layer;
		gameObject2.GetComponent<Image>().color = new Color(0.7f, 0.75f, 0.8f, 0.9f);
		Scrollbar component = gameObject.GetComponent<Scrollbar>();
		component.handleRect = gameObject2.GetComponent<RectTransform>();
		component.targetGraphic = gameObject2.GetComponent<Image>();
		return component;
	}

	private void LateUpdate()
	{
		if (!(text == null) && !(root == null) && !(root.rect.width < 1f) && !(root.rect.height < 1f))
		{
			float num = Mathf.Max(0.001f, Mathf.Abs(root.lossyScale.x));
			if (nativeTemplate != null && (!nativeTemplate.gameObject.scene.IsValid() || nativeTemplate.gameObject.activeInHierarchy) && Mathf.Abs(nativeTemplate.lossyScale.x) >= 0.05f)
			{
				nativeWidth = Mathf.Max(1f, nativeTemplate.rect.width);
				nativeScale = Mathf.Max(0.001f, Mathf.Abs(nativeTemplate.lossyScale.x));
			}
			float num2 = nativeScale / num;
			float scrollbarWidth = nativeWidth * num2;
			float num3 = 4f / num;
			bool flag = text.GetPreferredValues(text.text, root.rect.width, float.PositiveInfinity).y + 12f > root.rect.height + 0.5f;
			float num4 = DialogueScrollMetrics.Gutter(root.rect.width, scrollbarWidth, num3, flag);
			viewport.offsetMin = Vector2.zero;
			viewport.offsetMax = new Vector2(0f - num4, 0f);
			barRect.gameObject.SetActive(flag);
			barRect.localScale = new Vector3(num2, num2, 1f);
			barRect.sizeDelta = new Vector2(Mathf.Min(nativeWidth, Mathf.Max(0f, num4 - num3) / num2), root.rect.height / num2);
			float width = Mathf.Max(1f, root.rect.width - num4);
			float num5 = Mathf.Max(root.rect.height, text.GetPreferredValues(text.text, width, float.PositiveInfinity).y + 12f);
			if (Mathf.Abs(content.rect.height - num5) > 0.5f)
			{
				content.SetSizeWithCurrentAnchors(RectTransform.Axis.Vertical, num5);
			}
			if (reset)
			{
				scroll.StopMovement();
				scroll.verticalNormalizedPosition = 1f;
				reset = false;
			}
		}
	}
}
