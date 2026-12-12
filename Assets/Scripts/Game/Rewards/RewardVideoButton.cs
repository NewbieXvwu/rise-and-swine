using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Rewards
{
	public class RewardVideoButton : WPFMonoBehaviour
	{
		// The button shrinks over the last this-many seconds of the level.
		private const float ShrinkRange = 0.3f;

		private void Awake()
		{
			if (!RewardVideoManager.AddTimeRewardOnLevelStart)
			{
				RewardVideoManager.HadRewardAlready = false;
			}
			EventManager.Connect(this, new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChange));
		}

		private void Update()
		{
			if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Running && updateRunning)
			{
				float timeLeft = WPFMonoBehaviour.levelManager.TimeLimit - WPFMonoBehaviour.levelManager.TimeElapsed;
				if (timeLeft < ShrinkRange)
				{
					if (timeLeft > float.Epsilon)
					{
						transform.localScale = new Vector3(timeLeft / ShrinkRange, timeLeft / ShrinkRange, 1f);
					}
					else
					{
						hideThisSession = true;
						transform.localScale = Vector3.zero;
						updateRunning = false;
					}
				}
			}
		}

		private void AddTime()
		{
			WPFMonoBehaviour.levelManager.AddToTimeLimit((float)RewardVideoManager.TimeToReward);
			RewardVideoManager.AddTimeRewardOnLevelStart = false;
			RewardVideoManager.HadRewardAlready = true;
			ShowTimer();
		}

		private void ShowTimer()
		{
			if (m_timerCounter)
			{
				m_timerCounter.GetComponent<RewardTimeCounter>().GiveReward(true);
			}
		}

		private void ShowButton()
		{
			SetTimeToButton();
			gameObject.SetActive(true);
		}

		private void SetTimeToButton()
		{
			Transform transform = gameObject.transform.Find("TimeRewardCount");
			if (!transform)
			{
				Debug.LogError("RewardVideoButton: no TimeRewardCount child", this);
				return;
			}
			Transform shadowTransform = transform.Find("TimeRewardCountShadow");
			if (transform != null && shadowTransform != null)
			{
				TextMeshPro component = transform.GetComponent<TextMeshPro>();
				TextMeshPro shadowText = shadowTransform.GetComponent<TextMeshPro>();
				if (component != null && shadowText != null)
				{
					string text = string.Format(m_timeFormat, RewardVideoManager.TimeToReward);
					component.text = text;
					shadowText.text = text;
				}
			}
			else
			{
				Debug.LogError("RewardVideoButton: no TimeRewardCount/TimeRewardCountShadow child", this);
			}
		}

		private void ReceiveGameStateChange(GameStateChanged uiEvent)
		{
			LevelManager.GameState state = uiEvent.state;
			if (state == LevelManager.GameState.Building)
			{
				hideThisSession = false;
				RewardVideoManager.TimeToReward = 2;
				if (RewardVideoManager.AddTimeRewardOnLevelStart)
				{
					RewardVideoManager.AddTimeRewardOnLevelStart = false;
					RewardVideoManager.HadRewardAlready = true;
					RewardVideoManager.AddTimeRewardCounterOnLevelStart = true;
					if (GameTime.IsPaused())
					{
						GameTime.Pause(false);
					}
					AddTime();
				}
				else if (!gameObject.activeInHierarchy && IsAllowedToShow())
				{
					ShowButton();
				}
			}
		}

		public bool IsAllowedToShow()
		{
			return WPFMonoBehaviour.levelManager.TimeLimit > 0f && !WPFMonoBehaviour.levelManager.IsRaceLevel && !RewardVideoManager.HadRewardAlready && !WPFMonoBehaviour.levelManager.IsTimeChallengesCompleted();
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChange));
			RewardVideoManager.AddTimeRewardCounterOnLevelStart = false;
		}

		public void AddRewardOnRetryLevel()
		{
			if (RewardVideoManager.HadRewardAlready)
			{
				RewardVideoManager.AddTimeRewardOnLevelStart = true;
			}
		}

		public void StartRewardVideo()
		{
			if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Completed)
			{
				if (!gameObject.activeInHierarchy)
				{
					return;
				}
				RewardVideoManager.HadRewardAlready = true;
				if (WPFMonoBehaviour.levelManager.gameState == LevelManager.GameState.Completed)
				{
					AddRewardOnRetryLevel();
					EventManager.Send(new UIEvent(UIEvent.Type.ReplayLevel));
					return;
				}
				AddTime();
				if (m_previewMenu)
				{
					PreviewMenu component = m_previewMenu.GetComponent<PreviewMenu>();
					if (component)
					{
						component.UpdateChallenges();
					}
				}
			}
			else
			{
				gameObject.SetActive(false);
			}
		}

		private void OnEnable()
		{
			if (!hideThisSession)
			{
				transform.localScale = Vector3.one;
			}
			updateRunning = true;
			if (!IsAllowedToShow())
			{
				gameObject.SetActive(false);
			}
			if (RewardVideoManager.HadRewardAlready)
			{
				ShowTimer();
			}
			SetTimeToButton();
		}

		private void Start()
		{
			if (RewardVideoManager.HadRewardAlready)
			{
				ShowTimer();
			}
			if (WPFMonoBehaviour.levelManager.TimeLimit <= float.Epsilon || WPFMonoBehaviour.levelManager.IsRaceLevel || RewardVideoManager.HadRewardAlready || WPFMonoBehaviour.levelManager.IsTimeChallengesCompleted())
			{
				gameObject.SetActive(false);
			}
			else
			{
				SetTimeToButton();
			}
		}

		public GameObject m_timerCounter;

		public GameObject m_previewMenu;

		public string m_timeFormat;

		private bool hideThisSession;

		private bool updateRunning = true;
	}
}
