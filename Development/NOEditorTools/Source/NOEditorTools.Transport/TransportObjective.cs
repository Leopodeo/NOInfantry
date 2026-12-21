using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using Newtonsoft.Json;
using NuclearOption.MissionEditorScripts;
using NuclearOption.SavedMission;
using NuclearOption.SavedMission.Objectives;
using UnityEngine;

namespace NOEditorTools.Transport;

public sealed class TransportObjective : ReachWaypointsObjective, IObjectiveWithPosition
{
	private readonly TransportSavedObjective data;

	private readonly List<SavedUnit> targets = new List<SavedUnit>();

	private readonly List<SavedUnit> carriers = new List<SavedUnit>();

	private readonly Dictionary<int, GlobalPosition> origins = new Dictionary<int, GlobalPosition>();

	private readonly HashSet<int> acceptedSling = new HashSet<int>();

	private TransportTracker tracker = new TransportTracker();

	private float activated;

	private float nextSample;

	private int delivered;

	private int goal;

	private readonly HashSet<string> missingTargets = new HashSet<string>();

	private readonly HashSet<string> missingCarriers = new HashSet<string>();

	public override bool NeedsFaction => false;

	public override float CompletePercent
	{
		get
		{
			if (goal <= 0)
			{
				return 0f;
			}
			return Mathf.Clamp01((float)delivered / (float)goal);
		}
	}

	IReadOnlyList<ObjectivePosition> IObjectiveWithPosition.Positions
	{
		get
		{
			var destinations = allItems.Select(w => w.ToObjectivePosition()).ToArray();
			if (Status != ObjectiveStatus.Running || data.Rules.Mode != TransportMode.MoveUnit) return destinations;
			var pickup = new List<ObjectivePosition>();
			foreach (var saved in targets)
			{
				var unit = saved.Unit;
				if (unit == null || unit.disabled || tracker.IsDelivered(unit.GetInstanceID())) continue;
				var pos = unit.transform.position.ToGlobalPosition();
				TransportEvidence.TryObserve(unit, out var evidence);
				bool aboard = unit.IsSlung() || unit.GetComponentInParent<Aircraft>() != null || (evidence != null && !evidence.Released && evidence.Carrier != null);
				bool atDestination = allItems.Any(w => { var delta = pos - w.GlobalPosition.Value; return delta.x * delta.x + delta.z * delta.z <= w.Range.Value * w.Range.Value && Mathf.Abs(delta.y) <= data.Rules.VerticalTolerance; });
				if (MoveUnitMarker.ShowPickup(aboard, atDestination)) pickup.Add(new ObjectivePosition(pos, null));
			}
			return pickup.Count > 0 ? pickup.ToArray() : destinations;
		}
	}

	public TransportObjective(TransportSavedObjective saved)
		: base(saved)
	{
		data = saved;
		allItems = new List<Waypoint>();
	}

	public override void Load(MissionLookups lookups)
	{
		base.Load(lookups);
		if (data.Rules == null)
		{
			throw new InvalidOperationException("Transport objective has no delivery rules.");
		}
		if (data.TargetUnits == null || data.CarrierUnits == null)
		{
			throw new InvalidOperationException("Transport objective has invalid unit lists.");
		}
		targets.Clear();
		carriers.Clear();
		missingTargets.Clear();
		missingCarriers.Clear();
		Resolve(data.TargetUnits, targets, missingTargets, lookups);
		Resolve(data.CarrierUnits, carriers, missingCarriers, lookups);
	}

	private void Resolve(List<string> names, List<SavedUnit> output, HashSet<string> missing, MissionLookups lookups)
	{
		foreach (string item in names.Distinct())
		{
			if (lookups.SavedUnits.TryGetValue(item, out var value) && !(value is SavedBuilding))
			{
				output.Add(value);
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
		data.TargetUnits = targets.Select((SavedUnit t) => t.UniqueName).Concat(missingTargets).Distinct()
			.ToList();
		data.CarrierUnits = carriers.Select((SavedUnit t) => t.UniqueName).Concat(missingCarriers).Distinct()
			.ToList();
	}

	public override void DuplicateFrom(Objective source)
	{
		base.DuplicateFrom(source);
		if (source is TransportObjective transportObjective)
		{
			data.Rules = JsonConvert.DeserializeObject<TransportRules>(JsonConvert.SerializeObject(transportObjective.data.Rules));
			data.PayloadType = transportObjective.data.PayloadType;
			targets.Clear();
			targets.AddRange(transportObjective.targets);
			carriers.Clear();
			carriers.AddRange(transportObjective.carriers);
			missingTargets.Clear();
			missingTargets.UnionWith(transportObjective.missingTargets);
			missingCarriers.Clear();
			missingCarriers.UnionWith(transportObjective.missingCarriers);
			data.TargetUnits = new List<string>(transportObjective.data.TargetUnits);
			data.CarrierUnits = new List<string>(transportObjective.data.CarrierUnits);
		}
	}

	protected override void DataReferenceDestroyed(ISaveableReference reference)
	{
		base.DataReferenceDestroyed(reference);
		SavedUnit savedUnit = reference as SavedUnit;
		if (savedUnit != null && targets.Remove(savedUnit))
		{
			missingTargets.Add(savedUnit.UniqueName);
		}
		if (savedUnit != null && carriers.Remove(savedUnit))
		{
			missingCarriers.Add(savedUnit.UniqueName);
		}
	}

	public override void OnStart()
	{
		tracker = new TransportTracker();
		origins.Clear();
		acceptedSling.Clear();
		delivered = 0;
		activated = Time.time;
		nextSample = activated;
		goal = data.Rules.Goal(targets.Count);
		foreach (SavedUnit target in targets)
		{
			if (target.Unit != null)
			{
				origins[target.Unit.GetInstanceID()] = target.Unit.transform.position.ToGlobalPosition();
				if (target.Unit.IsSlung())
				{
					acceptedSling.Add(target.Unit.GetInstanceID());
				}
			}
		}
		if (MissionManager != null)
		{
			MissionManager.UpdateNetworkData(this, new List<int>
			{
				delivered,
				Math.Max(1, goal)
			});
		}
	}

	public override void ClientOnlyUpdate()
	{
	}

	public override void ReceiveNetworkData(List<int> values)
	{
		if (values != null && values.Count >= 2)
		{
			delivered = Math.Max(0, values[0]);
			goal = Math.Max(1, values[1]);
		}
	}

	private string ConfigurationError()
	{
		HashSet<string> hashSet = ((data.Rules.Mode == TransportMode.AircraftCargoDelivery) ? missingCarriers : missingTargets);
		string text = ((hashSet.Count > 0) ? ("Missing or unsupported unit references: " + string.Join(", ", hashSet) + ". Edit this unit selection to repair it.") : data.Rules.Validate(targets.Count, allItems.Count));
		if (text != null)
		{
			return text;
		}
		if (allItems.Any((Waypoint w) => !Finite(w.Range.Value) || w.Range.Value <= 0f || !FinitePosition(w.GlobalPosition.Value)))
		{
			return "Destination positions must be finite and radii greater than zero.";
		}
		if (data.Rules.Mode == TransportMode.AircraftCargoDelivery && string.IsNullOrWhiteSpace(data.PayloadType))
		{
			return "Select a cargo payload type.";
		}
		return null;
	}

	private static bool Finite(float n)
	{
		if (!float.IsNaN(n))
		{
			return !float.IsInfinity(n);
		}
		return false;
	}

	private static bool FinitePosition(GlobalPosition p)
	{
		if (Finite(p.x) && Finite(p.y))
		{
			return Finite(p.z);
		}
		return false;
	}

	public override bool UpdateAndCheck()
	{
		if (Time.time < nextSample)
		{
			return false;
		}
		nextSample = Time.time + 0.2f;
		if (ConfigurationError() != null)
		{
			return false;
		}
		List<CargoObservation> list = new List<CargoObservation>();
		if (data.Rules.Mode == TransportMode.AircraftCargoDelivery)
		{
			foreach (CargoEvidence evidence in TransportEvidence.ReleasedAfter(activated))
			{
				Unit payload = evidence.Payload;
				if (!(payload.definition == null) && !(payload.definition.jsonKey != data.PayloadType) && (carriers.Count <= 0 || carriers.Any((SavedUnit c) => c.UniqueName == evidence.CarrierName)) && (string.IsNullOrEmpty(data.Faction) || !(evidence.CarrierFaction != data.Faction)))
				{
					list.Add(Observe(payload, evidence));
				}
			}
		}
		else
		{
			foreach (SavedUnit target in targets)
			{
				if (!(target.Unit == null) && !(target.Unit is Building))
				{
					TransportEvidence.TryObserve(target.Unit, out var evidence2);
					list.Add(Observe(target.Unit, evidence2));
				}
			}
		}
		bool result = tracker.Evaluate(data.Rules, goal, list, Time.time);
		int num = delivered;
		delivered = tracker.DeliveredCount;
		if (num != delivered && MissionManager != null)
		{
			MissionManager.UpdateNetworkData(this, new List<int> { delivered, goal });
		}
		return result;
	}

	private CargoObservation Observe(Unit payload, CargoEvidence evidence)
	{
		GlobalPosition globalPosition = payload.transform.position.ToGlobalPosition();
		int instanceID = payload.GetInstanceID();
		if (!origins.TryGetValue(instanceID, out var value))
		{
			value = globalPosition;
			origins[instanceID] = value;
		}
		if (payload.IsSlung())
		{
			acceptedSling.Add(instanceID);
		}
		bool flag = evidence != null && (evidence.TransportTime >= activated || acceptedSling.Contains(instanceID));
		if (flag && data.Rules.Mode != TransportMode.MoveUnit)
		{
			value = evidence.Origin;
		}
		bool insideDestination = false;
		float num = float.PositiveInfinity;
		foreach (Waypoint allItem in allItems)
		{
			GlobalPosition value2 = allItem.GlobalPosition.Value;
			float num2 = globalPosition.x - value2.x;
			float num3 = globalPosition.z - value2.z;
			if (num2 * num2 + num3 * num3 <= allItem.Range.Value * allItem.Range.Value)
			{
				insideDestination = true;
				num = Mathf.Min(num, Mathf.Abs(globalPosition.y - value2.y));
			}
		}
		bool hasRequiredTransport = data.Rules.Mode == TransportMode.MoveUnit || (flag && evidence.Method == data.Rules.Mode);
		float speed = ((payload.rb != null) ? payload.rb.velocity.magnitude : Mathf.Abs(payload.speed));
		return new CargoObservation
		{
			Identity = instanceID,
			Alive = (!payload.disabled && payload.gameObject.activeInHierarchy),
			InsideDestination = insideDestination,
			VerticalError = num,
			Speed = speed,
			Travel = (globalPosition - value).magnitude,
			Released = (!payload.IsSlung() && payload.GetComponentInParent<Aircraft>() == null && (evidence?.Released ?? true)),
			HasRequiredTransport = hasRequiredTransport
		};
	}

	public override void DrawData(DataDrawer drawer)
	{
		List<string> options = new List<string> { "Move unit", "Slingload delivery", "Aircraft cargo delivery" };
		drawer.DrawDropdown("Transport mode", options, (int)data.Rules.Mode, delegate(int index)
		{
			data.Rules.Mode = (TransportMode)index;
			data.Rules.RequireReleased = index != 0;
			data.Rules.MaxSpeed = ((index != 0) ? 2 : 0);
			if (index == 2 && data.Rules.RequiredCount == 0)
			{
				data.Rules.RequiredCount = 1;
			}
			drawer.InvokeAfterEdit();
		});
		EditorLayout.Label(drawer, "Move/Sling: select units below. Aircraft cargo: choose payload type and optional carriers.");
		DrawUnits(drawer, "Units to move", targets);
		DrawUnits(drawer, "Allowed cargo carriers (empty = any)", carriers);
		List<UnitDefinition> list = (from d in Resources.FindObjectsOfTypeAll<UnitDefinition>()
			where d != null && !(d is BuildingDefinition) && d.unitPrefab != null && !string.IsNullOrEmpty(d.jsonKey)
			group d by d.jsonKey into g
			select g.First() into d
			orderby d.unitName
			select d).ToList();
		List<string> keys = new List<string> { "" };
		List<string> list2 = new List<string> { "(Choose aircraft cargo type)" };
		foreach (UnitDefinition item in list)
		{
			keys.Add(item.jsonKey);
			list2.Add(item.unitName + " [" + item.jsonKey + "]");
		}
		if (!keys.Contains(data.PayloadType))
		{
			keys.Add(data.PayloadType);
			list2.Add(data.PayloadType + " (not currently loaded)");
		}
		drawer.DrawDropdown("Aircraft payload", list2, Math.Max(0, keys.IndexOf(data.PayloadType)), delegate(int index)
		{
			data.PayloadType = keys[index];
		});
		ValueWrapperInt valueWrapperInt = new ValueWrapperInt(data.Rules.RequiredCount);
		valueWrapperInt.RegisterOnChange(this, delegate(int n)
		{
			data.Rules.RequiredCount = n;
		});
		EditorLayout.Field(drawer, drawer.Prefabs.FloatFieldPrefab).Setup("Required units (0 = all selected)", valueWrapperInt);
		drawer.TrackChanges(valueWrapperInt);
		Number(drawer, "Vertical tolerance (m)", data.Rules.VerticalTolerance, delegate(float n)
		{
			data.Rules.VerticalTolerance = n;
		});
		Number(drawer, "Max delivery speed (m/s; 0 = any)", data.Rules.MaxSpeed, delegate(float n)
		{
			data.Rules.MaxSpeed = n;
		});
		Number(drawer, "Settle time (s)", data.Rules.SettleSeconds, delegate(float n)
		{
			data.Rules.SettleSeconds = n;
		});
		Number(drawer, "Minimum movement (m)", data.Rules.MinimumTravel, delegate(float n)
		{
			data.Rules.MinimumTravel = n;
		});
		Flag(drawer, "Require released / unhooked", data.Rules.RequireReleased, delegate(bool b)
		{
			data.Rules.RequireReleased = b;
		});
		Flag(drawer, "Keep credit after delivery", data.Rules.CreditOnce, delegate(bool b)
		{
			data.Rules.CreditOnce = b;
		});
		drawer.DrawHeader("Delivery destinations (any zone qualifies)", 10, 5);
		EmptyDataList value = drawer.DrawList(240, allItems, delegate(int i, Waypoint waypoint, DataDrawer d)
		{
			EditorLayout.Field(d, d.Prefabs.VectorFieldPrefab).Setup("Destination", waypoint.GlobalPosition);
			EditorLayout.Field(d, d.Prefabs.FloatFieldPrefab).Setup("Radius (m)", waypoint.Range);
		}, () => new Waypoint(DefaultPosition(), 100f));
		AccessTools.Property(typeof(ReachWaypointsObjective), "DataList").SetValue(this, value, null);
		string text = ConfigurationError();
		if (text != null)
		{
			EditorLayout.Warning(drawer, text);
		}
		EditorLayout.Label(drawer, "Cargo must be alive. Delivery credit is per payload, never per carrier or waypoint crossing.");
	}

	private GlobalPosition DefaultPosition()
	{
		if (targets.Count > 0)
		{
			return targets[0].globalPosition;
		}
		return new GlobalPosition(0f, 0f, 0f);
	}

	private void DrawUnits(DataDrawer drawer, string title, List<SavedUnit> values)
	{
		drawer.DrawHeader(title, 8, 3);
		ReferenceList referenceList = drawer.DrawList(160, "Unit", "Select unit", values, (SavedUnit v) => v.ToUIString(), (SavedUnit v) => v.ToUIString(), () => AllMovableUnits());
		referenceList.ItemAdded += delegate
		{
			if (values == targets)
			{
				missingTargets.Clear();
			}
			else
			{
				missingCarriers.Clear();
			}
		};
		referenceList.ItemRemoved += delegate
		{
			if (values == targets)
			{
				missingTargets.Clear();
			}
			else
			{
				missingCarriers.Clear();
			}
		};
	}

	private static IEnumerable<SavedUnit> AllMovableUnits()
	{
		Mission currentMission = MissionManager.CurrentMission;
		List<SavedUnit> list = new List<SavedUnit>();
		MissionManager.GetAllSavedUnitsNonAlloc(currentMission, list, includeBuiltIn: true);
		return list.Where((SavedUnit s) => !(s is SavedBuilding));
	}

	private void Number(DataDrawer d, string title, float value, Action<float> change)
	{
		ValueWrapperFloat valueWrapperFloat = new ValueWrapperFloat(value);
		valueWrapperFloat.RegisterOnChange(this, delegate(float n)
		{
			change(n);
			d.InvokeAfterEdit();
		});
		EditorLayout.Field(d, d.Prefabs.FloatFieldPrefab).Setup(title, valueWrapperFloat);
		d.TrackChanges(valueWrapperFloat);
	}

	private void Flag(DataDrawer d, string title, bool value, Action<bool> change)
	{
		ValueWrapperBool valueWrapperBool = new ValueWrapperBool(value);
		valueWrapperBool.RegisterOnChange(this, delegate(bool b)
		{
			change(b);
			d.InvokeAfterEdit();
		});
		EditorLayout.Field(d, d.Prefabs.BoolFieldPrefab).Setup(title, valueWrapperBool);
		d.TrackChanges(valueWrapperBool);
	}
}
