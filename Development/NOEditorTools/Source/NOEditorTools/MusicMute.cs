using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOEditorTools;

internal sealed class MusicMute
{
	private readonly Dictionary<AudioSource, bool> original = new Dictionary<AudioSource, bool>(2);

	internal void Begin()
	{
		if (!GameManager.IsHeadless)
		{
			SoundManager i = SoundManager.i;
			if (!(i == null) && !(i.Music == null))
			{
				MusicManager music = i.Music;
				Apply(AccessTools.Field(typeof(MusicManager), "currentSource")?.GetValue(music) as AudioSource, AccessTools.Field(typeof(MusicManager), "fadeSource")?.GetValue(music) as AudioSource);
			}
		}
	}

	internal void Apply(AudioSource current, AudioSource fading)
	{
		Mute(current);
		Mute(fading);
	}

	private void Mute(AudioSource source)
	{
		if (!(source == null) && !original.ContainsKey(source))
		{
			original.Add(source, source.mute);
			source.mute = true;
		}
	}

	internal void End()
	{
		foreach (KeyValuePair<AudioSource, bool> item in original)
		{
			if (item.Key != null)
			{
				item.Key.mute = item.Value;
			}
		}
		original.Clear();
	}
}
