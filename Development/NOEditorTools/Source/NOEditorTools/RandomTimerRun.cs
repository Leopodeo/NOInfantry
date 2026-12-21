using System;

namespace NOEditorTools;

public sealed class RandomTimerRun
{
	public bool Valid { get; private set; }

	public float ChosenSeconds { get; private set; }

	public float StartedAt { get; private set; }

	public void Start(float minimum, float maximum, double fraction, float startedAt)
	{
		Valid = RandomTimerPolicy.ValidRange(minimum, maximum) && !float.IsNaN(startedAt) && !float.IsInfinity(startedAt);
		StartedAt = startedAt;
		ChosenSeconds = (Valid ? RandomTimerPolicy.Sample(minimum, maximum, fraction) : 0f);
	}

	public bool Complete(float now)
	{
		if (Valid)
		{
			return now - StartedAt > ChosenSeconds;
		}
		return false;
	}

	public float Progress(float now)
	{
		if (!Valid || float.IsNaN(now))
		{
			return 0f;
		}
		if (ChosenSeconds == 0f)
		{
			return (now >= StartedAt) ? 1 : 0;
		}
		return Math.Max(0f, Math.Min(1f, (now - StartedAt) / ChosenSeconds));
	}
}
