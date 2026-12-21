using System;
using System.Collections.Generic;

namespace NOEditorTools;

internal sealed class AudioLanes<T> where T : class, IDisposable
{
	private const int QueueLimit = 64;

	private const int OverlapLimit = 8;

	private readonly Queue<Func<T>> queued = new Queue<Func<T>>();

	private readonly List<T> overlays = new List<T>();

	private T foreground;

	internal bool Submit(AudioPlaybackMode mode, Func<T> start)
	{
		switch (mode)
		{
		case AudioPlaybackMode.Overlap:
		{
			if (overlays.Count >= 8)
			{
				return false;
			}
			T val = start();
			if (val != null)
			{
				overlays.Add(val);
			}
			return true;
		}
		case AudioPlaybackMode.Replace:
			queued.Clear();
			StopForeground();
			break;
		}
		if (queued.Count >= 64)
		{
			return false;
		}
		queued.Enqueue(start);
		StartNext();
		return true;
	}

	internal void Tick(Func<T, bool> active)
	{
		if (foreground != null && !active(foreground))
		{
			StopForeground();
		}
		for (int num = overlays.Count - 1; num >= 0; num--)
		{
			T val = overlays[num];
			if (!active(val))
			{
				overlays.RemoveAt(num);
				val.Dispose();
			}
		}
		StartNext();
	}

	internal void Clear()
	{
		queued.Clear();
		StopForeground();
		foreach (T overlay in overlays)
		{
			overlay.Dispose();
		}
		overlays.Clear();
	}

	private void StopForeground()
	{
		T val = foreground;
		foreground = null;
		val?.Dispose();
	}

	private void StartNext()
	{
		while (foreground == null && queued.Count > 0)
		{
			foreground = queued.Dequeue()();
		}
	}
}
