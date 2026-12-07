using RiseAndSwine.CakeRace;
using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using RiseAndSwine.Audio;
using RiseAndSwine.Cameras;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Menus;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Ui;

namespace RiseAndSwine.CakeRace
{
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
				return string.Format("{0}_{1}", "Tutorial_Promotion_Count", gameManager.CurrentSceneName);
			}
		}

		private string MechanicPromotionCount
		{
			get
			{
				return string.Format("{0} {1}", "Mechanic_Promotion_Count", gameManager.CurrentSceneName);
			}
		}

		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			CakeRaceMode.OpponentReplay = null;
			CakeRaceMode.CurrentReplay = null;
			CakeRaceMode.CurrentRewardCrate = default;
			CakeRaceMode.currentRaceTrackIndex = 0;
			CakeRaceMode.cakeRaceInfo = null;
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
			Preview = CreatePreview();
			CurrentConstructionGridRows = CakeRaceMode.cakeRaceInfo.Value.Start.GridData;
			CameraLimits = CakeRaceMode.cakeRaceInfo.Value.CameraLimits;
			GridCellPrefab = CakeRaceMode.cakeRaceInfo.Value.GridCellPrefab;
			TutorialPage = CakeRaceMode.cakeRaceInfo.Value.TutorialBookPrefab;
			int gridWidth = 1;
			int newGridHeight = 1;
			for (int i = 0; i < CurrentConstructionGridRows.Count; i++)
			{
				if (CurrentConstructionGridRows[i] != 0)
				{
					int numberOfHighestBit = WPFMonoBehaviour.GetNumberOfHighestBit(CurrentConstructionGridRows[i]);
					if (numberOfHighestBit + 1 > gridWidth)
					{
						gridWidth = numberOfHighestBit + 1;
					}
					newGridHeight = i + 1;
				}
			}
			int newGridXMin = -(gridWidth - 1) / 2;
			int newGridXMax = gridWidth / 2;
			levelManager.CreateGrid(gridWidth, newGridHeight, newGridXMin, newGridXMax, CakeRaceMode.cakeRaceInfo.Value.Start.Position);
			ContraptionProto.transform.position = CakeRaceMode.cakeRaceInfo.Value.Start.Position;
			InitParts();
			const float raceCameraHeightOffset = 15f;
			CameraOffset = new Vector3(0f, raceCameraHeightOffset, 0f);
			PreviewOffset = new Vector3(0f, raceCameraHeightOffset, 0f);
			ConstructionOffset = new Vector3(0f, 0f, 0f);
			timeRunning = false;
			if (levelManager.ConstructionUI)
			{
				if (GameProgress.HasKey(SchematicButton.LastLoadedSlotKey, GameProgress.Location.Local, null))
				{
					CurrentContraptionIndex = GameProgress.GetInt(SchematicButton.LastLoadedSlotKey, 0, GameProgress.Location.Local, null);
				}
				BuildContraption(WPFPrefs.LoadContraptionDataset(GetCurrentContraptionName()));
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
			const float bombScoreMultiplier = 0.1f;
			ExplodeMultiplier = bombScoreMultiplier;
		}

		private void InitParts()
		{
			if (parts != null)
			{
				return;
			}
			parts = new List<LevelManager.PartCount>(CakeRaceMode.cakeRaceInfo.Value.CustomParts);
			BasePart currentFavorite = Singleton<CakeRaceKingsFavorite>.Instance.CurrentFavorite;
			bool hasTimeBomb = false;
			bool hasFavorite = false;
			foreach (LevelManager.PartCount partCount in parts)
			{
				if (partCount.PartType == BasePart.PartType.TimeBomb)
				{
					hasTimeBomb = true;
					partCount.Count = 1;
				}
				if (!hasFavorite && currentFavorite != null && partCount.PartType == currentFavorite.m_partType)
				{
					hasFavorite = true;
				}
			}
			if (!hasTimeBomb)
			{
				LevelManager.PartCount timeBombPart = new LevelManager.PartCount();
				timeBombPart.PartType = BasePart.PartType.TimeBomb;
				timeBombPart.Count = 1;
				parts.Add(timeBombPart);
			}
			if (!hasFavorite && currentFavorite != null)
			{
				LevelManager.PartCount favoritePart = new LevelManager.PartCount();
				favoritePart.PartType = currentFavorite.m_partType;
				favoritePart.Count = 1;
				parts.Add(favoritePart);
			}
		}

		public override void OnDataLoadedDone()
		{
			PartBox[] partBoxes = UnityEngine.Object.FindObjectsByType<PartBox>();
			if (partBoxes != null && partBoxes.Length > 0)
			{
				for (int i = 0; i < partBoxes.Length; i++)
				{
					partBoxes[i].gameObject.SetActive(false);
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
			levelManager.IsSandbox = false;
			levelManager.IsRaceLevel = false;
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
					const float timerStartDistanceFromSpawn = 1f;
					timeRunning = ((ContraptionRunning.FindPig().transform.position - levelManager.PigStartPosition).magnitude >= timerStartDistanceFromSpawn);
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
			LevelManager.GameState previousState = currentState;
			switch (newState)
			{
				case LevelManager.GameState.Building:
					if (GameTime.IsPaused())
					{
						GameTime.Pause(false);
					}
					if (currentState == LevelManager.GameState.Running || currentState == LevelManager.GameState.PausedWhileRunning)
					{
						StopRunningContraption();
						retries++;
						const int tutorialOfferRetry = 3;
						if (retries == tutorialOfferRetry && !levelManager.IsSandbox && !tutorialBookOpened)
						{
							const int tutorialOfferLimit = 3;
							int tutorialPromotionCount = GameProgress.GetInt("Tutorial_Promotion_Count", 0, GameProgress.Location.Local, null);
							if (tutorialPromotionCount < tutorialOfferLimit && !GameProgress.IsLevelCompleted(gameManager.CurrentSceneName) && GameProgress.GetInt(TutorialPromotionCount, 0, GameProgress.Location.Local, null) == 0)
							{
								openTutorial = true;
								tutorialPromotionCount++;
								GameProgress.SetInt("Tutorial_Promotion_Count", tutorialPromotionCount, GameProgress.Location.Local);
								GameProgress.SetInt(TutorialPromotionCount, 1, GameProgress.Location.Local);
							}
						}
						bool autoBuildAvailable = GameProgress.GetBool(gameManager.CurrentSceneName + "_autobuild_available", false, GameProgress.Location.Local, null);
						bool permanentBlueprint = GameProgress.GetBool("PermanentBlueprint", false, GameProgress.Location.Local, null);
						// Cake races never showed the branded mechanic gift, so their
						// retries must not spend one of the two daily gifts either. The
						// original gate was the missing ad texture, which kept this branch
						// dead until the ad code was removed.
						const int mechanicOfferRetry = 5;
						if (!levelManager.IsSandbox && retries == mechanicOfferRetry && ((!permanentBlueprint && !levelManager.SuperBlueprintsAllowed) || (!autoBuildAvailable && levelManager.SuperBlueprintsAllowed)))
						{
							int mechanicPromotionCount = GameProgress.GetInt("Mechanic_Promotion_Count", 0, GameProgress.Location.Local, null);
							long lastPromotionTicks = Convert.ToInt64(GameProgress.GetString("Last_Mechanic_Promotion_Time_Binary", "0", GameProgress.Location.Local, null));
							DateTime lastPromotionTime = DateTime.Now;
							if (lastPromotionTicks != 0L)
							{
								lastPromotionTime = DateTime.FromBinary(lastPromotionTicks);
							}
							else
							{
								GameProgress.SetString("Last_Mechanic_Promotion_Time_Binary", lastPromotionTime.ToBinary().ToString(), GameProgress.Location.Local);
							}
							const double mechanicOfferCooldownMinutes = 1440.0;
							const int mechanicOffersBeforeCooldown = 3;
							if ((DateTime.Now.Subtract(lastPromotionTime).TotalMinutes > mechanicOfferCooldownMinutes || mechanicPromotionCount < mechanicOffersBeforeCooldown) && !GameProgress.IsLevelCompleted(gameManager.CurrentSceneName) && GameProgress.GetInt(MechanicPromotionCount, 0, GameProgress.Location.Local, null) == 0)
							{
								if (mechanicPromotionCount < 1)
								{
									GameProgress.AddBluePrints(1);
								}
								openMechanicInfo = true;
								mechanicPromotionCount++;
								GameProgress.SetInt("Mechanic_Promotion_Count", mechanicPromotionCount, GameProgress.Location.Local);
								GameProgress.SetInt(MechanicPromotionCount, 1, GameProgress.Location.Local);
								GameProgress.SetString("Last_Mechanic_Promotion_Time_Binary", DateTime.Now.ToBinary().ToString(), GameProgress.Location.Local);
							}
						}
					}
					if (levelManager.ToolboxOpenUponShopActivation)
					{
						levelManager.InGameGUI.BuildMenu.ToolboxButton.OnPressed();
					}
					levelManager.SetupDynamicObjects();
					ContraptionProto.SetVisible(true);
					if (levelManager.ConstructionUI)
					{
						levelManager.ConstructionUI.SetEnabled(true, true);
					}
					ResetCakes();
					if (GameProgress.GetString("REPLAY_LEVEL", string.Empty, GameProgress.Location.Local, null) == SceneManager.GetActiveScene().name && LightManager.enabledLightPositions != null && LightManager.enabledLightPositions.Count > 0)
					{
						PointLightSource[] pointLights = UnityEngine.Object.FindObjectsByType<PointLightSource>();
						for (int i = 0; i < pointLights.Length; i++)
						{
							if (LightManager.enabledLightPositions.Contains(pointLights[i].transform.position))
							{
								pointLights[i].isEnabled = true;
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
					levelManager.PreviewSpeed = 1f;
					levelManager.PreviewTime = 0f;
					ContraptionProto.SetVisible(false);
					if (levelManager.ConstructionUI)
					{
						levelManager.ConstructionUI.SetEnabled(false, true);
					}
					break;
				case LevelManager.GameState.PreviewMoving:
					levelManager.PreviewTime = 0f;
					ContraptionProto.SetVisible(false);
					if (levelManager.ConstructionUI)
					{
						levelManager.ConstructionUI.SetEnabled(false, true);
					}
					levelManager.SetupDynamicObjects();
					break;
				case LevelManager.GameState.PreviewWhileBuilding:
					if (levelManager.EggRequired)
					{
						levelManager.InGameGUI.PreviewMenu.SetGoal(gameData.m_eggTransportGoal);
					}
					else if (levelManager.PumpkinRequired)
					{
						levelManager.InGameGUI.PreviewMenu.SetGoal(gameData.m_pumpkinTransportGoal);
					}
					else
					{
						levelManager.InGameGUI.PreviewMenu.SetGoal(gameData.m_basicGoal);
					}
					levelManager.InGameGUI.PreviewMenu.SetChallenges(levelManager.Challenges);
					if (levelManager.ConstructionUI)
					{
						levelManager.ConstructionUI.SetEnabled(false, true);
					}
					levelManager.PreviewCenter = ContraptionProto.transform.position;
					levelManager.PreviewDragging = false;
					break;
				case LevelManager.GameState.PreviewWhileRunning:
					levelManager.PreviewCenter = ContraptionRunning.transform.position;
					GameTime.Pause(true);
					levelManager.PreviewDragging = false;
					break;
				case LevelManager.GameState.Running:
					if (GameTime.IsPaused())
					{
						GameTime.Pause(false);
					}
					levelManager.TimeElapsed = 0f;
					levelManager.PartsInGoal.Clear();
					levelManager.TimeStarted = false;
					levelManager.PigStartPosition = ContraptionProto.FindPig().transform.position;
					if (levelManager.ConstructionUI)
					{
						levelManager.ConstructionUI.SetEnabled(false, false);
					}
					ContraptionRunning = ContraptionProto.Clone();
					ContraptionProto.SetVisible(false);
					if (ContraptionProto.HasRegularGlue)
					{
						if (!ContraptionProto.HasGluedParts)
						{
							GameProgress.AddSuperGlue(1);
						}
						ContraptionProto.RemoveSuperGlue();
					}
					if (ContraptionProto.HasSuperMagnet)
					{
						ContraptionProto.HasSuperMagnet = false;
					}
					if (ContraptionProto.HasNightVision)
					{
						levelManager.LightManager.ToggleNightVision();
						ContraptionProto.HasNightVision = false;
					}
					ContraptionRunning.StartContraption();
					if (ContraptionProto.HasTurboCharge)
					{
						if (ContraptionRunning.PowerConsumption == 0f)
						{
							ContraptionRunning.HasTurboCharge = false;
							GameProgress.AddTurboCharge(1);
						}
						ContraptionProto.HasTurboCharge = false;
					}
					if (previousState == LevelManager.GameState.Building)
					{
						StartRace();
					}
					try {
						ContraptionRunning.SaveContraption(GetCurrentContraptionName());
					} catch (Exception ex) {
						Debug.LogWarning("Unable to save the contraption: " + ex.Message);
					}
					break;
				case LevelManager.GameState.Continue:
					if (GameTime.IsPaused())
					{
						GameTime.Pause(false);
					}
					if (previousState == LevelManager.GameState.Building || previousState == LevelManager.GameState.PausedWhileBuilding)
					{
						newState = LevelManager.GameState.Building;
					}
					else if (previousState == LevelManager.GameState.CustomizingPart)
					{
						newState = LevelManager.GameState.CustomizingPart;
					}
					else if (!levelManager.HasCompleted && previousState == LevelManager.GameState.LootCrateOpening)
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
					levelManager.StartAutoBuild(levelManager.OneStarContraption);
					break;
				case LevelManager.GameState.ShowingUnlockedParts:
					GameTime.Pause(false);
					levelManager.UnlockedPartIndex = -1;
					levelManager.PartShowTimer = 0f;
					break;
				case LevelManager.GameState.SuperAutoBuilding:
					levelManager.StartAutoBuild(levelManager.ThreeStarContraptions[levelManager.CurrentSuperBlueprint]);
					break;
			}
			currentState = newState;
			return currentState;
		}

		protected override bool HandleUIEvent(UIEvent data)
		{
			UIEvent.Type eventType = data.type;
			if (eventType == UIEvent.Type.ReplayLevel)
			{
				StopRunningContraption();
				levelManager.SetGameState(LevelManager.GameState.Building);
				return true;
			}
			if (eventType != UIEvent.Type.NextLevel && eventType != UIEvent.Type.LevelSelection)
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
			raceStartWeek = CakeRaceMenu.LocalCakeRaceWeek();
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
			foreach (BasePart part in ContraptionRunning.Parts)
			{
				if (part != null && part.m_partType == currentFavorite.m_partType && part.customPartIndex == currentFavorite.customPartIndex)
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
				int totalWins = GameProgress.GetInt("cake_race_total_wins", 0, GameProgress.Location.Local, null);
				if (!CakeRaceMode.IsPreviewMode && LocalPlayerIsWinner)
				{
					RewardCrate(totalWins);
					CakeRaceMenu.WinCount++;
				}
				else
				{
					CakeRaceMode.CurrentRewardCrate = LootCrateType.None;
				}
				int trackIndex = CakeRaceMenu.GetTrackIndex(CakeRaceMode.cakeRaceInfo.Value.UniqueIdentifier, false);
				const int personalBestTrackSlots = 7;
				if (IsPersonalBest(trackIndex, CurrentScore) && trackIndex >= 0 && trackIndex < personalBestTrackSlots)
				{
					string replayString = CakeRaceMode.CurrentReplay.TrimmedString();
					SavePersonalBest(trackIndex, replayString);
				}
				CoroutineRunner.Instance.StartCoroutine(EndingSequence(waitToExplode));
				int totalLosses = GameProgress.GetInt("cake_race_total_losses", 0, GameProgress.Location.Local, null);
				string currentSeasonID = CakeRaceMode.GetCurrentSeasonID();
				string seasonWinsKey = string.Format("Season_{0}_wins", currentSeasonID);
				string seasonLossesKey = string.Format("Season_{0}_losses", currentSeasonID);
				int seasonWins = GameProgress.GetInt(seasonWinsKey, 0, GameProgress.Location.Local, null);
				int seasonLosses = GameProgress.GetInt(seasonLossesKey, 0, GameProgress.Location.Local, null);
				if (LocalPlayerIsWinner)
				{
					GameProgress.SetInt("cake_race_total_wins", ++totalWins, GameProgress.Location.Local);
					GameProgress.SetInt(seasonWinsKey, ++seasonWins, GameProgress.Location.Local);
					CakeRaceMenu.RecordLocalWin((raceStartWeek > 0) ? raceStartWeek : CakeRaceMenu.LocalCakeRaceWeek());
				}
				else
				{
					GameProgress.SetInt("cake_race_total_losses", ++totalLosses, GameProgress.Location.Local);
					GameProgress.SetInt(seasonLossesKey, ++seasonLosses, GameProgress.Location.Local);
				}
			}
		}

		private bool IsPersonalBest(int trackIndex, int score)
		{
			string key = string.Format("cake_race_track_{0}_pb_replay", trackIndex);
			int bestScore = 0;
			if (GameProgress.HasKey(key, GameProgress.Location.Local, null))
			{
				CakeRaceReplay replay = new CakeRaceReplay(GameProgress.GetString(key, string.Empty, GameProgress.Location.Local, null));
				bestScore = CakeRaceReplay.TotalScore(replay);
			}
			return bestScore < score;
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
			const int personalBestTrackSlots = 7;
			for (int i = 0; i < personalBestTrackSlots; i++)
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
			const float buttonListExitDistance = 4f;
			const float buttonListExitSeconds = 1.5f;
			CoroutineRunner.Instance.StartCoroutine(CoroutineRunner.MoveObject(buttonList.transform, buttonList.transform.position + Vector3.down * buttonListExitDistance, buttonListExitSeconds, false));
			Pig pig = levelManager.ContraptionRunning.FindPig() as Pig;
			pig.SetExpression(Pig.Expressions.Fear);
			levelManager.InGameGUI.CakeRaceHUD.SetTimeBombMode(CakeRaceHUD.TimerMode.TimesUp, true, false);
			if (waitToExplode)
			{
				Singleton<AudioManager>.Instance.Spawn2dOneShotEffect(gameData.commonAudioCollection.timeBombAlarm[0]);
			}
			levelManager.SetGameState(LevelManager.GameState.CakeRaceExploding);
			if (waitToExplode)
			{
				const float bombAlarmSeconds = 3f;
				yield return new WaitForSeconds(bombAlarmSeconds);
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
			BasePart timeBombPart = ContraptionRunning.FindPart(BasePart.PartType.TimeBomb);
			bool cameraLeftOfBomb = WPFMonoBehaviour.mainCamera.transform.position.x < timeBombPart.transform.position.x;
			const float bombParticleHudSideOffset = 19f;
			const float bombParticleHudDepth = 5f;
			const float bombParticleTiltDegrees = 45f;
			Vector3 particleOffset = (!cameraLeftOfBomb) ? new Vector3(-bombParticleHudSideOffset, 0f, bombParticleHudDepth) : new Vector3(bombParticleHudSideOffset, 0f, bombParticleHudDepth);
			Vector3 particleRotation = (!cameraLeftOfBomb) ? new Vector3(0f, 0f, -bombParticleTiltDegrees) : new Vector3(0f, 0f, bombParticleTiltDegrees);
			GameObject particles = UnityEngine.Object.Instantiate(gameData.m_cakeRaceBombParticles);
			particles.transform.position = WPFMonoBehaviour.hudCamera.transform.position + particleOffset;
			particles.transform.rotation = Quaternion.Euler(particleRotation);
		}

		private void RewardCrate(int rewardIndex)
		{
			LootCrateType lootCrateType = LootCrateType.Cardboard;
			if (Singleton<GameConfigurationManager>.Instance.HasValue("cake_race", "loot_crates"))
			{
				string[] crateChoices = Singleton<GameConfigurationManager>.Instance.GetValue<string>("cake_race", "loot_crates").Split(new char[]
				{
					','
				});
				int crateIndex = rewardIndex % crateChoices.Length;
				int crateTypeValue;
				if (crateChoices != null && crateChoices.Length > 0 && crateIndex >= 0 && int.TryParse(crateChoices[crateIndex], out crateTypeValue))
				{
					lootCrateType = (LootCrateType)crateTypeValue;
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
					Cake cake = gameObject.GetComponent<Cake>();
					UnityEngine.Debug.LogWarning("Add cake collected listener " + i.ToString());
					cake.OnCakeCollected += OnCakeCollected;
					cakes.Add(cake);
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
			switch (gameManager.CurrentEpisodeType)
			{
				case GameManager.EpisodeType.Normal:
					{
						int currentEpisodeIndex = gameManager.CurrentEpisodeIndex;
						int currentLevel = gameManager.CurrentLevel;
						int trackCount = gameData.m_cakeRaceData.GetTrackCount(currentEpisodeIndex, currentLevel);
						if (trackIndex >= trackCount)
						{
							trackIndex = 0;
						}
						else if (trackIndex < 0)
						{
							trackIndex = trackCount - 1;
						}
						if (!gameData.m_cakeRaceData.GetInfo(currentEpisodeIndex, currentLevel, trackIndex, out CakeRaceMode.cakeRaceInfo))
						{
							return false;
						}
						break;
					}
				case GameManager.EpisodeType.Sandbox:
				case GameManager.EpisodeType.Race:
					{
						string currentLevelIdentifier = gameManager.CurrentLevelIdentifier;
						int specialTrackCount = gameData.m_cakeRaceData.GetTrackCount(currentLevelIdentifier);
						UnityEngine.Debug.LogWarning("[CakeRaceMode] track index " + trackIndex.ToString() + ", track count " + specialTrackCount.ToString());
						if (trackIndex >= specialTrackCount)
						{
							trackIndex = 0;
						}
						else if (trackIndex < 0)
						{
							trackIndex = specialTrackCount - 1;
						}
						if (!gameData.m_cakeRaceData.GetInfo(currentLevelIdentifier, trackIndex, out CakeRaceMode.cakeRaceInfo))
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

		private List<CameraPreview.CameraControlPoint> CreatePreview()
		{
			const float defaultCakePreviewZoom = 6f;
			List<CameraPreview.CameraControlPoint> previewPoints = new List<CameraPreview.CameraControlPoint>();
			for (int i = cakes.Count - 1; i >= 0; i--)
			{
				previewPoints.Add(new CameraPreview.CameraControlPoint
				{
					easing = CameraPreview.EasingAnimation.EasingInOut,
					position = cakes[i].transform.position,
					zoom = ((i >= CakeRaceMode.cakeRaceInfo.Value.CakeZoomLevels.Length) ? defaultCakePreviewZoom : CakeRaceMode.cakeRaceInfo.Value.CakeZoomLevels[i])
				});
			}
			CameraPreview.CameraControlPoint cameraControlPoint = new CameraPreview.CameraControlPoint();
			cameraControlPoint.easing = CameraPreview.EasingAnimation.EasingInOut;
			cameraControlPoint.position = CakeRaceMode.cakeRaceInfo.Value.Start.Position;
			int gridWidth;
			int gridHeight;
			CakeRaceMode.cakeRaceInfo.Value.Start.GetGridSize(out gridWidth, out gridHeight);
			cameraControlPoint.zoom = (float)Mathf.Max(gridWidth, gridHeight) * 1f;
			const float buildGridPreviewHeightFraction = 0.45f;
			cameraControlPoint.position += Vector2.up * (float)gridHeight * buildGridPreviewHeightFraction;
			previewPoints.Add(cameraControlPoint);
			return previewPoints;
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
			const float hundredthsPerSecond = 100f;
			return Mathf.FloorToInt(RaceTimeLeft * hundredthsPerSecond);
		}

		public override int GetPartCount(BasePart.PartType type)
		{
			if (parts == null)
			{
				InitParts();
			}
			for (int i = 0; i < parts.Count; i++)
			{
				if (parts[i].PartType == type)
				{
					return parts[i].Count;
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

		private int raceStartWeek;

		private static int currentRaceTrackIndex;

		private static CakeRaceInfo? cakeRaceInfo;
	}
}
