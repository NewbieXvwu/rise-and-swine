using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Rewards;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.Menus
{
	public class ScoreCounters : WPFMonoBehaviour
	{
		// The timer shows at most 99.999 seconds either way.
		private const float MaxTimeLeft = 99.999f;

		// The timer turns this red when time runs out.
		private const float RedTimerTint = 0.4f;

		// A time fraction converts through milliseconds to hundredths.
		private const float MillisecondsPerSecond = 1000f;
		private const int MillisecondsPerHundredth = 10;

		// The timer refreshes this often.
		private const float UpdateInterval = 0.03f;

		private void Awake()
		{
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChangeEvent));
			m_timeCounter = GameObject.Find("ScoreCounters/TimeCounter");
			m_timeText = GameObject.Find("ScoreCounters/TimeCounter/TimeCounter").GetComponent<TextMeshPro>();
			m_timeTextShadow = GameObject.Find("ScoreCounters/TimeCounter/TimeCounter/TimeCounterShadow").GetComponent<TextMeshPro>();
			m_rewardTimeCounter = m_rewardTimeCounterObject.GetComponent<RewardTimeCounter>();
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChangeEvent));
		}

		private void ReceiveGameStateChangeEvent(GameStateChanged newState)
		{
			if (newState.state == LevelManager.GameState.Running)
			{
				m_running = true;
			}
			else
			{
				m_running = false;
			}
		}

		private void OnEnable()
		{
			if (WPFMonoBehaviour.levelManager && (WPFMonoBehaviour.levelManager.TimeLimit == 0f || WPFMonoBehaviour.levelManager.IsRaceLevel))
			{
				m_timeCounter.SetActive(false);
			}
			else
			{
				m_timeCounter.SetActive(true);
				if (m_rewardTimeCounter.IsActive())
				{
					UpdateTime(WPFMonoBehaviour.levelManager.OriginalTimeLimit);
				}
				else
				{
					UpdateTime(WPFMonoBehaviour.levelManager.OriginalTimeLimit - WPFMonoBehaviour.levelManager.TimeElapsed);
				}
			}
		}

		private void UpdateTime(float timeLeft)
		{
			timeLeft = Mathf.Clamp(timeLeft, -MaxTimeLeft, MaxTimeLeft);
			string timeSign = " ";
			if (timeLeft < 0f)
			{
				timeLeft = -timeLeft;
				timeSign = "+";
				if (!m_isTimerRed)
				{
					WorldText.SetMaterialColor(m_timeText, new Color(1f, RedTimerTint, RedTimerTint));
					m_isTimerRed = true;
				}
			}
			else if (m_isTimerRed)
			{
				WorldText.SetMaterialColor(m_timeText, new Color(1f, 1f, 1f));
				m_isTimerRed = false;
			}
			int seconds = (int)timeLeft;
			int hundredths = (int)((timeLeft - (float)seconds) * MillisecondsPerSecond) / MillisecondsPerHundredth;
			string formattedTime = timeSign + seconds.ToString("D2") + "." + hundredths.ToString("D2");
			m_timeText.text = formattedTime;
			m_timeTextShadow.text = formattedTime;
		}

		private void Update()
		{
			if (m_running && m_timeCounter.activeSelf)
			{
				float time = Time.time;
				if (time - m_lastTimeUpdate > UpdateInterval)
				{
					if (m_rewardTimeCounter != null && m_rewardTimeCounter.IsActive())
					{
						m_rewardTimeCounter.UpdateTime();
						return;
					}
					m_lastTimeUpdate = time;
					UpdateTime(WPFMonoBehaviour.levelManager.TimeLimit - WPFMonoBehaviour.levelManager.TimeElapsed);
				}
			}
		}

		[FormerlySerializedAs("rewardTimeCounterObject")]
		[SerializeField]
		private GameObject m_rewardTimeCounterObject;

		private RewardTimeCounter m_rewardTimeCounter;

		private GameObject m_timeCounter;

		private TextMeshPro m_timeTextShadow;

		private TextMeshPro m_timeText;

		private bool m_running;

		private float m_lastTimeUpdate;

		private const bool ShowScoreFloaters = false;

		private bool m_isTimerRed;
	}
}
