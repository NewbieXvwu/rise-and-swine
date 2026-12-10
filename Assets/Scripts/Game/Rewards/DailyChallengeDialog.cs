using System;
using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using TMPro;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Localization;
using RiseAndSwine.Menus;
using RiseAndSwine.Presentation;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using UnityEngine.Serialization;

namespace RiseAndSwine.Rewards
{
	public class DailyChallengeDialog : WPFMonoBehaviour
	{
		// The dialog sits this far in front of the HUD camera.
		private const float CameraDistance = 10f;

		// A level selection screen shows 15 levels per page, on three pages.
		private const int LevelsPerPage = 15;

		private const int LastPage = 3;

		// Index of the last episode; skipping past its last level wraps
		// around to the first episode.
		private const int LastEpisodeIndex = 5;

		private static Vector3 DefaultPosition
		{
			get
			{
				if (WPFMonoBehaviour.hudCamera)
				{
					return WPFMonoBehaviour.hudCamera.transform.position + Vector3.forward * CameraDistance;
				}
				return Vector3.zero;
			}
		}

		public static bool DialogOpen
		{
			get
			{
				return DailyChallengeDialog.s_dialogOpen;
			}
		}

		private void Awake()
		{
			DailyChallengeDialog.s_instance = this;
			m_localizer = new RefreshLocalizer(transform.Find("TimeLeft/Text").GetComponent<TextMeshPro>());
			m_localizer.Update = (() => string.Format("{0}h {1}m", Singleton<DailyChallenge>.Instance.DailyChallengeTimeLeft.Hours, Singleton<DailyChallenge>.Instance.DailyChallengeTimeLeft.Minutes));
			DontDestroyOnLoad(this);
			SceneManager.sceneLoaded += OnSceneLoaded;
		}

		private void OnEnable()
		{
			Singleton<GuiManager>.Instance.GrabPointer(this);
			Singleton<KeyListener>.Instance.GrabFocus(this);
			KeyListener.keyReleased += HandleKeyRelease;
			EventManager.Send(new UIEvent(UIEvent.Type.OpenedDailyChallengeDialog));
			StartCoroutine(UpdateTimeLeft());
			DailyChallengeDialog.s_dialogOpen = true;
		}

		private void OnDisable()
		{
			if (Singleton<GuiManager>.IsInstantiated())
			{
				Singleton<GuiManager>.Instance.ReleasePointer(this);
			}
			if (Singleton<KeyListener>.IsInstantiated())
			{
				Singleton<KeyListener>.Instance.ReleaseFocus(this);
			}
			EventManager.Send(new UIEvent(UIEvent.Type.ClosedDailyChallengeDialog));
			KeyListener.keyReleased -= HandleKeyRelease;
			DailyChallengeDialog.s_dialogOpen = false;
		}

		private void HandleKeyRelease(KeyCode key)
		{
			if (key == KeyCode.Escape)
			{
				Close();
			}
		}

		private void OnDestroy()
		{
			m_localizer.Dispose();
			SceneManager.sceneLoaded -= OnSceneLoaded;
		}

		public static DailyChallengeDialog Create()
		{
			if (DailyChallengeDialog.s_instance)
			{
				return DailyChallengeDialog.s_instance;
			}
			GameObject dialogObject = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_dailyChallengeDialog);
			dialogObject.transform.position = DailyChallengeDialog.DefaultPosition;
			return DailyChallengeDialog.s_instance;
		}

		public void Open()
		{
			gameObject.SetActive(true);
		}

		public void Open(Dialog.OnClose OnClose)
		{
			this.m_onClose += OnClose;
			gameObject.SetActive(true);
		}

		public void Close()
		{
			gameObject.SetActive(false);
			if (m_onClose != null)
			{
				m_onClose();
				m_onClose = null;
			}
		}

		public void OpenChallengeLevel(int index)
		{
			if (!Singleton<DailyChallenge>.Instance.Initialized)
			{
				return;
			}
			if (index < 0 || index >= Singleton<DailyChallenge>.Instance.Count)
			{
				return;
			}
			int levelIndex = Singleton<DailyChallenge>.Instance.Challenges[index].LevelIndex;
			int episodeIndex = Singleton<DailyChallenge>.Instance.Challenges[index].EpisodeIndex;
			if (Singleton<GameManager>.Instance.IsInGame() && levelIndex == Singleton<GameManager>.Instance.CurrentLevel && episodeIndex == Singleton<GameManager>.Instance.CurrentEpisodeIndex)
			{
				Close();
				WPFMonoBehaviour.levelManager.SetGameState(LevelManager.GameState.Continue);
				return;
			}
			int page = (levelIndex <= LevelsPerPage - 1) ? 1 : ((levelIndex <= 2 * LevelsPerPage - 1) ? 2 : LastPage);
			if (LevelInfo.IsLevelUnlocked(episodeIndex, levelIndex))
			{
				BackgroundMask.SetParent(transform);
				Singleton<GameManager>.Instance.LoadLevelSelectionAndLevel(DailyChallengeDialog.s_levelSelectionPages[episodeIndex], levelIndex);
				m_onGameLevelLoaded += new Action(delegate ()
				{
					BackgroundMask.SetParent(null);
					gameObject.SetActive(false);
				});
			}
			else
			{
				Singleton<GameManager>.Instance.LoadLevelSelection(DailyChallengeDialog.s_levelSelectionPages[episodeIndex], true);
				m_onSceneWasLoaded += new Action(delegate ()
				{
					gameObject.SetActive(false);
					if (!WPFMonoBehaviour.levelSelector)
					{
						return;
					}
					if (WPFMonoBehaviour.levelSelector.CurrentPage > page)
					{
						for (int i = 0; i < WPFMonoBehaviour.levelSelector.CurrentPage - page; i++)
						{
							WPFMonoBehaviour.levelSelector.PreviousPage();
						}
					}
					else if (WPFMonoBehaviour.levelSelector.CurrentPage < page)
					{
						for (int j = 0; j < page - WPFMonoBehaviour.levelSelector.CurrentPage; j++)
						{
							WPFMonoBehaviour.levelSelector.NextPage();
						}
					}
				});
			}
		}

		private void OnSceneLoaded(Scene scene, LoadSceneMode loadSceneMode)
		{
			transform.position = DailyChallengeDialog.DefaultPosition;
			if (m_onSceneWasLoaded != null)
			{
				m_onSceneWasLoaded();
				m_onSceneWasLoaded = null;
			}
			if (Singleton<GameManager>.Instance.IsInGame() && m_onGameLevelLoaded != null)
			{
				m_onGameLevelLoaded();
				m_onGameLevelLoaded = null;
			}
		}

		public void ChangeLootCrate()
		{
			LootCrateType lootCrateType = Singleton<DailyChallenge>.Instance.TodaysLootCrate(0);
			if (lootCrateType != LootCrateType.Wood)
			{
				if (lootCrateType != LootCrateType.Metal)
				{
					if (lootCrateType == LootCrateType.Gold)
					{
						Singleton<DailyChallenge>.Instance.SetDailyLootCrate(LootCrateType.Wood);
					}
				}
				else
				{
					Singleton<DailyChallenge>.Instance.SetDailyLootCrate(LootCrateType.Gold);
				}
			}
			else
			{
				Singleton<DailyChallenge>.Instance.SetDailyLootCrate(LootCrateType.Metal);
			}
		}

		public void ChangeDays()
		{
			for (int i = 0; i < Singleton<DailyChallenge>.Instance.Count; i++)
			{
				ChangeDay(i);
			}
		}

		public void ChangeDay(int index)
		{
			if (index < 0 || index >= Singleton<DailyChallenge>.Instance.Count)
			{
				return;
			}
			int levelIndex = Singleton<DailyChallenge>.Instance.Challenges[index].LevelIndex;
			int episodeIndex = Singleton<DailyChallenge>.Instance.Challenges[index].EpisodeIndex;
			if (++levelIndex >= LevelInfo.GetLevelNames(episodeIndex).Count)
			{
				levelIndex = 0;
				episodeIndex = ((episodeIndex < LastEpisodeIndex) ? (episodeIndex + 1) : 0);
				Singleton<DailyChallenge>.Instance.SetDailyChallenge(index, episodeIndex, levelIndex);
			}
			else
			{
				Singleton<DailyChallenge>.Instance.SetDailyChallenge(index, episodeIndex, levelIndex);
			}
		}

		private IEnumerator UpdateTimeLeft()
		{
			m_localizer.Target.gameObject.SetActive(false);
			while ((!Singleton<DailyChallenge>.IsInstantiated() || !Singleton<DailyChallenge>.Instance.Initialized) && gameObject.activeInHierarchy)
			{
				yield return null;
			}
			m_localizer.Target.gameObject.SetActive(true);
			while (Singleton<DailyChallenge>.Instance.HasChallenge && gameObject.activeInHierarchy)
			{
				TimeSpan ts = Singleton<DailyChallenge>.Instance.DailyChallengeTimeLeft;
				if (NeedsUpdate(ts))
				{
					m_localizer.Refresh();
				}
				yield return null;
			}
			yield break;
		}

		private bool NeedsUpdate(TimeSpan time)
		{
			bool needsUpdate = time.Hours != m_previousHour || time.Minutes != m_previousMinutes;
			m_previousHour = time.Hours;
			m_previousMinutes = time.Minutes;
			return needsUpdate;
		}

		public void OpenLootCrateShop()
		{
			if (WPFMonoBehaviour.levelManager == null && CompactEpisodeSelector.Instance != null)
			{
				CompactEpisodeSelector.Instance.gameObject.SetActive(false);
				gameObject.SetActive(false);
				Singleton<ShopManager>.Instance.GetShop().Open(delegate
				{
					CompactEpisodeSelector.Instance.gameObject.SetActive(true);
					gameObject.SetActive(true);
				}, "LootCrates");
			}
			else
			{
				gameObject.SetActive(false);
				Singleton<ShopManager>.Instance.GetShop().Open(delegate
				{
					gameObject.SetActive(true);
				}, "LootCrates");
			}
		}

		[FormerlySerializedAs("ribbonCurve")]
		[SerializeField]
		private AnimationCurve m_ribbonCurve;

		[FormerlySerializedAs("ribbonAnimTime")]
		[SerializeField]
		private float m_ribbonAnimationTime;

		[FormerlySerializedAs("ribbon")]
		[SerializeField]
		private GameObject m_ribbon;

		private int m_previousHour = -1;

		private int m_previousMinutes = -1;

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			DailyChallengeDialog.s_dialogOpen = false;
			DailyChallengeDialog.s_instance = null;
		}

		private static bool s_dialogOpen;

		private RefreshLocalizer m_localizer;

		private Dialog.OnClose m_onClose;

		private static DailyChallengeDialog s_instance;

		private Action m_onSceneWasLoaded;

		private Action m_onGameLevelLoaded;

		private static readonly string[] s_levelSelectionPages = new string[]
		{
			"Episode1LevelSelection",
			"Episode3LevelSelection",
			"Episode4LevelSelection",
			"Episode2LevelSelection",
			"Episode5LevelSelection",
			"Episode6LevelSelection"
		};
	}
}
