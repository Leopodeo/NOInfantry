using System;
using NuclearOption.SavedMission.Objectives;

namespace NOEditorTools;

[Serializable]
public sealed class RandomWaitSavedObjective : WaitTimeSavedObjective
{
	public bool RandomizeDuration;

	public float MinimumSeconds = 30f;

	public float MaximumSeconds = 90f;

	public RandomWaitSavedObjective()
	{
	}

	public RandomWaitSavedObjective(string name)
		: base(name)
	{
	}
}
