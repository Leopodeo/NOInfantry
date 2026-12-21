using System;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace NOEditorTools;

internal sealed class MissionAudioVoice : IDisposable
{
	private UnityWebRequest request;

	private UnityWebRequestAsyncOperation loading;

	private AudioSource source;

	private GameObject emitter;

	private MissionAudioGain boost;

	private AudioClip clip;

	private readonly AudioPlaybackRequest binding;

	private readonly GameObject owner;

	private readonly Action<string> warn;

	private readonly Action<bool> mute;

	private bool muting;

	private bool suspended;

	internal MissionAudioVoice(GameObject owner, AudioPlaybackRequest binding, Action<string> warn, Action<bool> mute)
	{
		this.owner = owner;
		this.binding = binding;
		this.warn = warn;
		this.mute = mute;
		string text = AudioData.ResolveFile(binding.Root, binding.File);
		if (!File.Exists(text))
		{
			throw new FileNotFoundException("Missing audio: " + binding.File);
		}
		string text2 = Path.GetExtension(text).ToLowerInvariant();
		AudioType audioType = ((text2 == ".ogg") ? AudioType.OGGVORBIS : ((text2 == ".mp3") ? AudioType.MPEG : AudioType.WAV));
		request = UnityWebRequestMultimedia.GetAudioClip(new Uri(text).AbsoluteUri, audioType);
		try
		{
			loading = request.SendWebRequest();
		}
		catch
		{
			Dispose();
			throw;
		}
	}

	internal bool Tick(float volumeScale, bool gamePaused)
	{
		float gain = Math.Max(0f, Math.Min(2f, binding.Volume * volumeScale));
		if (source != null)
		{
			SetGain(gain);
		}
		if (gamePaused && !binding.Preview)
		{
			if (source != null && !suspended)
			{
				source.Pause();
				suspended = true;
			}
			if (loading == null)
			{
				return source != null;
			}
			return true;
		}
		if (suspended)
		{
			suspended = false;
			if (source == null)
			{
				return false;
			}
			source.UnPause();
			return true;
		}
		if (loading == null)
		{
			if (source != null)
			{
				return source.isPlaying;
			}
			return false;
		}
		if (!loading.isDone)
		{
			return true;
		}
		if (request.result != UnityWebRequest.Result.Success)
		{
			warn("Could not load " + binding.File + ": " + request.error);
			return false;
		}
		clip = DownloadHandlerAudioClip.GetContent(request);
		if (clip == null)
		{
			return false;
		}
		loading = null;
		emitter = new GameObject("Mission audio voice");
		emitter.transform.SetParent(owner.transform, worldPositionStays: false);
		source = emitter.AddComponent<AudioSource>();
		boost = emitter.AddComponent<MissionAudioGain>();
		source.playOnAwake = false;
		source.spatialBlend = 0f;
		source.ignoreListenerPause = true;
		SetGain(gain);
		source.clip = clip;
		source.Play();
		if (binding.MuteInGameMusic)
		{
			muting = true;
			mute(obj: true);
		}
		return true;
	}

	private void SetGain(float gain)
	{
		source.volume = Mathf.Clamp01(gain);
		boost.Multiplier = Math.Max(1f, gain);
	}

	public void Dispose()
	{
		if (source != null)
		{
			source.Stop();
			source.clip = null;
			source = null;
		}
		if (emitter != null)
		{
			UnityEngine.Object.Destroy(emitter);
			emitter = null;
			boost = null;
		}
		if (clip != null)
		{
			UnityEngine.Object.Destroy(clip);
			clip = null;
		}
		if (request != null)
		{
			if (loading != null && !loading.isDone)
			{
				request.Abort();
			}
			request.Dispose();
			request = null;
			loading = null;
		}
		if (muting)
		{
			muting = false;
			mute(obj: false);
		}
	}
}
