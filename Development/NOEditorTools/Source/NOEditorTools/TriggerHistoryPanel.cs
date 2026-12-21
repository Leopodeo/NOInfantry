using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BepInEx.Configuration;
using BepInEx.Logging;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;
using NuclearOption.SavedMission;
using SFB;
using UnityEngine;
using UnityEngine.InputSystem;

namespace NOEditorTools;

public sealed class TriggerHistoryPanel : MonoBehaviour
{
	internal static TriggerHistoryPanel Instance;

	private const CursorFlags HistoryCursor = (CursorFlags)536870912;

	private ConfigEntry<bool> recording;

	private ConfigEntry<bool> autoSave;

	private ConfigEntry<int> capacity;

	private ConfigEntry<KeyboardShortcut> shortcut;

	private ManualLogSource log;

	private TriggerHistoryBuffer buffer;

	private MissionManager manager;

	private string mission = "";

	private string sessionId = "";

	private string filePath = "";

	private string ioError = "";

	private string query = "";

	private string status = "";

	private string hookError = "";

	private bool visible;

	private bool ended;

	private bool follow = true;

	private bool newInput;

	private bool lastVisible;

	private bool showStarts = true;

	private bool showCompletions = true;

	private bool showStops = true;

	private bool showOutcomes = true;

	private bool showErrors = true;

	private StreamWriter writer;

	private float nextFlush;

	private float nextRefresh;

	private Rect window = new Rect(40f, 50f, 980f, 600f);

	private Vector2 scroll;

	private TriggerRecord[] filtered = new TriggerRecord[0];

	private long lastSequence;

	private GUIStyle rowStyle;

	private GUIStyle smallStyle;

	internal void Configure(ConfigFile config, ManualLogSource logger)
	{
		Instance = this;
		log = logger;
		recording = config.Bind("History", "RecordEvents", defaultValue: true, "Record objective activations/completions and objective-linked outcome executions.");
		autoSave = config.Bind("History", "AutoSave", defaultValue: true, "Write full session events to JSONL under the game's persistent data folder.");
		capacity = config.Bind("History", "VisibleCapacity", 10000, new ConfigDescription("Maximum events kept in the history window; auto-saved files retain earlier events.", new AcceptableValueRange<int>(100, 100000)));
		shortcut = config.Bind("History", "ToggleShortcut", new KeyboardShortcut(KeyCode.F7), "Open/close Trigger History; an editor button is also available.");
	}

	internal void HookFailure(Exception exception)
	{
		hookError = "Some history hooks could not be installed. See the BepInEx log.";
		log.LogError(exception);
	}

	public void ToggleVisible()
	{
		visible = !visible;
		CursorManager.SetFlag((CursorFlags)536870912, visible);
		nextRefresh = 0f;
	}

	internal void BeginSession()
	{
		CloseWriter();
		buffer = new TriggerHistoryBuffer(capacity.Value);
		Mission currentMission = MissionManager.CurrentMission;
		mission = currentMission?.Name ?? "Unknown mission";
		manager = currentMission?.RuntimeObjectives?.StartObjective?.MissionManager;
		sessionId = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
		ended = false;
		filePath = "";
		ioError = "";
		lastSequence = 0L;
		nextRefresh = 0f;
		scroll = Vector2.zero;
		if (recording.Value && autoSave.Value)
		{
			OpenWriter();
		}
		Record(TriggerEventKind.Session, "Mission started", "", "", "Local execution history; the host has the complete multiplayer outcome chain.");
	}

	internal void EndSession()
	{
		if (buffer != null && !ended)
		{
			ended = true;
			Record(TriggerEventKind.Session, "Mission stopped", "", "", "History remains available after leaving the mission.");
			Flush();
		}
	}

	internal TriggerRecord Record(TriggerEventKind kind, string name, string type = "", string source = "", string details = "", Objective objective = null)
	{
		if (recording == null || !recording.Value)
		{
			return null;
		}
		if (buffer == null)
		{
			BeginSession();
		}
		if (objective?.MissionManager != null)
		{
			manager = objective.MissionManager;
		}
		float seconds = 0f;
		try
		{
			if (manager != null)
			{
				seconds = manager.MissionTime;
			}
		}
		catch
		{
		}
		if (type == 1313821697.ToString())
		{
			type = "Transport";
		}
		if (type == 1313821698.ToString())
		{
			type = "Play Audio";
		}
		if (type == 1313821701.ToString())
		{
			type = "Change Unit Faction";
		}
		if (type == 1313821702.ToString())
		{
			type = "Rearm / Refuel";
		}
		TriggerRecord triggerRecord = buffer.Add(seconds, kind, name, type, source, details);
		if (writer != null)
		{
			try
			{
				writer.WriteLine(JsonConvert.SerializeObject(triggerRecord, new StringEnumConverter()));
			}
			catch (Exception error)
			{
				IoFailure(error);
			}
		}
		return triggerRecord;
	}

	private void OpenWriter()
	{
		try
		{
			string text = Path.Combine(Application.persistentDataPath, "NOEditorTools", "TriggerHistory");
			Directory.CreateDirectory(text);
			filePath = Path.Combine(text, sessionId + ".jsonl");
			writer = new StreamWriter(filePath, append: false, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), 8192);
			writer.WriteLine(JsonConvert.SerializeObject(new
			{
				Record = "Session",
				Mission = mission,
				Session = sessionId,
				Utc = DateTime.UtcNow,
				Scope = "Events executed locally; run on the host for full multiplayer history"
			}));
		}
		catch (Exception error)
		{
			IoFailure(error);
		}
	}

	private void IoFailure(Exception error)
	{
		ioError = "Could not write the session log: " + error.Message;
		log.LogWarning(ioError);
		try
		{
			writer?.Dispose();
		}
		catch
		{
		}
		writer = null;
	}

	private void Flush()
	{
		if (writer == null)
		{
			return;
		}
		try
		{
			writer.Flush();
		}
		catch (Exception error)
		{
			IoFailure(error);
		}
	}

	private void CloseWriter()
	{
		try
		{
			writer?.Dispose();
		}
		catch (Exception ex)
		{
			log?.LogWarning(ex.Message);
		}
		writer = null;
	}

	private void Update()
	{
		if (shortcut == null)
		{
			return;
		}
		bool flag;
		if (!newInput)
		{
			try
			{
				flag = shortcut.Value.IsDown();
			}
			catch (InvalidOperationException)
			{
				newInput = true;
				flag = ShortcutNewInput();
			}
		}
		else
		{
			flag = ShortcutNewInput();
		}
		if (flag)
		{
			ToggleVisible();
		}
		if (Time.unscaledTime >= nextFlush)
		{
			nextFlush = Time.unscaledTime + 1f;
			Flush();
		}
		if (visible && Time.unscaledTime >= nextRefresh)
		{
			nextRefresh = Time.unscaledTime + 0.2f;
			Refresh();
		}
		if (lastVisible != visible)
		{
			lastVisible = visible;
			CursorManager.SetFlag((CursorFlags)536870912, visible);
		}
	}

	private bool ShortcutNewInput()
	{
		Keyboard current = Keyboard.current;
		if (current == null)
		{
			return false;
		}
		if (!MapKey(shortcut.Value.MainKey, out var key) || !current[key].wasPressedThisFrame)
		{
			return false;
		}
		foreach (KeyCode modifier in shortcut.Value.Modifiers)
		{
			if (!MapKey(modifier, out key) || !current[key].isPressed)
			{
				return false;
			}
		}
		return true;
	}

	private static bool MapKey(KeyCode code, out Key key)
	{
		string text = code.ToString();
		if (text.StartsWith("Alpha", StringComparison.Ordinal))
		{
			text = "Digit" + text.Substring(5);
		}
		if (text == "LeftControl")
		{
			text = "LeftCtrl";
		}
		if (text == "RightControl")
		{
			text = "RightCtrl";
		}
		if (Enum.TryParse<Key>(text, out key))
		{
			return key != Key.None;
		}
		return false;
	}

	private bool Included(TriggerRecord row)
	{
		if (row.Kind == TriggerEventKind.Activated && !showStarts)
		{
			return false;
		}
		if (row.Kind == TriggerEventKind.Completed && !showCompletions)
		{
			return false;
		}
		if (row.Kind == TriggerEventKind.Stopped && !showStops)
		{
			return false;
		}
		if ((row.Kind == TriggerEventKind.Outcome || row.Kind == TriggerEventKind.Result) && !showOutcomes)
		{
			return false;
		}
		if (row.Kind == TriggerEventKind.Error && !showErrors)
		{
			return false;
		}
		return row.Matches(query);
	}

	private void Refresh()
	{
		TriggerRecord[] array = buffer?.Snapshot() ?? new TriggerRecord[0];
		filtered = array.Where(Included).ToArray();
		long num = ((array.Length == 0) ? 0 : array[^1].Sequence);
		if (follow && num != lastSequence)
		{
			scroll.y = float.MaxValue;
		}
		lastSequence = num;
	}

	private void OnGUI()
	{
		if (visible && shortcut != null)
		{
			if (rowStyle == null)
			{
				rowStyle = new GUIStyle(GUI.skin.label)
				{
					fontSize = 13,
					wordWrap = false,
					richText = false,
					clipping = TextClipping.Clip
				};
				smallStyle = new GUIStyle(rowStyle)
				{
					fontSize = 12
				};
			}
			window.width = Mathf.Min(window.width, Mathf.Max(320, Screen.width - 16));
			window.height = Mathf.Min(window.height, Mathf.Max(260, Screen.height - 16));
			window.x = Mathf.Clamp(window.x, 0f, Mathf.Max(0f, (float)Screen.width - window.width));
			window.y = Mathf.Clamp(window.y, 0f, Mathf.Max(0f, (float)Screen.height - window.height));
			window = GUI.Window(1313821700, window, DrawWindow, "Trigger History (" + shortcut.Value.ToString() + ")");
		}
	}

	private void DrawWindow(int id)
	{
		GUILayout.BeginHorizontal();
		GUILayout.Label(string.IsNullOrEmpty(mission) ? "Run a mission to begin recording." : (mission + (ended ? " — last run" : " — live")), rowStyle);
		if (GUILayout.Button("Close", GUILayout.Width(65f)))
		{
			ToggleVisible();
		}
		GUILayout.EndHorizontal();
		GUILayout.Label("Mission continues while this window is open. Host history includes the full mission chain.", smallStyle);
		GUILayout.BeginHorizontal();
		GUILayout.Label("Search", GUILayout.Width(48f));
		string text = GUILayout.TextField(query);
		if (text != query)
		{
			query = text;
			nextRefresh = 0f;
		}
		follow = GUILayout.Toggle(follow, "Auto-scroll", GUILayout.Width(100f));
		GUILayout.EndHorizontal();
		GUILayout.BeginHorizontal();
		GUI.changed = false;
		showStarts = GUILayout.Toggle(showStarts, "Activations");
		showCompletions = GUILayout.Toggle(showCompletions, "Completions");
		showStops = GUILayout.Toggle(showStops, "Stops");
		showOutcomes = GUILayout.Toggle(showOutcomes, "Outcomes");
		showErrors = GUILayout.Toggle(showErrors, "Errors");
		if (GUI.changed)
		{
			nextRefresh = 0f;
		}
		GUILayout.EndHorizontal();
		GUILayout.BeginHorizontal();
		if (GUILayout.Button("Export filtered (.tsv)"))
		{
			Plugin.Guard(Export);
		}
		if (GUILayout.Button("Clear view"))
		{
			buffer?.ClearView();
			Refresh();
		}
		GUILayout.Label(filtered.Length + " shown / " + (buffer?.Count ?? 0) + " buffered", smallStyle);
		GUILayout.EndHorizontal();
		if (buffer != null && buffer.Dropped > 0)
		{
			GUILayout.Label(buffer.Dropped + " older events left the window buffer; automatic logs retain them when enabled.", smallStyle);
		}
		if (!string.IsNullOrEmpty(status))
		{
			GUILayout.Label(status, smallStyle);
		}
		if (!string.IsNullOrEmpty(hookError))
		{
			GUILayout.Label(hookError, smallStyle);
		}
		if (!string.IsNullOrEmpty(ioError))
		{
			GUILayout.Label(ioError, smallStyle);
		}
		Rect rect = GUILayoutUtility.GetRect(1f, Mathf.Max(80f, window.height - 240f), GUILayout.ExpandWidth(expand: true));
		float width = Mathf.Max(1f, rect.width - 20f);
		scroll = GUI.BeginScrollView(rect, scroll, new Rect(0f, 0f, width, (float)filtered.Length * 48f));
		int num = Mathf.Clamp(Mathf.FloorToInt(scroll.y / 48f), 0, Math.Max(0, filtered.Length - 1));
		int num2 = Math.Min(filtered.Length, num + Mathf.CeilToInt(rect.height / 48f) + 2);
		for (int i = num; i < num2; i++)
		{
			DrawRecord(filtered[i], new Rect(0f, (float)i * 48f, width, 48f));
		}
		GUI.EndScrollView();
		if (!string.IsNullOrEmpty(filePath))
		{
			GUILayout.Label("Auto log: " + Path.GetFileName(filePath), smallStyle);
		}
		if (!recording.Value)
		{
			GUILayout.Label("Recording is disabled in the mod configuration.", smallStyle);
		}
		GUILayout.Label(GUI.tooltip ?? "", smallStyle, GUILayout.Height(18f));
		GUI.DragWindow(new Rect(0f, 0f, window.width - 70f, 20f));
	}

	private void DrawRecord(TriggerRecord row, Rect rect)
	{
		TimeSpan timeSpan = TimeSpan.FromSeconds(row.MissionSeconds);
		string text = (((int)timeSpan.TotalHours > 0) ? (((int)timeSpan.TotalHours).ToString("00") + ":") : "") + timeSpan.Minutes.ToString("00") + ":" + timeSpan.Seconds.ToString("00") + "." + timeSpan.Milliseconds.ToString("000");
		GUI.Label(new Rect(rect.x, rect.y, 112f, rect.height), "#" + row.Sequence + "\n" + text, smallStyle);
		Color contentColor = GUI.contentColor;
		if (row.Kind == TriggerEventKind.Error)
		{
			GUI.contentColor = new Color(1f, 0.45f, 0.4f);
		}
		else if (row.Kind == TriggerEventKind.Completed)
		{
			GUI.contentColor = new Color(0.5f, 1f, 0.6f);
		}
		else if (row.Kind == TriggerEventKind.Outcome)
		{
			GUI.contentColor = new Color(1f, 0.85f, 0.5f);
		}
		GUI.Label(new Rect(rect.x + 114f, rect.y, 145f, rect.height), row.Kind.ToString() + "\n" + row.Type, smallStyle);
		GUI.contentColor = contentColor;
		string text2 = ((!string.IsNullOrEmpty(row.Details)) ? row.Details : (string.IsNullOrEmpty(row.Source) ? "" : ("Source: " + row.Source)));
		GUI.Label(new Rect(rect.x + 261f, rect.y, Mathf.Max(1f, rect.width - 261f), rect.height), new GUIContent(row.Name + "\n" + text2, row.Name + " | " + row.Source + " | " + row.Details), rowStyle);
	}

	private void Export()
	{
		Refresh();
		string text = StandaloneFileBrowser.SaveFilePanel("Export trigger history", "", "TriggerHistory-" + (string.IsNullOrEmpty(sessionId) ? "empty" : sessionId), "tsv");
		if (!string.IsNullOrEmpty(text))
		{
			File.WriteAllText(text, TriggerHistoryExport.ToTsv(mission, filtered), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
			status = "Exported " + filtered.Length + " events to " + Path.GetFileName(text);
		}
	}

	private void OnDestroy()
	{
		CloseWriter();
		if (visible)
		{
			Plugin.Guard(delegate
			{
				CursorManager.SetFlag((CursorFlags)536870912, value: false);
			});
		}
		if (Instance == this)
		{
			Instance = null;
		}
	}
}
