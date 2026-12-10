using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using RiseAndSwine.Modding;
using UnityEngine;
using RiseAndSwine.Audio;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;

namespace RiseAndSwine.Menus
{
	public class LevelSelector : WPFMonoBehaviour
	{
		public static string DifferentiatedLevelLabel(int levelIndex)
		{
			int levelNumber = levelIndex + 1;
			if (levelNumber % 5 != 0)
			{
				return (levelNumber - levelNumber / 5).ToString();
			}
			int romanIndex = levelNumber / 5;
			if (romanIndex >= 1 && romanIndex <= 9)
			{
				return LevelSelector.romanNumeralStrings[romanIndex - 1];
			}
			return "Z";
		}

		public List<EpisodeLevelInfo> Levels
		{
			get
			{
				return m_levels;
			}
			set
			{
				m_levels = value;
			}
		}

		public List<int> StarLevelLimits
		{
			get
			{
				return m_starlimitsLevels;
			}
			set
			{
				m_starlimitsLevels = value;
			}
		}

		public int EpisodeIndex
		{
			get
			{
				return m_episodeLevelsGameDataIndex;
			}
		}

		public string OpeningCutscene
		{
			get
			{
				return CutsceneOf(m_startingCutsceneButton);
			}
		}

		public string MidCutscene
		{
			get
			{
				if (m_midCutsceneButton != null)
				{
					return CutsceneOf(m_midCutsceneButton);
				}
				return null;
			}
		}

		public string EndingCutscene
		{
			get
			{
				return CutsceneOf(m_endingCutsceneButton);
			}
		}

		// The cutscene a cutscene button of the scene loads: its action
		// stores it, as the button's MethodCaller stored it before.
		private static string CutsceneOf(Transform cutsceneButton)
		{
			return ((LevelSelectorAction)cutsceneButton.GetComponent<Button>().Action).LevelOrCutscene;
		}

		public int CurrentPage
		{
			get
			{
				return Mathf.Clamp(Mathf.RoundToInt(m_buttonGrid.transform.localPosition.x / -WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)Screen.width, 0f, 0f)).x), 1, m_pageCount);
			}
		}

		private float ButtonXGap
		{
			get
			{
				return Mathf.Clamp((float)Screen.width / 7f, (float)(80 * Screen.width) / 1024f, (float)(160 * Screen.height) / 768f);
			}
		}

		private void OnEnable()
		{
			EventManager.Connect(this, new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
			KeyListener.keyReleased += HandleKeyListenerkeyReleased;
			if (DeviceInfo.IsDesktop)
			{
				KeyListener.mouseScroll += HandleKeyListenerMouseScroll;
			}
		}

		private void HandleKeyListenerkeyReleased(KeyCode obj)
		{
			if (obj == KeyCode.Escape)
			{
				GoToEpisodeSelection();
			}
			else if (!Singleton<InputManager>.Instance.UsesTouchInput && obj == KeyCode.RightArrow && m_page < m_pageCount - 1 && !m_interacting)
			{
				NextPage();
			}
			else if (!Singleton<InputManager>.Instance.UsesTouchInput && obj == KeyCode.LeftArrow && m_page > 0 && !m_interacting)
			{
				PreviousPage();
			}
		}

		private void HandleKeyListenerMouseScroll(Vector2 delta)
		{
			// Trackpad swipes are handled by m_trackpadSwipe; this is for wheels.
			if (TrackpadInput.IsPreciseScroll)
			{
				return;
			}
			if (m_interacting || m_pageCount <= 1)
			{
				m_scrollPager.Reset();
				return;
			}
			int pageStep = m_scrollPager.Feed(delta);
			if (pageStep > 0 && m_page < m_pageCount - 1)
			{
				NextPage();
			}
			else if (pageStep < 0 && m_page > 0)
			{
				PreviousPage();
			}
		}

		private void OnDisable()
		{
			EventManager.Disconnect(new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
			KeyListener.keyReleased -= HandleKeyListenerkeyReleased;
			if (DeviceInfo.IsDesktop)
			{
				KeyListener.mouseScroll -= HandleKeyListenerMouseScroll;
			}
		}

		private void Awake()
		{
			if (GameTime.IsPaused())
			{
				GameTime.Pause(false);
			}
			m_page = UserSettings.GetInt(SettingsKeys.ActivePage(Singleton<GameManager>.Instance.CurrentSceneName), 0);
			if (GameProgress.GetBool(ProgressKeys.ShowContentLimitPopup, false, GameProgress.Location.Local, null))
			{
				GameProgress.DeleteKey(ProgressKeys.ShowContentLimitPopup, GameProgress.Location.Local);
				if (Singleton<BuildCustomizationLoader>.Instance.IsContentLimited)
				{
					if (m_page == 0)
					{
						EventManager.SendOnNextUpdate(this, new PulseButtonEvent(UIEvent.Type.OpenUnlockFullVersionIapMenu, false));
						LevelInfo.DisplayContentLimitNotification();
					}
				}
				else
				{
					LevelInfo.DisplayContentLimitNotification();
				}
			}
			Levels = WPFMonoBehaviour.gameData.m_episodeLevels[EpisodeIndex].m_levelInfos;
			StarLevelLimits = WPFMonoBehaviour.gameData.m_episodeLevels[EpisodeIndex].StarLevelLimits;
			m_pageCount = Mathf.RoundToInt((float)(m_levels.Count / m_levelsPerPage));
			m_buttonGrid = transform.Find("ButtonGrid").GetComponent<ButtonGrid>();
			m_currentScreenWidth = Screen.width;
			m_currentScreenHeight = Screen.height;
			m_currentUsesTouchInput = Singleton<InputManager>.Instance.UsesTouchInput;
			m_page = Mathf.Min(m_page, m_pageCount);
			Singleton<GameManager>.Instance.OpenEpisode(this);
			CreateButtons();
			CreatePageDots();
			LayoutButtons(m_page);
			if (Singleton<InputManager>.Instance.UsesTouchInput)
			{
				m_leftScroll.SetActive(false);
				m_rightScroll.SetActive(false);
			}
			if (GameProgress.TotalDessertCount() > 0)
			{
				EventManager.Send(new PulseButtonEvent(UIEvent.Type.None, true));
			}
		}

		private void OnPageChanged()
		{
		}

		public void ReceiveUIEvent(UIEvent data)
		{
			if (data.type == UIEvent.Type.OpenUnlockFullVersionIapMenu)
			{
			}
		}

		public void SendExitLevelSelectionFlurryEvent()
		{
		}

		public void SendStandardFlurryEvent(string eventName, string id)
		{
		}

		public void GoToEpisodeSelection()
		{
			Singleton<GameManager>.Instance.LoadEpisodeSelection(false);
		}

		public void GoToKingPigFeed()
		{
			Singleton<GameManager>.Instance.LoadKingPigFeed(false);
		}

		public void LoadLevel(string levelIndex)
		{
			if (startedLevelLoading)
			{
				return;
			}
			startedLevelLoading = true;
			SendStandardFlurryEvent("Select Level", levelIndex);
			int levelNumber = int.Parse(levelIndex);
			if (levelNumber >= 0)
			{
				if (m_oneTimeCutscene.enabled && !GameProgress.GetBool(ProgressKeys.OneTimeCutsceneShown(m_oneTimeCutscene.saveId), false, GameProgress.Location.Local, null))
				{
					Singleton<GameManager>.Instance.LoadLevelAfterCutScene(m_levels[levelNumber], m_oneTimeCutscene.cutScene);
					GameProgress.SetBool(ProgressKeys.OneTimeCutsceneShown(m_oneTimeCutscene.saveId), true, GameProgress.Location.Local);
				}
				else
				{
					Singleton<GameManager>.Instance.LoadLevel(levelNumber);
				}
				return;
			}
			startedLevelLoading = false;
		}

		public IEnumerator LoadLevelDelayed(string episodeBundleId, int levelIndex)
		{
			while (!Bundle.IsBundleLoaded(episodeBundleId))
			{
				yield return null;
			}
			if (m_oneTimeCutscene.enabled && !GameProgress.GetBool(ProgressKeys.OneTimeCutsceneShown(m_oneTimeCutscene.saveId), false, GameProgress.Location.Local, null))
			{
				Singleton<GameManager>.Instance.LoadLevelAfterCutScene(m_levels[levelIndex], m_oneTimeCutscene.cutScene);
				GameProgress.SetBool(ProgressKeys.OneTimeCutsceneShown(m_oneTimeCutscene.saveId), true, GameProgress.Location.Local);
			}
			else
			{
				Singleton<GameManager>.Instance.LoadLevel(levelIndex);
			}
			yield break;
		}

		public void LoadStarLevel(string levelIndex)
		{
			SendStandardFlurryEvent("Select Level", levelIndex);
			if (m_oneTimeCutscene.enabled && !GameProgress.GetBool(ProgressKeys.OneTimeCutsceneShown(m_oneTimeCutscene.saveId), false, GameProgress.Location.Local, null))
			{
				Singleton<GameManager>.Instance.LoadLevelAfterCutScene(m_levels[int.Parse(levelIndex)], m_oneTimeCutscene.cutScene);
				GameProgress.SetBool(ProgressKeys.OneTimeCutsceneShown(m_oneTimeCutscene.saveId), true, GameProgress.Location.Local);
			}
			else
			{
				Singleton<GameManager>.Instance.LoadStarLevelTransition(m_levels[int.Parse(levelIndex)]);
			}
		}

		public void LoadOpeningCutscene(string cutscene)
		{
			Singleton<GameManager>.Instance.LoadOpeningCutscene();
			if (m_oneTimeCutscene.enabled)
			{
				GameProgress.SetBool(ProgressKeys.OneTimeCutsceneShown(m_oneTimeCutscene.saveId), true, GameProgress.Location.Local);
			}
		}

		public void LoadMidCutscene(string cutscene, bool isStartedFromLevelSelection = false)
		{
			Singleton<GameManager>.Instance.LoadMidCutscene(isStartedFromLevelSelection);
		}

		public void LoadEndingCutscene(string cutscene)
		{
			Singleton<GameManager>.Instance.LoadEndingCutscene();
		}

		public void NextPage()
		{
			int previousPage = m_page;
			m_page = Mathf.Clamp(m_page + 1, 0, m_pageCount - 1);
			if (previousPage != m_page)
			{
				OnPageChanged();
			}
			for (int dotIndex = 0; dotIndex < m_dotsList.Count; dotIndex++)
			{
				if (dotIndex == m_page)
				{
					m_dotsList[dotIndex].Enable();
				}
				else
				{
					m_dotsList[dotIndex].Disable();
				}
			}
		}

		public void PreviousPage()
		{
			int previousPage = m_page;
			m_page = Mathf.Clamp(m_page - 1, 0, m_pageCount - 1);
			if (previousPage != m_page)
			{
				OnPageChanged();
			}
			for (int dotIndex = 0; dotIndex < m_dotsList.Count; dotIndex++)
			{
				if (dotIndex == m_page)
				{
					m_dotsList[dotIndex].Enable();
				}
				else
				{
					m_dotsList[dotIndex].Disable();
				}
			}
		}

		private void CreateButtons()
		{
			int lastUnlockedLevel = 0;
			m_buttonGrid.Clear();
			for (int levelIndex = 0; levelIndex < m_levels.Count; levelIndex++)
			{
				int levelRow = levelIndex / 5;
				int pageIndex = levelRow / 3;
				bool levelContentLimited = LevelInfo.IsContentLimited(EpisodeIndex, levelIndex);
				bool isStarLevel = LevelInfo.IsStarLevel(EpisodeIndex, levelIndex);
				bool isUnlocked = LevelInfo.IsLevelUnlocked(EpisodeIndex, levelIndex);
				bool isRowStart = levelIndex % 5 == 0;
				bool previousLevelCompleted = levelIndex == 0 || LevelInfo.IsLevelCompleted(EpisodeIndex, (!isRowStart) ? (levelIndex - 1) : (levelIndex - 2));
				bool unlockAllowed = true;
				bool rowFirstLevelUnlocked = LevelInfo.IsLevelUnlocked(EpisodeIndex, levelRow * 5);
				bool showRowUnlockEffect = GameProgress.GetShowRowUnlockStarEffect(EpisodeIndex, levelRow);
				bool allowLockedRowPanel = levelRow != 0 || true;
				Button levelButton = (!isStarLevel) ? Instantiate<GameObject>(m_levelButtonPrefab).GetComponent<Button>() : Instantiate<GameObject>(m_levelJokerButtonPrefab).GetComponent<Button>();
				levelButton.name = "LevelButton";
				levelButton.transform.parent = m_buttonGrid.transform;
				m_buttonGrid.AddButton(levelButton);
				if (isUnlocked || ((unlockAllowed || rowFirstLevelUnlocked) && previousLevelCompleted && !isStarLevel))
				{
					lastUnlockedLevel = levelIndex;
					UnlockLevel(levelButton, levelIndex, isStarLevel);
				}
				else if (isStarLevel && (unlockAllowed || !levelContentLimited))
				{
					LockLevel(levelButton, levelIndex, isStarLevel, false, true);
				}
				else if (!levelContentLimited)
				{
					LockLevel(levelButton, levelIndex, isStarLevel, false, false);
				}
				else if (isRowStart && !allowLockedRowPanel)
				{
					AddLockedPanel(levelButton);
					LockLevel(levelButton, levelIndex, isStarLevel, LevelInfo.IsContentLimited(EpisodeIndex, levelIndex), unlockAllowed || rowFirstLevelUnlocked);
				}
				else
				{
					bool contentLimited = LevelInfo.IsContentLimited(EpisodeIndex, levelIndex);
					LockLevel(levelButton, levelIndex, isStarLevel, contentLimited, unlockAllowed || rowFirstLevelUnlocked);
				}
				if (showRowUnlockEffect)
				{
					ShowStarEffect();
					GameProgress.SetShowRowUnlockStarEffect(EpisodeIndex, levelRow, false);
				}
				if (levelIndex == 0 && GameProgress.GetInt(ProgressKeys.CutscenePlayed(OpeningCutscene), 0, GameProgress.Location.Local, null) == 0)
				{
					((LevelSelectorAction)levelButton.Action).SetKind(LevelSelectorAction.Kind.LoadOpeningCutscene);
				}
				if (MidCutscene != null && levelIndex == 15 && LevelInfo.IsLevelUnlocked(EpisodeIndex, levelIndex) && GameProgress.GetInt(ProgressKeys.CutscenePlayed(MidCutscene), 0, GameProgress.Location.Local, null) == 0)
				{
					((LevelSelectorAction)levelButton.Action).SetKind(LevelSelectorAction.Kind.LoadMidCutscene);
				}
				int challengeLocationIndex;
				if (Singleton<DailyChallenge>.Instance.IsDailyChallenge(EpisodeIndex, levelIndex, out challengeLocationIndex) && Singleton<DailyChallenge>.Instance.IsLocationRevealed(challengeLocationIndex) && !Singleton<DailyChallenge>.Instance.DailyChallengeCollected(challengeLocationIndex))
				{
					GameObject crateObject;
					switch (Singleton<DailyChallenge>.Instance.TodaysLootCrate(challengeLocationIndex))
					{
						default:
							crateObject = Instantiate<GameObject>(m_woodCrate);
							break;
						case LootCrateType.Metal:
							crateObject = Instantiate<GameObject>(m_metalCrate);
							break;
						case LootCrateType.Gold:
							crateObject = Instantiate<GameObject>(m_goldCrate);
							break;
						case LootCrateType.Cardboard:
							crateObject = Instantiate<GameObject>(m_cardboardCrate);
							break;
						case LootCrateType.Glass:
							crateObject = Instantiate<GameObject>(m_glassCrate);
							break;
						case LootCrateType.Bronze:
							crateObject = Instantiate<GameObject>(m_bronzeCrate);
							break;
						case LootCrateType.Marble:
							crateObject = Instantiate<GameObject>(m_marbleCrate);
							break;
					}
					crateObject.layer = levelButton.gameObject.layer;
					crateObject.transform.parent = levelButton.transform;
					crateObject.transform.localPosition = new Vector3(1.25f, 1.25f, -1f);
					AnimationPlayback cratePlayback = crateObject.GetComponent<AnimationPlayback>();
					if (cratePlayback)
					{
						cratePlayback.Play();
					}
				}
			}
			if (m_pageTwoComingSoon && m_levels.Count > 15)
			{
				GameObject secondPageComingSoon = Instantiate<GameObject>(m_comingSoonIcon);
				secondPageComingSoon.transform.parent = m_buttonGrid.transform.GetChild(22);
				secondPageComingSoon.transform.localPosition = Vector3.zero - Vector3.forward * 4f;
				if (!m_pageThreeComingSoon || m_levels.Count <= 30)
				{
					Transform darkLayer = Instantiate<Transform>(secondPageComingSoon.transform.GetChild(0));
					darkLayer.parent = secondPageComingSoon.transform;
					Vector3 darkLayerPosition = Vector3.zero + Vector3.right * WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)Screen.width * 1.5f, 0f, 0f)).x;
					darkLayerPosition.y = secondPageComingSoon.transform.GetChild(0).transform.localPosition.y;
					darkLayer.transform.localPosition = darkLayerPosition;
					m_extraDarkLayerRight = darkLayer.gameObject;
				}
			}
			if (m_pageThreeComingSoon && m_levels.Count > 30)
			{
				GameObject thirdPageComingSoon = Instantiate<GameObject>(m_comingSoonIcon);
				thirdPageComingSoon.transform.parent = m_buttonGrid.transform.GetChild(37);
				thirdPageComingSoon.transform.localPosition = Vector3.zero - Vector3.forward * 4f;
				Transform thirdPageDarkLayer = Instantiate<Transform>(thirdPageComingSoon.transform.GetChild(0));
				thirdPageDarkLayer.parent = thirdPageComingSoon.transform;
				Vector3 thirdPageDarkLayerPosition = Vector3.zero + Vector3.right * WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)Screen.width * 1.5f, 0f, 0f)).x;
				thirdPageDarkLayerPosition.y = thirdPageComingSoon.transform.GetChild(0).transform.localPosition.y;
				thirdPageDarkLayer.transform.localPosition = thirdPageDarkLayerPosition;
				m_extraDarkLayerRight = thirdPageDarkLayer.gameObject;
			}
			m_startingCutsceneButton.gameObject.SetActive(GameProgress.GetInt(ProgressKeys.CutscenePlayed(CutsceneOf(m_startingCutsceneButton)), 0, GameProgress.Location.Local, null) == 1);
			bool midCutsceneButtonVisible = lastUnlockedLevel >= m_midCutsceneButtonPage * 15 && m_levels.Count > 15 && !string.IsNullOrEmpty(MidCutscene) && GameProgress.GetInt(ProgressKeys.CutscenePlayed(CutsceneOf(m_midCutsceneButton)), 0, GameProgress.Location.Local, null) == 1;
			bool endingCutsceneButtonVisible = m_levels.Count > 15 && !string.IsNullOrEmpty(EndingCutscene) && GameProgress.GetInt(ProgressKeys.CutscenePlayed(CutsceneOf(m_endingCutsceneButton)), 0, GameProgress.Location.Local, null) == 1;
			if (m_midCutsceneButton)
			{
				m_midCutsceneButton.gameObject.SetActive(midCutsceneButtonVisible);
			}
			if (m_endingCutsceneButton)
			{
				m_endingCutsceneButton.gameObject.SetActive(endingCutsceneButtonVisible);
			}
		}

		private void CreatePageDots()
		{
			Vector3 dotsPosition = -Vector3.up * WPFMonoBehaviour.hudCamera.orthographicSize / 1.25f;
			GameObject pageDotsObject = Instantiate<GameObject>(new GameObject(), dotsPosition, Quaternion.identity);
			pageDotsObject.name = "PageDots";
			pageDotsObject.transform.parent = transform;
			float firstDotX = -(float)m_pageCount / 2f * 1.2f;
			for (int dotIndex = 0; dotIndex < m_pageCount; dotIndex++)
			{
				GameObject dotObject = Instantiate<GameObject>(m_pageDot);
				dotObject.transform.parent = pageDotsObject.transform;
				dotObject.transform.localPosition = new Vector3(firstDotX + (float)dotIndex * 1.2f, 0f, -95f);
				dotObject.name = "Dot" + dotIndex + 1;
				PageDot pageDot = dotObject.GetComponent<PageDot>();
				m_dotsList.Add(pageDot);
				if (dotIndex == m_page)
				{
					m_dotsList[dotIndex].Enable();
				}
				else
				{
					m_dotsList[dotIndex].Disable();
				}
			}
		}



		private void LayoutButtons(int activePage)
		{
			int previousPage = m_page;
			m_page = activePage;
			if (previousPage != m_page)
			{
				OnPageChanged();
			}
			float buttonGap = Mathf.Clamp((float)Screen.width / 7f, (float)(80 * Screen.width) / 1024f, (float)(160 * Screen.height) / 768f);
			Vector2 gridOrigin = new Vector2(((float)Screen.width - buttonGap * (float)(m_buttonGrid.horizontalCount - 1)) / 2f, (float)Screen.height * 0.75f);
			Vector2 buttonStep = new Vector2(buttonGap, (float)Screen.height * 0.22f);
			int dragMargin = Screen.width / 4;
			m_rightDragLimit = -WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)(Screen.width * m_pageCount - dragMargin), 0f, 0f)).x;
			m_leftDragLimit = -WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)dragMargin, 0f, 0f)).x;
			int pageOffset = Screen.width * m_page;
			m_buttonGrid.transform.position = new Vector3(-WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)(Screen.width / 2 + pageOffset), 0f, 0f)).x, m_buttonGrid.transform.localPosition.y, m_buttonGrid.transform.localPosition.z);
			for (int buttonIndex = m_buttonGrid.transform.childCount - 1; buttonIndex >= 0; buttonIndex--)
			{
				int rowIndex = buttonIndex % m_levelsPerPage / 5;
				int columnIndex = buttonIndex % 5;
				int childPage = buttonIndex / m_levelsPerPage;
				int pageScrollX = Screen.width * childPage;
				Button button = m_buttonGrid.transform.GetChild(buttonIndex).GetComponent<Button>();
				Vector3 buttonScreenPosition = new Vector3(gridOrigin.x + (float)columnIndex * buttonStep.x + (float)pageScrollX - (float)pageOffset, gridOrigin.y - (float)rowIndex * buttonStep.y, 20f);
				Vector3 buttonWorldPosition = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(buttonScreenPosition);
				if (!GameProgress.GetFullVersionUnlocked() && m_episodeLevelsGameDataIndex > 0 && childPage == 0 && rowIndex == 0)
				{
					buttonWorldPosition.z -= 10f;
				}
				button.transform.position = buttonWorldPosition;
			}
			for (int dotIndex = 0; dotIndex < m_dotsList.Count; dotIndex++)
			{
				if (dotIndex == m_page)
				{
					m_dotsList[dotIndex].Enable();
				}
				else
				{
					m_dotsList[dotIndex].Disable();
				}
			}
			if (m_extraDarkLayerRight)
			{
				Vector3 darkLayerPosition = m_extraDarkLayerRight.transform.localPosition;
				darkLayerPosition.x = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)Screen.width * 1.5f, 0f, 0f)).x;
				m_extraDarkLayerRight.transform.localPosition = darkLayerPosition;
			}
		}

		private void Update()
		{
			if (m_currentScreenWidth != Screen.width || m_currentScreenHeight != Screen.height || m_currentUsesTouchInput != Singleton<InputManager>.Instance.UsesTouchInput)
			{
				LayoutButtons(m_page);
				m_currentScreenWidth = Screen.width;
				m_currentScreenHeight = Screen.height;
			}
			// Two-finger trackpad swipe: the pages follow the fingers like a mouse
			// drag and settle on the next / previous page when the fingers lift.
			bool swipeEnded;
			float swipeDelta = m_trackpadSwipe.Update(out swipeEnded);
			if (swipeDelta != 0f && !m_interacting && !m_isDialogOpen)
			{
				float swipeWorldDelta = swipeDelta * 2f * WPFMonoBehaviour.hudCamera.orthographicSize / (float)Screen.height;
				m_buttonGrid.transform.localPosition = new Vector3(Mathf.Clamp(m_buttonGrid.transform.localPosition.x + swipeWorldDelta, m_rightDragLimit, m_leftDragLimit), m_buttonGrid.transform.localPosition.y, m_buttonGrid.transform.localPosition.z);
				if (!Singleton<InputManager>.Instance.UsesTouchInput)
				{
					m_rightScroll.SetActive(false);
					m_leftScroll.SetActive(false);
				}
			}
			if (swipeEnded && !m_interacting)
			{
				int pageStep = m_trackpadSwipe.PageStep();
				if (pageStep > 0)
				{
					NextPage();
				}
				else if (pageStep < 0)
				{
					PreviousPage();
				}
			}
			if (!m_interacting && !m_trackpadSwipe.Active)
			{
				Vector3 settledPosition = new Vector3(-WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)(Screen.width / 2 + Screen.width * m_page), 0f, 0f)).x, m_buttonGrid.transform.localPosition.y, m_buttonGrid.transform.localPosition.z);
				m_buttonGrid.transform.position += (settledPosition - m_buttonGrid.transform.position) * Time.deltaTime * 4f;
				float settleDistance = (settledPosition - m_buttonGrid.transform.position).magnitude;
				if (settleDistance < 1f)
				{
					if (UserSettings.GetInt(SettingsKeys.ActivePage(Singleton<GameManager>.Instance.CurrentSceneName), -1) != m_page)
					{
						UserSettings.SetInt(SettingsKeys.ActivePage(Singleton<GameManager>.Instance.CurrentSceneName), m_page);
					}
					if (!Singleton<InputManager>.Instance.UsesTouchInput)
					{
						m_rightScroll.SetActive(true);
						m_leftScroll.SetActive(true);
					}
				}
				else if (!Singleton<InputManager>.Instance.UsesTouchInput)
				{
					m_rightScroll.SetActive(false);
					m_leftScroll.SetActive(false);
				}
				if (!Singleton<InputManager>.Instance.UsesTouchInput)
				{
					if (CurrentPage == 0)
					{
						m_leftScroll.SetActive(false);
					}
					if (CurrentPage == m_pageCount || m_pageCount == 1)
					{
						m_rightScroll.SetActive(false);
					}
				}
			}
			if (m_isDialogOpen)
			{
				return;
			}
			GuiManager.Pointer inputPointer = GuiManager.GetPointer();
			if (inputPointer.down && inputPointer.widget != m_leftScroll.GetComponent<Widget>() && inputPointer.widget != m_rightScroll.GetComponent<Widget>())
			{
				m_initialInputPos = inputPointer.position;
				m_lastInputPos = inputPointer.position;
				m_interacting = true;
			}
			if (inputPointer.dragging && m_interacting)
			{
				Vector3 lastInputWorld = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(m_lastInputPos);
				Vector3 currentInputWorld = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(inputPointer.position);
				m_lastInputPos = inputPointer.position;
				float dragDeltaX = currentInputWorld.x - lastInputWorld.x;
				m_buttonGrid.transform.localPosition = new Vector3(Mathf.Clamp(m_buttonGrid.transform.localPosition.x + dragDeltaX, m_rightDragLimit, m_leftDragLimit), m_buttonGrid.transform.localPosition.y, m_buttonGrid.transform.localPosition.z);
				Vector3 initialInputWorld = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(m_initialInputPos);
				if (!Singleton<InputManager>.Instance.UsesTouchInput && Mathf.Abs(currentInputWorld.x - initialInputWorld.x) > 0.2f)
				{
					m_rightScroll.SetActive(false);
					m_leftScroll.SetActive(false);
				}
				if (Mathf.Abs(currentInputWorld.x - initialInputWorld.x) > 1f)
				{
					Singleton<GuiManager>.Instance.ResetFocus();
				}
			}
			if (inputPointer.up && m_interacting)
			{
				float totalDragDeltaX = m_lastInputPos.x - m_initialInputPos.x;
				int previousPage = m_page;
				if (totalDragDeltaX < (float)(-(float)Screen.width / 16))
				{
					m_page++;
					m_page = Mathf.Clamp(m_page, 0, m_pageCount - 1);
					for (int dotIndex = 0; dotIndex < m_dotsList.Count; dotIndex++)
					{
						if (dotIndex == m_page)
						{
							m_dotsList[dotIndex].Enable();
						}
						else
						{
							m_dotsList[dotIndex].Disable();
						}
					}
				}
				else if (totalDragDeltaX > (float)(Screen.width / 16))
				{
					m_page--;
					m_page = Mathf.Clamp(m_page, 0, m_pageCount - 1);
					for (int dotIndex = 0; dotIndex < m_dotsList.Count; dotIndex++)
					{
						if (dotIndex == m_page)
						{
							m_dotsList[dotIndex].Enable();
						}
						else
						{
							m_dotsList[dotIndex].Disable();
						}
					}
				}
				m_page = Mathf.Clamp(m_page, 0, m_pageCount - 1);
				if (previousPage != m_page)
				{
					OnPageChanged();
				}
				m_interacting = false;
			}
			if (m_startingCutsceneButton.gameObject.activeInHierarchy)
			{
				float cutsceneOffset = 4f;
				float screenAspect = (float)Screen.width / (float)Screen.height;
				if (screenAspect < 1.45f)
				{
					cutsceneOffset /= 1.45f / screenAspect;
				}
				Vector3 cutsceneButtonPosition = m_buttonGrid.transform.GetChild(0).position - Vector3.right * cutsceneOffset;
				m_startingCutsceneButton.position = cutsceneButtonPosition;
			}
			if (m_midCutsceneButton && m_midCutsceneButton.gameObject.activeInHierarchy && m_midCutsceneButtonPage * 15 < m_buttonGrid.transform.childCount)
			{
				float midCutsceneOffset = 4f;
				float midScreenAspect = (float)Screen.width / (float)Screen.height;
				if (midScreenAspect < 1.45f)
				{
					midCutsceneOffset /= 1.45f / midScreenAspect;
				}
				int midCutsceneButtonIndex = m_midCutsceneButtonPage * 15;
				Mathf.Clamp(midCutsceneButtonIndex, 0, m_buttonGrid.transform.childCount - 1);
				Vector3 midCutsceneButtonPosition = m_buttonGrid.transform.GetChild(midCutsceneButtonIndex).position - Vector3.right * midCutsceneOffset;
				m_midCutsceneButton.position = midCutsceneButtonPosition;
			}
			if (m_endingCutsceneButton.gameObject.activeInHierarchy)
			{
				float endingCutsceneOffset = 4f;
				float endingScreenAspect = (float)Screen.width / (float)Screen.height;
				if (endingScreenAspect < 1.45f)
				{
					endingCutsceneOffset /= 1.45f / endingScreenAspect;
				}
				m_endingCutsceneButton.position = m_buttonGrid.transform.GetChild(m_buttonGrid.transform.childCount - 1).position + Vector3.right * endingCutsceneOffset;
			}
		}

		private bool isInInteractiveArea(Vector2 touchPos)
		{
			return touchPos.y > (float)Screen.height * 0.1f && touchPos.y < (float)Screen.height * 0.8f;
		}

		private void ShowStarEffect()
		{
			StartCoroutine(PlaySoundEffect());
			GameObject starEffectObject = Instantiate<GameObject>(m_starEffect);
			starEffectObject.transform.position = new Vector3(0f, 0f, -90f);
			starEffectObject.GetComponent<ParticleSystem>().Play();
		}

		private IEnumerator PlaySoundEffect()
		{
			yield return null;
			Singleton<AudioManager>.Instance.Play2dEffect(Singleton<GameManager>.Instance.gameData.commonAudioCollection.sandboxLevelUnlocked);
			yield break;
		}

		private void UnlockLevel(Button button, int index, bool isJoker)
		{
			button.transform.Find("LevelNumber").GetComponent<TextMeshPro>().text = LevelSelector.DifferentiatedLevelLabel(index);
			button.transform.Find("Lock").gameObject.SetActive(false);
			// The level button prefabs have no action: an unlocked level's
			// button gets one here, where SetMethod set its MethodCaller before.
			LevelSelectorAction action = button.gameObject.AddComponent<LevelSelectorAction>();
			action.Set(gameObject.GetComponent<LevelSelector>(), (!isJoker) ? LevelSelectorAction.Kind.LoadLevel : LevelSelectorAction.Kind.LoadStarLevel, index.ToString());
			button.SetAction(action);
			ButtonAnimation buttonAnimation = button.GetComponent<ButtonAnimation>();
			if (buttonAnimation != null)
			{
				buttonAnimation.RemoveInputListener();
			}
			string levelSceneName = Levels[index].sceneName;
			int starCount = GameProgress.GetInt(ProgressKeys.LevelStars(levelSceneName), 0, GameProgress.Location.Local, null);
			bool hasSnoutCoin1 = GameProgress.HasCollectedSnoutCoins(levelSceneName, 0);
			bool hasSnoutCoin2 = GameProgress.HasCollectedSnoutCoins(levelSceneName, 1);
			bool hasSnoutCoin3 = GameProgress.HasCollectedSnoutCoins(levelSceneName, 2);
			GameObject[] starObjects = new GameObject[]
			{
				button.transform.Find("StarSet/Star1").gameObject,
				button.transform.Find("StarSet/Star2").gameObject,
				button.transform.Find("StarSet/Star3").gameObject,
				button.transform.Find("CoinSet/Star1").gameObject,
				button.transform.Find("CoinSet/Star2").gameObject,
				button.transform.Find("CoinSet/Star3").gameObject
			};
			int snoutCoinCount = 0;
			if (hasSnoutCoin1)
			{
				snoutCoinCount++;
			}
			if (hasSnoutCoin2)
			{
				snoutCoinCount++;
			}
			if (hasSnoutCoin3)
			{
				snoutCoinCount++;
			}
			for (int starIndex = 0; starIndex < 3; starIndex++)
			{
				bool starReached = starIndex + 1 <= starCount;
				bool showCoinStar = starIndex + 1 <= snoutCoinCount || Singleton<BuildCustomizationLoader>.Instance.IsOdyssey;
				starObjects[starIndex].SetActive(starReached && !showCoinStar);
				starObjects[starIndex + 3].SetActive(starReached && showCoinStar);
			}
			if (isJoker)
			{
				GameObject lockedStarSets = button.transform.Find("StarSetsLocked").gameObject;
				lockedStarSets.SetActive(false);
			}
		}

		private void AddLockedPanel(Button button)
		{
			if (WPFMonoBehaviour.gameData.m_lockedLevelRowPanel)
			{
				float columnWidth = Mathf.Abs((WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(Vector3.zero) - WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3(ButtonXGap, 0f, 0f))).x);
				GameObject lockedPanel = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_lockedLevelRowPanel);
				lockedPanel.transform.parent = button.transform;
				lockedPanel.transform.localPosition = new Vector3(2f * columnWidth, 0f, 1f);
				float buttonColliderWidth = button.GetComponent<BoxCollider>().size.x;
				float panelBaseWidth = 16.666666f + buttonColliderWidth;
				float panelTargetWidth = columnWidth * 4f + buttonColliderWidth;
				lockedPanel.transform.localScale = new Vector3(panelTargetWidth / panelBaseWidth, 1f, 1f);
			}
		}

		private void LockLevel(Button button, int index, bool isJoker, bool isContentLimited, bool isAdUnlocked)
		{
			button.transform.Find("LevelNumber").gameObject.SetActive(false);
			GameObject starSetObject = button.transform.Find("StarSet").gameObject;
			starSetObject.SetActive(false);
			button.gameObject.AddComponent<InactiveButton>();
			Transform coinSetTransform = button.transform.Find("CoinSet");
			if (coinSetTransform != null)
			{
				coinSetTransform.gameObject.SetActive(false);
			}
			if (isJoker)
			{
				UpdateJokerStars(button, index, isAdUnlocked);
			}
		}

		private void UpdateJokerStars(Button jokerButton, int levelIndex, bool isAdUnlocked)
		{
			if (isAdUnlocked)
			{
				int earnedStars;
				int totalStars;
				LevelInfo.GetStarLevelStars(EpisodeIndex, levelIndex, out earnedStars, out totalStars);
				TextMeshPro starCountText = jokerButton.transform.Find("StarSetsLocked/StarsCollected").GetComponent<TextMeshPro>();
				starCountText.text = string.Concat(new object[]
				{
					string.Empty,
					earnedStars,
					"/",
					totalStars
				});
			}
			else
			{
				jokerButton.transform.Find("StarSet").gameObject.SetActive(false);
				jokerButton.transform.Find("StarSetsLocked").gameObject.SetActive(false);
			}
		}

		private void OnApplicationPause(bool paused)
		{
			if (paused)
			{
				m_interacting = false;
			}
		}

		public GameObject m_levelButtonPrefab;

		public GameObject m_levelJokerButtonPrefab;

		private const int m_levelsPerRow = 5;

		public int m_levelsPerPage = 15;

		[SerializeField]
		private int m_episodeLevelsGameDataIndex;

		[SerializeField]
		private Transform m_startingCutsceneButton;

		[SerializeField]
		private Transform m_midCutsceneButton;

		[SerializeField]
		private int m_midCutsceneButtonPage;

		[SerializeField]
		private Transform m_endingCutsceneButton;

		[SerializeField]
		private GameObject m_leftScroll;

		[SerializeField]
		private GameObject m_rightScroll;

		[SerializeField]
		private GameObject m_comingSoonIcon;

		[SerializeField]
		private GameObject m_pageDot;

		[SerializeField]
		private GameObject m_starEffect;

		[SerializeField]
		private GameObject m_woodCrate;

		[SerializeField]
		private GameObject m_metalCrate;

		[SerializeField]
		private GameObject m_goldCrate;

		[SerializeField]
		private GameObject m_cardboardCrate;

		[SerializeField]
		private GameObject m_glassCrate;

		[SerializeField]
		private GameObject m_bronzeCrate;

		[SerializeField]
		private GameObject m_marbleCrate;

		public bool m_pageTwoComingSoon;

		public bool m_pageThreeComingSoon;

		public OneTimeCutScene m_oneTimeCutscene;

		private List<EpisodeLevelInfo> m_levels = new List<EpisodeLevelInfo>();

		private List<int> m_starlimitsLevels = new List<int>();

		private List<PageDot> m_dotsList = new List<PageDot>();

		private readonly ScrollPager m_scrollPager = new ScrollPager();

		private readonly TrackpadSwipe m_trackpadSwipe = new TrackpadSwipe();

		private int m_page;

		private int m_pageCount;

		private Vector2 m_initialInputPos;

		private Vector2 m_lastInputPos;

		private ButtonGrid m_buttonGrid;

		private float m_leftDragLimit;

		private float m_rightDragLimit;

		private bool m_interacting;

		private int m_currentScreenWidth;

		private int m_currentScreenHeight;

		private bool m_currentUsesTouchInput;

		private bool m_isDialogOpen;

		private GameObject m_extraDarkLayerRight;

		private static string[] romanNumeralStrings = new string[]
		{
			"I",
			"II",
			"III",
			"IV",
			"V",
			"VI",
			"VII",
			"VIII",
			"IX"
		};

		private bool startedLevelLoading;

		[Serializable]
		public class OneTimeCutScene
		{
			public bool enabled;

			public string cutScene;

			public string saveId;
		}
	}
}
