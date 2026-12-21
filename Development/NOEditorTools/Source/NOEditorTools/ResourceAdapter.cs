using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace NOEditorTools;

internal static class ResourceAdapter
{
	private sealed class GunCapacity
	{
		internal int Total;

		internal int Reserves;
	}

	private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

	private static readonly ConditionalWeakTable<Gun, GunCapacity> guns = new ConditionalWeakTable<Gun, GunCapacity>();

	internal static void GunAwoke(Gun __instance)
	{
		if (guns.TryGetValue(__instance, out var value))
		{
			Write(__instance, "maxMagazines", value.Reserves);
		}
	}

	internal static void GunLoadoutChanged(Gun __instance)
	{
		guns.Remove(__instance);
	}

	internal static int Capacity(Weapon weapon)
	{
		Gun gun = weapon as Gun;
		if (gun == null)
		{
			return Math.Max(0, weapon.GetFullAmmo());
		}
		return guns.GetValue(gun, delegate(Gun g)
		{
			int num = (int)Read(g, "magazineCapacity");
			int num2 = Math.Max(g.GetFullAmmo(), g.GetAmmoTotal());
			return new GunCapacity
			{
				Total = num2,
				Reserves = ((num > 0) ? Math.Max(0, (num2 - 1) / num) : 0)
			};
		}).Total;
	}

	internal static object Read(object value, string name)
	{
		Type type = value.GetType();
		FieldInfo fieldInfo = null;
		while (type != null && fieldInfo == null)
		{
			fieldInfo = type.GetField(name, BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			type = type.BaseType;
		}
		if (fieldInfo == null)
		{
			throw new MissingFieldException(value.GetType().Name, name);
		}
		return fieldInfo.GetValue(value);
	}

	internal static void Write(object value, string name, object content)
	{
		Type type = value.GetType();
		FieldInfo fieldInfo = null;
		while (type != null && fieldInfo == null)
		{
			fieldInfo = type.GetField(name, BindingFlags.DeclaredOnly | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
			type = type.BaseType;
		}
		if (fieldInfo == null)
		{
			throw new MissingFieldException(value.GetType().Name, name);
		}
		fieldInfo.SetValue(value, content);
	}

	internal static bool Supported(Weapon weapon)
	{
		if (weapon != null)
		{
			if (!(weapon is Gun) && !(weapon is MissileLauncher))
			{
				return weapon is MountedMissile;
			}
			return true;
		}
		return false;
	}

	internal static string Key(WeaponStation station)
	{
		if (!(station.WeaponInfo != null))
		{
			return "";
		}
		return station.WeaponInfo.weaponName;
	}

	internal static int[] Capacities(WeaponStation station)
	{
		return station.Weapons.Select((Weapon w) => Supported(w) ? Capacity(w) : 0).ToArray();
	}

	internal static int Layout(WeaponStation station)
	{
		string text = Key(station) + "|" + string.Join("|", station.Weapons.Select((Weapon w) => (!(w == null)) ? (w.GetType().FullName + ":" + (Supported(w) ? Capacity(w) : 0)) : "null"));
		int num = 17;
		string text2 = text;
		foreach (char c in text2)
		{
			num = num * 31 + c;
		}
		return num;
	}

	internal static void SetStation(WeaponStation station, int target)
	{
		int[] array = ResourcePolicy.Allocate(target, Capacities(station));
		for (int i = 0; i < array.Length; i++)
		{
			if (Supported(station.Weapons[i]))
			{
				SetWeapon(station.Weapons[i], station, array[i]);
			}
		}
		station.AccountAmmo();
		station.Updated();
	}

	internal static void SetWeapon(Weapon weapon, WeaponStation station, int count)
	{
		count = Math.Min(Math.Max(0, count), Capacity(weapon));
		if (weapon is Gun)
		{
			Gun gun = (Gun)weapon;
			int ammo = gun.ammo;
			int magazineCapacity = (int)Read(gun, "magazineCapacity");
			int reserves = guns.GetOrCreateValue(gun).Reserves;
			Write(gun, "maxMagazines", reserves);
			int[] array = ResourcePolicy.GunMagazineLayout(count, magazineCapacity, Math.Max(0, reserves));
			Write(gun, "bulletsLoaded", array[0]);
			Write(gun, "magazines", array[1]);
			Write(gun, "queuedBullets", 0f);
			Write(gun, "timeUntilReload", 0f);
			gun.ammo = count;
			if (Read(gun, "hardpoint") is Hardpoint hardpoint && gun.info != null)
			{
				hardpoint.ModifyMass((float)(count - ammo) * gun.info.massPerRound);
			}
		}
		else if (weapon is MissileLauncher)
		{
			Write(weapon, "reloadingAmmo", 0);
			Write(weapon, "currentCell", 0);
			weapon.ammo = count;
		}
		else if (weapon is MountedMissile)
		{
			MountedMissile mountedMissile = (MountedMissile)weapon;
			bool flag = mountedMissile.GetAmmoTotal() > 0;
			if (count > 0 && !flag)
			{
				mountedMissile.Rearm(1, station);
			}
			else if (count == 0 && flag)
			{
				typeof(MountedMissile).GetMethod("RemoveFromHardpoint", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(mountedMissile, null);
				Write(mountedMissile, "fired", true);
				mountedMissile.ammo = 0;
				mountedMissile.gameObject.SetActive(value: false);
			}
		}
		weapon.ReportReloading(reloading: false);
	}

	internal static bool SetFuel(Aircraft aircraft, float fraction)
	{
		if (!ResourcePolicy.ValidPercent(fraction * 100f))
		{
			throw new ArgumentOutOfRangeException("fraction");
		}
		if (aircraft.GetFuelTanks().Any((FuelTank tank) => tank != null && (float)Read(tank, "leakRate") > 0f))
		{
			return false;
		}
		bool result = true;
		foreach (FuelTank fuelTank in aircraft.GetFuelTanks())
		{
			if (fuelTank != null && !fuelTank.Refuel(fraction))
			{
				result = false;
			}
		}
		aircraft.NetworkfuelLevel = aircraft.GetFuelLevel();
		aircraft.CheckNeedsFuel(aircraft.NetworkfuelLevel);
		return result;
	}
}
