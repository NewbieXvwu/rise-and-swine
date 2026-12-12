using System.IO;
using NUnit.Framework;

namespace RiseAndSwine.SaveCompatTests
{
	/// <summary>Checks that saved contraptions decrypt, load and save byte for byte as the golden files.</summary>
	public sealed class SaveCompatContraptionTests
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
		public void GoldenContraptionDecryptsToPlaintext()
		{
			byte[] fileBytes = SaveCompatFixture.ReadFixture("Contraption.contraption.bytes");
			Assert.That(
				SaveCompatFixture.Decrypt(SaveCompatFixture.ContraptionKey, fileBytes, 0),
				Is.EqualTo(SaveCompatFixture.ReadFixture("Contraption.xml.bytes")),
				"The contraption file did not decrypt to the golden XML.");
		}

		[Test]
		public void EncryptingContraptionPlaintextReproducesGoldenFile()
		{
			byte[] plainText = SaveCompatFixture.ReadFixture("Contraption.xml.bytes");
			Assert.That(
				SaveCompatFixture.Encrypt(SaveCompatFixture.ContraptionKey, plainText, false),
				Is.EqualTo(SaveCompatFixture.ReadFixture("Contraption.contraption.bytes")),
				"AES output for contraptions changed.");
		}

		[Test]
		public void SaveReproducesGoldenContraptionFile()
		{
			Assert.That(
				SaveCompatFixture.WriteContraption(m_tempDirectory),
				Is.EqualTo(SaveCompatFixture.ReadFixture("Contraption.contraption.bytes")),
				"WPFPrefs.SaveContraptionDataset() no longer writes the golden bytes.");
		}

		[Test]
		public void LoadThenSaveReproducesGoldenContraptionFile()
		{
			string sourceDirectory = Path.Combine(m_tempDirectory, "source");
			string destinationDirectory = Path.Combine(m_tempDirectory, "destination");
			string contraptionsDirectory = Path.Combine(sourceDirectory, "contraptions");
			Directory.CreateDirectory(contraptionsDirectory);
			File.WriteAllBytes(
				Path.Combine(contraptionsDirectory, SaveCompatFixture.ContraptionFileName()),
				SaveCompatFixture.ReadFixture("Contraption.contraption.bytes"));

			Assert.That(
				SaveCompatFixture.LoadAndSaveContraption(sourceDirectory, destinationDirectory),
				Is.EqualTo(SaveCompatFixture.ReadFixture("Contraption.contraption.bytes")),
				"Loading and saving a contraption changed the file.");
		}

		[Test]
		public void LoadRestoresContraptionUnits()
		{
			string contraptionsDirectory = Path.Combine(m_tempDirectory, "contraptions");
			Directory.CreateDirectory(contraptionsDirectory);
			File.WriteAllBytes(
				Path.Combine(contraptionsDirectory, SaveCompatFixture.ContraptionFileName()),
				SaveCompatFixture.ReadFixture("Contraption.contraption.bytes"));

			Assert.That(
				SaveCompatFixture.ReadContraption(m_tempDirectory),
				Is.EqualTo(new[]
				{
					"3",
					"0,0,3,0,0,false",
					"1,0,7,2,1,true",
					"-1,2,12,0,2,false"
				}),
				"The contraption XML no longer deserializes to the golden units.");
		}
	}
}
