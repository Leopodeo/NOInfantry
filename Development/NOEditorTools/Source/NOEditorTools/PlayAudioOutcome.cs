using NuclearOption.MissionEditorScripts;
using NuclearOption.SavedMission;
using NuclearOption.NodeGraph;
using UnityEngine;

namespace NOEditorTools;

public sealed class PlayAudioOutcome : Outcome
{
	private readonly PlayAudioSavedOutcome audio;

	public PlayAudioOutcome(PlayAudioSavedOutcome saved)
		: base(saved)
	{
		audio = saved;
	}

	public override void Complete(Objective objective)
	{
		if (Plugin.Instance != null)
		{
			Plugin.Guard(delegate
			{
				Plugin.Instance.PlaySaved(audio, preview: false);
			});
		}
	}

	public override void Load(MissionLookups lookups) { }

	public override void DrawData(DataDrawer drawer)
	{
		if (Plugin.Instance == null)
		{
			EditorLayout.Warning(drawer, "NO Editor Tools audio is unavailable.");
			return;
		}
		Plugin.Guard(delegate
		{
			Plugin.Instance.DrawAudio(drawer, audio);
		});
	}

	public override void DuplicateFrom(Outcome source)
	{
		base.DuplicateFrom(source);
		if (source is PlayAudioOutcome playAudioOutcome)
		{
			audio.AudioPack = playAudioOutcome.audio.AudioPack;
			audio.File = playAudioOutcome.audio.File;
			audio.Volume = playAudioOutcome.audio.Volume;
			audio.Queue = playAudioOutcome.audio.Queue;
			audio.Overlap = playAudioOutcome.audio.Overlap;
			audio.MuteInGameMusic = playAudioOutcome.audio.MuteInGameMusic;
		}
	}

	public override void AddPins(GraphNodeData data)
	{
		data.InputElements.Add(new GraphStringFieldData { PinId = new PinId("Audio pack"), DisplayName = "Audio pack", ValueWrapper = new ValueWrapperDelegate<string>(() => audio.AudioPack, v => audio.AudioPack = v) });
		data.InputElements.Add(new GraphStringFieldData { PinId = new PinId("Audio file"), DisplayName = "Audio file", ValueWrapper = new ValueWrapperDelegate<string>(() => audio.File, v => audio.File = v) });
		data.InputElements.Add(new GraphFloatFieldData { PinId = new PinId("Volume"), DisplayName = "Volume", ValueWrapper = new ValueWrapperDelegate<float>(() => audio.Volume, v => audio.Volume = Mathf.Clamp(v, 0f, 2f)) });
		data.InputElements.Add(new GraphBoolFieldData { PinId = new PinId("Queue"), DisplayName = "Queue", ValueWrapper = new ValueWrapperDelegate<bool>(() => audio.Queue, v => audio.Queue = v) });
		data.InputElements.Add(new GraphBoolFieldData { PinId = new PinId("Overlap"), DisplayName = "Overlap", ValueWrapper = new ValueWrapperDelegate<bool>(() => audio.Overlap, v => audio.Overlap = v) });
		data.InputElements.Add(new GraphBoolFieldData { PinId = new PinId("Mute in-game music"), DisplayName = "Mute in-game music", ValueWrapper = new ValueWrapperDelegate<bool>(() => audio.MuteInGameMusic, v => audio.MuteInGameMusic = v) });
	}
}
