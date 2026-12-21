using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.MissionEditorScripts;
using NuclearOption.Networking;
using NuclearOption.SavedMission;

namespace NOEditorTools;

public sealed class ChangeFactionOutcome : Outcome
{
	private readonly ChangeFactionSavedOutcome data;

	private readonly List<SavedUnit> units = new List<SavedUnit>();

	private readonly List<string> missing = new List<string>();

	public ChangeFactionOutcome(ChangeFactionSavedOutcome saved)
		: base(saved)
	{
		data = saved;
		missing.AddRange((data.Units ?? new List<string>()).Where((string n) => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.Ordinal));
	}

	private List<string> Names()
	{
		return (from n in units.Select((SavedUnit u) => u.UniqueName).Concat(missing)
			where !string.IsNullOrWhiteSpace(n)
			select n).Distinct(StringComparer.Ordinal).ToList();
	}

	public override void Load(MissionLookups lookups)
	{
		
		List<string> list = Names();
		units.Clear();
		missing.Clear();
		foreach (string item in list)
		{
			if (lookups.SavedUnits.TryGetValue(item, out var value) && value != null)
			{
				units.Add(value);
			}
			else
			{
				missing.Add(item);
			}
		}
	}

	public override void Save()
	{
		base.Save();
		data.Units = Names();
	}

	public override void DuplicateFrom(Outcome source)
	{
		base.DuplicateFrom(source);
		if (source is ChangeFactionOutcome changeFactionOutcome && changeFactionOutcome != this)
		{
			data.DestinationFaction = changeFactionOutcome.data.DestinationFaction;
			units.Clear();
			units.AddRange(changeFactionOutcome.units);
			missing.Clear();
			missing.AddRange(changeFactionOutcome.missing);
			data.Units = Names();
		}
	}

	public override void ReferenceDestroyed(ISaveableReference reference)
	{
		base.ReferenceDestroyed(reference);
		if (reference is SavedUnit savedUnit && units.Remove(savedUnit) && !missing.Contains(savedUnit.UniqueName))
		{
			missing.Add(savedUnit.UniqueName);
		}
	}

	public override void ReferenceReplaced(ISaveableReference previous, ISaveableReference replacement)
	{
		base.ReferenceReplaced(previous, replacement);
		if (!(previous is SavedUnit savedUnit))
		{
			return;
		}
		bool flag = units.Remove(savedUnit);
		if (!(missing.Remove(savedUnit.UniqueName) || flag))
		{
			return;
		}
		if (replacement is SavedUnit savedUnit2)
		{
			missing.Remove(savedUnit2.UniqueName);
			if (!units.Contains(savedUnit2))
			{
				units.Add(savedUnit2);
			}
		}
		else if (!missing.Contains(savedUnit.UniqueName))
		{
			missing.Add(savedUnit.UniqueName);
		}
	}

	public override void DrawData(DataDrawer drawer)
	{
		drawer.DrawHeader("Units to change", 8, 3);
		ReferenceList referenceList = drawer.DrawList(200, "Unit", "Select unit", units, (SavedUnit u) => u.ToUIString(), (SavedUnit u) => u.ToUIString(), AllUnits);
		referenceList.ItemAdded += delegate(ISaveableReference unit)
		{
			missing.Remove(unit.UniqueName);
		};
		referenceList.ItemRemoved += delegate(ISaveableReference unit)
		{
			missing.Remove(unit.UniqueName);
		};
		List<string> names = new List<string> { "" };
		names.AddRange(from n in (from f in FactionRegistry.factions
				where f != null && !string.IsNullOrEmpty(f.factionName)
				select f.factionName).Distinct(StringComparer.Ordinal)
			orderby n
			select n);
		if (!string.IsNullOrEmpty(data.DestinationFaction) && !names.Contains(data.DestinationFaction))
		{
			names.Add(data.DestinationFaction);
		}
		List<string> options = names.Select((string n) => (!string.IsNullOrEmpty(n)) ? n : "(Choose destination faction)").ToList();
		drawer.DrawDropdown("Destination faction", options, Math.Max(0, names.IndexOf(data.DestinationFaction)), delegate(int index)
		{
			data.DestinationFaction = names[index];
			drawer.InvokeAfterEdit();
		});
		if (units.Count == 0)
		{
			EditorLayout.Warning(drawer, "Select at least one unit.");
		}
		if (string.IsNullOrEmpty(data.DestinationFaction))
		{
			EditorLayout.Warning(drawer, "Choose a destination faction.");
		}
		else if (!FactionRegistry.factions.Any((Faction f) => f != null && f.factionName == data.DestinationFaction))
		{
			EditorLayout.Warning(drawer, "Destination faction is not loaded: " + data.DestinationFaction);
		}
		if (missing.Count > 0)
		{
			EditorLayout.Warning(drawer, "Missing unit references: " + string.Join(", ", missing) + ". They are preserved when saving.");
			ValueWrapperBool valueWrapperBool = new ValueWrapperBool(value: false);
			valueWrapperBool.RegisterOnChange(this, delegate(bool value)
			{
				if (value)
				{
					missing.Clear();
					drawer.InvokeAfterEdit();
				}
			});
			EditorLayout.Field(drawer, drawer.Prefabs.BoolFieldPrefab).Setup("Remove missing references", valueWrapperBool);
			drawer.TrackChanges(valueWrapperBool);
		}
		EditorLayout.Label(drawer, "Transfers spawned, active AI units and buildings when this outcome fires. Player-occupied aircraft and unavailable units are skipped; see Trigger History for results.");
		EditorLayout.Label(drawer, "For airbase ownership, also use the native Modify Airbase outcome. Select a named neutral faction for neutral units.");
	}

	private static IEnumerable<SavedUnit> AllUnits()
	{
		List<SavedUnit> list = new List<SavedUnit>();
		MissionManager.GetAllSavedUnitsNonAlloc(MissionManager.CurrentMission, list, includeBuiltIn: true);
		return list.Where((SavedUnit u) => u != null && !string.IsNullOrWhiteSpace(u.UniqueName)).Distinct();
	}

	public override void Complete(Objective objective)
	{
		NetworkManagerNuclearOption i = NetworkManagerNuclearOption.i;
		if (i == null || i.Server == null || !i.Server.Active)
		{
			return;
		}
		FactionHQ value = null;
		if (!string.IsNullOrWhiteSpace(data.DestinationFaction))
		{
			Faction faction = FactionRegistry.FactionFromName(data.DestinationFaction);
			if (faction != null)
			{
				FactionRegistry.HQLookup.TryGetValue(faction, out value);
			}
		}
		if (value == null)
		{
			Report(objective, "Destination faction is unavailable: " + data.DestinationFaction, warning: true);
			return;
		}
		if (units.Count == 0 && missing.Count == 0)
		{
			Report(objective, "No units selected.", warning: true);
			return;
		}
		foreach (string item in missing)
		{
			Report(objective, item + ": Missing unit reference.", warning: true);
		}
		SavedUnit[] array = units.ToArray();
		foreach (SavedUnit savedUnit in array)
		{
			Unit unit = savedUnit.Unit;
			FactionTransferResult factionTransferResult = FactionTransfer.Apply((unit == null) ? null : new LiveFactionTransferTarget(unit), value);
			Report(objective, savedUnit.UniqueName + " -> " + data.DestinationFaction + ": " + factionTransferResult.Status.ToString() + ". " + factionTransferResult.Detail, factionTransferResult.Status != FactionTransferStatus.Transferred && factionTransferResult.Status != FactionTransferStatus.AlreadyOwned);
		}
	}

	private void Report(Objective objective, string details, bool warning)
	{
		if (Plugin.Instance != null)
		{
			Plugin.Instance.ReportFactionTransfer(data.UniqueName, details, warning);
		}
		Plugin.Guard(delegate
		{
			TriggerHistoryPanel.Instance?.Record(warning ? TriggerEventKind.Error : TriggerEventKind.Result, data.UniqueName, "Change Unit Faction", objective?.SavedObjective.UniqueName ?? "", details, objective);
		});
	}

	public override void AddPins(NuclearOption.NodeGraph.GraphNodeData data) { }
}
