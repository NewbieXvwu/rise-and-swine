using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Ui
{
	[RequireComponent(typeof(MeshRenderer))]
	[RequireComponent(typeof(MeshFilter))]
	public class UnmanagedSprite : MonoBehaviour
	{
		// Sprite pixels map to world units as on the original 768 pixel high
		// screen, where the camera's orthographic size is 10 (a view 20 units
		// high).
		public const float DefaultCameraSize = 10f;

		public const float DefaultCameraHeight = 20f;

		public const float DefaultScreenHeight = 768f;

		// Width of a sprite atlas in pixels; borders are given in its pixels.
		public const float DefaultAtlasSize = 1024f;

		// The UVs are inset by half a texel of a 1024 pixel atlas so that
		// neighbouring sprites do not bleed in.
		private const float HalfTexelInset = 0.00048828125f;

		// An atlas is divided into a 16 by 16 grid by default, and a sprite
		// covers the whole grid unless the prefab sets its size.
		private const int DefaultAtlasGridSubdivisions = 16;

		public Renderer Renderer
		{
			get
			{
				if (m_cachedRenderer == null)
				{
					m_cachedRenderer = GetComponent<Renderer>();
				}
				return m_cachedRenderer;
			}
		}

		public Vector2 Size
		{
			get
			{
				return new Vector2(transform.localScale.x * (float)m_spriteWidth / DefaultScreenHeight * DefaultCameraHeight, transform.localScale.y * (float)m_spriteHeight / DefaultScreenHeight * DefaultCameraHeight);
			}
		}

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
			if (!meshFilter.sharedMesh)
			{
				CreatePlane(meshFilter, m_spriteWidth, m_spriteHeight);
				MapUVToTexture(m_uvX, m_uvY, m_width, m_height);
			}
			m_meshFilter = meshFilter;
		}

		public void RebuildMesh()
		{
			MeshFilter meshFilter = GetComponent(typeof(MeshFilter)) as MeshFilter;
			CreatePlane(meshFilter, m_spriteWidth, m_spriteHeight);
			MapUVToTexture(m_uvX, m_uvY, m_width, m_height);
			if (m_updateCollider)
			{
				UpdateCollider();
			}
		}

		public void ResetSize()
		{
			Texture mainTexture = GetComponent<Renderer>().sharedMaterial.mainTexture;
			float artScale = ArtScale.For(mainTexture);
			m_textureWidth = m_width * Mathf.RoundToInt(mainTexture.width / artScale) / m_atlasGridSubdivisions;
			m_textureHeight = m_height * Mathf.RoundToInt(mainTexture.height / artScale) / m_atlasGridSubdivisions;
			m_spriteWidth = (int)(m_scale * (float)(m_textureWidth - 2 * m_border));
			m_spriteHeight = (int)(m_scale * (float)(m_textureHeight - 2 * m_border));
			RebuildMesh();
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
			Vector2[] uvs = CalculateUVs(m_uvX, m_uvY, m_width, m_height);
			m_uvRect = new Rect(uvs[0].x, uvs[0].y, uvs[2].x - uvs[0].x, uvs[2].y - uvs[0].y);
			m_spriteMesh.uv = uvs;
		}

		public Vector2[] CalculateUVs(int UVx, int UVy, int width, int height)
		{
			float cellSize = 1f / (float)m_atlasGridSubdivisions;
			float texelInset = HalfTexelInset;
			float borderInset = (float)m_border / DefaultAtlasSize;
			float uMin = (float)UVx * cellSize + texelInset + borderInset;
			float vMin = (float)UVy * cellSize + texelInset + borderInset;
			float uMax = uMin + cellSize * (float)width - 2f * texelInset - 2f * borderInset;
			float vMax = vMin + cellSize * (float)height - 2f * texelInset - 2f * borderInset;
			return new Vector2[]
			{
				new Vector2(uMin, vMin),
				new Vector2(uMin, vMax),
				new Vector2(uMax, vMax),
				new Vector2(uMax, vMin)
			};
		}

		public void ChangeUVs(Vector2[] uv)
		{
			m_meshFilter.mesh.uv = uv;
		}

		public void Instantiate()
		{
		}

		public void CreatePlane(MeshFilter mf, int width, int height)
		{
			float halfWidth = (float)width * DefaultCameraSize / DefaultScreenHeight;
			float halfHeight = (float)height * DefaultCameraSize / DefaultScreenHeight;
			mf.sharedMesh = new Mesh
			{
				name = string.Concat(new object[]
				{
					"GeneratedMesh_",
					width,
					"x",
					height
				}),
				vertices = new Vector3[]
				{
					new Vector3(-halfWidth, -halfHeight, 0f),
					new Vector3(-halfWidth, halfHeight, 0f),
					new Vector3(halfWidth, halfHeight, 0f),
					new Vector3(halfWidth, -halfHeight, 0f)
				},
				triangles = new int[]
				{
					0,
					1,
					2,
					2,
					3,
					0
				}
			};
			m_spriteMesh = mf.sharedMesh;
			mf.sharedMesh.RecalculateNormals();
			mf.sharedMesh.RecalculateBounds();
		}

		private void UpdateCollider()
		{
			BoxCollider boxCollider = GetComponent<BoxCollider>();
			if (boxCollider)
			{
				float colliderDepth = boxCollider.size.z;
				boxCollider.center = SpriteMesh.bounds.center;
				Vector3 colliderSize = 2f * SpriteMesh.bounds.extents;
				colliderSize.z = colliderDepth;
				boxCollider.size = colliderSize;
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
				Material material = GetComponent<Renderer>().sharedMaterial;
				if (material && material.mainTexture)
				{
					Texture mainTexture = material.mainTexture;
					float artScale = ArtScale.For(mainTexture);
					m_textureWidth = m_width * Mathf.RoundToInt(mainTexture.width / artScale) / m_atlasGridSubdivisions;
					m_textureHeight = m_height * Mathf.RoundToInt(mainTexture.height / artScale) / m_atlasGridSubdivisions;
					if (m_spriteWidth == 0)
					{
						m_spriteWidth = (int)(m_scale * (float)m_textureWidth);
					}
					if (m_spriteHeight == 0)
					{
						m_spriteHeight = (int)(m_scale * (float)m_textureHeight);
					}
					if (!meshFilter.sharedMesh)
					{
						CreatePlane(meshFilter, m_spriteWidth, m_spriteHeight);
						MapUVToTexture(m_uvX, m_uvY, m_width, m_height);
					}
				}
			}
		}

		private Renderer m_cachedRenderer;

		[HideInInspector]
		[SerializeField]
		private int m_textureWidth;

		[HideInInspector]
		[SerializeField]
		private int m_textureHeight;

		[SerializeField]
		private float m_scale = 1f;

		[SerializeField]
		private int m_spriteWidth;

		[SerializeField]
		private int m_spriteHeight;

		[FormerlySerializedAs("m_UVx")]
		[SerializeField]
		private int m_uvX;

		[FormerlySerializedAs("m_UVy")]
		[SerializeField]
		private int m_uvY;

		[SerializeField]
		private int m_width = DefaultAtlasGridSubdivisions;

		[SerializeField]
		private int m_height = DefaultAtlasGridSubdivisions;

		[SerializeField]
		private int m_atlasGridSubdivisions = DefaultAtlasGridSubdivisions;

		[SerializeField]
		private int m_border;

		[SerializeField]
		private bool m_updateCollider;

		[HideInInspector]
		[SerializeField]
		private Rect m_uvRect;

		protected Mesh m_spriteMesh;

		protected MeshFilter m_meshFilter;
	}
}
