using System.Collections.Generic;
using System.Linq;

namespace NOEditorTools.Transport;

public sealed class TransportTracker
{
	private readonly Dictionary<int, float> holding = new Dictionary<int, float>();

	private readonly HashSet<int> delivered = new HashSet<int>();

	public int DeliveredCount => delivered.Count;
	public bool IsDelivered(int identity) => delivered.Contains(identity);

	public bool Evaluate(TransportRules rules, int goal, IList<CargoObservation> observations, float now)
	{
		if (goal < 1 || float.IsNaN(now) || float.IsInfinity(now))
		{
			return false;
		}
		HashSet<int> seen = new HashSet<int>();
		foreach (CargoObservation observation in observations)
		{
			if (!seen.Add(observation.Identity))
			{
				continue;
			}
			if (!observation.Alive || !observation.InsideDestination || !observation.HasRequiredTransport || (rules.RequireReleased && !observation.Released) || !Finite(observation.VerticalError) || !(observation.VerticalError <= rules.VerticalTolerance) || !Finite(observation.Speed) || (rules.MaxSpeed != 0f && !(observation.Speed <= rules.MaxSpeed)) || !Finite(observation.Travel) || !(observation.Travel >= rules.MinimumTravel))
			{
				holding.Remove(observation.Identity);
				if (!rules.CreditOnce)
				{
					delivered.Remove(observation.Identity);
				}
				continue;
			}
			if (!holding.TryGetValue(observation.Identity, out var value) || now < value)
			{
				value = now;
				holding[observation.Identity] = now;
			}
			if (now - value >= rules.SettleSeconds)
			{
				delivered.Add(observation.Identity);
			}
		}
		int[] array = holding.Keys.Where((int id) => !seen.Contains(id)).ToArray();
		foreach (int key in array)
		{
			holding.Remove(key);
		}
		if (!rules.CreditOnce)
		{
			delivered.RemoveWhere((int id) => !seen.Contains(id));
		}
		return delivered.Count >= goal;
	}

	private static bool Finite(float value)
	{
		if (value >= 0f && !float.IsNaN(value))
		{
			return !float.IsInfinity(value);
		}
		return false;
	}
}
