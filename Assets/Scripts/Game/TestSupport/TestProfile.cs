#if UNITY_EDITOR
using System.IO;
using System.Reflection;
using RiseAndSwine.Saves;

namespace RiseAndSwine.TestSupport
{
	/// <summary>Points the game's saves at a test profile.</summary>
	// Points the game's saves at a test profile. The PlayMode tests share one Play
	// session, and GameProgress is a DontDestroyOnLoad singleton that loads its
	// data once, from the profile of whichever test booted the game first; every
	// later test must rebind it to its own profile, or it reads that test's
	// unlocks and saves into a deleted folder.
	public static class TestProfile
	{
		public static void Use(string directory)
		{
			WPFPrefs.TestProfilePath = directory != null ? Path.GetFullPath(directory) : null;
			if (directory == null || !GameProgress.Initialized)
			{
				return;
			}
			// ChangePlayer reloads only for a new player; clear the current one so
			// it reads Progress.dat from the new folder (a new profile starts fresh).
			typeof(GameProgress).GetField("m_currentPlayer", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, null);
			GameProgress.ChangePlayer(string.Empty);
		}

		/// <summary>Ends a test's use of its profile: stops autosave and puts back the profile path it replaced.</summary>
		// The game keeps running after the test, still holding the test profile's
		// progress. With autosave on it keeps saving it, today into the test's
		// own folder, where the write fails once the test has deleted it; no test
		// should rely on that failure to keep its progress out of other saves.
		// The next test's Use, or the next boot, turns autosave back on. Every
		// type that calls Use ends with this (tools/namecheck TestProfileChecks).
		public static void Leave(string previousProfile)
		{
			GameProgress.StopAutoSaveForTests();
			WPFPrefs.TestProfilePath = previousProfile;
		}
	}
}
#endif
