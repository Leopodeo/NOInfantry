using System.Collections.Generic;
using System.Globalization;
using System.Text;

namespace NOEditorTools;

public static class TriggerHistoryExport
{
	private static string Cell(string value)
	{
		return (value ?? "").Replace("\t", " ").Replace("\r", " ").Replace("\n", " ");
	}

	public static string ToTsv(string mission, IEnumerable<TriggerRecord> entries)
	{
		StringBuilder stringBuilder = new StringBuilder("Sequence\tMission seconds\tUTC\tEvent\tName\tType\tSource\tDetails\tMission\n");
		foreach (TriggerRecord entry in entries)
		{
			stringBuilder.Append(entry.Sequence.ToString(CultureInfo.InvariantCulture)).Append('\t').Append(entry.MissionSeconds.ToString("0.000", CultureInfo.InvariantCulture))
				.Append('\t')
				.Append(entry.Utc.ToString("O", CultureInfo.InvariantCulture))
				.Append('\t')
				.Append(entry.Kind)
				.Append('\t')
				.Append(Cell(entry.Name))
				.Append('\t')
				.Append(Cell(entry.Type))
				.Append('\t')
				.Append(Cell(entry.Source))
				.Append('\t')
				.Append(Cell(entry.Details))
				.Append('\t')
				.Append(Cell(mission))
				.Append('\n');
		}
		return stringBuilder.ToString();
	}
}
