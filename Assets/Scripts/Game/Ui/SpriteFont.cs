using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Ui
{
	[RequireComponent(typeof(SpriteReference))]
	public class SpriteFont : MonoBehaviour
	{
		public SpriteSymbol GetSymbol(char c)
		{
			return m_charToSpriteSymbol[c];
		}

		public void Initialize(RuntimeSpriteDatabase db)
		{
			m_charToSpriteSymbol.Clear();
			int count = m_symbols.Count;
			for (int i = 0; i < count; i++)
			{
				if (m_symbols[i].SpriteId != string.Empty)
				{
					SpriteData spriteData = db.Find(m_symbols[i].SpriteId);
					m_symbols[i].SpriteData = spriteData;
					if (spriteData == null)
					{
					}
					m_charToSpriteSymbol.Add(m_symbols[i].Symbol[0], m_symbols[i]);
					Rect uv = spriteData.uv;
					Vector2[] array = new Vector2[4];
					array[0].x = uv.x;
					array[0].y = uv.y;
					array[1].x = uv.x;
					array[1].y = uv.y + uv.height;
					array[2].x = uv.x + uv.width;
					array[2].y = uv.y + uv.height;
					array[3].x = uv.x + uv.width;
					array[3].y = uv.y;
					m_symbols[i].UV = array;
				}
			}
		}

		private Dictionary<char, SpriteSymbol> m_charToSpriteSymbol = new Dictionary<char, SpriteSymbol>();

		[SerializeField]
		private List<SpriteSymbol> m_symbols = new List<SpriteSymbol>();

		[Serializable]
		public class SpriteSymbol
		{
			[FormerlySerializedAs("symbol")]
			public string Symbol = string.Empty;

			[FormerlySerializedAs("spriteId")]
			public string SpriteId = string.Empty;

			[FormerlySerializedAs("spriteScaleX")]
			public float SpriteScaleX = 1f;

			[FormerlySerializedAs("spriteScaleY")]
			public float SpriteScaleY = 1f;

			[NonSerialized]
			public Vector2[] UV;

			[HideInInspector]
			[NonSerialized]
			public SpriteData SpriteData;
		}
	}
}
