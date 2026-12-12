using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using UnityEngine;

namespace RiseAndSwine.Saves
{
	public class SettingsData
	{
		// The save starts with a SHA-1 hash of the encrypted bytes.
		private const int HashLength = 20;

		public SettingsData(string fileName, bool useEncryption, string key)
		{
			m_fileName = fileName;
			m_useEncryption = useEncryption;
			m_crypto = new CryptoUtility(key);
		}

		public string FileName
		{
			get
			{
				return m_fileName;
			}
			set
			{
				m_fileName = value;
			}
		}

		public bool ChangedSinceLastSave
		{
			get
			{
				return m_changedSinceSave;
			}
		}

		public T Get<T>([SaveKey] string key, T defaultValue)
		{
			object storedValue;
			// A key never set reads as the caller's default.
			if (m_data.TryGetValue(key, out storedValue))
			{
				return (T)((object)storedValue);
			}
			return defaultValue;
		}

		public void SetInt([SaveKey] string key, int value)
		{
			SetValue(key, value);
		}

		public int GetInt([SaveKey] string key, int defaultValue)
		{
			return Get(key, defaultValue);
		}

		public int AddToInt([SaveKey] string key, int delta, int minValue = int.MinValue, int maxValue = int.MaxValue)
		{
			object storedValue;
			// A key never set starts from zero.
			if (m_data.TryGetValue(key, out storedValue))
			{
				int clampedValue = Mathf.Clamp((int)storedValue + delta, minValue, maxValue);
				SetValue(key, clampedValue);
				return clampedValue;
			}
			int clampedDelta = Mathf.Clamp(delta, minValue, maxValue);
			SetValue(key, clampedDelta);
			return clampedDelta;
		}

		public void SetFloat([SaveKey] string key, float value)
		{
			SetValue(key, value);
		}

		public float GetFloat([SaveKey] string key, float defaultValue)
		{
			return Get(key, defaultValue);
		}

		public void SetString([SaveKey] string key, string value)
		{
			SetValue(key, value);
		}

		public string GetString([SaveKey] string key, string defaultValue)
		{
			return Get(key, defaultValue);
		}

		public void SetBool([SaveKey] string key, bool value)
		{
			SetValue(key, value);
		}

		public bool GetBool([SaveKey] string key, bool defaultValue)
		{
			return Get(key, defaultValue);
		}

		public bool HasKey([SaveKey] string key)
		{
			return m_data.ContainsKey(key);
		}

		public void DeleteKey([SaveKey] string key)
		{
			Change(delegate
			{
				m_data.Remove(key);
			});
		}

		public void DeleteAll()
		{
			Change(delegate
			{
				m_data.Clear();
			});
		}

		public bool Save()
		{
			XmlWriterSettings xmlWriterSettings = new XmlWriterSettings();
			xmlWriterSettings.Indent = true;
			xmlWriterSettings.IndentChars = "  ";
			xmlWriterSettings.NewLineChars = "\r\n";
			xmlWriterSettings.NewLineHandling = NewLineHandling.Replace;
			xmlWriterSettings.Encoding = Encoding.UTF8;
			MemoryStream memoryStream = new MemoryStream();
			XmlWriter xmlWriter = XmlWriter.Create(memoryStream, xmlWriterSettings);
			xmlWriter.WriteStartDocument();
			xmlWriter.WriteStartElement("data");
			foreach (KeyValuePair<string, object> keyValuePair in m_data)
			{
				xmlWriter.WriteStartElement(ElementTag(keyValuePair.Value));
				xmlWriter.WriteAttributeString("key", keyValuePair.Key);
				// Invariant culture: with e.g. a German locale floats were written as
				// "1,5", which does not round-trip once the locale differs.
				xmlWriter.WriteAttributeString("value", Convert.ToString(keyValuePair.Value, CultureInfo.InvariantCulture));
				xmlWriter.WriteEndElement();
			}
			xmlWriter.WriteEndElement();
			xmlWriter.WriteEndDocument();
			xmlWriter.Close();
			if (m_useEncryption)
			{
				byte[] encryptedBytes = m_crypto.Encrypt(memoryStream.ToArray());
				byte[] storedHash = CryptoUtility.ComputeHash(encryptedBytes);
				return TransactionalFileWrite(m_fileName, new byte[][]
				{
					storedHash,
					encryptedBytes
				});
			}
			return TransactionalFileWrite(m_fileName, new byte[][]
			{
				memoryStream.ToArray()
			});
		}

		public void Load()
		{
			try
			{
				if (File.Exists(m_fileName))
				{
					Load(m_fileName);
					return;
				}
			}
			catch
			{
			}
			try
			{
				if (File.Exists(m_fileName + ".bak"))
				{
					Load(m_fileName + ".bak");
					return;
				}
			}
			catch
			{
			}
			try
			{
				if (File.Exists(m_fileName + ".bak2"))
				{
					Load(m_fileName + ".bak2");
				}
			}
			catch
			{
			}
		}

		public void BackupData()
		{
			try
			{
				if (File.Exists(m_fileName))
				{
					FileInfo fileInfo = new FileInfo(m_fileName);
					if (fileInfo.Length > 0L)
					{
						File.Copy(m_fileName, m_fileName + ".bak2", true);
					}
				}
			}
			catch
			{
			}
		}

		private void Load(string fileName)
		{
			FileStream fileStream = new FileStream(fileName, FileMode.Open);
			byte[] fileBytes = new byte[fileStream.Length];
			fileStream.Read(fileBytes, 0, fileBytes.Length);
			fileStream.Close();
			byte[] clearTextBytes;
			if (m_useEncryption)
			{
				if (fileBytes.Length < HashLength)
				{
					throw new IOException("Corrupted data file: could not read hash");
				}
				byte[] storedHash = m_crypto.ComputeHash(fileBytes, HashLength, fileBytes.Length - HashLength);
				for (int i = 0; i < HashLength; i++)
				{
					if (storedHash[i] != fileBytes[i])
					{
						throw new IOException("Corrupted data file");
					}
				}
				clearTextBytes = m_crypto.Decrypt(fileBytes, HashLength);
			}
			else
			{
				clearTextBytes = fileBytes;
			}
			MemoryStream clearTextStream = new MemoryStream(clearTextBytes);
			LoadXml(clearTextStream);
		}

		public void LoadXml(Stream stream)
		{
			XDocument xdocument = XDocument.Load(stream);
			DeleteAll();
			foreach (XElement entryElement in xdocument.Element("data").Elements())
			{
				XAttribute keyAttribute = entryElement.Attribute("key");
				XAttribute valueAttribute = entryElement.Attribute("value");
				if (entryElement.Name == "Int32")
				{
					int intValue;
					if (int.TryParse(valueAttribute.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out intValue) || int.TryParse(valueAttribute.Value, out intValue))
					{
						SetInt(keyAttribute.Value, intValue);
					}
				}
				else if (entryElement.Name == "Single")
				{
					float floatValue;
					// Invariant first; files written by older builds under a comma
					// locale still load through the current-culture fallback.
					if (float.TryParse(valueAttribute.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out floatValue) || float.TryParse(valueAttribute.Value, out floatValue))
					{
						SetFloat(keyAttribute.Value, floatValue);
					}
				}
				else if (entryElement.Name == "Boolean")
				{
					bool boolValue;
					if (bool.TryParse(valueAttribute.Value, out boolValue))
					{
						SetBool(keyAttribute.Value, boolValue);
					}
				}
				else if (entryElement.Name == "String")
				{
					SetString(keyAttribute.Value, valueAttribute.Value);
				}
			}
		}

		// The tag is part of the save format, so it is spelled out here instead of
		// taken from value.GetType().Name, which wrote the same four names. The
		// setters above only ever store these types, and LoadXml reads only them.
		private static string ElementTag(object value)
		{
			return value switch
			{
				int => "Int32",
				float => "Single",
				bool => "Boolean",
				string => "String",
				// A null string still throws NullReferenceException here, as the
				// GetType() call did.
				_ => throw new InvalidOperationException("SettingsData cannot save a " + value.GetType().FullName),
			};
		}

		private void SetValue([SaveKey] string key, object value)
		{
			Change(delegate
			{
				m_data[key] = value;
			});
		}

		private void Change(Action ChangeData)
		{
			ChangeData();
			m_changedSinceSave = true;
		}

		private bool TransactionalFileWrite(string filename, params byte[][] args)
		{
			string tempFileName = filename + ".tmp";
			try
			{
				using (FileStream fileStream = new FileStream(tempFileName, FileMode.Create))
				{
					foreach (byte[] chunkBytes in args)
					{
						fileStream.Write(chunkBytes, 0, chunkBytes.Length);
					}
				}
				if (File.Exists(filename))
				{
					File.Replace(tempFileName, filename, filename + ".bak");
				}
				else
				{
					File.Move(tempFileName, filename);
				}
				m_changedSinceSave = false;
			}
			catch
			{
				return false;
			}
			return true;
		}

		private string m_fileName;

		private bool m_useEncryption;

		private Dictionary<string, object> m_data = new Dictionary<string, object>();

		private bool m_changedSinceSave;

		private CryptoUtility m_crypto;
	}
}
