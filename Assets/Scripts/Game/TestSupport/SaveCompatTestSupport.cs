#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Parts;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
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
			data.SetFloat(SaveFixtureKeys.Volume, 0.5f);
			data.SetString(SaveFixtureKeys.Language, "en-US");
			data.SetBool(SaveFixtureKeys.Fullscreen, false);
			data.SetInt(SaveFixtureKeys.WindowWidth, 1920);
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

		public static string[] ReadContraptionPartTypeNames(string directory, string levelName)
		{
			ContraptionDataset contraption = LoadContraption(directory, levelName);
			var names = new string[contraption.ContraptionDatasetList.Count];
			for (int i = 0; i < names.Length; i++)
			{
				names[i] = ((BasePart.PartType)contraption.ContraptionDatasetList[i].partType).ToString();
			}
			return names;
		}

		// Loads a Progress.dat through SettingsData and installs it as
		// GameProgress.m_data. The tests then read it through GameProgress's public
		// accessors, so a key prefix change fails the test. This is setup only; no
		// test reads the internal dictionary.
		public static object LoadProgressForTest(string path)
		{
			FieldInfo field = typeof(GameProgress).GetField("m_data", BindingFlags.Static | BindingFlags.NonPublic);
			Require(field != null, "GameProgress.m_data was not found");
			object previous = field.GetValue(null);
			SettingsData data = new SettingsData(path, true, ProgressKey);
			data.Load();
			field.SetValue(null, data);
			return previous;
		}

		public static void RestoreProgress(object previous)
		{
			FieldInfo field = typeof(GameProgress).GetField("m_data", BindingFlags.Static | BindingFlags.NonPublic);
			Require(field != null, "GameProgress.m_data was not found");
			field.SetValue(null, previous);
		}

		// Writes timer data the way TimeManager.SaveTimers does, through
		// GameProgress, into an unencrypted file, and reads it back. Returns the
		// file and the dates read back for the two timers and a missing one, as
		// "<date>,<date>,<date>". The test passes the timer IDs and dates, so this
		// file adds no save keys to the namecheck snapshot.
		public static object[] WriteTimerProgressXml(string path, [SaveKey] string firstTimerId, int firstDate, [SaveKey] string secondTimerId, int secondDate, [SaveKey] string missingTimerId)
		{
			FieldInfo field = typeof(GameProgress).GetField("m_data", BindingFlags.Static | BindingFlags.NonPublic);
			Require(field != null, "GameProgress.m_data was not found");
			object previous = field.GetValue(null);
			SettingsData data = new SettingsData(path, false, string.Empty);
			field.SetValue(null, data);
			try
			{
				GameProgress.SetTimerIds(new string[] { firstTimerId, secondTimerId });
				GameProgress.SetTimerData(firstTimerId, firstDate);
				GameProgress.SetTimerData(secondTimerId, secondDate);
				Require(data.Save(), "Could not save timer progress to " + path);
				SettingsData reloaded = new SettingsData(path, false, string.Empty);
				reloaded.Load();
				field.SetValue(null, reloaded);
				string dates = GameProgress.GetTimerData(firstTimerId).ToString(CultureInfo.InvariantCulture)
					+ "," + GameProgress.GetTimerData(secondTimerId).ToString(CultureInfo.InvariantCulture)
					+ "," + GameProgress.GetTimerData(missingTimerId).ToString(CultureInfo.InvariantCulture);
				return new object[] { File.ReadAllBytes(path), dates };
			}
			finally
			{
				field.SetValue(null, previous);
			}
		}

		public static int ProgressInt([SaveKey] string key, int fallback)
		{
			return GameProgress.GetInt(key, fallback, GameProgress.Location.Local, null);
		}

		public static float ProgressFloat([SaveKey] string key, float fallback)
		{
			return GameProgress.GetFloat(key, fallback, GameProgress.Location.Local, null);
		}

		public static string ProgressString([SaveKey] string key, string fallback)
		{
			return GameProgress.GetString(key, fallback, GameProgress.Location.Local, null);
		}

		public static bool ProgressBool([SaveKey] string key, bool fallback)
		{
			return GameProgress.GetBool(key, fallback, GameProgress.Location.Local, null);
		}

		public static int ProgressSnoutCoins()
		{
			return GameProgress.SnoutCoinCount();
		}

		public static int ProgressScrap()
		{
			return GameProgress.ScrapCount();
		}

		public static int ProgressBlueprints()
		{
			return GameProgress.BluePrintCount();
		}

		public static int ProgressSuperGlue()
		{
			return GameProgress.SuperGlueCount();
		}

		public static int ProgressSuperMagnet()
		{
			return GameProgress.SuperMagnetCount();
		}

		public static int ProgressTurboCharge()
		{
			return GameProgress.TurboChargeCount();
		}

		public static int ProgressNightVision()
		{
			return GameProgress.NightVisionCount();
		}

		public static int ProgressSkulls()
		{
			return GameProgress.SecretSkullCount();
		}

		public static int ProgressStatues()
		{
			return GameProgress.SecretStatueCount();
		}

		public static bool ProgressLevelCompleted(string levelName)
		{
			return GameProgress.IsLevelCompleted(levelName);
		}

		public static bool ProgressChallengeCompleted(string levelName, int challengeNumber)
		{
			return GameProgress.IsChallengeCompleted(levelName, challengeNumber);
		}

		public static bool ProgressCollectedSnoutCoins(string levelName, int challengeNumber)
		{
			return GameProgress.HasCollectedSnoutCoins(levelName, challengeNumber);
		}

		public static bool ProgressEpisodeThreeStarred(string episode)
		{
			return GameProgress.IsEpisodeThreeStarred(episode);
		}

		public static float ProgressBestTime(string levelName)
		{
			return GameProgress.GetBestTime(levelName);
		}

		public static int ProgressSandboxStarCount(string levelName)
		{
			return GameProgress.SandboxStarCount(levelName);
		}

		public static int ProgressSandboxStarCollectCount(string levelName, string starName)
		{
			return GameProgress.GetSandboxStarCollectCount(levelName, starName);
		}

		public static bool ProgressHasPartBox(string levelName, string partBoxName)
		{
			return GameProgress.HasPartBox(levelName, partBoxName);
		}

		public static int ProgressSandboxPartCount(string partTypeName)
		{
			BasePart.PartType part = (BasePart.PartType)Enum.Parse(typeof(BasePart.PartType), partTypeName);
			return GameProgress.GetSandboxPartCount(part);
		}

		public static bool ProgressRaceLevelUnlocked(string identifier)
		{
			return GameProgress.GetRaceLevelUnlocked(identifier);
		}

		public static int ProgressRaceLevelUnlockedStars()
		{
			return GameProgress.GetRaceLevelUnlockedStars();
		}

		public static int ProgressLootcrateAmount(string crateTypeName)
		{
			LootCrateType crateType = (LootCrateType)Enum.Parse(typeof(LootCrateType), crateTypeName);
			return GameProgress.GetLootcrateAmount(crateType);
		}

		public static bool SettingsBool(string path, [SaveKey] string key, bool fallback)
		{
			SettingsData data = new SettingsData(path, false, string.Empty);
			data.Load();
			return data.GetBool(key, fallback);
		}

		public static float SettingsFloat(string path, [SaveKey] string key, float fallback)
		{
			SettingsData data = new SettingsData(path, false, string.Empty);
			data.Load();
			return data.GetFloat(key, fallback);
		}

		public static string SettingsString(string path, [SaveKey] string key, string fallback)
		{
			SettingsData data = new SettingsData(path, false, string.Empty);
			data.Load();
			return data.GetString(key, fallback);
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
			data.SetInt(ProgressKeys.GameProgressInitialized, 1);
			data.SetString(ProgressKeys.InstallVersion, "2.3.6");
			data.SetInt(SaveFixtureKeys.TotalStars, 42);
			data.SetFloat(SaveFixtureKeys.MusicVolume, 0.75f);
			data.SetBool(SaveFixtureKeys.SoundEnabled, true);
			data.SetString(SaveFixtureKeys.PlayerName, "Pig & <Friends>");
			data.SetString(SaveFixtureKeys.LastLevel, "1-3");
			data.SetInt(SaveFixtureKeys.NegativeValue, -7);
			data.SetFloat(SaveFixtureKeys.Ratio, 0.1f);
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

		// TestProfilePath comes first in WPFPrefs.PersistentDataPath, so no folder
		// another test left set (a Play mode test that failed before its
		// teardown, say) can take the contraption's place.
		private static string EnterProfilePath(string path)
		{
			string previous = WPFPrefs.TestProfilePath;
			WPFPrefs.TestProfilePath = path;
			return previous;
		}

		private static void ExitProfilePath(string previous)
		{
			WPFPrefs.TestProfilePath = previous;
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
}
#endif
