using System;
using System.Collections.Generic;
using System.Linq;

namespace NOEditorTools;

public static class ResourcePolicy
{
	public static bool ValidPercent(float n)
	{
		if (!float.IsNaN(n) && !float.IsInfinity(n) && n >= 0f)
		{
			return n <= 100f;
		}
		return false;
	}

	public static int FromPercent(int capacity, float percent)
	{
		if (capacity < 0 || !ValidPercent(percent))
		{
			throw new ArgumentOutOfRangeException();
		}
		return (int)Math.Floor((double)capacity * (double)percent / 100.0);
	}

	public static int[] Allocate(int requested, int[] capacities)
	{
		if (requested < 0 || capacities == null || capacities.Any((int n) => n < 0))
		{
			throw new ArgumentOutOfRangeException();
		}
		long num = ((IEnumerable<int>)capacities).Sum((Func<int, long>)((int n) => n));
		if (num > int.MaxValue)
		{
			throw new ArgumentOutOfRangeException("capacities");
		}
		long num2 = Math.Min(requested, num);
		long num3 = 0L;
		long num4 = 0L;
		int[] array = new int[capacities.Length];
		for (int num5 = 0; num5 < array.Length; num5++)
		{
			num3 += capacities[num5];
			long num6 = ((num == 0L) ? 0 : (num2 * num3 / num));
			array[num5] = (int)(num6 - num4);
			num4 = num6;
		}
		return array;
	}

	public static int[] GunMagazineLayout(int count, int magazineCapacity, int reserveMagazines)
	{
		if (count < 0 || magazineCapacity <= 0 || reserveMagazines < 0 || count > magazineCapacity * ((long)reserveMagazines + 1L))
		{
			throw new ArgumentOutOfRangeException();
		}
		if (reserveMagazines != 0)
		{
			int num = ((count != 0) ? ((count - 1) / magazineCapacity) : 0);
			return new int[2]
			{
				count - num * magazineCapacity,
				num
			};
		}
		return new int[2] { count, 0 };
	}
}
