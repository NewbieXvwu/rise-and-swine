using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

/// <summary>Reads saves the retail game wrote.</summary>
// These fixtures were written by the retail Android 2.3.6 game, not by this
// checkout. The tests read representative values through GameProgress's public
// accessors (not its internal dictionary) and through SettingsData, so a key
// prefix or type change fails them.
public sealed class SaveCompatRetailTests
{
	private const string ManifestName = "RetailSaveManifest.txt";
	private const string ProgressFile = "RetailProgress.dat.bytes";
	private const string ProgressXml = "RetailProgress.xml.bytes";
	private const string ProgressBackup = "RetailProgress.dat.bak.bytes";
	private const string SettingsFile = "RetailSettings.xml.bytes";
	private const string SettingsBackup = "RetailSettings.xml.bak.bytes";
	private const string ContraptionFile = "RetailContraption.contraption.bytes";
	private const string ContraptionXml = "RetailContraption.xml.bytes";
	// Progress.dat starts with the SHA1 of the encrypted rest.
	private const int Sha1Length = 20;
	// A manifest line has at most this many '|'-separated fields.
	private const int ManifestFields = 5;
	private const float ValueTolerance = 0.0001f;
	// What the retail save holds (see RetailSaveManifest.txt).
	private const int RetailDataFormatVersion = 6;
	private const int Level21Stars = 3;
	private const float Level21BestTime = 12.34f;
	private const float Level01BestTime = 45.67f;
	private const int Episode6Level1Stars = 3;
	private const int RetailSnoutCoins = 1284;
	private const int RetailScrap = 592;
	private const int RetailBlueprints = 4;
	private const int RetailSuperMagnets = 4;
	private const int SandboxCartWheels = 4;
	private const int SandboxBalloons = 3;
	private const int RaceUnlockedStars = 12;
	private const float Race1BestTime = 88.8f;
	private const float RetailMusicVolume = 0.25f;

	private string m_tempDirectory;

	[SetUp]
	public void SetUp()
	{
		m_tempDirectory = SaveCompatFixture.CreateTempDirectory();
	}

	[TearDown]
	public void TearDown()
	{
		SaveCompatFixture.DeleteTempDirectory(m_tempDirectory);
	}

	[Test]
	public void RetailProgressDecryptsToGoldenPlaintext()
	{
		byte[] fileBytes = SaveCompatFixture.ReadFixture(ProgressFile);
		Assert.That(fileBytes.Length, Is.GreaterThan(Sha1Length));
		SaveCompatFixture.AssertSha1Prefix(fileBytes);
		Assert.That(
			SaveCompatFixture.Decrypt(SaveCompatFixture.ProgressKey, fileBytes, Sha1Length),
			Is.EqualTo(SaveCompatFixture.ReadFixture(ProgressXml)),
			"Retail Progress.dat did not decrypt to the checked-in plaintext.");
	}

	[Test]
	public void RetailProgressEncryptionReproducesOriginalFile()
	{
		Assert.That(
			SaveCompatFixture.Encrypt(
				SaveCompatFixture.ProgressKey,
				SaveCompatFixture.ReadFixture(ProgressXml),
				true),
			Is.EqualTo(SaveCompatFixture.ReadFixture(ProgressFile)),
			"Re-encrypting the retail Progress.xml no longer reproduces the retail file.");
	}

	[Test]
	public void RetailProgressPublicAccessorsMatchTheProbe()
	{
		object previous = SaveCompatFixture.LoadProgressForTest(WriteTemp(ProgressFile));
		try
		{
			AssertProgressValues();
		}
		finally
		{
			SaveCompatFixture.RestoreProgress(previous);
		}
	}

	[Test]
	public void RetailProgressLoadThenSaveKeepsThePublicValues()
	{
		string sourcePath = WriteTemp(ProgressFile);
		string destinationPath = Path.Combine(m_tempDirectory, "Progress-resaved.dat");
		SaveCompatFixture.LoadAndSaveProgress(sourcePath, destinationPath, SaveCompatFixture.ProgressKey);

		object previous = SaveCompatFixture.LoadProgressForTest(destinationPath);
		try
		{
			AssertProgressValues();
		}
		finally
		{
			SaveCompatFixture.RestoreProgress(previous);
		}
	}

	[Test]
	public void RetailProgressBackupIsUsedWhenThePrimaryIsCorrupt()
	{
		string primaryPath = Path.Combine(m_tempDirectory, "Progress.dat");
		File.WriteAllBytes(primaryPath, new byte[] { 0x00, 0x01, 0x02, 0x03 });
		File.WriteAllBytes(primaryPath + ".bak", SaveCompatFixture.ReadFixture(ProgressBackup));

		object previous = SaveCompatFixture.LoadProgressForTest(primaryPath);
		try
		{
			Assert.That(SaveCompatFixture.ProgressBool("GameProgress_initialized", false), Is.True);
			Assert.That(SaveCompatFixture.ProgressString("InstallVersion", string.Empty), Is.EqualTo("2.3.6"));
			Assert.That(SaveCompatFixture.ProgressInt("DataFormatVersion", -1), Is.EqualTo(RetailDataFormatVersion));
			Assert.That(SaveCompatFixture.ProgressInt("player_level", -1), Is.EqualTo(1));
			Assert.That(SaveCompatFixture.ProgressRaceLevelUnlocked("R-1"), Is.True);
			Assert.That(SaveCompatFixture.ProgressLevelCompleted("Level_21"), Is.False);
		}
		finally
		{
			SaveCompatFixture.RestoreProgress(previous);
		}
	}

	[Test]
	public void RetailSettingsMatchTheProbeValues()
	{
		string path = WriteTemp(SettingsFile);
		AssertSettingsValues(path);
	}

	[Test]
	public void RetailSettingsLoadThenSaveKeepsTheProbeValues()
	{
		string sourcePath = WriteTemp(SettingsFile);
		string destinationPath = Path.Combine(m_tempDirectory, "Settings-resaved.xml");
		SaveCompatFixture.LoadAndSaveSettingsXml(sourcePath, destinationPath);
		AssertSettingsValues(destinationPath);
	}

	[Test]
	public void RetailSettingsBackupIsUsedWhenThePrimaryIsCorrupt()
	{
		string primaryPath = Path.Combine(m_tempDirectory, "Settings.xml");
		File.WriteAllBytes(primaryPath, new byte[] { 0x00, 0x01, 0x02, 0x03 });
		File.WriteAllBytes(primaryPath + ".bak", SaveCompatFixture.ReadFixture(SettingsBackup));
		AssertSettingsValues(primaryPath);
	}

	[Test]
	public void RetailContraptionDecryptsAndRoundTrips()
	{
		RetailManifest manifest = RetailManifest.Load();
		byte[] fileBytes = SaveCompatFixture.ReadFixture(ContraptionFile);
		Assert.That(
			SaveCompatFixture.Decrypt(SaveCompatFixture.ContraptionKey, fileBytes, 0),
			Is.EqualTo(SaveCompatFixture.ReadFixture(ContraptionXml)),
			"Retail contraption did not decrypt to the checked-in XML.");
		Assert.That(
			SaveCompatFixture.Encrypt(SaveCompatFixture.ContraptionKey, SaveCompatFixture.ReadFixture(ContraptionXml), false),
			Is.EqualTo(fileBytes),
			"Re-encrypting the retail contraption XML no longer reproduces the retail file.");

		string sourceDirectory = Path.Combine(m_tempDirectory, "source");
		string contraptionsDirectory = Path.Combine(sourceDirectory, "contraptions");
		Directory.CreateDirectory(contraptionsDirectory);
		File.WriteAllBytes(Path.Combine(contraptionsDirectory, manifest.ContraptionFile), fileBytes);

		Assert.That(
			SaveCompatFixture.ReadContraptionPartTypeNames(sourceDirectory, manifest.ContraptionLevel),
			Is.EqualTo(new[] { "Pig", "WoodenFrame", "CartWheel", "Balloon", "Engine" }),
			"The retail contraption's partType integers no longer map to the expected BasePart.PartType members.");

		// Retail Unity 2017 wrote the XmlSerializer namespace declarations as
		// xsi then xsd; current Mono writes xsd then xsi. The declaration order
		// is not part of the contraption data, so compare the units and the
		// enum member names the serializer restores.
		string destinationDirectory = Path.Combine(m_tempDirectory, "destination");
		SaveCompatFixture.LoadAndSaveContraption(
			sourceDirectory,
			destinationDirectory,
			manifest.ContraptionLevel);
		Assert.That(
			SaveCompatFixture.ReadContraptionPartTypeNames(destinationDirectory, manifest.ContraptionLevel),
			Is.EqualTo(new[] { "Pig", "WoodenFrame", "CartWheel", "Balloon", "Engine" }),
			"Loading and saving the retail contraption changed its part types.");
	}

	[Test]
	public void RetailCakeRacePersonalBestSurvivesLoadAndSave()
	{
		RetailManifest manifest = RetailManifest.Load();
		Assert.That(manifest.CakeRaceJson, Is.Not.Null, "The retail manifest has no cake race row.");

		string sourcePath = WriteTemp(ProgressFile);
		string destinationPath = Path.Combine(m_tempDirectory, "Progress-cake-resaved.dat");
		SaveCompatFixture.LoadAndSaveProgress(sourcePath, destinationPath, SaveCompatFixture.ProgressKey);

		object previous = SaveCompatFixture.LoadProgressForTest(destinationPath);
		try
		{
			Assert.That(
				SaveCompatFixture.ProgressString("cake_race_track_0_pb_replay", string.Empty),
				Is.EqualTo(manifest.CakeRaceJson),
				"The cake race personal best JSON changed during load and save.");
		}
		finally
		{
			SaveCompatFixture.RestoreProgress(previous);
		}
	}

	[Test]
	public void RetailPlayerPrefsXmlHasRealRetailKeys()
	{
		XDocument document = XDocument.Parse(SaveCompatFixture.ReadFixtureText("RetailPlayerPrefs.xml.bytes"));
		Assert.That(document.Root.Name.LocalName, Is.EqualTo("map"));
		Assert.That(
			document.Root.Elements("string").Any(e => e.Attribute("name")?.Value == "unity.player_session_count"),
			Is.True,
			"The retail PlayerPrefs file has no Unity session count.");
		Assert.That(
			document.Root.Elements("int").Any(e => e.Attribute("name")?.Value == "Screenmanager%20Is%20Fullscreen%20mode"),
			Is.True,
			"The retail PlayerPrefs file has no screen-manager key.");
	}

	[Test]
	public void RetailFixtureHashesMatchTheManifest()
	{
		RetailManifest manifest = RetailManifest.Load();
		Assert.That(manifest.Files.Count, Is.GreaterThan(0), "The manifest has no file hashes.");
		foreach (KeyValuePair<string, string> file in manifest.Files)
		{
			Assert.That(
				SaveCompatFixture.Sha256Hex(SaveCompatFixture.ReadFixture(file.Key)),
				Is.EqualTo(file.Value),
				"The checked-in retail fixture " + file.Key + " does not match the captured SHA-256.");
		}
	}

	private void AssertProgressValues()
	{
		Assert.That(SaveCompatFixture.ProgressLevelCompleted("Level_21"), Is.True);
		Assert.That(SaveCompatFixture.ProgressInt("Level_21_stars", 0), Is.EqualTo(Level21Stars));
		Assert.That(SaveCompatFixture.ProgressBestTime("Level_21"), Is.EqualTo(Level21BestTime).Within(ValueTolerance));
		Assert.That(SaveCompatFixture.ProgressChallengeCompleted("Level_21", 0), Is.True);
		Assert.That(SaveCompatFixture.ProgressCollectedSnoutCoins("Level_21", 0), Is.False);
		Assert.That(SaveCompatFixture.ProgressChallengeCompleted("Level_21", 1), Is.True);
		Assert.That(SaveCompatFixture.ProgressCollectedSnoutCoins("Level_21", 1), Is.True);

		Assert.That(SaveCompatFixture.ProgressLevelCompleted("Level_01"), Is.True);
		Assert.That(SaveCompatFixture.ProgressInt("Level_01_stars", 0), Is.EqualTo(2));
		Assert.That(SaveCompatFixture.ProgressBestTime("Level_01"), Is.EqualTo(Level01BestTime).Within(ValueTolerance));
		Assert.That(SaveCompatFixture.ProgressInt("scenario_69_stars", 0), Is.EqualTo(1));
		Assert.That(SaveCompatFixture.ProgressInt("episode_6_level_1_stars", 0), Is.EqualTo(Episode6Level1Stars));
		Assert.That(SaveCompatFixture.ProgressEpisodeThreeStarred("Episode1LevelSelection"), Is.True);

		Assert.That(SaveCompatFixture.ProgressSnoutCoins(), Is.EqualTo(RetailSnoutCoins));
		Assert.That(SaveCompatFixture.ProgressScrap(), Is.EqualTo(RetailScrap));
		Assert.That(SaveCompatFixture.ProgressBlueprints(), Is.EqualTo(RetailBlueprints));
		Assert.That(SaveCompatFixture.ProgressSuperGlue(), Is.EqualTo(2));
		Assert.That(SaveCompatFixture.ProgressSuperMagnet(), Is.EqualTo(RetailSuperMagnets));
		Assert.That(SaveCompatFixture.ProgressTurboCharge(), Is.EqualTo(1));
		Assert.That(SaveCompatFixture.ProgressNightVision(), Is.EqualTo(2));
		Assert.That(SaveCompatFixture.ProgressSkulls(), Is.EqualTo(2));
		Assert.That(SaveCompatFixture.ProgressStatues(), Is.EqualTo(1));

		Assert.That(SaveCompatFixture.ProgressBool("sandbox_unlocked_S-1", false), Is.True);
		Assert.That(SaveCompatFixture.ProgressSandboxStarCount("S-1"), Is.EqualTo(2));
		Assert.That(SaveCompatFixture.ProgressSandboxStarCollectCount("S-1", "star_1"), Is.EqualTo(2));
		Assert.That(SaveCompatFixture.ProgressSandboxStarCollectCount("S-1", "star_2"), Is.EqualTo(1));
		Assert.That(SaveCompatFixture.ProgressHasPartBox("S-1", "box_1"), Is.True);
		Assert.That(SaveCompatFixture.ProgressSandboxPartCount("Engine"), Is.EqualTo(2));
		Assert.That(SaveCompatFixture.ProgressSandboxPartCount("CartWheel"), Is.EqualTo(SandboxCartWheels));
		Assert.That(SaveCompatFixture.ProgressSandboxPartCount("Balloon"), Is.EqualTo(SandboxBalloons));

		Assert.That(SaveCompatFixture.ProgressRaceLevelUnlocked("R-1"), Is.True);
		Assert.That(SaveCompatFixture.ProgressRaceLevelUnlockedStars(), Is.EqualTo(RaceUnlockedStars));
		Assert.That(SaveCompatFixture.ProgressBestTime("R-1"), Is.EqualTo(Race1BestTime).Within(ValueTolerance));
		Assert.That(SaveCompatFixture.ProgressLootcrateAmount("Wood"), Is.EqualTo(1));
	}

	private static void AssertSettingsValues(string path)
	{
		Assert.That(SaveCompatFixture.SettingsBool(path, "AudioMuted", false), Is.True);
		Assert.That(SaveCompatFixture.SettingsFloat(path, "MusicVolume", -1f), Is.EqualTo(RetailMusicVolume).Within(ValueTolerance));
		Assert.That(SaveCompatFixture.SettingsString(path, "locale", string.Empty), Is.EqualTo("de-DE"));
	}

	private string WriteTemp(string fixtureName)
	{
		string path = Path.Combine(m_tempDirectory, fixtureName);
		File.WriteAllBytes(path, SaveCompatFixture.ReadFixture(fixtureName));
		return path;
	}

	private sealed class RetailManifest
	{
		public readonly Dictionary<string, string> Files = new Dictionary<string, string>();
		public string ContraptionLevel;
		public string ContraptionFile;
		public string CakeRaceJson;

		public static RetailManifest Load()
		{
			var manifest = new RetailManifest();
			foreach (string rawLine in SaveCompatFixture.ReadFixtureText(ManifestName).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries))
			{
				string line = rawLine.TrimEnd('\r');
				if (line.Length == 0)
				{
					continue;
				}
				string[] parts = line.Split(new[] { '|' }, ManifestFields);
				switch (parts[0])
				{
					case "contraption":
						manifest.ContraptionLevel = parts[1];
						manifest.ContraptionFile = parts[2];
						break;
					case "cake":
						manifest.CakeRaceJson = parts[2];
						break;
					case "file":
						manifest.Files[parts[1]] = parts[2];
						break;
				}
			}
			return manifest;
		}
	}
}
