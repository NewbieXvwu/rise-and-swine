using System.Collections.Generic;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Cameras;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using UnityEngine;

namespace RiseAndSwine.Levels
{
	public abstract class GameMode
	{
		protected GameManager gameManager
		{
			get
			{
				return Singleton<GameManager>.Instance;
			}
		}

		protected GameData gameData
		{
			get
			{
				return WPFMonoBehaviour.gameData;
			}
		}

		public Contraption ContraptionProto { get; protected set; }

		public Contraption ContraptionRunning { get; protected set; }

		public int CurrentContraptionIndex { get; set; }

		public List<int> CurrentConstructionGridRows { get; protected set; }

		public List<CameraPreview.CameraControlPoint> Preview { get; protected set; }

		public Vector3 CameraOffset { get; protected set; }

		public Vector3 PreviewOffset { get; protected set; }

		public Vector3 ConstructionOffset { get; protected set; }

		public LevelManager.CameraLimits CameraLimits { get; protected set; }

		public GameObject GridCellPrefab { get; protected set; }

		public GameObject TutorialPage { get; protected set; }

		public void Initialize(LevelManager newLevelManager)
		{
			EventManager.Connect(new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
			EventManager.Connect(new EventManager.OnEvent<Pig.PigOutOfBounds>(OnPigOutOfBounds));
			levelManager = newLevelManager;
			levelStart = WPFMonoBehaviour.FindSceneObjectOfType<LevelStart>();
			Vector3 position = (!levelStart) ? Vector3.zero : levelStart.transform.position;
			if (gameData.m_contraptionPrefab)
			{
				Transform transform = UnityEngine.Object.Instantiate(gameData.m_contraptionPrefab, position, Quaternion.identity);
				ContraptionProto = transform.GetComponent<Contraption>();
			}
			if (gameData.m_hudPrefab)
			{
				Transform transform2 = UnityEngine.Object.Instantiate(gameData.m_hudPrefab, position, Quaternion.identity);
				transform2.parent = levelManager.transform;
			}
			if (!ContraptionProto)
			{
				ContraptionProto = WPFMonoBehaviour.FindSceneObjectOfType<Contraption>();
			}
		}

		public virtual void CleanUp()
		{
			EventManager.Disconnect(new EventManager.OnEvent<UIEvent>(ReceiveUIEvent));
			EventManager.Disconnect(new EventManager.OnEvent<Pig.PigOutOfBounds>(OnPigOutOfBounds));
		}

		private void ReceiveUIEvent(UIEvent data)
		{
			if (HandleUIEvent(data))
			{
				return;
			}
			switch (data.type)
			{
				case UIEvent.Type.Building:
					const float unusedAssetUnloadIntervalSeconds = 600f;
					if (resourceUnloadTimer > unusedAssetUnloadIntervalSeconds)
					{
						resourceUnloadTimer = 0f;
						Resources.UnloadUnusedAssets();
					}
					if (levelManager.IsSandbox && levelManager.ConstructionUI.UnlockedParts.Count > 0)
					{
						StopRunningContraption();
						levelManager.SetGameState(LevelManager.GameState.ShowingUnlockedParts);
					}
					else
					{
						levelManager.SetGameState(LevelManager.GameState.Building);
					}
					break;
				case UIEvent.Type.Play:
					if (!levelManager.ConstructionUI.IsDragging())
					{
						LevelManager.GameState gameState = (levelManager.gameState != LevelManager.GameState.Building) ? LevelManager.GameState.Continue : LevelManager.GameState.Running;
						if (levelManager.gameState == LevelManager.GameState.Building)
						{
							Singleton<AudioManager>.Instance.Play2dEffect(gameData.commonAudioCollection.buildContraption);
						}
						levelManager.SetGameState(gameState);
					}
					break;
				case UIEvent.Type.LevelSelection:
					levelManager.SetGameState(LevelManager.GameState.Undefined);
					if (Singleton<GameManager>.Instance.CurrentEpisode != string.Empty)
					{
						Singleton<GameManager>.Instance.LoadLevelSelection(Singleton<GameManager>.Instance.CurrentEpisode, true);
					}
					else
					{
						Singleton<GameManager>.Instance.LoadEpisodeSelection(true);
					}
					break;
				case UIEvent.Type.NextLevel:
					levelManager.SetGameState(LevelManager.GameState.Undefined);
					Singleton<GameManager>.Instance.LoadNextLevel();
					break;
				case UIEvent.Type.Preview:
					{
						LevelManager.GameState gameState2 = (levelManager.gameState != LevelManager.GameState.Running) ? LevelManager.GameState.PreviewWhileBuilding : LevelManager.GameState.PreviewWhileRunning;
						levelManager.SetGameState(gameState2);
						break;
					}
				case UIEvent.Type.Clear:
					levelManager.ConstructionUI.ClearContraption();
					break;
				case UIEvent.Type.Pause:
					{
						LevelManager.GameState gameState3 = (levelManager.gameState != LevelManager.GameState.Running) ? LevelManager.GameState.PausedWhileBuilding : LevelManager.GameState.PausedWhileRunning;
						levelManager.SetGameState(gameState3);
						break;
					}
				case UIEvent.Type.ReplayLevel:
					levelManager.SetGameState(LevelManager.GameState.Undefined);
					if (levelManager.IsDarkLevel)
					{
						LightManager.enabledLightPositions = new List<Vector3>();
						PointLightSource[] array = UnityEngine.Object.FindObjectsByType<PointLightSource>();
						for (int i = 0; i < array.Length; i++)
						{
							if (array[i].isEnabled)
							{
								LightManager.enabledLightPositions.Add(array[i].transform.position);
							}
						}
					}
					Singleton<GameManager>.Instance.ReloadCurrentLevel(true);
					break;
				case UIEvent.Type.ActivateRockets:
					{
						Rocket[] componentsInChildren = ContraptionRunning.GetComponentsInChildren<Rocket>();
						foreach (Rocket rocket in componentsInChildren)
						{
							rocket.ProcessTouch();
						}
						break;
					}
				case UIEvent.Type.ActivateEngines:
					{
						Engine[] componentsInChildren2 = ContraptionRunning.GetComponentsInChildren<Engine>();
						if (componentsInChildren2.Length > 0)
						{
							componentsInChildren2[0].ProcessTouch();
						}
						else
						{
							ContraptionRunning.m_pig.ProcessTouch();
						}
						break;
					}
				case UIEvent.Type.BackFromPreview:
					{
						LevelManager.GameState gameState4 = (levelManager.gameState != LevelManager.GameState.PreviewWhileRunning) ? LevelManager.GameState.Building : LevelManager.GameState.Continue;
						levelManager.SetGameState(gameState4);
						break;
					}
				case UIEvent.Type.ContinueFromPause:
					{
						LevelManager.GameState gameState5 = (levelManager.gameState != LevelManager.GameState.PausedWhileRunning) ? LevelManager.GameState.Building : LevelManager.GameState.Continue;
						levelManager.SetGameState(gameState5);
						break;
					}
				case UIEvent.Type.ReplayFlight:
					StopRunningContraption();
					levelManager.SetGameState(LevelManager.GameState.Running);
					break;
				case UIEvent.Type.QuestModeBuild:
					levelManager.PlaceBuildArea();
					levelManager.SetGameState(LevelManager.GameState.Building);
					break;
				case UIEvent.Type.OpenTutorial:
					levelManager.StateBeforeTutorial = levelManager.gameState;
					levelManager.SetGameState(LevelManager.GameState.TutorialBook);
					Singleton<AudioManager>.Instance.Play2dEffect(gameData.commonAudioCollection.tutorialIn);
					GameProgress.IncreaseTutorialBookOpenCount();
					tutorialBookOpened = true;
					break;
				case UIEvent.Type.CloseTutorial:
					Singleton<AudioManager>.Instance.Play2dEffect(gameData.commonAudioCollection.tutorialOut);
					if (levelManager.HasCompleted)
					{
						levelManager.SetGameState(LevelManager.GameState.Completed);
						levelManager.InGameGUI.LevelCompleteMenu.ResumeAnimations();
					}
					else
					{
						levelManager.SetGameState(levelManager.StateBeforeTutorial);
					}
					break;
				case UIEvent.Type.EpisodeSelection:
					Singleton<GameManager>.Instance.LoadEpisodeSelection(true);
					break;
				case UIEvent.Type.ApplySuperGlue:
					if (levelManager.LevelAllowsSuperGlue)
					{
						int num = GameProgress.SuperGlueCount();
						if (num > 0 || ContraptionProto.HasRegularGlue)
						{
							num += ((!ContraptionProto.HasRegularGlue) ? -1 : 1);
							GameProgress.SetSuperGlueCount(num);
							GameProgress.Save();
							if (ContraptionProto.HasRegularGlue)
							{
								ContraptionProto.RemoveSuperGlue();
								if (ContraptionProto.HasPart(BasePart.PartType.Egg, BasePart.PartTier.Legendary))
								{
									ContraptionProto.ApplySuperGlue(Glue.Type.Alien);
								}
							}
							else
							{
								ContraptionProto.ApplySuperGlue(Glue.Type.Regular);
							}
							EventManager.Send(new InGameBuildMenu.ApplySuperGlueEvent(num, ContraptionProto.HasRegularGlue));
						}
						else
						{
							levelManager.ShowPurchaseDialog(ShopProduct.SuperGlueSingle);
						}
					}
					break;
				case UIEvent.Type.ApplySuperMagnet:
					if (levelManager.LevelAllowsSuperMagnet)
					{
						int num2 = GameProgress.SuperMagnetCount();
						if (num2 > 0 || ContraptionProto.HasSuperMagnet)
						{
							num2 += ((!ContraptionProto.HasSuperMagnet) ? -1 : 1);
							GameProgress.SetSuperMagnetCount(num2);
							GameProgress.Save();
							ContraptionProto.HasSuperMagnet = !ContraptionProto.HasSuperMagnet;
							EventManager.Send(new InGameBuildMenu.ApplySuperMagnetEvent(num2, ContraptionProto.HasSuperMagnet));
						}
						else
						{
							levelManager.ShowPurchaseDialog(ShopProduct.SuperMagnetSingle);
						}
					}
					break;
				case UIEvent.Type.ApplyTurboCharge:
					if (levelManager.LevelAllowsTurboCharge)
					{
						int num3 = GameProgress.TurboChargeCount();
						if (num3 > 0 || ContraptionProto.HasTurboCharge)
						{
							num3 += ((!ContraptionProto.HasTurboCharge) ? -1 : 1);
							GameProgress.SetTurboChargeCount(num3);
							GameProgress.Save();
							ContraptionProto.HasTurboCharge = !ContraptionProto.HasTurboCharge;
							EventManager.Send(new InGameBuildMenu.ApplyTurboChargeEvent(num3, ContraptionProto.HasTurboCharge));
						}
						else
						{
							levelManager.ShowPurchaseDialog(ShopProduct.TurboChargeSingle);
						}
					}
					break;
				case UIEvent.Type.LoadContraptionSlot1:
					LoadContraptionFromSlot(0);
					break;
				case UIEvent.Type.LoadContraptionSlot2:
					LoadContraptionFromSlot(1);
					break;
				case UIEvent.Type.LoadContraptionSlot3:
					LoadContraptionFromSlot(2);
					break;
				case UIEvent.Type.ApplyNightVision:
					if (levelManager.IsDarkLevel && levelManager.LightManager != null)
					{
						int num4 = GameProgress.NightVisionCount();
						if (num4 > 0 || ContraptionProto.HasNightVision)
						{
							num4 += ((!ContraptionProto.HasNightVision) ? -1 : 1);
							GameProgress.SetNightVisionCount(num4);
							GameProgress.Save();
							ContraptionProto.HasNightVision = !ContraptionProto.HasNightVision;
							EventManager.Send(new InGameBuildMenu.ApplyNightVisionEvent(num4, ContraptionProto.HasNightVision));
						}
						else if (ContraptionProto.HasNightVision)
						{
							levelManager.ConstructionUI.ApplyNightVision(false);
							num4++;
							GameProgress.SetNightVisionCount(num4);
							GameProgress.Save();
							EventManager.Send(new InGameBuildMenu.ApplyNightVisionEvent(num4, ContraptionProto.HasNightVision));
						}
						else
						{
							levelManager.ShowPurchaseDialog(ShopProduct.NightVisionSingle);
						}
					}
					break;
			}
		}

		public virtual void Update()
		{
			resourceUnloadTimer += Time.deltaTime;
		}

		public virtual void NotifyGoalReachedByPart(BasePart.PartType partType)
		{
			if (!levelManager.PartsInGoal.Contains(partType))
			{
				levelManager.PartsInGoal.Add(partType);
				if (partType == BasePart.PartType.Pig)
				{
					if (levelManager.EggRequired && !levelManager.PartsInGoal.Contains(BasePart.PartType.Egg))
					{
						ContraptionRunning.SetCameraTarget(ContraptionRunning.FindPart(BasePart.PartType.Egg));
					}
					if (levelManager.PumpkinRequired && !levelManager.PartsInGoal.Contains(BasePart.PartType.Pumpkin))
					{
						ContraptionRunning.SetCameraTarget(ContraptionRunning.FindPart(BasePart.PartType.Pumpkin));
					}
				}
			}
		}

		public virtual bool PlayerHasRequiredObjects()
		{
			if (levelManager.EggRequired)
			{
				return levelManager.PartsInGoal.Contains(BasePart.PartType.Pig) && levelManager.PartsInGoal.Contains(BasePart.PartType.Egg);
			}
			if (levelManager.PumpkinRequired)
			{
				return levelManager.PartsInGoal.Contains(BasePart.PartType.Pig) && levelManager.PartsInGoal.Contains(BasePart.PartType.Pumpkin);
			}
			return levelManager.PartsInGoal.Contains(BasePart.PartType.Pig);
		}

		public virtual void NotifyGoalReached()
		{
			levelManager.CompletionTime = levelManager.TimeElapsed;
			levelManager.HasCompleted = true;
			levelManager.SetGameState(LevelManager.GameState.Completed);
		}

		protected virtual void OnPigOutOfBounds(Pig.PigOutOfBounds data)
		{
			levelManager.SetGameState(LevelManager.GameState.Building);
		}

		protected void LoadContraptionFromSlot(int slotIndex)
		{
			if (ContraptionProto)
			{
				if (ContraptionProto.HasTurboCharge)
				{
					GameProgress.AddTurboCharge(1);
					EventManager.Send(new InGameBuildMenu.ApplyTurboChargeEvent(GameProgress.TurboChargeCount(), false));
				}
				if (ContraptionProto.HasNightVision)
				{
					GameProgress.AddNightVision(1);
					EventManager.Send(new InGameBuildMenu.ApplyNightVisionEvent(GameProgress.NightVisionCount(), false));
				}
				if (ContraptionProto.HasSuperGlue)
				{
					GameProgress.AddSuperGlue(1);
					EventManager.Send(new InGameBuildMenu.ApplySuperGlueEvent(GameProgress.SuperGlueCount(), false));
				}
				if (ContraptionProto.HasSuperMagnet)
				{
					GameProgress.AddSuperMagnet(1);
					EventManager.Send(new InGameBuildMenu.ApplySuperMagnetEvent(GameProgress.SuperMagnetCount(), false));
				}
				foreach (BasePart basePart in ContraptionProto.Parts)
				{
					ContraptionProto.DataSet.AddPart(basePart.m_coordX, basePart.m_coordY, (int)basePart.m_partType, basePart.customPartIndex, basePart.m_gridRotation, basePart.m_flipped);
				}
				ContraptionProto.SaveContraption(GetCurrentContraptionName());
				levelManager.ConstructionUI.ClearContraption();
				Destroy(ContraptionProto.gameObject);
				ContraptionProto = null;
			}
			CurrentContraptionIndex = slotIndex;
			Vector3 position = (!levelStart) ? Vector3.zero : levelStart.transform.position;
			if (gameData.m_contraptionPrefab)
			{
				Transform transform = UnityEngine.Object.Instantiate(gameData.m_contraptionPrefab, position, Quaternion.identity);
				ContraptionProto = transform.GetComponent<Contraption>();
			}
			levelManager.ConstructionUI.SetCurrentContraption();
			BuildContraption(WPFPrefs.LoadContraptionDataset(GetCurrentContraptionName()));
			foreach (ConstructionUI.PartDesc partDesc in levelManager.ConstructionUI.PartDescriptors)
			{
				EventManager.Send(new PartCountChanged(partDesc.part.m_partType, partDesc.CurrentCount));
			}
			levelManager.ConstructionUI.SetMoveButtonStates();
			levelManager.SetGameState(LevelManager.GameState.Building);
		}

		protected void StopRunningContraption()
		{
			if (ContraptionRunning)
			{
				ContraptionRunning.StopContraption();
				Destroy(ContraptionRunning.gameObject);
				ContraptionRunning = null;
			}
			List<GameObject> list = new List<GameObject>(GameObject.FindGameObjectsWithTag("ParticleEmitter"));
			foreach (GameObject go in list)
			{
				Destroy(go);
			}
		}

		public string GetContraptionNameAtSlot(int slotIndex)
		{
			string result;
			if (levelManager.IsSandbox && CurrentContraptionIndex > 0)
			{
				result = string.Format("{0}_{1}", Singleton<GameManager>.Instance.CurrentSceneName, CurrentContraptionIndex);
			}
			else if (this is CakeRaceMode)
			{
				int currentTrackIndex = (this as CakeRaceMode).CurrentTrackIndex;
				result = string.Format("cr_{0}_{1}", Singleton<GameManager>.Instance.CurrentSceneName, currentTrackIndex);
			}
			else
			{
				result = Singleton<GameManager>.Instance.CurrentSceneName;
			}
			return result;
		}

		public string GetCurrentContraptionName()
		{
			return GetContraptionNameAtSlot(CurrentContraptionIndex);
		}

		public void BuildContraption(ContraptionDataset cds)
		{
			if (cds == null || cds.ContraptionDatasetList == null)
			{
				return;
			}
			foreach (ContraptionDataset.ContraptionDatasetUnit contraptionDatasetUnit in cds.ContraptionDatasetList)
			{
				ConstructionUI.PartDesc partDesc = levelManager.ConstructionUI.FindPartDesc((BasePart.PartType)contraptionDatasetUnit.partType);
				if (partDesc != null)
				{
					BasePart customPart = gameData.GetCustomPart(partDesc.part.m_partType, contraptionDatasetUnit.customPartIndex);
					if (customPart != null)
					{
						levelManager.BuildPart(contraptionDatasetUnit, customPart);
						partDesc.useCount++;
					}
				}
			}
		}

		private void PreBuildContraption(ContraptionDataset cds)
		{
			foreach (ContraptionDataset.ContraptionDatasetUnit contraptionDatasetUnit in cds.ContraptionDatasetList)
			{
				GameObject part = gameData.GetPart((BasePart.PartType)contraptionDatasetUnit.partType);
				if (part)
				{
					BasePart component = part.GetComponent<BasePart>();
					BasePart basePart = levelManager.BuildPart(contraptionDatasetUnit, component);
					basePart.m_static = true;
					ContraptionProto.IncreaseStaticPartCount();
				}
			}
		}

		protected void Destroy(GameObject go)
		{
			UnityEngine.Object.Destroy(go);
		}

		public abstract void OnDataLoadedStart();

		public abstract void InitGameMode();

		public abstract void OnDataLoadedDone();

		public abstract LevelManager.GameState SetGameState(LevelManager.GameState currentState, LevelManager.GameState newState);

		protected abstract bool HandleUIEvent(UIEvent data);

		public abstract int GetPartCount(BasePart.PartType type);

		protected LevelManager levelManager;

		protected float resourceUnloadTimer;

		protected bool tutorialBookOpened;

		protected LevelStart levelStart;
	}
}
