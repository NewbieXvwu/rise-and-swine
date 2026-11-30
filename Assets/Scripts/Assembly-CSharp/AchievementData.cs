using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using UnityEngine;

public class AchievementData : Singleton<AchievementData>
{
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

	private void OnApplicationPause(bool paused)
	{
		if (paused)
		{
			Save();
		}
	}

	private void OnApplicationQuit()
	{
		Save();
	}

	public void Save()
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
		foreach (KeyValuePair<string, AchievementDataHolder> keyValuePair in m_achievementData)
		{
			xmlWriter.WriteStartElement("Achievement");
			xmlWriter.WriteAttributeString("id", keyValuePair.Key);
			xmlWriter.WriteAttributeString("progress", keyValuePair.Value.progress.ToString());
			xmlWriter.WriteAttributeString("completed", keyValuePair.Value.completed.ToString());
			xmlWriter.WriteAttributeString("synced", keyValuePair.Value.synced.ToString());
			xmlWriter.WriteEndElement();
		}
		xmlWriter.WriteEndElement();
		xmlWriter.WriteEndDocument();
		xmlWriter.Close();
		byte[] array = memoryStream.ToArray();
		if (!m_useEncryption)
		{
			FileStream fileStream = new FileStream(m_fileName, FileMode.Create);
			fileStream.Write(array, 0, array.Length);
			fileStream.Close();
		}
		else
		{
			byte[] array2 = m_crypto.Encrypt(array);
			byte[] array3 = CryptoUtility.ComputeHash(array2);
			FileStream fileStream2 = new FileStream(m_fileName, FileMode.Create);
			fileStream2.Write(array3, 0, array3.Length);
			fileStream2.Write(array2, 0, array2.Length);
			fileStream2.Close();
		}
	}

	public bool Load()
	{
		if (!File.Exists(m_fileName))
		{
			return false;
		}
		try
		{
			FileStream fileStream = new FileStream(m_fileName, FileMode.Open);
			byte[] array = new byte[fileStream.Length];
			fileStream.Read(array, 0, array.Length);
			fileStream.Close();
			byte[] buffer;
			if (m_useEncryption)
			{
				if (array.Length < 20)
				{
					throw new IOException("Corrupted data file: could not read hash");
				}
				byte[] array2 = m_crypto.ComputeHash(array, 20, array.Length - 20);
				for (int i = 0; i < 20; i++)
				{
					if (array2[i] != array[i])
					{
						throw new IOException("Corrupted data file");
					}
				}
				buffer = m_crypto.Decrypt(array, 20);
			}
			else
			{
				buffer = array;
			}
			MemoryStream stream = new MemoryStream(buffer);
			LoadXml(stream);
			return true;
		}
		catch
		{
		}
		return false;
	}

	private void LoadXml(Stream stream)
	{
		XDocument xdocument = XDocument.Load(stream);
		m_achievementData.Clear();
		foreach (XElement xelement in xdocument.Element("data").Elements("Achievement"))
		{
			XAttribute xattribute = xelement.Attribute("id");
			XAttribute xattribute2 = xelement.Attribute("progress");
			XAttribute xattribute3 = xelement.Attribute("completed");
			XAttribute xattribute4 = xelement.Attribute("synced");
			AchievementDataHolder adh;
			if (xattribute2 != null)
			{
				double.TryParse(xattribute2.Value, out adh.progress);
			}
			else
			{
				adh.progress = 0.0;
			}
			if (xattribute3 != null)
			{
				bool.TryParse(xattribute3.Value, out adh.completed);
			}
			else
			{
				adh.completed = false;
			}
			if (xattribute4 != null)
			{
				bool.TryParse(xattribute4.Value, out adh.synced);
			}
			else
			{
				adh.synced = false;
			}
			SetAchievement(xattribute.Value, adh);
		}
	}

	public void SetAchievement(string id, AchievementDataHolder adh)
	{
		m_achievementData[id] = adh;
		Save();
	}

	public AchievementDataHolder GetAchievement(string id)
	{
		if (m_achievementData.ContainsKey(id))
		{
			return m_achievementData[id];
		}
		return default(AchievementDataHolder);
	}

	public Dictionary<string, AchievementDescriptor> AchievementsLimits
	{
		get
		{
			return m_achievementLimits;
		}
	}

	public Dictionary<string, double> AchievementsProgress
	{
		get
		{
			Dictionary<string, double> dictionary = new Dictionary<string, double>();
			foreach (KeyValuePair<string, AchievementDataHolder> pair in m_achievementData)
			{
				dictionary.Add(pair.Key, pair.Value.progress);
			}
			return dictionary;
		}
	}

	private void InitializeAchievementLimits()
	{
		foreach (AchievementDescriptor achievementDescriptor in m_achievementList)
		{
			m_achievementLimits.Add(achievementDescriptor.id, achievementDescriptor);
		}
		m_limitsInitialized = true;
	}

	public int GetAchievementLimit(string id)
	{
		if (!m_limitsInitialized)
		{
			InitializeAchievementLimits();
		}
		AchievementDescriptor achievementDescriptor;
		if (m_achievementLimits.TryGetValue(id, out achievementDescriptor))
		{
			return (int)achievementDescriptor.limit;
		}
		throw new KeyNotFoundException("Non-existant achievement: " + id);
	}

	private void Awake()
	{
		base.SetAsPersistant();
		m_fileName = WPFPrefs.PersistentDataPath + "/Achievements.xml";
		m_useEncryption = true;
		m_crypto = new CryptoUtility("fHHg5#%3RRfnJi78&%lP?65");
		InitializeAchievementLimits();
		bool flag = !Load();
		if (flag)
		{
			foreach (KeyValuePair<string, AchievementDescriptor> keyValuePair in m_achievementLimits)
			{
				AchievementDataHolder value;
				value.progress = 0.0;
				value.completed = false;
				value.synced = false;
				m_achievementData.Add(keyValuePair.Key, value);
			}
			Save();
		}
	}

	private bool m_limitsInitialized;

	private string m_fileName;

	private bool m_useEncryption;

	private CryptoUtility m_crypto;

	private Dictionary<string, AchievementDataHolder> m_achievementData = new Dictionary<string, AchievementDataHolder>();

	[SerializeField]
	private List<AchievementDescriptor> m_achievementList = new List<AchievementDescriptor>();

	private Dictionary<string, AchievementDescriptor> m_achievementLimits = new Dictionary<string, AchievementDescriptor>();

	public struct AchievementDataHolder
	{
		public double progress;

		public bool completed;

		public bool synced;
	}

	[Serializable]
	public class AchievementDescriptor
	{
		public string id;

		public string iconFileName;

		public double limit;

		public double debugLimit;
	}
}
