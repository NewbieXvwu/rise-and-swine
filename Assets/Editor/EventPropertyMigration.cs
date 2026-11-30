using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;

// One-time migration of EventProperty from a class name (m_eventTypeName:
// "None", "UIEvent", "TimeBombExplodeEvent") to the EventProperty.EventType
// enum (m_eventType). It has already been applied to every prefab and scene;
// it is kept to show how the data was rewritten.
//
// Unity wrote every file; nothing was edited by hand. Prefabs and scenes are
// reserialized rather than opened, because opening them runs edit-mode
// scripts that move objects and swap materials.
//  1. EventProperty temporarily kept `public string m_eventTypeName` and
//     converted it in ISerializationCallbackReceiver.OnAfterDeserialize
//     ("UIEvent" -> UI and so on). Reserialize() wrote m_eventType next to the
//     old key, and Verify() checked every pair.
//  2. m_eventTypeName and the callback were deleted from EventProperty, and
//     Reserialize() ran again, which drops the key Unity no longer knows.
// Afterwards no file contains m_eventTypeName and both methods do nothing.
// Reserializing a scene still loads it: NeatLayout ([ExecuteInEditMode]) moved
// three buttons in MainMenu.unity, and those three m_LocalPosition lines were
// put back by hand. All 546 instances (497 None, 48 UIEvent, 1
// TimeBombExplodeEvent) kept their m_parameters unchanged.
public static class EventPropertyMigration
{
	private const string LegacyKey = "m_eventTypeName:";

	private static readonly Dictionary<string, EventProperty.EventType> LegacyNames = new Dictionary<string, EventProperty.EventType>
	{
		{ "None", EventProperty.EventType.None },
		{ "UIEvent", EventProperty.EventType.UI },
		{ "TimeBombExplodeEvent", EventProperty.EventType.TimeBombExplode },
	};

	// m_event:
	//   m_eventType: 1
	//   m_eventTypeName: UIEvent
	private static readonly Regex Pair = new Regex(@"^(\s*)m_event:\n\1  m_eventType: (\d+)\n\1  m_eventTypeName: (\S*)\n", RegexOptions.Multiline);

	[MenuItem("Tools/Rise and Swine/EventProperty Migration/Reserialize")]
	public static string Reserialize()
	{
		string[] paths = LegacyFiles().ToArray();
		AssetDatabase.ForceReserializeAssets(paths);
		return $"Reserialized {paths.Length} files";
	}

	[MenuItem("Tools/Rise and Swine/EventProperty Migration/Verify")]
	public static string Verify()
	{
		var counts = new SortedDictionary<string, int>(StringComparer.Ordinal);
		var problems = new StringBuilder();
		foreach (string path in LegacyFiles())
		{
			string text = File.ReadAllText(path).Replace("\r\n", "\n");
			int legacyCount = Regex.Matches(text, "^\\s*" + LegacyKey, RegexOptions.Multiline).Count;
			MatchCollection pairs = Pair.Matches(text);
			if (pairs.Count != legacyCount)
			{
				problems.AppendLine($"{path}: {legacyCount} {LegacyKey} keys but {pairs.Count} m_eventType/m_eventTypeName pairs");
			}
			foreach (Match pair in pairs)
			{
				string name = pair.Groups[3].Value;
				int value = int.Parse(pair.Groups[2].Value);
				if (!LegacyNames.TryGetValue(name, out EventProperty.EventType expected) || (int)expected != value)
				{
					problems.AppendLine($"{path}: \"{name}\" was migrated to {value}");
				}
				string key = $"{name} -> {(EventProperty.EventType)value}";
				counts[key] = counts.TryGetValue(key, out int count) ? count + 1 : 1;
			}
		}
		string summary = string.Join(", ", counts.Select(c => $"{c.Key}: {c.Value}"));
		return problems.Length == 0 ? $"OK. {summary}" : $"FAILED. {summary}\n{problems}";
	}

	private static IEnumerable<string> LegacyFiles()
	{
		return AssetDatabase.FindAssets("t:Prefab", new[] { "Assets" })
			.Concat(AssetDatabase.FindAssets("t:Scene", new[] { "Assets" }))
			.Select(AssetDatabase.GUIDToAssetPath)
			.Distinct()
			.OrderBy(p => p, StringComparer.Ordinal)
			.Where(p => File.ReadAllText(p).Contains(LegacyKey));
	}
}
