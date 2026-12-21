using System;

namespace NOEditorTools;

public sealed class TriggerHistoryBuffer
{
	private readonly TriggerRecord[] entries;

	private readonly object gate = new object();

	private int first;

	private int count;

	private long nextSequence = 1L;

	private long dropped;

	public int Count
	{
		get
		{
			lock (gate)
			{
				return count;
			}
		}
	}

	public long Dropped
	{
		get
		{
			lock (gate)
			{
				return dropped;
			}
		}
	}

	public TriggerHistoryBuffer(int capacity)
	{
		if (capacity < 1)
		{
			throw new ArgumentOutOfRangeException("capacity");
		}
		entries = new TriggerRecord[capacity];
	}

	public TriggerRecord Add(float seconds, TriggerEventKind kind, string name, string type = "", string source = "", string details = "")
	{
		lock (gate)
		{
			TriggerRecord triggerRecord = new TriggerRecord(nextSequence++, seconds, kind, name, type, source, details);
			if (count == entries.Length)
			{
				entries[first] = triggerRecord;
				first = (first + 1) % entries.Length;
				dropped++;
			}
			else
			{
				entries[(first + count) % entries.Length] = triggerRecord;
				count++;
			}
			return triggerRecord;
		}
	}

	public TriggerRecord[] Snapshot()
	{
		lock (gate)
		{
			TriggerRecord[] array = new TriggerRecord[count];
			for (int i = 0; i < count; i++)
			{
				array[i] = entries[(first + i) % entries.Length];
			}
			return array;
		}
	}

	public void ClearView()
	{
		lock (gate)
		{
			Array.Clear(entries, 0, entries.Length);
			first = 0;
			count = 0;
			dropped = 0L;
		}
	}
}
