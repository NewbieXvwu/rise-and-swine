using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using RiseAndSwine.ModLoader;

namespace RiseAndSwine.ModLoaderTests
{
	/// <summary>
	/// EditMode tests covering <see cref="ModProfileStore" /> validation, active profile
	/// pointers, blank and vanilla-copy profile creation, crash markers, and
	/// <c>profiles/.blocked/</c> scratch management inside isolated temporary folders.
	/// </summary>
	public sealed class ModProfileStoreTests
	{
		private const int DepthOverLimit = 9;
		private const int ManifestBytesOverLimit = ModManifest.MaxManifestBytes + 1;
		private const int NameLengthOverLimit = ModProfileConfig.MaxProfileNameLength + 1;
		private const int UnsupportedFormatVersion = 99;
		private const byte InvalidUtf8Byte = 0xFF;

		private ModLoaderTestTempDir m_temp;

		[SetUp]
		public void SetUp()
		{
			m_temp = new ModLoaderTestTempDir();
		}

		[TearDown]
		public void TearDown()
		{
			if (m_temp != null)
			{
				m_temp.Dispose();
				m_temp = null;
			}
		}

		[Test]
		public void AbsentActiveProfileReturnsAbsentWithoutCreatingDirectories()
		{
			string cleanRoot = Path.Combine(m_temp.RootPath, "clean_vanilla");
			Directory.CreateDirectory(cleanRoot);

			var log = new RecordingModLog();
			ModActiveProfileReadResult result = ModProfileStore.ReadActiveProfile(cleanRoot, log);

			Assert.That(result.Exists, Is.False);
			Assert.That(result.IsSuccess, Is.False);
			Assert.That(Directory.Exists(ModProfileStore.GetProfilesDirectory(cleanRoot)), Is.False);
			Assert.That(Directory.Exists(ModProfileStore.GetModsDirectory(cleanRoot)), Is.False);
			Assert.That(log.Errors, Is.Empty);
			Assert.That(log.Warnings, Is.Empty);
		}

		[Test]
		public void ValidActiveProfileReadsNameAndWarnsOnUnknownFields()
		{
			m_temp.WriteFile(
				"profiles/active.json",
				"{\"format\":1,\"profile\":\"alpha\",\"extraField\":\"ignored\"}\n");
			var log = new RecordingModLog();

			ModActiveProfileReadResult result = ModProfileStore.ReadActiveProfile(m_temp.RootPath, log);

			Assert.That(result.Exists, Is.True);
			Assert.That(result.IsSuccess, Is.True);
			Assert.That(result.Record.Format, Is.EqualTo(1));
			Assert.That(result.Record.ProfileName, Is.EqualTo("alpha"));
			Assert.That(result.Warnings.Count, Is.EqualTo(1));
			Assert.That(log.Warnings.Count, Is.EqualTo(1));
		}

		[Test]
		public void ActiveProfileRejectsBadFormatJsonDepthSizeEncodingAndNames()
		{
			var log = new RecordingModLog();

			m_temp.WriteFile("profiles/active.json", "{\"format\":99,\"profile\":\"alpha\"}\n");
			ModActiveProfileReadResult futureFormat = ModProfileStore.ReadActiveProfile(m_temp.RootPath, log);
			Assert.That(futureFormat.Exists, Is.True);
			Assert.That(futureFormat.IsSuccess, Is.False);
			Assert.That(futureFormat.BlockReason, Is.EqualTo(ModSessionBlockReason.ActiveProfileFormatTooNew));

			m_temp.WriteFile("profiles/active.json", "{\"format\":0,\"profile\":\"alpha\"}\n");
			Assert.That(ModProfileStore.ReadActiveProfile(m_temp.RootPath, log).BlockReason, Is.EqualTo(ModSessionBlockReason.InvalidActiveProfile));

			m_temp.WriteFile("profiles/active.json", "[]\n");
			Assert.That(ModProfileStore.ReadActiveProfile(m_temp.RootPath, log).BlockReason, Is.EqualTo(ModSessionBlockReason.InvalidActiveProfile));

			m_temp.WriteFile("profiles/active.json", "{not-json\n");
			Assert.That(ModProfileStore.ReadActiveProfile(m_temp.RootPath, log).BlockReason, Is.EqualTo(ModSessionBlockReason.InvalidActiveProfile));

			string nested = BuildNestedJson(DepthOverLimit);
			m_temp.WriteFile("profiles/active.json", nested);
			Assert.That(ModProfileStore.ReadActiveProfile(m_temp.RootPath, log).BlockReason, Is.EqualTo(ModSessionBlockReason.InvalidActiveProfile));

			string oversized = new string(' ', ManifestBytesOverLimit);
			m_temp.WriteFile("profiles/active.json", "{\"format\":1,\"profile\":\"alpha\"}" + oversized);
			Assert.That(ModProfileStore.ReadActiveProfile(m_temp.RootPath, log).BlockReason, Is.EqualTo(ModSessionBlockReason.InvalidActiveProfile));

			string activePath = ModProfileStore.GetActiveProfilePath(m_temp.RootPath);
			byte[] prefix = Encoding.UTF8.GetBytes("{\"format\":1,\"profile\":\"");
			byte[] suffix = Encoding.UTF8.GetBytes("\"}");
			var invalidUtf8 = new List<byte>(prefix.Length + suffix.Length + 1);
			invalidUtf8.AddRange(prefix);
			invalidUtf8.Add(InvalidUtf8Byte);
			invalidUtf8.AddRange(suffix);
			File.WriteAllBytes(activePath, invalidUtf8.ToArray());
			Assert.That(ModProfileStore.ReadActiveProfile(m_temp.RootPath, log).BlockReason, Is.EqualTo(ModSessionBlockReason.InvalidActiveProfile));
		}

		[Test]
		public void ProfileNameValidationRejectsTraversalHiddenReservedAndOversizedNames()
		{
			Assert.That(ModProfileStore.TryValidateProfileName(null, out _), Is.False);
			Assert.That(ModProfileStore.TryValidateProfileName(string.Empty, out _), Is.False);
			Assert.That(ModProfileStore.TryValidateProfileName(".", out _), Is.False);
			Assert.That(ModProfileStore.TryValidateProfileName("..", out _), Is.False);
			Assert.That(ModProfileStore.TryValidateProfileName(".blocked", out _), Is.False);
			Assert.That(ModProfileStore.TryValidateProfileName(".hidden", out _), Is.False);
			Assert.That(ModProfileStore.TryValidateProfileName("active.json", out _), Is.False);
			Assert.That(ModProfileStore.TryValidateProfileName("a/b", out _), Is.False);
			Assert.That(ModProfileStore.TryValidateProfileName("a\\b", out _), Is.False);
			Assert.That(ModProfileStore.TryValidateProfileName("a:b", out _), Is.False);
			Assert.That(ModProfileStore.TryValidateProfileName(" alpha", out _), Is.False);
			Assert.That(ModProfileStore.TryValidateProfileName("alpha ", out _), Is.False);
			Assert.That(ModProfileStore.TryValidateProfileName(new string('a', NameLengthOverLimit), out _), Is.False);
			Assert.That(ModProfileStore.TryValidateProfileName("alpha_1-beta", out _), Is.True);
		}

		[Test]
		public void CreateBlankProfileCopiesSettingsAndBackupsOnly()
		{
			byte[] settingsBytes = Encoding.UTF8.GetBytes("<SettingsData>main</SettingsData>\n");
			byte[] settingsBakBytes = Encoding.UTF8.GetBytes("<SettingsData>bak</SettingsData>\n");
			byte[] settingsBak2Bytes = Encoding.UTF8.GetBytes("<SettingsData>bak2</SettingsData>\n");
			byte[] progressBytes = { 1, 2, 1, 0 };

			WriteBytes(Path.Combine(m_temp.RootPath, "Settings.xml"), settingsBytes);
			WriteBytes(Path.Combine(m_temp.RootPath, "Settings.xml.bak"), settingsBakBytes);
			WriteBytes(Path.Combine(m_temp.RootPath, "Settings.xml.bak2"), settingsBak2Bytes);
			WriteBytes(Path.Combine(m_temp.RootPath, "Progress.dat"), progressBytes);
			WriteBytes(Path.Combine(m_temp.RootPath, "Progress_slot1.dat"), progressBytes);
			WriteBytes(Path.Combine(m_temp.RootPath, "contraptions", "Level_01", "cart.xml"), Encoding.UTF8.GetBytes("<cart />"));

			ModProfileOperationResult created = ModProfileStore.CreateProfile(
				m_temp.RootPath,
				"blank_run",
				ModProfileCreationMode.Blank,
				"vanilla-install-id-123");

			Assert.That(created.IsSuccess, Is.True, created.ErrorMessage);
			string profileDir = ModProfileStore.GetProfileDirectory(m_temp.RootPath, "blank_run");
			Assert.That(created.Profile.DirectoryPath, Is.EqualTo(profileDir));
			Assert.That(created.Profile.CreationMode, Is.EqualTo(ModProfileCreationMode.Blank));
			Assert.That(created.Profile.InstallId, Is.Not.Null.And.Not.Empty);
			Assert.That(created.Profile.InstallId, Is.Not.EqualTo("vanilla-install-id-123"));

			CollectionAssert.AreEqual(settingsBytes, File.ReadAllBytes(Path.Combine(profileDir, "Settings.xml")));
			CollectionAssert.AreEqual(settingsBakBytes, File.ReadAllBytes(Path.Combine(profileDir, "Settings.xml.bak")));
			CollectionAssert.AreEqual(settingsBak2Bytes, File.ReadAllBytes(Path.Combine(profileDir, "Settings.xml.bak2")));
			Assert.That(File.Exists(Path.Combine(profileDir, "Progress.dat")), Is.False);
			Assert.That(File.Exists(Path.Combine(profileDir, "Progress_slot1.dat")), Is.False);
			Assert.That(Directory.Exists(Path.Combine(profileDir, "contraptions")), Is.False);

			// Verify vanilla backup files remained untouched without SettingsData rotation.
			CollectionAssert.AreEqual(settingsBakBytes, File.ReadAllBytes(Path.Combine(m_temp.RootPath, "Settings.xml.bak")));
			CollectionAssert.AreEqual(settingsBak2Bytes, File.ReadAllBytes(Path.Combine(m_temp.RootPath, "Settings.xml.bak2")));
		}

		[Test]
		public void CreateCopyFromVanillaProfileCopiesProgressBackupsContraptionsAndInstallId()
		{
			byte[] settingsBytes = Encoding.UTF8.GetBytes("<SettingsData>copy</SettingsData>");
			byte[] progressBytes = Encoding.UTF8.GetBytes("progress-main");
			byte[] progressBakBytes = Encoding.UTF8.GetBytes("progress-bak");
			byte[] progressBak2Bytes = Encoding.UTF8.GetBytes("progress-bak2");
			byte[] profileProgressBytes = Encoding.UTF8.GetBytes("progress-slot");
			byte[] profileProgressBakBytes = Encoding.UTF8.GetBytes("progress-slot-bak");
			byte[] contraptionBytes = Encoding.UTF8.GetBytes("<contraption />");
			byte[] unrelatedBytes = Encoding.UTF8.GetBytes("do-not-copy");

			WriteBytes(Path.Combine(m_temp.RootPath, "Settings.xml"), settingsBytes);
			WriteBytes(Path.Combine(m_temp.RootPath, "Progress.dat"), progressBytes);
			WriteBytes(Path.Combine(m_temp.RootPath, "Progress.dat.bak"), progressBakBytes);
			WriteBytes(Path.Combine(m_temp.RootPath, "Progress.dat.bak2"), progressBak2Bytes);
			WriteBytes(Path.Combine(m_temp.RootPath, "Progress_playerA.dat"), profileProgressBytes);
			WriteBytes(Path.Combine(m_temp.RootPath, "Progress_playerA.dat.bak"), profileProgressBakBytes);
			WriteBytes(Path.Combine(m_temp.RootPath, "contraptions", "Episode_1", "level_01.xml"), contraptionBytes);
			WriteBytes(Path.Combine(m_temp.RootPath, "unrelated.tmp"), unrelatedBytes);

			ModProfileOperationResult created = ModProfileStore.CreateProfile(
				m_temp.RootPath,
				"cloned_run",
				ModProfileCreationMode.CopyFromVanilla,
				"vanilla-install-id-xyz",
				new[] { "mod.z", "mod.a", "mod.z" },
				new Dictionary<string, string> { ["mod.a"] = "1.0.0" });

			Assert.That(created.IsSuccess, Is.True, created.ErrorMessage);
			string profileDir = ModProfileStore.GetProfileDirectory(m_temp.RootPath, "cloned_run");
			Assert.That(created.Profile.CreationMode, Is.EqualTo(ModProfileCreationMode.CopyFromVanilla));
			Assert.That(created.Profile.InstallId, Is.EqualTo("vanilla-install-id-xyz"));
			CollectionAssert.AreEqual(new[] { "mod.a", "mod.z" }, created.Profile.EnabledMods);

			CollectionAssert.AreEqual(settingsBytes, File.ReadAllBytes(Path.Combine(profileDir, "Settings.xml")));
			CollectionAssert.AreEqual(progressBytes, File.ReadAllBytes(Path.Combine(profileDir, "Progress.dat")));
			CollectionAssert.AreEqual(progressBakBytes, File.ReadAllBytes(Path.Combine(profileDir, "Progress.dat.bak")));
			CollectionAssert.AreEqual(progressBak2Bytes, File.ReadAllBytes(Path.Combine(profileDir, "Progress.dat.bak2")));
			CollectionAssert.AreEqual(profileProgressBytes, File.ReadAllBytes(Path.Combine(profileDir, "Progress_playerA.dat")));
			CollectionAssert.AreEqual(profileProgressBakBytes, File.ReadAllBytes(Path.Combine(profileDir, "Progress_playerA.dat.bak")));
			CollectionAssert.AreEqual(contraptionBytes, File.ReadAllBytes(Path.Combine(profileDir, "contraptions", "Episode_1", "level_01.xml")));
			Assert.That(File.Exists(Path.Combine(profileDir, "unrelated.tmp")), Is.False);
		}

		[Test]
		public void CreateProfileRejectsSymlinkInVanillaFilesAndCleansUp()
		{
			string outside = m_temp.WriteFile("outside/secret.xml", "<secret />");
			m_temp.CreateSymlink("Settings.xml", outside, isDirectory: false);

			ModProfileOperationResult created = ModProfileStore.CreateProfile(
				m_temp.RootPath,
				"symlinked",
				ModProfileCreationMode.Blank,
				null);

			Assert.That(created.IsSuccess, Is.False);
			Assert.That(Directory.Exists(ModProfileStore.GetProfileDirectory(m_temp.RootPath, "symlinked")), Is.False);
			string profilesDir = ModProfileStore.GetProfilesDirectory(m_temp.RootPath);
			Assert.That(Directory.GetDirectories(profilesDir, ".creating-*"), Is.Empty);

			// Once the obstruction is removed, the same profile name can be created cleanly.
			File.Delete(Path.Combine(m_temp.RootPath, "Settings.xml"));
			ModProfileOperationResult retried = ModProfileStore.CreateProfile(
				m_temp.RootPath,
				"symlinked",
				ModProfileCreationMode.Blank,
				null);
			Assert.That(retried.IsSuccess, Is.True, retried.ErrorMessage);
		}

		[Test]
		public void ReadProfileHandlesCrashMarkerFutureFormatAndEnsureInstallId()
		{
			Assert.That(ModProfileStore.CreateProfile(m_temp.RootPath, "alpha", ModProfileCreationMode.Blank, null).IsSuccess, Is.True);
			string profileDir = ModProfileStore.GetProfileDirectory(m_temp.RootPath, "alpha");

			Assert.That(ModProfileStore.TryWriteCrashMarker(profileDir, out string writeError), Is.True, writeError);
			ModProfileReadResult crashedRead = ModProfileStore.ReadProfile(m_temp.RootPath, "alpha", new RecordingModLog());
			Assert.That(crashedRead.IsSuccess, Is.False);
			Assert.That(crashedRead.HasCrashMarker, Is.True);
			Assert.That(crashedRead.BlockReason, Is.EqualTo(ModSessionBlockReason.CrashMarkerPresent));
			Assert.That(crashedRead.ErrorMessage, Does.Contain(ModProfileStore.CrashMarkerFileName));
			Assert.That(crashedRead.ErrorMessage, Does.Contain(ModProfileStore.ActiveProfileFileName));
			Assert.That(crashedRead.Profile, Is.Not.Null);

			Assert.That(ModProfileStore.TryClearCrashMarker(profileDir, out string clearError), Is.True, clearError);
			ModProfileReadResult cleanRead = ModProfileStore.ReadProfile(m_temp.RootPath, "alpha", new RecordingModLog());
			Assert.That(cleanRead.IsSuccess, Is.True);
			Assert.That(cleanRead.HasCrashMarker, Is.False);

			// Hand-written profile missing installId can be backfilled atomically.
			m_temp.WriteFile("profiles/manual/profile.json", "{\"format\":1,\"name\":\"manual\",\"creationMode\":\"blank\",\"enabledMods\":[]}\n");
			Assert.That(ModProfileStore.TryEnsureInstallId(m_temp.RootPath, "manual", "generated-id-1", out string persisted, out string err), Is.True, err);
			Assert.That(persisted, Is.EqualTo("generated-id-1"));
			Assert.That(ModProfileStore.ReadProfile(m_temp.RootPath, "manual", new RecordingModLog()).Profile.InstallId, Is.EqualTo("generated-id-1"));

			m_temp.WriteFile("profiles/manual/profile.json", "{\"format\":" + UnsupportedFormatVersion + "}\n");
			Assert.That(ModProfileStore.ReadProfile(m_temp.RootPath, "manual", new RecordingModLog()).BlockReason, Is.EqualTo(ModSessionBlockReason.ProfileFormatTooNew));
		}

		[Test]
		public void SetClearActiveAndPrepareBlockedDirectoryBehaveSafely()
		{
			Assert.That(ModProfileStore.SetActiveProfile(m_temp.RootPath, "missing").IsSuccess, Is.False);
			Assert.That(ModProfileStore.CreateProfile(m_temp.RootPath, "alpha", ModProfileCreationMode.Blank, null).IsSuccess, Is.True);
			Assert.That(ModProfileStore.SetActiveProfile(m_temp.RootPath, "alpha").IsSuccess, Is.True);
			Assert.That(ModProfileStore.ReadActiveProfile(m_temp.RootPath, new RecordingModLog()).Record.ProfileName, Is.EqualTo("alpha"));

			string blockedDir = ModProfileStore.GetBlockedDirectory(m_temp.RootPath);
			WriteBytes(Path.Combine(blockedDir, "stale.dat"), Encoding.UTF8.GetBytes("old"));
			WriteBytes(Path.Combine(m_temp.RootPath, "Progress.dat"), Encoding.UTF8.GetBytes("vanilla"));

			Assert.That(ModProfileStore.PrepareBlockedDirectory(m_temp.RootPath, clearExistingContents: true, out string resolvedBlocked, out _, out string err), Is.True, err);
			Assert.That(resolvedBlocked, Is.EqualTo(blockedDir));
			Assert.That(File.Exists(Path.Combine(blockedDir, "stale.dat")), Is.False);
			Assert.That(File.Exists(Path.Combine(m_temp.RootPath, "Progress.dat")), Is.True);

			Assert.That(ModProfileStore.ClearActiveProfile(m_temp.RootPath).IsSuccess, Is.True);
			Assert.That(File.Exists(ModProfileStore.GetActiveProfilePath(m_temp.RootPath)), Is.False);
		}

		private static string BuildNestedJson(int depth)
		{
			var sb = new StringBuilder();
			for (int i = 0; i < depth; i++)
			{
				sb.Append("{\"a\":");
			}
			sb.Append("1");
			for (int i = 0; i < depth; i++)
			{
				sb.Append('}');
			}
			return sb.ToString();
		}

		private static void WriteBytes(string path, byte[] bytes)
		{
			Directory.CreateDirectory(Path.GetDirectoryName(path));
			File.WriteAllBytes(path, bytes);
		}
	}
}
