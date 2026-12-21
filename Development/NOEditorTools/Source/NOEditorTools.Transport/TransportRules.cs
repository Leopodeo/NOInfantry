using System;

namespace NOEditorTools.Transport;

public sealed class TransportRules
{
	public TransportMode Mode;

	public int RequiredCount;

	public float VerticalTolerance = 25f;

	public float MaxSpeed;

	public float SettleSeconds = 2f;

	public float MinimumTravel = 5f;

	public bool RequireReleased;

	public bool CreditOnce = true;

	public string Validate(int selectedCount, int zoneCount)
	{
		if (!Enum.IsDefined(typeof(TransportMode), Mode))
		{
			return "Unknown transport mode.";
		}
		if (zoneCount < 1)
		{
			return "Add at least one destination.";
		}
		if (RequiredCount < 0)
		{
			return "Required count must be zero or greater.";
		}
		if (Mode == TransportMode.AircraftCargoDelivery && RequiredCount < 1)
		{
			return "Set the number of cargo items to deliver.";
		}
		if (Mode != TransportMode.AircraftCargoDelivery && selectedCount < 1)
		{
			return "Select at least one unit to move.";
		}
		if (Mode != TransportMode.AircraftCargoDelivery && RequiredCount > selectedCount)
		{
			return "Required count exceeds selected units.";
		}
		float[] array = new float[4] { VerticalTolerance, MaxSpeed, SettleSeconds, MinimumTravel };
		foreach (float num in array)
		{
			if (float.IsNaN(num) || float.IsInfinity(num) || num < 0f)
			{
				return "Distances, speed and settle time must be finite and nonnegative.";
			}
		}
		return null;
	}

	public int Goal(int selectedCount)
	{
		if (RequiredCount != 0)
		{
			return RequiredCount;
		}
		return selectedCount;
	}
}
