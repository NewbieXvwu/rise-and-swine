using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Rewards;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;

namespace RiseAndSwine.Menus
{
	public class ScoreCounters : WPFMonoBehaviour
	{
		private void Awake()
		{
			EventManager.Connect(new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChangeEvent));
			timeCounter = GameObject.Find("ScoreCounters/TimeCounter");
			timeText = GameObject.Find("ScoreCounters/TimeCounter/TimeCounter").GetComponent<TextMeshPro>();
			timeTextShadow = GameObject.Find("ScoreCounters/TimeCounter/TimeCounter/TimeCounterShadow").GetComponent<TextMeshPro>();
			rewardTimeCounter = rewardTimeCounterObject.GetComponent<RewardTimeCounter>();
		}

		private void OnDestroy()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GameStateChanged>(ReceiveGameStateChangeEvent));
		}

		private void ReceiveGameStateChangeEvent(GameStateChanged newState)
		{
			if (newState.state == LevelManager.GameState.Running)
			{
				running = true;
			}
			else
			{
				running = false;
			}
		}

		private void OnEnable()
		{
			if (WPFMonoBehaviour.levelManager && (WPFMonoBehaviour.levelManager.TimeLimit == 0f || WPFMonoBehaviour.levelManager.m_raceLevel))
			{
				timeCounter.SetActive(false);
			}
			else
			{
				timeCounter.SetActive(true);
				if (rewardTimeCounter.IsActive())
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
			timeLeft = Mathf.Clamp(timeLeft, -99.999f, 99.999f);
			string str = " ";
			if (timeLeft < 0f)
			{
				timeLeft = -timeLeft;
				str = "+";
				if (!isTimerRed)
				{
					WorldText.SetMaterialColor(timeText, new Color(1f, 0.4f, 0.4f));
					isTimerRed = true;
				}
			}
			else if (isTimerRed)
			{
				WorldText.SetMaterialColor(timeText, new Color(1f, 1f, 1f));
				isTimerRed = false;
			}
			int num = (int)timeLeft;
			int num2 = (int)((timeLeft - (float)num) * 1000f) / 10;
			string text = str + num.ToString("D2") + "." + num2.ToString("D2");
			timeText.text = text;
			timeTextShadow.text = text;
		}

		private void Update()
		{
			if (running && timeCounter.activeSelf)
			{
				float time = Time.time;
				if (time - lastTimeUpdate > 0.03f)
				{
					if (rewardTimeCounter != null && rewardTimeCounter.IsActive())
					{
						rewardTimeCounter.UpdateTime();
						return;
					}
					lastTimeUpdate = time;
					UpdateTime(WPFMonoBehaviour.levelManager.TimeLimit - WPFMonoBehaviour.levelManager.TimeElapsed);
				}
			}
		}

		public GameObject rewardTimeCounterObject;

		private RewardTimeCounter rewardTimeCounter;

		private GameObject timeCounter;

		private TextMeshPro timeTextShadow;

		private TextMeshPro timeText;

		private bool running;

		private float lastTimeUpdate;

		private const bool showScoreFloaters = false;

		private bool isTimerRed;
	}
}
