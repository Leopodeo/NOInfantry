using System;

namespace NOEditorTools;

public static class RandomTimerPolicy
{
	public static bool ValidRange(float minimum, float maximum)
	{
		if (!float.IsNaN(minimum) && !float.IsInfinity(minimum) && !float.IsNaN(maximum) && !float.IsInfinity(maximum) && minimum >= 0f)
		{
			return maximum >= minimum;
		}
		return false;
	}

	public static float Sample(float minimum, float maximum, double fraction)
	{
		if (!ValidRange(minimum, maximum))
		{
			throw new ArgumentOutOfRangeException("minimum", "Timer bounds must be finite, nonnegative and ordered.");
		}
		if (double.IsNaN(fraction) || fraction < 0.0 || fraction > 1.0)
		{
			throw new ArgumentOutOfRangeException("fraction");
		}
		return (float)((double)minimum + ((double)maximum - (double)minimum) * fraction);
	}

	public static int Encode(float duration)
	{
		return BitConverter.ToInt32(BitConverter.GetBytes(duration), 0);
	}

	public static float Decode(int bits)
	{
		return BitConverter.ToSingle(BitConverter.GetBytes(bits), 0);
	}
}
