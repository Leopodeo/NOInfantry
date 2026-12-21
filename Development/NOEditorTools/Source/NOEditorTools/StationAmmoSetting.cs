using System;

namespace NOEditorTools;

[Serializable]
public sealed class StationAmmoSetting
{
	public int Station;

	public string WeaponKey = "";

	public bool ExactCount;

	public int Count;

	public float Percent = 100f;
}
