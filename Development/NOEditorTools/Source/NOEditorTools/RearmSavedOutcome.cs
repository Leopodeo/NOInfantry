using System;
using System.Collections.Generic;
using NuclearOption.SavedMission;

namespace NOEditorTools;

[Serializable]
public sealed class RearmSavedOutcome : SavedOutcome
{
	public const int TypeId = 1313821702;

	public List<string> Units = new List<string>();

	public bool Rearm = true;

	public bool Refuel = true;

	public override OutcomeType OutcomeTypeEnum => (OutcomeType)1313821702;

	public RearmSavedOutcome()
	{
	}

	public RearmSavedOutcome(string name)
	{
		UniqueName = name;
	}
}
