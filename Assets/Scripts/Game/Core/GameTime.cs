using RiseAndSwine.Replay;
using RiseAndSwine.SpineBake;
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
				if (m_isFixedUpdate)
				{
					return m_fixedUpdateRealTimeDelta;
				}
				return m_realTimeDelta;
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
			return m_paused;
		}

		public static void Pause(bool pause)
		{
			m_paused = pause;
			if (pause)
			{
				Time.timeScale = 0f;
			}
			else
			{
				Time.timeScale = 1f;
			}
			EventManager.Send(new GameTimePaused(m_paused));
		}

		public void ExternalPause(string msg)
		{
			if (msg == "true")
			{
				if (!m_isExternalPaused)
				{
					m_prevPaused = m_paused;
				}
				m_isExternalPaused = true;
				Pause(true);
			}
			else if (msg == "false")
			{
				m_isExternalPaused = false;
				if (!m_prevPaused)
				{
					Pause(false);
				}
			}
		}

		private void Awake()
		{
			DontDestroyOnLoad(this);
			m_instance = this;
		}

		private void Update()
		{
			m_isFixedUpdate = false;
			if (CaptureRealtime)
			{
				m_realTimeDelta = CaptureRealtimeFrozen ? 0f : Time.captureDeltaTime;
				return;
			}
#if DEVELOPMENT_BUILD || UNITY_EDITOR || RS_CAPTURE
			if (CapturePinRealtime)
			{
				m_realTimeDelta = Time.captureDeltaTime;
				return;
			}
#endif
			float realtimeSinceStartup = ReplayFixture.RealTimeSinceStartup;
			m_realTimeDelta = realtimeSinceStartup - m_previousRealTime;
			m_realTimeDelta = Mathf.Clamp(m_realTimeDelta, 0f, 1f);
			m_previousRealTime = realtimeSinceStartup;
		}

		private void FixedUpdate()
		{
			m_isFixedUpdate = true;
			if (CaptureRealtime)
			{
				m_fixedUpdateRealTimeDelta = Time.fixedDeltaTime;
				return;
			}
			float realtimeSinceStartup = ReplayFixture.RealTimeSinceStartup;
			m_fixedUpdateRealTimeDelta = realtimeSinceStartup - m_previousFixedUpdateTime;
			m_fixedUpdateRealTimeDelta = Mathf.Clamp(m_fixedUpdateRealTimeDelta, 0f, 1f);
			m_previousFixedUpdateTime = realtimeSinceStartup;
		}

		// The baked Spine player's real-time clock is this one; SpineBake does
		// not reference the game, so the game hands it over.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ProvideSpineRealTime() => SpineCompactPlayback.RealTimeDelta = () => RealTimeDelta;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			CaptureRealtime = false;
			CaptureRealtimeFrozen = false;
#if DEVELOPMENT_BUILD || UNITY_EDITOR || RS_CAPTURE
			CapturePinRealtime = false;
#endif
			m_instance = null;
			m_realTimeDelta = 0f;
			m_previousRealTime = 0f;
			m_previousFixedUpdateTime = 0f;
			m_fixedUpdateRealTimeDelta = 0f;
			m_isFixedUpdate = false;
			m_paused = false;
			m_prevPaused = false;
			m_isExternalPaused = false;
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
