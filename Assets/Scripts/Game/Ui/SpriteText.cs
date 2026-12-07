using System.Linq;
using RiseAndSwine.Core;
using UnityEngine;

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
				return text;
			}
			set
			{
				if (value != text)
				{
					text = value;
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
			int characterCount = text.Length;
			float maxHeight = 0f;
			float totalWidth = 0f;
			float letterSpacing = letterInterval * 0.026041666f;
			for (int i = 0; i < characterCount; i++)
			{
				char character = text[i];
				SpriteFont.SpriteSymbol symbol = m_font.GetSymbol(character);
				SpriteData spriteData = symbol.spriteData;
				float symbolWidth = symbol.spriteScaleX * (float)spriteData.width * 0.026041666f;
				float symbolHeight = symbol.spriteScaleY * (float)spriteData.height * 0.026041666f;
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
			int characterCount = text.Length;
			Vector2 textSize = GetSize();
			Vector3[] vertices = new Vector3[4 * characterCount];
			Vector2[] uvs = new Vector2[4 * characterCount];
			int[] triangles = new int[6 * characterCount];
			float cursorX = 0f;
			float cursorY = 0f;
			int vertexIndex = 0;
			int triangleIndex = 0;
			float horizontalOffset = (hAlign != SpriteText.HorizontalAlignment.Center) ? ((hAlign != SpriteText.HorizontalAlignment.Right) ? 0f : (-textSize.x)) : (-textSize.x / 2f);
			float verticalOffset = (vAlign != SpriteText.VerticalAlignment.Center) ? ((vAlign != SpriteText.VerticalAlignment.Top) ? 0f : (-textSize.y)) : (-textSize.y / 2f);
			float letterSpacing = letterInterval * 0.026041666f;
			for (int i = 0; i < characterCount; i++)
			{
				char character = text[i];
				SpriteFont.SpriteSymbol symbol = m_font.GetSymbol(character);
				SpriteData spriteData = symbol.spriteData;
				float symbolWidth = symbol.spriteScaleX * (float)spriteData.width * 0.026041666f;
				float symbolHeight = symbol.spriteScaleY * (float)spriteData.height * 0.026041666f;
				float letterOffsetY = verticalOffset + ((letterVAlign != SpriteText.VerticalAlignment.Center) ? ((letterVAlign != SpriteText.VerticalAlignment.Top) ? 0f : (textSize.y - symbolHeight)) : ((textSize.y - symbolHeight) / 2f));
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
				if (spriteData.opaqueBorderPixels > 0)
				{
					borderInsetX = (float)spriteData.opaqueBorderPixels * spriteData.uv.width / (float)spriteData.width;
					borderInsetY = (float)spriteData.opaqueBorderPixels * spriteData.uv.height / (float)spriteData.height;
				}
				uvs[vertexIndex] = new Vector2(spriteData.uv.x + borderInsetX, spriteData.uv.y + borderInsetY);
				uvs[vertexIndex + 1] = new Vector2(spriteData.uv.x + borderInsetX, spriteData.uv.y + spriteData.uv.height - 1f * borderInsetY);
				uvs[vertexIndex + 2] = new Vector2(spriteData.uv.x + spriteData.uv.width - 1f * borderInsetX, spriteData.uv.y + spriteData.uv.height - 1f * borderInsetY);
				uvs[vertexIndex + 3] = new Vector2(spriteData.uv.x + spriteData.uv.width - 1f * borderInsetX, spriteData.uv.y + borderInsetY);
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

		public SpriteFont m_font;

		[SerializeField]
		private string text;

		public VerticalAlignment vAlign;

		public HorizontalAlignment hAlign;

		public VerticalAlignment letterVAlign;

		public float letterInterval;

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
