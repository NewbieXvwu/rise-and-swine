#if UNITY_EDITOR || RS_PLAYER_REPLAY
using System;

namespace RiseAndSwine.Replay
{
	/// <summary>
	/// What a baked run of the level source check found when it compared one
	/// of its files (a scene snapshot or a blueprint's physics trace) with the
	/// binary run's. Only the Editor runs the check, but the replay players
	/// share PhysicsReplay's session file, which lists these.
	/// </summary>
	[Serializable]
	internal sealed class LevelSourceComparison
	{
		// "<level>/scene" or a blueprint's key without the baked prefix.
		public string Key;
		// Empty when the two files were the same byte for byte, otherwise
		// where they first differ.
		public string Difference;
	}
}
#endif
