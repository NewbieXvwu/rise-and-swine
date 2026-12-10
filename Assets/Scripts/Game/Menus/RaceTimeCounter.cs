using System;
using System.Collections.Generic;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class RaceTimeCounter : WPFMonoBehaviour
	{
		// The race clock stops just under an hour, at 59:59.99, so the minutes
		// never need a third digit.
		private const float MaximumDisplayedTime = 3599.999f;

		// The target label stops just under an hour too, because
		// TimeSpan.Minutes drops the hours and an hour would show as 00:00:00.
		// The original used a slightly lower cap than the clock; both show
		// 59:59.99.
		private const float MaximumTargetTime = 3599.99f;

		private const float MillisecondsPerSecond = 1000f;

		// One hundredth of a second is ten milliseconds.
		private const int MillisecondsPerHundredth = 10;

		private const int SecondsPerMinute = 60;

		// One target color for each of the two time limits, and one for after
		// the last limit.
		private const int TimeLimitColorCount = 3;

		private void Awake()
		{
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChangeEvent));
			m_timeCounter = transform.Find("TimeCounter").gameObject;
			m_timeText = m_timeCounter.GetComponent<TextMeshPro>();
			WorldText.SetMaterialColor(m_timeText, new Color(1f, 1f, 1f));
			m_timeTextShadow = m_timeCounter.transform.Find("TimeCounterShadow").GetComponent<TextMeshPro>();
			m_targetTimeObject = transform.Find("TargetTime").gameObject;
			m_targetTimeText = m_targetTimeObject.GetComponent<TextMeshPro>();
			m_targetTimeTextShadow = m_targetTimeObject.transform.Find("TargetTimeShadow").GetComponent<TextMeshPro>();
			m_timeSeparator = transform.Find("TimeSeparator").gameObject;
		}

		private void Start()
		{
			m_timeLimits = WPFMonoBehaviour.levelManager.TimeLimits;
			UpdateTargetTime();
		}

		public static string FormatTime(float time)
		{
			time = ((time <= MaximumDisplayedTime) ? time : MaximumDisplayedTime);
			int totalSeconds = (int)time;
			int hundredths = (int)((time - (float)totalSeconds) * MillisecondsPerSecond) / MillisecondsPerHundredth;
			int minutes = totalSeconds / SecondsPerMinute;
			totalSeconds -= minutes * SecondsPerMinute;
			return string.Concat(new string[]
			{
				minutes.ToString("D2"),
				":",
				totalSeconds.ToString("D2"),
				":",
				hundredths.ToString("D2")
			});
		}

		private void UpdateTargetTime()
		{
			float targetSeconds = -1f;
			int colorIndex = 2;
			if (WPFMonoBehaviour.levelManager.TimeElapsed <= m_timeLimits[0])
			{
				targetSeconds = m_timeLimits[0];
				colorIndex = 0;
			}
			else if (WPFMonoBehaviour.levelManager.TimeElapsed <= m_timeLimits[1])
			{
				targetSeconds = m_timeLimits[1];
				colorIndex = 1;
			}
			if (targetSeconds != m_currentTargetTime)
			{
				m_currentTargetTime = targetSeconds;
				targetSeconds = Mathf.Min(targetSeconds, MaximumTargetTime);
				WorldText.SetMaterialColor(m_targetTimeText, m_colors[colorIndex]);
				TimeSpan targetTimeSpan = TimeSpan.FromSeconds((double)targetSeconds);
				string targetLabel;
				if (targetSeconds >= 0f)
				{
					targetLabel = string.Format("{0:D2}:{1:D2}:{2:D2}", targetTimeSpan.Minutes, targetTimeSpan.Seconds, targetTimeSpan.Milliseconds / MillisecondsPerHundredth);
				}
				else
				{
					targetLabel = string.Empty;
					if (m_timeSeparator.activeInHierarchy)
					{
						m_timeSeparator.SetActive(false);
					}
				}
				m_targetTimeText.text = targetLabel;
				m_targetTimeTextShadow.text = targetLabel;
			}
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
			if (!WPFMonoBehaviour.levelManager.IsRaceLevel || !(WPFMonoBehaviour.levelManager.CurrentGameMode is BaseGameMode))
			{
				gameObject.SetActive(false);
			}
		}

		private void UpdateTime()
		{
			float elapsed = WPFMonoBehaviour.levelManager.TimeElapsed;
			string formattedTime = RaceTimeCounter.FormatTime(elapsed);
			m_timeText.text = formattedTime;
			m_timeTextShadow.text = formattedTime;
		}

		private void Update()
		{
			if (m_running)
			{
				UpdateTime();
				UpdateTargetTime();
			}
		}

		[SerializeField]
		private Color[] m_colors = new Color[TimeLimitColorCount];

		private GameObject m_timeCounter;

		private TextMeshPro m_timeText;

		private TextMeshPro m_timeTextShadow;

		private GameObject m_targetTimeObject;

		private TextMeshPro m_targetTimeText;

		private TextMeshPro m_targetTimeTextShadow;

		private bool m_running;

		private List<float> m_timeLimits;

		private float m_currentTargetTime;

		private GameObject m_timeSeparator;
	}
}
