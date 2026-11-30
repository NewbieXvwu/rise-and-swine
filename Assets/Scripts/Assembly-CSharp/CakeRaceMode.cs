using CakeRace;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class CakeRaceMode : GameMode
{
	public bool IsRaceOn { get; private set; }

	public bool LocalPlayerIsWinner
	{
		get
		{
			return CurrentScore >= OpponentScore;
		}
	}

	public int CollectedCakes { get; private set; }

	public float RaceTimeLeft { get; private set; }

	public int CurrentScore { get; private set; }

	public int OpponentScore { get; set; }

	private float CollectMultiplier { get; set; }

	private float ExplodeMultiplier { get; set; }

	public int GainedXP
	{
		get
		{
			return gainedXP;
		}
	}

	private string TutorialPromotionCount
	{
		get
		{
			return string.Format("{0}_{1}", "Tutorial_Promotion_Count", base.gameManager.CurrentSceneName);
		}
	}

	private string MechanicPromotionCount
	{
		get
		{
			return string.Format("{0} {1}", "Mechanic_Promotion_Count", base.gameManager.CurrentSceneName);
		}
	}

	public static CakeRaceReplay OpponentReplay { get; set; }

	public static CakeRaceReplay CurrentReplay { get; set; }

	public static CakeRaceInfo CurrentCakeRaceInfo
	{
		get
		{
			return CakeRaceMode.cakeRaceInfo.Value;
		}
		set
		{
			CakeRaceMode.cakeRaceInfo = new CakeRaceInfo?(value);
		}
	}

	public static LootCrateType CurrentRewardCrate { get; private set; }

	public int CurrentTrackIndex
	{
		get
		{
			return CakeRaceMode.currentRaceTrackIndex;
		}
	}

	public static bool IsPreviewMode
	{
		get
		{
			return false;
		}
	}

	public override void InitGameMode()
	{
		CakeRaceInfo? cakeRaceInfo = CakeRaceMode.cakeRaceInfo;
		if (cakeRaceInfo == null)
		{
			FindCakeRaceInfo(CakeRaceMode.currentRaceTrackIndex);
		}
		else
		{
			CakeRaceMode.currentRaceTrackIndex = CakeRaceMode.cakeRaceInfo.Value.TrackIndex;
		}
		gainedXP = 0;
		IsRaceOn = false;
		InitScoreVariables();
		CreateCakes();
		CreateProps();
		base.Preview = CreatePreview();
		base.CurrentConstructionGridRows = CakeRaceMode.cakeRaceInfo.Value.Start.GridData;
		base.CameraLimits = CakeRaceMode.cakeRaceInfo.Value.CameraLimits;
		base.GridCellPrefab = CakeRaceMode.cakeRaceInfo.Value.GridCellPrefab;
		base.TutorialPage = CakeRaceMode.cakeRaceInfo.Value.TutorialBookPrefab;
		int num = 1;
		int newGridHeight = 1;
		for (int i = 0; i < base.CurrentConstructionGridRows.Count; i++)
		{
			if (base.CurrentConstructionGridRows[i] != 0)
			{
				int numberOfHighestBit = WPFMonoBehaviour.GetNumberOfHighestBit(base.CurrentConstructionGridRows[i]);
				if (numberOfHighestBit + 1 > num)
				{
					num = numberOfHighestBit + 1;
				}
				newGridHeight = i + 1;
			}
		}
		int newGridXMin = -(num - 1) / 2;
		int newGridXMax = num / 2;
		levelManager.CreateGrid(num, newGridHeight, newGridXMin, newGridXMax, CakeRaceMode.cakeRaceInfo.Value.Start.Position);
		base.ContraptionProto.transform.position = CakeRaceMode.cakeRaceInfo.Value.Start.Position;
		InitParts();
		base.CameraOffset = new Vector3(0f, 15f, 0f);
		base.PreviewOffset = new Vector3(0f, 15f, 0f);
		base.ConstructionOffset = new Vector3(0f, 0f, 0f);
		timeRunning = false;
		if (levelManager.ConstructionUI)
		{
			if (GameProgress.HasKey(SchematicButton.LastLoadedSlotKey, GameProgress.Location.Local, null))
			{
				base.CurrentContraptionIndex = GameProgress.GetInt(SchematicButton.LastLoadedSlotKey, 0, GameProgress.Location.Local, null);
			}
			base.BuildContraption(WPFPrefs.LoadContraptionDataset(base.GetCurrentContraptionName()));
			foreach (ConstructionUI.PartDesc partDesc in levelManager.ConstructionUI.PartDescriptors)
			{
				EventManager.Send(new PartCountChanged(partDesc.part.m_partType, partDesc.CurrentCount));
			}
		}
		EventManager.Connect(new EventManager.OnEvent<TimeBomb.BombOutOfBounds>(OnBombOutOfBounds));
	}

	private void InitScoreVariables()
	{
		CollectMultiplier = 1f;
		ExplodeMultiplier = 0.1f;
	}

	private void InitParts()
	{
		if (parts != null)
		{
			return;
		}
		parts = new List<LevelManager.PartCount>(CakeRaceMode.cakeRaceInfo.Value.CustomParts);
		BasePart currentFavorite = Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite;
		bool flag = false;
		bool flag2 = false;
		foreach (LevelManager.PartCount partCount in parts)
		{
			if (partCount.type == BasePart.PartType.TimeBomb)
			{
				flag = true;
				partCount.count = 1;
			}
			if (!flag2 && currentFavorite != null && partCount.type == currentFavorite.m_partType)
			{
				flag2 = true;
			}
		}
		if (!flag)
		{
			LevelManager.PartCount partCount2 = new LevelManager.PartCount();
			partCount2.type = BasePart.PartType.TimeBomb;
			partCount2.count = 1;
			parts.Add(partCount2);
		}
		if (!flag2 && currentFavorite != null)
		{
			LevelManager.PartCount partCount3 = new LevelManager.PartCount();
			partCount3.type = currentFavorite.m_partType;
			partCount3.count = 1;
			parts.Add(partCount3);
		}
	}

	public override void OnDataLoadedDone()
	{
		PartBox[] array = UnityEngine.Object.FindObjectsByType<PartBox>();
		if (array != null && array.Length > 0)
		{
			for (int i = 0; i < array.Length; i++)
			{
				array[i].gameObject.SetActive(false);
			}
		}
		for (int j = 0; j < StarBox.StarBoxes.Count; j++)
		{
			StarBox.StarBoxes[j].gameObject.SetActive(false);
		}
		for (int k = 0; k < Challenge.Challenges.Count; k++)
		{
			Challenge.Challenges[k].gameObject.SetActive(false);
		}
		if (levelManager.GoalPosition != null)
		{
			levelManager.GoalPosition.gameObject.SetActive(false);
		}
		levelManager.m_sandbox = false;
		levelManager.m_raceLevel = false;
		Singleton<GuiManager>.Instance.enabled = true;
	}

	public override void OnDataLoadedStart()
	{
	}

	public override void CleanUp()
	{
		base.CleanUp();
		EventManager.Disconnect(new EventManager.OnEvent<TimeBomb.BombOutOfBounds>(OnBombOutOfBounds));
		// StartRace subscribes and only EndRace unsubscribes, so a race left
		// from the pause menu kept this mode listening for the next race's bomb.
		EventManager.Disconnect(new EventManager.OnEvent<TimeBombExplodeEvent>(OnTimeBombExplode));
		CakeRaceMode.cakeRaceInfo = null;
	}

	public override void Update()
	{
		if (levelManager.gameState == LevelManager.GameState.Running && IsRaceOn)
		{
			if (timeRunning)
			{
				RaceTimeLeft -= Time.deltaTime;
				if (RaceTimeLeft <= 0f)
				{
					EndRace(-1, true);
				}
			}
			else
			{
				timeRunning = ((base.ContraptionRunning.FindPig().transform.position - levelManager.PigStartPosition).magnitude >= 1f);
				if (timeRunning)
				{
					EventManager.Send(new UIEvent(UIEvent.Type.CakeRaceTimerStarted));
				}
			}
		}
		base.Update();
	}

	public override LevelManager.GameState SetGameState(LevelManager.GameState currentState, LevelManager.GameState newState)
	{
		LevelManager.GameState gameState = currentState;
		switch (newState)
		{
			case LevelManager.GameState.Building:
				if (GameTime.IsPaused())
				{
					GameTime.Pause(false);
				}
				if (currentState == LevelManager.GameState.Running || currentState == LevelManager.GameState.PausedWhileRunning)
				{
					base.StopRunningContraption();
					retries++;
					if (retries == 3 && !levelManager.m_sandbox && !tutorialBookOpened)
					{
						int num = GameProgress.GetInt("Tutorial_Promotion_Count", 0, GameProgress.Location.Local, null);
						if (num < 3 && !GameProgress.IsLevelCompleted(base.gameManager.CurrentSceneName) && GameProgress.GetInt(TutorialPromotionCount, 0, GameProgress.Location.Local, null) == 0)
						{
							openTutorial = true;
							num++;
							GameProgress.SetInt("Tutorial_Promotion_Count", num, GameProgress.Location.Local);
							GameProgress.SetInt(TutorialPromotionCount, 1, GameProgress.Location.Local);
						}
					}
					bool @bool = GameProgress.GetBool(base.gameManager.CurrentSceneName + "_autobuild_available", false, GameProgress.Location.Local, null);
					bool bool2 = GameProgress.GetBool("PermanentBlueprint", false, GameProgress.Location.Local, null);
					// Cake races never showed the branded mechanic gift, so their
					// retries must not spend one of the two daily gifts either. The
					// original gate was the missing ad texture, which kept this branch
					// dead until the ad code was removed.
					if (!levelManager.m_sandbox && retries == 5 && ((!bool2 && !levelManager.SuperBluePrintsAllowed) || (!@bool && levelManager.SuperBluePrintsAllowed)))
					{
						int num3 = GameProgress.GetInt("Mechanic_Promotion_Count", 0, GameProgress.Location.Local, null);
						long num4 = Convert.ToInt64(GameProgress.GetString("Last_Mechanic_Promotion_Time_Binary", "0", GameProgress.Location.Local, null));
						DateTime value = DateTime.Now;
						if (num4 != 0L)
						{
							value = DateTime.FromBinary(num4);
						}
						else
						{
							GameProgress.SetString("Last_Mechanic_Promotion_Time_Binary", value.ToBinary().ToString(), GameProgress.Location.Local);
						}
						if ((DateTime.Now.Subtract(value).TotalMinutes > 1440.0 || num3 < 3) && !GameProgress.IsLevelCompleted(base.gameManager.CurrentSceneName) && GameProgress.GetInt(MechanicPromotionCount, 0, GameProgress.Location.Local, null) == 0)
						{
							if (num3 < 1)
							{
								GameProgress.AddBluePrints(1);
							}
							openMechanicInfo = true;
							num3++;
							GameProgress.SetInt("Mechanic_Promotion_Count", num3, GameProgress.Location.Local);
							GameProgress.SetInt(MechanicPromotionCount, 1, GameProgress.Location.Local);
							GameProgress.SetString("Last_Mechanic_Promotion_Time_Binary", DateTime.Now.ToBinary().ToString(), GameProgress.Location.Local);
						}
					}
				}
				if (levelManager.m_toolboxOpenUponShopActivation)
				{
					levelManager.InGameGUI.BuildMenu.ToolboxButton.OnPressed();
				}
				levelManager.SetupDynamicObjects();
				base.ContraptionProto.SetVisible(true);
				if (levelManager.ConstructionUI)
				{
					levelManager.ConstructionUI.SetEnabled(true, true);
				}
				ResetCakes();
				if (GameProgress.GetString("REPLAY_LEVEL", string.Empty, GameProgress.Location.Local, null) == SceneManager.GetActiveScene().name && LightManager.enabledLightPositions != null && LightManager.enabledLightPositions.Count > 0)
				{
					PointLightSource[] array = UnityEngine.Object.FindObjectsByType<PointLightSource>();
					for (int i = 0; i < array.Length; i++)
					{
						if (LightManager.enabledLightPositions.Contains(array[i].transform.position))
						{
							array[i].isEnabled = true;
						}
					}
					GameProgress.SetString("REPLAY_LEVEL", string.Empty, GameProgress.Location.Local);
				}
				break;
			case LevelManager.GameState.Preview:
				if (GameTime.IsPaused())
				{
					GameTime.Pause(false);
				}
				levelManager.m_previewSpeed = 1f;
				levelManager.m_previewTime = 0f;
				base.ContraptionProto.SetVisible(false);
				if (levelManager.ConstructionUI)
				{
					levelManager.ConstructionUI.SetEnabled(false, true);
				}
				break;
			case LevelManager.GameState.PreviewMoving:
				levelManager.m_previewTime = 0f;
				base.ContraptionProto.SetVisible(false);
				if (levelManager.ConstructionUI)
				{
					levelManager.ConstructionUI.SetEnabled(false, true);
				}
				levelManager.SetupDynamicObjects();
				break;
			case LevelManager.GameState.PreviewWhileBuilding:
				if (levelManager.EggRequired)
				{
					levelManager.InGameGUI.PreviewMenu.SetGoal(base.gameData.m_eggTransportGoal);
				}
				else if (levelManager.PumpkinRequired)
				{
					levelManager.InGameGUI.PreviewMenu.SetGoal(base.gameData.m_pumpkinTransportGoal);
				}
				else
				{
					levelManager.InGameGUI.PreviewMenu.SetGoal(base.gameData.m_basicGoal);
				}
				levelManager.InGameGUI.PreviewMenu.SetChallenges(levelManager.Challenges);
				if (levelManager.ConstructionUI)
				{
					levelManager.ConstructionUI.SetEnabled(false, true);
				}
				levelManager.PreviewCenter = base.ContraptionProto.transform.position;
				levelManager.m_previewDragging = false;
				break;
			case LevelManager.GameState.PreviewWhileRunning:
				levelManager.PreviewCenter = base.ContraptionRunning.transform.position;
				GameTime.Pause(true);
				levelManager.m_previewDragging = false;
				break;
			case LevelManager.GameState.Running:
				if (GameTime.IsPaused())
				{
					GameTime.Pause(false);
				}
				levelManager.TimeElapsed = 0f;
				levelManager.PartsInGoal.Clear();
				levelManager.TimeStarted = false;
				levelManager.PigStartPosition = base.ContraptionProto.FindPig().transform.position;
				if (levelManager.ConstructionUI)
				{
					levelManager.ConstructionUI.SetEnabled(false, false);
				}
				base.ContraptionRunning = base.ContraptionProto.Clone();
				base.ContraptionProto.SetVisible(false);
				if (base.ContraptionProto.HasRegularGlue)
				{
					if (!base.ContraptionProto.HasGluedParts)
					{
						GameProgress.AddSuperGlue(1);
					}
					base.ContraptionProto.RemoveSuperGlue();
				}
				if (base.ContraptionProto.HasSuperMagnet)
				{
					base.ContraptionProto.HasSuperMagnet = false;
				}
				if (base.ContraptionProto.HasNightVision)
				{
					levelManager.LightManager.ToggleNightVision();
					base.ContraptionProto.HasNightVision = false;
				}
				base.ContraptionRunning.StartContraption();
				if (base.ContraptionProto.HasTurboCharge)
				{
					if (base.ContraptionRunning.PowerConsumption == 0f)
					{
						base.ContraptionRunning.HasTurboCharge = false;
						GameProgress.AddTurboCharge(1);
					}
					base.ContraptionProto.HasTurboCharge = false;
				}
				if (gameState == LevelManager.GameState.Building)
				{
					StartRace();
				}
				try {
					base.ContraptionRunning.SaveContraption(base.GetCurrentContraptionName());
				} catch (Exception ex) {
					Debug.LogWarning("Unable to save the contraption: " + ex.Message);
				}
				break;
			case LevelManager.GameState.Continue:
				if (GameTime.IsPaused())
				{
					GameTime.Pause(false);
				}
				if (gameState == LevelManager.GameState.Building || gameState == LevelManager.GameState.PausedWhileBuilding)
				{
					newState = LevelManager.GameState.Building;
				}
				else if (gameState == LevelManager.GameState.CustomizingPart)
				{
					newState = LevelManager.GameState.CustomizingPart;
				}
				else if (!levelManager.HasCompleted && gameState == LevelManager.GameState.LootCrateOpening)
				{
					newState = LevelManager.GameState.Running;
				}
				else
				{
					newState = ((!levelManager.HasCompleted) ? LevelManager.GameState.Running : LevelManager.GameState.Completed);
				}
				break;
			case LevelManager.GameState.PausedWhileRunning:
				GameTime.Pause(true);
				break;
			case LevelManager.GameState.PausedWhileBuilding:
				GameTime.Pause(true);
				break;
			case LevelManager.GameState.AutoBuilding:
				levelManager.StartAutoBuild(levelManager.m_oneStarContraption);
				break;
			case LevelManager.GameState.ShowingUnlockedParts:
				GameTime.Pause(false);
				levelManager.UnlockedPartIndex = -1;
				levelManager.PartShowTimer = 0f;
				break;
			case LevelManager.GameState.SuperAutoBuilding:
				levelManager.StartAutoBuild(levelManager.m_threeStarContraption[levelManager.CurrentSuperBluePrint]);
				break;
		}
		currentState = newState;
		return currentState;
	}

	protected override bool HandleUIEvent(UIEvent data)
	{
		UIEvent.Type type = data.type;
		if (type == UIEvent.Type.ReplayLevel)
		{
			base.StopRunningContraption();
			levelManager.SetGameState(LevelManager.GameState.Building);
			return true;
		}
		if (type != UIEvent.Type.NextLevel && type != UIEvent.Type.LevelSelection)
		{
			return false;
		}
		if (levelManager.gameState != LevelManager.GameState.PausedWhileRunning)
		{
			if (levelManager.gameState == LevelManager.GameState.PausedWhileBuilding)
			{
				if (levelManager.ContraptionProto.HasSuperGlue)
				{
					GameProgress.AddSuperGlue(1);
				}
				if (levelManager.ContraptionProto.HasSuperMagnet)
				{
					GameProgress.AddSuperMagnet(1);
				}
				if (levelManager.ContraptionProto.HasTurboCharge)
				{
					GameProgress.AddTurboCharge(1);
				}
				if (levelManager.ContraptionProto.HasNightVision)
				{
					GameProgress.AddNightVision(1);
				}
			}
			else if (levelManager.gameState == LevelManager.GameState.Completed)
			{
			}
		}
		if (GameTime.IsPaused())
		{
			GameTime.Pause(false);
		}
		if (data.type == UIEvent.Type.NextLevel)
		{
			CakeRaceMenu.FindNewPlayer = true;
		}
		levelManager.SetGameState(LevelManager.GameState.Undefined);
		Singleton<GameManager>.Instance.LoadCakeRaceMenu(true);
		return true;
	}

	protected void OnBombOutOfBounds(TimeBomb.BombOutOfBounds data)
	{
		showBombParticles = true;
	}

	protected override void OnPigOutOfBounds(Pig.PigOutOfBounds data)
	{
		EndRace(-1, true);
	}

	private void StartRace()
	{
		IsRaceOn = true;
		// A race that starts on Sunday and ends after midnight is still that
		// week's race, so remember the week it began in.
		m_raceStartWeek = CakeRaceMenu.LocalCakeRaceWeek();
		CakeRaceMode.CurrentReplay = new CakeRaceReplay(CakeRaceMode.cakeRaceInfo.Value.UniqueIdentifier, HatchManager.CurrentPlayer.PlayFabDisplayName, Singleton<PlayerProgress>.Instance.Level, HasKingsFavoritePart(), null);
		CurrentScore = 0;
		if (ScoreUpdated != null)
		{
			ScoreUpdated(CurrentScore);
		}
		RaceTimeLeft = (float)CakeRaceMode.cakeRaceInfo.Value.TimeLimit;
		CollectedCakes = 0;
		EventManager.Connect(new EventManager.OnEvent<TimeBombExplodeEvent>(OnTimeBombExplode));
	}

	private bool HasKingsFavoritePart()
	{
		BasePart currentFavorite = Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite;
		if (currentFavorite == null)
		{
			return false;
		}
		foreach (BasePart basePart in base.ContraptionRunning.Parts)
		{
			if (basePart != null && basePart.m_partType == currentFavorite.m_partType && basePart.customPartIndex == currentFavorite.customPartIndex)
			{
				return true;
			}
		}
		return false;
	}

	private void OnTimeBombExplode(TimeBombExplodeEvent data)
	{
		EndRace(-1, false);
	}

	private void EndRace(int cakeIndex, bool waitToExplode = true)
	{
		EventManager.Disconnect(new EventManager.OnEvent<TimeBombExplodeEvent>(OnTimeBombExplode));
		if (IsRaceOn && levelManager.gameState != LevelManager.GameState.CakeRaceCompleted)
		{
			int collectTime = RaceTimeLeftInHundrethOfSeconds();
			CakeRaceMode.CurrentReplay.SetCollectedCake(cakeIndex, collectTime);
			AddScore(CakeRaceReplay.CalculateCakeScore(cakeIndex < 0, collectTime, Singleton<PlayerProgress>.Instance.Level, HasKingsFavoritePart()));
			IsRaceOn = false;
			OpponentScore = 0;
			if (CakeRaceMode.OpponentReplay != null)
			{
				OpponentScore = CakeRaceReplay.TotalScore(CakeRaceMode.OpponentReplay);
			}
			PlayerProgressBar.Instance.DelayUpdate();
			gainedXP = Singleton<PlayerProgress>.Instance.AddExperience((!LocalPlayerIsWinner) ? PlayerProgress.ExperienceType.LoseCakeRace : PlayerProgress.ExperienceType.WinCakeRace);
			int num = GameProgress.GetInt("cake_race_total_wins", 0, GameProgress.Location.Local, null);
			if (!CakeRaceMode.IsPreviewMode && LocalPlayerIsWinner)
			{
				RewardCrate(num);
				CakeRaceMenu.WinCount++;
			}
			else
			{
				CakeRaceMode.CurrentRewardCrate = LootCrateType.None;
			}
			int trackIndex = CakeRaceMenu.GetTrackIndex(CakeRaceMode.cakeRaceInfo.Value.UniqueIdentifier, false);
			if (IsPersonalBest(trackIndex, CurrentScore) && trackIndex >= 0 && trackIndex < 7)
			{
				string text = CakeRaceMode.CurrentReplay.TrimmedString();
				SavePersonalBest(trackIndex, text);
			}
			CoroutineRunner.Instance.StartCoroutine(EndingSequence(waitToExplode));
			int num2 = GameProgress.GetInt("cake_race_total_losses", 0, GameProgress.Location.Local, null);
			string currentSeasonID = CakeRaceMode.GetCurrentSeasonID();
			string key2 = string.Format("Season_{0}_wins", currentSeasonID);
			string key3 = string.Format("Season_{0}_losses", currentSeasonID);
			int num3 = GameProgress.GetInt(key2, 0, GameProgress.Location.Local, null);
			int num4 = GameProgress.GetInt(key3, 0, GameProgress.Location.Local, null);
			if (LocalPlayerIsWinner)
			{
				GameProgress.SetInt("cake_race_total_wins", ++num, GameProgress.Location.Local);
				GameProgress.SetInt(key2, ++num3, GameProgress.Location.Local);
				CakeRaceMenu.RecordLocalWin((m_raceStartWeek > 0) ? m_raceStartWeek : CakeRaceMenu.LocalCakeRaceWeek());
			}
			else
			{
				GameProgress.SetInt("cake_race_total_losses", ++num2, GameProgress.Location.Local);
				GameProgress.SetInt(key3, ++num4, GameProgress.Location.Local);
			}
		}
	}

	private bool IsPersonalBest(int trackIndex, int score)
	{
		string key = string.Format("cake_race_track_{0}_pb_replay", trackIndex);
		int num = 0;
		if (GameProgress.HasKey(key, GameProgress.Location.Local, null))
		{
			CakeRaceReplay replay = new CakeRaceReplay(GameProgress.GetString(key, string.Empty, GameProgress.Location.Local, null));
			num = CakeRaceReplay.TotalScore(replay);
		}
		return num < score;
	}

	public CakeRaceReplay PersonalBest()
	{
		CakeRaceInfo? cakeRaceInfo = CakeRaceMode.cakeRaceInfo;
		if (cakeRaceInfo == null)
		{
			return null;
		}
		int trackIndex = CakeRaceMenu.GetTrackIndex(CakeRaceMode.cakeRaceInfo.Value.UniqueIdentifier, false);
		string key = string.Format("cake_race_track_{0}_pb_replay", trackIndex);
		if (GameProgress.HasKey(key, GameProgress.Location.Local, null))
		{
			return new CakeRaceReplay(GameProgress.GetString(key, string.Empty, GameProgress.Location.Local, null));
		}
		return null;
	}

	private void SavePersonalBest(int trackIndex, string replay)
	{
		string key = string.Format("cake_race_track_{0}_pb_replay", trackIndex);
		GameProgress.SetString(key, replay, GameProgress.Location.Local);
	}

	public static void ClearPersonalBestData()
	{
		for (int i = 0; i < 7; i++)
		{
			string key = string.Format("cake_race_track_{0}_pb_replay", i);
			GameProgress.DeleteKey(key, GameProgress.Location.Local);
		}
	}

	public static string GetCurrentSeasonID()
	{
		int week = CakeRaceMenu.CurrentCakeRaceWeek();
		int year = Singleton<TimeManager>.Instance.ServerTime.Year;
		// A saved online week keeps the calendar year as before. Only the
		// ISO week derived offline gets its matching ISO week-year, so a
		// 2025 week can still start in December 2024.
		if (OfflineCakeRace.CurrentWeekYear > 0 && week == OfflineCakeRace.CurrentWeek)
		{
			year = OfflineCakeRace.CurrentWeekYear;
		}
		return string.Format("{0:0000}_{1:0000}", week, year);
	}

	private IEnumerator EndingSequence(bool waitToExplode)
	{
		GadgetButtonList buttonList = levelManager.InGameGUI.FlightMenu.ButtonList;
		for (int i = 0; i < buttonList.Buttons.Count; i++)
		{
			buttonList.Buttons[i].Lock(true);
		}
		CoroutineRunner.Instance.StartCoroutine(CoroutineRunner.MoveObject(buttonList.transform, buttonList.transform.position + Vector3.down * 4f, 1.5f, false));
		Pig pig = levelManager.ContraptionRunning.FindPig() as Pig;
		pig.SetExpression(Pig.Expressions.Fear);
		levelManager.InGameGUI.CakeRaceHUD.SetTimeBombMode(CakeRaceHUD.TimerMode.TimesUp, true, false);
		if (waitToExplode)
		{
			Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(base.gameData.commonAudioCollection.timeBombAlarm[0]);
		}
		levelManager.SetGameState(LevelManager.GameState.CakeRaceExploding);
		if (waitToExplode)
		{
			yield return new WaitForSeconds(3f);
		}
		if (showBombParticles)
		{
			ShowTimeBombParticles();
		}
		levelManager.SetGameState(LevelManager.GameState.CakeRaceCompleted);
		yield break;
	}

	private void ShowTimeBombParticles()
	{
		BasePart basePart = base.ContraptionRunning.FindPart(BasePart.PartType.TimeBomb);
		bool flag = WPFMonoBehaviour.mainCamera.transform.position.x < basePart.transform.position.x;
		Vector3 b = (!flag) ? new Vector3(-19f, 0f, 5f) : new Vector3(19f, 0f, 5f);
		Vector3 euler = (!flag) ? new Vector3(0f, 0f, -45f) : new Vector3(0f, 0f, 45f);
		GameObject gameObject = UnityEngine.Object.Instantiate(base.gameData.m_cakeRaceBombParticles);
		gameObject.transform.position = WPFMonoBehaviour.hudCamera.transform.position + b;
		gameObject.transform.rotation = Quaternion.Euler(euler);
	}

	private void RewardCrate(int rewardIndex)
	{
		LootCrateType lootCrateType = LootCrateType.Cardboard;
		if (Singleton<GameConfigurationManager>.Instance.HasValue("cake_race", "loot_crates"))
		{
			string[] array = Singleton<GameConfigurationManager>.Instance.GetValue<string>("cake_race", "loot_crates").Split(new char[]
			{
				','
			});
			int num = rewardIndex % array.Length;
			int num2;
			if (array != null && array.Length > 0 && num >= 0 && int.TryParse(array[num], out num2))
			{
				lootCrateType = (LootCrateType)num2;
			}
		}
		CakeRaceMode.CurrentRewardCrate = lootCrateType;
		if (lootCrateType != LootCrateType.None)
		{
			LootCrateSlots.AddLootCrateToFreeSlot(lootCrateType);
		}
	}

	private void AddScore(int amount)
	{
		CurrentScore += amount;
		if (ScoreUpdated != null)
		{
			ScoreUpdated(CurrentScore);
		}
	}

	private void CreateCakes()
	{
		CakeRaceInfo? cakeRaceInfo = CakeRaceMode.cakeRaceInfo;
		if (cakeRaceInfo == null)
		{
			return;
		}
		if (cakes == null)
		{
			cakes = new List<Cake>();
			for (int i = 0; i < CakeRaceMode.cakeRaceInfo.Value.CakeLocations.Length; i++)
			{
				ObjectLocation objectLocation = CakeRaceMode.cakeRaceInfo.Value.CakeLocations[i];
				GameObject gameObject = UnityEngine.Object.Instantiate(objectLocation.Prefab, objectLocation.Position, objectLocation.Rotation);
				Cake component = gameObject.GetComponent<Cake>();
				UnityEngine.Debug.LogWarning("Add cake collected listener " + i.ToString());
				component.OnCakeCollected += OnCakeCollected;
				cakes.Add(component);
			}
		}
	}

	private void CreateProps()
	{
		CakeRaceInfo? cakeRaceInfo = CakeRaceMode.cakeRaceInfo;
		if (cakeRaceInfo == null)
		{
			return;
		}
		for (int i = 0; i < CakeRaceMode.cakeRaceInfo.Value.Props.Length; i++)
		{
			ObjectLocation objectLocation = CakeRaceMode.cakeRaceInfo.Value.Props[i];
			UnityEngine.Object.Instantiate(objectLocation.Prefab, objectLocation.Position, objectLocation.Rotation);
		}
	}

	private void InstantiateObjects(ObjectLocation[] locationData)
	{
	}

	private void ResetCakes()
	{
		for (int i = 0; i < cakes.Count; i++)
		{
			if (cakes[i] != null)
			{
				cakes[i].Reset();
			}
		}
	}

	private bool FindCakeRaceInfo(int trackIndex)
	{
		switch (base.gameManager.CurrentEpisodeType)
		{
			case GameManager.EpisodeType.Normal:
				{
					int currentEpisodeIndex = base.gameManager.CurrentEpisodeIndex;
					int currentLevel = base.gameManager.CurrentLevel;
					int trackCount = base.gameData.m_cakeRaceData.GetTrackCount(currentEpisodeIndex, currentLevel);
					if (trackIndex >= trackCount)
					{
						trackIndex = 0;
					}
					else if (trackIndex < 0)
					{
						trackIndex = trackCount - 1;
					}
					if (!base.gameData.m_cakeRaceData.GetInfo(currentEpisodeIndex, currentLevel, trackIndex, out CakeRaceMode.cakeRaceInfo))
					{
						return false;
					}
					break;
				}
			case GameManager.EpisodeType.Sandbox:
			case GameManager.EpisodeType.Race:
				{
					string currentLevelIdentifier = base.gameManager.CurrentLevelIdentifier;
					int trackCount2 = base.gameData.m_cakeRaceData.GetTrackCount(currentLevelIdentifier);
					UnityEngine.Debug.LogWarning("[CakeRaceMode] track index " + trackIndex.ToString() + ", track count " + trackCount2.ToString());
					if (trackIndex >= trackCount2)
					{
						trackIndex = 0;
					}
					else if (trackIndex < 0)
					{
						trackIndex = trackCount2 - 1;
					}
					if (!base.gameData.m_cakeRaceData.GetInfo(currentLevelIdentifier, trackIndex, out CakeRaceMode.cakeRaceInfo))
					{
						return false;
					}
					break;
				}
			default:
				return false;
		}
		CakeRaceMode.currentRaceTrackIndex = trackIndex;
		return true;
	}

	private void SetNextTrack()
	{
		FindCakeRaceInfo(CakeRaceMode.currentRaceTrackIndex + 1);
	}

	private void SetPreviousTrack()
	{
		FindCakeRaceInfo(CakeRaceMode.currentRaceTrackIndex - 1);
	}

	private List<CameraPreview.CameraControlPoint> CreatePreview()
	{
		List<CameraPreview.CameraControlPoint> list = new List<CameraPreview.CameraControlPoint>();
		for (int i = cakes.Count - 1; i >= 0; i--)
		{
			list.Add(new CameraPreview.CameraControlPoint
			{
				easing = CameraPreview.EasingAnimation.EasingInOut,
				position = cakes[i].transform.position,
				zoom = ((i >= CakeRaceMode.cakeRaceInfo.Value.CakeZoomLevels.Length) ? 6f : CakeRaceMode.cakeRaceInfo.Value.CakeZoomLevels[i])
			});
		}
		CameraPreview.CameraControlPoint cameraControlPoint = new CameraPreview.CameraControlPoint();
		cameraControlPoint.easing = CameraPreview.EasingAnimation.EasingInOut;
		cameraControlPoint.position = CakeRaceMode.cakeRaceInfo.Value.Start.Position;
		int a;
		int num;
		CakeRaceMode.cakeRaceInfo.Value.Start.GetGridSize(out a, out num);
		cameraControlPoint.zoom = (float)Mathf.Max(a, num) * 1f;
		cameraControlPoint.position += Vector2.up * (float)num * 0.45f;
		list.Add(cameraControlPoint);
		return list;
	}

	private void OnCakeCollected(Cake cake)
	{
		if (CakeCollected != null)
		{
			CakeCollected(0);
		}
		if (cake.CollectedByOtherPlayer)
		{
			return;
		}
		CollectedCakes++;
		if (CollectedCakes >= cakes.Count)
		{
			EndRace(cake.CakeIndex, true);
		}
		else
		{
			int collectTime = RaceTimeLeftInHundrethOfSeconds();
			CakeRaceMode.CurrentReplay.SetCollectedCake(cake.CakeIndex, collectTime);
			AddScore(CakeRaceReplay.CalculateCakeScore(false, collectTime, Singleton<PlayerProgress>.Instance.Level, HasKingsFavoritePart()));
		}
	}

	public int RaceTimeLeftInHundrethOfSeconds()
	{
		return Mathf.FloorToInt(RaceTimeLeft * 100f);
	}

	private void OnTimeOut()
	{
	}

	public override int GetPartCount(BasePart.PartType type)
	{
		if (parts == null)
		{
			InitParts();
		}
		for (int i = 0; i < parts.Count; i++)
		{
			if (parts[i].type == type)
			{
				return parts[i].count;
			}
		}
		return 0;
	}

	private List<Cake> cakes;

	private int retries;

	private int gainedXP;

	private bool openTutorial;

	private bool openMechanicInfo;

	private bool timeRunning;

	private bool showBombParticles;

	private List<LevelManager.PartCount> parts;

	public Action<int> ScoreUpdated;

	public Action<int> CakeCollected;

	public Action<int> TrackChanged;

	private const string MECHANIC_PROMOTION_COUNT = "Mechanic_Promotion_Count";

	private const string MECHANIC_PROMOTION_TIME = "Last_Mechanic_Promotion_Time_Binary";

	private const string TUTORIAL_PROMOTION_COUNT = "Tutorial_Promotion_Count";

	private int m_raceStartWeek;

	private static int currentRaceTrackIndex;

	private static CakeRaceInfo? cakeRaceInfo;
}
