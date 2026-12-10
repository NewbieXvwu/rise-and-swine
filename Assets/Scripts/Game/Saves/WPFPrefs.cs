using System;
using System.IO;
using System.Text;
using System.Xml.Serialization;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Replay;
using UnityEngine;

namespace RiseAndSwine.Saves
{
	/// <summary>Where save files live, and the saved contraptions: one encrypted XML file per level.</summary>
	public class WPFPrefs : UnityEngine.Object
	{
		// A contraption's file name is the start of its level name's hash: the first
		// characters of the dashed hex dump, dashes removed.
		private const int FileNameHashLength = 30;

#if UNITY_EDITOR
		// The PlayMode smoke test redirects only the save folder. Unlike
		// PhysicsReplay.ProfilePath, this must not change how episode assets load:
		// the real UI flow reads textures and comics from the staged bundles.
		internal static string TestProfilePath { get; set; }

		// Without a domain reload, put back what the type initializer set. It is
		// registered once the type is initialized, so m_crypto's key derivation
		// still runs when the game first saves, not when Play mode starts.
		static WPFPrefs()
		{
			StaticState.ResetOnPlay(() => WPFPrefs.TestProfilePath = null);
		}
#endif

		// The base save root for the vanilla game and the profiles/ and mods/
		// directories. Game code reads PersistentDataPath, never SaveRoot
		// directly (tools/namecheck enforces both).
		internal static string SaveRoot
		{
			get
			{
#if UNITY_EDITOR
				return ModLoaderBootstrap.EditorRootOverride ?? Application.persistentDataPath;
#elif UNITY_STANDALONE_OSX
				return WPFPrefs.MacSaveDirectory();
#else
				return Application.persistentDataPath;
#endif
			}
		}

		// The folder every save file lives in. Game code uses this, never
		// Application.persistentDataPath or WPFPrefs.SaveRoot (tools/namecheck enforces it).
		internal static string PersistentDataPath
		{
			get
			{
#if UNITY_EDITOR
				// The PlayMode smoke test redirects TestProfilePath, and PhysicsReplay /
				// SimHost redirect ProfilePath; check those before falling back to the
				// mod-loader session directory (or SaveRoot in EditMode).
				string overridePath = TestProfilePath ?? PhysicsReplay.ProfilePath ?? ReplayFixture.ProfilePath;
#else
				string overridePath = ReplayFixture.ProfilePath;
#endif
				if (overridePath != null)
				{
					return overridePath;
				}
#if UNITY_EDITOR
				if (!Application.isPlaying)
				{
					return SaveRoot;
				}
#endif
				return ModLoaderBootstrap.ResolveSessionSaveDirectory();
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

		public static string ContraptionFileName(string levelName)
		{
			byte[] hashBytes = CryptoUtility.ComputeHash(Encoding.UTF8.GetBytes(levelName));
			return BitConverter.ToString(hashBytes).Substring(0, FileNameHashLength).Replace("-", string.Empty) + ".contraption";
		}

		public static void SaveContraptionDataset(string levelName, ContraptionDataset cds)
		{
			XmlSerializer xmlSerializer = new XmlSerializer(typeof(ContraptionDataset));
			MemoryStream memoryStream = new MemoryStream();
			StreamWriter textWriter = new StreamWriter(memoryStream, Encoding.UTF8);
			xmlSerializer.Serialize(textWriter, cds, WPFPrefs.SaveNamespaces());
			byte[] clearTextBytes = memoryStream.ToArray();
			memoryStream.Close();
			byte[] encryptedBytes = WPFPrefs.m_crypto.Encrypt(clearTextBytes);
			string contraptionFileName = WPFPrefs.ContraptionFileName(levelName);
			string contraptionDirectory = PersistentDataPath + "/contraptions";
			Directory.CreateDirectory(contraptionDirectory);
			FileStream fileStream = new FileStream(contraptionDirectory + "/" + contraptionFileName, FileMode.Create);
			fileStream.Write(encryptedBytes, 0, encryptedBytes.Length);
			fileStream.Close();
		}

		public static ContraptionDataset LoadContraptionDataset(string levelName)
		{
			XmlSerializer xmlSerializer = new XmlSerializer(typeof(ContraptionDataset));
			ContraptionDataset contraption = new ContraptionDataset();
			string contraptionFileName = WPFPrefs.ContraptionFileName(levelName);
			string contraptionDirectory = PersistentDataPath + "/contraptions";
			if (!File.Exists(contraptionDirectory + "/" + contraptionFileName))
			{
				return new ContraptionDataset();
			}
			try
			{
				FileStream fileStream = new FileStream(contraptionDirectory + "/" + contraptionFileName, FileMode.Open);
				byte[] encryptedBytes = new byte[fileStream.Length];
				fileStream.Read(encryptedBytes, 0, encryptedBytes.Length);
				byte[] clearTextBytes = WPFPrefs.m_crypto.Decrypt(encryptedBytes, 0);
				MemoryStream decryptedStream = new MemoryStream(clearTextBytes);
				contraption = (xmlSerializer.Deserialize(decryptedStream) as ContraptionDataset);
				fileStream.Close();
			}
			catch
			{
			}
			return contraption;
		}

		public static ContraptionDataset LoadContraptionDataset(TextAsset textAsset)
		{
			XmlSerializer xmlSerializer = new XmlSerializer(typeof(ContraptionDataset));
			ContraptionDataset contraption = new ContraptionDataset();
			try
			{
				MemoryStream memoryStream = new MemoryStream(textAsset.bytes);
				contraption = (xmlSerializer.Deserialize(memoryStream) as ContraptionDataset);
				memoryStream.Close();
			}
			catch
			{
			}
			return contraption;
		}

		// Without explicit namespaces XmlSerializer declares xsd and xsi on the root
		// in whatever order its runtime enumerates them: Mono (Unity 6) writes xsd
		// first, as the original game did, .NET (Unity 7) writes xsi first. Naming
		// them keeps a saved contraption byte-identical on both.
		private static XmlSerializerNamespaces SaveNamespaces()
		{
			XmlSerializerNamespaces namespaces = new XmlSerializerNamespaces();
			namespaces.Add("xsd", "http://www.w3.org/2001/XMLSchema");
			namespaces.Add("xsi", "http://www.w3.org/2001/XMLSchema-instance");
			return namespaces;
		}

		private static CryptoUtility m_crypto = new CryptoUtility("3b91A049Ca7HvSjhxT35");
	}
}
