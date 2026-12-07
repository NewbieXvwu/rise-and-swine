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
				m_data[spriteData.id] = spriteData;
			}
		}

		public SpriteData Find(string id)
		{
			if (m_data == null)
			{
				Load();
			}
			SpriteData sprite;
			m_data.TryGetValue(id, out sprite);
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
						if (fields.Length == 14)
						{
							string spriteName = fields[1].Substring(1, fields[1].Length - 2);
							string spriteMaterialId = fields[2];
							SpriteData sprite = new SpriteData(fields[0], spriteName, spriteMaterialId, null, int.Parse(fields[3]), int.Parse(fields[4]), int.Parse(fields[5]), int.Parse(fields[6]), int.Parse(fields[7]), int.Parse(fields[8]), int.Parse(fields[9]), int.Parse(fields[10]), int.Parse(fields[11]), int.Parse(fields[12]), int.Parse(fields[13]), 0, string.Empty, default(Rect));
							data.Add(sprite);
						}
						else if (fields.Length == 15)
						{
							string spriteName = fields[1].Substring(1, fields[1].Length - 2);
							string spriteMaterialId = fields[2];
							SpriteData sprite = new SpriteData(fields[0], spriteName, spriteMaterialId, null, int.Parse(fields[3]), int.Parse(fields[4]), int.Parse(fields[5]), int.Parse(fields[6]), int.Parse(fields[7]), int.Parse(fields[8]), int.Parse(fields[9]), int.Parse(fields[10]), int.Parse(fields[11]), int.Parse(fields[12]), int.Parse(fields[13]), int.Parse(fields[14]), string.Empty, default(Rect));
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
						if (mappingFields.Length == 5)
						{
							string spriteId = mappingFields[0];
							float u = float.Parse(mappingFields[1], CultureInfo.InvariantCulture);
							float v = float.Parse(mappingFields[2], CultureInfo.InvariantCulture);
							float uvWidth = float.Parse(mappingFields[3], CultureInfo.InvariantCulture);
							float uvHeight = float.Parse(mappingFields[4], CultureInfo.InvariantCulture);
							Rect uv = new Rect(u, v, uvWidth, uvHeight);
							for (int spriteIndex = 0; spriteIndex < data.Count; spriteIndex++)
							{
								if (data[spriteIndex].id == spriteId)
								{
									data[spriteIndex].uv = uv;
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
