using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using Newtonsoft.Json;
using Newtonsoft.Json.Serialization;
using NuclearOption.SavedMission;

namespace NOEditorTools;

public static class ObjectiveAISettings
{
	private sealed class Setting
	{
		internal bool Ignore;
	}

	private sealed class Provider : IValueProvider
	{
		public object GetValue(object target)
		{
			return Get((SavedObjective)target);
		}

		public void SetValue(object target, object value)
		{
			Set((SavedObjective)target, value is bool && (bool)value);
		}
	}

	public const string PropertyName = "NOEditorToolsIgnoreByAI";

	private static readonly ConditionalWeakTable<SavedObjective, Setting> values = new ConditionalWeakTable<SavedObjective, Setting>();

	public static bool Get(SavedObjective saved)
	{
		if (saved != null && values.TryGetValue(saved, out var value))
		{
			return value.Ignore;
		}
		return false;
	}

	public static void Set(SavedObjective saved, bool ignore)
	{
		if (saved != null)
		{
			values.GetOrCreateValue(saved).Ignore = ignore;
		}
	}

	public static List<Objective> Filter(List<Objective> source)
	{
		if (source == null || !source.Any((Objective o) => o != null && Get(o.SavedObjective)))
		{
			return source;
		}
		return source.Where((Objective o) => o == null || !Get(o.SavedObjective)).ToList();
	}

	internal static void Extend(Type type, IList<JsonProperty> properties)
	{
		if (typeof(SavedObjective).IsAssignableFrom(type) && !properties.Any((JsonProperty p) => p.PropertyName == "NOEditorToolsIgnoreByAI"))
		{
			properties.Add(new JsonProperty
			{
				PropertyName = "NOEditorToolsIgnoreByAI",
				PropertyType = typeof(bool),
				DeclaringType = type,
				Readable = true,
				Writable = true,
				ValueProvider = new Provider(),
				TypeNameHandling = TypeNameHandling.None,
				ShouldSerialize = (object target) => Get((SavedObjective)target)
			});
		}
	}
}
