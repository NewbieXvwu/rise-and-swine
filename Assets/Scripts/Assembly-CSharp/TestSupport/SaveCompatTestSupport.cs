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
	public const string AchievementKey = "fHHg5#%3RRfnJi78&%lP?65";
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

	public static byte[] WriteAchievements(string path)
	{
		string profileDirectory = CreateTempDirectory("achievements");
		AchievementData data = CreateAchievementData(profileDirectory);
		try
		{
			SeedAchievements(data);
			data.FileName = path;
			data.Save();
			return File.ReadAllBytes(path);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(data.gameObject);
			Directory.Delete(profileDirectory, true);
		}
	}

	public static byte[] LoadAndSaveAchievements(string sourcePath, string destinationPath)
	{
		string profileDirectory = CreateTempDirectory("achievements");
		AchievementData data = CreateAchievementData(profileDirectory);
		try
		{
			data.FileName = sourcePath;
			Require(data.Load(), "Could not load achievements from " + sourcePath);
			data.FileName = destinationPath;
			data.Save();
			return File.ReadAllBytes(destinationPath);
		}
		finally
		{
			UnityEngine.Object.DestroyImmediate(data.gameObject);
			Directory.Delete(profileDirectory, true);
		}
	}

	public static string ContraptionFileName()
	{
		return WPFPrefs.ContraptionFileName(LevelName);
	}

	public static byte[] WriteContraption(string directory)
	{
		ContraptionDataset contraption = KnownContraption();
		string previousProfilePath = EnterProfilePath(directory);
		try
		{
			WPFPrefs.SaveContraptionDataset(LevelName, contraption);
			return File.ReadAllBytes(ContraptionPath(directory));
		}
		finally
		{
			ExitProfilePath(previousProfilePath);
		}
	}

	public static byte[] LoadAndSaveContraption(string sourceDirectory, string destinationDirectory)
	{
		ContraptionDataset contraption = LoadContraption(sourceDirectory);
		string previousProfilePath = EnterProfilePath(destinationDirectory);
		try
		{
			WPFPrefs.SaveContraptionDataset(LevelName, contraption);
			return File.ReadAllBytes(ContraptionPath(destinationDirectory));
		}
		finally
		{
			ExitProfilePath(previousProfilePath);
		}
	}

	public static string[] ReadContraption(string directory)
	{
		ContraptionDataset contraption = LoadContraption(directory);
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
			// AchievementData still uses the current culture for progress (see its
			// Save()); the fixture is invariant so the golden file is stable.
			CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
			CultureInfo.CurrentUICulture = CultureInfo.InvariantCulture;

			byte[] progressPlainText = WriteProgressXml(Path.Combine(tempDirectory, "Progress.xml"));
			byte[] settingsPlainText = WriteSettingsXml(Path.Combine(tempDirectory, "Settings.xml"));
			byte[] achievementsFile = WriteAchievements(Path.Combine(tempDirectory, "Achievements.xml"));
			byte[] achievementsPlainText = Decrypt(AchievementKey, achievementsFile, 20);
			byte[] contraption = WriteContraption(tempDirectory);

			WriteFixture(fixtureDirectory, "Progress.xml.bytes", progressPlainText);
			WriteFixture(fixtureDirectory, "Progress.dat.bytes", Encrypt(ProgressKey, progressPlainText, true));
			WriteFixture(fixtureDirectory, "Progress.player-1.dat.bytes", Encrypt(PlayerKey, progressPlainText, true));
			WriteFixture(fixtureDirectory, "Settings.xml.bytes", settingsPlainText);
			WriteFixture(fixtureDirectory, "Achievements.xml.bytes", achievementsPlainText);
			WriteFixture(fixtureDirectory, "Achievements.dat.bytes", achievementsFile);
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

	private static AchievementData CreateAchievementData(string profileDirectory)
	{
		string previousProfilePath = EnterProfilePath(profileDirectory);
		try
		{
			// AddComponent runs Awake on an active object, and Awake would touch
			// WPFPrefs.PersistentDataPath. An inactive object defers Awake, and the
			// profile path override is a second guard in case that ever changes.
			GameObject gameObject = new GameObject("SaveCompatAchievementData");
			gameObject.SetActive(false);
			AchievementData data = gameObject.AddComponent<AchievementData>();
			SetField(data, "m_useEncryption", true);
			SetField(data, "m_crypto", new CryptoUtility(AchievementKey));
			SetField(data, "m_achievementData", new Dictionary<string, AchievementData.AchievementDataHolder>());
			return data;
		}
		finally
		{
			ExitProfilePath(previousProfilePath);
		}
	}

	private static void SeedAchievements(AchievementData data)
	{
		FieldInfo field = typeof(AchievementData).GetField("m_achievementData", BindingFlags.Instance | BindingFlags.NonPublic);
		Require(field != null, "AchievementData.m_achievementData was not found");
		var values = (Dictionary<string, AchievementData.AchievementDataHolder>)field.GetValue(data);
		values.Clear();
		values.Add("first_steps", new AchievementData.AchievementDataHolder
		{
			progress = 0.5,
			completed = true,
			synced = false
		});
		values.Add("star_collector", new AchievementData.AchievementDataHolder
		{
			progress = 12.0,
			completed = false,
			synced = true
		});
		values.Add("all_done", new AchievementData.AchievementDataHolder
		{
			progress = 1.25,
			completed = true,
			synced = true
		});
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
		string previousProfilePath = EnterProfilePath(directory);
		try
		{
			return WPFPrefs.LoadContraptionDataset(LevelName);
		}
		finally
		{
			ExitProfilePath(previousProfilePath);
		}
	}

	private static string ContraptionPath(string directory)
	{
		return Path.Combine(Path.Combine(directory, "contraptions"), WPFPrefs.ContraptionFileName(LevelName));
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

	private static void SetField(object target, string fieldName, object value)
	{
		FieldInfo field = target.GetType().GetField(fieldName, BindingFlags.Instance | BindingFlags.NonPublic);
		Require(field != null, target.GetType().Name + "." + fieldName + " was not found");
		field.SetValue(target, value);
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
