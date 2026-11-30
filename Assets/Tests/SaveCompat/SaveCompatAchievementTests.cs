using System.IO;
using NUnit.Framework;

public sealed class SaveCompatAchievementTests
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
	public void EncryptedAchievementsFileDecryptsToGoldenPlaintext()
	{
		byte[] fileBytes = SaveCompatFixture.ReadFixture("Achievements.dat.bytes");
		byte[] plainText = SaveCompatFixture.ReadFixture("Achievements.xml.bytes");

		SaveCompatFixture.AssertSha1Prefix(fileBytes);
		Assert.That(
			SaveCompatFixture.Decrypt(SaveCompatFixture.AchievementKey, fileBytes, 20),
			Is.EqualTo(plainText),
			"Achievements.xml did not decrypt to the golden plaintext.");
	}

	[Test]
	public void EncryptingAchievementsPlaintextReproducesGoldenFile()
	{
		byte[] plainText = SaveCompatFixture.ReadFixture("Achievements.xml.bytes");
		Assert.That(
			SaveCompatFixture.Encrypt(SaveCompatFixture.AchievementKey, plainText, true),
			Is.EqualTo(SaveCompatFixture.ReadFixture("Achievements.dat.bytes")),
			"AES output for Achievements.xml changed.");
	}

	[Test]
	public void SaveReproducesGoldenAchievementsFile()
	{
		string path = Path.Combine(m_tempDirectory, "Achievements.xml");
		byte[] actual = null;
		SaveCompatFixture.WithInvariantCulture(() =>
		{
			actual = SaveCompatFixture.WriteAchievements(path);
		});

		Assert.That(
			actual,
			Is.EqualTo(SaveCompatFixture.ReadFixture("Achievements.dat.bytes")),
			"AchievementData.Save() no longer writes the golden Achievements.xml bytes.");
	}

	[Test]
	public void LoadThenSaveReproducesGoldenAchievementsFile()
	{
		string sourcePath = Path.Combine(m_tempDirectory, "source.xml");
		string destinationPath = Path.Combine(m_tempDirectory, "destination.xml");
		File.WriteAllBytes(sourcePath, SaveCompatFixture.ReadFixture("Achievements.dat.bytes"));

		byte[] actual = null;
		SaveCompatFixture.WithInvariantCulture(() =>
		{
			actual = SaveCompatFixture.LoadAndSaveAchievements(sourcePath, destinationPath);
		});

		Assert.That(
			actual,
			Is.EqualTo(SaveCompatFixture.ReadFixture("Achievements.dat.bytes")),
			"Loading and saving Achievements.xml changed the file.");
	}

	// Known issue from the save-data audit: AchievementData writes progress with
	// double.ToString() and reads it with the current culture, unlike the now
	// invariant SettingsData. That changes the bytes, so this test pins the
	// dependence and keeps the golden fixture invariant-only. If AchievementData
	// is made invariant, delete this test and regenerate the fixtures.
	[Test]
	public void AchievementProgressFormattingDependsOnCurrentCulture()
	{
		byte[] invariantBytes = null;
		SaveCompatFixture.WithInvariantCulture(() =>
		{
			invariantBytes = SaveCompatFixture.WriteAchievements(Path.Combine(m_tempDirectory, "invariant.xml"));
		});

		byte[] germanBytes = null;
		SaveCompatFixture.WithCulture("de-DE", () =>
		{
			germanBytes = SaveCompatFixture.WriteAchievements(Path.Combine(m_tempDirectory, "german.xml"));
		});

		Assert.That(invariantBytes, Is.Not.Null);
		Assert.That(
			germanBytes,
			Is.Not.EqualTo(invariantBytes),
			"AchievementData.progress started using invariant formatting; update this test and the fixture.");
	}
}
