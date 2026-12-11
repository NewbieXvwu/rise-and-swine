#if UNITY_EDITOR || RS_PLAYER_REPLAY
using System;
using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>The time limit of a Play Mode test driver's or the physics replay's wait, counted only while frames run.</summary>
	// Time.realtimeSinceStartup goes on while the Mac sleeps, as it does every
	// few seconds with the lid closed on battery. A wait measured with it ran out
	// during a sleep and failed on the first frame after it, before the game had
	// a frame to catch up. Each frame here counts at most one second, the most
	// GameTime lets the game's own real-time step advance in one frame, so a
	// sleep or a stopped Editor process (SIGSTOP) counts as one second. The test
	// framework's [Timeout] still bounds the whole test, in Stopwatch time.
	// It lives in the game's code, not in TestSupport, because the physics
	// replay ships in the replay player and TestSupport is Editor-only.
	public sealed class TestTimeout
	{
		private const double MaxFrameSeconds = 1d;

		private readonly double m_limit;
		private double m_elapsed;
		private double m_last;

		public TestTimeout(double seconds)
		{
			m_limit = seconds;
			m_last = Time.realtimeSinceStartupAsDouble;
		}

		/// <summary>Counts the time since the last call, at most one second of it, and says whether the limit has run out. Call it once per frame.</summary>
		public bool Expired()
		{
			double now = Time.realtimeSinceStartupAsDouble;
			m_elapsed += Math.Min(Math.Max(now - m_last, 0d), MaxFrameSeconds);
			m_last = now;
			return m_elapsed >= m_limit;
		}
	}
}
#endif
