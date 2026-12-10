using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using RiseAndSwine.Levels;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

/// <summary>What one bake did, checked.</summary>
// What one bake did, checked: every record of the level data, every name its
// prefab overrides set (where the value went, or that the game drops it as
// it always has), the terrain data, and the round trip through the saved
// prefab. Anything a prefab could not hold is a failure, and so is a value
// that differs after saving and loading the prefab: the bake is accepted only
// if the prefab carries everything the reader built that the table does not.
public sealed class LevelBakeReport
{
	public readonly List<string> Failures = new List<string>();

	private readonly string m_level;
	private readonly string m_loader;
	private readonly string m_data;
	private readonly string m_prefab;
	private readonly List<LevelBaker.Session.RecordInfo> m_records = new List<LevelBaker.Session.RecordInfo>();
	private string m_terrainPath;
	private int m_terrainSections;
	private int m_terrainBytes;
	private readonly List<(int Record, string Name, string Text)> m_unread = new List<(int, string, string)>();
	private readonly List<string> m_notes = new List<string>();
	private int m_comparedProperties;
	private int m_comparedMembers;

	public LevelBakeReport(string level, string loader, string data, string prefab)
	{
		m_level = level;
		m_loader = loader;
		m_data = data;
		m_prefab = prefab;
	}

	public string Summary
	{
		get
		{
			int parents = m_records.Count(r => r.IsParent);
			int terrain = m_records.Count(r => r.DataType == LevelLoader.DataType.Terrain);
			int overrides = m_records.Count(r => r.HasOverrides);
			return string.Format(CultureInfo.InvariantCulture,
				"{0}: {1} records ({2} groups, {3} terrain, {4} with prefab overrides), {5} values set, {6} skipped as in the game, {7} bytes of terrain data, {8} serialized properties and {9} members compared after saving, {10} failures",
				m_prefab, m_records.Count, parents, terrain, overrides,
				m_records.Sum(r => r.Members.Count(m => m.Kind != "skipped")),
				m_records.Sum(r => r.Members.Count(m => m.Kind == "skipped")),
				m_terrainBytes, m_comparedProperties, m_comparedMembers, Failures.Count);
		}
	}

	public void Fail(string message)
	{
		Failures.Add(message);
	}

	// Something the reviewer should know that does not stop the bake.
	public void Note(string message)
	{
		m_notes.Add(message);
	}

	internal void Terrain(string path, int sections, int bytes)
	{
		m_terrainPath = path;
		m_terrainSections = sections;
		m_terrainBytes = bytes;
	}

	// Compares the scene the reader built with the saved prefab: the table,
	// and for the groups and the records with prefab overrides the same
	// objects and components, every serialized value (floats bit for bit,
	// references to the same asset or to the same place in the record), and
	// every member the level data set, read back through the same field or
	// property. References between records are failures too: each record is
	// instantiated on its own.
	internal void VerifyRoundTrip(GameObject liveRoot, GameObject savedRoot, List<LevelBaker.Session.RecordInfo> records)
	{
		m_records.AddRange(records);
		CompareSerialized("the record table", liveRoot.transform, savedRoot.transform, liveRoot.GetComponent<BakedLevel>(), savedRoot.GetComponent<BakedLevel>());
		foreach (LevelBaker.Session.RecordInfo record in records)
		{
			string where = $"record {record.Index} ({record.Name})";
			if (record.Unread != null)
			{
				m_unread.Add((record.Index, record.Name, record.Unread));
			}
			if (record.Object == null)
			{
				// A row only; the table was compared above.
				continue;
			}
			Transform saved = Find(savedRoot.transform, SiblingPath(liveRoot.transform, record.Object.transform));
			if (saved == null)
			{
				Fail($"{where}: missing from the saved prefab.");
				continue;
			}
			if (record.IsParent)
			{
				if (PrefabUtility.IsPartOfPrefabInstance(saved.gameObject))
				{
					Fail($"{where}: the group was saved inside a prefab instance.");
				}
				CompareObject(where, record.Object.transform, saved, record.Object.transform, saved, false);
				continue;
			}
			// A record with prefab overrides must stay a nested instance of
			// its template, or it would stop following the template.
			if (PrefabUtility.GetNearestPrefabInstanceRoot(saved.gameObject) != saved.gameObject ||
				PrefabUtility.GetCorrespondingObjectFromSource(saved.gameObject) != record.Template)
			{
				Fail($"{where}: the saved object is not a nested instance of its template {AssetDatabase.GetAssetPath(record.Template)}.");
			}
			// It keeps only the level's overrides, so every other value of the
			// template reaches it, as it reaches the binary loader's copy.
			foreach (PropertyModification modification in PrefabUtility.GetPropertyModifications(saved.gameObject) ?? Array.Empty<PropertyModification>())
			{
				if (!LevelBaker.Session.IsLevelOverride(modification))
				{
					Fail($"{where}: the saved instance overrides {(modification.target != null ? modification.target.GetType().Name : null)}.{modification.propertyPath}, which is not a value the level data sets on a MonoBehaviour.");
				}
			}
			if (PrefabUtility.GetRemovedComponents(saved.gameObject).Count > 0 || PrefabUtility.GetRemovedGameObjects(saved.gameObject).Count > 0)
			{
				Fail($"{where}: the saved instance removes part of its template, which the level data cannot do.");
			}
			foreach (Transform live in record.Object.GetComponentsInChildren<Transform>(true))
			{
				Transform counterpart = Find(saved, SiblingPath(record.Object.transform, live));
				if (counterpart == null)
				{
					Fail($"{where}: {LevelBaker.Session.RelativePath(record.Object.transform, live)} is missing from the saved prefab.");
					continue;
				}
				CompareObject(where, record.Object.transform, saved, live, counterpart, true);
			}
			foreach (LevelBaker.Session.Member member in record.Members)
			{
				if (member.Kind == "skipped" || member.Nested || member.Component == null)
				{
					continue;
				}
				CompareMember(where, record.Object.transform, saved, member);
			}
		}
	}

	private void CompareObject(string where, Transform liveRecord, Transform savedRecord, Transform live, Transform saved, bool components)
	{
		string path = LevelBaker.Session.RelativePath(liveRecord, live);
		GameObject a = live.gameObject;
		GameObject b = saved.gameObject;
		if (a.name != b.name || a.activeSelf != b.activeSelf || a.layer != b.layer || a.tag != b.tag || live.childCount != saved.childCount)
		{
			Fail($"{where}: {path} differs after saving (name, active, layer, tag or children).");
		}
		if (!SameBits(live.localPosition, saved.localPosition) || !SameBits(live.localRotation, saved.localRotation) || !SameBits(live.localScale, saved.localScale))
		{
			Fail($"{where}: {path} has a different local transform after saving: {Bits(live)} became {Bits(saved)}.");
		}
		if (!components)
		{
			return;
		}
		Component[] liveComponents = a.GetComponents<Component>();
		Component[] savedComponents = b.GetComponents<Component>();
		if (!liveComponents.Select(component => component != null ? component.GetType() : null)
			.SequenceEqual(savedComponents.Select(component => component != null ? component.GetType() : null)))
		{
			Fail($"{where}: {path} has different components after saving.");
			return;
		}
		for (int i = 0; i < liveComponents.Length; i++)
		{
			if (liveComponents[i] == null)
			{
				Fail($"{where}: {path} has a missing script.");
				continue;
			}
			CompareSerialized($"{where}: {path} {liveComponents[i].GetType().Name}", liveRecord, savedRecord, liveComponents[i], savedComponents[i]);
		}
		CompareSerialized($"{where}: {path} GameObject", liveRecord, savedRecord, a, b);
	}

	private static readonly HashSet<string> s_prefabBookkeeping = new HashSet<string>(StringComparer.Ordinal)
	{
		"m_CorrespondingSourceObject", "m_PrefabInstance", "m_PrefabAsset",
	};

	private void CompareSerialized(string where, Transform liveRecord, Transform savedRecord, Object live, Object saved)
	{
		var a = new SerializedObject(live);
		var b = new SerializedObject(saved);
		SerializedProperty pa = a.GetIterator();
		SerializedProperty pb = b.GetIterator();
		bool enterA = true;
		bool enterB = true;
		while (true)
		{
			bool hasA = pa.Next(enterA);
			bool hasB = pb.Next(enterB);
			if (!hasA || !hasB)
			{
				if (hasA != hasB)
				{
					Fail($"{where}: different serialized layout after saving.");
				}
				return;
			}
			if (pa.propertyPath != pb.propertyPath || pa.propertyType != pb.propertyType)
			{
				Fail($"{where}: serialized property {pa.propertyPath} became {pb.propertyPath} after saving.");
				return;
			}
			// A reference is compared as what it points at, not by its file
			// and path IDs, which differ between the scene and the prefab. A
			// string is compared whole: its characters are child properties,
			// which would make the count in the report follow the length of
			// every string, m_EditorClassIdentifier's namespace included.
			enterA = enterB = !s_prefabBookkeeping.Contains(pa.name) &&
				pa.propertyType != SerializedPropertyType.String &&
				pa.propertyType != SerializedPropertyType.ObjectReference &&
				pa.propertyType != SerializedPropertyType.ExposedReference &&
				pa.propertyType != SerializedPropertyType.ManagedReference;
			if (s_prefabBookkeeping.Contains(pa.name))
			{
				continue;
			}
			if (pa.propertyType == SerializedPropertyType.ManagedReference)
			{
				Fail($"{where}: {pa.propertyPath} is a [SerializeReference] value, which the bake does not compare.");
				continue;
			}
			m_comparedProperties++;
			string valueA = Value(pa, liveRecord, out bool crossA);
			string valueB = Value(pb, savedRecord, out _);
			if (valueA != valueB)
			{
				Fail($"{where}: {pa.propertyPath} is {valueA} in the bake and {valueB} in the saved prefab.");
			}
			if (crossA && pa.name != "m_Father" && pa.name != "m_Children" && pa.name != "m_GameObject")
			{
				Fail($"{where}: {pa.propertyPath} refers to another record ({valueA}); records are instantiated one at a time.");
			}
		}
	}

	private static string Value(SerializedProperty property, Transform record, out bool crossRecord)
	{
		crossRecord = false;
		switch (property.propertyType)
		{
			case SerializedPropertyType.Integer:
			case SerializedPropertyType.LayerMask:
			case SerializedPropertyType.Character:
			case SerializedPropertyType.ArraySize:
			case SerializedPropertyType.FixedBufferSize:
				return property.longValue.ToString(CultureInfo.InvariantCulture);
			case SerializedPropertyType.Enum:
				return property.intValue.ToString(CultureInfo.InvariantCulture);
			case SerializedPropertyType.Boolean:
				return property.boolValue ? "true" : "false";
			case SerializedPropertyType.Float:
				return property.numericType == SerializedPropertyNumericType.Double ?
					BitConverter.DoubleToInt64Bits(property.doubleValue).ToString("x16", CultureInfo.InvariantCulture) :
					BitConverter.SingleToInt32Bits(property.floatValue).ToString("x8", CultureInfo.InvariantCulture);
			case SerializedPropertyType.String:
				return "\"" + property.stringValue + "\"";
			case SerializedPropertyType.ObjectReference:
			case SerializedPropertyType.ExposedReference:
				return Describe(property.propertyType == SerializedPropertyType.ObjectReference ? property.objectReferenceValue : property.exposedReferenceValue, record, out crossRecord);
			case SerializedPropertyType.AnimationCurve:
				return string.Join(";", property.animationCurveValue.keys.Select(k => $"{Bits(k.time)},{Bits(k.value)},{Bits(k.inTangent)},{Bits(k.outTangent)}"));
			case SerializedPropertyType.Gradient:
				Gradient gradient = property.gradientValue;
				return string.Join(";", gradient.colorKeys.Select(k => $"{k.color}@{Bits(k.time)}")) + "|" + string.Join(";", gradient.alphaKeys.Select(k => $"{Bits(k.alpha)}@{Bits(k.time)}"));
			default:
				return property.hasChildren ? string.Empty : property.propertyType.ToString();
		}
	}

	// A reference, independent of the copy it is read from: an asset by path
	// and file ID, a part of the level by its sibling indices from the record
	// (names repeat: level_24 has three records called Bridge) and the
	// component's index on its object, with the names for the reader.
	private static string Describe(Object target, Transform record, out bool crossRecord)
	{
		crossRecord = false;
		if (target == null)
		{
			return "null";
		}
		Transform transform = target is GameObject go ? go.transform : target is Component c ? c.transform : null;
		string component = target is Component part ? "#" + Array.IndexOf(part.GetComponents<Component>(), part) : string.Empty;
		if (transform != null && (transform == record || transform.IsChildOf(record)))
		{
			return $"record:{string.Join(".", SiblingPath(record, transform))} ({LevelBaker.Session.RelativePath(record, transform)}):{target.GetType().Name}{component}";
		}
		if (transform != null && (record.root == transform.root))
		{
			crossRecord = true;
			return $"level:{string.Join(".", SiblingPath(record.root, transform))} ({LevelBaker.Session.RelativePath(record.root, transform)}):{target.GetType().Name}{component}";
		}
		if (EditorUtility.IsPersistent(target) && AssetDatabase.TryGetGUIDAndLocalFileIdentifier(target, out string guid, out long fileId))
		{
			return $"asset:{guid}:{fileId}";
		}
		return "unsaved " + target.GetType().Name + " '" + target.name + "'";
	}

	private void CompareMember(string where, Transform liveRecord, Transform savedRecord, LevelBaker.Session.Member member)
	{
		Component live = member.Component;
		Transform savedObject = Find(savedRecord, SiblingPath(liveRecord, live.transform));
		Component[] candidates = savedObject != null ? savedObject.GetComponents(live.GetType()) : Array.Empty<Component>();
		int index = Array.IndexOf(live.GetComponents(live.GetType()), live);
		if (index < 0 || index >= candidates.Length)
		{
			Fail($"{where}: {member.Owner}.{member.Name} is on a component the saved prefab lacks.");
			return;
		}
		Component saved = candidates[index];
		if (member.Info is PropertyInfo property && !property.CanRead)
		{
			Fail($"{where}: {member.Path} {member.Owner}.{member.Name} is set through a write-only property, so the bake cannot read back whether the prefab holds its value.");
			return;
		}
		m_comparedMembers++;
		object a = MemberValue(live, member);
		object b = MemberValue(saved, member);
		if (!DeepEqual(a, b, liveRecord, savedRecord, 0))
		{
			Fail($"{where}: {member.Path} {member.Owner}.{member.Name} ({member.Kind}) is {Show(a)} in the bake and {Show(b)} in the saved prefab: a prefab cannot hold this value.");
		}
	}

	private static object MemberValue(Component component, LevelBaker.Session.Member member)
	{
		switch (member.Info)
		{
			case FieldInfo field:
				return field.GetValue(component);
			case PropertyInfo property:
				return property.CanRead ? property.GetValue(component, null) : null;
		}
		switch (component)
		{
			case Transform t when member.Name == "m_LocalPosition":
				return t.localPosition;
			case Transform t when member.Name == "m_LocalRotation":
				return t.localRotation;
			case Transform t when member.Name == "m_LocalScale":
				return t.localScale;
			case Camera c when member.Name == "m_BackGroundColor":
				return c.backgroundColor;
			case Camera c when member.Name == "orthographic size":
				return c.orthographicSize;
			case BoxCollider b when member.Name == "m_Center":
				return b.center;
			case BoxCollider b when member.Name == "m_Size":
				return b.size;
			case Behaviour b when member.Name == "m_Enabled":
				return b.enabled;
			case ParticleSystem p when member.Name == "InitialModule.startLifetime":
				return p.main.startLifetimeMultiplier;
			case ParticleSystem p when member.Name == "InitialModule.startSpeed":
				return p.main.startSpeedMultiplier;
		}
		throw new InvalidOperationException($"LevelBakeReport: no reader for the engine value {member.Owner}.{member.Name}.");
	}

	private static bool DeepEqual(object a, object b, Transform liveRecord, Transform savedRecord, int depth)
	{
		if (depth > 16)
		{
			return false;
		}
		if (a is Object || b is Object)
		{
			Object ob = b as Object;
			return Describe(a as Object, liveRecord, out _) == Describe(ob, savedRecord, out _);
		}
		if (a == null || b == null)
		{
			return a == null && b == null;
		}
		if (a.GetType() != b.GetType())
		{
			return false;
		}
		switch (a)
		{
			case float fa:
				return BitConverter.SingleToInt32Bits(fa) == BitConverter.SingleToInt32Bits((float)b);
			case double da:
				return BitConverter.DoubleToInt64Bits(da) == BitConverter.DoubleToInt64Bits((double)b);
			case string _:
			case bool _:
			case Enum _:
				return a.Equals(b);
		}
		if (a.GetType().IsPrimitive)
		{
			return a.Equals(b);
		}
		if (a is AnimationCurve ca)
		{
			// The keys live in native memory; the managed object holds a pointer.
			var cb = (AnimationCurve)b;
			return ca.preWrapMode == cb.preWrapMode && ca.postWrapMode == cb.postWrapMode &&
				DeepEqual(ca.keys, cb.keys, liveRecord, savedRecord, depth + 1);
		}
		if (a is IList la)
		{
			var lb = (IList)b;
			if (la.Count != lb.Count)
			{
				return false;
			}
			for (int i = 0; i < la.Count; i++)
			{
				if (!DeepEqual(la[i], lb[i], liveRecord, savedRecord, depth + 1))
				{
					return false;
				}
			}
			return true;
		}
		foreach (FieldInfo field in a.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
		{
			if (!DeepEqual(field.GetValue(a), field.GetValue(b), liveRecord, savedRecord, depth + 1))
			{
				return false;
			}
		}
		return true;
	}

	private static string Show(object value)
	{
		switch (value)
		{
			case null:
				return "null";
			case Object o:
				return o == null ? "null" : o.GetType().Name + " '" + o.name + "'";
			case float f:
				return f.ToString("R", CultureInfo.InvariantCulture);
			case IList list:
				return value.GetType().Name + "[" + list.Count + "]";
			default:
				return value.ToString();
		}
	}

	private static List<int> SiblingPath(Transform root, Transform target)
	{
		var path = new List<int>();
		for (Transform t = target; t != null && t != root; t = t.parent)
		{
			path.Add(t.GetSiblingIndex());
		}
		path.Reverse();
		return path;
	}

	private static Transform Find(Transform root, List<int> path)
	{
		Transform t = root;
		foreach (int index in path)
		{
			if (index >= t.childCount)
			{
				return null;
			}
			t = t.GetChild(index);
		}
		return t;
	}

	private static bool SameBits(Vector3 a, Vector3 b) => Bits(a.x) == Bits(b.x) && Bits(a.y) == Bits(b.y) && Bits(a.z) == Bits(b.z);

	private static bool SameBits(Quaternion a, Quaternion b) => Bits(a.x) == Bits(b.x) && Bits(a.y) == Bits(b.y) && Bits(a.z) == Bits(b.z) && Bits(a.w) == Bits(b.w);

	private static string Bits(float value) => BitConverter.SingleToInt32Bits(value).ToString("x8", CultureInfo.InvariantCulture);

	private static string Bits(Transform t) => $"p({Bits(t.localPosition.x)},{Bits(t.localPosition.y)},{Bits(t.localPosition.z)}) r({Bits(t.localRotation.x)},{Bits(t.localRotation.y)},{Bits(t.localRotation.z)},{Bits(t.localRotation.w)}) s({Bits(t.localScale.x)},{Bits(t.localScale.y)},{Bits(t.localScale.z)})";

	public void Write(string path)
	{
		var text = new StringBuilder();
		text.AppendLine($"# Baked level {m_level}");
		text.AppendLine();
		text.AppendLine("Written by the Editor level baker (`Assets/Editor/LevelBake/LevelBaker.cs`); do not edit. Rebake with `LevelBaker.BakeAll()`; an unchanged level rebakes to the same bytes.");
		text.AppendLine();
		text.AppendLine($"- Loader: `{m_loader}`");
		text.AppendLine($"- Level data: `{m_data}`");
		text.AppendLine($"- Prefab: `{m_prefab}`");
		text.AppendLine($"- {Summary}");
		text.AppendLine();
		text.AppendLine("## Result");
		text.AppendLine();
		if (Failures.Count == 0)
		{
			text.AppendLine("Every record is in the table. Every value the level data sets on a record with prefab overrides is in the prefab, or for an engine value in the table, and survived saving and loading it. Nothing the level data sets was left out, apart from the names the game itself drops (listed below).");
		}
		else
		{
			foreach (string failure in Failures)
			{
				text.AppendLine("- FAILED: " + failure.Replace("\n", "\n  "));
			}
		}
		foreach (string note in m_notes)
		{
			text.AppendLine("- Note: " + note);
		}
		text.AppendLine();

		text.AppendLine("## Names the level data sets");
		text.AppendLine();
		text.AppendLine("Grouped by type: where each value went, how many records set it. BakedLevelLoader sets an engine value after the copy wakes, as the binary loader does; the copy wakes with every other value already set, so Awake and OnEnable see it (`tools/namecheck` lists every initializer that reads one, LevelInitReads). A value written through a property or into a component the data adds ran code in the bake.");
		text.AppendLine();
		text.AppendLine("| Type | Name | Applied as | Records |");
		text.AppendLine("|---|---|---|---|");
		foreach (var group in m_records.SelectMany(r => r.Members.Select(m => (r.Index, m)))
			.GroupBy(x => (x.m.Owner, x.m.Name, x.m.Kind))
			.OrderBy(g => g.Key.Owner, StringComparer.Ordinal).ThenBy(g => g.Key.Name, StringComparer.Ordinal))
		{
			text.AppendLine($"| {group.Key.Owner} | `{group.Key.Name}` | {group.Key.Kind} | {group.Select(x => x.Index).Distinct().Count()} |");
		}
		text.AppendLine();

		text.AppendLine("## Override text the game never reads");
		text.AppendLine();
		text.AppendLine("ObjectDeserializer stops at the first block it does not consume (a HingeJoint value, for example), so the rest of that object's overrides never reached the game's objects. The baked level leaves them out too.");
		text.AppendLine();
		if (m_unread.Count == 0)
		{
			text.AppendLine("None.");
		}
		foreach (var unread in m_unread)
		{
			text.AppendLine($"- Record {unread.Record} `{unread.Name}`:");
			text.AppendLine();
			text.AppendLine("  ```");
			foreach (string line in unread.Text.Replace("\r\n", "\n").TrimEnd('\n').Split('\n'))
			{
				text.AppendLine("  " + line.Replace("\t", "  "));
			}
			text.AppendLine("  ```");
		}
		text.AppendLine();

		List<LevelBaker.Session.RecordInfo> added = m_records.Where(r => r.Added.Count > 0).ToList();
		text.AppendLine("## Components the level data adds");
		text.AppendLine();
		if (added.Count == 0)
		{
			text.AppendLine("None.");
		}
		foreach (LevelBaker.Session.RecordInfo record in added)
		{
			text.AppendLine($"- Record {record.Index} `{record.Name}`: " + string.Join(", ", record.Added));
		}
		text.AppendLine();

		text.AppendLine("## Terrain");
		text.AppendLine();
		text.AppendLine(m_terrainSections == 0 ? "None." :
			string.Format(CultureInfo.InvariantCulture, "{0} sections, {1} bytes, copied unchanged from the level data into `{2}`. Each section, read back through the game's reader, consumed exactly its bytes and built the same terrain as the level data did; the table keeps where each one starts and ends and a hash of its bytes, which BakedLevelLoader checks.", m_terrainSections, m_terrainBytes, m_terrainPath));
		text.AppendLine();

		text.AppendLine("## Records with prefab overrides");
		text.AppendLine();
		text.AppendLine(string.Format(CultureInfo.InvariantCulture,
			"The prefab's table has all {0} records in the order the binary loader creates them (an index is `DynamicObject.LoaderRecord`); these are the ones with objects in the prefab.",
			m_records.Count));
		text.AppendLine();
		text.AppendLine("| # | Name | Template | Values set |");
		text.AppendLine("|---|---|---|---|");
		foreach (LevelBaker.Session.RecordInfo record in m_records.Where(r => r.HasOverrides))
		{
			string values = string.Join(", ", record.Members.Where(m => !m.Nested).Select(m => $"{(m.Path == "." ? string.Empty : m.Path + " ")}{m.Owner}.{m.Name}{(m.Kind == "skipped" ? " (skipped)" : string.Empty)}"));
			text.AppendLine($"| {record.Index} | `{record.Name}` | {AssetDatabase.GetAssetPath(record.Template)} | {values} |");
		}
		File.WriteAllText(path, text.ToString().Replace("\r\n", "\n"));
	}
}
