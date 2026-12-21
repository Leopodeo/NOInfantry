using System;
using System.Linq;

namespace NOEditorTools;

public sealed class TriggerRecord
{
	public long Sequence { get; private set; }

	public float MissionSeconds { get; private set; }

	public DateTime Utc { get; private set; }

	public TriggerEventKind Kind { get; private set; }

	public string Name { get; private set; }

	public string Type { get; private set; }

	public string Source { get; private set; }

	public string Details { get; private set; }

	internal TriggerRecord(long sequence, float seconds, TriggerEventKind kind, string name, string type, string source, string details)
	{
		Sequence = sequence;
		MissionSeconds = ((float.IsNaN(seconds) || float.IsInfinity(seconds)) ? 0f : Math.Max(0f, seconds));
		Utc = DateTime.UtcNow;
		Kind = kind;
		Name = name ?? "";
		Type = type ?? "";
		Source = source ?? "";
		Details = details ?? "";
	}

	public bool Matches(string query)
	{
		if (string.IsNullOrWhiteSpace(query))
		{
			return true;
		}
		string haystack = Kind.ToString() + " " + Name + " " + Type + " " + Source + " " + Details;
		return query.Split((char[])null, StringSplitOptions.RemoveEmptyEntries).All((string word) => haystack.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);
	}
}
