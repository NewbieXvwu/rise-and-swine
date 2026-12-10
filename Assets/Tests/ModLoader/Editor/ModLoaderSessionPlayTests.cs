using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using NUnit.Framework;
using RiseAndSwine.ModLoader;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;

namespace RiseAndSwine.ModLoader.EditorTests
{
	/// <summary>
	/// EditMode <c>EnterPlayMode</c> integration tests driving Unity's real
	/// <c>RuntimeInitializeOnLoadMethod(AfterAssembliesLoaded)</c> bootstrap across
	/// Vanilla, Automation, Profile, and Blocked sessions inside isolated temporary roots.
	/// </summary>
	public sealed class ModLoaderSessionPlayTests
	{
		private const string SessionBackupPrefix = "RiseAndSwine.ModLoaderTests.SessionBackup";
		private const string TempRootStateKey = "RiseAndSwine.ModLoaderTests.TempRoot";
		private const string BaselineDirStateKey = "RiseAndSwine.ModLoaderTests.BaselineDir";
		private const string PrevVanillaInstallIdKey = "RiseAndSwine.ModLoaderTests.PrevInstallId";
		private const string SupportTypeName = "RiseAndSwine.TestSupport.ModLoaderTestSupport, Assembly-CSharp";
		private const float MainMenuLoadTimeoutSeconds = 60f;
		// Fixture keys, not game keys: the save code only has to round-trip them.
		private const string StarsKey = "totalStars";
		private const string VolumeKey = "volume";
		private const int SeededOlderBackupStars = 11;
		private const int SeededPrimaryStars = 22;
		private const int UpdatedProfileStars = 99;
		private const int BlockedSessionStars = 123;
		private const int RecoveryBackupStars = 42;
		private const int CorruptPrimaryStars = 77;

		/// <summary>Ensures any failing PlayMode test exits PlayMode before cleaning temp files.</summary>
		[UnityTearDown]
		public IEnumerator EnsureExitedPlayMode()
		{
			if (EditorApplication.isPlaying)
			{
				yield return new ExitPlayMode();
			}
			CleanupSessionAndTempDir();
		}

		[TearDown]
		public void TearDown()
		{
			if (!EditorApplication.isPlaying)
			{
				CleanupSessionAndTempDir();
			}
		}

		private static void CleanupSessionAndTempDir()
		{
			ModEditorAutomationSession.RestoreSessionKeys(SessionBackupPrefix);
			SessionState.EraseString(PrevVanillaInstallIdKey);

			string tempRoot = SessionState.GetString(TempRootStateKey, string.Empty);
			SessionState.EraseString(TempRootStateKey);
			if (!string.IsNullOrEmpty(tempRoot) && Directory.Exists(tempRoot))
			{
				Directory.Delete(tempRoot, recursive: true);
			}
			string baselineDir = SessionState.GetString(BaselineDirStateKey, string.Empty);
			SessionState.EraseString(BaselineDirStateKey);
			if (!string.IsNullOrEmpty(baselineDir) && Directory.Exists(baselineDir))
			{
				Directory.Delete(baselineDir, recursive: true);
			}
		}

		[UnityTest]
		public IEnumerator VanillaBootWithoutActiveJsonLeavesNoLoaderFoldersAndMockedInstallIdWorks()
		{
			string tempRoot = CreateTempRoot();
			string vanillaProgress = Path.Combine(tempRoot, "Progress.dat");
			File.WriteAllBytes(vanillaProgress, Encoding.UTF8.GetBytes("vanilla"));
			ConfigureSessionForTest(tempRoot, automation: false);

			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			yield return new EnterPlayMode();

			string activeTempRoot = SessionState.GetString(TempRootStateKey, string.Empty);
			Type support = GetSupportType();
			ModSessionInfo session = ModLoaderRuntime.Session;

			Assert.That(session.Kind, Is.EqualTo(ModSessionKind.Vanilla));
			Assert.That(session.SaveRoot, Is.EqualTo(activeTempRoot));
			Assert.That(support.GetProperty("PersistentDataPath").GetValue(null), Is.EqualTo(activeTempRoot));
			Assert.That(Directory.Exists(ModProfileStore.GetProfilesDirectory(activeTempRoot)), Is.False);
			Assert.That(Directory.Exists(ModProfileStore.GetModsDirectory(activeTempRoot)), Is.False);
			Assert.That(support.GetProperty("CanClearPlayerPrefs").GetValue(null), Is.True);

			var args = new object[] { false };
			string mockedInstallId = (string)support.GetMethod("VerifyMockedVanillaInstallId").Invoke(null, args);
			Assert.That(mockedInstallId, Is.Not.Null.And.Not.Empty);
			Assert.That((bool)args[0], Is.True);

			yield return new ExitPlayMode();
		}

		[UnityTest]
		[Timeout(90_000)]
		public IEnumerator VanillaBootReachesRealMainMenuWithNoLoaderPathsOnDisk()
		{
			string tempRoot = CreateTempRoot();
			ConfigureSessionForTest(tempRoot, automation: false);

			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			yield return new EnterPlayMode();

			Type support = GetSupportType();
			support.GetMethod("BeginVanillaMainMenuCheck").Invoke(null, null);
			try
			{
				SceneManager.LoadScene("SplashScreen", LoadSceneMode.Single);
				// Counted a frame at a time, at most a second a frame, as the
				// game's TestTimeout counts it (this assembly cannot reference
				// Assembly-CSharp): Time.realtimeSinceStartup goes on while the
				// Mac sleeps, and a sleep must not use up the wait.
				double waited = 0d;
				double last = Time.realtimeSinceStartupAsDouble;
				while (waited < MainMenuLoadTimeoutSeconds)
				{
					if (SceneManager.GetActiveScene().name == "MainMenu"
						&& Resources.FindObjectsOfTypeAll<MonoBehaviour>() != null
						&& HasMainMenuComponent())
					{
						break;
					}
					yield return null;
					double now = Time.realtimeSinceStartupAsDouble;
					waited += Math.Min(Math.Max(now - last, 0d), 1d);
					last = now;
				}
				Assert.That(SceneManager.GetActiveScene().name, Is.EqualTo("MainMenu"));
				yield return null;

				string activeTempRoot = SessionState.GetString(TempRootStateKey, string.Empty);
				Assert.That(ModLoaderRuntime.Session.Kind, Is.EqualTo(ModSessionKind.Vanilla));
				Assert.That(File.Exists(Path.Combine(activeTempRoot, "Progress.dat")), Is.True);
				Assert.That(Directory.Exists(ModProfileStore.GetModsDirectory(activeTempRoot)), Is.False);
				Assert.That(Directory.Exists(ModProfileStore.GetProfilesDirectory(activeTempRoot)), Is.False);
				Assert.That(File.Exists(Path.Combine(activeTempRoot, ModProfileStore.CrashMarkerFileName)), Is.False);
			}
			finally
			{
				support.GetMethod("EndVanillaMainMenuCheck").Invoke(null, null);
			}

			yield return new ExitPlayMode();
		}

		// The vanilla install ID is in the user's PlayerPrefs, which every Editor
		// of the project shares: another one (the merge queue checks in two at
		// once) may create it while this test runs. So an ID that was there must
		// be unchanged, and one that was not may only be another session's,
		// never this session's own.
		private static void AssertVanillaInstallIdNotWritten(string afterInstallId, string sessionInstallId)
		{
			string previousInstallId = SessionState.GetString(PrevVanillaInstallIdKey, string.Empty);
			if (previousInstallId.Length > 0)
			{
				Assert.That(afterInstallId, Is.EqualTo(previousInstallId));
			}
			else
			{
				Assert.That(afterInstallId, Is.Not.EqualTo(sessionInstallId));
			}
		}

		[UnityTest]
		public IEnumerator AutomationOverridesActiveJsonAndNeverWritesVanillaInstallId()
		{
			string tempRoot = CreateTempRoot();
			Directory.CreateDirectory(ModProfileStore.GetProfilesDirectory(tempRoot));
			File.WriteAllText(ModProfileStore.GetActiveProfilePath(tempRoot), "{\"format\":99,\"profile\":\"bad\"}\n");
			ConfigureSessionForTest(tempRoot, automation: true);

			Type preSupport = GetSupportType();
			string beforeInstallId = (string)preSupport.GetMethod("GetExistingVanillaInstallId").Invoke(null, null) ?? string.Empty;
			SessionState.SetString(PrevVanillaInstallIdKey, beforeInstallId);

			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			yield return new EnterPlayMode();

			Type support = GetSupportType();
			ModSessionInfo session = ModLoaderRuntime.Session;
			Assert.That(session.Kind, Is.EqualTo(ModSessionKind.Automation));
			Assert.That(session.LoadedModIds, Is.Empty);
			Assert.That(support.GetProperty("CanClearPlayerPrefs").GetValue(null), Is.False);
			string ephemeralId = (string)support.GetMethod("GetOrCreateInstallId").Invoke(null, null);
			Assert.That(ephemeralId, Is.Not.Null.And.Not.Empty);

			string afterInstallId = (string)support.GetMethod("GetExistingVanillaInstallId").Invoke(null, null) ?? string.Empty;
			AssertVanillaInstallIdNotWritten(afterInstallId, ephemeralId);

			yield return new ExitPlayMode();
		}

		[UnityTest]
		public IEnumerator ProfileSessionRoutesSavesWritesAndClearsCrashMarkerThenBlocksOnCrash()
		{
			string tempRoot = CreateTempRoot();
			Assert.That(ModProfileStore.CreateProfile(tempRoot, "alpha", ModProfileCreationMode.CopyFromVanilla, "profile-id-123").IsSuccess, Is.True);
			Assert.That(ModProfileStore.SetActiveProfile(tempRoot, "alpha").IsSuccess, Is.True);
			ConfigureSessionForTest(tempRoot, automation: false);

			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			yield return new EnterPlayMode();

			string activeTempRoot = SessionState.GetString(TempRootStateKey, string.Empty);
			string expectedProfileDir = ModProfileStore.GetProfileDirectory(activeTempRoot, "alpha");
			string markerPath = Path.Combine(expectedProfileDir, ModProfileStore.CrashMarkerFileName);
			Type support = GetSupportType();

			Assert.That(ModLoaderRuntime.Session.Kind, Is.EqualTo(ModSessionKind.Profile));
			Assert.That(support.GetProperty("PersistentDataPath").GetValue(null), Is.EqualTo(expectedProfileDir));
			Assert.That(support.GetProperty("CanClearPlayerPrefs").GetValue(null), Is.False);
			Assert.That(support.GetMethod("GetOrCreateInstallId").Invoke(null, null), Is.EqualTo("profile-id-123"));
			Assert.That(File.Exists(markerPath), Is.True);

			support.GetMethod("NotifyMainMenuReached").Invoke(null, null);
			Assert.That(File.Exists(markerPath), Is.False);
			Assert.That(ModProfileStore.TryWriteCrashMarker(expectedProfileDir, out string markerErr), Is.True, markerErr);

			yield return new ExitPlayMode();

			activeTempRoot = SessionState.GetString(TempRootStateKey, string.Empty);
			string blockedDir = ModProfileStore.GetBlockedDirectory(activeTempRoot);
			Directory.CreateDirectory(blockedDir);
			File.WriteAllText(Path.Combine(blockedDir, "leftover.txt"), "remove-me");

			bool previousIgnore = LogAssert.ignoreFailingMessages;
			LogAssert.ignoreFailingMessages = true;
			try
			{
				EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
				yield return new EnterPlayMode();

				Type blockedSupport = GetSupportType();
				activeTempRoot = SessionState.GetString(TempRootStateKey, string.Empty);
				string expectedBlocked = ModProfileStore.GetBlockedDirectory(activeTempRoot);
				Assert.That(ModLoaderRuntime.Session.Kind, Is.EqualTo(ModSessionKind.Blocked));
				Assert.That(ModLoaderRuntime.Session.HadCrashMarker, Is.True);
				Assert.That(ModLoaderRuntime.Session.BlockReason, Is.EqualTo(ModSessionBlockReason.CrashMarkerPresent));
				Assert.That(blockedSupport.GetProperty("PersistentDataPath").GetValue(null), Is.EqualTo(expectedBlocked));
				Assert.That(File.Exists(Path.Combine(expectedBlocked, "leftover.txt")), Is.False);

				yield return new ExitPlayMode();
			}
			finally
			{
				LogAssert.ignoreFailingMessages = previousIgnore;
			}
		}

		[UnityTest]
		public IEnumerator ProfileSessionAndBlockedSessionLeaveVanillaBytesAndBackupsIdentical()
		{
			string tempRoot = CreateTempRoot();
			Type preSupport = GetSupportType();
			preSupport.GetMethod("SeedVanillaSavesWithBackups").Invoke(null, new object[] { tempRoot, StarsKey, VolumeKey, SeededOlderBackupStars, SeededPrimaryStars, "1-1" });
			string beforeInstallId = (string)preSupport.GetMethod("GetExistingVanillaInstallId").Invoke(null, null) ?? string.Empty;
			SessionState.SetString(PrevVanillaInstallIdKey, beforeInstallId);
			WriteBaselineSnapshot(tempRoot);

			Assert.That(ModProfileStore.CreateProfile(tempRoot, "cloned", ModProfileCreationMode.CopyFromVanilla, "profile-id-xyz").IsSuccess, Is.True);
			Assert.That(ModProfileStore.SetActiveProfile(tempRoot, "cloned").IsSuccess, Is.True);
			ConfigureSessionForTest(tempRoot, automation: false);

			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			yield return new EnterPlayMode();

			Type support = GetSupportType();
			string activeTempRoot = SessionState.GetString(TempRootStateKey, string.Empty);
			Assert.That(ModLoaderRuntime.Session.Kind, Is.EqualTo(ModSessionKind.Profile));
			support.GetMethod("WriteActiveSessionSavesAndContraption").Invoke(null, new object[] { StarsKey, VolumeKey, UpdatedProfileStars, "1-3" });
			support.GetMethod("NotifyMainMenuReached").Invoke(null, null);
			AssertVanillaSaveSnapshotUnchanged(activeTempRoot);

			yield return new ExitPlayMode();

			activeTempRoot = SessionState.GetString(TempRootStateKey, string.Empty);
			File.WriteAllText(ModProfileStore.GetActiveProfilePath(activeTempRoot), "{\"format\":99,\"profile\":\"cloned\"}\n");
			bool previousIgnore = LogAssert.ignoreFailingMessages;
			LogAssert.ignoreFailingMessages = true;
			try
			{
				EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
				yield return new EnterPlayMode();

				Type blockedSupport = GetSupportType();
				activeTempRoot = SessionState.GetString(TempRootStateKey, string.Empty);
				Assert.That(ModLoaderRuntime.Session.Kind, Is.EqualTo(ModSessionKind.Blocked));
				Assert.That(ModLoaderRuntime.Session.BlockReason, Is.EqualTo(ModSessionBlockReason.ActiveProfileFormatTooNew));
				blockedSupport.GetMethod("WriteActiveSessionSavesAndContraption").Invoke(null, new object[] { StarsKey, VolumeKey, BlockedSessionStars, "1-4" });
				string afterInstallId = (string)blockedSupport.GetMethod("GetExistingVanillaInstallId").Invoke(null, null) ?? string.Empty;
				string blockedInstallId = (string)blockedSupport.GetMethod("GetOrCreateInstallId").Invoke(null, null);
				AssertVanillaInstallIdNotWritten(afterInstallId, blockedInstallId);
				AssertVanillaSaveSnapshotUnchanged(activeTempRoot);

				yield return new ExitPlayMode();
			}
			finally
			{
				LogAssert.ignoreFailingMessages = previousIgnore;
			}
		}

		[UnityTest]
		public IEnumerator CopyFromVanillaProfileRecoversProgressFromBakWhenPrimaryIsCorrupt()
		{
			string tempRoot = CreateTempRoot();
			Type preSupport = GetSupportType();
			preSupport.GetMethod("SeedVanillaSavesWithBackups").Invoke(null, new object[] { tempRoot, StarsKey, VolumeKey, RecoveryBackupStars, CorruptPrimaryStars, "1-1" });
			preSupport.GetMethod("CorruptPrimaryProgressFile").Invoke(null, new object[] { tempRoot });
			WriteBaselineSnapshot(tempRoot);

			Assert.That(ModProfileStore.CreateProfile(tempRoot, "recovery", ModProfileCreationMode.CopyFromVanilla, "profile-id-bak").IsSuccess, Is.True);
			Assert.That(ModProfileStore.SetActiveProfile(tempRoot, "recovery").IsSuccess, Is.True);
			ConfigureSessionForTest(tempRoot, automation: false);

			EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
			yield return new EnterPlayMode();

			Type support = GetSupportType();
			string activeTempRoot = SessionState.GetString(TempRootStateKey, string.Empty);
			Assert.That(ModLoaderRuntime.Session.Kind, Is.EqualTo(ModSessionKind.Profile));
			int recoveredStars = (int)support.GetMethod("LoadSessionProgressInt").Invoke(null, new object[] { StarsKey, -1 });
			Assert.That(recoveredStars, Is.EqualTo(RecoveryBackupStars));
			AssertVanillaSaveSnapshotUnchanged(activeTempRoot);

			yield return new ExitPlayMode();
		}

		[UnityTest]
		public IEnumerator StartupExceptionForcesBlockedSessionAndPreservesMockedPlayerPrefs()
		{
			string tempRoot = CreateTempRoot();
			ConfigureSessionForTest(tempRoot, automation: false);

			bool previousIgnore = LogAssert.ignoreFailingMessages;
			LogAssert.ignoreFailingMessages = true;
			try
			{
				EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
				yield return new EnterPlayMode();

				Type support = GetSupportType();
				string activeTempRoot = SessionState.GetString(TempRootStateKey, string.Empty);
				object[] args = { null, true, null };
				bool ok = (bool)support.GetMethod("VerifyStartupExceptionForcesBlockedSession").Invoke(null, args);
				Assert.That(ok, Is.True);
				Assert.That((string)args[0], Is.EqualTo(ModProfileStore.GetBlockedDirectory(activeTempRoot)));
				Assert.That((bool)args[1], Is.False);
				Assert.That((string)args[2], Is.Not.Null.And.Not.Empty);

				yield return new ExitPlayMode();
			}
			finally
			{
				LogAssert.ignoreFailingMessages = previousIgnore;
			}
		}

		private static bool HasMainMenuComponent()
		{
			MonoBehaviour[] behaviours = UnityEngine.Object.FindObjectsByType<MonoBehaviour>();
			for (int index = 0; index < behaviours.Length; index++)
			{
				if (behaviours[index] != null && behaviours[index].GetType().Name == "MainMenu")
				{
					return true;
				}
			}
			return false;
		}

		private static Dictionary<string, byte[]> SnapshotVanillaSaveFiles(string root)
		{
			var snapshot = new Dictionary<string, byte[]>(StringComparer.Ordinal);
			string[] rootFiles = { "Progress.dat", "Progress.dat.bak", "Progress.dat.bak2", "Settings.xml", "Settings.xml.bak", "Settings.xml.bak2" };
			for (int index = 0; index < rootFiles.Length; index++)
			{
				string path = Path.Combine(root, rootFiles[index]);
				if (File.Exists(path))
				{
					snapshot[rootFiles[index]] = File.ReadAllBytes(path);
				}
			}
			string contraptionsDir = Path.Combine(root, "contraptions");
			if (Directory.Exists(contraptionsDir))
			{
				string[] files = Directory.GetFiles(contraptionsDir, "*", SearchOption.AllDirectories);
				Array.Sort(files, StringComparer.Ordinal);
				for (int index = 0; index < files.Length; index++)
				{
					string rel = files[index].Substring(root.Length + 1).Replace('\\', '/');
					snapshot[rel] = File.ReadAllBytes(files[index]);
				}
			}
			return snapshot;
		}

		private static void WriteBaselineSnapshot(string root)
		{
			string baselineDir = Path.GetFullPath(Path.Combine(
				Path.GetTempPath(),
				"rs-modloader-l2-base-" + Guid.NewGuid().ToString("N")));
			Directory.CreateDirectory(baselineDir);
			SessionState.SetString(BaselineDirStateKey, baselineDir);

			foreach (KeyValuePair<string, byte[]> entry in SnapshotVanillaSaveFiles(root))
			{
				string dest = Path.Combine(baselineDir, entry.Key);
				Directory.CreateDirectory(Path.GetDirectoryName(dest));
				File.WriteAllBytes(dest, entry.Value);
			}
		}

		private static void AssertVanillaSaveSnapshotUnchanged(string root)
		{
			string baselineDir = SessionState.GetString(BaselineDirStateKey, string.Empty);
			Assert.That(baselineDir, Is.Not.Null.And.Not.Empty);
			Dictionary<string, byte[]> expected = SnapshotVanillaSaveFiles(baselineDir);
			Dictionary<string, byte[]> actual = SnapshotVanillaSaveFiles(root);
			CollectionAssert.AreEquivalent(expected.Keys, actual.Keys);
			foreach (KeyValuePair<string, byte[]> entry in expected)
			{
				CollectionAssert.AreEqual(entry.Value, actual[entry.Key], "Vanilla file changed: " + entry.Key);
			}
		}

		private static string CreateTempRoot()
		{
			ModEditorAutomationSession.SaveSessionKeys(SessionBackupPrefix);
			string path = Path.GetFullPath(Path.Combine(
				Path.GetTempPath(),
				"rs-modloader-l2-play-" + Guid.NewGuid().ToString("N")));
			Directory.CreateDirectory(path);
			SessionState.SetString(TempRootStateKey, path);
			return path;
		}

		private static void ConfigureSessionForTest(string rootPath, bool automation)
		{
			ModEditorAutomationSession.SaveSessionKeys(SessionBackupPrefix);
			SessionState.SetString(ModEditorAutomationSession.RootSessionStateKey, rootPath);
			SessionState.SetBool(ModEditorAutomationSession.AutomationSessionStateKey, automation);
		}

		private static Type GetSupportType()
		{
			return Type.GetType(SupportTypeName, throwOnError: true);
		}
	}
}
