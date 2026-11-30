using System;
using System.IO;
using System.Text;
using System.Xml.Serialization;
using UnityEngine;

public class WPFPrefs : UnityEngine.Object
{
	// The folder every save file lives in. Game code uses this, never
	// Application.persistentDataPath (tools/namecheck enforces it).
	internal static string PersistentDataPath
	{
		get
		{
#if UNITY_EDITOR
			return PhysicsReplay.ProfilePath ?? Application.persistentDataPath;
#elif UNITY_STANDALONE_OSX
			return WPFPrefs.MacSaveDirectory();
#else
			return Application.persistentDataPath;
#endif
		}
	}

#if !UNITY_EDITOR && UNITY_STANDALONE_OSX
	// A macOS player's persistentDataPath is ~/Library/Application Support/
	// <bundle id>, unless ~/Library/Application Support/<company>/<product>
	// already exists, which it then prefers. Only the Editor creates that
	// folder (with its own test progress), so on a machine that has run the
	// Editor the release build would silently switch to the Editor's save.
	// Unity confirms the player "will only use this slash-formatted path if it
	// already exists on the machine":
	// https://discussions.unity.com/t/macos-application-persistentdatapath-inconsistency-bug-with-a-workaround-fix/1643113/5
	// Always use the bundle id folder, the path Unity picks on a clean machine.
	private static string MacSaveDirectory()
	{
		if (WPFPrefs.s_macSaveDirectory == null)
		{
			string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
			WPFPrefs.s_macSaveDirectory = Path.Combine(home, "Library", "Application Support", Application.identifier);
			// Unity only creates the folder it chose itself.
			Directory.CreateDirectory(WPFPrefs.s_macSaveDirectory);
		}
		return WPFPrefs.s_macSaveDirectory;
	}

	private static string s_macSaveDirectory;
#endif

	public static void WriteGhostPlayerData(string filename, GhostPlayer gp)
	{
		XmlSerializer xmlSerializer = new XmlSerializer(typeof(GhostPlayer));
		FileStream fileStream = new FileStream(PersistentDataPath + "/" + filename, FileMode.Create);
		xmlSerializer.Serialize(fileStream, gp);
		fileStream.Close();
	}

	public static GhostPlayer ReadGhostPlayerData(string filename)
	{
		XmlSerializer xmlSerializer = new XmlSerializer(typeof(GhostPlayer));
		GhostPlayer result = new GhostPlayer();
		try
		{
			FileStream fileStream = new FileStream(PersistentDataPath + "/" + filename, FileMode.Open);
			result = (xmlSerializer.Deserialize(fileStream) as GhostPlayer);
			fileStream.Close();
		}
		catch
		{
		}
		return result;
	}

	public static string ContraptionFileName(string levelName)
	{
		byte[] value = CryptoUtility.ComputeHash(Encoding.UTF8.GetBytes(levelName));
		return BitConverter.ToString(value).Substring(0, 30).Replace("-", string.Empty) + ".contraption";
	}

	public static void SaveContraptionDataset(string levelName, ContraptionDataset cds)
	{
		XmlSerializer xmlSerializer = new XmlSerializer(typeof(ContraptionDataset));
		MemoryStream memoryStream = new MemoryStream();
		StreamWriter textWriter = new StreamWriter(memoryStream, Encoding.UTF8);
		xmlSerializer.Serialize(textWriter, cds);
		byte[] clearTextBytes = memoryStream.ToArray();
		memoryStream.Close();
		byte[] array = WPFPrefs.m_crypto.Encrypt(clearTextBytes);
		string str = WPFPrefs.ContraptionFileName(levelName);
		string text = PersistentDataPath + "/contraptions";
		Directory.CreateDirectory(text);
		FileStream fileStream = new FileStream(text + "/" + str, FileMode.Create);
		fileStream.Write(array, 0, array.Length);
		fileStream.Close();
	}

	public static void SaveLevelBluePrint(string levelName, ContraptionDataset cds, bool isSuperBlueprint = false, int superBluePrintIndex = 0)
	{
		XmlSerializer xmlSerializer = new XmlSerializer(typeof(ContraptionDataset));
		MemoryStream memoryStream = new MemoryStream();
		StreamWriter textWriter = new StreamWriter(memoryStream, Encoding.UTF8);
		xmlSerializer.Serialize(textWriter, cds);
		byte[] array = memoryStream.ToArray();
		memoryStream.Close();
		string path = (!isSuperBlueprint) ? "Data/Contraptions" : "Data/SuperContraptions";
		string path2 = levelName + "_contraption" + ((!isSuperBlueprint) ? string.Empty : string.Format("_{0:00}", superBluePrintIndex + 1)) + ".xml";
		string path3 = Path.Combine(Application.dataPath, path);
		string path4 = Path.Combine(path3, path2);
		FileStream fileStream = new FileStream(path4, FileMode.Create);
		fileStream.Write(array, 0, array.Length);
		fileStream.Close();
	}

	public static ContraptionDataset LoadContraptionDataset(string levelName)
	{
		XmlSerializer xmlSerializer = new XmlSerializer(typeof(ContraptionDataset));
		ContraptionDataset result = new ContraptionDataset();
		string str = WPFPrefs.ContraptionFileName(levelName);
		string str2 = PersistentDataPath + "/contraptions";
		if (!File.Exists(str2 + "/" + str))
		{
			return new ContraptionDataset();
		}
		try
		{
			FileStream fileStream = new FileStream(str2 + "/" + str, FileMode.Open);
			byte[] array = new byte[fileStream.Length];
			fileStream.Read(array, 0, array.Length);
			byte[] buffer = WPFPrefs.m_crypto.Decrypt(array, 0);
			MemoryStream stream = new MemoryStream(buffer);
			result = (xmlSerializer.Deserialize(stream) as ContraptionDataset);
			fileStream.Close();
		}
		catch
		{
		}
		return result;
	}

	public static ContraptionDataset LoadContraptionDataset(TextAsset textAsset)
	{
		XmlSerializer xmlSerializer = new XmlSerializer(typeof(ContraptionDataset));
		ContraptionDataset result = new ContraptionDataset();
		try
		{
			MemoryStream memoryStream = new MemoryStream(textAsset.bytes);
			result = (xmlSerializer.Deserialize(memoryStream) as ContraptionDataset);
			memoryStream.Close();
		}
		catch
		{
		}
		return result;
	}

	private static CryptoUtility m_crypto = new CryptoUtility("3b91A049Ca7HvSjhxT35");
}
