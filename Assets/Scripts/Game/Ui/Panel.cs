using UnityEngine;

namespace RiseAndSwine.Ui
{
	[RequireComponent(typeof(MeshRenderer))]
	[RequireComponent(typeof(MeshFilter))]
	[RequireComponent(typeof(SpriteReference))]
	[ExecuteInEditMode]
	public class Panel : MonoBehaviour, SpriteMeshGenerator
	{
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
			float scaleX = GetComponent<SpriteReference>().m_scaleX;
			float scaleY = GetComponent<SpriteReference>().m_scaleY;
			int tileWidth = (int)(scaleX * (float)spriteData.width / 3f);
			int tileHeight = (int)(scaleY * (float)spriteData.height / 3f);
			int meshWidth = tileWidth * m_width;
			int meshHeight = tileHeight * m_height;
			if (meshWidth != m_spriteWidth || meshHeight != m_spriteHeight || m_spriteUVRect != spriteData.uv)
			{
				m_spriteWidth = meshWidth;
				m_spriteHeight = meshHeight;
				m_spriteUVRect = spriteData.uv;
				CreateMesh(GetComponent<MeshFilter>(), tileWidth, tileHeight, spriteData, 0, 0);
			}
		}

		public void CreateMesh(MeshFilter mf, int tileWidth, int tileHeight, SpriteData data, int pivotX, int pivotY)
		{
			Vector3[] vertices = new Vector3[4 * m_width * m_height];
			int[] triangles = new int[6 * m_width * m_height];
			Vector2[] uvCoordinates = new Vector2[4 * m_width * m_height];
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
					float tileWorldWidth = 2f * (float)tileWidth * 10f / 768f;
					float tileWorldHeight = 2f * (float)tileHeight * 10f / 768f;
					float pivotOffsetX = -2f * (float)pivotX * 10f / 768f;
					float pivotOffsetY = -2f * (float)pivotY * 10f / 768f;
					float tileX = tileWorldWidth * (-0.5f * (float)m_width + (float)j);
					float tileY = tileWorldHeight * (-0.5f * (float)m_height + (float)i);
					vertices[vertexIndex * 4] = new Vector3(tileX + pivotOffsetX, tileY + pivotOffsetY, 0f);
					vertices[vertexIndex * 4 + 1] = new Vector3(tileX + pivotOffsetX, tileY + pivotOffsetY + tileWorldHeight, 0f);
					vertices[vertexIndex * 4 + 2] = new Vector3(tileX + pivotOffsetX + tileWorldWidth, tileY + pivotOffsetY + tileWorldHeight, 0f);
					vertices[vertexIndex * 4 + 3] = new Vector3(tileX + pivotOffsetX + tileWorldWidth, tileY + pivotOffsetY, 0f);
					triangles[vertexIndex * 6] = vertexIndex * 4;
					triangles[vertexIndex * 6 + 1] = vertexIndex * 4 + 1;
					triangles[vertexIndex * 6 + 2] = vertexIndex * 4 + 2;
					triangles[vertexIndex * 6 + 3] = vertexIndex * 4 + 2;
					triangles[vertexIndex * 6 + 4] = vertexIndex * 4 + 3;
					triangles[vertexIndex * 6 + 5] = vertexIndex * 4;
					Rect uvRect = GetUvs(j, i, data);
					uvCoordinates[vertexIndex * 4].x = uvRect.x;
					uvCoordinates[vertexIndex * 4].y = uvRect.y;
					uvCoordinates[vertexIndex * 4 + 1].x = uvRect.x;
					uvCoordinates[vertexIndex * 4 + 1].y = uvRect.y + uvRect.height;
					uvCoordinates[vertexIndex * 4 + 2].x = uvRect.x + uvRect.width;
					uvCoordinates[vertexIndex * 4 + 2].y = uvRect.y + uvRect.height;
					uvCoordinates[vertexIndex * 4 + 3].x = uvRect.x + uvRect.width;
					uvCoordinates[vertexIndex * 4 + 3].y = uvRect.y;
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
			Rect uvRect = new Rect(data.uv.x, data.uv.y, data.uv.width / 3f, data.uv.height / 3f);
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

		public int m_width = 5;

		public int m_height = 3;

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
