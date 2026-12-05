#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RiseAndSwine.Testing
{
	/// <summary>
	/// A loaded level as text, for the level source check
	/// (PhysicsReplay.PrepareLevelSourceCheck): the global random state, the
	/// scene's roots in order, and for every object depth first its world pose
	/// and every serialized property of the object and of each of its
	/// components in order, as Unity's own serialization sees them. References
	/// are written as what they point to (a path and component index in the
	/// scene, an asset path and local file ID, or a numbered runtime object
	/// whose contents follow at the end), so two loads of the same level give
	/// the same text whatever instance IDs they got. Floats are written as
	/// their bits. What changes between two loads of the same binary data
	/// (PhysicsReplayTests.BytesLevelsMatchBytes) is written so that it does
	/// not show, each for a reason given where it is done.
	/// </summary>
	internal sealed class LevelSceneSnapshot
	{
		private readonly Scene m_scene;
		private readonly TextWriter m_writer;
		private readonly Dictionary<Transform, string> m_paths = new();
		// Names that replace "name[sibling index]" in paths, see NameLightPool.
		private readonly Dictionary<Transform, string> m_names = new();
		private readonly Dictionary<Object, int> m_runtimeNumbers = new();
		private readonly List<Object> m_runtimeObjects = new();

		private LevelSceneSnapshot(Scene scene, TextWriter writer)
		{
			m_scene = scene;
			m_writer = writer;
		}

		public static void Write(Scene scene, TextWriter writer) => new LevelSceneSnapshot(scene, writer).WriteScene();

		private void WriteScene()
		{
			// The level's Awake, OnEnable, Start and OnDataLoaded code shares the
			// global random sequence with gameplay: a call more or less shows here.
			m_writer.WriteLine("random " + JsonUtility.ToJson(UnityEngine.Random.state));
			GameObject[] roots = m_scene.GetRootGameObjects();
			m_writer.WriteLine("roots " + roots.Length.ToString(CultureInfo.InvariantCulture));
			NameLightPool(roots);
			foreach (GameObject root in roots)
			{
				WriteTree(root.transform);
			}
			// The list grows while it is written: a runtime material refers to
			// runtime textures.
			for (int i = 0; i < m_runtimeObjects.Count; i++)
			{
				Object runtime = m_runtimeObjects[i];
				m_writer.WriteLine($"runtime#{i} {runtime.GetType().FullName} {Quote(runtime.name)}");
				WriteRuntimeObject(runtime);
			}
		}

		// A dark level's light meshes are a pool: PointLightContainer makes one
		// per light, in the order FindObjectsByType returns the lights, and
		// names them PointLight00, Border00 and so on. That order depends on
		// what the process allocated before, so two loads of the same binary
		// data give the same meshes to different lights. Each pool object is
		// named after the light it follows instead, and written in the order
		// of those names.
		private void NameLightPool(GameObject[] roots)
		{
			foreach (GameObject root in roots)
			{
				foreach (PointLightMask mask in root.GetComponentsInChildren<PointLightMask>(true))
				{
					if (mask.lightSource == null || mask.GetComponentInParent<PointLightContainer>(true) == null)
					{
						continue;
					}
					string kind = mask.name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
					string name = UniqueName($"{kind} of {Path(mask.lightSource)}");
					m_names.Add(mask.transform, name);
					if (mask.border != null && !m_names.ContainsKey(mask.border.transform))
					{
						m_names.Add(mask.border.transform, UniqueName("Border of " + name));
					}
				}
			}
		}

		// Two pool objects for one light only exist in the frame a pool is
		// rebuilt (Destroy waits for the end of the frame); they stay apart.
		private string UniqueName(string name)
		{
			string unique = name;
			for (int i = 2; m_names.ContainsValue(unique); i++)
			{
				unique = $"{name} #{i.ToString(CultureInfo.InvariantCulture)}";
			}
			return unique;
		}

		private void WriteTree(Transform transform)
		{
			WriteObject(transform);
			var children = new List<Transform>();
			foreach (Transform child in transform)
			{
				children.Add(child);
			}
			if (children.Exists(m_names.ContainsKey))
			{
				children.Sort((a, b) => string.CompareOrdinal(Name(a), Name(b)));
			}
			foreach (Transform child in children)
			{
				WriteTree(child);
			}
		}

		private void WriteObject(Transform transform)
		{
			GameObject obj = transform.gameObject;
			m_writer.WriteLine($"{Path(transform)} activeInHierarchy={Bool(obj.activeInHierarchy)} pos={V(transform.position)} rot={Q(transform.rotation)} scale={V(transform.lossyScale)}");
			// m_NavMeshLayer is a leftover Unity no longer uses, and it holds
			// whatever was in memory on some objects made at run time (the
			// AudioManager's looping sounds): it differs between two loads.
			// A pool object's name is its pool index, see NameLightPool.
			WriteProperties(obj, "  ", "m_NavMeshLayer", m_names.ContainsKey(transform) ? "m_Name" : null);
			Component[] components = obj.GetComponents<Component>();
			for (int i = 0; i < components.Length; i++)
			{
				Component component = components[i];
				if (component == null)
				{
					m_writer.WriteLine($"  c{i} (missing script)");
					continue;
				}
				m_writer.WriteLine($"  c{i} {component.GetType().FullName}");
				// The loader's own data source is what the level source check
				// varies; everything it loaded must be the same. A transform's
				// children are in the paths already, and a pool's are in the
				// order of their names there.
				WriteProperties(component, "    ", component is LevelLoader ? "m_dataSource" : null, component is Transform ? "m_Children" : null);
			}
		}

		private void WriteProperties(Object target, string indent, string skippedPath = null, string otherSkippedPath = null)
		{
			using (var serialized = new SerializedObject(target))
			{
				SerializedProperty property = serialized.GetIterator();
				bool enterChildren = true;
				while (property.Next(enterChildren))
				{
					string path = property.propertyPath;
					enterChildren = path != skippedPath && path != otherSkippedPath && WriteProperty(property, indent);
				}
			}
		}

		// Writes a property that has a value of its own and returns false, or
		// returns true for one whose children hold its values.
		private bool WriteProperty(SerializedProperty property, string indent)
		{
			string value;
			switch (property.propertyType)
			{
				case SerializedPropertyType.Generic:
					return true;
				case SerializedPropertyType.ManagedReference:
					m_writer.WriteLine($"{indent}{property.propertyPath}=managed {property.managedReferenceFullTypename}");
					return true;
				case SerializedPropertyType.Integer:
					value = property.numericType == SerializedPropertyNumericType.UInt64 ?
						property.ulongValue.ToString(CultureInfo.InvariantCulture) :
						property.longValue.ToString(CultureInfo.InvariantCulture);
					break;
				case SerializedPropertyType.Boolean:
					value = Bool(property.boolValue);
					break;
				case SerializedPropertyType.Float:
					value = property.numericType == SerializedPropertyNumericType.Double ?
						BitConverter.DoubleToInt64Bits(property.doubleValue).ToString("x16", CultureInfo.InvariantCulture) :
						F(property.floatValue);
					break;
				case SerializedPropertyType.String:
					value = Quote(property.stringValue);
					break;
				case SerializedPropertyType.Color:
					value = C(property.colorValue);
					break;
				case SerializedPropertyType.ObjectReference:
					value = Reference(property.objectReferenceValue, property.objectReferenceEntityIdValue.IsValid());
					break;
				case SerializedPropertyType.ExposedReference:
					value = Reference(property.exposedReferenceValue, property.exposedReferenceValue != null);
					break;
				case SerializedPropertyType.LayerMask:
				case SerializedPropertyType.Enum:
				case SerializedPropertyType.ArraySize:
				case SerializedPropertyType.Character:
					value = property.intValue.ToString(CultureInfo.InvariantCulture);
					break;
				case SerializedPropertyType.FixedBufferSize:
					value = property.fixedBufferSize.ToString(CultureInfo.InvariantCulture);
					break;
				case SerializedPropertyType.RenderingLayerMask:
					value = property.uintValue.ToString(CultureInfo.InvariantCulture);
					break;
				case SerializedPropertyType.Vector2:
					value = V(property.vector2Value);
					break;
				case SerializedPropertyType.Vector3:
					value = V(property.vector3Value);
					break;
				case SerializedPropertyType.Vector4:
					value = V(property.vector4Value);
					break;
				case SerializedPropertyType.Quaternion:
					value = Q(property.quaternionValue);
					break;
				case SerializedPropertyType.Rect:
					Rect rect = property.rectValue;
					value = $"({F(rect.x)},{F(rect.y)},{F(rect.width)},{F(rect.height)})";
					break;
				case SerializedPropertyType.Bounds:
					value = $"{V(property.boundsValue.center)}±{V(property.boundsValue.extents)}";
					break;
				case SerializedPropertyType.Vector2Int:
					value = property.vector2IntValue.ToString();
					break;
				case SerializedPropertyType.Vector3Int:
					value = property.vector3IntValue.ToString();
					break;
				case SerializedPropertyType.RectInt:
					value = property.rectIntValue.ToString();
					break;
				case SerializedPropertyType.BoundsInt:
					value = property.boundsIntValue.ToString();
					break;
				case SerializedPropertyType.Hash128:
					value = property.hash128Value.ToString();
					break;
				case SerializedPropertyType.AnimationCurve:
					value = Curve(property.animationCurveValue);
					break;
				case SerializedPropertyType.Gradient:
					value = Gradient(property.gradientValue);
					break;
				default:
					m_writer.WriteLine($"{indent}{property.propertyPath}=({property.propertyType})");
					return property.hasChildren;
			}
			m_writer.WriteLine($"{indent}{property.propertyPath}={value}");
			return false;
		}

		private string Reference(Object target, bool assigned)
		{
			if (target == null)
			{
				return assigned ? "missing" : "null";
			}
			switch (target)
			{
				case GameObject obj when obj.scene.IsValid():
					return ScenePrefix(obj.scene) + Path(obj.transform);
				case Component component when component.gameObject.scene.IsValid():
					int index = Array.IndexOf(component.GetComponents<Component>(), component);
					return $"{ScenePrefix(component.gameObject.scene)}{Path(component.transform)}#c{index}:{component.GetType().FullName}";
			}
			if (EditorUtility.IsPersistent(target))
			{
				AssetDatabase.TryGetGUIDAndLocalFileIdentifier(target, out string guid, out long localId);
				return $"asset {AssetDatabase.GetAssetPath(target)} {localId.ToString(CultureInfo.InvariantCulture)} {target.GetType().FullName} {Quote(target.name)}";
			}
			// Made while the level loaded (a terrain mesh, a sprite's material):
			// numbered in the order the snapshot meets it, so two objects that
			// share one show it, and described once at the end.
			if (!m_runtimeNumbers.TryGetValue(target, out int number))
			{
				number = m_runtimeObjects.Count;
				m_runtimeNumbers.Add(target, number);
				m_runtimeObjects.Add(target);
			}
			return $"runtime#{number}";
		}

		private string ScenePrefix(Scene scene) => scene == m_scene ? string.Empty : $"scene {Quote(scene.name)}:";

		private void WriteRuntimeObject(Object runtime)
		{
			switch (runtime)
			{
				case Mesh mesh:
					m_writer.WriteLine($"  {MeshDigest(mesh)}");
					return;
				case Texture2D texture:
					string pixels = texture.isReadable ? Digest(texture.GetRawTextureData<byte>()) : "unreadable";
					m_writer.WriteLine($"  {texture.width}x{texture.height} {texture.format} mips={texture.mipmapCount} filter={texture.filterMode} wrap={texture.wrapModeU},{texture.wrapModeV} pixels={pixels}");
					return;
			}
			WriteProperties(runtime, "  ");
		}

		private static string MeshDigest(Mesh mesh)
		{
			if (!mesh.isReadable)
			{
				return $"{mesh.vertexCount} vertices, unreadable";
			}
			var hash = new Fnv();
			foreach (Vector3 vertex in mesh.vertices)
			{
				hash.Add(vertex);
			}
			foreach (Vector3 normal in mesh.normals)
			{
				hash.Add(normal);
			}
			foreach (Vector2 uv in mesh.uv)
			{
				hash.Add(uv);
			}
			foreach (Color32 color in mesh.colors32)
			{
				hash.Add(color.r | color.g << 8 | color.b << 16 | color.a << 24);
			}
			var builder = new StringBuilder($"{mesh.vertexCount} vertices, {mesh.subMeshCount} submeshes, bounds {V(mesh.bounds.center)}±{V(mesh.bounds.extents)}, streams {hash.Value:x16}, triangles");
			for (int i = 0; i < mesh.subMeshCount; i++)
			{
				var triangles = new Fnv();
				foreach (int index in mesh.GetTriangles(i))
				{
					triangles.Add(index);
				}
				builder.Append($" {mesh.GetSubMesh(i).topology}:{triangles.Value:x16}");
			}
			return builder.ToString();
		}

		private static string Digest(Unity.Collections.NativeArray<byte> data)
		{
			var hash = new Fnv();
			foreach (byte b in data)
			{
				hash.Add(b);
			}
			return $"{data.Length}b:{hash.Value:x16}";
		}

		// "Root[3]/Child[0]": every name with its sibling index (a root's is its
		// place among the scene's roots), so records that share a name differ.
		private string Path(Transform transform)
		{
			if (m_paths.TryGetValue(transform, out string path))
			{
				return path;
			}
			path = transform.parent == null ? Name(transform) : Path(transform.parent) + "/" + Name(transform);
			m_paths.Add(transform, path);
			return path;
		}

		private string Name(Transform transform) =>
			m_names.TryGetValue(transform, out string name) ? name : $"{transform.name}[{transform.GetSiblingIndex().ToString(CultureInfo.InvariantCulture)}]";

		private static string Curve(AnimationCurve curve)
		{
			if (curve == null)
			{
				return "null";
			}
			var builder = new StringBuilder($"pre={curve.preWrapMode} post={curve.postWrapMode} keys=");
			foreach (Keyframe key in curve.keys)
			{
				builder.Append($"[{F(key.time)},{F(key.value)},{F(key.inTangent)},{F(key.outTangent)},{F(key.inWeight)},{F(key.outWeight)},{key.weightedMode}]");
			}
			return builder.ToString();
		}

		private static string Gradient(Gradient gradient)
		{
			if (gradient == null)
			{
				return "null";
			}
			var builder = new StringBuilder($"mode={gradient.mode} space={gradient.colorSpace} colors=");
			foreach (GradientColorKey key in gradient.colorKeys)
			{
				builder.Append($"[{F(key.time)},{C(key.color)}]");
			}
			builder.Append(" alphas=");
			foreach (GradientAlphaKey key in gradient.alphaKeys)
			{
				builder.Append($"[{F(key.time)},{F(key.alpha)}]");
			}
			return builder.ToString();
		}

		private static string Quote(string text) =>
			text == null ? "null" : "\"" + text.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n").Replace("\r", "\\r") + "\"";

		private static string Bool(bool value) => value ? "true" : "false";

		private static string F(float value) => BitConverter.SingleToInt32Bits(value).ToString("x8", CultureInfo.InvariantCulture);

		private static string V(Vector2 v) => $"({F(v.x)},{F(v.y)})";

		private static string V(Vector3 v) => $"({F(v.x)},{F(v.y)},{F(v.z)})";

		private static string V(Vector4 v) => $"({F(v.x)},{F(v.y)},{F(v.z)},{F(v.w)})";

		private static string Q(Quaternion q) => $"({F(q.x)},{F(q.y)},{F(q.z)},{F(q.w)})";

		private static string C(Color c) => $"({F(c.r)},{F(c.g)},{F(c.b)},{F(c.a)})";

		// 64-bit FNV-1a, as the replay's trajectory hash.
		private sealed class Fnv
		{
			public ulong Value { get; private set; } = 14695981039346656037UL;

			public void Add(byte value) => Value = unchecked((Value ^ value) * 1099511628211UL);

			public void Add(int value)
			{
				var word = unchecked((uint)value);
				for (int i = 0; i < sizeof(int); i++)
				{
					Add((byte)word);
					word >>= 8;
				}
			}

			public void Add(float value) => Add(BitConverter.SingleToInt32Bits(value));

			public void Add(Vector2 v)
			{
				Add(v.x);
				Add(v.y);
			}

			public void Add(Vector3 v)
			{
				Add(v.x);
				Add(v.y);
				Add(v.z);
			}
		}
	}

	/// <summary>
	/// What a baked run of the level source check found when it compared one
	/// of its files (a scene snapshot or a blueprint's physics trace) with the
	/// binary run's.
	/// </summary>
	[Serializable]
	internal sealed class LevelSourceComparison
	{
		// "<level>/scene" or a blueprint's key without the baked prefix.
		public string Key;
		// Empty when the two files were the same byte for byte, otherwise
		// where they first differ.
		public string Difference;
	}
}
#endif
