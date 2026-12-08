using System;
using System.Collections.Generic;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Modding;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.Levels
{
	public class BaseGameMode : GameMode
	{
		private string TutorialPromotionCount
		{
			get
			{
				return string.Format("{0}_{1}", "Tutorial_Promotion_Count", Singleton<GameManager>.Instance.CurrentSceneName);
			}
		}

		private string MechanicPromotionCount
		{
			get
			{
				return string.Format("{0} {1}", "Mechanic_Promotion_Count", Singleton<GameManager>.Instance.CurrentSceneName);
			}
		}

		public override void OnDataLoadedStart()
		{
			PartListing.Create().Close();
			int lastGiftTime = GameProgress.GetInt("branded_reward_gift_time", 0, GameProgress.Location.Local, null);
			const int defaultGiftCooldownSeconds = 86400;
			int giftCooldownSeconds = defaultGiftCooldownSeconds;
			if (Singleton<GameConfigurationManager>.IsInstantiated() && Singleton<GameConfigurationManager>.Instance.HasValue("branded_reward_cooldown", "time"))
			{
				giftCooldownSeconds = Singleton<GameConfigurationManager>.Instance.GetValue<int>("branded_reward_cooldown", "time");
			}
			if (lastGiftTime > 0 && Singleton<TimeManager>.Instance.CurrentEpochTime - lastGiftTime > giftCooldownSeconds)
			{
				GameProgress.DeleteKey("branded_reward_gift_time", GameProgress.Location.Local);
				GameProgress.DeleteKey("branded_reward_gifts_today", GameProgress.Location.Local);
			}
		}

		public override void InitGameMode()
		{
			CurrentConstructionGridRows = levelManager.ConstructionGridRows;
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
			Vector3 position = (!levelStart) ? Vector3.zero : levelStart.transform.position;
			levelManager.CreateGrid(gridWidth, newGridHeight, newGridXMin, newGridXMax, position);
			if (levelManager.ConstructionUI)
			{
				if (GameProgress.HasKey(SchematicButton.LastLoadedSlotKey, GameProgress.Location.Local, null))
				{
					CurrentContraptionIndex = GameProgress.GetInt(SchematicButton.LastLoadedSlotKey, 0, GameProgress.Location.Local, null);
				}
				BuildContraption(WPFPrefs.LoadContraptionDataset(GetCurrentContraptionName()));
			}
			foreach (ConstructionUI.PartDesc partDesc in levelManager.ConstructionUI.PartDescriptors)
			{
				EventManager.Send(new PartCountChanged(partDesc.part.Id, partDesc.CurrentCount));
			}
			GameObject collectibleStash = new GameObject("CollectibleStash");
			collectibleStash.transform.parent = levelManager.transform;
			FindChallenges();
			levelManager.CollectedDessertsCount = 0;
			PlaceDesserts(false);
			InitializeChallenges();
		}

		public override void OnDataLoadedDone()
		{
			levelManager.AutoBuildUnlocked = (levelManager.OneStarContraption != null);
		}

		private void FindChallenges()
		{
			levelManager.Challenges = Challenge.Challenges;
		}

		private void InitializeChallenges()
		{
			for (int i = 0; i < levelManager.Challenges.Count; i++)
			{
				Challenge challenge = levelManager.Challenges[i];
				if (challenge.TimeLimit() > 0f)
				{
					levelManager.TimeLimits.Add(challenge.TimeLimit());
					if (levelManager.TimeLimit == 0f || challenge.TimeLimit() > levelManager.TimeLimit)
					{
						levelManager.TimeLimit = challenge.TimeLimit();
						levelManager.OriginalTimeLimit = levelManager.TimeLimit;
					}
				}
			}
		}

		private void PlaceDesserts(bool forceFillAllPlaces = false)
		{
			if (!GameProgress.GetBool("ChiefPigExploded", false, GameProgress.Location.Local, null) && !forceFillAllPlaces)
			{
				return;
			}
			GameObject dessertPlacesRoot = GameObject.Find("DessertPlaces");
			if (dessertPlacesRoot == null)
			{
				return;
			}
			if (forceFillAllPlaces || !levelManager.LoadDessertsPlacement(dessertPlacesRoot))
			{
				levelManager.UsedDessertPlaces.Clear();
				int max = gameData.m_desserts.Count - 1;
				DessertPlace[] dessertPlaces = UnityEngine.Object.FindObjectsByType<DessertPlace>();
				if (dessertPlaces.Length > 0)
				{
					var random = new GameplayRandom(UnityEngine.Random.Range(0, int.MaxValue));
					int shuffleIndex = dessertPlaces.Length - 1;
					while (--shuffleIndex >= 1)
					{
						int swapIndex = random.Range(0, shuffleIndex + 1);
						DessertPlace dessertPlace = dessertPlaces[shuffleIndex];
						dessertPlaces[shuffleIndex] = dessertPlaces[swapIndex];
						dessertPlaces[swapIndex] = dessertPlace;
					}
					int levelDessertsCount = levelManager.LevelDessertsCount;
					int dessertCountToPlace = (levelDessertsCount <= dessertPlaces.Length && !forceFillAllPlaces) ? levelDessertsCount : dessertPlaces.Length;
					int rareDessertIndex = -1;
					const int dessertRollExclusiveLimit = 100;
					const int rareDessertWinningRoll = 50;
					if (random.Range(0, dessertRollExclusiveLimit) == rareDessertWinningRoll)
					{
						rareDessertIndex = random.Range(0, dessertCountToPlace);
					}
					for (int i = 0; i < dessertCountToPlace; i++)
					{
						Transform placeTransform = dessertPlaces[i].transform;
						GameObject dessertPrefab = gameData.m_desserts[random.Range(0, max)];
						if (rareDessertIndex == i)
						{
							dessertPrefab = gameData.m_desserts[gameData.m_desserts.Count - 1];
						}
						else
						{
							dessertPrefab = gameData.m_desserts[random.Range(0, max)];
						}
						GameObject dessertInstance = UnityEngine.Object.Instantiate(dessertPrefab, placeTransform.position, placeTransform.rotation);
						dessertInstance.name = dessertPrefab.name;
						dessertInstance.GetComponent<Dessert>().place = placeTransform.GetComponent<DessertPlace>();
						levelManager.UsedDessertPlaces.Add(placeTransform.name, dessertInstance.GetComponent<Dessert>().saveId);
					}
					if (levelManager.UsedDessertPlaces.Count > 0)
					{
						int placementIndex = 0;
						string[] placementEntries = new string[levelManager.UsedDessertPlaces.Count];
						foreach (KeyValuePair<string, string> placement in levelManager.UsedDessertPlaces)
						{
							placementEntries[placementIndex] = placement.Key + ":" + placement.Value;
							placementIndex++;
						}
						string placementText = string.Join(";", placementEntries);
						string placementKey = Singleton<GameManager>.Instance.CurrentSceneName + "_dessert_placement";
						GameProgress.SetString(placementKey, placementText, GameProgress.Location.Local);
					}
				}
			}
		}

		public override void Update()
		{
			const float queuedBlueprintCameraTolerance = 0.1f;
			if (openTutorial && levelManager.gameState == LevelManager.GameState.Building)
			{
				openTutorial = false;
				EventManager.Send(new UIEvent(UIEvent.Type.OpenTutorial));
			}
			if (openMechanicGift && levelManager.gameState == LevelManager.GameState.Building)
			{
				openMechanicGift = false;
				levelManager.SetGameState(LevelManager.GameState.MechanicGiftScreen);
			}
			if (useBlueprint)
			{
				if (levelManager.gameState == LevelManager.GameState.Building && WPFMonoBehaviour.ingameCamera.IsShowingBuildGrid(queuedBlueprintCameraTolerance))
				{
					useBlueprint = false;
					EventManager.Send(new UIEvent(UIEvent.Type.Blueprint));
				}
			}
			else if (useSuperBlueprint && levelManager.gameState == LevelManager.GameState.Building && WPFMonoBehaviour.ingameCamera.IsShowingBuildGrid(queuedBlueprintCameraTolerance))
			{
				useSuperBlueprint = false;
				EventManager.Send(new UIEvent(UIEvent.Type.SuperBlueprint));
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
						StopRunningContraption();
						retries++;
						const int tutorialOfferRetry = 3;
						if (retries == tutorialOfferRetry && !levelManager.IsSandbox && !tutorialBookOpened)
						{
							const int tutorialOfferLimit = 3;
							int tutorialPromotionCount = GameProgress.GetInt("Tutorial_Promotion_Count", 0, GameProgress.Location.Local, null);
							if (tutorialPromotionCount < tutorialOfferLimit && !GameProgress.IsLevelCompleted(Singleton<GameManager>.Instance.CurrentSceneName) && GameProgress.GetInt(TutorialPromotionCount, 0, GameProgress.Location.Local, null) == 0)
							{
								openTutorial = true;
								tutorialPromotionCount++;
								GameProgress.SetInt("Tutorial_Promotion_Count", tutorialPromotionCount, GameProgress.Location.Local);
								GameProgress.SetInt(TutorialPromotionCount, 1, GameProgress.Location.Local);
							}
						}
						bool autoBuildAvailable = GameProgress.GetBool(Singleton<GameManager>.Instance.CurrentSceneName + "_autobuild_available", false, GameProgress.Location.Local, null);
						bool hasPermanentBlueprint = GameProgress.GetBool("PermanentBlueprint", false, GameProgress.Location.Local, null);
						const int mechanicGiftRetryInterval = 5;
						if (!levelManager.IsSandbox && retries % mechanicGiftRetryInterval == 0)
						{
							int giftsToday = GameProgress.GetInt("branded_reward_gifts_today", 0, GameProgress.Location.Local, null);
							const int defaultDailyMechanicGiftLimit = 2;
							int dailyGiftLimit = defaultDailyMechanicGiftLimit;
							if (Singleton<GameConfigurationManager>.IsInstantiated() && Singleton<GameConfigurationManager>.Instance.HasValue("branded_reward_gift_count", "count"))
							{
								dailyGiftLimit = Singleton<GameConfigurationManager>.Instance.GetValue<int>("branded_reward_gift_count", "count");
							}
							if (giftsToday < dailyGiftLimit)
							{
								if (!GameProgress.HasKey("branded_reward_gift_time", GameProgress.Location.Local, null))
								{
									GameProgress.SetInt("branded_reward_gift_time", Singleton<TimeManager>.Instance.CurrentEpochTime, GameProgress.Location.Local);
								}
								GameProgress.SetInt("branded_reward_gifts_today", giftsToday + 1, GameProgress.Location.Local);
								openMechanicGift = true;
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
					if (GameProgress.GetString("REPLAY_LEVEL", string.Empty, GameProgress.Location.Local, null) == SceneManager.GetActiveScene().name && LightManager.enabledLightPositions != null && LightManager.enabledLightPositions.Count > 0)
					{
						PointLightSource[] lightSources = UnityEngine.Object.FindObjectsByType<PointLightSource>();
						for (int i = 0; i < lightSources.Length; i++)
						{
							if (LightManager.enabledLightPositions.Contains(lightSources[i].transform.position))
							{
								lightSources[i].isEnabled = true;
							}
						}
						GameProgress.SetString("REPLAY_LEVEL", string.Empty, GameProgress.Location.Local);
					}
					break;
				case LevelManager.GameState.Preview:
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
						ContraptionProto.HasTurboCharge = false;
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
				case LevelManager.GameState.Completed:
					levelManager.InGameGUI.ShowCurrentMenu(false);
					ContraptionRunning.TurnOffAllPoweredParts();
					levelManager.PlayVictorySound();
					if (levelManager.EggRequired)
					{
						levelManager.InGameGUI.LevelCompleteMenu.SetGoal(gameData.m_eggTransportGoal);
					}
					else if (levelManager.PumpkinRequired)
					{
						levelManager.InGameGUI.LevelCompleteMenu.SetGoal(gameData.m_pumpkinTransportGoal);
					}
					else
					{
						levelManager.InGameGUI.LevelCompleteMenu.SetGoal(gameData.m_basicGoal);
					}
					levelManager.InGameGUI.LevelCompleteMenu.SetChallenges(levelManager.Challenges);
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
					levelManager.UnlockedParts = new List<ConstructionUI.PartDesc>(levelManager.ConstructionUI.UnlockedParts);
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
			switch (data.type)
			{
				case UIEvent.Type.Building:
					levelManager.ConstructionUI.transform.position = levelManager.StartingPosition;
					levelManager.ContraptionProto.transform.position = levelManager.StartingPosition;
					levelManager.ConstructionUI.CheckUnlockedParts();
					break;
				case UIEvent.Type.LevelSelection:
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
					break;
				case UIEvent.Type.NextLevel:
					break;
				case UIEvent.Type.Pause:
					break;
				case UIEvent.Type.Blueprint:
					if (GameProgress.GetBool("PermanentBlueprint", false, GameProgress.Location.Local, null))
					{
						if (levelManager.ThreeStarContraptions.Count == 1)
						{
							GameProgress.SetBool(Singleton<GameManager>.Instance.CurrentSceneName + "_autobuild_available", true, GameProgress.Location.Local);
						}
						levelManager.SetGameState(LevelManager.GameState.AutoBuilding);
					}
					break;
				case UIEvent.Type.ReplayLevel:
					break;
				case UIEvent.Type.ContinueFromPause:
					break;
				case UIEvent.Type.CloseMechanicInfo:
					levelManager.SetGameState(LevelManager.GameState.Building);
					break;
				case UIEvent.Type.CloseMechanicInfoAndUseMechanic:
					levelManager.SetGameState(LevelManager.GameState.Building);
					Singleton<GuiManager>.Instance.IsEnabled = false;
					levelManager.UseBlueprint = true;
					break;
				case UIEvent.Type.SuperBlueprint:
					const float superBlueprintCameraTolerance = 1f;
					if (levelManager.SuperBlueprintsAllowed && levelManager.ThreeStarContraptions.Count > 0 && levelManager.gameState == LevelManager.GameState.Building && WPFMonoBehaviour.ingameCamera.IsShowingBuildGrid(superBlueprintCameraTolerance))
					{
						bool autoBuildAvailable = GameProgress.GetBool(Singleton<GameManager>.Instance.CurrentSceneName + "_autobuild_available", false, GameProgress.Location.Local, null);
						int blueprintCount = GameProgress.BluePrintCount();
						if (blueprintCount == 0 && !autoBuildAvailable)
						{
							Singleton<GuiManager>.Instance.IsEnabled = true;
							levelManager.ShowPurchaseDialog(ShopProduct.BlueprintSingle);
						}
						else
						{
							if (!autoBuildAvailable && blueprintCount > 0)
							{
								GameProgress.SetBluePrintCount(--blueprintCount);
								GameProgress.SetBool(Singleton<GameManager>.Instance.CurrentSceneName + "_autobuild_available", true, GameProgress.Location.Local);
								autoBuildAvailable = true;
								GameProgress.Save();
								EventManager.Send(new InGameBuildMenu.AutoBuildEvent(blueprintCount, true));
							}
							GameObject superBuildSelection = levelManager.InGameGUI.BuildMenu.SuperBuildSelection;
							if (autoBuildAvailable && !superBuildSelection.gameObject.activeSelf)
							{
								GameObject autoBuildButton = levelManager.InGameGUI.BuildMenu.AutoBuildButton;
								autoBuildButton.SetActive(false);
								superBuildSelection.SetActive(true);
							}
							if (autoBuildAvailable)
							{
								EventManager.Send(new UIEvent(UIEvent.Type.RotateSuperBluePrints));
							}
						}
					}
					break;
				case UIEvent.Type.RotateSuperBluePrints:
					{
						int count = levelManager.ThreeStarContraptions.Count;
						string blueprintLabels = "ABCDEFGH";
						levelManager.CurrentSuperBlueprint++;
						if (levelManager.CurrentSuperBlueprint >= count)
						{
							levelManager.CurrentSuperBlueprint = 0;
						}
						GameObject rotatedSuperBuildSelection = levelManager.InGameGUI.BuildMenu.SuperBuildSelection;
						if (rotatedSuperBuildSelection != null)
						{
							Transform amountTextTransform = rotatedSuperBuildSelection.transform.Find("AmountText");
							Transform amountShadowTransform = rotatedSuperBuildSelection.transform.Find("AmountTextShadow");
							if (amountTextTransform.GetComponent<TextMeshPro>().text == string.Empty)
							{
								levelManager.CurrentSuperBlueprint = 0;
							}
							amountTextTransform.GetComponent<TextMeshPro>().text = blueprintLabels[levelManager.CurrentSuperBlueprint].ToString();
							amountShadowTransform.GetComponent<TextMeshPro>().text = blueprintLabels[levelManager.CurrentSuperBlueprint].ToString();
						}
						levelManager.SetGameState(LevelManager.GameState.SuperAutoBuilding);
						if (!levelManager.FirstTime)
						{
							levelManager.FastBuilding = true;
						}
						else
						{
							levelManager.FirstTime = false;
						}
						break;
					}
				case UIEvent.Type.CloseMechanicInfoAndUseSuperMechanic:
					levelManager.SetGameState(LevelManager.GameState.Building);
					if (levelManager.SuperBlueprintsAllowed && levelManager.ThreeStarContraptions.Count > 0)
					{
						Singleton<GuiManager>.Instance.IsEnabled = false;
						levelManager.UseSuperBlueprint = true;
					}
					else
					{
						Singleton<GuiManager>.Instance.IsEnabled = true;
					}
					break;
			}
			return false;
		}

		public override int GetPartCount(ResourceId partId)
		{
			List<LevelManager.PartCount> partTypeCounts = levelManager.PartTypeCounts;
			int totalCount = 0;
			foreach (LevelManager.PartCount partCount in partTypeCounts)
			{
				if (partCount.Id == partId)
				{
					totalCount += partCount.Count;
					break;
				}
			}
			if (levelManager.IsSandbox)
			{
				if (!levelManager.CollectPartBoxesSandbox)
				{
					totalCount += GameProgress.GetSandboxPartCount(partId);
				}
				totalCount += GameProgress.GetSandboxPartCount(Singleton<GameManager>.Instance.CurrentSceneName, partId);
			}
			return totalCount;
		}

		private int retries;

		private bool openTutorial;

		private bool openMechanicGift;

		private bool useBlueprint;

		private bool useSuperBlueprint;

		private const string MECHANIC_PROMOTION_COUNT = "Mechanic_Promotion_Count";

		private const string MECHANIC_PROMOTION_TIME = "Last_Mechanic_Promotion_Time_Binary";

		private const string TUTORIAL_PROMOTION_COUNT = "Tutorial_Promotion_Count";
	}
}
