using UnityEngine;

namespace RiseAndSwine.Ui
{
	[RequireComponent(typeof(MeshRenderer))]
	[RequireComponent(typeof(MeshFilter))]
	[RequireComponent(typeof(SpriteReference))]
	[ExecuteInEditMode]
	public class Panel : MonoBehaviour, SpriteMeshGenerator
	{
		// The sprite sheet is a 3×3 grid of tiles, and the panel repeats the
		// centre tile.
		private const float SpriteTilesPerAxis = 3f;

		// One tile is a quad: four vertices and six triangle indices.
		private const int VerticesPerTile = 4;

		private const int IndicesPerTile = 6;

		// Vertex slots within a tile, in the order CreateMesh writes them.
		private const int TopLeftVertex = 1;

		private const int TopRightVertex = 2;

		private const int BottomRightVertex = 3;

		// Index slots within a tile: two triangles of three corners each, in draw
		// order (slot 0 starts the first triangle).
		private const int FirstTriangleMiddle = 1;

		private const int FirstTriangleEnd = 2;

		private const int SecondTriangleStart = 3;

		private const int SecondTriangleMiddle = 4;

		private const int SecondTriangleEnd = 5;

		// The panel grid is centred on the origin, and pivot offsets are measured
		// in the same 20-unit-tall camera space as the tiles.
		private const float CenteredTileOffset = -0.5f;

		private const float PivotWorldScale = -2f;

		// Defaults for the serialized panel size.
		private const int DefaultPanelWidth = 5;

		private const int DefaultPanelHeight = 3;

		public int width
		{
			get
			{
				return m_width;
			}
			set
			{
				if (value > 0 && value != m_width)
				{
					m_width = value;
					Rebuild(m_spriteData);
				}
			}
		}

		private void Awake()
		{
			if (!Application.isPlaying)
			{
				return;
			}
			RuntimeSpriteDatabase spriteDatabase = Resources.Load<GameObject>("GUISystem/SpriteDatabase").GetComponent<RuntimeSpriteDatabase>();
			m_spriteData = spriteDatabase.Find(GetComponent<SpriteReference>().Id);
			Rebuild(m_spriteData);
		}

		private void OnDestroy()
		{
			MeshFilter meshFilter = GetComponent<MeshFilter>();
			if (!Application.isPlaying)
			{
				if (meshFilter.sharedMesh)
				{
					DestroyImmediate(meshFilter.sharedMesh);
				}
			}
			else
			{
				Destroy(meshFilter.sharedMesh);
			}
		}

		private void Rebuild(SpriteData spriteData)
		{
			float scaleX = GetComponent<SpriteReference>().ScaleX;
			float scaleY = GetComponent<SpriteReference>().ScaleY;
			int tileWidth = (int)(scaleX * (float)spriteData.Width / SpriteTilesPerAxis);
			int tileHeight = (int)(scaleY * (float)spriteData.Height / SpriteTilesPerAxis);
			int meshWidth = tileWidth * m_width;
			int meshHeight = tileHeight * m_height;
			if (meshWidth != m_spriteWidth || meshHeight != m_spriteHeight || m_spriteUVRect != spriteData.UV)
			{
				m_spriteWidth = meshWidth;
				m_spriteHeight = meshHeight;
				m_spriteUVRect = spriteData.UV;
				CreateMesh(GetComponent<MeshFilter>(), tileWidth, tileHeight, spriteData, 0, 0);
			}
		}

		public void CreateMesh(MeshFilter mf, int tileWidth, int tileHeight, SpriteData data, int pivotX, int pivotY)
		{
			Vector3[] vertices = new Vector3[VerticesPerTile * m_width * m_height];
			int[] triangles = new int[IndicesPerTile * m_width * m_height];
			Vector2[] uvCoordinates = new Vector2[VerticesPerTile * m_width * m_height];
			Mesh mesh = new Mesh();
			mesh.name = string.Concat(new object[]
			{
				"GeneratedPanelMesh_",
				m_width * tileWidth,
				"x",
				m_height * tileHeight
			});
			if (!Application.isPlaying)
			{
				mesh.hideFlags = HideFlags.DontSave;
			}
			int vertexIndex = 0;
			for (int i = 0; i < m_height; i++)
			{
				for (int j = 0; j < m_width; j++)
				{
					float tileWorldWidth = 2f * (float)tileWidth * DefaultCameraSize / DefaultScreenHeight;
					float tileWorldHeight = 2f * (float)tileHeight * DefaultCameraSize / DefaultScreenHeight;
					float pivotOffsetX = PivotWorldScale * (float)pivotX * DefaultCameraSize / DefaultScreenHeight;
					float pivotOffsetY = PivotWorldScale * (float)pivotY * DefaultCameraSize / DefaultScreenHeight;
					float tileX = tileWorldWidth * (CenteredTileOffset * (float)m_width + (float)j);
					float tileY = tileWorldHeight * (CenteredTileOffset * (float)m_height + (float)i);
					vertices[vertexIndex * VerticesPerTile] = new Vector3(tileX + pivotOffsetX, tileY + pivotOffsetY, 0f);
					vertices[vertexIndex * VerticesPerTile + TopLeftVertex] = new Vector3(tileX + pivotOffsetX, tileY + pivotOffsetY + tileWorldHeight, 0f);
					vertices[vertexIndex * VerticesPerTile + TopRightVertex] = new Vector3(tileX + pivotOffsetX + tileWorldWidth, tileY + pivotOffsetY + tileWorldHeight, 0f);
					vertices[vertexIndex * VerticesPerTile + BottomRightVertex] = new Vector3(tileX + pivotOffsetX + tileWorldWidth, tileY + pivotOffsetY, 0f);
					triangles[vertexIndex * IndicesPerTile] = vertexIndex * VerticesPerTile;
					triangles[vertexIndex * IndicesPerTile + FirstTriangleMiddle] = vertexIndex * VerticesPerTile + TopLeftVertex;
					triangles[vertexIndex * IndicesPerTile + FirstTriangleEnd] = vertexIndex * VerticesPerTile + TopRightVertex;
					triangles[vertexIndex * IndicesPerTile + SecondTriangleStart] = vertexIndex * VerticesPerTile + TopRightVertex;
					triangles[vertexIndex * IndicesPerTile + SecondTriangleMiddle] = vertexIndex * VerticesPerTile + BottomRightVertex;
					triangles[vertexIndex * IndicesPerTile + SecondTriangleEnd] = vertexIndex * VerticesPerTile;
					Rect uvRect = GetUvs(j, i, data);
					uvCoordinates[vertexIndex * VerticesPerTile].x = uvRect.x;
					uvCoordinates[vertexIndex * VerticesPerTile].y = uvRect.y;
					uvCoordinates[vertexIndex * VerticesPerTile + TopLeftVertex].x = uvRect.x;
					uvCoordinates[vertexIndex * VerticesPerTile + TopLeftVertex].y = uvRect.y + uvRect.height;
					uvCoordinates[vertexIndex * VerticesPerTile + TopRightVertex].x = uvRect.x + uvRect.width;
					uvCoordinates[vertexIndex * VerticesPerTile + TopRightVertex].y = uvRect.y + uvRect.height;
					uvCoordinates[vertexIndex * VerticesPerTile + BottomRightVertex].x = uvRect.x + uvRect.width;
					uvCoordinates[vertexIndex * VerticesPerTile + BottomRightVertex].y = uvRect.y;
					vertexIndex++;
				}
			}
			mesh.vertices = vertices;
			mesh.triangles = triangles;
			mesh.uv = uvCoordinates;
			mf.sharedMesh = mesh;
			mf.sharedMesh.RecalculateNormals();
			mf.sharedMesh.RecalculateBounds();
		}

		private Rect GetUvs(int x, int y, SpriteData data)
		{
			Rect uvRect = new Rect(data.UV.x, data.UV.y, data.UV.width / SpriteTilesPerAxis, data.UV.height / SpriteTilesPerAxis);
			if (x == m_width - 1)
			{
				uvRect.x += 2f * uvRect.width;
			}
			else if (x > 0)
			{
				uvRect.x += uvRect.width;
			}
			if (y == m_height - 1)
			{
				uvRect.y += 2f * uvRect.height;
			}
			else if (y > 0)
			{
				uvRect.y += uvRect.height;
			}
			return uvRect;
		}

		private void OnDrawGizmos()
		{
			RefreshEditorView();
		}

		public void RefreshEditorView()
		{
			if (!Application.isPlaying && GetComponent<Renderer>().sharedMaterial && GetComponent<Renderer>().sharedMaterial.mainTexture)
			{
				if (m_spriteDatabase == null)
				{
					m_spriteDatabase = ((GameObject)Resources.Load("GUISystem/SpriteDatabase", typeof(GameObject))).GetComponent<RuntimeSpriteDatabase>();
				}
				SpriteData spriteData = m_spriteDatabase.Find(GetComponent<SpriteReference>().Id);
				if (spriteData != null)
				{
					Rebuild(spriteData);
				}
			}
		}

		[SerializeField]
		private int m_width = DefaultPanelWidth;

		[SerializeField]
		private int m_height = DefaultPanelHeight;

		public const float DefaultCameraSize = 10f;

		public const float DefaultCameraHeight = 20f;

		public const float DefaultScreenHeight = 768f;

		private int m_spriteWidth;

		private int m_spriteHeight;

		private Rect m_spriteUVRect = default(Rect);

		private RuntimeSpriteDatabase m_spriteDatabase;

		private SpriteData m_spriteData;
	}
}
