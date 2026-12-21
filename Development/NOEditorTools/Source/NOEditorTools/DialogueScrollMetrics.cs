using System;

namespace NOEditorTools;

public static class DialogueScrollMetrics
{
	public static float Gutter(float availableWidth, float scrollbarWidth, float gap, bool visible)
	{
		if (!visible)
		{
			return 0f;
		}
		return Math.Max(0f, Math.Min(Math.Max(0f, availableWidth - 1f), Math.Max(0f, scrollbarWidth) + Math.Max(0f, gap)));
	}
}
