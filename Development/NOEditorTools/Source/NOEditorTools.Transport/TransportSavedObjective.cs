using System;
using System.Collections.Generic;
using NuclearOption.SavedMission;
using NuclearOption.SavedMission.Objectives;

namespace NOEditorTools.Transport;

[Serializable]
public sealed class TransportSavedObjective : ReachWaypointsSavedObjective
{
	public const int TypeId = 1313821697;

	public TransportRules Rules = new TransportRules();

	public List<string> TargetUnits = new List<string>();

	public List<string> CarrierUnits = new List<string>();

	public string PayloadType = "";

	public override ObjectiveType ObjectiveTypeEnum => (ObjectiveType)1313821697;

	public TransportSavedObjective()
		: this("Transport")
	{
	}

	public TransportSavedObjective(string name)
		: base(name)
	{
	}
}
