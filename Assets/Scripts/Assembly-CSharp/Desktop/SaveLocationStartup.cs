using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using UnityEngine;

// Starts SaveLocationMigration before anything reads a save: AfterAssembliesLoaded
// runs before every BeforeSceneLoad hook (GuiManager, InputManager, ...) and
// before the first scene creates GameProgress or UserSettings. It also runs
// before DesktopGraphicsPipeline.ConfigureLogging filters Debug.Log out of
// release builds, so the migration report reaches Player.log.
public static class SaveLocationStartup
{
	// Every PlayerPrefs key the game uses, so the migration can copy them where
	// the PlayerPrefs store moves with the product name (Windows, Linux).
	// tools/namecheck fails when a PlayerPrefs call uses a key that is missing
	// here, or a key that is not a compile-time constant.
	internal static readonly string[] MigratedStringKeys = new string[]
	{
		HatchManager.InstallIdKey,
	};

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterAssembliesLoaded)]
	private static void Migrate()
	{
		// The Editor and the capture builds keep their own folders and never
		// had the old names' saves.
		if (Application.isEditor || Application.companyName != SaveLocationMigration.CompanyName || Application.productName != SaveLocationMigration.ProductName)
		{
			return;
		}
		try
		{
			SaveLocationMigration.Run(Application.platform, Application.persistentDataPath, Application.identifier, SaveLocationStartup.IsGameSave, SaveLocationStartup.MigratedStringKeys);
		}
		catch (Exception e)
		{
			Debug.LogException(e);
		}
	}

	// True when the folder holds this game's progress: Progress.dat, or a
	// backup SettingsData falls back to, passes the SHA1 check and decrypts
	// with the game's key to a <data> document. Another game's file, a
	// truncated file or random bytes do not.
	public static bool IsGameSave(string directory)
	{
		string path = Path.Combine(directory, GameProgress.ProgressFileName);
		return new[] { path, path + ".bak", path + ".bak2" }.Any(SaveLocationStartup.IsProgressFile);
	}

	private static bool IsProgressFile(string path)
	{
		if (!File.Exists(path))
		{
			return false;
		}
		try
		{
			byte[] bytes = File.ReadAllBytes(path);
			if (bytes.Length <= 20)
			{
				return false;
			}
			CryptoUtility crypto = new CryptoUtility(GameProgress.ProgressKey);
			byte[] hash = crypto.ComputeHash(bytes, 20, bytes.Length - 20);
			for (int i = 0; i < 20; i++)
			{
				if (hash[i] != bytes[i])
				{
					return false;
				}
			}
			using (MemoryStream stream = new MemoryStream(crypto.Decrypt(bytes, 20)))
			{
				return XDocument.Load(stream).Element("data") != null;
			}
		}
		catch (Exception)
		{
			// Unreadable, or encrypted with another key: not a save to copy.
			// Migrate logs the folder it skipped.
			return false;
		}
	}
}
