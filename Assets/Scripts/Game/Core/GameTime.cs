using RiseAndSwine.Replay;
using UnityEngine;

namespace RiseAndSwine.Core
{
	/// <summary>The game's pause state and the delta times game code reads, so a pause, the screenshot harness and the replay tools can all control time in one place.</summary>
	public class GameTime : MonoBehaviour
	{
		// The screenshot harness advances game time by Time.captureDeltaTime per
		// frame; realtime-driven animations must follow the same clock or they
		// move by wall-clock time between two captures of the same frame.
		public static bool CaptureRealtime { get; internal set; }

		internal static bool CaptureRealtimeFrozen { get; set; }

#if DEVELOPMENT_BUILD || UNITY_EDITOR || RS_CAPTURE
		// Set by the screenshot harness for -rs-capture-pin-realtime: pins the
		// Update delta to captureDeltaTime during startup, before CaptureRealtime
		// is on. It lives here so the game does not reference the harness.
		internal static bool CapturePinRealtime { get; set; }
#endif

		public static float RealTimeDelta
		{
			get
			{
				if (GameTime.m_isFixedUpdate)
				{
					return GameTime.m_fixedUpdateRealTimeDelta;
				}
				return GameTime.m_realTimeDelta;
			}
		}

		public static float DeltaTime
		{
			get
			{
				return Time.deltaTime;
			}
		}

		public static bool IsPaused()
		{
			return GameTime.m_paused;
		}

		public static void Pause(bool pause)
		{
			GameTime.m_paused = pause;
			if (pause)
			{
				Time.timeScale = 0f;
			}
			else
			{
				Time.timeScale = 1f;
			}
			EventManager.Send(new GameTimePaused(GameTime.m_paused));
		}

		public void ExternalPause(string msg)
		{
			if (msg == "true")
			{
				if (!GameTime.m_isExternalPaused)
				{
					GameTime.m_prevPaused = GameTime.m_paused;
				}
				GameTime.m_isExternalPaused = true;
				GameTime.Pause(true);
			}
			else if (msg == "false")
			{
				GameTime.m_isExternalPaused = false;
				if (!GameTime.m_prevPaused)
				{
					GameTime.Pause(false);
				}
			}
		}

		private void Awake()
		{
			DontDestroyOnLoad(this);
			GameTime.m_instance = this;
		}

		private void Update()
		{
			GameTime.m_isFixedUpdate = false;
			if (GameTime.CaptureRealtime)
			{
				GameTime.m_realTimeDelta = CaptureRealtimeFrozen ? 0f : Time.captureDeltaTime;
				return;
			}
#if DEVELOPMENT_BUILD || UNITY_EDITOR || RS_CAPTURE
			if (GameTime.CapturePinRealtime)
			{
				GameTime.m_realTimeDelta = Time.captureDeltaTime;
				return;
			}
#endif
			float realtimeSinceStartup = ReplayFixture.RealTimeSinceStartup;
			GameTime.m_realTimeDelta = realtimeSinceStartup - GameTime.m_previousRealTime;
			GameTime.m_realTimeDelta = Mathf.Clamp(GameTime.m_realTimeDelta, 0f, 1f);
			GameTime.m_previousRealTime = realtimeSinceStartup;
		}

		private void FixedUpdate()
		{
			GameTime.m_isFixedUpdate = true;
			if (GameTime.CaptureRealtime)
			{
				GameTime.m_fixedUpdateRealTimeDelta = Time.fixedDeltaTime;
				return;
			}
			float realtimeSinceStartup = ReplayFixture.RealTimeSinceStartup;
			GameTime.m_fixedUpdateRealTimeDelta = realtimeSinceStartup - GameTime.m_previousFixedUpdateTime;
			GameTime.m_fixedUpdateRealTimeDelta = Mathf.Clamp(GameTime.m_fixedUpdateRealTimeDelta, 0f, 1f);
			GameTime.m_previousFixedUpdateTime = realtimeSinceStartup;
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			GameTime.CaptureRealtime = false;
			GameTime.CaptureRealtimeFrozen = false;
#if DEVELOPMENT_BUILD || UNITY_EDITOR || RS_CAPTURE
			GameTime.CapturePinRealtime = false;
#endif
			GameTime.m_instance = null;
			GameTime.m_realTimeDelta = 0f;
			GameTime.m_previousRealTime = 0f;
			GameTime.m_previousFixedUpdateTime = 0f;
			GameTime.m_fixedUpdateRealTimeDelta = 0f;
			GameTime.m_isFixedUpdate = false;
			GameTime.m_paused = false;
			GameTime.m_prevPaused = false;
			GameTime.m_isExternalPaused = false;
		}

		private static GameTime m_instance;

		private static float m_realTimeDelta;

		private static float m_previousRealTime;

		private static float m_previousFixedUpdateTime;

		private static float m_fixedUpdateRealTimeDelta;

		private static bool m_isFixedUpdate;

		private static bool m_paused;

		private static bool m_prevPaused;

		private static bool m_isExternalPaused;
	}
}
