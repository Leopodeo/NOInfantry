using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.MissionEditorScripts;
using NuclearOption.Networking;
using NuclearOption.SavedMission;

namespace NOEditorTools;

public sealed class RearmOutcome : Outcome
{
	private readonly RearmSavedOutcome data;

	private readonly List<SavedUnit> units = new List<SavedUnit>();

	private readonly List<string> missing = new List<string>();

	public RearmOutcome(RearmSavedOutcome saved)
		: base(saved)
	{
		data = saved;
		missing.AddRange((saved.Units ?? new List<string>()).Where((string n) => !string.IsNullOrWhiteSpace(n)).Distinct(StringComparer.Ordinal));
	}

	private List<string> Names()
	{
		return units.Select((SavedUnit u) => u.UniqueName).Concat(missing).Distinct(StringComparer.Ordinal)
			.ToList();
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
		if (source is RearmOutcome rearmOutcome && rearmOutcome != this)
		{
			data.Rearm = rearmOutcome.data.Rearm;
			data.Refuel = rearmOutcome.data.Refuel;
			units.Clear();
			units.AddRange(rearmOutcome.units);
			missing.Clear();
			missing.AddRange(rearmOutcome.missing);
			Save();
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
		else
		{
			missing.Add(savedUnit.UniqueName);
		}
	}

	public override void DrawData(DataDrawer drawer)
	{
		drawer.DrawHeader("Units to service", 8, 3);
		ReferenceList referenceList = drawer.DrawList(200, "Unit", "Select unit", units, (SavedUnit u) => u.ToUIString(), (SavedUnit u) => u.ToUIString(), AllUnits);
		referenceList.ItemAdded += delegate(ISaveableReference unit)
		{
			missing.Remove(unit.UniqueName);
		};
		referenceList.ItemRemoved += delegate(ISaveableReference unit)
		{
			missing.Remove(unit.UniqueName);
		};
		Flag(drawer, "Rearm installed weapons", data.Rearm, delegate(bool value)
		{
			data.Rearm = value;
		});
		Flag(drawer, "Refuel aircraft", data.Refuel, delegate(bool value)
		{
			data.Refuel = value;
		});
		if (units.Count == 0)
		{
			EditorLayout.Warning(drawer, "Select at least one unit.");
		}
		if (!data.Rearm && !data.Refuel)
		{
			EditorLayout.Warning(drawer, "Enable rearming or refuelling.");
		}
		if (missing.Count > 0)
		{
			EditorLayout.Warning(drawer, "Missing unit references: " + string.Join(", ", missing));
			Flag(drawer, "Remove missing references", initial: false, delegate(bool value)
			{
				if (value)
				{
					missing.Clear();
					drawer.InvokeAfterEdit();
				}
			});
		}
		EditorLayout.Label(drawer, "Instant scripted refill, without a supply vehicle or supply charge. Keeps the installed loadout. Supports active player and AI units; unavailable units are reported in F7 history.");
		EditorLayout.Label(drawer, "Guns, launchers and mounted missiles/bombs are rearmed. Cargo, equipment and countermeasures are unchanged. Refuelling does not repair fuel leaks.");
	}

	private static void Flag(DataDrawer drawer, string label, bool initial, Action<bool> set)
	{
		ValueWrapperBool valueWrapperBool = new ValueWrapperBool(initial);
		valueWrapperBool.RegisterOnChange(drawer, delegate(bool value)
		{
			set(value);
		});
		EditorLayout.Field(drawer, drawer.Prefabs.BoolFieldPrefab).Setup(label, valueWrapperBool);
		drawer.TrackChanges(valueWrapperBool);
	}

	private static IEnumerable<SavedUnit> AllUnits()
	{
		List<SavedUnit> list = new List<SavedUnit>();
		MissionManager.GetAllSavedUnitsNonAlloc(MissionManager.CurrentMission, list, includeBuiltIn: true);
		return list.Where((SavedUnit u) => u != null && !string.IsNullOrWhiteSpace(u.UniqueName)).Distinct();
	}

	public override void Complete(Objective objective)
	{
		if (!NetworkManagerNuclearOption.IsLoaded || !NetworkManagerNuclearOption.i.Server.Active)
		{
			return;
		}
		if (!data.Rearm && !data.Refuel)
		{
			ResourceIntegration.Report(data.UniqueName, "Neither rearm nor refuel is enabled.", warning: true, objective);
			return;
		}
		if (units.Count == 0 && missing.Count == 0)
		{
			ResourceIntegration.Report(data.UniqueName, "No units selected.", warning: true, objective);
		}
		foreach (string item in missing)
		{
			ResourceIntegration.Report(data.UniqueName, item + ": missing unit reference.", warning: true, objective);
		}
		SavedUnit[] array = units.ToArray();
		foreach (SavedUnit savedUnit in array)
		{
			bool flag = false;
			bool flag2 = false;
			Unit unit = savedUnit.Unit;
			if (unit == null || !unit.IsServer || unit.disabled || unit.unitState != Unit.UnitState.Active)
			{
				ResourceIntegration.Report(data.UniqueName, savedUnit.UniqueName + ": not spawned, disabled or inactive.", warning: true, objective);
				continue;
			}
			try
			{
				if (data.Rearm)
				{
					flag = ResourceIntegration.ApplyAmmo(unit, null, data.UniqueName, objective);
				}
				if (data.Refuel)
				{
					Aircraft aircraft = unit as Aircraft;
					if (aircraft == null || aircraft.GetFuelTanks().Count == 0)
					{
						if (!data.Rearm)
						{
							ResourceIntegration.Report(data.UniqueName, savedUnit.UniqueName + ": no aircraft fuel system.", warning: true, objective);
						}
					}
					else
					{
						flag2 = ResourceAdapter.SetFuel(aircraft, 1f);
						ResourceIntegration.Report(data.UniqueName, savedUnit.UniqueName + (flag2 ? ": fuel tanks refilled." : ": fuel leak prevents refuelling; repair the leak first."), !flag2, objective);
					}
				}
			}
			catch (Exception ex)
			{
				ResourceIntegration.Report(data.UniqueName, savedUnit.UniqueName + ": " + ex.GetBaseException().Message, warning: true, objective);
			}
			if (flag || flag2)
			{
				ResourceNetwork.Publish(unit, flag, flag2);
			}
		}
	}

	public override void AddPins(NuclearOption.NodeGraph.GraphNodeData data) { }
}
