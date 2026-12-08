using UnityEngine;
using RiseAndSwine.Core;
using UnityEngine.Serialization;

namespace RiseAndSwine.Presentation
{
	[RequireComponent(typeof(MeshFilter))]
	public class PointLightMask : MonoBehaviour
	{
		protected void Awake()
		{
			m_meshFilter = GetComponent<MeshFilter>();
			mesh = m_meshFilter.mesh;
		}

		public virtual void UpdateMesh()
		{
			radius = 1f;
			if (m_border != null)
			{
				m_borderMesh = m_border.GetComponent<MeshFilter>().mesh;
			}
			if (mesh.vertices.Length != m_vertexCount + 1 || radius != m_lastRadius)
			{
				mesh.Clear();
				m_vertices = new Vector3[m_vertexCount + 1];
				m_vertices[0] = Vector3.zero;
				m_triangles = new int[(m_vertexCount - 1) * 3 + 3];
				int num = 1;
				for (int i = 0; i < m_triangles.Length; i += 3)
				{
					m_triangles[i] = 0;
					m_triangles[i + 1] = num + 1;
					m_triangles[i + 2] = num;
					if (i >= (m_vertexCount - 1) * 3)
					{
						m_triangles[i] = 0;
						m_triangles[i + 1] = 1;
						m_triangles[i + 2] = num;
					}
					else
					{
						num++;
					}
				}
				for (int j = 0; j < m_vertexCount; j++)
				{
					float f = 6.28318548f / (float)m_vertexCount * (float)j;
					float x = m_vertices[0].x + radius * FloatMath.Cos(f);
					float y = m_vertices[0].y + radius * FloatMath.Sin(f);
					m_vertices[j + 1] = new Vector3(x, y);
				}
				m_uv = new Vector2[m_vertices.Length];
				for (int k = 0; k < m_uv.Length; k++)
				{
					m_uv[k] = new Vector2(m_vertices[k].x, m_vertices[k].y);
				}
				if (m_border != null)
				{
					m_borderVertices = new Vector3[m_vertexCount + 1];
					m_borderTriangles = new int[(m_vertexCount - 1) * 3 + 3];
					num = 1;
					for (int l = 0; l < m_borderTriangles.Length; l += 3)
					{
						m_borderTriangles[l] = 0;
						m_borderTriangles[l + 1] = num + 1;
						m_borderTriangles[l + 2] = num;
						if (l >= (m_vertexCount - 1) * 3)
						{
							m_borderTriangles[l] = 0;
							m_borderTriangles[l + 1] = 1;
							m_borderTriangles[l + 2] = num;
						}
						else
						{
							num++;
						}
					}
					for (int m = 0; m < m_borderVertices.Length; m++)
					{
						m_borderVertices[m] = m_vertices[m];
					}
					m_borderUV = new Vector2[m_borderVertices.Length];
					for (int n = 0; n < m_borderUV.Length; n++)
					{
						m_borderUV[n] = new Vector2(m_borderVertices[n].x, m_borderVertices[n].y);
					}
					m_borderMesh.vertices = m_borderVertices;
					m_borderMesh.uv = m_borderUV;
					m_borderMesh.triangles = m_borderTriangles;
					m_borderMesh.RecalculateNormals();
					m_borderMesh.RecalculateBounds();
				}
				mesh.vertices = m_vertices;
				mesh.uv = m_uv;
				mesh.triangles = m_triangles;
				mesh.RecalculateNormals();
				mesh.RecalculateBounds();
				m_lastRadius = radius;
			}
		}

		[FormerlySerializedAs("lightType")]
		public LightType m_lightType;

		[FormerlySerializedAs("lightSource")]
		public Transform m_lightSource;

		[FormerlySerializedAs("border")]
		public GameObject m_border;

		public float radius = 1f;

		[FormerlySerializedAs("vertexCount")]
		public int m_vertexCount = 100;

		[FormerlySerializedAs("borderWidth")]
		public float m_borderWidth = 0.3f;

		[FormerlySerializedAs("meshFilter")]
		[HideInInspector]
		public MeshFilter m_meshFilter;

		[FormerlySerializedAs("colliderSize")]
		[HideInInspector]
		public float m_colliderSize;

		protected float m_lastRadius;

		protected Mesh mesh;

		protected Mesh m_borderMesh;

		protected Vector3[] m_vertices;

		protected Vector2[] m_uv;

		protected int[] m_triangles;

		protected Vector3[] m_borderVertices;

		protected Vector2[] m_borderUV;

		protected int[] m_borderTriangles;

		public enum LightType
		{
			PointLight,
			BeamLight
		}
	}
}
