using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Ui
{
	public class SpriteManager : MonoBehaviour
	{
		// Width and height of the sprite atlas texture; the UVs are inset by half
		// a texel of it.
		private const int AtlasSizePixels = 1024;

		// The atlas is split into this many cells along each side by default.
		private const int DefaultAtlasGridSubdivisions = 8;

		// The sprite is a quad: corners bottom left, top left, top right, bottom right.
		private const int QuadVertexCount = 4;

		public Mesh SpriteMesh
		{
			get
			{
				return m_spriteMesh;
			}
		}

		private void Awake()
		{
			MeshFilter meshFilter = GetComponent(typeof(MeshFilter)) as MeshFilter;
			CreatePlane(meshFilter);
			MapUVToTexture(m_uvX, m_uvY, m_width, m_height);
		}

		public void MapUVToTexture(int UVx, int UVy, int width, int height)
		{
			if (m_spriteMesh == null)
			{
				return;
			}
			m_uvX = UVx;
			m_uvY = UVy;
			m_width = width;
			m_height = height;
			Vector3[] vertices = m_spriteMesh.vertices;
			Vector2[] uvs = new Vector2[vertices.Length];
			for (int vertexIndex = 0; vertexIndex < uvs.Length; vertexIndex++)
			{
				float uOffset = 0.5f * (1f / (float)m_atlasGridSubdivisions / (float)(AtlasSizePixels / m_atlasGridSubdivisions)) * vertices[vertexIndex].x;
				float vOffset = 0.5f * (1f / (float)m_atlasGridSubdivisions / (float)(AtlasSizePixels / m_atlasGridSubdivisions)) * vertices[vertexIndex].y;
				float u = Mathf.Clamp(vertices[vertexIndex].x, 0f, 1f) * (1f / (float)m_atlasGridSubdivisions) * (float)m_width + (float)m_uvX * (1f / (float)m_atlasGridSubdivisions) - uOffset;
				float v = Mathf.Clamp(vertices[vertexIndex].y, 0f, 1f) * (1f / (float)m_atlasGridSubdivisions) * (float)m_height + (float)m_uvY * (1f / (float)m_atlasGridSubdivisions) - vOffset;
				uvs[vertexIndex] = new Vector2(u, v);
			}
			m_spriteMesh.uv = uvs;
		}

		public void SetUVs(Vector2[] newUVs)
		{
			m_spriteMesh.uv = newUVs;
		}

		public void CreatePlane(MeshFilter mf)
		{
			if (!m_meshCreated)
			{
				Mesh mesh = new Mesh();
				mesh.name = "PreviewMesh_1x1";
				Vector3[] vertices = new Vector3[QuadVertexCount];
				int[] triangles = new int[]
				{
					0,
					1,
					2,
					2,
					3,
					0
				};
				vertices[0] = new Vector3(-1f, -1f, 0f);
				vertices[1] = new Vector3(-1f, 1f, 0f);
				vertices[2] = new Vector3(1f, 1f, 0f);
				vertices[QuadVertexCount - 1] = new Vector3(1f, -1f, 0f);
				mesh.vertices = vertices;
				mesh.triangles = triangles;
				mf.sharedMesh = mesh;
				m_spriteMesh = mf.sharedMesh;
				mf.sharedMesh.RecalculateNormals();
				mf.sharedMesh.RecalculateBounds();
				m_meshCreated = true;
			}
		}

		private void OnDrawGizmos()
		{
			if (!Application.isPlaying)
			{
				MeshFilter meshFilter = transform.GetComponent<MeshFilter>();
				if (!meshFilter)
				{
					return;
				}
				CreatePlane(meshFilter);
				MapUVToTexture(m_uvX, m_uvY, m_width, m_height);
			}
		}

		[FormerlySerializedAs("m_UVx")]
		[SerializeField]
		private int m_uvX;

		[FormerlySerializedAs("m_UVy")]
		[SerializeField]
		private int m_uvY;

		[SerializeField]
		private int m_width = 1;

		[SerializeField]
		private int m_height = 1;

		[SerializeField]
		private int m_atlasGridSubdivisions = DefaultAtlasGridSubdivisions;

		[SerializeField]
		private int m_zOrder;

		[SerializeField]
		private bool m_meshCreated;

		protected Mesh m_spriteMesh;
	}
}
