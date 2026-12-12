using System;
using System.Collections.Generic;
using System.IO;
using RiseAndSwine.Core;
using RiseAndSwine.Messages;
using RiseAndSwine.Presentation;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	// A level's loader prefab in Resources (Assets/Resources/levels): the
	// level's scene name, its singleton spawner and its baked level, which it
	// makes when LevelStub instantiates it (BakedLevelLoader). Rovio's binary
	// level data and its reader are gone (I3 step (d)); what is left of the
	// binary loader here are the steps the baked level repeats record by
	// record: the copy and its place, a terrain from its section, the record
	// number and OnDataLoaded.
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

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			m_isLoadingLevel = false;
		}

		// Whether the level's objects were all made: false until the loader
		// woke, and when its baked level failed (LoadBakedLevel).
		public bool Loaded { get; private set; }

		// The level's baked prefab. The loader refers to it directly, so it
		// reaches a player with the loader, through Resources; no asset bundle
		// carries it (see the baked levels in bundles note, I3).
		public BakedLevel BakedLevel => m_bakedLevel;

		public static bool IsLoadingLevel()
		{
			return m_isLoadingLevel;
		}

		public string SceneName
		{
			get
			{
				return m_sceneName;
			}
		}

		private void Awake()
		{
			if (m_singletonSpawner)
			{
				Instantiate<GameObject>(m_singletonSpawner);
			}
			RenderSettings.ambientLight = Color.white;
			LoadBakedLevel();
			gameObject.SetActive(false);
		}

		// A baked level that is missing or fails BakedLevelLoader's checks
		// (Validate) makes nothing. One that fails after it began to make the
		// level's objects stops there: BakedLevelLoader destroys what it made,
		// but not what their code did to the rest of the game. Either way the
		// level stays empty, with an error.
		private void LoadBakedLevel()
		{
			string problem;
			bool started = false;
			m_isLoadingLevel = true;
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
				m_isLoadingLevel = false;
			}
			if (problem == null)
			{
				Loaded = true;
			}
			else if (started)
			{
				Debug.LogError("LevelLoader: " + m_sceneName + " stopped loading its baked level (" + problem + "). It destroyed what it had made and loads nothing else.");
			}
			else
			{
				Debug.LogError("LevelLoader: " + m_sceneName + " did not load its baked level (" + problem + ") and loads nothing.");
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

		// Makes a record without prefab overrides (BakedLevelLoader): a copy of the
		// template, named and placed as the level says, then for a terrain its
		// section read from data, as the binary loader made every prefab record;
		// references are the assets a terrain section refers to by index.
		internal GameObject LoadPrefabInstance(int record, GameObject original, string name, GameObject parent, Vector3 position, Vector3 euler, Vector3 localScale, DataType dataType, BinaryReader data, IReadOnlyList<UnityEngine.Object> references)
		{
			// A light or owner made from here on, by the copy or by its code
			// (its OnDataLoaded included), belongs to this record (CreationKey).
			CreationKey.RecordBeingLoaded = record;
			GameObject gameObject = InstantiatePrefabInstance(original, out List<MeshCollider> disabledColliders);
			gameObject.name = name;
			if (parent != null)
			{
				gameObject.transform.parent = parent.transform;
			}
			gameObject.transform.position = position;
			gameObject.transform.rotation = Quaternion.Euler(euler);
			gameObject.transform.localScale = localScale;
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
			return gameObject;
		}

		private GameObject InstantiatePrefabInstance(GameObject original, out List<MeshCollider> disabledColliders)
		{
			disabledColliders = null;
			if (original.GetComponent<e2dTerrain>() == null)
			{
				return Instantiate<GameObject>(original);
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

		// A record that only groups the records after it, as the binary loader
		// created it.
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

		private void ReadData(int record, GameObject obj, DataType dataType, BinaryReader reader, IReadOnlyList<UnityEngine.Object> references)
		{
			if (dataType == DataType.Terrain)
			{
				ReadTerrain(obj, reader, references);
			}
			MarkTemplate(record, obj);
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
			else
			{
				// A terrain saved without a collider has no collider mesh to remove.
				if (obj.transform.Find(e2dConstants.COLLIDER_MESH_NAME))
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
					Destroy(colliderObject);
				}
			}
		}

		// Reads past one terrain section as ReadTerrain reads it, without building
		// anything, so BakedLevelLoader can check a baked level's terrain data
		// before it makes the level (and BakedLevelChecks can break it):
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
		private BakedLevel m_bakedLevel;

		private static bool m_isLoadingLevel;

		private GameObject m_inactiveTerrainRoot;

		// What follows a prefab record in the level data, as the byte Rovio's
		// binary data stored. Baked levels store the number (BakedLevel.Record.Data):
		// never renumber it.
		public enum DataType
		{
			None = 0,
			Terrain = 1,
			PrefabOverrides = 2
		}
	}
}
