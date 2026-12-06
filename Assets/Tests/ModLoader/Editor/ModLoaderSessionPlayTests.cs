using System;
using System.Collections;
using System.IO;
using System.Text;
using NUnit.Framework;
using RiseAndSwine.ModLoader;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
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
		private const string PrevVanillaInstallIdKey = "RiseAndSwine.ModLoaderTests.PrevInstallId";
		private const string SupportTypeName = "RiseAndSwine.TestSupport.ModLoaderTestSupport, Assembly-CSharp";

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
			Assert.That(afterInstallId, Is.EqualTo(SessionState.GetString(PrevVanillaInstallIdKey, string.Empty)));

			yield return new ExitPlayMode();
		}

		[UnityTest]
		public IEnumerator ProfileSessionRoutesSavesWritesAndClearsCrashMarkerThenBlocksOnCrash()
		{
			string tempRoot = CreateTempRoot();
			Assert.That(ModProfileStore.CreateProfile(tempRoot, "alpha", ModProfileCreationMode.CopyFromVanilla, "profile-id-123").IsSuccess, Is.True);
			Assert.That(ModProfileStore.SetActiveProfile(tempRoot, "alpha").IsSuccess, Is.True);
			ConfigureSessionForTest(tempRoot, automation: false);

			// First launch: valid profile settles save directory and writes loading.marker.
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

			// Reaching main menu removes loading.marker, then simulate writing it back to test crash recovery.
			support.GetMethod("NotifyMainMenuReached").Invoke(null, null);
			Assert.That(File.Exists(markerPath), Is.False);
			Assert.That(ModProfileStore.TryWriteCrashMarker(expectedProfileDir, out string markerErr), Is.True, markerErr);

			yield return new ExitPlayMode();

			// Second launch sees leftover loading.marker and routes into cleared profiles/.blocked/.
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
