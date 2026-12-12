#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using RiseAndSwine.Audio;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Localization;
using RiseAndSwine.ModLoader;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Saves;
using UnityEditor;

namespace RiseAndSwine.TestSupport
{
	/// <summary>
	/// Reflection bridge allowing Editor <c>EnterPlayMode</c> tests to inspect resolved
	/// save directories, <see cref="InstallId" />, and main-menu arrival inside
	/// <c>Assembly-CSharp</c> without referencing <c>UnityEngine.PlayerPrefs</c> directly.
	/// </summary>
	public static class ModLoaderTestSupport
	{
		private const string ProgressKey = "56SA%FG42Dv5#4aG67f2";
		private const float SeedBackupVolume = 0.25f;
		private const float SeedPrimaryVolume = 0.75f;
		private const float UpdatedProfileVolume = 0.4f;
		private const int ProfileContraptionPartCount = 3;
		private const int BasePartTypeOffset = 3;

		// Without a domain reload, put back what the type initializer set.
		[UnityEngine.RuntimeInitializeOnLoadMethod(UnityEngine.RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_savedAudioMute = false;
			s_savedSilentMode = false;
			s_savedSkipLogin = false;
			s_savedSkipNetworkChecks = false;
			s_vanillaPrefsScope = null;
			s_mockVanillaPrefs = null;
		}

		private static bool s_savedAudioMute;
		private static bool s_savedSilentMode;
		private static bool s_savedSkipLogin;
		private static bool s_savedSkipNetworkChecks;
		private static IDisposable s_vanillaPrefsScope;
		private static Dictionary<string, string> s_mockVanillaPrefs;

		/// <summary>Reads <see cref="WPFPrefs.PersistentDataPath" /> in the active domain.</summary>
		public static string PersistentDataPath => WPFPrefs.PersistentDataPath;

		/// <summary>Reads the active profile/vanilla/ephemeral install ID via <see cref="InstallId" />.</summary>
		public static string GetOrCreateInstallId() => InstallId.GetOrCreate();

		/// <summary>Reads the current vanilla <c>PlayerPrefs</c> install ID without writing it.</summary>
		public static string GetExistingVanillaInstallId() => InstallId.TryGetExistingVanillaInstallId();

		/// <summary>Whether <see cref="InstallId.CanClearPlayerPrefs" /> allows clearing <c>PlayerPrefs</c>.</summary>
		public static bool CanClearPlayerPrefs => InstallId.CanClearPlayerPrefs;

		/// <summary>Number of keys written into the mocked vanilla prefs dictionary during <see cref="BeginVanillaMainMenuCheck" />.</summary>
		public static int MockedVanillaPrefsCount => s_mockVanillaPrefs != null ? s_mockVanillaPrefs.Count : 0;

		/// <summary>
		/// Resolves <paramref name="textId" /> in <paramref name="localeName" /> (null for the
		/// active locale) through the session's <see cref="Localizer" />, creating one when the
		/// scene has none, so a test sees the texts the game would show.
		/// </summary>
		public static string ResolveLocalizedText(string textId, string localeName)
		{
			if (!Singleton<Localizer>.IsInstantiated())
			{
				new UnityEngine.GameObject(nameof(Localizer)).AddComponent<Localizer>();
			}
			return Singleton<Localizer>.Instance.Resolve(textId, localeName).translation;
		}

		/// <summary>
		/// Resolves <paramref name="textId" /> with the session's <see cref="Localizer" /> switched
		/// to <paramref name="localeId" />, through the same path a language change takes.
		/// </summary>
		public static string ResolveLocalizedTextIn(string textId, string localeId)
		{
			ResolveLocalizedText(textId, Localizer.FallbackLocale);
			Singleton<Localizer>.Instance.UseLocaleForTests(localeId);
			return Singleton<Localizer>.Instance.Resolve(textId).translation;
		}

		/// <summary>Simulates reaching the main menu, clearing the active profile's <c>loading.marker</c>.</summary>
		public static void NotifyMainMenuReached()
		{
			ModLoaderBootstrap.NotifyMainMenuReached();
		}

		/// <summary>
		/// Verifies <see cref="InstallId" /> vanilla round-trip behavior using an in-memory
		/// backing dictionary so real <c>PlayerPrefs</c> is never touched by tests.
		/// </summary>
		public static string VerifyMockedVanillaInstallId(out bool canClearInCurrentSession)
		{
			var mockStore = new Dictionary<string, string>(StringComparer.Ordinal);
			using (InstallId.OverrideVanillaPrefsForTests(mockStore))
			{
				canClearInCurrentSession = InstallId.CanClearPlayerPrefs;
				string first = InstallId.GetOrCreate();
				string second = InstallId.GetOrCreate();
				return first == second && mockStore.TryGetValue(PrefsKeys.HatchInstallId, out string stored) && stored == first
					? first
					: null;
			}
		}

		/// <summary>Resets ephemeral in-memory install ID state between test cases.</summary>
		public static void ResetEphemeralInstallId()
		{
			InstallId.ResetEphemeralForTests();
			InstallId.SetAutomationOverride(null);
		}

		/// <summary>
		/// Invokes <see cref="ModLoaderBootstrap" /> with an injected startup exception inside an
		/// isolated <see cref="ModLoaderRuntime.OverrideSessionForTests" /> scope and returns
		/// the resulting <see cref="ModSessionInfo" />, resolved <see cref="WPFPrefs.PersistentDataPath" />,
		/// <see cref="InstallId.CanClearPlayerPrefs" />, and ephemeral ID without touching real <c>PlayerPrefs</c>.
		/// </summary>
		public static bool VerifyStartupExceptionForcesBlockedSession(out string resolvedPath, out bool canClearPrefs, out string ephemeralInstallId)
		{
			var mockVanillaPrefs = new Dictionary<string, string>(StringComparer.Ordinal);
			using (ModLoaderRuntime.OverrideSessionForTests(null, false))
			using (InstallId.OverrideVanillaPrefsForTests(mockVanillaPrefs))
			{
				InstallId.ResetEphemeralForTests();
				ModLoaderBootstrap.RunStartupWithFaultForTests(() => throw new IOException("simulated bootstrap fault"));
				ModSessionInfo session = ModLoaderRuntime.Session;
				resolvedPath = WPFPrefs.PersistentDataPath;
				canClearPrefs = InstallId.CanClearPlayerPrefs;
				ephemeralInstallId = InstallId.GetOrCreate();
				return session.IsBlocked
					&& !session.IsVanilla
					&& session.BlockReason == ModSessionBlockReason.StartupFailed
					&& mockVanillaPrefs.Count == 0
					&& !canClearPrefs
					&& !string.IsNullOrEmpty(ephemeralInstallId);
			}
		}

		/// <summary>
		/// Seeds <paramref name="directory" /> with real <c>SettingsData</c> saves (<c>Progress.dat</c>,
		/// <c>Settings.xml</c>, and both <c>.bak</c>/<c>.bak2</c> backups) plus a real contraption file.
		/// The test names the fixture keys: they are not game keys, so they have no catalogue entry.
		/// </summary>
		public static void SeedVanillaSavesWithBackups(
			string directory,
			[SaveKey] string starsKey,
			[SaveKey] string volumeKey,
			int olderBackupStars,
			int primaryStars,
			string contraptionLevelName)
		{
			Directory.CreateDirectory(directory);
			string progressPath = Path.Combine(directory, "Progress.dat");
			var progress = new SettingsData(progressPath, true, ProgressKey);
			progress.SetInt(ProgressKeys.GameProgressInitialized, 1);
			progress.SetInt(starsKey, olderBackupStars);
			progress.Save();
			progress.BackupData();
			progress.SetInt(starsKey, primaryStars);
			progress.Save();

			string settingsPath = Path.Combine(directory, "Settings.xml");
			var settings = new SettingsData(settingsPath, false, string.Empty);
			settings.SetFloat(volumeKey, SeedBackupVolume);
			settings.Save();
			settings.BackupData();
			settings.SetFloat(volumeKey, SeedPrimaryVolume);
			settings.Save();

			SaveContraptionIntoDirectory(directory, contraptionLevelName, partCount: 2);
		}

		/// <summary>Overwrites <c>Progress.dat</c> in <paramref name="directory" /> with corrupt bytes.</summary>
		public static void CorruptPrimaryProgressFile(string directory)
		{
			File.WriteAllBytes(Path.Combine(directory, "Progress.dat"), Encoding.UTF8.GetBytes("corrupted-progress-bytes"));
		}

		/// <summary>
		/// Writes progress, settings backups, and a contraption inside the active PlayMode
		/// <see cref="WPFPrefs.PersistentDataPath" />.
		/// </summary>
		public static void WriteActiveSessionSavesAndContraption(
			[SaveKey] string starsKey,
			[SaveKey] string volumeKey,
			int updatedStars,
			string contraptionLevelName)
		{
			string activeDir = WPFPrefs.PersistentDataPath;
			var progress = new SettingsData(Path.Combine(activeDir, "Progress.dat"), true, ProgressKey);
			progress.Load();
			progress.BackupData();
			progress.SetInt(starsKey, updatedStars);
			progress.Save();

			var settings = new SettingsData(Path.Combine(activeDir, "Settings.xml"), false, string.Empty);
			settings.Load();
			settings.BackupData();
			settings.SetFloat(volumeKey, UpdatedProfileVolume);
			settings.Save();

			SaveContraptionIntoDirectory(activeDir, contraptionLevelName, ProfileContraptionPartCount);
		}

		/// <summary>Loads an integer key via real <c>SettingsData.Load()</c> in the active save folder.</summary>
		public static int LoadSessionProgressInt([SaveKey] string key, int fallback)
		{
			var progress = new SettingsData(Path.Combine(WPFPrefs.PersistentDataPath, "Progress.dat"), true, ProgressKey);
			progress.Load();
			return progress.GetInt(key, fallback);
		}

		/// <summary>Mutes audio, keeps the session offline, and overrides vanilla <c>PlayerPrefs</c> before loading MainMenu.</summary>
		public static void BeginVanillaMainMenuCheck()
		{
			s_savedAudioMute = EditorUtility.audioMasterMute;
			EditorUtility.audioMasterMute = true;
			s_savedSilentMode = AudioOutput.SilentMode;
			AudioOutput.SilentMode = true;
			s_savedSkipLogin = HatchManager.SkipOnlineLoginForTests;
			HatchManager.SkipOnlineLoginForTests = true;
			// MainMenu (the daily challenge button among others) asks NetworkManager for
			// access, which sends a HEAD request. One still in flight when the test
			// exits Play mode completes in the next test's domain, and Unity's
			// "Release of invalid GC handle" error then fails that test's reload.
			s_savedSkipNetworkChecks = NetworkManager.SkipNetworkChecksForTests;
			NetworkManager.SkipNetworkChecksForTests = true;
			s_mockVanillaPrefs = new Dictionary<string, string>(StringComparer.Ordinal);
			s_vanillaPrefsScope = InstallId.OverrideVanillaPrefsForTests(s_mockVanillaPrefs);
		}

		/// <summary>Disables auto-save and restores Editor/login state after MainMenu smoke verification.</summary>
		public static void EndVanillaMainMenuCheck()
		{
			GameProgress.StopAutoSaveForTests();
			s_vanillaPrefsScope?.Dispose();
			s_vanillaPrefsScope = null;
			NetworkManager.SkipNetworkChecksForTests = s_savedSkipNetworkChecks;
			HatchManager.SkipOnlineLoginForTests = s_savedSkipLogin;
			AudioOutput.SilentMode = s_savedSilentMode;
			EditorUtility.audioMasterMute = s_savedAudioMute;
		}

		private static void SaveContraptionIntoDirectory(string directory, string levelName, int partCount)
		{
			var contraption = new ContraptionDataset();
			for (int index = 0; index < partCount; index++)
			{
				contraption.AddPart(index, 0, BasePartTypeOffset + index, 0, BasePart.GridRotation.Deg_0, false);
			}
			// Only the save folder moves, as in SaveCompatTestSupport: the game is
			// not running here, and TestProfile.Use would rebind its progress if it
			// were.
			string previousProfilePath = WPFPrefs.TestProfilePath;
			WPFPrefs.TestProfilePath = Path.GetFullPath(directory);
			try
			{
				WPFPrefs.SaveContraptionDataset(levelName, contraption);
			}
			finally
			{
				WPFPrefs.TestProfilePath = previousProfilePath;
			}
		}
	}
}
#endif
