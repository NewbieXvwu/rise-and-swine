using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using RiseAndSwine.Core;
using UnityEngine;

namespace RiseAndSwine.Ui
{
	public class RuntimeSpriteDatabase : Singleton<RuntimeSpriteDatabase>
	{
		// A sprite row is id, name, material, then these eleven values, which
		// mirror SpriteData's constructor.
		private const int SelectionXField = 3;
		private const int SelectionYField = 4;
		private const int SelectionWidthField = 5;
		private const int SelectionHeightField = 6;
		private const int PivotXField = 7;
		private const int PivotYField = 8;
		private const int UVxField = 9;
		private const int UVyField = 10;
		private const int WidthField = 11;
		private const int HeightField = 12;
		private const int SubdivisionsField = 13;
		// A row has fourteen fields, or fifteen with the opaque border.
		private const int SpriteFieldCount = 14;
		private const int SpriteFieldCountWithOpaqueBorder = 15;
		private const int OpaqueBorderPixelsField = 14;
		// A mapping row is id, u, v, width and height.
		private const int MappingFieldCount = 5;
		private const int MappingWidthField = 3;
		private const int MappingHeightField = 4;

		private void Awake()
		{
			DontDestroyOnLoad(this);
			Singleton<RuntimeSpriteDatabase>.instance = this;
		}

		public void SetData(List<SpriteData> data)
		{
			if (m_data != null)
			{
				m_data.Clear();
			}
			else
			{
				m_data = new Dictionary<string, SpriteData>();
			}
			foreach (SpriteData spriteData in data)
			{
				m_data[spriteData.Id] = spriteData;
			}
		}

		public SpriteData Find(string id)
		{
			if (m_data == null)
			{
				Load();
			}
			SpriteData sprite;
			if (!m_data.TryGetValue(id, out sprite))
			{
				Debug.LogError("RuntimeSpriteDatabase: no sprite '" + id + "'");
				return null;
			}
			return sprite;
		}

		private void Load()
		{
			List<SpriteData> sprites = new List<SpriteData>();
			Load(sprites);
			SetData(sprites);
		}

		public void Load(List<SpriteData> data)
		{
			data.Clear();
			TextAsset textAsset = (TextAsset)Resources.Load("GUISystem/Sprites", typeof(TextAsset));
			using (MemoryStream memoryStream = new MemoryStream(textAsset.bytes, false))
			{
				using (StreamReader streamReader = new StreamReader(memoryStream, Encoding.UTF8))
				{
					string spriteText = streamReader.ReadToEnd();
					char[] lineSeparator = new char[]
					{
						'\n'
					};
					string[] spriteLines = spriteText.Split(lineSeparator);
					foreach (string line in spriteLines)
					{
						char[] tabSeparator = new char[]
						{
							'\t'
						};
						string[] fields = line.Split(tabSeparator, StringSplitOptions.RemoveEmptyEntries);
						if (fields.Length == SpriteFieldCount)
						{
							string spriteName = fields[1].Substring(1, fields[1].Length - 2);
							string spriteMaterialId = fields[2];
							SpriteData sprite = new SpriteData(fields[0], spriteName, spriteMaterialId, null, int.Parse(fields[SelectionXField]), int.Parse(fields[SelectionYField]), int.Parse(fields[SelectionWidthField]), int.Parse(fields[SelectionHeightField]), int.Parse(fields[PivotXField]), int.Parse(fields[PivotYField]), int.Parse(fields[UVxField]), int.Parse(fields[UVyField]), int.Parse(fields[WidthField]), int.Parse(fields[HeightField]), int.Parse(fields[SubdivisionsField]), 0, string.Empty, default(Rect));
							data.Add(sprite);
						}
						else if (fields.Length == SpriteFieldCountWithOpaqueBorder)
						{
							string spriteName = fields[1].Substring(1, fields[1].Length - 2);
							string spriteMaterialId = fields[2];
							SpriteData sprite = new SpriteData(fields[0], spriteName, spriteMaterialId, null, int.Parse(fields[SelectionXField]), int.Parse(fields[SelectionYField]), int.Parse(fields[SelectionWidthField]), int.Parse(fields[SelectionHeightField]), int.Parse(fields[PivotXField]), int.Parse(fields[PivotYField]), int.Parse(fields[UVxField]), int.Parse(fields[UVyField]), int.Parse(fields[WidthField]), int.Parse(fields[HeightField]), int.Parse(fields[SubdivisionsField]), int.Parse(fields[OpaqueBorderPixelsField]), string.Empty, default(Rect));
							data.Add(sprite);
						}
					}
				}
			}
			textAsset = (TextAsset)Resources.Load("GUISystem/SpriteMapping", typeof(TextAsset));
			using (MemoryStream mappingStream = new MemoryStream(textAsset.bytes, false))
			{
				using (StreamReader mappingReader = new StreamReader(mappingStream, Encoding.UTF8))
				{
					string mappingText = mappingReader.ReadToEnd();
					char[] lineSeparator = new char[]
					{
						'\n'
					};
					char[] tabSeparator = new char[]
					{
						'\t'
					};
					foreach (string mappingLine in mappingText.Split(lineSeparator, StringSplitOptions.RemoveEmptyEntries))
					{
						string[] mappingFields = mappingLine.Split(tabSeparator, StringSplitOptions.RemoveEmptyEntries);
						if (mappingFields.Length == MappingFieldCount)
						{
							string spriteId = mappingFields[0];
							float u = float.Parse(mappingFields[1], CultureInfo.InvariantCulture);
							float v = float.Parse(mappingFields[2], CultureInfo.InvariantCulture);
							float uvWidth = float.Parse(mappingFields[MappingWidthField], CultureInfo.InvariantCulture);
							float uvHeight = float.Parse(mappingFields[MappingHeightField], CultureInfo.InvariantCulture);
							Rect uv = new Rect(u, v, uvWidth, uvHeight);
							for (int spriteIndex = 0; spriteIndex < data.Count; spriteIndex++)
							{
								if (data[spriteIndex].Id == spriteId)
								{
									data[spriteIndex].UV = uv;
									break;
								}
							}
						}
					}
				}
			}
		}

		private Dictionary<string, SpriteData> m_data;
	}
}
