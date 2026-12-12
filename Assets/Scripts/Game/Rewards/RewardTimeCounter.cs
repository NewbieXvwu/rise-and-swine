using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public class RewardTimeCounter : WPFMonoBehaviour
	{
		// Red and blue of the reddened timer text once the time is up.
		private const float TimeUpTint = 0.4f;

		// Where the timer background moves to, and how tall it grows, when the
		// counter appears.
		private const float ShownBackgroundY = -0.88f;

		private const float ShownBackgroundYScale = 1.8f;

		// The text shows seconds and hundredths: the fraction is first taken in
		// milliseconds, then divided down.
		private const float MillisecondsPerSecond = 1000f;

		private const int MillisecondsPerHundredth = 10;

		// Default length of the appear animation, in seconds.
		private const float DefaultAnimationSeconds = 0.25f;

		private void Awake()
		{
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChangeEvent));
			m_timeText = m_timeRewardText.GetComponent<TextMeshPro>();
			m_timeTextShadow = m_timeRewardTextShadow.GetComponent<TextMeshPro>();
		}

		private void Start()
		{
		}

		public bool IsActive()
		{
			return gameObject.activeInHierarchy && m_isRunning;
		}

		public bool IsRunning => gameObject.activeInHierarchy && m_isRunning;

		public void GiveReward(bool activates)
		{
			if (!m_isSetuped)
			{
				m_timeReward = (float)RewardVideoManager.TimeToReward;
				UpdateText(m_timeReward);
				SetupCounter();
				m_isRunning = true;
			}
			if (activates)
			{
				gameObject.SetActive(true);
			}
		}

		private void OnEnable()
		{
			if (!gameObject.activeSelf || !m_isSetuped)
			{
				gameObject.SetActive(false);
			}
		}

		private void ReceiveGameStateChangeEvent(GameStateChanged newState)
		{
			if (newState.state == LevelManager.GameState.Running)
			{
				if (RewardVideoManager.AddTimeRewardCounterOnLevelStart)
				{
					GiveReward(true);
					RewardVideoManager.AddTimeRewardCounterOnLevelStart = false;
				}
				if (m_isSetuped && m_wasStopped && m_needRestart)
				{
					m_isRunning = true;
					m_needRestart = false;
				}
			}
			else if (newState.state == LevelManager.GameState.Building && m_isSetuped)
			{
				UpdateText(m_timeReward);
				m_timeReward = (float)RewardVideoManager.TimeToReward;
				m_timeLeft = m_timeReward;
				Stop();
			}
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChangeEvent));
		}

		private void Stop()
		{
			m_wasStopped = true;
			m_isRunning = false;
			m_timeLeft = 0f;
			m_needRestart = true;
			WorldText.SetMaterialColor(m_timeText, new Color(1f, 1f, 1f));
		}

		public void UpdateTime()
		{
			if (!WPFMonoBehaviour.levelManager.TimeStarted)
			{
				return;
			}
			m_timeLeft -= Time.deltaTime;
			if (m_wasStopped)
			{
				m_timeLeft = m_timeReward;
				m_wasStopped = false;
				WorldText.SetMaterialColor(m_timeText, new Color(1f, 1f, 1f));
			}
			if (m_timeLeft <= float.Epsilon)
			{
				m_wasStopped = true;
				m_isRunning = false;
				m_timeLeft = 0f;
				WorldText.SetMaterialColor(m_timeText, new Color(1f, TimeUpTint, TimeUpTint));
			}
			UpdateText(m_timeLeft);
		}

		private void SetupCounter()
		{
			SetTime((float)RewardVideoManager.TimeToReward);
			m_timerBackgroundOldYPosition = m_timerBackground.transform.localPosition.y;
			m_timerBackgroundNewYPosition = ShownBackgroundY;
			m_timerBackgroundOldYScale = m_timerBackground.transform.localScale.y;
			m_timerBackgroundNewYScale = ShownBackgroundYScale;
			m_timerDefaultScale = m_timeRewardText.transform.localScale;
			m_timeRewardText.transform.localScale = Vector3.zero;
			m_animationRunning = true;
			m_isSetuped = true;
		}

		private void Update()
		{
			if (m_animationRunning)
			{
				m_timerBackground.transform.localPosition = new Vector3(m_timerBackground.transform.localPosition.x, Mathf.SmoothStep(m_timerBackgroundOldYPosition, m_timerBackgroundNewYPosition, m_elapsedAnimationTime / m_animationTime), m_timerBackground.transform.localPosition.z);
				m_timerBackground.transform.localScale = new Vector3(m_timerBackground.transform.localScale.x, Mathf.SmoothStep(m_timerBackgroundOldYScale, m_timerBackgroundNewYScale, m_elapsedAnimationTime / m_animationTime), m_timerBackground.transform.localScale.z);
				m_timeRewardText.transform.localScale = Vector3.Lerp(Vector3.zero, m_timerDefaultScale, m_elapsedAnimationTime / m_animationTime);
				m_elapsedAnimationTime += Time.deltaTime;
				if (m_elapsedAnimationTime >= m_animationTime)
				{
					m_animationRunning = false;
					m_elapsedAnimationTime = 0f;
				}
			}
		}

		private void UpdateText(float time)
		{
			int seconds = (int)time;
			int centiseconds = (int)((time - (float)seconds) * MillisecondsPerSecond) / MillisecondsPerHundredth;
			string text = "+" + seconds.ToString("D2") + "." + centiseconds.ToString("D2");
			if (m_timeText)
			{
				m_timeText.text = text;
				m_timeTextShadow.text = text;
			}
		}

		public void SetTime(float timeAdd)
		{
			m_timeReward = timeAdd;
		}

		[SerializeField]
		private GameObject m_timeRewardText;

		[SerializeField]
		private GameObject m_timeRewardTextShadow;

		[SerializeField]
		private GameObject m_rewardVideoButtonObject;

		[SerializeField]
		private GameObject m_timerBackground;

		private TextMeshPro m_timeText;

		private TextMeshPro m_timeTextShadow;

		private float m_timeReward;

		private float m_timeLeft;

		private bool m_wasStopped = true;

		private bool m_isRunning;

		private bool m_isSetuped;

		private bool m_needRestart;

		private bool m_animationRunning;

		private float m_timerBackgroundOldYPosition;

		private float m_timerBackgroundNewYPosition;

		private float m_timerBackgroundOldYScale;

		private float m_timerBackgroundNewYScale;

		private Vector3 m_timerDefaultScale;

		private float m_animationTime = DefaultAnimationSeconds;

		private float m_elapsedAnimationTime;
	}
}
