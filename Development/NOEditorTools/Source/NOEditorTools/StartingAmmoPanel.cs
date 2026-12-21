using System;
using System.Collections.Generic;
using System.Linq;
using NuclearOption.MissionEditorScripts;
using NuclearOption.SavedMission;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace NOEditorTools;

public sealed class StartingAmmoPanel : MonoBehaviour
{
	private UnitPanel panel;

	private SavedUnit[] targets;

	private RectTransform root;

	private TextMeshProUGUI validation;

	private bool dirty;

	internal void Setup(UnitPanel value, SavedUnit[] selection)
	{
		panel = value;
		targets = selection;
		dirty = true;
		if (root != null)
		{
			root.gameObject.SetActive(selection.Length != 0 && !selection.Any((SavedUnit s) => s is SavedAircraft));
		}
	}

	private void LateUpdate()
	{
		if (dirty)
		{
			dirty = false;
			Plugin.Guard(Draw);
		}
	}

	private void Draw()
	{
		if (targets == null || targets.Length == 0 || targets.Any((SavedUnit s) => s is SavedAircraft))
		{
			if (root != null)
			{
				root.gameObject.SetActive(value: false);
			}
			return;
		}
		UIPrefabs prefabs = Resources.FindObjectsOfTypeAll<UIPrefabs>().FirstOrDefault((UIPrefabs p) => p != null && p.BoolFieldPrefab != null);
		UnitPanelOptions unitPanelOptions = Plugin.Field<UnitPanelOptions>(panel, "options");
		if (prefabs == null || unitPanelOptions == null)
		{
			return;
		}
		if (root == null)
		{
			GameObject gameObject = new GameObject("NOEditorTools_StartingResources", typeof(RectTransform), typeof(VerticalLayoutGroup), typeof(LayoutElement), typeof(ContentSizeFitter));
			gameObject.transform.SetParent(unitPanelOptions.transform.parent, worldPositionStays: false);
			gameObject.layer = unitPanelOptions.gameObject.layer;
			root = (RectTransform)gameObject.transform;
			root.pivot = new Vector2(0.5f, 1f);
			VerticalLayoutGroup component = gameObject.GetComponent<VerticalLayoutGroup>();
			component.spacing = 4f;
			component.childControlHeight = true;
			component.childControlWidth = true;
			component.childForceExpandHeight = false;
			gameObject.GetComponent<LayoutElement>().flexibleWidth = 1f;
			gameObject.GetComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
			gameObject.AddComponent<StartingResourcesLayout>();
		}
		root.SetAsLastSibling();
		root.gameObject.SetActive(value: true);
		ResourceWidth.Fit(root);
		foreach (Transform item in root)
		{
			item.gameObject.SetActive(value: false);
			UnityEngine.Object.Destroy(item.gameObject);
		}
		validation = null;
		DataDrawer dataDrawer = new DataDrawer(root, prefabs);
		dataDrawer.Width = root.rect.width;
		ResourceWidth.Fit(dataDrawer.DrawHeader("Starting resources", 8, 3));
		if (targets.Length != 1)
		{
			ResourceWidth.Fit(EditorLayout.Label(dataDrawer, "Select one unit to edit starting ammunition. Aircraft fuel can be edited with NO's normal Fuel slider."));
			return;
		}
		SavedUnit saved = targets[0];
		if (!(saved is SavedVehicle) && !(saved is SavedShip) && !(saved is SavedBuilding))
		{
			root.gameObject.SetActive(value: false);
			return;
		}
		if (UnitResourceData.Future(saved))
		{
			ResourceWidth.Fit(EditorLayout.Warning(dataDrawer, "Resource settings were saved by a newer mod version. They are preserved; use that version to edit them."));
			return;
		}
		StartingAmmoSettings settings = UnitResourceData.Get(saved);
		Action changed = delegate
		{
			panel.CheckOverride(saved);
			if (targets.Length == 1 && targets[0] == saved)
			{
				RefreshValidation(settings);
			}
		};
		Action structureChanged = delegate
		{
			changed();
			dirty = true;
		};
		ValueWrapperBool valueWrapperBool = new ValueWrapperBool(settings.Enabled);
		valueWrapperBool.RegisterOnChange(this, delegate(bool value)
		{
			settings.Enabled = value;
			structureChanged();
		});
		BoolDataField boolDataField = EditorLayout.Field(dataDrawer, prefabs.BoolFieldPrefab);
		boolDataField.Setup("Override ammo", valueWrapperBool);
		ResourceWidth.Fit(boolDataField);
		if (settings.Enabled)
		{
			Float(dataDrawer, "Ammo per station (%)", settings.Percent, delegate(float value)
			{
				settings.Percent = value;
				changed();
			});
			List<WeaponStation> stations = ((saved.Unit == null || saved.Unit.weaponStations == null) ? new List<WeaponStation>() : saved.Unit.weaponStations.Where((WeaponStation s) => s.Weapons != null && s.Weapons.Any(ResourceAdapter.Supported)).ToList());
			if (settings.Stations != null)
			{
				EmptyDataList emptyDataList = dataDrawer.DrawList(300, settings.Stations, delegate(int index, StationAmmoSetting entry, DataDrawer inner)
				{
					if (entry == null)
					{
						ResourceWidth.Fit(EditorLayout.Warning(inner, "Invalid station rule. Remove this row."));
					}
					else
					{
						List<int> ids = stations.Select((WeaponStation s) => s.Number).Select((Func<byte, int>)((byte n) => n)).ToList();
						List<string> keys = stations.Select(ResourceAdapter.Key).ToList();
						List<string> list = stations.Select((WeaponStation s) => "Station " + s.Number + ": " + ResourceAdapter.Key(s)).ToList();
						int num = ids.FindIndex((int n) => n == entry.Station);
						if (num < 0 || keys[num] != entry.WeaponKey)
						{
							ids.Add(entry.Station);
							keys.Add(entry.WeaponKey);
							list.Add("Missing: " + entry.Station + " / " + entry.WeaponKey);
							num = ids.Count - 1;
						}
						ResourceFields.FullWidth(inner, prefabs.Dropdown, "Station").Setup("", list, num, delegate(int selected)
						{
							entry.Station = ids[selected];
							entry.WeaponKey = keys[selected];
							changed();
						});
						ResourceFields.FullWidth(inner, prefabs.Dropdown, "Quantity").Setup("", new List<string> { "Percentage", "Exact round count" }, entry.ExactCount ? 1 : 0, delegate(int selected)
						{
							entry.ExactCount = selected == 1;
							structureChanged();
						});
						if (entry.ExactCount)
						{
							ValueWrapperInt valueWrapperInt = new ValueWrapperInt(entry.Count);
							valueWrapperInt.RegisterOnChange(this, delegate(int value)
							{
								entry.Count = value;
								changed();
							});
							FloatDataField floatDataField = ResourceFields.FullWidth(inner, prefabs.FloatFieldPrefab, "Rounds (entire station)");
							floatDataField.Setup("", valueWrapperInt);
							ResourceNumberInput.Install(floatDataField);
						}
						else
						{
							Float(inner, "Ammunition (%)", entry.Percent, delegate(float value)
							{
								entry.Percent = value;
								changed();
							});
						}
					}
				}, delegate
				{
					structureChanged();
					return new StationAmmoSetting
					{
						Station = ((stations.Count > 0) ? stations[0].Number : (-1)),
						WeaponKey = ((stations.Count > 0) ? ResourceAdapter.Key(stations[0]) : "")
					};
				}, delegate
				{
					structureChanged();
				});
				emptyDataList.TitleText.text = "Station overrides";
				emptyDataList.AllowSwapItems = false;
				ResourceWidth.Fit(emptyDataList);
			}
			validation = EditorLayout.Warning(dataDrawer, "");
			ResourceWidth.Fit(validation);
			RefreshValidation(settings);
			ResourceWidth.Fit(EditorLayout.Label(dataDrawer, "Optional station overrides replace the default percentage. Exact counts are capped at the installed capacity. Station numbers match the saved loadout."));
		}
		ResourceWidth.Fit(EditorLayout.Label(dataDrawer, "Ammunition applies when this unit spawns in a mission. Guns, launchers and mounted missiles/bombs are supported. Cargo, equipment and countermeasures retain their normal settings."));
	}

	private static void Float(DataDrawer drawer, string label, float initial, Action<float> set)
	{
		ValueWrapperFloat valueWrapperFloat = new ValueWrapperFloat(initial);
		valueWrapperFloat.RegisterOnChange(drawer, delegate(float value)
		{
			set(value);
		});
		FloatDataField floatDataField = ResourceFields.FullWidth(drawer, drawer.Prefabs.FloatFieldPrefab, label);
		floatDataField.Setup("", valueWrapperFloat);
		ResourceNumberInput.Install(floatDataField);
	}

	private void RefreshValidation(StartingAmmoSettings settings)
	{
		if (!(validation == null))
		{
			string text = settings.Validate();
			validation.text = text ?? "";
			validation.gameObject.SetActive(text != null);
		}
	}

	private void OnDestroy()
	{
		if (root != null)
		{
			UnityEngine.Object.Destroy(root.gameObject);
		}
	}
}
