using System;
using System.Collections;
using System.Collections.Generic;
using CakeRace;
using Spine.Unity;
using UnityEngine;

public class CakeRaceHUD : WPFMonoBehaviour
{
	private void Awake()
	{
		if (cakeBarAnimation == null)
		{
			cakeBarAnimation = GetComponentInChildren<SpineCompactPlayback>(true);
		}
		if (timer != null)
		{
			timerLabel = timer.GetComponentsInChildren<TextMesh>();
		}
		if (cakeBarAnimation != null)
		{
			cakeBarRenderer = cakeBarAnimation.GetComponentInChildren<MeshRenderer>(true);
		}
		EventManager.Connect(new EventManager.OnEvent<UIEvent>(OnUIEvent));
	}

	private void OnEnable()
	{
		if (WPFMonoBehaviour.levelManager.CurrentGameMode is CakeRaceMode)
		{
			this.cakeRaceMode = (WPFMonoBehaviour.levelManager.CurrentGameMode as CakeRaceMode);
			OnScoreUpdate(0);
			CakeRaceMode mode = this.cakeRaceMode;
			mode.ScoreUpdated += new Action<int>(OnScoreUpdate);
			CakeRaceMode eventSource = this.cakeRaceMode;
			eventSource.CakeCollected += new Action<int>(OnCakeCollected);
			if (raceMeters.Length > 0)
			{
				if (HatchManager.CurrentPlayer != null)
				{
					raceMeters[0].SetPlayerInfo("CAKE_RACE_YOU", Singleton<PlayerProgress>.Instance.Level, true);
				}
				else
				{
					raceMeters[0].SetPlayerInfo("EditorMode", Singleton<PlayerProgress>.Instance.Level, false);
				}
				raceMeters[0].ResetCakes();
			}
			if (raceMeters.Length > 1)
			{
				if (CakeRaceMode.IsPreviewMode)
				{
					raceMeters[1].SetPlayerInfo("PreviewMode", Singleton<PlayerProgress>.Instance.Level, false);
				}
				else if (CakeRaceMode.OpponentReplay != null)
				{
					// A locally generated opponent uses a localization key as its
					// name; online opponents keep their own player name.
					raceMeters[1].SetPlayerInfo(CakeRaceMode.OpponentReplay.GetPlayerName(), CakeRaceMode.OpponentReplay.PlayerLevel, CakeRaceMode.OpponentReplay.IsLocallyGenerated);
				}
				raceMeters[1].ResetCakes();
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
		float intermediateDelay = cakeRaceMode.RaceTimeLeft / 2f;
		StartCoroutine(CoroutineRunner.DelayActionSequence(delegate
		{
			SetTimeBombMode(CakeRaceHUD.TimerMode.Intermediate, false, true);
		}, intermediateDelay, false));
		float criticalDelay = cakeRaceMode.RaceTimeLeft - 10f;
		StartCoroutine(CoroutineRunner.DelayActionSequence(delegate
		{
			SetTimeBombMode(CakeRaceHUD.TimerMode.Critical, false, true);
		}, criticalDelay, false));
	}

	private string GetPlayerName(string playerName)
	{
		string displayName = "guest";
		if (!string.IsNullOrEmpty(playerName))
		{
			if (playerName.Contains("|"))
			{
				string[] nameParts = HatchManager.CurrentPlayer.PlayFabDisplayName.Split(new char[]
				{
					'|'
				});
				displayName = nameParts[0];
			}
			else
			{
				displayName = playerName;
			}
		}
		return displayName;
	}

	private IEnumerator PlayOpponentReplay()
	{
		if (raceMeters.Length <= 1 || CakeRaceMode.OpponentReplay == null)
		{
			yield break;
		}
		cakeRaceMode.OpponentScore = 0;
		raceMeters[1].SetScoreLabel(string.Format("{0:n0}", cakeRaceMode.OpponentScore));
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
				int timeLeftHundredths = cakeRaceMode.RaceTimeLeftInHundrethOfSeconds();
				int cakeCollectTime = CakeRaceMode.OpponentReplay.GetCakeCollectTime(j);
				if (!collected[j] && cakeCollectTime >= 0 && cakeCollectTime >= timeLeftHundredths)
				{
					collected[j] = true;
					collectedCount++;
					cakeRaceMode.OpponentScore += CakeRaceReplay.CalculateCakeScore(false, cakeCollectTime, CakeRaceMode.OpponentReplay.PlayerLevel, CakeRaceMode.OpponentReplay.HasKingsFavoritePart);
					raceMeters[1].EatCake();
					raceMeters[1].SetScoreLabel(string.Format("{0:n0}", cakeRaceMode.OpponentScore));
				}
			}
		}
		yield break;
	}

	public void SetTimeBombMode(TimerMode mode, bool clearAnimations, bool loopAnimation)
	{
		if (clearAnimations)
		{
			timeBombAnimation.state.ClearTracks();
		}
		string animationName = string.Empty;
		for (int i = 0; i < bombAnimations.Count; i++)
		{
			if (bombAnimations[i].Mode == mode)
			{
				animationName = bombAnimations[i].Animation;
				break;
			}
		}
		if (!string.IsNullOrEmpty(animationName))
		{
			timeBombAnimation.state.SetAnimation(timeBombAnimation.state.Tracks.Count, animationName, loopAnimation);
		}
	}

	private void OnDisable()
	{
		if (cakeRaceMode != null)
		{
			CakeRaceMode mode = this.cakeRaceMode;
			mode.ScoreUpdated -= new Action<int>(OnScoreUpdate);
			CakeRaceMode eventSource = this.cakeRaceMode;
			eventSource.CakeCollected -= new Action<int>(OnCakeCollected);
		}
		StopAllCoroutines();
	}

	private IEnumerator CakeBarIntroSequence()
	{
		cakeBarRenderer.enabled = false;
		yield return null;
		if (cakeBarAnimation != null)
		{
			cakeBarAnimation.PlayClip(cakeBarIntroAnimation, false);
		}
		yield return null;
		cakeBarRenderer.enabled = true;
		yield break;
	}

	private void Update()
	{
		if (cakeRaceMode != null)
		{
			SetTimerLabel(cakeRaceMode.RaceTimeLeft);
		}
	}

	private void SetTimerLabel(float totalSeconds)
	{
		if (timerLabel == null || timerLabel.Length < 2)
		{
			return;
		}
		totalSeconds = Mathf.Clamp(totalSeconds, 0f, totalSeconds);
		int minutes = Mathf.FloorToInt(totalSeconds / 60f);
		int seconds = Mathf.FloorToInt(totalSeconds % 60f);
		int hundredths = (int)(100f * (totalSeconds - (float)(minutes * 60 + seconds)));
		timerLabel[0].text = string.Format("{0:00}:{1:00}:{2:00}", minutes, seconds, hundredths);
		timerLabel[1].text = timerLabel[0].text;
	}

	private void OnScoreUpdate(int newScore)
	{
		raceMeters[0].SetScoreLabel(string.Format("{0:n0}", newScore));
	}

	private void OnCakeCollected(int index)
	{
		raceMeters[0].EatCake();
	}

	private void OnUIEvent(UIEvent data)
	{
		UIEvent.Type eventType = data.type;
		if (eventType == UIEvent.Type.CakeRaceTimerStarted)
		{
			InitTimeBombAnimations();
		}
	}

	[SerializeField]
	private List<TimerModePair> bombAnimations;

	[SerializeField]
	private SpineCompactPlayback cakeBarAnimation;

	[SerializeField]
	private string cakeBarIntroAnimation;

	[SerializeField]
	private CakeRaceMeter[] raceMeters;

	[SerializeField]
	private SkeletonAnimation timeBombAnimation;

	[SerializeField]
	private GameObject timer;

	private MeshRenderer cakeBarRenderer;

	private CakeRaceMode cakeRaceMode;

	private TextMesh[] timerLabel;

	private const string TimerFormat = "{0:00}:{1:00}:{2:00}";

	private const string ScoreFormat = "{0:n0}";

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
