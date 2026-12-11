using System;
using RiseAndSwine.Construction;
using UnityEngine;

namespace RiseAndSwine.Replay
{
	/// <summary>
	/// The places where the physics replay (PhysicsReplay, Editor) and the SimHost
	/// (player code) reach into a game session. Every member is null in the game,
	/// and game code behaves exactly as without them then.
	/// </summary>
	public static class ReplayFixture
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			ProfilePath = null;
			AttemptSeed = null;
			Scene = null;
			HudInput = null;
			ContraptionInput = null;
			IgnoreFocusLoss = false;
			Offline = false;
			RealTime = null;
		}

		// The fixture's own save folder (WPFPrefs.PersistentDataPath). While it is
		// set, daily challenges stay off, so no wall-clock crate joins the level.
		internal static string ProfilePath { get; set; }

		// The seed of Contraption.GameplayRandom for the contraption being
		// launched, instead of a draw from UnityEngine.Random.
		internal static int? AttemptSeed { get; set; }

		// The attempt's own physics scene, which GamePhysics queries instead of
		// the default one.
		internal static PhysicsScene? Scene { get; set; }

		// The SimHost's player actions run where player input runs: run-bar
		// presses in GuiManager.Update, where pointer input reaches the widgets,
		// and touches in Contraption.Update, after its own pointer touches.
		internal static Action HudInput { get; set; }

		internal static Action<Contraption> ContraptionInput { get; set; }

		// Set while the SimHost runs. The game pauses the level (LevelManager)
		// and the silent audio clock (MusicManager) when its window loses the
		// focus, and a host's window has no user: players that share a display
		// take the focus from each other as they start, and a pause between two
		// steps would stop the attempt.
		internal static bool IgnoreFocusLoss { get; set; }

		// Set while the SimHost runs, and for the whole life of a SimHost player.
		// The game then sends no network request: NetworkManager answers every
		// reachability check with "offline" without asking, as when the player
		// has no connection, and PlayFabRest fails each call before it is sent.
		// A sandbox may review or block outgoing connections, and the SimHost
		// needs none.
		internal static bool Offline { get; set; }

		// The SimHost's stand-in for the real-time clock during an attempt: one
		// fixed step per frame, so neither a controller's pauses nor slow frames
		// reach the game. Real time reaches physics through the sound repeat
		// limit (AudioManager), which decides which sounds play and so the noise
		// that wakes sleeping birds, and through the silent audio clock
		// (AudioOutput); GameTime's real-time deltas pace the daily-challenge
		// crate's slow motion.
		internal static double? RealTime { get; set; }

#if UNITY_EDITOR
		// BundleDataObject's Editor source of episode assets, given the bundle,
		// the asset name and its type: PhysicsReplay sets it when the Editor
		// loads the domain, and so it outlives Play mode. It returns null where
		// the asset comes from the bundle.
		internal static Func<string, string, Type, UnityEngine.Object> EpisodeAsset { get; set; }

#endif
		internal static bool HasRealTime => RealTime != null;
		internal static float RealTimeSinceStartup => RealTime is double time ? (float)time : Time.realtimeSinceStartup;
	}
}
