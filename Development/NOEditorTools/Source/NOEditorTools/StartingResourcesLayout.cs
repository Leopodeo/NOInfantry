using NuclearOption.MissionEditorScripts;
using UnityEngine;

namespace NOEditorTools;

public sealed class StartingResourcesLayout : MonoBehaviour
{
	private void OnEnable()
	{
		Rebuild();
	}

	private void OnDisable()
	{
		Rebuild();
	}

	private void OnRectTransformDimensionsChange()
	{
		Rebuild();
	}

	private void Rebuild()
	{
		if (base.transform.parent != null)
		{
			FixLayout.RebuildRootEndOfFrame(base.gameObject);
		}
	}
}
