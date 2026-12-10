#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Presentation;
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace RiseAndSwine.Replay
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
		// Unity's physics layers.
		private const int LayerCount = 32;
		// The elements of a Matrix4x4, in its indexer's order.
		private const int MatrixElements = 16;
		private const int BitsPerByte = 8;
		// A Color32 hashed as one little-endian RGBA word.
		private const int GreenShift = 8;
		private const int BlueShift = 16;
		private const int AlphaShift = 24;

		private readonly Scene m_scene;
		private readonly TextWriter m_writer;
		private readonly Dictionary<Transform, string> m_paths = new();
		// The sources AudioManager made, see WriteObject.
		private readonly HashSet<AudioSource> m_managedSources = new();
		private readonly List<Object> m_runtimeObjects = new();
		// Nothing runs during a snapshot: paths, component indices, asset
		// identities and the runtime numbers we assign stay put until it ends.
		private readonly Dictionary<Object, string> m_references = new();
		private readonly Dictionary<GameObject, Component[]> m_components = new();
		private readonly Dictionary<Type, string> m_typeNames = new();
		private readonly Dictionary<(Type, string), Dictionary<string, PropertyFormat>> m_rootFields = new();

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
			WritePhysicsSettings();
			GameObject[] roots = m_scene.GetRootGameObjects();
			m_writer.WriteLine("roots " + roots.Length.ToString(CultureInfo.InvariantCulture));
			if (Singleton<AudioManager>.IsInstantiated())
			{
				AudioManager audio = Singleton<AudioManager>.Instance;
				m_managedSources.UnionWith(audio.GetActiveLoopingSounds());
				m_managedSources.UnionWith(audio.GetActive3dOneShotSounds());
				m_managedSources.UnionWith(audio.GetActive2dOneShotSounds());
			}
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

		// What a level's code could change in the physics it runs with: the
		// project's physics settings and the layer collision matrix. (Each
		// attempt's own PhysX scene is the replay's, and it checks that.)
		private void WritePhysicsSettings()
		{
			var layers = new StringBuilder();
			for (int i = 0; i < LayerCount; i++)
			{
				uint ignored = 0;
				for (int j = 0; j < LayerCount; j++)
				{
					ignored |= Physics.GetIgnoreLayerCollision(i, j) ? 1u << j : 0u;
				}
				layers.Append(ignored.ToString("x8", CultureInfo.InvariantCulture)).Append(i < LayerCount - 1 ? "," : string.Empty);
			}
			m_writer.WriteLine($"physics gravity={V(Physics.gravity)} contactOffset={F(Physics.defaultContactOffset)} bounce={F(Physics.bounceThreshold)} " +
				$"sleep={F(Physics.sleepThreshold)} solver={Physics.defaultSolverIterations}/{Physics.defaultSolverVelocityIterations} maxW={F(Physics.defaultMaxAngularSpeed)} " +
				$"queriesHitTriggers={Bool(Physics.queriesHitTriggers)} queriesHitBackfaces={Bool(Physics.queriesHitBackfaces)} autoSync={Bool(Physics.autoSyncTransforms)} " +
				$"reuseCallbacks={Bool(Physics.reuseCollisionCallbacks)} simulation={Physics.simulationMode} fixedDeltaTime={F(Time.fixedDeltaTime)} " +
				$"ignoredLayers={layers}");
		}

		private void WriteTree(Transform transform)
		{
			WriteObject(transform);
			foreach (Transform child in transform)
			{
				WriteTree(child);
			}
		}

		private void WriteObject(Transform transform)
		{
			GameObject obj = transform.gameObject;
			m_writer.WriteLine($"{Path(transform)} activeInHierarchy={Bool(obj.activeInHierarchy)} pos={V(transform.position)} rot={Q(transform.rotation)} scale={V(transform.lossyScale)}");
			// m_NavMeshLayer is a leftover Unity no longer uses; on the sources
			// AudioManager instantiates it holds whatever was in memory, and it
			// differs between two loads.
			bool managedSource = obj.TryGetComponent(out AudioSource own) && m_managedSources.Contains(own);
			WriteProperties(obj, "  ", managedSource ? "m_NavMeshLayer" : null);
			Component[] components = Components(obj);
			for (int i = 0; i < components.Length; i++)
			{
				Component component = components[i];
				if (component == null)
				{
					m_writer.WriteLine($"  c{i} (missing script)");
					continue;
				}
				m_writer.WriteLine($"  c{i} {TypeName(component)}");
				switch (component)
				{
					case LevelLoader _:
						// The loader's own data source is what the level source
						// check varies; everything it loaded must be the same.
						WriteProperties(component, "    ", "m_dataSource");
						break;
					case AudioSource source:
						// SilentAudioWatcher hands a play-on-awake source to the
						// silent clock every 15th frame and clears its flag, and
						// how many frames a Play session spent waiting for its
						// bundles is real time: written as it was before.
						WriteProperties(component, "    ", "m_PlayOnAwake");
						m_writer.WriteLine($"    m_PlayOnAwake (before the silent clock)={Bool(source.playOnAwake || AudioOutput.TookOverPlayOnAwake(source))}");
						break;
					default:
						WriteProperties(component, "    ");
						break;
				}
				if (component is Renderer renderer2)
				{
					m_writer.WriteLine($"    (isPartOfStaticBatch)={Bool(renderer2.isPartOfStaticBatch)}");
				}
			}
		}

		private readonly struct PropertyFormat
		{
			public readonly SerializedPropertyType Kind;
			public readonly SerializedPropertyNumericType NumericType;
			public readonly string Prefix;

			public PropertyFormat(SerializedProperty property, string indent, string path)
			{
				Kind = property.propertyType;
				NumericType = Kind is SerializedPropertyType.Integer or SerializedPropertyType.Float ? property.numericType : default;
				Prefix = Kind == SerializedPropertyType.Generic ? null : indent + path + "=";
			}
		}

		private void WriteProperties(Object target, string indent, string skippedPath = null)
		{
			using var serialized = new SerializedObject(target);
			using var property = serialized.GetIterator();
			var key = (target.GetType(), indent);
			if (!m_rootFields.TryGetValue(key, out var fields))
			{
				fields = new Dictionary<string, PropertyFormat>(StringComparer.Ordinal);
				m_rootFields.Add(key, fields);
			}

			bool enterChildren = true;
			while (property.Next(enterChildren))
			{
				string path = property.propertyPath;
				if (path == skippedPath)
				{
					enterChildren = false;
					continue;
				}
				if (!fields.TryGetValue(path, out PropertyFormat format))
				{
					format = new PropertyFormat(property, indent, path);
					// A top-level field is declared by this concrete type. Still
					// look up its actual path on every visit, never its ordinal.
					// Nested fields can belong to different managed reference
					// types at the same path; ask Unity for their kind each time.
					if (path.IndexOf('.') < 0)
					{
						fields.Add(path, format);
					}
				}
				enterChildren = WriteProperty(property, format);
			}
		}

		// Writes a property that has a value of its own and returns false, or
		// returns true for one whose children hold its values.
		private bool WriteProperty(SerializedProperty property, PropertyFormat format)
		{
			string value;
			switch (format.Kind)
			{
				case SerializedPropertyType.Generic:
					return true;
				case SerializedPropertyType.ManagedReference:
					WriteLine(format, "managed " + property.managedReferenceFullTypename);
					return true;
				case SerializedPropertyType.Integer:
					value = format.NumericType == SerializedPropertyNumericType.UInt64 ?
						property.ulongValue.ToString(CultureInfo.InvariantCulture) :
						property.longValue.ToString(CultureInfo.InvariantCulture);
					break;
				case SerializedPropertyType.Boolean:
					value = Bool(property.boolValue);
					break;
				case SerializedPropertyType.Float:
					value = format.NumericType == SerializedPropertyNumericType.Double ?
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
					Object target = property.objectReferenceValue;
					value = target != null ? Reference(target) : (property.objectReferenceEntityIdValue.IsValid() ? "missing" : "null");
					break;
				case SerializedPropertyType.ExposedReference:
					Object exposed = property.exposedReferenceValue;
					value = exposed != null ? Reference(exposed) : "null";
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
					WriteLine(format, $"({format.Kind})");
					return property.hasChildren;
			}
			WriteLine(format, value);
			return false;
		}

		private void WriteLine(PropertyFormat format, string value)
		{
			m_writer.Write(format.Prefix);
			m_writer.WriteLine(value);
		}

		private string Reference(Object target)
		{
			if (!m_references.TryGetValue(target, out string text))
			{
				text = DescribeReference(target);
				m_references.Add(target, text);
			}
			return text;
		}

		private string DescribeReference(Object target)
		{
			switch (target)
			{
				case GameObject obj when obj.scene.IsValid():
					return ScenePrefix(obj.scene) + Path(obj.transform);
				case Component component when component.gameObject.scene.IsValid():
					int index = Array.IndexOf(Components(component.gameObject), component);
					return $"{ScenePrefix(component.gameObject.scene)}{Path(component.transform)}#c{index}:{TypeName(component)}";
			}
			if (EditorUtility.IsPersistent(target))
			{
				AssetDatabase.TryGetGUIDAndLocalFileIdentifier(target, out string guid, out long localId);
				return $"asset {AssetDatabase.GetAssetPath(target)} {localId.ToString(CultureInfo.InvariantCulture)} {TypeName(target)} {Quote(target.name)}";
			}
			// Made while the level loaded (a terrain mesh, a sprite's material):
			// numbered in the order the snapshot meets it, so two objects that
			// share one show it, and described once at the end.
			int number = m_runtimeObjects.Count;
			m_runtimeObjects.Add(target);
			return $"runtime#{number}";
		}

		private Component[] Components(GameObject obj)
		{
			if (!m_components.TryGetValue(obj, out Component[] components))
			{
				components = obj.GetComponents<Component>();
				m_components.Add(obj, components);
			}
			return components;
		}

		private string TypeName(Object obj)
		{
			Type type = obj.GetType();
			if (!m_typeNames.TryGetValue(type, out string name))
			{
				name = type.FullName;
				m_typeNames.Add(type, name);
			}
			return name;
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
				hash.Add(color.r | color.g << GreenShift | color.b << BlueShift | color.a << AlphaShift);
			}
			// A dark level's light pool is one skinned mesh, a bone per light
			// in the pool's order.
			foreach (BoneWeight weight in mesh.boneWeights)
			{
				hash.Add(weight.boneIndex0);
				hash.Add(weight.weight0);
				hash.Add(weight.boneIndex1);
				hash.Add(weight.weight1);
				hash.Add(weight.boneIndex2);
				hash.Add(weight.weight2);
				hash.Add(weight.boneIndex3);
				hash.Add(weight.weight3);
			}
			foreach (Matrix4x4 pose in mesh.bindposes)
			{
				for (int e = 0; e < MatrixElements; e++)
				{
					hash.Add(pose[e]);
				}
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

		private static string Name(Transform transform) =>
			$"{transform.name}[{transform.GetSiblingIndex().ToString(CultureInfo.InvariantCulture)}]";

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
			private const ulong OffsetBasis = 14695981039346656037UL;
			private const ulong Prime = 1099511628211UL;

			public ulong Value { get; private set; } = OffsetBasis;

			public void Add(byte value) => Value = unchecked((Value ^ value) * Prime);

			public void Add(int value)
			{
				var word = unchecked((uint)value);
				for (int i = 0; i < sizeof(int); i++)
				{
					Add((byte)word);
					word >>= BitsPerByte;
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
}
#endif
