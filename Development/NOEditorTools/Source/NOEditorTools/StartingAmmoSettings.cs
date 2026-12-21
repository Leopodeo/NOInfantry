using System;
using System.Collections.Generic;
using System.Linq;

namespace NOEditorTools;

[Serializable]
public sealed class StartingAmmoSettings
{
	public bool Enabled;

	public float Percent = 100f;

	public List<StationAmmoSetting> Stations = new List<StationAmmoSetting>();

	public string Validate()
	{
		if (!Enabled)
		{
			return null;
		}
		if (!ResourcePolicy.ValidPercent(Percent))
		{
			return "Default ammunition must be between 0 and 100 percent.";
		}
		if (Stations == null)
		{
			return "Station overrides are missing.";
		}
		HashSet<int> hashSet = new HashSet<int>();
		foreach (StationAmmoSetting station in Stations)
		{
			if (station == null || station.Station < 0 || station.Station > 255)
			{
				return "Choose a valid weapon station.";
			}
			if (!hashSet.Add(station.Station))
			{
				return "Only one override is allowed for each station.";
			}
			if (string.IsNullOrEmpty(station.WeaponKey))
			{
				return "Choose a station with an installed weapon.";
			}
			if (station.ExactCount ? (station.Count < 0) : (!ResourcePolicy.ValidPercent(station.Percent)))
			{
				return "Station quantities must be nonnegative, or between 0 and 100 percent.";
			}
		}
		return null;
	}

	public int Target(int station, string weapon, int capacity)
	{
		string text = Validate();
		if (text != null)
		{
			throw new ArgumentException(text);
		}
		StationAmmoSetting stationAmmoSetting = Stations?.FirstOrDefault((StationAmmoSetting s) => s.Station == station && string.Equals(s.WeaponKey, weapon, StringComparison.Ordinal));
		if (stationAmmoSetting != null && stationAmmoSetting.ExactCount)
		{
			return Math.Min(Math.Max(0, capacity), stationAmmoSetting.Count);
		}
		return ResourcePolicy.FromPercent(capacity, stationAmmoSetting?.Percent ?? Percent);
	}
}
