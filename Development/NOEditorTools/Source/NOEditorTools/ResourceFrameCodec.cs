using System;
using System.Collections.Generic;
using System.Linq;
using Mirage.Serialization;

namespace NOEditorTools;

public static class ResourceFrameCodec
{
	public static void Write(NetworkWriter writer, ResourceFrame frame)
	{
		Validate(frame);
		writer.WriteByte(1);
		writer.WriteUInt32(frame.NetId);
		writer.WriteUInt32(frame.Revision);
		writer.WriteSingle(frame.Fuel);
		writer.WriteInt32(frame.Stations.Length);
		ResourceStationFrame[] stations = frame.Stations;
		foreach (ResourceStationFrame resourceStationFrame in stations)
		{
			writer.WriteInt32(resourceStationFrame.Number);
			writer.WriteInt32(resourceStationFrame.Layout);
			writer.WriteInt32(resourceStationFrame.Ammo.Length);
			int[] ammo = resourceStationFrame.Ammo;
			foreach (int value in ammo)
			{
				writer.WriteInt32(value);
			}
		}
	}

	public static ResourceFrame Read(NetworkReader reader)
	{
		if (reader.ReadByte() != 1)
		{
			throw new FormatException("Unsupported resource message version.");
		}
		ResourceFrame resourceFrame = new ResourceFrame
		{
			NetId = reader.ReadUInt32(),
			Revision = reader.ReadUInt32(),
			Fuel = reader.ReadSingle()
		};
		int num = reader.ReadInt32();
		if (num < 0 || num > 256)
		{
			throw new FormatException("Invalid station count.");
		}
		resourceFrame.Stations = new ResourceStationFrame[num];
		int num2 = 0;
		for (int i = 0; i < num; i++)
		{
			ResourceStationFrame resourceStationFrame = new ResourceStationFrame
			{
				Number = reader.ReadInt32(),
				Layout = reader.ReadInt32()
			};
			int num3 = reader.ReadInt32();
			num2 += num3;
			if (num3 < 0 || num3 > 4096 || num2 > 4096)
			{
				throw new FormatException("Invalid weapon count.");
			}
			resourceStationFrame.Ammo = new int[num3];
			for (int j = 0; j < num3; j++)
			{
				resourceStationFrame.Ammo[j] = reader.ReadInt32();
			}
			resourceFrame.Stations[i] = resourceStationFrame;
		}
		Validate(resourceFrame);
		return resourceFrame;
	}

	public static void Validate(ResourceFrame frame)
	{
		if (frame.NetId == 0 || frame.Revision == 0 || frame.Stations == null || frame.Stations.Length > 256 || float.IsNaN(frame.Fuel) || float.IsInfinity(frame.Fuel) || (frame.Fuel != -1f && (frame.Fuel < 0f || frame.Fuel > 1f)))
		{
			throw new FormatException("Invalid resource frame.");
		}
		HashSet<int> hashSet = new HashSet<int>();
		int num = 0;
		ResourceStationFrame[] stations = frame.Stations;
		foreach (ResourceStationFrame resourceStationFrame in stations)
		{
			if (resourceStationFrame == null || resourceStationFrame.Number < 0 || resourceStationFrame.Number > 255 || !hashSet.Add(resourceStationFrame.Number) || resourceStationFrame.Ammo == null || resourceStationFrame.Ammo.Length > 4096)
			{
				throw new FormatException("Invalid resource station.");
			}
			num += resourceStationFrame.Ammo.Length;
			if (num > 4096 || resourceStationFrame.Ammo.Any((int n) => n < -1))
			{
				throw new FormatException("Invalid resource ammunition.");
			}
		}
	}
}
