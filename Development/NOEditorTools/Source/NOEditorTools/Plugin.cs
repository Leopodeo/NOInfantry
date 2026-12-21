using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOEditorTools.Transport;
using NuclearOption.MissionEditorScripts;
using NuclearOption.SavedMission;
using SFB;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOEditorTools;

[BepInPlugin("leo.nuclearoption.editortools", "NO Editor Tools", "0.8.9")]
[BepInProcess("NuclearOption.exe")]
public sealed class Plugin : BaseUnityPlugin
{
	public const string Guid = "leo.nuclearoption.editortools";

	internal static Plugin Instance;

	internal static ConfigEntry<bool> SearchEnabled;

	internal static ConfigEntry<bool> DialogueEnabled;

	internal static ConfigEntry<bool> AudioEnabled;

	private Harmony harmony;
	private readonly List<Harmony> featureHarmonies = new List<Harmony>();
	private readonly List<string> failedFeatures = new List<string>();

	private readonly MusicMute musicMute = new MusicMute();

	private readonly AudioLanes<MissionAudioVoice> playback = new AudioLanes<MissionAudioVoice>();

	private Mission loadedMission;

	private int musicMuteVoices;

	private float nextCheck;

	private ConfigEntry<float> masterVolume;

	internal string PacksRoot => Path.Combine(Path.GetDirectoryName(base.Info.Location), "Packs");

	private void Awake()
	{
		Instance = this;
		SearchEnabled = base.Config.Bind("Features", "Search", defaultValue: true, "Add search to editor objective and outcome lists.");
		DialogueEnabled = base.Config.Bind("Features", "ScrollableDialogue", defaultValue: true, "Add scrolling to in-game dialogue bodies.");
		AudioEnabled = base.Config.Bind("Features", "ObjectiveAudio", defaultValue: true, "Enable Play Audio outcome playback. Single player / host only.");
		masterVolume = base.Config.Bind("Audio", "Volume", 1f, new ConfigDescription("Master mission audio volume.", new AcceptableValueRange<float>(0f, 1f)));
		harmony = new Harmony("leo.nuclearoption.editortools");
		Install(typeof(ObjectiveEditorV2), "ShowObjectiveList", null, "AddSearch");
		Install(typeof(ObjectiveEditorV2), "ShowOutcomeList", null, "AddSearch");
		Install(typeof(DialogueBox), "Show", null, "EnhanceDialogue");
		Install(typeof(MissionManager), "StopMission", "StopAudio", null);
		Install(typeof(MissionManager), "UnloadMission", "StopAudio", null);
		InstallFeature("Custom outcomes", h => CustomOutcomeIntegration.Install(h, base.Logger));
		InstallFeature("Resources", ResourceIntegration.Install);
		InstallFeature("Transport", h => TransportIntegration.Install(h, base.Logger));
		InstallFeature("Random wait", RandomWaitIntegration.Install);
		InstallFeature("Objective editor AI settings", ObjectiveAIIgnore.Install);
		TriggerHistoryPanel triggerHistoryPanel = base.gameObject.AddComponent<TriggerHistoryPanel>();
		triggerHistoryPanel.Configure(base.Config, base.Logger);
		InstallFeature("Trigger history", TriggerHistoryIntegration.Install, triggerHistoryPanel.HookFailure);
		if (failedFeatures.Count == 0)
			base.Logger.LogInfo("NO Editor Tools " + base.Info.Metadata.Version?.ToString() + " loaded; all feature registrations succeeded.");
		else
			base.Logger.LogError("NO Editor Tools " + base.Info.Metadata.Version?.ToString() + " loaded with unavailable features: " + string.Join(", ", failedFeatures) + ". See preceding errors.");
	}

	private void InstallFeature(string name, Action<Harmony> install, Action<Exception> onFailure = null)
	{
		var scope = new Harmony(Guid + "." + name.Replace(" ", "-").ToLowerInvariant());
		try
		{
			install(scope);
			featureHarmonies.Add(scope);
			base.Logger.LogInfo("Registered feature: " + name);
		}
		catch (Exception ex)
		{
			failedFeatures.Add(name);
			base.Logger.LogError("Feature registration failed: " + name + ": " + ex);
			try { scope.UnpatchSelf(); } catch (Exception rollback) { base.Logger.LogError("Rollback failed: " + name + ": " + rollback); }
			if (onFailure != null) onFailure(ex);
		}
	}

	private void Install(Type type, string name, string prefix, string postfix)
	{
		MethodInfo methodInfo = AccessTools.Method(type, name);
		if (methodInfo == null)
		{
			failedFeatures.Add(type.Name + "." + name); base.Logger.LogError("Unavailable hook: " + type.Name + "." + name);
			return;
		}
		try
		{
			harmony.Patch(methodInfo, (prefix == null) ? null : new HarmonyMethod(typeof(Plugin), prefix), (postfix == null) ? null : new HarmonyMethod(typeof(Plugin), postfix));
		}
		catch (Exception ex)
		{
			failedFeatures.Add(type.Name + "." + name); base.Logger.LogError("Hook failed " + type.Name + "." + name + ": " + ex);
		}
	}

	internal static T Field<T>(object obj, string name)
	{
		return (T)AccessTools.Field(obj.GetType(), name).GetValue(obj);
	}

	internal static void Guard(Action action)
	{
		try
		{
			action();
		}
		catch (Exception data)
		{
			if (Instance != null)
			{
				Instance.Logger.LogError(data);
			}
		}
	}

	internal void ReportFactionTransfer(string outcome, string details, bool warning)
	{
		string data = "Change Unit Faction [" + outcome + "]: " + details;
		if (warning)
		{
			base.Logger.LogWarning(data);
		}
		else
		{
			base.Logger.LogInfo(data);
		}
	}

	internal static void ResourceLog(string message, bool warning)
	{
		if (!(Instance == null))
		{
			if (warning)
			{
				Instance.Logger.LogWarning(message);
			}
			else
			{
				Instance.Logger.LogInfo(message);
			}
		}
	}

	private void Update()
	{
		Guard(ResourceNetwork.Pump);
		if (Time.unscaledTime >= nextCheck)
		{
			nextCheck = Time.unscaledTime + 0.5f;
			Guard(delegate
			{
				EnsureMission();
			});
		}
		if (!AudioEnabled.Value)
		{
			ResetPlayback();
			return;
		}
		GameplayUI i = SceneSingleton<GameplayUI>.i;
		DialogueBox dialogueBox = ((i == null) ? null : i.DialogueBox);
		bool paused = Time.timeScale <= 0f && (!(dialogueBox != null) || !dialogueBox.CurrentId.HasValue);
		float gain = masterVolume.Value * AudioMixerVolume.GetPref(AudioMixerVolume.Master);
		playback.Tick(delegate(MissionAudioVoice voice)
		{
			try
			{
				return voice.Tick(gain, paused);
			}
			catch (Exception ex)
			{
				base.Logger.LogWarning("Play Audio failed: " + ex);
				return false;
			}
		});
	}

	private bool EnsureMission()
	{
		Mission currentMission = MissionManager.CurrentMission;
		if (currentMission != loadedMission)
		{
			ResetPlayback();
			loadedMission = currentMission;
		}
		if (currentMission != null)
		{
			return currentMission != Mission.NullMission;
		}
		return false;
	}

	private string PackFor(PlayAudioSavedOutcome saved)
	{
		if (string.IsNullOrWhiteSpace(saved.AudioPack))
		{
			if (!EnsureMission())
			{
				throw new InvalidOperationException("Load a mission before selecting audio.");
			}
			return AudioData.PackName(loadedMission.Name);
		}
		return saved.AudioPack;
	}

	private static void AddSearch(ObjectiveEditorV2 __instance)
	{
		if (!SearchEnabled.Value)
		{
			return;
		}
		Guard(delegate
		{
			ReferenceList list = Field<ReferenceList>(__instance, "activeList");
			UIPrefabs uIPrefabs = Field<UIPrefabs>(__instance, "prefabs");
			StringDataField search = UnityEngine.Object.Instantiate(uIPrefabs.StringFieldPrefab, list.transform);
			search.name = "NOEditorTools_Search";
			search.transform.SetSiblingIndex(1);
			search.Setup("Search", "", delegate(string query)
			{
				if (string.IsNullOrWhiteSpace(query))
				{
					list.FilterSet.Clear(search);
				}
				else
				{
					list.FilterSet.Apply(search, (object value) => Matches(value, query));
				}
			});
			TMP_InputField componentInChildren = search.GetComponentInChildren<TMP_InputField>(includeInactive: true);
			if (componentInChildren != null)
			{
				componentInChildren.characterLimit = 0;
			}
		});
	}

	internal static bool Matches(object value, string query)
	{
		Objective objective = value as Objective;
		Outcome outcome = value as Outcome;
		string text = value?.ToString() ?? "";
		if (objective != null)
		{
			text = text + " " + objective.SavedObjective.UniqueName + " " + objective.SavedObjective.DisplayName + " " + objective.SavedObjective.Faction;
		}
		if (outcome != null)
		{
			text = text + " " + outcome.SavedOutcome.UniqueName + " " + CustomOutcomeIntegration.Caption(outcome.SavedOutcome);
		}
		text = text + " " + value?.GetType().Name;
		return query.Split(new char[1] { ' ' }, StringSplitOptions.RemoveEmptyEntries).All((string word) => text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);
	}

	internal void DrawAudio(DataDrawer drawer, PlayAudioSavedOutcome saved)
	{
		if (!EnsureMission())
		{
			EditorLayout.Warning(drawer, "Load a mission before selecting audio.");
			return;
		}
		string pack = PackFor(saved);
		string root = AudioData.ResolvePack(PacksRoot, pack);
		List<string> options = new List<string> { "(No audio)" };
		if (Directory.Exists(root))
		{
			options.AddRange(from f in Directory.GetFiles(root, "*", SearchOption.AllDirectories)
				where new string[3] { ".wav", ".ogg", ".mp3" }.Contains(Path.GetExtension(f).ToLowerInvariant())
				select f.Substring(root.Length + 1).Replace('\\', '/') into f
				orderby f
				select f);
		}
		if (!string.IsNullOrEmpty(saved.File) && !options.Contains(saved.File))
		{
			options.Add(saved.File);
		}
		Action<string> selectedChanged = delegate(string selected)
		{
			saved.File = ((selected == options[0]) ? "" : selected);
			saved.AudioPack = pack;
			drawer.InvokeAfterEdit();
		};
		DropdownDataField dropdown = drawer.DrawDropdown("Audio file", options, string.IsNullOrEmpty(saved.File) ? options[0] : saved.File, selectedChanged);
		GameObject gameObject = new GameObject("Play Audio controls", typeof(RectTransform), typeof(HorizontalLayoutGroup), typeof(LayoutElement));
		gameObject.transform.SetParent(drawer.Parent, worldPositionStays: false);
		gameObject.layer = drawer.Parent.gameObject.layer;
		gameObject.GetComponent<LayoutElement>().preferredHeight = 30f;
		gameObject.GetComponent<HorizontalLayoutGroup>().spacing = 5f;
		Button(drawer, gameObject.transform, "Import audio...", delegate
		{
			string[] array = StandaloneFileBrowser.OpenFilePanel("Import outcome audio", "", new ExtensionFilter[1]
			{
				new ExtensionFilter("Audio", "wav", "ogg", "mp3")
			}, multiselect: false);
			if (array != null && array.Length != 0 && !string.IsNullOrEmpty(array[0]))
			{
				Directory.CreateDirectory(root);
				string text = Path.GetFileName(array[0]);
				string text2 = AudioData.ResolveFile(root, text);
				if (!string.Equals(Path.GetFullPath(array[0]), text2, StringComparison.OrdinalIgnoreCase))
				{
					int num = 1;
					while (File.Exists(text2))
					{
						text = Path.GetFileNameWithoutExtension(array[0]) + "-" + num++ + Path.GetExtension(array[0]);
						text2 = AudioData.ResolveFile(root, text);
					}
					File.Copy(array[0], text2);
				}
				selectedChanged(text);
				if (!options.Contains(text))
				{
					options.Add(text);
				}
				dropdown.Setup("Audio file", options, text, selectedChanged);
			}
		});
		Button(drawer, gameObject.transform, "Preview", delegate
		{
			PlaySaved(saved, preview: true);
		});
		Button(drawer, gameObject.transform, "Stop", ResetPlayback);
		ValueWrapperFloat valueWrapperFloat = new ValueWrapperFloat(saved.Volume);
		valueWrapperFloat.RegisterOnChange(this, delegate(float n)
		{
			saved.Volume = n;
		});
		EditorLayout.Field(drawer, drawer.Prefabs.FloatFieldPrefab).Setup("Volume (0 to 2)", valueWrapperFloat);
		drawer.TrackChanges(valueWrapperFloat);
		List<string> modes = new List<string> { "Queue after current", "Replace queued audio", "Play over other audio" };
		drawer.DrawDropdown("Playback mode", modes, saved.Overlap ? modes[2] : (saved.Queue ? modes[0] : modes[1]), delegate(string selected)
		{
			saved.Overlap = selected == modes[2];
			saved.Queue = selected != modes[1];
			drawer.InvokeAfterEdit();
		});
		ValueWrapperBool valueWrapperBool = new ValueWrapperBool(saved.MuteInGameMusic);
		valueWrapperBool.RegisterOnChange(this, delegate(bool value)
		{
			saved.MuteInGameMusic = value;
		});
		EditorLayout.Field(drawer, drawer.Prefabs.BoolFieldPrefab).Setup("Mute in-game music", valueWrapperBool);
		drawer.TrackChanges(valueWrapperBool);
		if (!AudioEnabled.Value)
		{
			EditorLayout.Warning(drawer, "Play Audio playback is disabled in the mod configuration.");
		}
		if (!AudioData.ValidVolume(saved.Volume))
		{
			EditorLayout.Warning(drawer, "Volume must be between 0 and 2.");
		}
		if (string.IsNullOrEmpty(saved.File))
		{
			EditorLayout.Label(drawer, "Select or import the clip this outcome should play.");
			return;
		}
		string file = null;
		Guard(delegate
		{
			file = AudioData.ResolveFile(root, saved.File);
		});
		if (file == null || !File.Exists(file))
		{
			EditorLayout.Warning(drawer, "Audio file is missing or invalid: " + saved.File);
		}
	}

	private static void Button(DataDrawer drawer, Transform parent, string caption, Action clicked)
	{
		GameObject gameObject = new GameObject(caption, typeof(RectTransform), typeof(Image), typeof(Button), typeof(LayoutElement));
		gameObject.transform.SetParent(parent, worldPositionStays: false);
		gameObject.layer = parent.gameObject.layer;
		gameObject.GetComponent<Image>().color = new Color(0.12f, 0.18f, 0.23f, 1f);
		gameObject.GetComponent<LayoutElement>().flexibleWidth = 1f;
		TextMeshProUGUI textMeshProUGUI = UnityEngine.Object.Instantiate(drawer.Prefabs.TextPrefab, gameObject.transform);
		textMeshProUGUI.text = caption;
		textMeshProUGUI.alignment = TextAlignmentOptions.Center;
		textMeshProUGUI.fontSize = 16f;
		textMeshProUGUI.raycastTarget = false;
		textMeshProUGUI.rectTransform.anchorMin = Vector2.zero;
		textMeshProUGUI.rectTransform.anchorMax = Vector2.one;
		textMeshProUGUI.rectTransform.offsetMin = Vector2.zero;
		textMeshProUGUI.rectTransform.offsetMax = Vector2.zero;
		gameObject.GetComponent<Button>().onClick.AddListener(delegate
		{
			Guard(clicked);
		});
	}

	private static void StopAudio()
	{
		if (Instance != null)
		{
			Instance.ResetPlayback();
		}
	}

	internal void PlaySaved(PlayAudioSavedOutcome saved, bool preview)
	{
		if (AudioEnabled.Value && EnsureMission() && !string.IsNullOrWhiteSpace(saved.File))
		{
			if (!AudioData.ValidVolume(saved.Volume))
			{
				throw new InvalidOperationException("Play Audio volume must be between zero and two.");
			}
			string root = AudioData.ResolvePack(PacksRoot, PackFor(saved));
			AudioData.ResolveFile(root, saved.File);
			AudioPlaybackRequest binding = new AudioPlaybackRequest
			{
				Root = root,
				File = saved.File,
				Volume = saved.Volume,
				MuteInGameMusic = saved.MuteInGameMusic,
				Label = saved.UniqueName,
				Preview = preview
			};
			AudioPlaybackMode mode = (saved.Overlap ? AudioPlaybackMode.Overlap : ((preview || !saved.Queue) ? AudioPlaybackMode.Replace : AudioPlaybackMode.Queue));
			if (!playback.Submit(mode, delegate
			{
				try
				{
					return new MissionAudioVoice(base.gameObject, binding, delegate(string message)
					{
						base.Logger.LogWarning(message);
					}, SetMusicMute);
				}
				catch (Exception ex)
				{
					base.Logger.LogWarning("Could not start " + binding.Label + ": " + ex.Message);
					return (MissionAudioVoice)null;
				}
			}))
			{
				base.Logger.LogWarning("Audio playback limit reached; skipped " + binding.Label);
			}
		}
	}

	private void SetMusicMute(bool acquire)
	{
		if (acquire)
		{
			musicMuteVoices++;
			Guard(musicMute.Begin);
		}
		else if (musicMuteVoices > 0 && --musicMuteVoices == 0)
		{
			Guard(musicMute.End);
		}
	}

	private void ResetPlayback()
	{
		playback.Clear();
		musicMuteVoices = 0;
		Guard(musicMute.End);
	}

	private static void EnhanceDialogue(DialogueBox __instance)
	{
		if (DialogueEnabled.Value)
		{
			Guard(delegate
			{
				DialogueScroll.Install(__instance);
			});
		}
	}

	private void OnDestroy()
	{
		ResourceNetwork.Dispose();
		ResetPlayback();
		foreach (var scope in featureHarmonies) scope.UnpatchSelf();
		featureHarmonies.Clear();
		harmony?.UnpatchSelf();
		Instance = null;
	}
}
