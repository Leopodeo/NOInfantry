using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOEditorTools.Transport;

public static class TransportEvidence
{
	private sealed class MountRecord
	{
		public CarriedUnit Mount;

		public Aircraft Carrier;

		public UnitDefinition Definition;

		public GlobalPosition Origin;

		public bool Fired;
	}

	private static readonly Dictionary<int, CargoEvidence> records = new Dictionary<int, CargoEvidence>();

	private static readonly Dictionary<int, MountRecord> mounts = new Dictionary<int, MountRecord>();

	private static readonly List<ITransportEvidenceProvider> extensions = new List<ITransportEvidenceProvider>();

	public static void Register(ITransportEvidenceProvider provider)
	{
		if (provider != null && !extensions.Contains(provider))
		{
			extensions.Add(provider);
		}
	}

	public static void Unregister(ITransportEvidenceProvider provider)
	{
		extensions.Remove(provider);
	}

	internal static void Clear()
	{
		records.Clear();
		mounts.Clear();
	}

	internal static void Mounted(CarriedUnit mount, Aircraft carrier)
	{
		if (!(mount == null) && !(carrier == null) && !(mount.GetDefinition() == null))
		{
			mounts[mount.GetInstanceID()] = new MountRecord
			{
				Mount = mount,
				Carrier = carrier,
				Definition = mount.GetDefinition(),
				Origin = carrier.transform.position.ToGlobalPosition()
			};
		}
	}

	internal static void Fired(CarriedUnit mount)
	{
		if (mounts.TryGetValue(mount.GetInstanceID(), out var value))
		{
			value.Fired = true;
		}
	}

	internal static void Spawned(Unit payload, UnitDefinition definition, Unit owner)
	{
		if (!(payload == null) && !(owner == null) && !(payload is Building))
		{
			MountRecord mountRecord = mounts.Values.FirstOrDefault((MountRecord m) => m.Fired && m.Carrier == owner && m.Definition == definition);
			if (mountRecord != null)
			{
				mounts.Remove(mountRecord.Mount.GetInstanceID());
				records[payload.GetInstanceID()] = new CargoEvidence
				{
					Payload = payload,
					Carrier = owner,
					Method = TransportMode.AircraftCargoDelivery,
					Origin = mountRecord.Origin,
					TransportTime = Time.time,
					Released = true,
					CarrierName = ((owner.SavedUnit != null) ? owner.SavedUnit.UniqueName : owner.UniqueName),
					CarrierFaction = ((owner.NetworkHQ != null) ? owner.NetworkHQ.faction.factionName : "")
				};
			}
		}
	}

	internal static void Sling(Unit payload, Aircraft carrier, bool attached)
	{
		if (!(payload == null) && !(carrier == null) && !(payload is Building))
		{
			CargoEvidence value;
			if (attached)
			{
				records[payload.GetInstanceID()] = new CargoEvidence
				{
					Payload = payload,
					Carrier = carrier,
					Method = TransportMode.SlingloadDelivery,
					Origin = payload.transform.position.ToGlobalPosition(),
					TransportTime = Time.time,
					Released = false
				};
			}
			else if (records.TryGetValue(payload.GetInstanceID(), out value))
			{
				value.Released = true;
			}
		}
	}

	public static bool TryObserve(Unit payload, out CargoEvidence evidence)
	{
		foreach (ITransportEvidenceProvider extension in extensions)
		{
			if (extension.TryObserve(payload, out evidence))
			{
				return true;
			}
		}
		if (records.TryGetValue(payload.GetInstanceID(), out evidence) && evidence.Payload == payload)
		{
			return true;
		}
		if (payload.IsSlung())
		{
			evidence = new CargoEvidence
			{
				Payload = payload,
				Method = TransportMode.SlingloadDelivery,
				Origin = payload.transform.position.ToGlobalPosition(),
				TransportTime = Time.time,
				Released = false
			};
			records[payload.GetInstanceID()] = evidence;
			return true;
		}
		evidence = null;
		return false;
	}

	internal static IEnumerable<CargoEvidence> ReleasedAfter(float since)
	{
		return (from r in records.Values.Where((CargoEvidence r) => r.Payload != null && r.Method == TransportMode.AircraftCargoDelivery && r.TransportTime >= since).Concat(extensions.OfType<ITransportCargoSource>().SelectMany((ITransportCargoSource p) => p.ReleasedCargoSince(since)))
			where r != null && r.Payload != null && r.TransportTime >= since
			select r).ToArray();
	}
}
