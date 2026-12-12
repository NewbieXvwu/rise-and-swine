#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using RiseAndSwine.Online;
using RiseAndSwine.Saves;
using UnityEngine;

namespace RiseAndSwine.TestSupport
{
	/// <summary>Points the game's saves at a test profile.</summary>
	// Points the game's saves at a test profile. The PlayMode tests share one Play
	// session, and GameProgress is a DontDestroyOnLoad singleton that loads its
	// data once, from the profile of whichever test booted the game first; every
	// later test must rebind it to its own profile, or it reads that test's
	// unlocks and saves into a deleted folder.
	//
	// Everything the game saves goes to the profile while a test uses it:
	// Progress.dat and Settings.xml are rebound to its folder, the contraption
	// files follow WPFPrefs.PersistentDataPath on every save, and PlayerPrefs
	// (only the vanilla install ID, which the offline login creates) is an
	// in-memory copy. A test that times out before Leave leaves the game
	// writing to its own folder, never to the maintainer's saves.
	public static class TestProfile
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			s_vanillaPrefs = null;
		}

		private static IDisposable s_vanillaPrefs;

		public static void Use(string directory)
		{
			WPFPrefs.TestProfilePath = directory != null ? Path.GetFullPath(directory) : null;
			if (directory == null)
			{
				return;
			}
			// A test that never reached Leave keeps its copy installed; the next
			// test goes on with it rather than stacking another.
			s_vanillaPrefs ??= InstallId.OverrideVanillaPrefsForTests(VanillaPrefsCopy());
			// Before GameProgress, whose load may write a setting.
			UserSettings.RebindForTests();
			if (!GameProgress.Initialized)
			{
				return;
			}
			// ChangePlayer reloads only for a new player; clear the current one so
			// it reads Progress.dat from the new folder (a new profile starts fresh).
			typeof(GameProgress).GetField("m_currentPlayer", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, null);
			GameProgress.ChangePlayer(string.Empty);
		}

		/// <summary>Ends a test's use of its profile: stops autosave, gives PlayerPrefs back and puts back the profile path it replaced.</summary>
		// The game keeps running after the test, still holding the test profile's
		// progress and settings. With autosave on it keeps saving the progress,
		// today into the test's own folder, where the write fails once the test
		// has deleted it; no test should rely on that failure to keep its progress
		// out of other saves. The next test's Use, or the next boot, turns
		// autosave back on. The settings stay bound to the test's folder too, so
		// the save on leaving Play mode does not reach the everyday file. Every
		// type that calls Use ends with this (tools/namecheck TestProfileChecks).
		public static void Leave(string previousProfile)
		{
			GameProgress.StopAutoSaveForTests();
			s_vanillaPrefs?.Dispose();
			s_vanillaPrefs = null;
			WPFPrefs.TestProfilePath = previousProfile;
		}

		// The install ID the Editor's PlayerPrefs already hold, so the game sees
		// the same one; when there is none, the game creates one in the copy.
		private static Dictionary<string, string> VanillaPrefsCopy()
		{
			var prefs = new Dictionary<string, string>(StringComparer.Ordinal);
			string installId = InstallId.TryGetExistingVanillaInstallId();
			if (installId != null)
			{
				prefs[PrefsKeys.HatchInstallId] = installId;
			}
			return prefs;
		}
	}
}
#endif
