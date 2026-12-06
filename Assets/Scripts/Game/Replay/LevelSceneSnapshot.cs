#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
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
		private const int TriangleCorners = 3;
		private const int BitsPerByte = 8;
		// A Color32 hashed as one little-endian RGBA word.
		private const int GreenShift = 8;
		private const int BlueShift = 16;
		private const int AlphaShift = 24;

		private readonly Scene m_scene;
		private readonly TextWriter m_writer;
		private readonly Dictionary<Transform, string> m_paths = new();
		// The objects PointLightContainer made, and what the snapshot calls
		// the ones in them, see FindLightPools.
		private readonly HashSet<Transform> m_lightPools = new();
		private readonly Dictionary<Transform, string> m_poolNames = new();
		private readonly HashSet<SkinnedMeshRenderer> m_poolRenderers = new();
		private readonly Dictionary<Mesh, string[]> m_poolMeshBones = new();
		private readonly HashSet<Object> m_poolRuntimeObjects = new();
		private bool m_inLightPool;
		// The sources AudioManager made, see WriteObject.
		private readonly HashSet<AudioSource> m_managedSources = new();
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
			WritePhysicsSettings();
			GameObject[] roots = m_scene.GetRootGameObjects();
			m_writer.WriteLine("roots " + roots.Length.ToString(CultureInfo.InvariantCulture));
			FindLightPools(roots);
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
				// A light pool's meshes are named by their pool index too.
				string name = m_poolRuntimeObjects.Contains(runtime) ? TrimIndex(runtime.name) : runtime.name;
				m_writer.WriteLine($"runtime#{i} {runtime.GetType().FullName} {Quote(name)}");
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

		// A dark level's light meshes are a pool: PointLightContainer makes a
		// mesh and a border per light, in the order FindObjectsByType returns
		// the lights, names them (and their meshes) by that index, and
		// combines them into one skinned mesh in the same order. That order
		// depends on what the process allocated before, so two loads of the
		// same binary data give the same meshes to different lights. The
		// snapshot compares the pool as a set: each pool object is named
		// after the light it follows and written in the order of those names,
		// the combined mesh's bones are written as a set, and its geometry as
		// a set of triangles.
		private void FindLightPools(GameObject[] roots)
		{
			var pools = new List<GameObject>();
			foreach (GameObject root in roots)
			{
				foreach (PointLightContainer container in root.GetComponentsInChildren<PointLightContainer>(true))
				{
					foreach (GameObject pool in container.MadeObjects)
					{
						if (pool != null)
						{
							m_lightPools.Add(pool.transform);
							pools.Add(pool);
						}
					}
				}
			}
			var used = new HashSet<string>();
			foreach (GameObject pool in pools)
			{
				foreach (PointLightMask mask in pool.GetComponentsInChildren<PointLightMask>(true))
				{
					string light = mask.lightSource != null ? Path(mask.lightSource) : "no light";
					string name = Unique($"{TrimIndex(mask.name)} of {light}", used);
					m_poolNames[mask.transform] = name;
					if (mask.border != null && !m_poolNames.ContainsKey(mask.border.transform))
					{
						m_poolNames[mask.border.transform] = Unique($"{TrimIndex(mask.border.name)} of {name}", used);
					}
				}
			}
			// Bones are named once every pool object has its name.
			foreach (GameObject pool in pools)
			{
				foreach (SkinnedMeshRenderer renderer in pool.GetComponentsInChildren<SkinnedMeshRenderer>(true))
				{
					m_poolRenderers.Add(renderer);
					if (renderer.sharedMesh != null)
					{
						m_poolMeshBones[renderer.sharedMesh] = Array.ConvertAll(renderer.bones, bone => bone != null ? Path(bone) : "none");
					}
				}
			}
		}

		// Two pool objects for one light only exist in the frame a pool is
		// rebuilt (Destroy waits for the end of the frame); they stay apart.
		private static string Unique(string name, HashSet<string> used)
		{
			string unique = name;
			for (int i = 2; !used.Add(unique); i++)
			{
				unique = $"{name} #{i.ToString(CultureInfo.InvariantCulture)}";
			}
			return unique;
		}

		private static string TrimIndex(string name) => name.TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');

		private bool InLightPool(Transform transform)
		{
			for (Transform current = transform; current != null; current = current.parent)
			{
				if (m_lightPools.Contains(current))
				{
					return true;
				}
			}
			return false;
		}

		private void WriteTree(Transform transform)
		{
			WriteObject(transform);
			var children = new List<Transform>();
			foreach (Transform child in transform)
			{
				children.Add(child);
			}
			if (children.Exists(m_poolNames.ContainsKey))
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
			m_inLightPool = InLightPool(transform);
			m_writer.WriteLine($"{Path(transform)} activeInHierarchy={Bool(obj.activeInHierarchy)} pos={V(transform.position)} rot={Q(transform.rotation)} scale={V(transform.lossyScale)}");
			// m_NavMeshLayer is a leftover Unity no longer uses; on the sources
			// AudioManager instantiates it holds whatever was in memory, and it
			// differs between two loads. A pool object's name is its pool index.
			bool managedSource = obj.TryGetComponent(out AudioSource own) && m_managedSources.Contains(own);
			WriteProperties(obj, "  ", managedSource ? "m_NavMeshLayer" : null, m_poolNames.ContainsKey(transform) ? "m_Name" : null);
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
				switch (component)
				{
					case LevelLoader _:
						// The loader's own data source is what the level source
						// check varies; everything it loaded must be the same.
						WriteProperties(component, "    ", "m_dataSource");
						break;
					case Transform _ when transform.Cast<Transform>().Any(m_poolNames.ContainsKey):
						// A pool's children are in the order of their names in
						// the paths; m_Children has them in pool order.
						WriteProperties(component, "    ", "m_Children");
						break;
					case SkinnedMeshRenderer renderer when m_poolRenderers.Contains(renderer):
						WriteProperties(component, "    ", "m_Bones");
						string[] bones = Array.ConvertAll(renderer.bones, bone => bone != null ? Path(bone) : "none");
						Array.Sort(bones, string.CompareOrdinal);
						m_writer.WriteLine($"    m_Bones (as a set)={string.Join(";", bones)}");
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
				if (m_inLightPool)
				{
					m_poolRuntimeObjects.Add(target);
				}
			}
			return $"runtime#{number}";
		}

		private string ScenePrefix(Scene scene) => scene == m_scene ? string.Empty : $"scene {Quote(scene.name)}:";

		private void WriteRuntimeObject(Object runtime)
		{
			switch (runtime)
			{
				case Mesh mesh when m_poolMeshBones.TryGetValue(mesh, out string[] bones):
					m_writer.WriteLine($"  {PoolMeshDigest(mesh, bones)}");
					return;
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

		// The combined mesh of a light pool, whatever order the pool put its
		// lights in: every triangle as its three vertices (position, UV,
		// colour, and each bone weight with its bone slot's name and bind
		// pose, so a weight cannot move to another slot of the same bone),
		// each turned to start at its smallest vertex so its winding stays,
		// the triangles sorted; and the bind poses by bone name.
		private static string PoolMeshDigest(Mesh mesh, string[] bones)
		{
			if (!mesh.isReadable)
			{
				return $"{mesh.vertexCount} vertices, unreadable";
			}
			Vector3[] vertices = mesh.vertices;
			Vector2[] uv = mesh.uv;
			Color32[] colors = mesh.colors32;
			BoneWeight[] weights = mesh.boneWeights;
			Matrix4x4[] bindposes = mesh.bindposes;
			string Bone(int index) => index >= 0 && index < bones.Length ? bones[index] : "bone" + index.ToString(CultureInfo.InvariantCulture);
			string Pose(int index)
			{
				if (index < 0 || index >= bindposes.Length)
				{
					return "no pose";
				}
				var pose = new Fnv();
				for (int e = 0; e < MatrixElements; e++)
				{
					pose.Add(bindposes[index][e]);
				}
				return pose.Value.ToString("x16", CultureInfo.InvariantCulture);
			}
			// An unused influence has weight 0 and bone index 0, which is
			// whichever light the pool put first.
			string Influence(int index, float weight) => weight == 0f ? "-" : $"{Bone(index)}@{Pose(index)}:{F(weight)}";
			string Vertex(int i)
			{
				var key = new StringBuilder(V(vertices[i]));
				if (i < uv.Length)
				{
					key.Append(V(uv[i]));
				}
				if (i < colors.Length)
				{
					key.Append($"#{colors[i].r:x2}{colors[i].g:x2}{colors[i].b:x2}{colors[i].a:x2}");
				}
				if (i < weights.Length)
				{
					BoneWeight w = weights[i];
					key.Append($"[{Influence(w.boneIndex0, w.weight0)},{Influence(w.boneIndex1, w.weight1)},{Influence(w.boneIndex2, w.weight2)},{Influence(w.boneIndex3, w.weight3)}]");
				}
				return key.ToString();
			}
			var builder = new StringBuilder($"{mesh.vertexCount} vertices, {mesh.subMeshCount} submeshes, bounds {V(mesh.bounds.center)}±{V(mesh.bounds.extents)}, triangle sets");
			for (int submesh = 0; submesh < mesh.subMeshCount; submesh++)
			{
				int[] indices = mesh.GetTriangles(submesh);
				var triangles = new List<string>();
				for (int t = 0; t + 2 < indices.Length; t += TriangleCorners)
				{
					string[] corners = { Vertex(indices[t]), Vertex(indices[t + 1]), Vertex(indices[t + 2]) };
					int first = 0;
					for (int c = 1; c < TriangleCorners; c++)
					{
						if (string.CompareOrdinal(corners[c], corners[first]) < 0)
						{
							first = c;
						}
					}
					triangles.Add(corners[first] + "|" + corners[(first + 1) % TriangleCorners] + "|" + corners[(first + 2) % TriangleCorners]);
				}
				triangles.Sort(string.CompareOrdinal);
				var hash = new Fnv();
				foreach (string triangle in triangles)
				{
					foreach (char c in triangle)
					{
						hash.Add(c);
					}
					hash.Add(-1);
				}
				builder.Append($" {mesh.GetSubMesh(submesh).topology}:{triangles.Count}:{hash.Value:x16}");
			}
			var poses = new List<string>();
			for (int i = 0; i < bindposes.Length; i++)
			{
				var pose = new StringBuilder(Bone(i)).Append('=');
				for (int e = 0; e < MatrixElements; e++)
				{
					pose.Append(F(bindposes[i][e]));
				}
				poses.Add(pose.ToString());
			}
			poses.Sort(string.CompareOrdinal);
			builder.Append(", bind poses ").Append(string.Join(";", poses));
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

		// A light pool object's name, see FindLightPools.
		private string Name(Transform transform) =>
			m_poolNames.TryGetValue(transform, out string name) ? name : $"{transform.name}[{transform.GetSiblingIndex().ToString(CultureInfo.InvariantCulture)}]";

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
