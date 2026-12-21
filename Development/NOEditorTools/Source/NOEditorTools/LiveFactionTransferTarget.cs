using System;
using System.Linq;
using System.Reflection;

namespace NOEditorTools;

internal sealed class LiveFactionTransferTarget : IFactionTransferTarget<FactionHQ>
{
	private readonly Unit unit;

	public bool IsServer => unit.IsServer;

	public bool IsHost => unit.IsHost;

	public bool IsReady
	{
		get
		{
			if (unit != null && !unit.disabled && unit.unitState == Unit.UnitState.Active)
			{
				return unit.gameObject.activeInHierarchy;
			}
			return false;
		}
	}

	public bool IsPlayerControlled
	{
		get
		{
			Aircraft aircraft = unit as Aircraft;
			if (aircraft != null)
			{
				if (!(aircraft.Player != null))
				{
					if (aircraft.pilots != null)
					{
						return aircraft.pilots.Any((Pilot p) => p != null && p.playerControlled);
					}
					return false;
				}
				return true;
			}
			return false;
		}
	}

	public FactionHQ Faction
	{
		get
		{
			return unit.NetworkHQ;
		}
		set
		{
			unit.NetworkHQ = value;
		}
	}

	internal LiveFactionTransferTarget(Unit value)
	{
		unit = value;
	}

	public void FactionChanged(FactionHQ previous, FactionHQ destination)
	{
		unit.HQChanged(previous, destination);
	}

	public void ClearCombatTargets()
	{
		unit.ClearWeaponStates();
		if (unit.weaponStations != null)
		{
			foreach (WeaponStation weaponStation in unit.weaponStations)
			{
				if (weaponStation != null)
				{
					weaponStation.SetStationTargets(ReadOnlySpan<PersistentID>.Empty);
					unit.RpcSetStationTargets(weaponStation.Number, ReadOnlySpan<PersistentID>.Empty);
				}
			}
		}
		Aircraft aircraft = unit as Aircraft;
		if (aircraft == null)
		{
			return;
		}
		if (aircraft.weaponManager != null)
		{
			aircraft.weaponManager.ClearTargetList();
		}
		if (aircraft.pilots == null)
		{
			return;
		}
		Pilot[] pilots = aircraft.pilots;
		foreach (Pilot pilot in pilots)
		{
			if (!(pilot == null) && !pilot.playerControlled)
			{
				pilot.SetPrimaryTarget(null);
				ClearField(pilot.AICombatState, "currentTarget");
				ClearField(pilot.AICombatState, "currentTargetTracking");
				ClearField(pilot.AIHeloCombatState, "currentTarget");
				RefreshThreats(pilot.AICombatState);
				RefreshThreats(pilot.AIHeloCombatState);
				if (pilot.currentState is AIPilotCombatModes || pilot.currentState is AIHeloCombatState)
				{
					typeof(PilotBaseState).GetMethod("FindNearestAirbase", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(pilot.currentState, null);
				}
			}
		}
	}

	private void RefreshThreats(PilotBaseState state)
	{
		if (state != null)
		{
			FieldInfo field = typeof(PilotBaseState).GetField("threatVector", BindingFlags.Instance | BindingFlags.NonPublic);
			if (field == null)
			{
				throw new MissingFieldException(typeof(PilotBaseState).Name, "threatVector");
			}
			if (field.GetValue(state) != null)
			{
				field.SetValue(state, new ThreatVector(unit));
			}
		}
	}

	private static void ClearField(object instance, string name)
	{
		if (instance != null)
		{
			FieldInfo field = instance.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic);
			if (field == null)
			{
				throw new MissingFieldException(instance.GetType().Name, name);
			}
			field.SetValue(instance, null);
		}
	}
}
