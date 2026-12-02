using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using NUnit.Framework;

// These fixtures were written by the retail Android 2.3.6 game, not by this
// checkout. The probe's text manifest records the values it asked the game to
// save; the tests check that the current save readers recover exactly those
// values and that the encrypted carriers still decrypt and re-encrypt.
public sealed class SaveCompatRetailTests
{
	private const string ManifestName = "RetailSaveManifest.txt";
	private const string ProgressFile = "RetailProgress.dat.bytes";
	private const string ProgressXml = "RetailProgress.xml.bytes";
	private const string SettingsFile = "RetailSettings.xml.bytes";
	private const string ContraptionFile = "RetailContraption.contraption.bytes";
	private const string ContraptionXml = "RetailContraption.xml.bytes";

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
		Assert.That(fileBytes.Length, Is.GreaterThan(20));
		SaveCompatFixture.AssertSha1Prefix(fileBytes);
		Assert.That(
			SaveCompatFixture.Decrypt(SaveCompatFixture.ProgressKey, fileBytes, 20),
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
	public void RetailProgressContainsTheProbeValues()
	{
		RetailManifest manifest = RetailManifest.Load();
		string path = WriteTemp(ProgressFile);
		AssertSettingsValues(
			manifest.Progress,
			SaveCompatFixture.SnapshotSettings(path, true, SaveCompatFixture.ProgressKey),
			"Progress.dat");
	}

	[Test]
	public void RetailProgressLoadThenSaveKeepsEveryRecordedValue()
	{
		RetailManifest manifest = RetailManifest.Load();
		string sourcePath = WriteTemp(ProgressFile);
		string destinationPath = Path.Combine(m_tempDirectory, "Progress-resaved.dat");
		SaveCompatFixture.LoadAndSaveProgress(sourcePath, destinationPath, SaveCompatFixture.ProgressKey);

		AssertSettingsValues(
			manifest.Progress,
			SaveCompatFixture.SnapshotSettings(destinationPath, true, SaveCompatFixture.ProgressKey),
			"resaved Progress.dat");
	}

	[Test]
	public void RetailSettingsContainsTheProbeValues()
	{
		RetailManifest manifest = RetailManifest.Load();
		string path = WriteTemp(SettingsFile);
		AssertSettingsValues(
			manifest.Settings,
			SaveCompatFixture.SnapshotSettings(path, false, string.Empty),
			"Settings.xml");
	}

	[Test]
	public void RetailSettingsLoadThenSaveKeepsEveryRecordedValue()
	{
		RetailManifest manifest = RetailManifest.Load();
		string sourcePath = WriteTemp(SettingsFile);
		string destinationPath = Path.Combine(m_tempDirectory, "Settings-resaved.xml");
		SaveCompatFixture.LoadAndSaveSettingsXml(sourcePath, destinationPath);

		AssertSettingsValues(
			manifest.Settings,
			SaveCompatFixture.SnapshotSettings(destinationPath, false, string.Empty),
			"resaved Settings.xml");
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
			SaveCompatFixture.ReadContraption(sourceDirectory, manifest.ContraptionLevel),
			Is.EqualTo(new[]
			{
				"5",
				"0,0,10,0,0,false",
				"1,0,5,0,0,false",
				"2,0,7,0,0,false",
				"0,1,1,0,0,false",
				"-1,1,16,0,1,true"
			}),
			"The retail contraption XML no longer deserializes to the recorded units.");

		// Retail Unity 2017 wrote the XmlSerializer namespace declarations as
		// xsi then xsd; the current Mono writes xsd then xsi. The declaration
		// order is not part of the contraption data, so compare the units the
		// serializer restores instead of the namespace line.
		string destinationDirectory = Path.Combine(m_tempDirectory, "destination");
		SaveCompatFixture.LoadAndSaveContraption(
			sourceDirectory,
			destinationDirectory,
			manifest.ContraptionLevel);
		Assert.That(
			SaveCompatFixture.ReadContraption(destinationDirectory, manifest.ContraptionLevel),
			Is.EqualTo(new[]
			{
				"5",
				"0,0,10,0,0,false",
				"1,0,5,0,0,false",
				"2,0,7,0,0,false",
				"0,1,1,0,0,false",
				"-1,1,16,0,1,true"
			}),
			"Loading and saving the retail contraption changed its units.");
	}

	[Test]
	public void RetailCakeRacePersonalBestIsStoredAsTheProbeWroteIt()
	{
		RetailManifest manifest = RetailManifest.Load();
		Assert.That(manifest.CakeRaceJson, Is.Not.Null, "The retail manifest has no cake race row.");

		string path = WriteTemp(ProgressFile);
		Dictionary<string, string[]> values = Rows(
			SaveCompatFixture.SnapshotSettings(path, true, SaveCompatFixture.ProgressKey));
		Assert.That(values.ContainsKey("cake_race_track_0_pb_replay"), Is.True);
		Assert.That(values["cake_race_track_0_pb_replay"][0], Is.EqualTo("String"));
		Assert.That(
			values["cake_race_track_0_pb_replay"][1],
			Is.EqualTo(manifest.CakeRaceJson),
			"The cake race personal best string changed.");
	}

	[Test]
	public void RetailPlayerPrefsXmlIsWellFormed()
	{
		XDocument document = XDocument.Parse(SaveCompatFixture.ReadFixtureText("RetailPlayerPrefs.xml.bytes"));
		Assert.That(document.Root.Name.LocalName, Is.EqualTo("map"));
		Assert.That(document.Root.Elements("string").Any(), Is.True, "The retail PlayerPrefs file has no string values.");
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

	private string WriteTemp(string fixtureName)
	{
		string path = Path.Combine(m_tempDirectory, fixtureName);
		File.WriteAllBytes(path, SaveCompatFixture.ReadFixture(fixtureName));
		return path;
	}

	private static void AssertSettingsValues(List<string[]> expected, string[] actualRows, string what)
	{
		Dictionary<string, string[]> actual = Rows(actualRows);
		foreach (string[] row in expected)
		{
			string key = row[1];
			string type = row[2];
			string value = row[3];
			Assert.That(actual.ContainsKey(key), Is.True, what + " is missing " + key);
			Assert.That(actual[key][0], Is.EqualTo(type), what + " changed the type of " + key);
			string actualValue = actual[key][1];
			switch (type)
			{
				case "Single":
					Assert.That(
						float.Parse(actualValue, CultureInfo.InvariantCulture),
						Is.EqualTo(float.Parse(value, CultureInfo.InvariantCulture)).Within(0.000001f),
						what + " changed " + key);
					break;
				case "Boolean":
					Assert.That(bool.Parse(actualValue), Is.EqualTo(bool.Parse(value)), what + " changed " + key);
					break;
				default:
					Assert.That(actualValue, Is.EqualTo(value), what + " changed " + key);
					break;
			}
		}
	}

	private static Dictionary<string, string[]> Rows(string[] rows)
	{
		var values = new Dictionary<string, string[]>();
		foreach (string row in rows)
		{
			string[] parts = row.Split(new[] { '|' }, 3);
			values[parts[0]] = new[] { parts[1], parts.Length > 2 ? parts[2] : string.Empty };
		}
		return values;
	}

	private sealed class RetailManifest
	{
		public readonly List<string[]> Progress = new List<string[]>();
		public readonly List<string[]> Settings = new List<string[]>();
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
				string[] parts = line.Split(new[] { '|' }, 5);
				switch (parts[0])
				{
					case "progress":
						manifest.Progress.Add(parts);
						break;
					case "settings":
						manifest.Settings.Add(parts);
						break;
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
