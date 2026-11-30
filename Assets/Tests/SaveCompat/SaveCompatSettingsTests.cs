using System.IO;
using NUnit.Framework;

public sealed class SaveCompatSettingsTests
{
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
	public void EncryptedProgressFileDecryptsToGoldenPlaintext()
	{
		byte[] fileBytes = SaveCompatFixture.ReadFixture("Progress.dat.bytes");
		byte[] plainText = SaveCompatFixture.ReadFixture("Progress.xml.bytes");

		SaveCompatFixture.AssertSha1Prefix(fileBytes);
		Assert.That(
			SaveCompatFixture.Decrypt(SaveCompatFixture.ProgressKey, fileBytes, 20),
			Is.EqualTo(plainText),
			"Progress.dat did not decrypt to the golden plaintext.");
	}

	[Test]
	public void EncryptingProgressPlaintextReproducesGoldenFile()
	{
		byte[] plainText = SaveCompatFixture.ReadFixture("Progress.xml.bytes");
		Assert.That(
			SaveCompatFixture.Encrypt(SaveCompatFixture.ProgressKey, plainText, true),
			Is.EqualTo(SaveCompatFixture.ReadFixture("Progress.dat.bytes")),
			"AES output for Progress.dat changed.");
	}

	[Test]
	public void PerPlayerProgressKeyReproducesGoldenFile()
	{
		byte[] plainText = SaveCompatFixture.ReadFixture("Progress.xml.bytes");
		Assert.That(
			SaveCompatFixture.Encrypt(SaveCompatFixture.PlayerKey, plainText, true),
			Is.EqualTo(SaveCompatFixture.ReadFixture("Progress.player-1.dat.bytes")),
			"The per-player Progress_<id>.dat key derivation changed.");
	}

	[Test]
	public void SaveReproducesGoldenProgressFile()
	{
		string path = Path.Combine(m_tempDirectory, "Progress.dat");
		Assert.That(
			SaveCompatFixture.WriteProgressSettings(path, SaveCompatFixture.ProgressKey),
			Is.EqualTo(SaveCompatFixture.ReadFixture("Progress.dat.bytes")),
			"SettingsData.Save() no longer writes the golden Progress.dat bytes.");
	}

	[Test]
	public void SaveWithPlayerKeyReproducesGoldenProgressFile()
	{
		string path = Path.Combine(m_tempDirectory, "Progress_player-1.dat");
		Assert.That(
			SaveCompatFixture.WriteProgressSettings(path, SaveCompatFixture.PlayerKey),
			Is.EqualTo(SaveCompatFixture.ReadFixture("Progress.player-1.dat.bytes")),
			"SettingsData.Save() no longer writes the golden per-player Progress_<id>.dat bytes.");
	}

	[Test]
	public void LoadThenSaveReproducesGoldenProgressFile()
	{
		string sourcePath = Path.Combine(m_tempDirectory, "source.dat");
		string destinationPath = Path.Combine(m_tempDirectory, "destination.dat");
		File.WriteAllBytes(sourcePath, SaveCompatFixture.ReadFixture("Progress.dat.bytes"));

		Assert.That(
			SaveCompatFixture.LoadAndSaveProgress(sourcePath, destinationPath, SaveCompatFixture.ProgressKey),
			Is.EqualTo(SaveCompatFixture.ReadFixture("Progress.dat.bytes")),
			"Loading and saving Progress.dat changed the file.");
	}

	[TestCase("de-DE")]
	[TestCase("fr-FR")]
	public void SaveAndLoadAreIndependentOfCurrentCulture(string cultureName)
	{
		SaveCompatFixture.WithCulture(cultureName, () =>
		{
			string savedPath = Path.Combine(m_tempDirectory, "Progress-" + cultureName + ".dat");
			byte[] saved = SaveCompatFixture.WriteProgressSettings(savedPath, SaveCompatFixture.ProgressKey);
			Assert.That(
				saved,
				Is.EqualTo(SaveCompatFixture.ReadFixture("Progress.dat.bytes")),
				"SettingsData number formatting depends on the current culture under " + cultureName + ".");

			string resavedPath = Path.Combine(m_tempDirectory, "Progress-" + cultureName + "-resaved.dat");
			Assert.That(
				SaveCompatFixture.LoadAndSaveProgress(savedPath, resavedPath, SaveCompatFixture.ProgressKey),
				Is.EqualTo(SaveCompatFixture.ReadFixture("Progress.dat.bytes")),
				"Loading and saving Progress.dat depends on the current culture under " + cultureName + ".");
		});
	}

	[Test]
	public void UnencryptedSettingsSaveReproducesGoldenFile()
	{
		string path = Path.Combine(m_tempDirectory, "Settings.xml");
		Assert.That(
			SaveCompatFixture.WriteSettingsXml(path),
			Is.EqualTo(SaveCompatFixture.ReadFixture("Settings.xml.bytes")),
			"SettingsData.Save() no longer writes the golden unencrypted Settings.xml bytes.");
	}

	[Test]
	public void UnencryptedSettingsLoadThenSaveReproducesGoldenFile()
	{
		string sourcePath = Path.Combine(m_tempDirectory, "Settings-source.xml");
		string destinationPath = Path.Combine(m_tempDirectory, "Settings-destination.xml");
		File.WriteAllBytes(sourcePath, SaveCompatFixture.ReadFixture("Settings.xml.bytes"));

		Assert.That(
			SaveCompatFixture.LoadAndSaveSettingsXml(sourcePath, destinationPath),
			Is.EqualTo(SaveCompatFixture.ReadFixture("Settings.xml.bytes")),
			"Loading and saving Settings.xml changed the file.");
	}
}
