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
		public string Text
		{
			get
			{
				return m_text;
			}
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
			float letterSpacing = m_letterInterval * 0.026041666f;
			for (int i = 0; i < characterCount; i++)
			{
				char character = m_text[i];
				SpriteFont.SpriteSymbol symbol = m_font.GetSymbol(character);
				SpriteData spriteData = symbol.SpriteData;
				float symbolWidth = symbol.SpriteScaleX * (float)spriteData.Width * 0.026041666f;
				float symbolHeight = symbol.SpriteScaleY * (float)spriteData.Height * 0.026041666f;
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
			Vector3[] vertices = new Vector3[4 * characterCount];
			Vector2[] uvs = new Vector2[4 * characterCount];
			int[] triangles = new int[6 * characterCount];
			float cursorX = 0f;
			float cursorY = 0f;
			int vertexIndex = 0;
			int triangleIndex = 0;
			float horizontalOffset = (m_horizontalAlignment != SpriteText.HorizontalAlignment.Center) ? ((m_horizontalAlignment != SpriteText.HorizontalAlignment.Right) ? 0f : (-textSize.x)) : (-textSize.x / 2f);
			float verticalOffset = (m_verticalAlignment != SpriteText.VerticalAlignment.Center) ? ((m_verticalAlignment != SpriteText.VerticalAlignment.Top) ? 0f : (-textSize.y)) : (-textSize.y / 2f);
			float letterSpacing = m_letterInterval * 0.026041666f;
			for (int i = 0; i < characterCount; i++)
			{
				char character = m_text[i];
				SpriteFont.SpriteSymbol symbol = m_font.GetSymbol(character);
				SpriteData spriteData = symbol.SpriteData;
				float symbolWidth = symbol.SpriteScaleX * (float)spriteData.Width * 0.026041666f;
				float symbolHeight = symbol.SpriteScaleY * (float)spriteData.Height * 0.026041666f;
				float letterOffsetY = verticalOffset + ((m_letterVerticalAlignment != SpriteText.VerticalAlignment.Center) ? ((m_letterVerticalAlignment != SpriteText.VerticalAlignment.Top) ? 0f : (textSize.y - symbolHeight)) : ((textSize.y - symbolHeight) / 2f));
				vertices[vertexIndex] = new Vector3(cursorX + horizontalOffset, cursorY + letterOffsetY, 0f);
				vertices[vertexIndex + 1] = new Vector3(cursorX + horizontalOffset, cursorY + letterOffsetY + symbolHeight, 0f);
				vertices[vertexIndex + 2] = new Vector3(cursorX + horizontalOffset + symbolWidth, cursorY + letterOffsetY + symbolHeight, 0f);
				vertices[vertexIndex + 3] = new Vector3(cursorX + horizontalOffset + symbolWidth, cursorY + letterOffsetY, 0f);
				triangles[triangleIndex] = vertexIndex;
				triangles[triangleIndex + 1] = vertexIndex + 1;
				triangles[triangleIndex + 2] = vertexIndex + 2;
				triangles[triangleIndex + 3] = vertexIndex + 2;
				triangles[triangleIndex + 4] = vertexIndex + 3;
				triangles[triangleIndex + 5] = vertexIndex;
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
				uvs[vertexIndex + 3] = new Vector2(spriteData.UV.x + spriteData.UV.width - 1f * borderInsetX, spriteData.UV.y + borderInsetY);
				vertexIndex += 4;
				triangleIndex += 6;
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

		private const float CameraScale = 0.026041666f;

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
