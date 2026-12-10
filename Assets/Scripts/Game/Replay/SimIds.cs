using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Newtonsoft.Json.Linq;
using RiseAndSwine.Construction;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RiseAndSwine.Replay
{
	// Stable ids for the objects of one SimHost attempt, and the read-only JSON
	// form of game values.
	//
	// A contraption part is "part:<x>,<y>:<type>" after its blueprint grid cell
	// (proto: for the building copy). Running parts that share a cell and type
	// (the extra balloons and sandbags a Balloons2/3 or Sandbag2/3 part adds
	// when it launches) are "part:<x>,<y>:<type>:<k>", k counting from 0 in the
	// running contraption's part order; the plain id names a running part only
	// when no other has it. Anything below a part adds its path from
	// the part, as "part:0,1:Rope/Segment[2]". Every other object of the
	// attempt's scene is "obj:" and its hierarchy path, with "[k]" after a name
	// that k earlier siblings share. Roots that share a name are counted in the
	// order of their position (x, then y, then z) when the attempt launched, or
	// when they first appeared, because Unity returns the roots of a fresh scene
	// in varying order. A component other than the object's own part is the
	// object's id, "#", its type and "[k]" when the object has several. Objects
	// outside the scene are "ext:" paths, assets "asset:<type>:<name>".
	internal sealed class SimIds
	{
		private Scene m_scene;
		private readonly Func<Contraption> m_running;
		private readonly Func<Contraption> m_proto;
		private readonly Dictionary<EntityId, string> m_paths = new();
		private readonly Dictionary<BasePart, string> m_runningPartIds = new();

		public SimIds(Scene scene, Func<Contraption> running, Func<Contraption> proto)
		{
			m_scene = scene;
			m_running = running;
			m_proto = proto;
		}

		public void Bind(Scene attemptScene)
		{
			m_scene = attemptScene;
			m_paths.Clear();
			m_runningPartIds.Clear();
		}

		// Numbers the roots that share a name, at launch and then every frame.
		public void IndexRoots()
		{
			foreach (var root in m_scene.GetRootGameObjects())
			{
				Segment(root.transform);
			}
		}

		public static string PartId(BasePart part, bool isProto) => PartId(part.m_coordX, part.m_coordY, PartName(part.Id), isProto);

		public static string PartId(int x, int y, string partName, bool isProto)
		{
			return $"{(isProto ? "proto" : "part")}:{x},{y}:{partName}";
		}

		// The name the replay tools give a part in ids, records and actions:
		// the BasePart.PartType member name, which its save keys use and the
		// accepted guides and Python tools compare (sim.part("Bellows")), or
		// the full ID of a part the table does not hold (a mod's).
		public static string PartName(ResourceId id)
		{
			return LegacyPartIds.TryToLegacy(id, out _) ? LegacyPartIds.SaveName(id).ToString() : id.ToString();
		}

		// The name of a part number a blueprint stores, as the enum's
		// ToString() wrote it: a number no member has stays a number.
		public static string BlueprintPartName(int partType)
		{
			return LegacyPartIds.SaveName((BasePart.PartType)partType).ToString();
		}

		// A running part's id, fixed the first time the part is seen, so a part
		// keeps it when others are removed.
		public string RunningPartId(BasePart part)
		{
			if (m_runningPartIds.TryGetValue(part, out string id))
			{
				return id;
			}
			string plain = PartId(part, false);
			var contraption = m_running();
			var same = contraption ? contraption.Parts.Where(candidate => candidate && PartId(candidate, false) == plain).ToList() : new List<BasePart>();
			if (!same.Contains(part))
			{
				same.Add(part);
			}
			int numbered = m_runningPartIds.Values.Count(other => other.StartsWith(plain + ":", StringComparison.Ordinal));
			if (same.Count < 2 && numbered == 0)
			{
				m_runningPartIds[part] = plain;
				return plain;
			}
			foreach (var candidate in same.Where(candidate => !m_runningPartIds.ContainsKey(candidate)))
			{
				m_runningPartIds[candidate] = $"{plain}:{numbered++}";
			}
			return m_runningPartIds[part];
		}

		public string Id(Object value)
		{
			if (value == null)
			{
				return null;
			}
			GameObject gameObject = value as GameObject;
			Component component = value as Component;
			if (component != null)
			{
				gameObject = component.gameObject;
			}
			if (gameObject == null)
			{
				return $"asset:{value.GetType().Name}:{value.name}";
			}
			string id = GameObjectId(gameObject);
			if (component != null && !(component is Transform) && !(component is BasePart part && OwnPart(gameObject) == part))
			{
				var same = gameObject.GetComponents(component.GetType()).Where(other => other.GetType() == component.GetType()).ToList();
				id += "#" + component.GetType().Name + (same.Count > 1 ? $"[{same.IndexOf(component)}]" : string.Empty);
			}
			return id;
		}

		public string GameObjectId(GameObject gameObject)
		{
			if (!gameObject.scene.IsValid())
			{
				// A prefab or other asset that a field refers to.
				return "asset:GameObject:" + string.Join("/", gameObject.GetComponentsInParent<Transform>(true).Reverse().Select(t => t.name));
			}
			if (gameObject.scene != m_scene)
			{
				return "ext:" + Path(gameObject.transform, null);
			}
			for (Transform current = gameObject.transform; current != null; current = current.parent)
			{
				if (current.TryGetComponent<BasePart>(out var part))
				{
					bool isProto = IsUnder(part.transform, m_proto());
					if (isProto || IsUnder(part.transform, m_running()))
					{
						string partId = isProto ? PartId(part, true) : RunningPartId(part);
						return current == gameObject.transform ? partId : partId + "/" + Path(gameObject.transform, current);
					}
				}
			}
			return "obj:" + Path(gameObject.transform, null);
		}

		private static BasePart OwnPart(GameObject gameObject) => gameObject.GetComponent<BasePart>();

		private static bool IsUnder(Transform transform, Contraption contraption)
		{
			return contraption != null && transform.IsChildOf(contraption.transform);
		}

		// The path below `top` (exclusive), or from the scene root.
		private string Path(Transform transform, Transform top)
		{
			if (transform.parent == null && top == null && m_paths.TryGetValue(transform.gameObject.GetEntityId(), out string cached))
			{
				return cached;
			}
			var names = new List<string>();
			for (Transform current = transform; current != null && current != top; current = current.parent)
			{
				names.Add(Segment(current));
			}
			names.Reverse();
			return string.Join("/", names);
		}

		private string Segment(Transform transform)
		{
			string name = transform.name;
			int index = 0;
			int count = 0;
			if (transform.parent != null)
			{
				Transform parent = transform.parent;
				for (int i = 0; i < parent.childCount; i++)
				{
					Transform sibling = parent.GetChild(i);
					if (sibling.name == name)
					{
						if (sibling == transform)
						{
							index = count;
						}
						count++;
					}
				}
				return count > 1 ? $"{name}[{index}]" : name;
			}
			if (m_paths.TryGetValue(transform.gameObject.GetEntityId(), out string cached))
			{
				return cached;
			}
			var roots = transform.gameObject.scene.GetRootGameObjects().Where(root => root.name == name).ToList();
			if (roots.Count == 1)
			{
				m_paths[transform.gameObject.GetEntityId()] = name;
				return name;
			}
			var taken = new HashSet<string>(roots.Select(root => m_paths.TryGetValue(root.GetEntityId(), out string known) ? known : null).Where(known => known != null));
			int next = 0;
			foreach (var root in roots.Where(root => !m_paths.ContainsKey(root.GetEntityId())).OrderBy(root => root.transform.position.x)
				.ThenBy(root => root.transform.position.y).ThenBy(root => root.transform.position.z)
				.ThenBy(root => root.transform.GetSiblingIndex()))
			{
				while (taken.Contains($"{name}[{next}]"))
				{
					next++;
				}
				m_paths[root.GetEntityId()] = $"{name}[{next}]";
				taken.Add($"{name}[{next}]");
			}
			return m_paths[transform.gameObject.GetEntityId()];
		}

		// The JSON form of a value that game code holds. Reads fields and engine
		// properties only, never a game-code property getter, so nothing changes.
		public JToken Value(object value, int depth = 0)
		{
			switch (value)
			{
				case null:
					return JValue.CreateNull();
				case string text:
					return new JValue(text);
				case bool boolean:
					return new JValue(boolean);
				case float single:
					return new JValue(single);
				case double number:
					return new JValue(number);
				case int or long or short or byte or sbyte or ushort or uint:
					return new JValue(Convert.ToInt64(value));
				case ulong large:
					return new JValue(large);
				case char character:
					return new JValue(character.ToString());
				case Enum named:
					return new JValue(named.ToString());
				case ResourceId id:
					return new JValue(id.ToString());
				case Vector2 v:
					return new JArray(v.x, v.y);
				case Vector3 v:
					return new JArray(v.x, v.y, v.z);
				case Vector4 v:
					return new JArray(v.x, v.y, v.z, v.w);
				case Vector2Int v:
					return new JArray(v.x, v.y);
				case Vector3Int v:
					return new JArray(v.x, v.y, v.z);
				case Quaternion q:
					return new JArray(q.x, q.y, q.z, q.w);
				case Color c:
					return new JArray(c.r, c.g, c.b, c.a);
				case Color32 c:
					return new JArray(c.r, c.g, c.b, c.a);
				case Rect r:
					return new JObject { ["x"] = r.x, ["y"] = r.y, ["width"] = r.width, ["height"] = r.height };
				case Bounds b:
					return new JObject { ["center"] = Value(b.center), ["size"] = Value(b.size) };
				case LayerMask mask:
					return new JValue(mask.value);
				case Matrix4x4 m:
					return new JArray(Enumerable.Range(0, 16).Select(i => (object)m[i / 4, i % 4]).ToArray());
				case EntityId:
					return new JValue(value.ToString());
				case AnimationCurve curve:
					return new JArray(curve.keys.Select(key => new JArray(key.time, key.value, key.inTangent, key.outTangent)));
				case Object unityObject:
					return unityObject == null ? JValue.CreateNull() : new JValue(Id(unityObject));
				case Delegate:
					return JValue.CreateNull();
			}
			if (depth >= 4)
			{
				return new JValue(value.GetType().Name);
			}
			if (value is IDictionary dictionary)
			{
				var result = new JObject();
				foreach (DictionaryEntry entry in dictionary)
				{
					result[Convert.ToString(entry.Key, System.Globalization.CultureInfo.InvariantCulture)] = Value(entry.Value, depth + 1);
				}
				return result;
			}
			if (value is IEnumerable sequence)
			{
				var result = new JArray();
				foreach (object item in sequence)
				{
					result.Add(Value(item, depth + 1));
				}
				return result;
			}
			return Fields(value, depth + 1);
		}

		// Every instance field, public or not, of a game value, base classes
		// included (up to the engine's own types).
		public JObject Fields(object value, int depth = 1)
		{
			var result = new JObject();
			foreach (FieldInfo field in InstanceFields(value.GetType()))
			{
				result[FieldName(field)] = Value(field.GetValue(value), depth);
			}
			return result;
		}

		public static IEnumerable<FieldInfo> InstanceFields(Type type)
		{
			var seen = new HashSet<string>();
			for (Type current = type; current != null && current != typeof(object) && !IsEngineType(current); current = current.BaseType)
			{
				foreach (FieldInfo field in current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
				{
					if (typeof(Delegate).IsAssignableFrom(field.FieldType) || field.FieldType.IsPointer || !seen.Add(FieldName(field)))
					{
						continue;
					}
					yield return field;
				}
			}
		}

		public static string FieldName(FieldInfo field)
		{
			string name = field.Name;
			return name.StartsWith("<", StringComparison.Ordinal) && name.Contains(">k__BackingField") ? name.Substring(1, name.IndexOf('>') - 1) : name;
		}

		public static bool IsEngineType(Type type)
		{
			string space = type.Namespace ?? string.Empty;
			return space == "UnityEngine" || space.StartsWith("UnityEngine.", StringComparison.Ordinal);
		}
	}
}
