using System.Linq;
using RiseAndSwine.Core;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Ui
{
	[RequireComponent(typeof(MeshRenderer))]
	[RequireComponent(typeof(MeshFilter))]
	public class SpriteText : MonoBehaviour
	{
		// Sprites are authored against a 768-pixel camera, so one sprite pixel
		// is this many world units.
		private const float CameraScale = 0.026041666f;

		// A glyph is a quad: four vertices, six triangle indices and four UVs.
		private const int VerticesPerGlyph = 4;
		private const int TrianglesPerGlyph = 6;
		private const int LastVertex = 3;
		private const int SecondTriangleFirstIndex = 3;
		private const int SecondTriangleSecondIndex = 4;
		private const int SecondTriangleLastIndex = 5;

		public string Text
		{
			get => m_text;
			set
			{
				if (value != m_text)
				{
					m_text = value;
					BuildMesh();
				}
			}
		}

		private void Awake()
		{
			m_font.Initialize(Singleton<RuntimeSpriteDatabase>.Instance);
			GetComponent<Renderer>().sharedMaterial = m_font.GetComponent<Renderer>().sharedMaterial;
			BuildMesh();
		}

		private Vector2 GetSize()
		{
			int characterCount = m_text.Length;
			float maxHeight = 0f;
			float totalWidth = 0f;
			float letterSpacing = m_letterInterval * CameraScale;
			for (int i = 0; i < characterCount; i++)
			{
				char character = m_text[i];
				SpriteFont.SpriteSymbol symbol = m_font.GetSymbol(character);
				SpriteData spriteData = symbol.SpriteData;
				float symbolWidth = symbol.SpriteScaleX * (float)spriteData.Width * CameraScale;
				float symbolHeight = symbol.SpriteScaleY * (float)spriteData.Height * CameraScale;
				totalWidth += symbolWidth + letterSpacing;
				if (symbolHeight > maxHeight)
				{
					maxHeight = symbolHeight;
				}
			}
			return new Vector2(totalWidth, maxHeight);
		}

		public void BuildMesh()
		{
			int characterCount = m_text.Length;
			Vector2 textSize = GetSize();
			Vector3[] vertices = new Vector3[VerticesPerGlyph * characterCount];
			Vector2[] uvs = new Vector2[VerticesPerGlyph * characterCount];
			int[] triangles = new int[TrianglesPerGlyph * characterCount];
			float cursorX = 0f;
			float cursorY = 0f;
			int vertexIndex = 0;
			int triangleIndex = 0;
			float horizontalOffset = (m_horizontalAlignment != HorizontalAlignment.Center) ? ((m_horizontalAlignment != HorizontalAlignment.Right) ? 0f : (-textSize.x)) : (-textSize.x / 2f);
			float verticalOffset = (m_verticalAlignment != VerticalAlignment.Center) ? ((m_verticalAlignment != VerticalAlignment.Top) ? 0f : (-textSize.y)) : (-textSize.y / 2f);
			float letterSpacing = m_letterInterval * CameraScale;
			for (int i = 0; i < characterCount; i++)
			{
				char character = m_text[i];
				SpriteFont.SpriteSymbol symbol = m_font.GetSymbol(character);
				SpriteData spriteData = symbol.SpriteData;
				float symbolWidth = symbol.SpriteScaleX * (float)spriteData.Width * CameraScale;
				float symbolHeight = symbol.SpriteScaleY * (float)spriteData.Height * CameraScale;
				float letterOffsetY = verticalOffset + ((m_letterVerticalAlignment != VerticalAlignment.Center) ? ((m_letterVerticalAlignment != VerticalAlignment.Top) ? 0f : (textSize.y - symbolHeight)) : ((textSize.y - symbolHeight) / 2f));
				vertices[vertexIndex] = new Vector3(cursorX + horizontalOffset, cursorY + letterOffsetY, 0f);
				vertices[vertexIndex + 1] = new Vector3(cursorX + horizontalOffset, cursorY + letterOffsetY + symbolHeight, 0f);
				vertices[vertexIndex + 2] = new Vector3(cursorX + horizontalOffset + symbolWidth, cursorY + letterOffsetY + symbolHeight, 0f);
				vertices[vertexIndex + LastVertex] = new Vector3(cursorX + horizontalOffset + symbolWidth, cursorY + letterOffsetY, 0f);
				triangles[triangleIndex] = vertexIndex;
				triangles[triangleIndex + 1] = vertexIndex + 1;
				triangles[triangleIndex + 2] = vertexIndex + 2;
				triangles[triangleIndex + SecondTriangleFirstIndex] = vertexIndex + 2;
				triangles[triangleIndex + SecondTriangleSecondIndex] = vertexIndex + LastVertex;
				triangles[triangleIndex + SecondTriangleLastIndex] = vertexIndex;
				float borderInsetX = 0f;
				float borderInsetY = 0f;
				if (spriteData.OpaqueBorderPixels > 0)
				{
					borderInsetX = (float)spriteData.OpaqueBorderPixels * spriteData.UV.width / (float)spriteData.Width;
					borderInsetY = (float)spriteData.OpaqueBorderPixels * spriteData.UV.height / (float)spriteData.Height;
				}
				uvs[vertexIndex] = new Vector2(spriteData.UV.x + borderInsetX, spriteData.UV.y + borderInsetY);
				uvs[vertexIndex + 1] = new Vector2(spriteData.UV.x + borderInsetX, spriteData.UV.y + spriteData.UV.height - 1f * borderInsetY);
				uvs[vertexIndex + 2] = new Vector2(spriteData.UV.x + spriteData.UV.width - 1f * borderInsetX, spriteData.UV.y + spriteData.UV.height - 1f * borderInsetY);
				uvs[vertexIndex + LastVertex] = new Vector2(spriteData.UV.x + spriteData.UV.width - 1f * borderInsetX, spriteData.UV.y + borderInsetY);
				vertexIndex += VerticesPerGlyph;
				triangleIndex += TrianglesPerGlyph;
				cursorX += symbolWidth + letterSpacing;
			}
			MeshFilter meshFilter = GetComponent(typeof(MeshFilter)) as MeshFilter;
			if (meshFilter.sharedMesh != null && meshFilter.sharedMesh.vertices.SequenceEqual(vertices) && meshFilter.sharedMesh.triangles.SequenceEqual(triangles) && meshFilter.sharedMesh.uv.SequenceEqual(uvs))
			{
				return;
			}
			meshFilter.sharedMesh = new Mesh
			{
				vertices = vertices,
				triangles = triangles,
				uv = uvs
			};
			meshFilter.sharedMesh.RecalculateNormals();
			meshFilter.sharedMesh.RecalculateBounds();
		}

		private void OnDrawGizmos()
		{
			RefreshEditorView();
		}

		public void RefreshEditorView()
		{
			if (!Application.isPlaying)
			{
				if (m_spriteDatabase == null)
				{
					m_spriteDatabase = ((GameObject)Resources.Load("GUISystem/SpriteDatabase", typeof(GameObject))).GetComponent<RuntimeSpriteDatabase>();
				}
				m_font.Initialize(m_spriteDatabase);
				GetComponent<Renderer>().sharedMaterial = m_font.GetComponent<Renderer>().sharedMaterial;
				BuildMesh();
			}
		}

		[SerializeField]
		private SpriteFont m_font;

		[FormerlySerializedAs("text")]
		[SerializeField]
		private string m_text;

		[FormerlySerializedAs("vAlign")]
		[SerializeField]
		private VerticalAlignment m_verticalAlignment;

		[FormerlySerializedAs("hAlign")]
		[SerializeField]
		private HorizontalAlignment m_horizontalAlignment;

		[FormerlySerializedAs("letterVAlign")]
		[SerializeField]
		private VerticalAlignment m_letterVerticalAlignment;

		[FormerlySerializedAs("letterInterval")]
		[SerializeField]
		private float m_letterInterval;

		private RuntimeSpriteDatabase m_spriteDatabase;

		public enum VerticalAlignment
		{
			Bottom,
			Center,
			Top
		}

		public enum HorizontalAlignment
		{
			Left,
			Center,
			Right
		}
	}
}
