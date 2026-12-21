using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using Newtonsoft.Json.Serialization;
using NuclearOption.SavedMission;

namespace NOEditorTools;

internal static class UnitResourceData
{
	private sealed class Extra
	{
		internal JObject Raw = new JObject();

		internal StartingAmmoSettings Ammo = new StartingAmmoSettings();

		internal bool Future;
	}

	private sealed class Provider : IValueProvider
	{
		public object GetValue(object target)
		{
			return Write((SavedUnit)target);
		}

		public void SetValue(object target, object value)
		{
			Read((SavedUnit)target, value as JObject);
		}
	}

	internal const string PropertyName = "NOEditorTools";

	private static readonly ConditionalWeakTable<SavedUnit, Extra> data = new ConditionalWeakTable<SavedUnit, Extra>();

	internal static StartingAmmoSettings Get(SavedUnit unit)
	{
		return data.GetOrCreateValue(unit).Ammo;
	}

	internal static bool Future(SavedUnit unit)
	{
		return data.GetOrCreateValue(unit).Future;
	}

	internal static void Extend(Type type, IList<JsonProperty> properties)
	{
		if (typeof(SavedUnit).IsAssignableFrom(type) && !properties.Any((JsonProperty p) => p.PropertyName == "NOEditorTools"))
		{
			properties.Add(new JsonProperty
			{
				PropertyName = "NOEditorTools",
				PropertyType = typeof(JObject),
				DeclaringType = type,
				Readable = true,
				Writable = true,
				ValueProvider = new Provider(),
				ObjectCreationHandling = ObjectCreationHandling.Replace,
				TypeNameHandling = TypeNameHandling.None,
				ShouldSerialize = (object target) => HasData((SavedUnit)target)
			});
		}
	}

	private static bool HasData(SavedUnit unit)
	{
		if (!data.TryGetValue(unit, out var value))
		{
			return false;
		}
		if (!value.Raw.HasValues && !value.Ammo.Enabled && value.Ammo.Percent == 100f)
		{
			return (value.Ammo.Stations?.Count ?? 0) > 0;
		}
		return true;
	}

	internal static JObject Write(SavedUnit unit)
	{
		Extra orCreateValue = data.GetOrCreateValue(unit);
		JObject jObject = (JObject)orCreateValue.Raw.DeepClone();
		if (orCreateValue.Future)
		{
			return jObject;
		}
		jObject["Version"] = 1;
		JObject jObject2 = (jObject["StartingAmmo"] as JObject) ?? new JObject();
		jObject2.Merge(JObject.FromObject(orCreateValue.Ammo), new JsonMergeSettings
		{
			MergeArrayHandling = MergeArrayHandling.Replace
		});
		jObject["StartingAmmo"] = jObject2;
		return jObject;
	}

	internal static void Read(SavedUnit unit, JObject json)
	{
		Extra orCreateValue = data.GetOrCreateValue(unit);
		orCreateValue.Raw = ((json == null) ? new JObject() : ((JObject)json.DeepClone()));
		orCreateValue.Future = (int?)orCreateValue.Raw["Version"] > 1;
		orCreateValue.Ammo = (orCreateValue.Future ? new StartingAmmoSettings() : (orCreateValue.Raw["StartingAmmo"]?.ToObject<StartingAmmoSettings>(JsonSerializer.Create(new JsonSerializerSettings
		{
			TypeNameHandling = TypeNameHandling.None
		})) ?? new StartingAmmoSettings()));
	}

	internal static void Copy(SavedUnit source, SavedUnit destination)
	{
		Read(destination, HasData(source) ? Write(source) : null);
	}
}
