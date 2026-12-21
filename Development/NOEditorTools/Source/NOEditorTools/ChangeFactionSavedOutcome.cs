using System;
using System.Collections.Generic;
using NuclearOption.SavedMission;

namespace NOEditorTools;

[Serializable]
public sealed class ChangeFactionSavedOutcome : SavedOutcome
{
	public const int TypeId = 1313821701;

	public List<string> Units = new List<string>();

	public string DestinationFaction = "";

	public override OutcomeType OutcomeTypeEnum => (OutcomeType)1313821701;

	public ChangeFactionSavedOutcome()
	{
	}

	public ChangeFactionSavedOutcome(string name)
	{
		UniqueName = name;
	}
}
