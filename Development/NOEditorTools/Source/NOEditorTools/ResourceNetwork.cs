using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Mirage;
using Mirage.Serialization;
using NuclearOption.Networking;
using UnityEngine;

namespace NOEditorTools;

internal static class ResourceNetwork
{
	private sealed class State
	{
		internal uint NetId;

		internal uint Revision;

		internal bool Ammo;

		internal bool Fuel;

		internal ResourceRevisionGate Received = new ResourceRevisionGate();
	}

	private sealed class Pending
	{
		internal ResourceFrame Frame;

		internal float Expires;
	}

	private static ConditionalWeakTable<Unit, State> states = new ConditionalWeakTable<Unit, State>();

	private static ConditionalWeakTable<Unit, State> received = new ConditionalWeakTable<Unit, State>();

	private static readonly Dictionary<uint, Pending> pending = new Dictionary<uint, Pending>();

	private static MessageHandler serverHandler;

	private static MessageHandler clientHandler;

	private static float nextPump;

	internal static void RegisterCodecs()
	{
		Writer<ResourceFrame>.Write = ResourceFrameCodec.Write;
		Reader<ResourceFrame>.Read = ResourceFrameCodec.Read;
		Writer<ResourceSnapshotRequest>.Write = delegate(NetworkWriter w, ResourceSnapshotRequest request)
		{
			w.WriteUInt32(request.NetId);
		};
		Reader<ResourceSnapshotRequest>.Read = (NetworkReader r) => new ResourceSnapshotRequest
		{
			NetId = r.ReadUInt32()
		};
		MessagePacker.RegisterMessage<ResourceFrame>();
		MessagePacker.RegisterMessage<ResourceSnapshotRequest>();
	}

	internal static void Bind(bool force = false)
	{
		if (!NetworkManagerNuclearOption.IsLoaded)
		{
			return;
		}
		NetworkManagerNuclearOption i = NetworkManagerNuclearOption.i;
		MessageHandler messageHandler = i.Server?.MessageHandler;
		MessageHandler messageHandler2 = i.Client?.MessageHandler;
		if (messageHandler != null && (force || messageHandler != serverHandler))
		{
			messageHandler.RegisterHandler<ResourceSnapshotRequest>(Request, allowUnauthenticated: false);
			serverHandler = messageHandler;
		}
		if (messageHandler2 != null && (force || messageHandler2 != clientHandler))
		{
			messageHandler2.RegisterHandler(delegate(INetworkPlayer sender, ResourceFrame frame)
			{
				Receive(frame);
			}, allowUnauthenticated: false);
			clientHandler = messageHandler2;
		}
	}

	internal static void Publish(Unit unit, bool ammunition, bool fuel)
	{
		if (unit.IsServer && unit.NetId != 0)
		{
			Bind();
			State orCreateValue = states.GetOrCreateValue(unit);
			if (orCreateValue.NetId != unit.NetId)
			{
				orCreateValue.NetId = unit.NetId;
				orCreateValue.Revision = 0u;
				orCreateValue.Ammo = (orCreateValue.Fuel = false);
			}
			orCreateValue.Revision++;
			if (orCreateValue.Revision == 0)
			{
				orCreateValue.Revision++;
			}
			orCreateValue.Ammo |= ammunition;
			orCreateValue.Fuel |= fuel;
			NetworkManagerNuclearOption.i.Server.SendToObservers(unit.Identity, Capture(unit, new State
			{
				Revision = orCreateValue.Revision,
				Ammo = ammunition,
				Fuel = fuel
			}), excludeLocalPlayer: true, excludeOwner: false);
		}
	}

	private static ResourceFrame Capture(Unit unit, State state)
	{
		Aircraft aircraft = unit as Aircraft;
		return new ResourceFrame
		{
			NetId = unit.NetId,
			Revision = state.Revision,
			Fuel = ((!state.Fuel || !(aircraft != null)) ? (-1f) : (unit.LocalSim ? aircraft.GetFuelLevel() : aircraft.NetworkfuelLevel)),
			Stations = ((!state.Ammo || unit.weaponStations == null) ? new ResourceStationFrame[0] : (from s in unit.weaponStations
				where s != null && s.Weapons != null && s.Weapons.Any(ResourceAdapter.Supported)
				select new ResourceStationFrame
				{
					Number = s.Number,
					Layout = ResourceAdapter.Layout(s),
					Ammo = s.Weapons.Select((Weapon w) => (!ResourceAdapter.Supported(w)) ? (-1) : Math.Min(ResourceAdapter.Capacity(w), Math.Max(0, w.GetAmmoTotal()))).ToArray()
				}).ToArray())
		};
	}

	private static void Request(INetworkPlayer sender, ResourceSnapshotRequest request)
	{
		NetworkManagerNuclearOption i = NetworkManagerNuclearOption.i;
		if (i.Server.Active && i.Server.World.TryGetIdentity(request.NetId, out var identity) && identity.observers.Contains(sender))
		{
			Unit component = identity.GetComponent<Unit>();
			if (!(component == null) && states.TryGetValue(component, out var value) && value.NetId == component.NetId)
			{
				i.Server.SendToMany((IReadOnlyList<INetworkPlayer>)new INetworkPlayer[1] { sender }, Capture(component, value), excludeLocalPlayer: true, Channel.Reliable);
			}
		}
	}

	private static void Receive(ResourceFrame frame)
	{
		ResourceFrameCodec.Validate(frame);
		if ((pending.Count < 4096 || pending.ContainsKey(frame.NetId)) && (!pending.TryGetValue(frame.NetId, out var value) || frame.Revision > value.Frame.Revision))
		{
			pending[frame.NetId] = new Pending
			{
				Frame = frame,
				Expires = Time.unscaledTime + 20f
			};
		}
	}

	internal static void Initialized(Unit unit)
	{
		if (!unit.IsServer && unit.NetId != 0 && NetworkManagerNuclearOption.IsLoaded)
		{
			Bind();
			NetworkClient client = NetworkManagerNuclearOption.i.Client;
			if (client != null && client.IsConnected)
			{
				client.Send(new ResourceSnapshotRequest
				{
					NetId = unit.NetId
				});
			}
		}
	}

	internal static void Pump()
	{
		if (Time.unscaledTime < nextPump)
		{
			return;
		}
		nextPump = Time.unscaledTime + 0.2f;
		Bind();
		if (!NetworkManagerNuclearOption.IsLoaded)
		{
			return;
		}
		NetworkClient client = NetworkManagerNuclearOption.i.Client;
		if (client == null || !client.IsConnected)
		{
			pending.Clear();
			return;
		}
		KeyValuePair<uint, Pending>[] array = pending.ToArray();
		for (int i = 0; i < array.Length; i++)
		{
			KeyValuePair<uint, Pending> keyValuePair = array[i];
			if (client.World.TryGetIdentity(keyValuePair.Key, out var identity))
			{
				Unit component = identity.GetComponent<Unit>();
				if (component != null && Ready(component, keyValuePair.Value.Frame))
				{
					try
					{
						Apply(component, keyValuePair.Value.Frame);
					}
					catch (Exception ex)
					{
						Plugin.ResourceLog("Resource sync failed for unit " + keyValuePair.Key + ": " + ex.GetBaseException().Message, warning: true);
					}
					pending.Remove(keyValuePair.Key);
					continue;
				}
			}
			if (Time.unscaledTime >= keyValuePair.Value.Expires)
			{
				pending.Remove(keyValuePair.Key);
				Plugin.ResourceLog("Resource sync expired for unit " + keyValuePair.Key + "; check matching mod/loadouts on clients.", warning: true);
			}
		}
	}

	private static bool Ready(Unit unit, ResourceFrame frame)
	{
		if (unit.IsServer)
		{
			return true;
		}
		if (unit.unitState != Unit.UnitState.Active || unit.weaponStations == null)
		{
			return false;
		}
		ResourceStationFrame[] stations = frame.Stations;
		foreach (ResourceStationFrame entry in stations)
		{
			WeaponStation weaponStation = unit.weaponStations.FirstOrDefault((WeaponStation s) => s.Number == entry.Number);
			if (weaponStation == null || weaponStation.Weapons.Count != entry.Ammo.Length || ResourceAdapter.Layout(weaponStation) != entry.Layout)
			{
				return false;
			}
			for (int num = 0; num < entry.Ammo.Length; num++)
			{
				if (entry.Ammo[num] >= 0 && (!ResourceAdapter.Supported(weaponStation.Weapons[num]) || entry.Ammo[num] > ResourceAdapter.Capacity(weaponStation.Weapons[num])))
				{
					return false;
				}
			}
		}
		return true;
	}

	private static void Apply(Unit unit, ResourceFrame frame)
	{
		if (unit.IsServer || !received.GetOrCreateValue(unit).Received.Accept(unit.NetId, frame.Revision))
		{
			return;
		}
		ResourceStationFrame[] stations = frame.Stations;
		foreach (ResourceStationFrame entry in stations)
		{
			WeaponStation weaponStation = unit.weaponStations.First((WeaponStation s) => s.Number == entry.Number);
			for (int num = 0; num < entry.Ammo.Length; num++)
			{
				if (entry.Ammo[num] >= 0)
				{
					ResourceAdapter.SetWeapon(weaponStation.Weapons[num], weaponStation, entry.Ammo[num]);
				}
			}
			weaponStation.AccountAmmo();
			weaponStation.Updated();
		}
		Aircraft aircraft = unit as Aircraft;
		if (frame.Fuel >= 0f && aircraft != null)
		{
			ResourceAdapter.SetFuel(aircraft, frame.Fuel);
		}
	}

	internal static void Reset()
	{
		pending.Clear();
		states = new ConditionalWeakTable<Unit, State>();
		received = new ConditionalWeakTable<Unit, State>();
	}

	internal static void Dispose()
	{
		serverHandler?.UnregisterHandler<ResourceSnapshotRequest>();
		clientHandler?.UnregisterHandler<ResourceFrame>();
		serverHandler = (clientHandler = null);
		Reset();
	}
}
