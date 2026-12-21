using System;
using NuclearOption.SavedMission;

namespace NOEditorTools;

[Serializable]
public sealed class PlayAudioSavedOutcome : SavedOutcome
{
	public const int TypeId = 1313821698;

	public string AudioPack = "";

	public string File = "";

	public float Volume = 1f;

	public bool Queue = true;

	public bool Overlap;

	public bool MuteInGameMusic;

	public override OutcomeType OutcomeTypeEnum => (OutcomeType)1313821698;

	public PlayAudioSavedOutcome()
	{
	}

	public PlayAudioSavedOutcome(string name)
	{
		UniqueName = name;
	}
}
