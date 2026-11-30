using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class LevelSelector : WPFMonoBehaviour
{
	public static string DifferentiatedLevelLabel(int levelIndex)
	{
		int num = levelIndex + 1;
		if (num % 5 != 0)
		{
			return (num - num / 5).ToString();
		}
		int num2 = num / 5;
		if (num2 >= 1 && num2 <= 9)
		{
			return LevelSelector.romanNumeralStrings[num2 - 1];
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
			return m_startingCutsceneButton.GetComponent<Button>().MethodToCall.GetParameter<string>(0);
		}
	}

	public string MidCutscene
	{
		get
		{
			if (m_midCutsceneButton != null)
			{
				return m_midCutsceneButton.GetComponent<Button>().MethodToCall.GetParameter<string>(0);
			}
			return null;
		}
	}

	public string EndingCutscene
	{
		get
		{
			return m_endingCutsceneButton.GetComponent<Button>().MethodToCall.GetParameter<string>(0);
		}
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
		EventManager.Connect(new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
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
		int num = m_scrollPager.Feed(delta);
		if (num > 0 && m_page < m_pageCount - 1)
		{
			NextPage();
		}
		else if (num < 0 && m_page > 0)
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
		m_page = UserSettings.GetInt(Singleton<GameManager>.Instance.CurrentSceneName + "_active_page", 0);
		if (GameProgress.GetBool("show_content_limit_popup", false, GameProgress.Location.Local, null))
		{
			GameProgress.DeleteKey("show_content_limit_popup", GameProgress.Location.Local);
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
		m_buttonGrid = base.transform.Find("ButtonGrid").GetComponent<ButtonGrid>();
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
		int num = int.Parse(levelIndex);
		if (num >= 0)
		{
			if (m_oneTimeCutscene.enabled && !GameProgress.GetBool(m_oneTimeCutscene.saveId, false, GameProgress.Location.Local, null))
			{
				Singleton<GameManager>.Instance.LoadLevelAfterCutScene(m_levels[num], m_oneTimeCutscene.cutScene);
				GameProgress.SetBool(m_oneTimeCutscene.saveId, true, GameProgress.Location.Local);
			}
			else
			{
				Singleton<GameManager>.Instance.LoadLevel(num);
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
		if (m_oneTimeCutscene.enabled && !GameProgress.GetBool(m_oneTimeCutscene.saveId, false, GameProgress.Location.Local, null))
		{
			Singleton<GameManager>.Instance.LoadLevelAfterCutScene(m_levels[levelIndex], m_oneTimeCutscene.cutScene);
			GameProgress.SetBool(m_oneTimeCutscene.saveId, true, GameProgress.Location.Local);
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
		if (m_oneTimeCutscene.enabled && !GameProgress.GetBool(m_oneTimeCutscene.saveId, false, GameProgress.Location.Local, null))
		{
			Singleton<GameManager>.Instance.LoadLevelAfterCutScene(m_levels[int.Parse(levelIndex)], m_oneTimeCutscene.cutScene);
			GameProgress.SetBool(m_oneTimeCutscene.saveId, true, GameProgress.Location.Local);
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
			GameProgress.SetBool(m_oneTimeCutscene.saveId, true, GameProgress.Location.Local);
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
		int page = m_page;
		m_page = Mathf.Clamp(m_page + 1, 0, m_pageCount - 1);
		if (page != m_page)
		{
			OnPageChanged();
		}
		for (int i = 0; i < m_dotsList.Count; i++)
		{
			if (i == m_page)
			{
				m_dotsList[i].Enable();
			}
			else
			{
				m_dotsList[i].Disable();
			}
		}
	}

	public void PreviousPage()
	{
		int page = m_page;
		m_page = Mathf.Clamp(m_page - 1, 0, m_pageCount - 1);
		if (page != m_page)
		{
			OnPageChanged();
		}
		for (int i = 0; i < m_dotsList.Count; i++)
		{
			if (i == m_page)
			{
				m_dotsList[i].Enable();
			}
			else
			{
				m_dotsList[i].Disable();
			}
		}
	}

	private void CreateButtons()
	{
		int num = 0;
		m_buttonGrid.Clear();
		for (int i = 0; i < m_levels.Count; i++)
		{
			int num2 = i / 5;
			int page = num2 / 3;
			bool flag = LevelInfo.IsContentLimited(EpisodeIndex, i);
			bool flag2 = LevelInfo.IsStarLevel(EpisodeIndex, i);
			bool flag3 = LevelInfo.IsLevelUnlocked(EpisodeIndex, i);
			bool flag5 = i % 5 == 0;
			bool flag6 = i == 0 || LevelInfo.IsLevelCompleted(EpisodeIndex, (!flag5) ? (i - 1) : (i - 2));
			bool flag7 = true;
			bool flag8 = LevelInfo.IsLevelUnlocked(EpisodeIndex, num2 * 5);
			bool showRowUnlockStarEffect = GameProgress.GetShowRowUnlockStarEffect(EpisodeIndex, num2);
			bool flag9 = num2 != 0 || true;
			Button button = (!flag2) ? UnityEngine.Object.Instantiate<GameObject>(m_levelButtonPrefab).GetComponent<Button>() : UnityEngine.Object.Instantiate<GameObject>(m_levelJokerButtonPrefab).GetComponent<Button>();
			button.name = "LevelButton";
			button.transform.parent = m_buttonGrid.transform;
			m_buttonGrid.AddButton(button);
			if (flag3 || ((flag7 || flag8) && flag6 && !flag2))
			{
				num = i;
				UnlockLevel(button, i, flag2);
			}
			else if (flag2 && (flag7 || !flag))
			{
				LockLevel(button, i, flag2, false, true);
			}
			else if (!flag)
			{
				LockLevel(button, i, flag2, false, false);
			}
			else if (flag5 && !flag9)
			{
				AddLockedPanel(button);
				LockLevel(button, i, flag2, LevelInfo.IsContentLimited(EpisodeIndex, i), flag7 || flag8);
			}
			else
			{
				bool isContentLimited = LevelInfo.IsContentLimited(EpisodeIndex, i);
				LockLevel(button, i, flag2, isContentLimited, flag7 || flag8);
			}
			if (showRowUnlockStarEffect)
			{
				ShowStarEffect();
				GameProgress.SetShowRowUnlockStarEffect(EpisodeIndex, num2, false);
			}
			if (i == 0 && GameProgress.GetInt(OpeningCutscene + "_played", 0, GameProgress.Location.Local, null) == 0)
			{
				button.MethodToCall.SetMethod(button.MethodToCall.TargetObject.GetComponent(button.MethodToCall.TargetComponent), nameof(LevelSelector.LoadOpeningCutscene));
			}
			if (MidCutscene != null && i == 15 && LevelInfo.IsLevelUnlocked(EpisodeIndex, i) && GameProgress.GetInt(MidCutscene + "_played", 0, GameProgress.Location.Local, null) == 0)
			{
				button.MethodToCall.SetMethod(button.MethodToCall.TargetObject.GetComponent(button.MethodToCall.TargetComponent), nameof(LevelSelector.LoadMidCutscene));
			}
			int index;
			if (Singleton<DailyChallenge>.Instance.IsDailyChallenge(EpisodeIndex, i, out index) && Singleton<DailyChallenge>.Instance.IsLocationRevealed(index) && !Singleton<DailyChallenge>.Instance.DailyChallengeCollected(index))
			{
				GameObject gameObject;
				switch (Singleton<DailyChallenge>.Instance.TodaysLootCrate(index))
				{
					default:
						gameObject = UnityEngine.Object.Instantiate<GameObject>(m_woodCrate);
						break;
					case LootCrateType.Metal:
						gameObject = UnityEngine.Object.Instantiate<GameObject>(m_metalCrate);
						break;
					case LootCrateType.Gold:
						gameObject = UnityEngine.Object.Instantiate<GameObject>(m_goldCrate);
						break;
					case LootCrateType.Cardboard:
						gameObject = UnityEngine.Object.Instantiate<GameObject>(m_cardboardCrate);
						break;
					case LootCrateType.Glass:
						gameObject = UnityEngine.Object.Instantiate<GameObject>(m_glassCrate);
						break;
					case LootCrateType.Bronze:
						gameObject = UnityEngine.Object.Instantiate<GameObject>(m_bronzeCrate);
						break;
					case LootCrateType.Marble:
						gameObject = UnityEngine.Object.Instantiate<GameObject>(m_marbleCrate);
						break;
				}
				gameObject.layer = button.gameObject.layer;
				gameObject.transform.parent = button.transform;
				gameObject.transform.localPosition = new Vector3(1.25f, 1.25f, -1f);
				gameObject.GetComponent<Animation>().Play();
			}
		}
		if (m_pageTwoComingSoon && m_levels.Count > 15)
		{
			GameObject gameObject2 = UnityEngine.Object.Instantiate<GameObject>(m_comingSoonIcon);
			gameObject2.transform.parent = m_buttonGrid.transform.GetChild(22);
			gameObject2.transform.localPosition = Vector3.zero - Vector3.forward * 4f;
			if (!m_pageThreeComingSoon || m_levels.Count <= 30)
			{
				Transform transform = UnityEngine.Object.Instantiate<Transform>(gameObject2.transform.GetChild(0));
				transform.parent = gameObject2.transform;
				Vector3 localPosition = Vector3.zero + Vector3.right * WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)Screen.width * 1.5f, 0f, 0f)).x;
				localPosition.y = gameObject2.transform.GetChild(0).transform.localPosition.y;
				transform.transform.localPosition = localPosition;
				m_extraDarkLayerRight = transform.gameObject;
			}
		}
		if (m_pageThreeComingSoon && m_levels.Count > 30)
		{
			GameObject gameObject3 = UnityEngine.Object.Instantiate<GameObject>(m_comingSoonIcon);
			gameObject3.transform.parent = m_buttonGrid.transform.GetChild(37);
			gameObject3.transform.localPosition = Vector3.zero - Vector3.forward * 4f;
			Transform transform2 = UnityEngine.Object.Instantiate<Transform>(gameObject3.transform.GetChild(0));
			transform2.parent = gameObject3.transform;
			Vector3 localPosition2 = Vector3.zero + Vector3.right * WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)Screen.width * 1.5f, 0f, 0f)).x;
			localPosition2.y = gameObject3.transform.GetChild(0).transform.localPosition.y;
			transform2.transform.localPosition = localPosition2;
			m_extraDarkLayerRight = transform2.gameObject;
		}
		m_startingCutsceneButton.gameObject.SetActive(GameProgress.GetInt(m_startingCutsceneButton.GetComponent<Button>().MethodToCall.GetParameter<string>(0) + "_played", 0, GameProgress.Location.Local, null) == 1);
		bool active = num >= m_midCutsceneButtonPage * 15 && m_levels.Count > 15 && !string.IsNullOrEmpty(MidCutscene) && GameProgress.GetInt(m_midCutsceneButton.GetComponent<Button>().MethodToCall.GetParameter<string>(0) + "_played", 0, GameProgress.Location.Local, null) == 1;
		bool active2 = m_levels.Count > 15 && !string.IsNullOrEmpty(EndingCutscene) && GameProgress.GetInt(m_endingCutsceneButton.GetComponent<Button>().MethodToCall.GetParameter<string>(0) + "_played", 0, GameProgress.Location.Local, null) == 1;
		if (m_midCutsceneButton)
		{
			m_midCutsceneButton.gameObject.SetActive(active);
		}
		if (m_endingCutsceneButton)
		{
			m_endingCutsceneButton.gameObject.SetActive(active2);
		}
	}

	private void CreatePageDots()
	{
		Vector3 position = -Vector3.up * WPFMonoBehaviour.hudCamera.orthographicSize / 1.25f;
		GameObject gameObject = UnityEngine.Object.Instantiate<GameObject>(new GameObject(), position, Quaternion.identity);
		gameObject.name = "PageDots";
		gameObject.transform.parent = base.transform;
		float num = -(float)m_pageCount / 2f * 1.2f;
		for (int i = 0; i < m_pageCount; i++)
		{
			GameObject gameObject2 = UnityEngine.Object.Instantiate<GameObject>(m_pageDot);
			gameObject2.transform.parent = gameObject.transform;
			gameObject2.transform.localPosition = new Vector3(num + (float)i * 1.2f, 0f, -95f);
			gameObject2.name = "Dot" + i + 1;
			PageDot component = gameObject2.GetComponent<PageDot>();
			m_dotsList.Add(component);
			if (i == m_page)
			{
				m_dotsList[i].Enable();
			}
			else
			{
				m_dotsList[i].Disable();
			}
		}
	}



	private void LayoutButtons(int activePage)
	{
		int page = m_page;
		m_page = activePage;
		if (page != m_page)
		{
			OnPageChanged();
		}
		float num = Mathf.Clamp((float)Screen.width / 7f, (float)(80 * Screen.width) / 1024f, (float)(160 * Screen.height) / 768f);
		Vector2 vector = new Vector2(((float)Screen.width - num * (float)(m_buttonGrid.horizontalCount - 1)) / 2f, (float)Screen.height * 0.75f);
		Vector2 vector2 = new Vector2(num, (float)Screen.height * 0.22f);
		int num2 = Screen.width / 4;
		m_rightDragLimit = -WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)(Screen.width * m_pageCount - num2), 0f, 0f)).x;
		m_leftDragLimit = -WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)num2, 0f, 0f)).x;
		int num3 = Screen.width * m_page;
		m_buttonGrid.transform.position = new Vector3(-WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)(Screen.width / 2 + num3), 0f, 0f)).x, m_buttonGrid.transform.localPosition.y, m_buttonGrid.transform.localPosition.z);
		for (int i = m_buttonGrid.transform.childCount - 1; i >= 0; i--)
		{
			int num4 = i % m_levelsPerPage / 5;
			int num5 = i % 5;
			int num6 = i / m_levelsPerPage;
			int num7 = Screen.width * num6;
			Button component = m_buttonGrid.transform.GetChild(i).GetComponent<Button>();
			Vector3 position = new Vector3(vector.x + (float)num5 * vector2.x + (float)num7 - (float)num3, vector.y - (float)num4 * vector2.y, 20f);
			Vector3 position2 = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(position);
			if (!GameProgress.GetFullVersionUnlocked() && m_episodeLevelsGameDataIndex > 0 && num6 == 0 && num4 == 0)
			{
				position2.z -= 10f;
			}
			component.transform.position = position2;
		}
		for (int j = 0; j < m_dotsList.Count; j++)
		{
			if (j == m_page)
			{
				m_dotsList[j].Enable();
			}
			else
			{
				m_dotsList[j].Disable();
			}
		}
		if (m_extraDarkLayerRight)
		{
			Vector3 localPosition = m_extraDarkLayerRight.transform.localPosition;
			localPosition.x = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)Screen.width * 1.5f, 0f, 0f)).x;
			m_extraDarkLayerRight.transform.localPosition = localPosition;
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
		bool flagSwipeEnded;
		float num0 = m_trackpadSwipe.Update(out flagSwipeEnded);
		if (num0 != 0f && !m_interacting && !m_isDialogOpen)
		{
			float num00 = num0 * 2f * WPFMonoBehaviour.hudCamera.orthographicSize / (float)Screen.height;
			m_buttonGrid.transform.localPosition = new Vector3(Mathf.Clamp(m_buttonGrid.transform.localPosition.x + num00, m_rightDragLimit, m_leftDragLimit), m_buttonGrid.transform.localPosition.y, m_buttonGrid.transform.localPosition.z);
			if (!Singleton<InputManager>.Instance.UsesTouchInput)
			{
				m_rightScroll.SetActive(false);
				m_leftScroll.SetActive(false);
			}
		}
		if (flagSwipeEnded && !m_interacting)
		{
			int num01 = m_trackpadSwipe.PageStep();
			if (num01 > 0)
			{
				NextPage();
			}
			else if (num01 < 0)
			{
				PreviousPage();
			}
		}
		if (!m_interacting && !m_trackpadSwipe.Active)
		{
			Vector3 a = new Vector3(-WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)(Screen.width / 2 + Screen.width * m_page), 0f, 0f)).x, m_buttonGrid.transform.localPosition.y, m_buttonGrid.transform.localPosition.z);
			m_buttonGrid.transform.position += (a - m_buttonGrid.transform.position) * Time.deltaTime * 4f;
			float magnitude = (a - m_buttonGrid.transform.position).magnitude;
			if (magnitude < 1f)
			{
				if (UserSettings.GetInt(Singleton<GameManager>.Instance.CurrentSceneName + "_active_page", -1) != m_page)
				{
					UserSettings.SetInt(Singleton<GameManager>.Instance.CurrentSceneName + "_active_page", m_page);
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
		GuiManager.Pointer pointer = GuiManager.GetPointer();
		if (pointer.down && pointer.widget != m_leftScroll.GetComponent<Widget>() && pointer.widget != m_rightScroll.GetComponent<Widget>())
		{
			m_initialInputPos = pointer.position;
			m_lastInputPos = pointer.position;
			m_interacting = true;
		}
		if (pointer.dragging && m_interacting)
		{
			Vector3 vector = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(m_lastInputPos);
			Vector3 vector2 = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(pointer.position);
			m_lastInputPos = pointer.position;
			float num = vector2.x - vector.x;
			m_buttonGrid.transform.localPosition = new Vector3(Mathf.Clamp(m_buttonGrid.transform.localPosition.x + num, m_rightDragLimit, m_leftDragLimit), m_buttonGrid.transform.localPosition.y, m_buttonGrid.transform.localPosition.z);
			Vector3 vector3 = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(m_initialInputPos);
			if (!Singleton<InputManager>.Instance.UsesTouchInput && Mathf.Abs(vector2.x - vector3.x) > 0.2f)
			{
				m_rightScroll.SetActive(false);
				m_leftScroll.SetActive(false);
			}
			if (Mathf.Abs(vector2.x - vector3.x) > 1f)
			{
				Singleton<GuiManager>.Instance.ResetFocus();
			}
		}
		if (pointer.up && m_interacting)
		{
			float num2 = m_lastInputPos.x - m_initialInputPos.x;
			int page = m_page;
			if (num2 < (float)(-(float)Screen.width / 16))
			{
				m_page++;
				m_page = Mathf.Clamp(m_page, 0, m_pageCount - 1);
				for (int i = 0; i < m_dotsList.Count; i++)
				{
					if (i == m_page)
					{
						m_dotsList[i].Enable();
					}
					else
					{
						m_dotsList[i].Disable();
					}
				}
			}
			else if (num2 > (float)(Screen.width / 16))
			{
				m_page--;
				m_page = Mathf.Clamp(m_page, 0, m_pageCount - 1);
				for (int j = 0; j < m_dotsList.Count; j++)
				{
					if (j == m_page)
					{
						m_dotsList[j].Enable();
					}
					else
					{
						m_dotsList[j].Disable();
					}
				}
			}
			m_page = Mathf.Clamp(m_page, 0, m_pageCount - 1);
			if (page != m_page)
			{
				OnPageChanged();
			}
			m_interacting = false;
		}
		if (m_startingCutsceneButton.gameObject.activeInHierarchy)
		{
			float num3 = 4f;
			float num4 = (float)Screen.width / (float)Screen.height;
			if (num4 < 1.45f)
			{
				num3 /= 1.45f / num4;
			}
			Vector3 position = m_buttonGrid.transform.GetChild(0).position - Vector3.right * num3;
			m_startingCutsceneButton.position = position;
		}
		if (m_midCutsceneButton && m_midCutsceneButton.gameObject.activeInHierarchy && m_midCutsceneButtonPage * 15 < m_buttonGrid.transform.childCount)
		{
			float num5 = 4f;
			float num6 = (float)Screen.width / (float)Screen.height;
			if (num6 < 1.45f)
			{
				num5 /= 1.45f / num6;
			}
			int num7 = m_midCutsceneButtonPage * 15;
			Mathf.Clamp(num7, 0, m_buttonGrid.transform.childCount - 1);
			Vector3 position2 = m_buttonGrid.transform.GetChild(num7).position - Vector3.right * num5;
			m_midCutsceneButton.position = position2;
		}
		if (m_endingCutsceneButton.gameObject.activeInHierarchy)
		{
			float num8 = 4f;
			float num9 = (float)Screen.width / (float)Screen.height;
			if (num9 < 1.45f)
			{
				num8 /= 1.45f / num9;
			}
			m_endingCutsceneButton.position = m_buttonGrid.transform.GetChild(m_buttonGrid.transform.childCount - 1).position + Vector3.right * num8;
		}
	}

	private bool isInInteractiveArea(Vector2 touchPos)
	{
		return touchPos.y > (float)Screen.height * 0.1f && touchPos.y < (float)Screen.height * 0.8f;
	}

	private void ShowStarEffect()
	{
		base.StartCoroutine(PlaySoundEffect());
		GameObject gameObject = UnityEngine.Object.Instantiate<GameObject>(m_starEffect);
		gameObject.transform.position = new Vector3(0f, 0f, -90f);
		gameObject.GetComponent<ParticleSystem>().Play();
	}

	private IEnumerator PlaySoundEffect()
	{
		yield return null;
		Singleton<AudioManager>.Instance.Play2dEffect(Singleton<GameManager>.Instance.gameData.commonAudioCollection.sandboxLevelUnlocked);
		yield break;
	}

	private void UnlockLevel(Button button, int index, bool isJoker)
	{
		button.transform.Find("LevelNumber").GetComponent<TextMesh>().text = LevelSelector.DifferentiatedLevelLabel(index);
		button.transform.Find("Lock").gameObject.SetActive(false);
		button.MethodToCall.SetMethod(base.gameObject.GetComponent<LevelSelector>(), (!isJoker) ? nameof(LevelSelector.LoadLevel) : nameof(LevelSelector.LoadStarLevel), index.ToString());
		ButtonAnimation component = button.GetComponent<ButtonAnimation>();
		if (component != null)
		{
			component.RemoveInputListener();
		}
		string sceneName = Levels[index].sceneName;
		int @int = GameProgress.GetInt(sceneName + "_stars", 0, GameProgress.Location.Local, null);
		bool flag = GameProgress.HasCollectedSnoutCoins(sceneName, 0);
		bool flag2 = GameProgress.HasCollectedSnoutCoins(sceneName, 1);
		bool flag3 = GameProgress.HasCollectedSnoutCoins(sceneName, 2);
		GameObject[] array = new GameObject[]
		{
			button.transform.Find("StarSet/Star1").gameObject,
			button.transform.Find("StarSet/Star2").gameObject,
			button.transform.Find("StarSet/Star3").gameObject,
			button.transform.Find("CoinSet/Star1").gameObject,
			button.transform.Find("CoinSet/Star2").gameObject,
			button.transform.Find("CoinSet/Star3").gameObject
		};
		int num = 0;
		if (flag)
		{
			num++;
		}
		if (flag2)
		{
			num++;
		}
		if (flag3)
		{
			num++;
		}
		for (int i = 0; i < 3; i++)
		{
			bool flag4 = i + 1 <= @int;
			bool flag5 = i + 1 <= num || Singleton<BuildCustomizationLoader>.Instance.IsOdyssey;
			array[i].SetActive(flag4 && !flag5);
			array[i + 3].SetActive(flag4 && flag5);
		}
		if (isJoker)
		{
			GameObject gameObject = button.transform.Find("StarSetsLocked").gameObject;
			gameObject.SetActive(false);
		}
	}

	private void AddLockedPanel(Button button)
	{
		if (WPFMonoBehaviour.gameData.m_lockedLevelRowPanel)
		{
			float num = Mathf.Abs((WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(Vector3.zero) - WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3(ButtonXGap, 0f, 0f))).x);
			GameObject gameObject = UnityEngine.Object.Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_lockedLevelRowPanel);
			gameObject.transform.parent = button.transform;
			gameObject.transform.localPosition = new Vector3(2f * num, 0f, 1f);
			float x = button.GetComponent<BoxCollider>().size.x;
			float num2 = 16.666666f + x;
			float num3 = num * 4f + x;
			gameObject.transform.localScale = new Vector3(num3 / num2, 1f, 1f);
		}
	}

	private void LockLevel(Button button, int index, bool isJoker, bool isContentLimited, bool isAdUnlocked)
	{
		button.transform.Find("LevelNumber").gameObject.SetActive(false);
		GameObject gameObject = button.transform.Find("StarSet").gameObject;
		gameObject.SetActive(false);
		button.gameObject.AddComponent<InactiveButton>();
		Transform transform = button.transform.Find("CoinSet");
		if (transform != null)
		{
			transform.gameObject.SetActive(false);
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
			int num;
			int num2;
			LevelInfo.GetStarLevelStars(EpisodeIndex, levelIndex, out num, out num2);
			TextMesh component = jokerButton.transform.Find("StarSetsLocked/StarsCollected").GetComponent<TextMesh>();
			component.text = string.Concat(new object[]
			{
				string.Empty,
				num,
				"/",
				num2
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
