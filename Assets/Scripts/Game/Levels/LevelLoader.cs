using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RiseAndSwine.Core;
using RiseAndSwine.Messages;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public class LevelLoader : MonoBehaviour
	{
		// The level data stores a colour as one RGBA word, a byte per channel from
		// red in the high byte; a byte maps to 0-1 by ByteToUnit (1/255).
		private const int RedShift = 24;

		private const int GreenShift = 16;

		private const int BlueShift = 8;

		private const uint ChannelMask = 255U;

		private const float ByteToUnit = 0.003921569f;

		// A Vector2 in the stream is two floats.
		private const int Vector2Size = 8;

		// Terrain meshes are drawn just in front of z = 0.
		private const float TerrainMeshZ = -0.01f;

		// The terrain collider is a band around the outline, centred on z = 0. Each
		// outline point i has a front vertex 2i and a back vertex 2i + 1; each edge
		// to the next point is two triangles, six indices, the second triangle from
		// index 3 on and reaching the next point's back vertex (2i + 3).
		private const float HalfDepth = 0.5f;

		private const int IndicesPerEdge = 6;

		private const int SecondTriangle = 3;

		private const int NextBackVertex = 3;

#if UNITY_EDITOR || RS_PLAYER_REPLAY
		internal GameObject ReplaySpawner => m_singletonSpawner;
#endif

		// Where a level's objects come from. Bytes reads Rovio's binary level data
		// (m_data) with ObjectDeserializer, as the game always has. Baked
		// instantiates the level prefab that the Editor level baker made from the
		// same data (m_bakedLevel, see BakedLevelLoader). Both stay selectable
		// per level until every level matches (docs/architecture/modding.md, I3).
		// Loader prefabs store the number: never renumber it.
		public enum DataSource
		{
			Bytes = 0,
			Baked = 1
		}

		// The Editor level baker (Assets/Editor/LevelBake) reads a level with this
		// class's own reader, in edit mode, and saves what it builds. A bake
		// differs from the game only through this session: it creates the prefab
		// instances the baker can save, it is told about every record, and no
		// OnDataLoaded is sent. The game never has one.
		public interface IBakeSession
		{
			// A copy of a template that has no e2dTerrain, at the template's own
			// place at the scene root, for a record with this data type. (Terrain
			// templates are copied with Instantiate, as in the game.)
			GameObject InstantiateTemplate(GameObject template, DataType dataType);

			// A record that only groups others, after it was created and placed,
			// before its children are read.
			void ParentRead(int record, GameObject obj, Vector3 position, int childCount);

			// A prefab record, after the reader has finished it: the place the data
			// gave it, where the record's data (after its type byte) starts and
			// ends in the level data, and the object's prefab override text that
			// ObjectDeserializer never reached, or null.
			void PrefabRead(int record, GameObject obj, GameObject template, DataType dataType, Vector3 position, Vector3 euler, Vector3 localScale, int dataStart, int dataEnd, string unread);
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
#if UNITY_EDITOR
			LevelLoader.EditorDataSourceOverride = null;
#endif
			LevelLoader.m_isLoadingLevel = false;
		}

#if UNITY_EDITOR
		// Tests and screenshot captures load every level from this source instead
		// of the loader's own setting.
		public static DataSource? EditorDataSourceOverride { get; set; }
#endif

		public DataSource ActiveDataSource
		{
			get
			{
#if UNITY_EDITOR
				if (EditorDataSourceOverride.HasValue)
				{
					return EditorDataSourceOverride.Value;
				}
#endif
				return m_dataSource;
			}
		}

		// Where the level's objects came from: Bytes also when it was set to
		// Baked and its baked level failed before it made anything
		// (LoadBakedLevel); null until a level has loaded, and when a baked level
		// failed after it began to make its objects.
		public DataSource? LoadedDataSource { get; private set; }

		// The level's binary data, its templates and the assets the data refers
		// to by index, for the level baker.
		public BundleDataObject LevelData => m_data;

		public IReadOnlyList<GameObject> Prefabs => m_prefabs;

		public IReadOnlyList<UnityEngine.Object> References => m_references;

		// The level's baked prefab. The loader refers to it directly, so it
		// reaches a player with the loader, through Resources, whichever source
		// the loader selects: the templates and assets it refers to are the
		// loader's own (m_prefabs, m_references), and no asset bundle carries a
		// second copy of them (see the baked levels in bundles note, I3).
		public BakedLevel BakedLevel => m_bakedLevel;

		#if UNITY_EDITOR
		// The level baker refers the loader to the level's baked prefab.
		public void SetBakedLevel(BakedLevel level)
		{
			m_bakedLevel = level;
		}
		#endif

#if UNITY_EDITOR || RS_PLAYER_REPLAY
		// The physics replay's level source check sets the serialized switch on
		// a copy before it wakes, so the level loads as a loader prefab with this
		// setting would, in the Editor and in the replay player.
		public void SetDataSource(DataSource source)
		{
			m_dataSource = source;
		}
#endif

		public string AssetBundleName
		{
			get
			{
				return m_data.AssetBundle;
			}
		}

		public static bool IsLoadingLevel()
		{
			return LevelLoader.m_isLoadingLevel;
		}

		public string SceneName
		{
			get
			{
				return m_sceneName;
			}
		}

		public void SetSceneName(string sceneName)
		{
			m_sceneName = sceneName;
		}

		public void SetSingletonSpawner(GameObject singletonSpawner)
		{
			m_singletonSpawner = singletonSpawner;
		}

		public void AddPrefab(GameObject prefab)
		{
			m_prefabs.Add(prefab);
		}

		public void ClearPrefabs()
		{
			m_prefabs.Clear();
		}

		public void SetReferences(List<UnityEngine.Object> references)
		{
			m_references = references;
		}

		public Dictionary<GameObject, int> GetPrefabMapping()
		{
			Dictionary<GameObject, int> dictionary = new Dictionary<GameObject, int>();
			for (int i = 0; i < m_prefabs.Count; i++)
			{
				dictionary[m_prefabs[i]] = i;
			}
			return dictionary;
		}

		private void Awake()
		{
			if (m_singletonSpawner)
			{
				Instantiate<GameObject>(m_singletonSpawner);
			}
			RenderSettings.ambientLight = Color.white;
			if (ActiveDataSource == LevelLoader.DataSource.Baked)
			{
				LoadBakedLevel();
			}
			else
			{
				LoadBinaryLevel();
			}
			gameObject.SetActive(false);
		}

		private void LoadBinaryLevel()
		{
			TextAsset textAsset = m_data.LoadValue<TextAsset>();
			using (MemoryStream memoryStream = new MemoryStream(textAsset.bytes, false))
			{
				BinaryReader reader = new BinaryReader(memoryStream);
				LevelLoader.m_isLoadingLevel = true;
				try
				{
					ReadLevel(reader);
				}
				finally
				{
					// A level that fails to load must not leave the flag set: the
					// next level's LevelManager and Bridges would wait for an
					// OnDataLoaded that never comes.
					LevelLoader.m_isLoadingLevel = false;
					CreationKey.RecordBeingLoaded = CreationKey.CreatedAfterLoad;
				}
			}
			LoadedDataSource = LevelLoader.DataSource.Bytes;
			Resources.UnloadAsset(textAsset);
		}

		// A baked level that is missing or fails BakedLevelLoader's checks
		// (Validate) has made nothing yet; while both sources exist the level then
		// loads from its binary data, which it was baked from. One that fails
		// after it began to make the level's objects stops there with an error:
		// BakedLevelLoader destroys what it made, but not what their code did to
		// the rest of the game, and the binary data's objects would do it again.
		private void LoadBakedLevel()
		{
			string problem;
			bool started = false;
			LevelLoader.m_isLoadingLevel = true;
			try
			{
				problem = m_bakedLevel == null
					? "the loader refers to no baked level"
					: BakedLevelLoader.TryLoad(m_bakedLevel, this, out started);
			}
			catch (Exception exception)
			{
				problem = exception.ToString();
			}
			finally
			{
				CreationKey.RecordBeingLoaded = CreationKey.CreatedAfterLoad;
				DestroyInactiveTerrainRoot();
				LevelLoader.m_isLoadingLevel = false;
			}
			if (problem == null)
			{
				LoadedDataSource = LevelLoader.DataSource.Baked;
			}
			else if (started)
			{
				Debug.LogError("LevelLoader: " + m_sceneName + " stopped loading its baked level (" + problem + "; rebake it with LevelBaker.BakeAll()). It destroyed what it had made and loads nothing else.");
			}
			else
			{
				Debug.LogError("LevelLoader: " + m_sceneName + " did not load its baked level (" + problem + "; rebake it with LevelBaker.BakeAll()), so it loads its binary data instead.");
				LoadBinaryLevel();
			}
		}

		// Reads the level data for the Editor level baker, see IBakeSession.
		public void ReadForBake(byte[] data, IBakeSession session)
		{
			m_bake = session;
			using (MemoryStream memoryStream = new MemoryStream(data, false))
			{
				BinaryReader reader = new BinaryReader(memoryStream);
				LevelLoader.m_isLoadingLevel = true;
				try
				{
					ReadLevel(reader);
				}
				finally
				{
					LevelLoader.m_isLoadingLevel = false;
					CreationKey.RecordBeingLoaded = CreationKey.CreatedAfterLoad;
					m_bake = null;
				}
			}
		}

		// Reads one terrain record's section of a baked level's terrain data for
		// the Editor level baker, which reads every section it saved back this
		// way and compares the terrain with the one ReadForBake built.
		public GameObject ReadTerrainForBake(int record, GameObject original, string name, Vector3 position, Vector3 euler, Vector3 localScale, BinaryReader data, IReadOnlyList<UnityEngine.Object> references, IBakeSession session)
		{
			m_bake = session;
			try
			{
				return LoadPrefabInstance(record, original, name, null, position, euler, localScale, LevelLoader.DataType.Terrain, data, references);
			}
			finally
			{
				CreationKey.RecordBeingLoaded = CreationKey.CreatedAfterLoad;
				DestroyInactiveTerrainRoot();
				m_bake = null;
			}
		}

		private void ReadLevel(BinaryReader reader)
		{
			int objectCount = reader.ReadInt32();
			m_recordCount = 0;
			try
			{
				for (int i = 0; i < objectCount; i++)
				{
					ReadObject(null, reader);
				}
			}
			finally
			{
				DestroyInactiveTerrainRoot();
			}
		}

		private void DestroyInactiveTerrainRoot()
		{
			if (m_inactiveTerrainRoot != null)
			{
				DestroyImmediate(m_inactiveTerrainRoot);
				m_inactiveTerrainRoot = null;
			}
		}

		private void ReadObject(GameObject parent, BinaryReader reader)
		{
			int record = m_recordCount++;
			short childCount = reader.ReadInt16();
			if (childCount == 0)
			{
				ReadPrefabInstance(record, parent, reader);
			}
			else
			{
				ReadParentObject(record, childCount, parent, reader);
			}
		}

		private void ReadPrefabInstance(int record, GameObject parent, BinaryReader reader)
		{
			string name = reader.ReadString();
			short index = reader.ReadInt16();
			GameObject original = m_prefabs[(int)index];
			Vector3 position = ReadVector3(reader);
			Vector3 euler = ReadVector3(reader);
			Vector3 localScale = ReadVector3(reader);
			LevelLoader.DataType dataType = (LevelLoader.DataType)reader.ReadByte();
			LoadPrefabInstance(record, original, name, parent, position, euler, localScale, dataType, reader, m_references);
		}

		// Makes a prefab record's object: a copy of the template, named and placed
		// as the data says, then the record's data read from data. A baked level
		// makes its records without prefab overrides here too (BakedLevelLoader),
		// so both sources make them with the same calls; references are the assets
		// a terrain section refers to by index.
		internal GameObject LoadPrefabInstance(int record, GameObject original, string name, GameObject parent, Vector3 position, Vector3 euler, Vector3 localScale, LevelLoader.DataType dataType, BinaryReader data, IReadOnlyList<UnityEngine.Object> references)
		{
			// A light or owner made from here on, by the copy or by its code
			// (its OnDataLoaded included), belongs to this record (CreationKey).
			CreationKey.RecordBeingLoaded = record;
			GameObject gameObject = InstantiatePrefabInstance(original, dataType, out List<MeshCollider> disabledColliders);
			gameObject.name = name;
			if (parent != null)
			{
				gameObject.transform.parent = parent.transform;
			}
			gameObject.transform.position = position;
			gameObject.transform.rotation = Quaternion.Euler(euler);
			gameObject.transform.localScale = localScale;
			int dataStart = m_bake != null ? (int)data.BaseStream.Position : 0;
			ReadData(record, gameObject, dataType, data, references);
			if (original.GetComponent<e2dTerrain>() != null)
			{
				TerrainColliderCooking.Apply(gameObject);
			}
			if (disabledColliders != null)
			{
				foreach (MeshCollider collider in disabledColliders)
				{
					if (collider != null && collider.sharedMesh != null && collider.sharedMesh.vertexCount > 0)
					{
						collider.enabled = true;
					}
				}
			}
			if (m_bake != null)
			{
				m_bake.PrefabRead(record, gameObject, original, dataType, position, euler, localScale, dataStart, (int)data.BaseStream.Position, m_unread);
				m_unread = null;
			}
			return gameObject;
		}

		private GameObject InstantiatePrefabInstance(GameObject original, LevelLoader.DataType dataType, out List<MeshCollider> disabledColliders)
		{
			disabledColliders = null;
			if (original.GetComponent<e2dTerrain>() == null)
			{
				return m_bake == null ? Instantiate<GameObject>(original) : m_bake.InstantiateTemplate(original, dataType);
			}
			if (m_inactiveTerrainRoot == null)
			{
				m_inactiveTerrainRoot = new GameObject("LevelLoaderInactiveRoot");
				m_inactiveTerrainRoot.SetActive(false);
			}
			GameObject instance = Instantiate<GameObject>(original, m_inactiveTerrainRoot.transform);
			foreach (MeshCollider meshCollider in instance.GetComponentsInChildren<MeshCollider>(true))
			{
				TerrainColliderCooking.Apply(meshCollider);
				if (meshCollider.enabled && meshCollider.sharedMesh == null)
				{
					// e2dTerrain.OnEnable() calls RebuildAllMaterials() before RebuildAllMeshes(),
					// assigning a 0-vertex Mesh() to _collider. Keep the collider disabled until
					// real mesh data and transforms are set so BVH33 does not cook an empty mesh
					// and no placeholder shape ever registers in PhysX.
					meshCollider.enabled = false;
					if (disabledColliders == null)
					{
						disabledColliders = new List<MeshCollider>(1);
					}
					disabledColliders.Add(meshCollider);
				}
			}
			// Match Instantiate(original): activate at scene root before setting parent and transforms.
			instance.transform.SetParent(null, false);
			TerrainColliderCooking.Apply(instance);
			return instance;
		}

		private void ReadParentObject(int record, short childCount, GameObject parent, BinaryReader reader)
		{
			string name = reader.ReadString();
			Vector3 position = ReadVector3(reader);
			GameObject gameObject = LevelLoader.CreateGroup(name, parent, position);
			m_bake?.ParentRead(record, gameObject, position, childCount);
			for (int i = 0; i < (int)childCount; i++)
			{
				ReadObject(gameObject, reader);
			}
		}

		// A record that only groups the records after it, as both data sources
		// create it.
		internal static GameObject CreateGroup(string name, GameObject parent, Vector3 position)
		{
			GameObject gameObject = new GameObject();
			gameObject.name = name;
			if (parent != null)
			{
				gameObject.transform.parent = parent.transform;
			}
			gameObject.transform.position = position;
			return gameObject;
		}

		private Vector2 ReadVector2(BinaryReader reader)
		{
			Vector2 result;
			result.x = reader.ReadSingle();
			result.y = reader.ReadSingle();
			return result;
		}

		private Vector3 ReadVector3(BinaryReader reader)
		{
			Vector3 result;
			result.x = reader.ReadSingle();
			result.y = reader.ReadSingle();
			result.z = reader.ReadSingle();
			return result;
		}

		private Color ReadColor(BinaryReader reader)
		{
			uint rgba = reader.ReadUInt32();
			Color result;
			result.r = (rgba >> RedShift & ChannelMask) * ByteToUnit;
			result.g = (rgba >> GreenShift & ChannelMask) * ByteToUnit;
			result.b = (rgba >> BlueShift & ChannelMask) * ByteToUnit;
			result.a = (rgba & ChannelMask) * ByteToUnit;
			return result;
		}

		private void ReadData(int record, GameObject obj, LevelLoader.DataType dataType, BinaryReader reader, IReadOnlyList<UnityEngine.Object> references)
		{
			if (dataType == LevelLoader.DataType.Terrain)
			{
				ReadTerrain(obj, reader, references);
				LevelLoader.MarkTemplate(record, obj);
			}
			else if (dataType == LevelLoader.DataType.PrefabOverrides)
			{
				ReadPrefabOverrides(record, obj, reader);
			}
			else
			{
				LevelLoader.MarkTemplate(record, obj);
			}
		}

		// LevelManager clones its templates in reverse creation order, as the
		// original game did, and PointLightContainer and LightManager put the
		// record's lights and light owners where the original game had them.
		// The record's overrides can add the marker, so this runs after them.
		internal static void MarkTemplate(int record, GameObject obj)
		{
			DynamicObject template = obj.GetComponent<DynamicObject>();
			if (template != null)
			{
				template.LoaderRecord = record;
			}
			foreach (ICreationOrdered ordered in obj.GetComponentsInChildren<ICreationOrdered>(true))
			{
				ordered.SetLoaderRecord(record);
			}
		}

		private void ReadPrefabOverrides(int record, GameObject obj, BinaryReader reader)
		{
			int count = reader.ReadInt32();
			byte[] buffer = new byte[count];
			reader.Read(buffer, 0, count);
			using (MemoryStream memoryStream = new MemoryStream(buffer))
			{
				using (StreamReader streamReader = new StreamReader(memoryStream, Encoding.UTF8))
				{
					ObjectDeserializer.ObjectReader reader2 = new ObjectDeserializer.ObjectReader(streamReader, m_references);
					ObjectDeserializer.ReadFile(obj, reader2);
					if (m_bake != null && streamReader.Peek() >= 0)
					{
						m_unread = streamReader.ReadToEnd();
					}
				}
			}
			LevelLoader.MarkTemplate(record, obj);
			if (m_bake != null)
			{
				// The baked level sends this when it is loaded (BakedLevelLoader).
				return;
			}
			// Every component in its order on the object, as SendMessage("OnDataLoaded")
			// did: level objects (LevelManager among them) finish their setup here,
			// before the next object is read.
			MessageDispatch.Send<MonoBehaviour>(obj, LevelLoader.SendDataLoaded);
		}

		internal static void SendDataLoaded(MonoBehaviour behaviour)
		{
			if (behaviour is IDataLoadedReceiver receiver)
			{
				receiver.OnDataLoaded();
			}
			else if (behaviour is MentalTools.BezierCurve)
			{
				// MentalTools is third-party code we do not edit, so BezierCurve cannot
				// implement IDataLoadedReceiver. Its private OnDataLoaded() does exactly
				// this (LitArea in night levels).
				MentalTools.BezierMesh mesh = behaviour.GetComponent<MentalTools.BezierMesh>();
				if (mesh != null)
				{
					mesh.CreateMesh();
				}
			}
		}

		private void ReadTerrain(GameObject obj, BinaryReader reader, IReadOnlyList<UnityEngine.Object> references)
		{
			e2dTerrain terrain = obj.GetComponent<e2dTerrain>();
			terrain.FillTextureTileOffsetX = reader.ReadSingle();
			terrain.FillTextureTileOffsetY = reader.ReadSingle();
			GameObject fill = obj.transform.Find("_fill").gameObject;
			MeshFilter filter = fill.GetComponent<MeshFilter>();
			Mesh sharedMesh = ReadMesh(false, true, false, reader, terrain);
			Color color = ReadColor(reader);
			int index = reader.ReadInt32();
			filter.sharedMesh = sharedMesh;
			fill.GetComponent<Renderer>().sharedMaterial.color = color;
			Texture2D fillTexture = references[index] as Texture2D;
			if (fillTexture == null)
			{
				Debug.LogError("LevelLoader: " + m_sceneName + " terrain " + obj.name + " uses reference " + index + " as its fill texture, which is not a Texture2D.");
			}
			fill.GetComponent<Renderer>().sharedMaterial.mainTexture = fillTexture;
			GameObject curve = obj.transform.Find("_curve").gameObject;
			filter = curve.GetComponent<MeshFilter>();
			sharedMesh = ReadMesh(false, false, true, reader, terrain);
			filter.sharedMesh = sharedMesh;
			int curveTextureCount = reader.ReadInt32();
			for (int i = 0; i < curveTextureCount; i++)
			{
				if (i >= terrain.CurveTextures.Count)
				{
					terrain.CurveTextures.Add(new e2dCurveTexture(null));
				}
				int index2 = reader.ReadInt32();
				Texture curveTexture = references[index2] as Texture;
				if (curveTexture == null)
				{
					Debug.LogError("LevelLoader: " + m_sceneName + " terrain " + obj.name + " uses reference " + index2 + " as a curve texture, which is not a Texture.");
				}
				terrain.CurveTextures[i].texture = curveTexture;
				terrain.CurveTextures[i].size = ReadVector2(reader);
				terrain.CurveTextures[i].fixedAngle = reader.ReadBoolean();
				terrain.CurveTextures[i].fadeThreshold = reader.ReadSingle();
			}
			int hasControlTexture = reader.ReadInt32();
			if (hasControlTexture > 0)
			{
				int count = reader.ReadInt32();
				byte[] data = reader.ReadBytes(count);
				Texture2D texture2D = new Texture2D(1, 1, TextureFormat.ARGB32, false);
				texture2D.filterMode = FilterMode.Bilinear;
				texture2D.wrapMode = TextureWrapMode.Clamp;
				texture2D.anisoLevel = 1;
				if (!texture2D.LoadImage(data))
				{
					throw new InvalidOperationException("Can't load control texture");
				}
				terrain.CurveMesh.ControlTextures.Clear();
				terrain.CurveMesh.ControlTextures.Add(texture2D);
				terrain.CurveMesh.RebuildMaterial();
			}
			bool hasCollision = reader.ReadBoolean();
			if (hasCollision)
			{
				filter = fill.GetComponent<MeshFilter>();
				Mesh sharedMesh2 = filter.sharedMesh;
				CreateCollider(obj, sharedMesh2.vertices);
			}
			else if (obj.transform.Find(e2dConstants.COLLIDER_MESH_NAME))
			{
				GameObject colliderObject = obj.transform.Find(e2dConstants.COLLIDER_MESH_NAME).gameObject;
				MeshCollider meshCollider = colliderObject.GetComponent<MeshCollider>();
				Mesh unusedColliderMesh = meshCollider != null ? meshCollider.sharedMesh : null;
				if (meshCollider != null)
				{
					meshCollider.sharedMesh = null;
				}
				if (unusedColliderMesh != null)
				{
					DestroyImmediate(unusedColliderMesh);
				}
				if (m_bake != null)
				{
					// Edit mode has no deferred Destroy; the baked level has no
					// such object either way.
					DestroyImmediate(colliderObject);
				}
				else
				{
					Destroy(colliderObject);
				}
			}
		}

		// Reads past one terrain section as ReadTerrain reads it, without building
		// anything, so BakedLevelLoader can check a baked level's terrain data
		// before it makes the level (and the level baker's checks can break it):
		// what the section uses and builds. A section that ends early throws
		// EndOfStreamException, and a count ReadTerrain cannot use
		// InvalidDataException; that includes an empty control texture, which
		// Texture2D.LoadImage rejects.
		public static TerrainScan ScanTerrain(BinaryReader reader)
		{
			var scan = new TerrainScan();
			reader.ReadSingle();
			reader.ReadSingle();
			ScanMesh(reader);
			reader.ReadUInt32();
			scan.FillTextures.Add(reader.ReadInt32());
			ScanMesh(reader);
			int curveTextureCount = reader.ReadInt32();
			for (int i = 0; i < curveTextureCount; i++)
			{
				scan.CurveTextures.Add(reader.ReadInt32());
				reader.ReadSingle();
				reader.ReadSingle();
				reader.ReadBoolean();
				reader.ReadSingle();
			}
			int hasControlTexture = reader.ReadInt32();
			if (hasControlTexture > 0)
			{
				scan.ControlTextureCountAt = reader.BaseStream.Position;
				int count = reader.ReadInt32();
				if (count == 0)
				{
					throw new InvalidDataException("empty control texture");
				}
				Skip(reader, count, 1);
			}
			scan.Collision = reader.ReadBoolean();
			return scan;
		}

		public sealed class TerrainScan
		{
			// The reference indices the section uses as its fill texture (a
			// Texture2D) and as curve textures (a Texture).
			public readonly List<int> FillTextures = new List<int>();
			public readonly List<int> CurveTextures = new List<int>();

			// Where in the stream the control texture's byte count is, or -1.
			public long ControlTextureCountAt = -1;

			// Whether the section builds a collider.
			public bool Collision;
		}

		// ReadMesh's reads with readUV false, as ReadTerrain calls it: vertices of
		// two floats, then triangles of one short.
		private static void ScanMesh(BinaryReader reader)
		{
			Skip(reader, reader.ReadInt32(), Vector2Size);
			Skip(reader, reader.ReadInt32(), 2);
		}

		private static void Skip(BinaryReader reader, int count, int size)
		{
			if (count < 0)
			{
				throw new InvalidDataException("negative count " + count);
			}
			Stream stream = reader.BaseStream;
			if ((long)count * size > stream.Length - stream.Position)
			{
				throw new EndOfStreamException();
			}
			stream.Seek((long)count * size, SeekOrigin.Current);
		}

		private Mesh ReadMesh(bool readUV, bool fillMesh, bool readColor, BinaryReader reader, e2dTerrain terrain)
		{
			Mesh mesh = new Mesh();
			int count = reader.ReadInt32();
			Vector3[] vertices = new Vector3[count];
			if (fillMesh)
			{
				for (int i = 0; i < vertices.Length; i++)
				{
					vertices[i] = ReadVector2(reader);
				}
				Vector2[] uv = new Vector2[vertices.Length];
				float inverseTileWidth = 1f / terrain.FillTextureTileWidth;
				float inverseTileHeight = 1f / terrain.FillTextureTileHeight;
				for (int j = 0; j < uv.Length; j++)
				{
					uv[j].x = (vertices[j].x - terrain.FillTextureTileOffsetX) * inverseTileWidth;
					uv[j].y = (vertices[j].y - terrain.FillTextureTileOffsetY) * inverseTileHeight;
				}
				mesh.vertices = vertices;
				mesh.uv = uv;
			}
			else
			{
				Color[] colors = new Color[vertices.Length];
				for (int k = 0; k < vertices.Length; k++)
				{
					vertices[k] = ReadVector2(reader);
					vertices[k].z = TerrainMeshZ;
					colors[k].r = (float)((k + 1) % 2);
				}
				Vector2[] uv = new Vector2[vertices.Length];
				int pairCount = count / 2;
				float pathLength = 0f;
				for (int l = 1; l < pairCount; l++)
				{
					int pairIndex = l;
					int vertexIndex = 2 * pairIndex;
					float magnitude = (vertices[vertexIndex] - vertices[vertexIndex - 2]).magnitude;
					pathLength += magnitude;
					uv[vertexIndex] = (uv[vertexIndex + 1] = new Vector2(pathLength, (float)pairIndex));
				}
				mesh.vertices = vertices;
				mesh.colors = colors;
				mesh.uv = uv;
			}
			if (readUV)
			{
				int uvCount = reader.ReadInt32();
				Vector2[] uv = new Vector2[uvCount];
				for (int m = 0; m < uv.Length; m++)
				{
					uv[m] = ReadVector2(reader);
				}
				mesh.uv = uv;
			}
			int triangleCount = reader.ReadInt32();
			int[] triangles = new int[triangleCount];
			for (int n = 0; n < triangleCount; n++)
			{
				triangles[n] = (int)reader.ReadInt16();
			}
			mesh.triangles = triangles;
			return mesh;
		}

		private Vector2 GetPointFillUV(e2dTerrain terrain, Vector2 curvePoint)
		{
			float x = (curvePoint.x - terrain.FillTextureTileOffsetX) / terrain.FillTextureTileWidth;
			float y = (curvePoint.y - terrain.FillTextureTileOffsetY) / terrain.FillTextureTileHeight;
			return new Vector2(x, y);
		}

		public void CreateCollider(GameObject obj, Vector3[] polygon)
		{
			Vector3[] vertices = new Vector3[2 * polygon.Length];
			int[] triangles = new int[IndicesPerEdge * polygon.Length];
			for (int i = 0; i < polygon.Length; i++)
			{
				int vertexIndex = 2 * i;
				vertices[vertexIndex] = new Vector3(polygon[i].x, polygon[i].y, -HalfDepth * e2dConstants.COLLISION_MESH_Z_DEPTH);
				vertices[vertexIndex + 1] = new Vector3(polygon[i].x, polygon[i].y, HalfDepth * e2dConstants.COLLISION_MESH_Z_DEPTH);
				int triangleIndex = IndicesPerEdge * i;
				triangles[triangleIndex] = vertexIndex % vertices.Length;
				triangles[triangleIndex + 1] = (vertexIndex + 1) % vertices.Length;
				triangles[triangleIndex + 2] = (vertexIndex + 2) % vertices.Length;
				triangles[triangleIndex + SecondTriangle] = (vertexIndex + 2) % vertices.Length;
				triangles[triangleIndex + (SecondTriangle + 1)] = (vertexIndex + 1) % vertices.Length;
				triangles[triangleIndex + (SecondTriangle + 2)] = (vertexIndex + NextBackVertex) % vertices.Length;
			}
			Transform transform = obj.transform.Find(e2dConstants.COLLIDER_MESH_NAME);
			MeshCollider collider = transform.GetComponent<MeshCollider>();
			TerrainColliderCooking.Apply(collider);
			collider.sharedMesh = new Mesh
			{
				vertices = vertices,
				triangles = triangles
			};
			transform.localPosition = Vector3.zero;
			transform.localRotation = Quaternion.identity;
			transform.localScale = Vector3.one;
			if (obj.layer != LayerMask.NameToLayer("IceGround"))
			{
				collider.gameObject.layer = LayerMask.NameToLayer("Ground");
			}
		}

		public override string ToString()
		{
			return SceneName;
		}

		[SerializeField]
		private string m_sceneName;

		[SerializeField]
		private GameObject m_singletonSpawner;

		[SerializeField]
		private List<GameObject> m_prefabs = new List<GameObject>();

		[SerializeField]
		private List<UnityEngine.Object> m_references = new List<UnityEngine.Object>();

		[SerializeField]
		private BundleDataObject m_data;

		[SerializeField]
		private LevelLoader.DataSource m_dataSource;

		// Written by the level baker only (LevelBaker.BakeAll).
		[SerializeField]
		private BakedLevel m_bakedLevel;

		private static bool m_isLoadingLevel;

		// Records read so far, parents and children alike: the sequence in which this
		// loader creates the level's objects.
		private int m_recordCount;

		private GameObject m_inactiveTerrainRoot;

		private LevelLoader.IBakeSession m_bake;

		private string m_unread;

		// What follows a prefab record in the level data, as the byte the data
		// stores. Baked levels store the number too (BakedLevel.Record.Data):
		// never renumber it.
		public enum DataType
		{
			None = 0,
			Terrain = 1,
			PrefabOverrides = 2
		}
	}
}
