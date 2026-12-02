#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEngine;

// The SaveCompat EditMode tests live in an asmdef, and an asmdef cannot
// reference the predefined Assembly-CSharp. This helper gives them a stable
// reflection entry point without moving save code out of the game assembly.
// It is editor-only, so players never see it.
public static class SaveCompatTestSupport
{
	public const string ProgressKey = "56SA%FG42Dv5#4aG67f2";
	public const string PlayerIdentifier = "player-1";
	public const string PlayerKey = "player-1z9dD2wS2,h";
	public const string ContraptionKey = "3b91A049Ca7HvSjhxT35";
	public const string LevelName = "1-3";

	public static byte[] Encrypt(string key, byte[] plainText, bool prefixHash)
	{
		CryptoUtility crypto = new CryptoUtility(key);
		byte[] cipherText = crypto.Encrypt(plainText);
		if (!prefixHash)
		{
			return cipherText;
		}
		byte[] hash = CryptoUtility.ComputeHash(cipherText);
		byte[] fileBytes = new byte[hash.Length + cipherText.Length];
		Buffer.BlockCopy(hash, 0, fileBytes, 0, hash.Length);
		Buffer.BlockCopy(cipherText, 0, fileBytes, hash.Length, cipherText.Length);
		return fileBytes;
	}

	public static byte[] Decrypt(string key, byte[] fileBytes, int offset)
	{
		return new CryptoUtility(key).Decrypt(fileBytes, offset);
	}

	public static byte[] WriteProgressSettings(string path)
	{
		return WriteProgressSettings(path, ProgressKey);
	}

	public static byte[] WriteProgressSettings(string path, string key)
	{
		SettingsData data = new SettingsData(path, true, key);
		SeedProgress(data);
		Require(data.Save(), "Could not save progress settings to " + path);
		return File.ReadAllBytes(path);
	}

	public static byte[] WriteProgressXml(string path)
	{
		SettingsData data = new SettingsData(path, false, string.Empty);
		SeedProgress(data);
		Require(data.Save(), "Could not save progress XML to " + path);
		return File.ReadAllBytes(path);
	}

	public static byte[] LoadAndSaveProgress(string sourcePath, string destinationPath, string key)
	{
		SettingsData data = new SettingsData(sourcePath, true, key);
		data.Load();
		data.FileName = destinationPath;
		Require(data.Save(), "Could not resave progress settings to " + destinationPath);
		return File.ReadAllBytes(destinationPath);
	}

	public static byte[] WriteSettingsXml(string path)
	{
		SettingsData data = new SettingsData(path, false, string.Empty);
		data.SetFloat("volume", 0.5f);
		data.SetString("language", "en-US");
		data.SetBool("fullscreen", false);
		data.SetInt("windowWidth", 1920);
		Require(data.Save(), "Could not save settings XML to " + path);
		return File.ReadAllBytes(path);
	}

	public static byte[] LoadAndSaveSettingsXml(string sourcePath, string destinationPath)
	{
		SettingsData data = new SettingsData(sourcePath, false, string.Empty);
		data.Load();
		data.FileName = destinationPath;
		Require(data.Save(), "Could not resave settings XML to " + destinationPath);
		return File.ReadAllBytes(destinationPath);
	}

	public static string ContraptionFileName()
	{
		return ContraptionFileName(LevelName);
	}

	public static string ContraptionFileName(string levelName)
	{
		return WPFPrefs.ContraptionFileName(levelName);
	}

	public static byte[] WriteContraption(string directory)
	{
		return WriteContraption(directory, LevelName);
	}

	public static byte[] WriteContraption(string directory, string levelName)
	{
		ContraptionDataset contraption = KnownContraption();
		string previousProfilePath = EnterProfilePath(directory);
		try
		{
			WPFPrefs.SaveContraptionDataset(levelName, contraption);
			return File.ReadAllBytes(ContraptionPath(directory, levelName));
		}
		finally
		{
			ExitProfilePath(previousProfilePath);
		}
	}

	public static byte[] LoadAndSaveContraption(string sourceDirectory, string destinationDirectory)
	{
		return LoadAndSaveContraption(sourceDirectory, destinationDirectory, LevelName);
	}

	public static byte[] LoadAndSaveContraption(string sourceDirectory, string destinationDirectory, string levelName)
	{
		ContraptionDataset contraption = LoadContraption(sourceDirectory, levelName);
		string previousProfilePath = EnterProfilePath(destinationDirectory);
		try
		{
			WPFPrefs.SaveContraptionDataset(levelName, contraption);
			return File.ReadAllBytes(ContraptionPath(destinationDirectory, levelName));
		}
		finally
		{
			ExitProfilePath(previousProfilePath);
		}
	}

	public static string[] ReadContraption(string directory)
	{
		return ReadContraption(directory, LevelName);
	}

	public static string[] ReadContraption(string directory, string levelName)
	{
		ContraptionDataset contraption = LoadContraption(directory, levelName);
		var values = new List<string>();
		values.Add(contraption.ContraptionDatasetList.Count.ToString(CultureInfo.InvariantCulture));
		foreach (ContraptionDataset.ContraptionDatasetUnit part in contraption.ContraptionDatasetList)
		{
			values.Add(string.Format(
				CultureInfo.InvariantCulture,
				"{0},{1},{2},{3},{4},{5}",
				part.x,
				part.y,
				part.partType,
				part.customPartIndex,
				part.rot,
				part.flipped ? "true" : "false"));
		}
		return values.ToArray();
	}

	// Reads every key/value pair the current SettingsData loaded from a file.
	// The tests compare these rows with the retail probe's text report instead
	// of pinning XML element order, which is a Dictionary implementation detail.
	public static string[] SnapshotSettings(string path, bool encrypted, string key)
	{
		SettingsData data = new SettingsData(path, encrypted, key);
		data.Load();
		return SnapshotSettingsData(data);
	}

	// Writes the committed golden files from the current save code. Run it from
	// a batch-mode Editor with:
	//   unity command script eval 'SaveCompatTestSupport.RegenerateFixtures(null);'
	// after intentionally changing a save format.
	public static string RegenerateFixtures(string fixtureDirectory)
	{
		if (string.IsNullOrEmpty(fixtureDirectory))
		{
			fixtureDirectory = Path.Combine(Application.dataPath, "Tests", "SaveCompat", "Fixtures");
		}
		Directory.CreateDirectory(fixtureDirectory);
		string tempDirectory = CreateTempDirectory("fixtures");
		CultureInfo previousCulture = CultureInfo.CurrentCulture;
		CultureInfo previousUiCulture = CultureInfo.CurrentUICulture;
		try
		{
			// Keep fixture generation independent of the machine culture.
			CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
			CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

			byte[] progressPlainText = WriteProgressXml(Path.Combine(tempDirectory, "Progress.xml"));
			byte[] settingsPlainText = WriteSettingsXml(Path.Combine(tempDirectory, "Settings.xml"));
			byte[] contraption = WriteContraption(tempDirectory);

			WriteFixture(fixtureDirectory, "Progress.xml.bytes", progressPlainText);
			WriteFixture(fixtureDirectory, "Progress.dat.bytes", Encrypt(ProgressKey, progressPlainText, true));
			WriteFixture(fixtureDirectory, "Progress.player-1.dat.bytes", Encrypt(PlayerKey, progressPlainText, true));
			WriteFixture(fixtureDirectory, "Settings.xml.bytes", settingsPlainText);
			WriteFixture(fixtureDirectory, "Contraption.xml.bytes", Decrypt(ContraptionKey, contraption, 0));
			WriteFixture(fixtureDirectory, "Contraption.contraption.bytes", contraption);
			return fixtureDirectory;
		}
		finally
		{
			CultureInfo.CurrentCulture = previousCulture;
			CultureInfo.CurrentUICulture = previousUiCulture;
			Directory.Delete(tempDirectory, true);
		}
	}

	private static void SeedProgress(SettingsData data)
	{
		data.SetInt("GameProgress_initialized", 1);
		data.SetString("InstallVersion", "2.3.6");
		data.SetInt("totalStars", 42);
		data.SetFloat("musicVolume", 0.75f);
		data.SetBool("soundEnabled", true);
		data.SetString("playerName", "Pig & <Friends>");
		data.SetString("lastLevel", "1-3");
		data.SetInt("negativeValue", -7);
		data.SetFloat("ratio", 0.1f);
	}

	private static string[] SnapshotSettingsData(SettingsData data)
	{
		FieldInfo field = typeof(SettingsData).GetField("m_data", BindingFlags.Instance | BindingFlags.NonPublic);
		Require(field != null, "SettingsData.m_data was not found");
		var values = (Dictionary<string, object>)field.GetValue(data);
		var rows = new List<string>();
		foreach (KeyValuePair<string, object> pair in values)
		{
			rows.Add(pair.Key + "|" + pair.Value.GetType().Name + "|" + Convert.ToString(pair.Value, CultureInfo.InvariantCulture));
		}
		return rows.ToArray();
	}

	private static ContraptionDataset KnownContraption()
	{
		ContraptionDataset contraption = new ContraptionDataset();
		contraption.AddPart(0, 0, 3, 0, BasePart.GridRotation.Deg_0, false);
		contraption.AddPart(1, 0, 7, 2, BasePart.GridRotation.Deg_90, true);
		contraption.AddPart(-1, 2, 12, 0, BasePart.GridRotation.Deg_180, false);
		return contraption;
	}

	private static ContraptionDataset LoadContraption(string directory)
	{
		return LoadContraption(directory, LevelName);
	}

	private static ContraptionDataset LoadContraption(string directory, string levelName)
	{
		string previousProfilePath = EnterProfilePath(directory);
		try
		{
			return WPFPrefs.LoadContraptionDataset(levelName);
		}
		finally
		{
			ExitProfilePath(previousProfilePath);
		}
	}

	private static string ContraptionPath(string directory)
	{
		return ContraptionPath(directory, LevelName);
	}

	private static string ContraptionPath(string directory, string levelName)
	{
		return Path.Combine(Path.Combine(directory, "contraptions"), WPFPrefs.ContraptionFileName(levelName));
	}

	private static string EnterProfilePath(string path)
	{
		PropertyInfo property = typeof(PhysicsReplay).GetProperty("ProfilePath", BindingFlags.Static | BindingFlags.NonPublic);
		Require(property != null, "PhysicsReplay.ProfilePath was not found");
		string previous = (string)property.GetValue(null);
		property.SetValue(null, path);
		return previous;
	}

	private static void ExitProfilePath(string previous)
	{
		PropertyInfo property = typeof(PhysicsReplay).GetProperty("ProfilePath", BindingFlags.Static | BindingFlags.NonPublic);
		Require(property != null, "PhysicsReplay.ProfilePath was not found");
		property.SetValue(null, previous);
	}

	private static void WriteFixture(string directory, string name, byte[] bytes)
	{
		File.WriteAllBytes(Path.Combine(directory, name), bytes);
	}

	private static string CreateTempDirectory(string name)
	{
		string path = Path.Combine(
			Path.GetTempPath(),
			"rise-and-swine-savecompat-" + name + "-" + Guid.NewGuid().ToString("N"));
		Directory.CreateDirectory(path);
		return path;
	}

	private static void Require(bool condition, string message)
	{
		if (!condition)
		{
			throw new InvalidOperationException(message);
		}
	}
}
#endif
