using System;
using UnityEngine;

// The places where the physics replay (PhysicsReplay, Editor) and the SimHost
// (player code) reach into a game session. Every member is null in the game,
// and game code behaves exactly as without them then.
public static class ReplayFixture
{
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

	// The SimHost's stand-in for the real-time clock during an attempt: one
	// fixed step per frame, so neither a controller's pauses nor slow frames
	// reach the game. Real time reaches physics through the sound repeat
	// limit (AudioManager), which decides which sounds play and so the noise
	// that wakes sleeping birds, and through the silent audio clock
	// (AudioOutput); GameTime's real-time deltas pace the daily-challenge
	// crate's slow motion.
	internal static double? RealTime { get; set; }

	internal static bool HasRealTime => RealTime != null;
	internal static float RealTimeSinceStartup => RealTime is double time ? (float)time : Time.realtimeSinceStartup;
}
