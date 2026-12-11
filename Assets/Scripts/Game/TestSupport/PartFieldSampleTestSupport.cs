#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Text;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// The sample I2-7 of the resource IDs note must reproduce when it turns
	/// the serialized part fields (BasePart.m_partType, the level managers' part
	/// counts, part boxes, challenges, GameData's skins, the cake race table,
	/// gadget buttons and part counters) from the part enum into
	/// ResourceId and migrates the data: every part value Unity deserializes
	/// from a prefab or ScriptableObject asset under Assets (Assets/Tests left
	/// out), baked levels included, as its legacy integer. A value is found by
	/// walking each first-party component and asset by Unity's serialization
	/// rules, so a field the inventory missed is in it too. Recorded on the
	/// enum code; after I2-7 an ID is written as LegacyPartIds.ToInteger gives
	/// it and a renamed field under its old name (s_formerNames), so the file
	/// must not change. Scenes are not opened here (no test may); I2-7 checks
	/// their two scenes with part fields (CakeRaceMenu, KingPigFeed) itself.
	/// The level and episode definitions are left out: their IDs are not
	/// parts, and namecheck pins their data, the race levels' unlockable
	/// parts included.
	/// Only assets are loaded: no game code runs and no object is made.
	/// </summary>
	public static class PartFieldSampleTestSupport
	{
		private const BindingFlags InstanceFields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

		// Unity serializes at most this deep; deeper values are not data.
		private const int MaxDepth = 10;

		// The part enum, from the table row's property of that type: new code
		// must not name the enum (tools/namecheck, known-part-type-uses.txt).
		private static readonly Type s_partType = typeof(LegacyPartIds.Row).GetProperty(nameof(LegacyPartIds.Row.LegacyType)).PropertyType;

		// "Type.newName" -> the name the field had when the sample was recorded.
		// I2-7 adds a line for each field it renames.
		private static readonly Dictionary<string, string> s_formerNames = new Dictionary<string, string>(StringComparer.Ordinal)
		{
			// I2-7a: the part's identity, the enum's integer before.
			["BasePart.m_partId"] = "m_partType",
		};

		/// <summary>
		/// One line per part value: asset path, object path in the prefab (empty
		/// for a ScriptableObject), component type with its index among the
		/// object's components of that type, field path, and the legacy integer.
		/// Prefabs first, then ScriptableObject assets, each in path order.
		/// </summary>
		public static string Sample()
		{
			if (s_partType == null || !s_partType.IsEnum)
			{
				throw new InvalidOperationException("LegacyPartIds.Row.LegacyType is not the part enum any more; update PartFieldSampleTestSupport");
			}
			var text = new StringBuilder();
			text.Append("# asset | object | component#index | field = legacy part integer\n");
			int values = 0;
			foreach (string path in Paths("t:Prefab"))
			{
				GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
				if (prefab == null)
				{
					continue;
				}
				foreach (Transform transform in prefab.GetComponentsInChildren<Transform>(true))
				{
					var seen = new Dictionary<Type, int>();
					foreach (Component component in transform.GetComponents<Component>())
					{
						if (component == null || !FirstParty(component.GetType()))
						{
							continue;
						}
						int index = seen.TryGetValue(component.GetType(), out int count) ? count : 0;
						seen[component.GetType()] = index + 1;
						string owner = path + " | " + ObjectPath(prefab.transform, transform) + " | " + component.GetType().Name + "#" + index.ToString(CultureInfo.InvariantCulture);
						values += Walk(text, owner, component, component.GetType(), "", 0);
					}
				}
			}
			foreach (string path in Paths("t:ScriptableObject"))
			{
				foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(path))
				{
					// The level and episode definitions hold level and episode IDs, not
					// parts, and the race levels' unlockable parts were ResourceIds when
					// they were written; namecheck pins all of their data, those parts
					// included (tools/namecheck/expected/level-definitions.txt).
					if (asset is ScriptableObject scriptable && FirstParty(scriptable.GetType()) && !(asset is LevelDefinition) && !(asset is EpisodeDefinition))
					{
						values += Walk(text, path + " |  | " + scriptable.GetType().Name + "#0", scriptable, scriptable.GetType(), "", 0);
					}
				}
			}
			text.Append("# ").Append(values.ToString(CultureInfo.InvariantCulture)).Append(" part values\n");
			return text.ToString();
		}

		private static IEnumerable<string> Paths(string filter)
		{
			return AssetDatabase.FindAssets(filter, new[] { "Assets" })
				.Select(AssetDatabase.GUIDToAssetPath)
				.Where(path => !path.StartsWith("Assets/Tests/", StringComparison.Ordinal))
				.Distinct(StringComparer.Ordinal)
				.OrderBy(path => path, StringComparer.Ordinal);
		}

		// The game's own assemblies: the predefined Assembly-CSharp and the
		// RiseAndSwine asmdefs, not Unity's, packages' or third-party code.
		private static bool FirstParty(Type type)
		{
			string assembly = type.Assembly.GetName().Name;
			return assembly == "Assembly-CSharp" || assembly.StartsWith("RiseAndSwine.", StringComparison.Ordinal) && !assembly.EndsWith("Tests", StringComparison.Ordinal);
		}

		// Writes every part value in value (of the given declared type) and
		// returns how many: a part enum or ResourceId field, and the fields of
		// the serializable classes, structs, lists and arrays Unity would write.
		private static int Walk(StringBuilder text, string owner, object value, Type type, string path, int depth)
		{
			if (value == null || depth > MaxDepth)
			{
				return 0;
			}
			if (type == s_partType || type == typeof(ResourceId))
			{
				text.Append(owner).Append(" | ").Append(path).Append(" = ").Append(Legacy(value).ToString(CultureInfo.InvariantCulture)).Append('\n');
				return 1;
			}
			if (typeof(Object).IsAssignableFrom(type) && depth > 0 || type.IsPrimitive || type.IsEnum || type == typeof(string))
			{
				return 0;
			}
			if (type.IsArray || type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>))
			{
				Type element = type.IsArray ? type.GetElementType() : type.GetGenericArguments()[0];
				int found = 0;
				int index = 0;
				foreach (object item in (IEnumerable)value)
				{
					found += Walk(text, owner, item, element, path + "[" + index.ToString(CultureInfo.InvariantCulture) + "]", depth + 1);
					index++;
				}
				return found;
			}
			if (depth > 0 && !type.IsDefined(typeof(SerializableAttribute), false))
			{
				return 0;
			}
			// Every serialized field of the type and its bases, by (former) name,
			// so a field I2-7 declares elsewhere or renames keeps its place.
			var fields = new List<(string Name, FieldInfo Field)>();
			for (Type declaring = type; declaring != null && declaring != typeof(MonoBehaviour) && declaring != typeof(ScriptableObject) && declaring != typeof(object); declaring = declaring.BaseType)
			{
				fields.AddRange(declaring.GetFields(InstanceFields).Where(Serialized).Select(field => (FormerName(declaring, field.Name), field)));
			}
			int total = 0;
			foreach ((string name, FieldInfo field) in fields.OrderBy(entry => entry.Name, StringComparer.Ordinal))
			{
				total += Walk(text, owner, field.GetValue(value), field.FieldType, path.Length == 0 ? name : path + "." + name, depth + 1);
			}
			return total;
		}

		// Unity's rule: public or [SerializeField] (or [SerializeReference]),
		// not static, const, readonly or [NonSerialized].
		private static bool Serialized(FieldInfo field)
		{
			if (field.IsStatic || field.IsInitOnly || field.IsLiteral || field.IsNotSerialized)
			{
				return false;
			}
			return field.IsPublic || field.IsDefined(typeof(SerializeField), false) || field.IsDefined(typeof(SerializeReference), false);
		}

		private static string FormerName(Type declaring, string name)
		{
			return s_formerNames.TryGetValue(declaring.Name + "." + name, out string former) ? former : name;
		}

		private static int Legacy(object value)
		{
			return value is ResourceId id ? LegacyPartIds.ToInteger(id) : Convert.ToInt32(value, CultureInfo.InvariantCulture);
		}

		private static string ObjectPath(Transform root, Transform transform)
		{
			var names = new List<string>();
			for (Transform at = transform; at != null && at != root; at = at.parent)
			{
				names.Add(at.name + "@" + at.GetSiblingIndex().ToString(CultureInfo.InvariantCulture));
			}
			names.Reverse();
			return string.Join("/", names);
		}
	}
}
#endif
