using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	[RequireComponent(typeof(MeshRenderer))]
	[RequireComponent(typeof(MeshFilter))]
	[ExecuteInEditMode]
	public class Sprite : MonoBehaviour, SpriteMeshGenerator
	{
		// Sprites are authored against a 768-pixel-tall camera and drawn at 20
		// world units, so one patch is half that at 10.
		private const float ReferenceCameraHeight = 768f;
		private const float WorldUnitsPerSprite = 20f;
		private const float HalfWorldUnitsPerSprite = 10f;

		// Offsetting the quad by a pivot scales it by -2 half-units per pixel.
		private const float PivotCenterScale = -2f;

		// A quad is four vertices; the last one closes it.
		private const int VerticesPerQuad = 4;
		private const int LastVertex = 3;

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

		// Setting it only names another sprite; RebuildMesh shows it.
		public string Id
		{
			get => m_id;
			set
			{
				m_id = value;
			}
		}

		// The scale the sprite's size in the atlas is drawn at; RebuildMesh shows a change.
		public float ScaleX
		{
			get => m_scaleX;
			set => m_scaleX = value;
		}

		public float ScaleY
		{
			get => m_scaleY;
			set => m_scaleY = value;
		}

		public Vector2 Size => new Vector2(transform.localScale.x * (float)m_spriteWidth / ReferenceCameraHeight * WorldUnitsPerSprite, transform.localScale.y * (float)m_spriteHeight / ReferenceCameraHeight * WorldUnitsPerSprite);

		public Mesh SpriteMesh => GetComponent<MeshFilter>().sharedMesh;

		public void GetPreviewImage(out float aspectRatio, out Rect uvRect)
		{
			if (GetComponent<MeshFilter>().sharedMesh != null)
			{
				aspectRatio = (float)m_spriteWidth / (float)m_spriteHeight;
				uvRect = m_uvRect;
			}
			else
			{
				RuntimeSpriteDatabase database = Resources.Load<GameObject>("GUISystem/SpriteDatabase").GetComponent<RuntimeSpriteDatabase>();
				SpriteData spriteData = database.Find(m_id);
				if (spriteData != null)
				{
					if ((float)spriteData.Height > 0f)
					{
						aspectRatio = (float)spriteData.Width / (float)spriteData.Height;
					}
					else
					{
						aspectRatio = 1f;
					}
					uvRect = spriteData.UV;
				}
				else
				{
					aspectRatio = 1f;
					uvRect = new Rect(0f, 0f, 1f, 1f);
				}
			}
		}

		protected virtual bool RenderingEnabled()
		{
			return true;
		}

		private void Awake()
		{
			if (!Application.isPlaying)
			{
				return;
			}
			RuntimeSpriteDatabase database = Singleton<RuntimeSpriteDatabase>.Instance;
			SpriteData spriteData = database.Find(m_id);
			SelectSprite(spriteData, false);
		}

		private void OnDestroy()
		{
		}

		public void RebuildMesh()
		{
			MeshFilter meshFilter = GetComponent<MeshFilter>();
			if (meshFilter.sharedMesh != null)
			{
				DestroyImmediate(meshFilter.sharedMesh);
			}
			meshFilter.sharedMesh = null;
			RuntimeSpriteDatabase database = Resources.Load<GameObject>("GUISystem/SpriteDatabase").GetComponent<RuntimeSpriteDatabase>();
			SpriteData spriteData = database.Find(m_id);
			SelectSprite(spriteData, false);
		}

		public void SelectSprite(SpriteData data, bool forceResetMesh = false)
		{
			m_id = data.Id;
			MeshFilter meshFilter = GetComponent(typeof(MeshFilter)) as MeshFilter;
			int spriteWidth = (int)(m_scaleX * (float)data.Width);
			int spriteHeight = (int)(m_scaleY * (float)data.Height);
			int selectionCenterX = data.SelectionX + data.SelectionWidth / 2;
			int selectionCenterY = data.SelectionY + data.SelectionHeight / 2;
			int uvCenterX = data.UVx + data.Width / 2;
			int uvCenterY = data.UVy + data.Height / 2;
			int centerOffsetX = selectionCenterX - uvCenterX;
			int centerOffsetY = selectionCenterY - uvCenterY;
			int pivotX = (int)(m_scaleX * (float)(centerOffsetX + data.PivotX + m_pivotX));
			int pivotY = (int)(m_scaleY * (float)(centerOffsetY + data.PivotY + m_pivotY));
			if (meshFilter.sharedMesh == null || forceResetMesh || spriteWidth != m_spriteWidth || spriteHeight != m_spriteHeight || pivotX != m_spritePivotX || pivotY != m_spritePivotY)
			{
				m_spritePivotX = pivotX;
				m_spritePivotY = pivotY;
				m_spriteWidth = spriteWidth;
				m_spriteHeight = spriteHeight;
				CreateMesh(meshFilter, m_spriteWidth, m_spriteHeight, m_spritePivotX, m_spritePivotY);
				ResetUVs(data, meshFilter.sharedMesh);
				if (m_updateCollider)
				{
					UpdateCollider();
				}
			}
			else if (m_uvRect != data.UV)
			{
				ResetUVs(data, meshFilter.sharedMesh);
			}
		}

		private void ResetUVs(SpriteData data, Mesh mesh)
		{
			m_uvRect = data.UV;
			float borderInsetX = 0f;
			float borderInsetY = 0f;
			if (data.OpaqueBorderPixels > 0)
			{
				borderInsetX = (float)data.OpaqueBorderPixels * data.UV.width / (float)data.Width;
				borderInsetY = (float)data.OpaqueBorderPixels * data.UV.height / (float)data.Height;
			}
			Vector2[] uvs = new Vector2[VerticesPerQuad];
			uvs[0].x = data.UV.x + borderInsetX;
			uvs[0].y = data.UV.y + borderInsetY;
			uvs[1].x = data.UV.x + borderInsetX;
			uvs[1].y = data.UV.y + data.UV.height - 1f * borderInsetY;
			uvs[2].x = data.UV.x + data.UV.width - 1f * borderInsetX;
			uvs[2].y = data.UV.y + data.UV.height - 1f * borderInsetY;
			uvs[LastVertex].x = data.UV.x + data.UV.width - 1f * borderInsetX;
			uvs[LastVertex].y = data.UV.y + borderInsetY;
			m_uvRect = data.UV;
			if (RenderingEnabled())
			{
				mesh.uv = uvs;
			}
		}

		public void CreateMesh(MeshFilter mf, int width, int height, int pivotX, int pivotY)
		{
			if (!RenderingEnabled())
			{
				return;
			}
			float halfWidth = (float)width * HalfWorldUnitsPerSprite / ReferenceCameraHeight;
			float halfHeight = (float)height * HalfWorldUnitsPerSprite / ReferenceCameraHeight;
			float centerX = PivotCenterScale * (float)pivotX * HalfWorldUnitsPerSprite / ReferenceCameraHeight;
			float centerY = PivotCenterScale * (float)pivotY * HalfWorldUnitsPerSprite / ReferenceCameraHeight;
			Mesh mesh = new Mesh();
			mesh.name = string.Concat(new object[]
			{
				"GeneratedMesh_",
				width,
				"x",
				height
			});
			if (!Application.isPlaying)
			{
				mesh.hideFlags = HideFlags.DontSave;
			}
			mesh.vertices = new Vector3[]
			{
				new Vector3(centerX - halfWidth, centerY - halfHeight, 0f),
				new Vector3(centerX - halfWidth, centerY + halfHeight, 0f),
				new Vector3(centerX + halfWidth, centerY + halfHeight, 0f),
				new Vector3(centerX + halfWidth, centerY - halfHeight, 0f)
			};
			mesh.triangles = new int[]
			{
				0,
				1,
				2,
				2,
				3,
				0
			};
			mf.sharedMesh = mesh;
			mf.sharedMesh.RecalculateNormals();
			mf.sharedMesh.RecalculateBounds();
		}

		private void UpdateCollider()
		{
			BoxCollider boxCollider = GetComponent<BoxCollider>();
			if (boxCollider)
			{
				float originalDepth = boxCollider.size.z;
				boxCollider.center = SpriteMesh.bounds.center;
				Vector3 colliderSize = 2f * SpriteMesh.bounds.extents;
				colliderSize.z = originalDepth;
				boxCollider.size = colliderSize;
			}
		}

		private void OnDrawGizmos()
		{
			RefreshEditorView();
		}

		public void RefreshEditorView()
		{
			if (!Application.isPlaying)
			{
				MeshFilter meshFilter = transform.GetComponent<MeshFilter>();
				if (!meshFilter)
				{
					return;
				}
				if (GetComponent<Renderer>().sharedMaterial && GetComponent<Renderer>().sharedMaterial.mainTexture)
				{
					if (m_spriteDatabase == null)
					{
						m_spriteDatabase = Resources.Load<GameObject>("GUISystem/SpriteDatabase").GetComponent<RuntimeSpriteDatabase>();
					}
					SpriteData spriteData = m_spriteDatabase.Find(m_id);
					if (spriteData != null)
					{
						SelectSprite(spriteData, false);
					}
				}
			}
		}

		private Renderer m_cachedRenderer;

		[SerializeField]
		private string m_id = string.Empty;

		[SerializeField]
		private float m_scaleX = 1f;

		[SerializeField]
		private float m_scaleY = 1f;

		[SerializeField]
		private int m_pivotX;

		[SerializeField]
		private int m_pivotY;

		[SerializeField]
		private bool m_updateCollider = true;

		public const float DefaultCameraSize = 10f;

		public const float DefaultCameraHeight = 20f;

		public const float DefaultScreenHeight = 768f;

		public const float DefaultAtlasSize = 1024f;

		private int m_spriteWidth;

		private int m_spriteHeight;

		private int m_spritePivotX;

		private int m_spritePivotY;

		private Rect m_uvRect;

		private RuntimeSpriteDatabase m_spriteDatabase;
	}
}
