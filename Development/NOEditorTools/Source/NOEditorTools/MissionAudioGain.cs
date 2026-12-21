using UnityEngine;

namespace NOEditorTools;

public sealed class MissionAudioGain : MonoBehaviour
{
	internal volatile float Multiplier = 1f;

	internal void OnAudioFilterRead(float[] samples, int channels)
	{
		float multiplier = Multiplier;
		if (multiplier != 1f)
		{
			for (int i = 0; i < samples.Length; i++)
			{
				samples[i] *= multiplier;
			}
		}
	}
}
