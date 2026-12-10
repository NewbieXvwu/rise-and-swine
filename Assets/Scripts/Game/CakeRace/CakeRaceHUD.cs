using System;
using System.Collections;
using System.Collections.Generic;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Online;
using RiseAndSwine.Saves;
using RiseAndSwine.SpineBake;
using TMPro;
using UnityEngine;
using UnityEngine.Serialization;

namespace RiseAndSwine.CakeRace
{
	public class CakeRaceHUD : WPFMonoBehaviour
	{
		// The time bomb turns critical when this many seconds of the race are left.
		private const float CriticalTimeLeftSeconds = 10f;

		// Timer label arithmetic: seconds per minute, and hundredths per second.
		private const float SecondsPerMinute = 60f;

		private const int WholeSecondsPerMinute = 60;

		private const float HundredthsPerSecond = 100f;

		private void Awake()
		{
			if (m_timer != null)
			{
				m_timerLabel = m_timer.GetComponentsInChildren<TextMeshPro>();
			}
			if (m_cakeBarAnimation != null)
			{
				m_cakeBarRenderer = m_cakeBarAnimation.GetComponent<MeshRenderer>();
			}
			EventManager.Connect(this, new EventManager.OnEvent<UIEvent>(OnUIEvent));
		}

		private void OnEnable()
		{
			if (WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode)
			{
				this.m_cakeRaceMode = (WPFMonoBehaviour.levelManager.CurrentGameMode as CakeRaceMode);
				OnScoreUpdate(0);
				CakeRaceMode mode = this.m_cakeRaceMode;
				mode.ScoreUpdated += new Action<int>(OnScoreUpdate);
				CakeRaceMode eventSource = this.m_cakeRaceMode;
				eventSource.CakeCollected += new Action<int>(OnCakeCollected);
				if (m_raceMeters.Length > 0)
				{
					if (HatchManager.CurrentPlayer != null)
					{
						m_raceMeters[0].SetPlayerInfo("CAKE_RACE_YOU", Singleton<PlayerProgress>.Instance.Level, true);
					}
					else
					{
						m_raceMeters[0].SetPlayerInfo("EditorMode", Singleton<PlayerProgress>.Instance.Level, false);
					}
					m_raceMeters[0].ResetCakes();
				}
				if (m_raceMeters.Length > 1)
				{
					if (CakeRaceMode.IsPreviewMode)
					{
						m_raceMeters[1].SetPlayerInfo("PreviewMode", Singleton<PlayerProgress>.Instance.Level, false);
					}
					else if (CakeRaceMode.OpponentReplay != null)
					{
						// A locally generated opponent uses a localization key as its
						// name; online opponents keep their own player name.
						m_raceMeters[1].SetPlayerInfo(CakeRaceMode.OpponentReplay.GetPlayerName(), CakeRaceMode.OpponentReplay.PlayerLevel, CakeRaceMode.OpponentReplay.IsLocallyGenerated);
					}
					m_raceMeters[1].ResetCakes();
				}
				StartCoroutine(CakeBarIntroSequence());
				if (!CakeRaceMode.IsPreviewMode)
				{
					StartCoroutine(PlayOpponentReplay());
				}
			}
			else
			{
				gameObject.SetActive(false);
			}
			if (gameObject.activeInHierarchy)
			{
				StartCoroutine(CoroutineRunner.DelayFrames(delegate
				{
					SetTimeBombMode(CakeRaceHUD.TimerMode.Intro, true, false);
					SetTimeBombMode(CakeRaceHUD.TimerMode.Normal, false, true);
				}, 1));
			}
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<UIEvent>(OnUIEvent));
		}

		private void InitTimeBombAnimations()
		{
			float intermediateDelay = m_cakeRaceMode.RaceTimeLeft / 2f;
			StartCoroutine(CoroutineRunner.DelayActionSequence(delegate
			{
				SetTimeBombMode(CakeRaceHUD.TimerMode.Intermediate, false, true);
			}, intermediateDelay, false));
			float criticalDelay = m_cakeRaceMode.RaceTimeLeft - CriticalTimeLeftSeconds;
			StartCoroutine(CoroutineRunner.DelayActionSequence(delegate
			{
				SetTimeBombMode(CakeRaceHUD.TimerMode.Critical, false, true);
			}, criticalDelay, false));
		}

		private IEnumerator PlayOpponentReplay()
		{
			if (m_raceMeters.Length <= 1 || CakeRaceMode.OpponentReplay == null)
			{
				yield break;
			}
			m_cakeRaceMode.OpponentScore = 0;
			m_raceMeters[1].SetScoreLabel(string.Format("{0:n0}", m_cakeRaceMode.OpponentScore));
			bool[] collected = new bool[CakeRaceMode.OpponentReplay.GetCollectedCakeCount()];
			for (int i = 0; i < collected.Length; i++)
			{
				collected[i] = false;
			}
			int collectedCount = 0;
			while (collectedCount < CakeRaceMode.OpponentReplay.GetCollectedCakeCount())
			{
				yield return null;
				for (int j = 0; j < collected.Length; j++)
				{
					int timeLeftHundredths = m_cakeRaceMode.RaceTimeLeftInHundrethOfSeconds();
					int cakeCollectTime = CakeRaceMode.OpponentReplay.GetCakeCollectTime(j);
					if (!collected[j] && cakeCollectTime >= 0 && cakeCollectTime >= timeLeftHundredths)
					{
						collected[j] = true;
						collectedCount++;
						m_cakeRaceMode.OpponentScore += CakeRaceReplay.CalculateCakeScore(false, cakeCollectTime, CakeRaceMode.OpponentReplay.PlayerLevel, CakeRaceMode.OpponentReplay.HasKingsFavoritePart);
						m_raceMeters[1].EatCake();
						m_raceMeters[1].SetScoreLabel(string.Format("{0:n0}", m_cakeRaceMode.OpponentScore));
					}
				}
			}
			yield break;
		}

		public void SetTimeBombMode(TimerMode mode, bool clearAnimations, bool loopAnimation)
		{
			if (clearAnimations)
			{
				m_timeBombAnimation.State.ClearTracks();
			}
			string animationName = string.Empty;
			for (int i = 0; i < m_bombAnimations.Count; i++)
			{
				if (m_bombAnimations[i].Mode == mode)
				{
					animationName = m_bombAnimations[i].Animation;
					break;
				}
			}
			if (!string.IsNullOrEmpty(animationName))
			{
				m_timeBombAnimation.State.SetAnimation(m_timeBombAnimation.State.Tracks.Count, animationName, loopAnimation);
			}
		}

		private void OnDisable()
		{
			if (m_cakeRaceMode != null)
			{
				CakeRaceMode mode = this.m_cakeRaceMode;
				mode.ScoreUpdated -= new Action<int>(OnScoreUpdate);
				CakeRaceMode eventSource = this.m_cakeRaceMode;
				eventSource.CakeCollected -= new Action<int>(OnCakeCollected);
			}
			StopAllCoroutines();
		}

		private IEnumerator CakeBarIntroSequence()
		{
			m_cakeBarRenderer.enabled = false;
			yield return null;
			if (m_cakeBarAnimation != null)
			{
				m_cakeBarAnimation.State.SetAnimation(0, m_cakeBarIntroAnimation, false);
			}
			yield return null;
			m_cakeBarRenderer.enabled = true;
			yield break;
		}

		private void Update()
		{
			if (m_cakeRaceMode != null)
			{
				SetTimerLabel(m_cakeRaceMode.RaceTimeLeft);
			}
		}

		private void SetTimerLabel(float totalSeconds)
		{
			if (m_timerLabel == null || m_timerLabel.Length < 2)
			{
				return;
			}
			totalSeconds = Mathf.Clamp(totalSeconds, 0f, totalSeconds);
			int minutes = Mathf.FloorToInt(totalSeconds / SecondsPerMinute);
			int seconds = Mathf.FloorToInt(totalSeconds % SecondsPerMinute);
			int hundredths = (int)(HundredthsPerSecond * (totalSeconds - (float)(minutes * WholeSecondsPerMinute + seconds)));
			m_timerLabel[0].text = string.Format("{0:00}:{1:00}:{2:00}", minutes, seconds, hundredths);
			m_timerLabel[1].text = m_timerLabel[0].text;
		}

		private void OnScoreUpdate(int newScore)
		{
			m_raceMeters[0].SetScoreLabel(string.Format("{0:n0}", newScore));
		}

		private void OnCakeCollected(int index)
		{
			m_raceMeters[0].EatCake();
		}

		private void OnUIEvent(UIEvent data)
		{
			UIEvent.Type eventType = data.type;
			if (eventType == UIEvent.Type.CakeRaceTimerStarted)
			{
				InitTimeBombAnimations();
			}
		}

		[FormerlySerializedAs("bombAnimations")]
		[SerializeField]
		private List<TimerModePair> m_bombAnimations;

		[FormerlySerializedAs("cakeBarAnimation")]
		[SerializeField]
		private SpineCompactPlayback m_cakeBarAnimation;

		[FormerlySerializedAs("cakeBarIntroAnimation")]
		[SerializeField]
		private string m_cakeBarIntroAnimation;

		[FormerlySerializedAs("raceMeters")]
		[SerializeField]
		private CakeRaceMeter[] m_raceMeters;

		[FormerlySerializedAs("timeBombAnimation")]
		[SerializeField]
		private SpineCompactPlayback m_timeBombAnimation;

		[FormerlySerializedAs("timer")]
		[SerializeField]
		private GameObject m_timer;

		private MeshRenderer m_cakeBarRenderer;

		private CakeRaceMode m_cakeRaceMode;

		private TextMeshPro[] m_timerLabel;

		public enum TimerMode
		{
			Intro,
			Normal,
			Intermediate,
			Critical,
			TimesUp
		}

		[Serializable]
		private struct TimerModePair
		{
			public TimerMode Mode
			{
				get
				{
					return m_mode;
				}
			}

			public string Animation
			{
				get
				{
					return m_animation;
				}
			}

			[SerializeField]
			private TimerMode m_mode;

			[SerializeField]
			private string m_animation;
		}
	}
}
