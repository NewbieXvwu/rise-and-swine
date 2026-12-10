using System;
using System.Collections;
using RiseAndSwine.Modding;
using RiseAndSwine.Replay;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using RiseAndSwine.Audio;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Cameras;
using RiseAndSwine.Construction;
using RiseAndSwine.Core;
using RiseAndSwine.Menus;
using RiseAndSwine.Messages;
using RiseAndSwine.Online;
using RiseAndSwine.Parts;
using RiseAndSwine.Presentation;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using RiseAndSwine.Ui;
using Touch = UnityEngine.InputSystem.EnhancedTouch.Touch;
using UnityEngine.Serialization;

namespace RiseAndSwine.Levels
{
	public sealed class LevelManager : WPFMonoBehaviour, IDataLoadedReceiver
	{
		// Without a domain reload, put back what the type initializer set.
		[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
		private static void ResetStatics()
		{
			LevelManager.GameModeIndex = 0;
#if UNITY_EDITOR
			StateStored = null;
#endif
		}

#if UNITY_EDITOR
		// Editor only, so the players' IL is unchanged. The PlayMode
		// transition recorder (TestSupport.GameStateRecorder) listens here:
		// GameStateChanged carries only the stored state, so it cannot tell a
		// Continue that comes back to Running (no clone, no Random) from a
		// request for Running (.agents/notes/proposed/architecture/
		// 2026-12-11-levelmanager-transition-table.md). Arguments: the mode,
		// the source state, the requested state and the stored state.
		internal static event System.Action<GameMode, GameState, GameState, GameState> StateStored;
#endif

		public static int GameModeIndex { get; set; }

		public int LevelDessertsCount
		{
			get
			{
				return (m_dessertsCount < 0) ? WPFMonoBehaviour.gameData.m_LevelDessertsCount : m_dessertsCount;
			}
		}

		public GameState gameState
		{
			get
			{
				return m_gameState;
			}
			private set
			{
				m_gameState = value;
			}
		}

		public bool RequireConnectedContraption
		{
			get
			{
				return m_requireConnectedContraption;
			}
		}

		public Contraption ContraptionProto
		{
			get
			{
				return m_gameMode.ContraptionProto;
			}
		}

		public Contraption ContraptionRunning
		{
			get
			{
				return m_gameMode.ContraptionRunning;
			}
		}

		public ConstructionUI ConstructionUI
		{
			get
			{
				return m_constructionUI;
			}
		}

		public LightManager LightManager
		{
			get
			{
				return m_lightManager;
			}
		}

		public bool TimeStarted
		{
			get
			{
				return m_timeStarted;
			}
			set
			{
				m_timeStarted = value;
			}
		}

		public float TimeReward { get; set; }

		public float OriginalTimeLimit { get; set; }

		public float TimeLimit
		{
			get
			{
				return m_timeLimit;
			}
			set
			{
				m_timeLimit = value;
			}
		}

		public List<float> TimeLimits
		{
			get
			{
				return m_timeLimits;
			}
			set
			{
				m_timeLimits = value;
			}
		}

		public float CompletionTime
		{
			get
			{
				return m_completionTime;
			}
			set
			{
				m_completionTime = value;
			}
		}

		public bool HasCompleted
		{
			get
			{
				return m_completedLevel;
			}
			set
			{
				m_completedLevel = value;
			}
		}

		public int GridHeight
		{
			get
			{
				return m_gridHeight;
			}
		}

		public int GridWidth
		{
			get
			{
				return m_gridWidth;
			}
		}

		public int GridXMin
		{
			get
			{
				return m_gridXmin;
			}
		}

		public int GridXMax
		{
			get
			{
				return m_gridXmax;
			}
		}

		public Vector3 PreviewCenter
		{
			get
			{
				return m_previewCenter;
			}
			set
			{
				m_previewCenter = value;
			}
		}

		public Vector3 StartingPosition
		{
			get
			{
				return m_levelStart;
			}
		}

		public bool HasGroundIce
		{
			get
			{
				return m_hasIceGround;
			}
		}

		public bool EggRequired
		{
			get
			{
				return !m_sandbox && GetPartTypeCount(BasePart.PartType.Egg) > 0;
			}
		}

		public bool PumpkinRequired
		{
			get
			{
				return !m_sandbox && GetPartTypeCount(BasePart.PartType.Pumpkin) > 0;
			}
		}

		public List<Challenge> Challenges
		{
			get
			{
				return m_challenges;
			}
			set
			{
				m_challenges = value;
			}
		}

		public InGameGUI InGameGUI
		{
			get
			{
				return m_inGameGui;
			}
		}

		public Dictionary<string, string> UsedDessertPlaces
		{
			get
			{
				return m_usedDessertPlaces;
			}
		}

		public List<int> CurrentConstructionGridRows
		{
			get
			{
				return m_gameMode.CurrentConstructionGridRows;
			}
		}

		public List<BasePart.PartType> PartsInGoal
		{
			get
			{
				return m_partsInGoal;
			}
		}

		public List<ConstructionUI.PartDesc> UnlockedParts
		{
			get
			{
				return m_unlockedParts;
			}
			set
			{
				m_unlockedParts = value;
			}
		}

		public float PartShowTimer
		{
			get
			{
				return m_partShowTimer;
			}
			set
			{
				m_partShowTimer = value;
			}
		}

		public int UnlockedPartIndex
		{
			get
			{
				return m_unlockedPartIndex;
			}
			set
			{
				m_unlockedPartIndex = value;
			}
		}

		public bool FastBuilding
		{
			get
			{
				return m_fastBuilding;
			}
			set
			{
				m_fastBuilding = value;
			}
		}

		public bool FirstTime
		{
			get
			{
				return m_firstTime;
			}
			set
			{
				m_firstTime = value;
			}
		}

		public GameState StateBeforeTutorial
		{
			get
			{
				return m_stateBeforeTutorial;
			}
			set
			{
				m_stateBeforeTutorial = value;
			}
		}

		public bool UseBlueprint
		{
			get
			{
				return m_useBlueprint;
			}
			set
			{
				m_useBlueprint = value;
			}
		}

		public bool UseSuperBlueprint
		{
			get
			{
				return m_useSuperBlueprint;
			}
			set
			{
				m_useSuperBlueprint = value;
			}
		}

		public int CurrentSuperBlueprint { get; set; }

		public Vector3 PigStartPosition { get; set; }

		public GameMode CurrentGameMode
		{
			get
			{
				return m_gameMode;
			}
		}

		public Vector3 PreviewOffset
		{
			get
			{
				return m_gameMode.PreviewOffset;
			}
		}

		public Vector3 CameraOffset
		{
			get
			{
				return m_gameMode.CameraOffset;
			}
		}

		public Vector3 ConstructionOffset
		{
			get
			{
				return m_gameMode.ConstructionOffset;
			}
		}

		public CameraLimits CurrentCameraLimits
		{
			get
			{
				return (CurrentGameMode.CameraLimits != null) ? CurrentGameMode.CameraLimits : m_cameraLimits;
			}
		}

		public GameObject GridCellPrefab
		{
			get
			{
				return (!(CurrentGameMode.GridCellPrefab == null)) ? CurrentGameMode.GridCellPrefab : m_gridCellPrefab;
			}
		}

		public GameObject TutorialBookPage
		{
			get
			{
				return (!(CurrentGameMode.TutorialPage == null)) ? CurrentGameMode.TutorialPage : m_tutorialBookPagePrefab;
			}
		}

		public bool SuperGlueAllowed
		{
			get
			{
				return m_superGlueAllowed || CurrentGameMode is CakeRaceMode;
			}
		}

		public bool SuperMagnetAllowed
		{
			get
			{
				return m_superMagnetAllowed || CurrentGameMode is CakeRaceMode;
			}
		}

		public bool TurboChargeAllowed
		{
			get
			{
				return m_turboChargeAllowed || CurrentGameMode is CakeRaceMode;
			}
		}

		public bool SuperBlueprintsAllowed
		{
			get
			{
				return (Singleton<GameManager>.Instance.CurrentEpisodeIndex != 0 || Singleton<GameManager>.Instance.CurrentLevel != 0) && Singleton<GameManager>.Instance.CurrentEpisodeIndex != -1 && !m_sandbox && !(CurrentGameMode is CakeRaceMode);
			}
		}

		public Transform GoalPosition
		{
			get
			{
				GameObject goalObject = GameObject.FindGameObjectWithTag("Goal");
				if (goalObject)
				{
					return goalObject.transform;
				}
				return null;
			}
		}

		public List<CameraPreview.CameraControlPoint> CustomPreview
		{
			get
			{
				return (m_gameMode != null) ? m_gameMode.Preview : null;
			}
		}

		public float TimeElapsed { get; set; }

		// The templates SetupDynamicObjects clones, in clone order.
		public IReadOnlyList<GameObject> DynamicObjectTemplates => m_dynamicObjects;

		public int ConstructionUiRows
		{
			get => m_constructionUiRows;
			set => m_constructionUiRows = value;
		}

		public List<int> ConstructionGridRows => m_constructionGridRows;

		public List<PartCount> PartTypeCounts => m_partTypeCounts;

		public GameObject LevelCompleteTutorialBookPagePrefab
		{
			get => m_levelCompleteTutorialBookPagePrefab;
			set => m_levelCompleteTutorialBookPagePrefab = value;
		}

		public int TotalAvailableParts
		{
			get => m_totalAvailableParts;
			set => m_totalAvailableParts = value;
		}

		public float PreviewMoveTime
		{
			get => m_previewMoveTime;
			set => m_previewMoveTime = value;
		}

		public bool ShowPowerupTutorial
		{
			get => m_showPowerupTutorial;
			set => m_showPowerupTutorial = value;
		}

		public Texture2D BlueprintTexture => m_blueprintTexture;

		// What the level data allows. SuperGlueAllowed and the others also
		// allow every power-up in Cake Race.
		public bool LevelAllowsSuperGlue
		{
			get => m_superGlueAllowed;
			set => m_superGlueAllowed = value;
		}

		public bool LevelAllowsSuperMagnet
		{
			get => m_superMagnetAllowed;
			set => m_superMagnetAllowed = value;
		}

		public bool LevelAllowsTurboCharge
		{
			get => m_turboChargeAllowed;
			set => m_turboChargeAllowed = value;
		}

		public float PreviewSpeed
		{
			get => m_previewSpeed;
			set => m_previewSpeed = value;
		}

		public float PreviewTime
		{
			get => m_previewTime;
			set => m_previewTime = value;
		}

		public bool PreviewDragging
		{
			get => m_previewDragging;
			set => m_previewDragging = value;
		}

		public TextAsset OneStarContraption => m_oneStarContraption;

		// Every super blueprint of the level; Start adds the one-star contraption.
		public List<TextAsset> ThreeStarContraptions => m_threeStarContraption;

		public List<PartCount> PartsToUnlockOnCompletion => m_partsToUnlockOnCompletion;

		public bool ShowOnlyEngineButton => m_showOnlyEngineButton;

		public bool DisablePigCollisions => m_disablePigCollisions;

		public bool IsSandbox
		{
			get => m_sandbox;
			set => m_sandbox = value;
		}

		public bool IsRaceLevel
		{
			get => m_raceLevel;
			set => m_raceLevel = value;
		}

		public bool CollectPartBoxesSandbox => m_collectPartBoxesSandbox;

		public bool IsDarkLevel => m_darkLevel;

		public bool AutoBuildUnlocked
		{
			get => m_autoBuildUnlocked;
			set => m_autoBuildUnlocked = value;
		}

		public int CollectedDessertsCount
		{
			get => m_collectedDessertsCount;
			set => m_collectedDessertsCount = value;
		}

		public bool ToolboxOpenUponShopActivation => m_toolboxOpenUponShopActivation;

		public void AddTemporaryDynamicObject(GameObject obj)
		{
			m_temporaryDynamicObjects.Add(obj);
		}

		private void Awake()
		{
			if (!SingletonSpawner.SpawnDone)
			{
				Instantiate<GameObject>(m_gameData.singletonSpawner);
				StartCoroutine(DelayOnDataLoaded());
				return;
			}
			if (!LevelLoader.IsLoadingLevel())
			{
				OnDataLoaded();
			}
		}

		private void OnDestroy()
		{
			// The game mode is subscribed to UIEvent and PigOutOfBounds for as
			// long as it lives. A handler of this last state change that throws
			// (the scene is half torn down by now) used to skip CleanUp, and the
			// dead level's game mode then answered every later UIEvent first:
			// Play sent a second GameStateChanged(Running) to the next level.
			try
			{
				SetGameState(LevelManager.GameState.Undefined);
			}
			finally
			{
				if (m_gameMode != null)
				{
					m_gameMode.CleanUp();
				}
			}
		}

		private IEnumerator DelayOnDataLoaded()
		{
			while ((!HatchManager.IsInitialized || !Bundle.initialized) && Bundle.checkingBundles)
			{
				yield return null;
			}
			OnDataLoaded();
			yield break;
		}

		private GameMode SetupGameMode()
		{
			int gameModeIndex = LevelManager.GameModeIndex;
			GameManager.EpisodeType episodeType = Singleton<GameManager>.Instance.CurrentEpisodeType;
			if (episodeType == GameManager.EpisodeType.Undefined)
			{
				if (m_raceLevel)
				{
					episodeType = GameManager.EpisodeType.Race;
				}
				else if (m_sandbox)
				{
					episodeType = GameManager.EpisodeType.Sandbox;
				}
				else
				{
					episodeType = GameManager.EpisodeType.Normal;
				}
			}
			bool hasCakeRaceTrack = false;
			if (episodeType != GameManager.EpisodeType.Normal)
			{
				if (episodeType == GameManager.EpisodeType.Race || episodeType == GameManager.EpisodeType.Sandbox)
				{
					string currentLevelIdentifier = Singleton<GameManager>.Instance.CurrentLevelIdentifier;
					hasCakeRaceTrack = (WPFMonoBehaviour.gameData.m_cakeRaceData.GetTrackCount(currentLevelIdentifier) > 0);
				}
			}
			else
			{
				int currentEpisodeIndex = Singleton<GameManager>.Instance.CurrentEpisodeIndex;
				int currentLevel = Singleton<GameManager>.Instance.CurrentLevel;
				hasCakeRaceTrack = (WPFMonoBehaviour.gameData.m_cakeRaceData.GetTrackCount(currentEpisodeIndex, currentLevel) > 0);
			}
			if (gameModeIndex != 1)
			{
				return new BaseGameMode();
			}
			if (hasCakeRaceTrack)
			{
				return new CakeRaceMode();
			}
			return new BaseGameMode();
		}

		public void OnDataLoaded()
		{
			m_gameMode = SetupGameMode();
			if (!GameObject.Find("LevelStub"))
			{
				Singleton<GameManager>.Instance.InitializeTestLevelState();
			}
			m_gameMode.Initialize(this);
			m_gameMode.OnDataLoadedStart();
			Instantiate<GameObject>(m_gameData.effectManager);
			if (m_inGameGuiPrefab)
			{
				GameObject guiInstance = Instantiate<GameObject>(m_inGameGuiPrefab);
				guiInstance.name = m_inGameGuiPrefab.name;
				m_inGameGui = guiInstance.GetComponent<InGameGUI>();
				Vector3 hudPosition = WPFMonoBehaviour.hudCamera.transform.position;
				m_inGameGui.transform.position = new Vector3(hudPosition.x, hudPosition.y, m_inGameGui.transform.position.z);
			}
			m_gameMode.InitGameMode();
			if (m_constructionUI != null)
			{
				m_constructionUI.SetMoveButtonStates();
			}
			DynamicObject[] dynamicObjects = FindObjectsByType<DynamicObject>();
			DynamicObject.SortInCloneOrder(dynamicObjects);
			foreach (DynamicObject dynamicObject in dynamicObjects)
			{
				GameObject dynamicObjectRoot = dynamicObject.gameObject;
				dynamicObjectRoot.SetActive(false);
				m_dynamicObjects.Add(dynamicObjectRoot);
			}
			SetGameState(LevelManager.GameState.Preview);
			if (GetComponent<AudioSource>() == null)
			{
				gameObject.AddComponent<AudioSource>();
			}
			GameObject worldRoot = GameObject.FindGameObjectWithTag("World");
			string backgroundName = string.Empty;
			PositionSerializer positionSerializer = worldRoot.GetComponent<PositionSerializer>();
			if (positionSerializer && positionSerializer.prefab)
			{
				backgroundName = positionSerializer.prefab.name;
			}
			else
			{
				backgroundName = worldRoot.name;
			}
			GameProgress.SetString(ProgressKeys.MenuBackground, backgroundName, GameProgress.Location.Local);
			KeyListener.keyReleased += HandleKeyReleased;
			GameObject ambientClip = null;
			if (GameObject.Find("Background_Jungle_01_SET"))
			{
				ambientClip = WPFMonoBehaviour.gameData.commonAudioCollection.AmbientJungle;
			}
			else if (GameObject.Find("Background_Plateau_01_SET"))
			{
				ambientClip = WPFMonoBehaviour.gameData.commonAudioCollection.AmbientPlateau;
			}
			else if (m_darkLevel || GameObject.Find("Background_Cave_01_SET 1"))
			{
				ambientClip = WPFMonoBehaviour.gameData.commonAudioCollection.AmbientCave;
			}
			else if (GameObject.Find("Background_Night_01_SET 1"))
			{
				ambientClip = WPFMonoBehaviour.gameData.commonAudioCollection.AmbientNight;
			}
			else if (GameObject.Find("Background_Forest_01_SET 1"))
			{
				ambientClip = WPFMonoBehaviour.gameData.commonAudioCollection.AmbientMorning;
			}
			else if (GameObject.Find("Background_Halloween"))
			{
				ambientClip = WPFMonoBehaviour.gameData.commonAudioCollection.AmbientHalloween;
			}
			else if (GameObject.Find("Background_MM_01_SET"))
			{
				ambientClip = WPFMonoBehaviour.gameData.commonAudioCollection.AmbientMaya;
			}
			else if (GameObject.Find("Background_MM_Temple_01_SET_01"))
			{
				ambientClip = WPFMonoBehaviour.gameData.commonAudioCollection.AmbientMaya;
			}
			AudioSource audioSource = (!ambientClip) ? null : ambientClip.GetComponent<AudioSource>();
			if (audioSource)
			{
				m_ambientSource = Singleton<AudioManager>.Instance.SpawnLoopingEffect(audioSource, transform);
			}
			if (m_levelStartAdDidPause)
			{
				GameTime.Pause(true);
			}
			TimeReward = 0f;
			if (m_darkLevel)
			{
				GameObject lightManagerObject = Instantiate<GameObject>(Resources.Load<GameObject>("Prefabs/Lights/LightManager"));
				m_lightManager = lightManagerObject.GetComponent<LightManager>();
				m_lightManager.Init(this);
			}
			m_gameMode.OnDataLoadedDone();
			EventManager.Send(new GameLevelLoaded(Singleton<GameManager>.Instance.CurrentLevel, Singleton<GameManager>.Instance.CurrentEpisodeIndex));
		}

		private void Start()
		{
			m_audioManager = Singleton<AudioManager>.Instance;
			if (m_oneStarContraption != null)
			{
				m_threeStarContraption.Add(m_oneStarContraption);
			}
		}

		private void OnEnable()
		{
			EventManager.Connect(new EventManager.OnEvent<GadgetControlEvent>(ReceiveGadgetControlEvent));
			EventManager.Connect(new EventManager.OnEvent<Dessert.DessertCollectedEvent>(ReceiveDessertCollected));
		}

		private void OnDisable()
		{
			EventManager.Disconnect(new EventManager.OnEvent<GadgetControlEvent>(ReceiveGadgetControlEvent));
			EventManager.Disconnect(new EventManager.OnEvent<Dessert.DessertCollectedEvent>(ReceiveDessertCollected));
			KeyListener.keyReleased -= HandleKeyReleased;
		}

		private void HandleKeyReleased(KeyCode obj)
		{
			// Desktop shortcuts: Space launches the contraption from the build view
			// (in flight Space drives the engine, see GadgetButtonList) and R
			// restarts the current flight.
			if (!Singleton<InputManager>.Instance.UsesTouchInput)
			{
				if (obj == KeyCode.Space && gameState == LevelManager.GameState.Building)
				{
					EventManager.Send(new UIEvent(UIEvent.Type.Play));
					return;
				}
				if (obj == KeyCode.R && gameState == LevelManager.GameState.Running)
				{
					EventManager.Send(new UIEvent(UIEvent.Type.ReplayFlight));
					return;
				}
			}
			if (obj == KeyCode.Escape)
			{
				if (gameState == LevelManager.GameState.Building || gameState == LevelManager.GameState.Running)
				{
					EventManager.Send(new UIEvent(UIEvent.Type.Pause));
				}
				else if (gameState == LevelManager.GameState.PausedWhileBuilding || gameState == LevelManager.GameState.PausedWhileRunning)
				{
					EventManager.Send(new UIEvent(UIEvent.Type.ContinueFromPause));
				}
				else if (gameState == LevelManager.GameState.TutorialBook)
				{
					EventManager.Send(new UIEvent(UIEvent.Type.CloseTutorial));
				}
				else if (gameState == LevelManager.GameState.PreviewWhileBuilding)
				{
					SetGameState(LevelManager.GameState.Building);
				}
			}
		}

		public void CameraPreviewDone()
		{
			if (m_sandbox && m_constructionUI.UnlockedParts.Count > 0)
			{
				SetGameState(LevelManager.GameState.ShowingUnlockedParts);
			}
			else
			{
				SetGameState(LevelManager.GameState.Building);
			}
		}

		public void ReceiveGadgetControlEvent(GadgetControlEvent data)
		{
			ContraptionRunning.ActivatePartType(data.partId, data.direction);
		}

		public void PlaceBuildArea()
		{
			const float groundProbeDistance = 100f;
			const float buildAreaGroundClearance = 1.1f;
			const float gridCellClearanceProbeRadius = 0.55f;
			float pigLocalX = m_gameMode.ContraptionProto.FindPig().transform.localPosition.x;
			Vector3 pigPosition = m_gameMode.ContraptionRunning.FindPig().transform.position;
			Vector3 buildPosition = pigPosition;
			int layerMask = 1 << LayerMask.NameToLayer("Ground");
			RaycastHit groundHit;
			if (GamePhysics.Raycast(new Ray(pigPosition, new Vector3(0f, -1f, 0f)), out groundHit, groundProbeDistance, layerMask))
			{
				buildPosition.y = pigPosition.y - groundHit.distance + buildAreaGroundClearance;
			}
			buildPosition.x = pigPosition.x - pigLocalX;
			int bestColumnScore = 0;
			int bestColumn = 0;
			for (int column = GridXMin; column <= GridXMax; column++)
			{
				int columnScore = 0;
				for (int row = 0; row < GridHeight; row++)
				{
					for (int checkColumn = GridXMin - 1; checkColumn <= GridXMax + 1; checkColumn++)
					{
						bool freeCell = !GamePhysics.CheckSphere(buildPosition + new Vector3((float)(checkColumn + column), (float)row, 0f), gridCellClearanceProbeRadius, layerMask);
						if (freeCell)
						{
							columnScore++;
						}
					}
				}
				int score = columnScore;
				if (column == 0)
				{
					score++;
				}
				if (score > bestColumnScore)
				{
					bestColumnScore = score;
					bestColumn = column;
				}
			}
			buildPosition.x += (float)bestColumn;
			buildPosition.z = 0f;
			m_constructionUI.transform.position = buildPosition;
			m_gameMode.ContraptionProto.transform.position = buildPosition;
		}

		public void ShowPurchaseDialog(ShopProduct iapType)
		{
			if (Singleton<BuildCustomizationLoader>.Instance.IsOdyssey)
			{
				return;
			}
			string spriteID = string.Empty;
			switch (iapType)
			{
				case ShopProduct.BlueprintSingle:
					spriteID = "ce80c724-b7f4-4df0-9f5b-46c4bc5a8599";
					break;
				case ShopProduct.SuperGlueSingle:
					spriteID = "5a3b2e58-b8c9-444e-a315-e7d76c5bbac0";
					break;
				case ShopProduct.SuperMagnetSingle:
					spriteID = "ac695667-b01a-4f46-b346-9225a78f6baf";
					break;
				case ShopProduct.TurboChargeSingle:
					spriteID = "67151809-a646-4a30-9a4e-5241ab0da385";
					break;
				case ShopProduct.NightVisionSingle:
					spriteID = "33e4b4c2-4626-4e65-8b5e-a1e9b0df563d";
					break;
			}
			m_inGameGui.Hide();
			Singleton<ShopManager>.Instance.GetShop().ConfirmSinglePurchase(iapType.ToString(), spriteID, string.Empty, 1, delegate
			{
				m_inGameGui.Show();
				ResourceBar.Instance.ShowItem(ResourceBar.Item.SnoutCoin, false, true);
			});
		}

		public void OpenShop(string pageName)
		{
			m_toolboxOpenUponShopActivation = m_inGameGui.BuildMenu.ToolboxButton.ToolboxOpen;
			m_inGameGui.Hide();
			Singleton<ShopManager>.Instance.OpenShopPage(delegate
			{
				m_inGameGui.Show();
			}, pageName);
		}

		public void StartAutoBuild(TextAsset contraptionQuality)
		{
			Singleton<GuiManager>.Instance.IsEnabled = false;
			ConstructionUI.ClearContraption();
			m_autoBuildData = WPFPrefs.LoadContraptionDataset(contraptionQuality);
			SetAutoBuildOrder(m_autoBuildData);
			m_autoBuildTimer = 0f;
			m_mechanicDustTimer = 0f;
			m_autoBuildIndex = 0;
			m_autoBuildPhase = 0;
			m_inGameGui.BuildMenu.PigMechanic.SetTime(0.6f);
			m_inGameGui.BuildMenu.PigMechanic.Play();
		}

		public void SetGameState(GameState newState)
		{
			GameState previousState = this.gameState;
			this.gameState = m_gameMode.SetGameState(this.gameState, newState);
#if UNITY_EDITOR
			// After the state is stored and before the event, so a request
			// made inside the mode's work is recorded before the request
			// around it, and one made by a receiver after it, as their events
			// are sent.
			StateStored?.Invoke(m_gameMode, previousState, newState, this.gameState);
#endif
			EventManager.Send(new GameStateChanged(this.gameState, previousState));
		}

		public void SetupDynamicObjects()
		{
			foreach (GameObject clone in m_dynamicObjectClones)
			{
				clone.SetActive(false);
				Destroy(clone);
			}
			m_dynamicObjectClones.Clear();
			foreach (GameObject temporaryObject in m_temporaryDynamicObjects)
			{
				temporaryObject.SetActive(false);
				Destroy(temporaryObject);
			}
			m_temporaryDynamicObjects.Clear();
			foreach (GameObject template in m_dynamicObjects)
			{
				GameObject instance = Instantiate<GameObject>(template);
				instance.SetActive(true);
				m_dynamicObjectClones.Add(instance);
			}
		}

		private void ReceiveDessertCollected(Dessert.DessertCollectedEvent eventData)
		{
			GameProgress.AddDesserts(eventData.dessert.saveId, 1);
			m_collectedDessertsCount++;
			string placementKey = ProgressKeys.DessertPlacement(Singleton<GameManager>.Instance.CurrentSceneName);
			if (m_usedDessertPlaces.Remove(eventData.dessert.place.name))
			{
				string placementValue = string.Empty;
				if (m_usedDessertPlaces.Count > 0)
				{
					int placementIndex = 0;
					string[] placements = new string[m_usedDessertPlaces.Count];
					foreach (KeyValuePair<string, string> placementPair in m_usedDessertPlaces)
					{
						placements[placementIndex] = placementPair.Key + ":" + placementPair.Value;
						placementIndex++;
					}
					placementValue = string.Join(";", placements);
				}
				GameProgress.SetString(placementKey, placementValue, GameProgress.Location.Local);
			}
		}

		public bool LoadDessertsPlacement(GameObject dessertPlacesRoot)
		{
			if (dessertPlacesRoot == null)
			{
				return false;
			}
			string placementKey = ProgressKeys.DessertPlacement(Singleton<GameManager>.Instance.CurrentSceneName);
			m_usedDessertPlaces.Clear();
			string storedPlacements = GameProgress.GetString(placementKey, null, GameProgress.Location.Local, null);
			if (string.IsNullOrEmpty(storedPlacements))
			{
				return false;
			}
			string[] placementEntries = storedPlacements.Split(new char[]
			{
				';'
			});
			if (placementEntries == null || placementEntries.Length <= 0)
			{
				return false;
			}
			DessertPlacePair[] pairs = new DessertPlacePair[placementEntries.Length];
			int pairCount = 0;
			for (int entryIndex = 0; entryIndex < placementEntries.Length; entryIndex++)
			{
				string[] placementParts = placementEntries[entryIndex].Split(new char[]
				{
					':'
				}, 2);
				if (placementParts == null || placementParts.Length < 2 || string.IsNullOrEmpty(placementParts[0]) || string.IsNullOrEmpty(placementParts[1]))
				{
					m_usedDessertPlaces.Clear();
					return false;
				}
				Transform placeTransform = dessertPlacesRoot.transform.Find(placementParts[0]);
				GameObject dessertPrefab = WPFMonoBehaviour.gameData.m_desserts.Find((GameObject dessert) => dessert != null && dessert.GetComponent<Dessert>().saveId == placementParts[1]);
				if (!(placeTransform != null) || !(dessertPrefab != null))
				{
					m_usedDessertPlaces.Clear();
					return false;
				}
				pairs[pairCount].Dessert = dessertPrefab;
				pairs[pairCount].Place = placeTransform;
				pairCount++;
				m_usedDessertPlaces.Add(placementParts[0], placementParts[1]);
			}
			for (int pairIndex = 0; pairIndex < pairCount; pairIndex++)
			{
				GameObject dessertPrefab = pairs[pairIndex].Dessert;
				Transform placeTransform = pairs[pairIndex].Place;
				GameObject dessertInstance = Instantiate<GameObject>(dessertPrefab, placeTransform.position, placeTransform.rotation);
				dessertInstance.name = dessertPrefab.name;
				dessertInstance.GetComponent<Dessert>().place = placeTransform.GetComponent<DessertPlace>();
			}
			return true;
		}

		public void NotifyGoalReachedByPart(BasePart.PartType partType)
		{
			m_gameMode.NotifyGoalReachedByPart(partType);
		}

		public bool PlayerHasRequiredObjects()
		{
			return m_gameMode.PlayerHasRequiredObjects();
		}

		public void NotifyGoalReached()
		{
			m_gameMode.NotifyGoalReached();
		}

		public bool IsPartTransported(BasePart.PartType partType)
		{
			const float transportedPartProximityDistance = 2.5f;
			BasePart transportedPart = m_gameMode.ContraptionRunning.FindPart(LegacyPartIds.ToId(partType));
			if (transportedPart == null)
			{
				return false;
			}
			if (m_gameMode.ContraptionRunning.IsConnectedToPig(transportedPart, null))
			{
				return true;
			}
			if (transportedPart)
			{
				int pigComponent = m_gameMode.ContraptionRunning.FindPig().ConnectedComponent;
				for (int partIndex = 0; partIndex < m_gameMode.ContraptionRunning.Parts.Count; partIndex++)
				{
					if (m_gameMode.ContraptionRunning.Parts[partIndex] != null && m_gameMode.ContraptionRunning.Parts[partIndex].ConnectedComponent == pigComponent && Vector3.Distance(transportedPart.Position, m_gameMode.ContraptionRunning.Parts[partIndex].Position) < transportedPartProximityDistance)
					{
						return true;
					}
				}
			}
			return false;
		}

		public void NotifyStarCollected()
		{
			m_starCollected++;
		}

		public void CreateGrid(int newGridWidth, int newGridHeight, int newGridXMin, int newGridXMax, Vector3 position)
		{
			m_gridWidth = newGridWidth;
			m_gridHeight = newGridHeight;
			m_gridXmin = newGridXMin;
			m_gridXmax = newGridXMax;
			m_levelStart = position;
			if (WPFMonoBehaviour.gameData.m_constructionUIPrefab)
			{
				Transform constructionUI = Instantiate<Transform>(WPFMonoBehaviour.gameData.m_constructionUIPrefab);
				constructionUI.gameObject.name = WPFMonoBehaviour.gameData.m_constructionUIPrefab.name;
				if (constructionUI)
				{
					m_constructionUI = constructionUI.GetComponent<ConstructionUI>();
					constructionUI.position = position;
				}
			}
		}

		public bool CanPlacePartAtGridCell(int x, int y)
		{
			if (x < m_gridXmin || x > m_gridXmax || y < 0 || y >= m_gridHeight)
			{
				return false;
			}
			int rowIndex = m_gridHeight - y - 1;
			int column = x - m_gridXmin;
			int rowMask = CurrentConstructionGridRows[rowIndex];
			return (rowMask & 1 << column) != 0;
		}

		public BasePart BuildPart(ContraptionDataset.ContraptionDatasetUnit cdu, BasePart partPrefab)
		{
			BasePart placedPart = WPFMonoBehaviour.levelManager.ConstructionUI.SetPartAt(cdu.x, cdu.y, partPrefab, false);
			if (cdu.flipped)
			{
				placedPart.SetFlipped(true);
			}
			else
			{
				placedPart.SetRotation((BasePart.GridRotation)cdu.rot);
			}
			return placedPart;
		}

		public int GetPartTypeCount(BasePart.PartType type)
		{
			if (UnityEngine.Application.isPlaying)
			{
				return m_gameMode.GetPartCount(type);
			}
			int count = 0;
			foreach (PartCount partCountEntry in m_partTypeCounts)
			{
				if (partCountEntry.PartType == type)
				{
					count += partCountEntry.Count;
					break;
				}
			}
			if (m_useSecondStarParts)
			{
				foreach (PartCount extraPartCount in m_extraPartsForSecondStar)
				{
					if (extraPartCount.PartType == type)
					{
						count += extraPartCount.Count;
						break;
					}
				}
			}
			if (m_sandbox && !(CurrentGameMode is CakeRaceMode))
			{
				if (!m_collectPartBoxesSandbox)
				{
					count += GameProgress.GetSandboxPartCount(type);
				}
				count += GameProgress.GetSandboxPartCount(Singleton<GameManager>.Instance.CurrentSceneName, type);
			}
			return count;
		}

		public void OnDrawGizmosSelected()
		{
			const float radiansPerDegree = 0.0174532924f;
			LevelStart levelStart = WPFMonoBehaviour.FindSceneObjectOfType<LevelStart>();
			Transform goalPosition = GoalPosition;
			if (levelStart && goalPosition)
			{
				Gizmos.color = Color.green;
				Gizmos.DrawLine(levelStart.transform.position, goalPosition.transform.position);
			}
			if (levelStart)
			{
				Gizmos.color = Color.green;
				Vector3 constructionOffset = m_constructionOffset;
				constructionOffset.z = 0f;
				Vector3 constructionCenter = levelStart.transform.position + constructionOffset;
				float aspect = 1.33333337f;
				Camera sceneCamera = GameObject.FindGameObjectWithTag("MainCamera").GetComponent<Camera>();
				float fovTangent = FloatMath.Tan(sceneCamera.fieldOfView * radiansPerDegree);
				float constructionHeight = fovTangent * Mathf.Abs(m_constructionOffset.z);
				Vector3 constructionSize = new Vector3(constructionHeight, constructionHeight / aspect, 0f);
				Gizmos.DrawWireCube(constructionCenter, constructionSize);
			}
			if (goalPosition)
			{
				Gizmos.color = Color.green;
				Vector3 previewOffset = m_previewOffset;
				previewOffset.z = 0f;
				Vector3 previewCenter = goalPosition.transform.position + previewOffset;
				float aspect = 1.33333337f;
				Camera sceneCamera = GameObject.FindGameObjectWithTag("MainCamera").GetComponent<Camera>();
				float fovTangent = FloatMath.Tan(sceneCamera.fieldOfView * radiansPerDegree);
				float previewHeight = fovTangent * Mathf.Abs(m_previewOffset.z);
				Vector3 previewSize = new Vector3(previewHeight, previewHeight / aspect, 0f);
				Gizmos.DrawWireCube(previewCenter, previewSize);
			}
		}

		public void Update()
		{
			GameState currentState = this.gameState;
			switch (currentState)
			{
				case LevelManager.GameState.Preview:
					UpdatePreview();
					break;
				case LevelManager.GameState.PreviewMoving:
					UpdatePreviewMoving();
					break;
				case LevelManager.GameState.AutoBuilding:
				case LevelManager.GameState.SuperAutoBuilding:
					UpdateAutoBuild();
					break;
				case LevelManager.GameState.ShowingUnlockedParts:
					UpdateShowUnlockedParts();
					break;
				case LevelManager.GameState.Running:
					UpdateRunning();
					break;
			}
			if (GuiManager.GetPointer().down && GuiManager.GetPointer().onWidget)
			{
				EventManager.Send(default(UserInputEvent));
			}
			m_gameMode.Update();
		}

		private void UpdatePreview()
		{
			m_previewTime += Time.deltaTime * m_previewSpeed;
			bool inputPressed = Touch.activeTouches.Count > 0 || Mouse.current?.leftButton.wasPressedThisFrame == true;
			if (m_previewTime > m_previewWaitTime || inputPressed)
			{
				SetGameState(LevelManager.GameState.PreviewMoving);
			}
		}

		private void UpdatePreviewMoving()
		{
			m_previewTime += Time.deltaTime * m_previewSpeed;
		}

		private void UpdateRunning()
		{
			const float timerStartDistanceFromSpawn = 1f;
			if (m_timeStarted)
			{
				TimeElapsed += Time.deltaTime;
			}
			else if (Vector3.Distance(ContraptionRunning.FindPig().transform.position, PigStartPosition) >= timerStartDistanceFromSpawn)
			{
				m_timeStarted = true;
			}
		}

		private void UpdateShowUnlockedParts()
		{
			if (!m_unlockedPartBackground)
			{
				m_unlockedPartBackground = new GameObject();
				m_unlockedPartBackground.transform.position = new Vector3(WPFMonoBehaviour.hudCamera.transform.position.x, WPFMonoBehaviour.hudCamera.transform.position.y, WPFMonoBehaviour.hudCamera.transform.position.z + 2f);
				float backgroundScale = WPFMonoBehaviour.hudCamera.orthographicSize * 0.15f;
				m_unlockedPartBackground.transform.localScale = new Vector3(backgroundScale, backgroundScale, backgroundScale);
				GameObject background = Instantiate<GameObject>(WPFMonoBehaviour.gameData.m_partAppearBackground);
				background.transform.parent = m_unlockedPartBackground.transform;
				background.transform.localPosition = Vector3.zero;
				background.transform.localScale = Vector3.one;
				background.GetComponent<AnimationPlayback>().Play("BringInPartBox");
			}
			m_partShowTimer += Time.deltaTime;
			if (m_unlockedPartIndex == -1)
			{
				if (m_partShowTimer > 0.6f)
				{
					m_partShowTimer = 0f;
					m_unlockedPartIndex = 0;
				}
				return;
			}
			if (m_partShowTimer < 1.25f && m_unlockedPartIndex < m_unlockedParts.Count)
			{
				ConstructionUI.PartDesc partDesc = m_unlockedParts[m_unlockedPartIndex];
				if (!m_dragIcon)
				{
					m_dragIcon = new GameObject();
					float iconScale = Vector3.Distance(m_constructionUI.GridPositionToGuiPosition(0, 0), m_constructionUI.GridPositionToGuiPosition(1, 0));
					m_dragIcon.transform.localScale = new Vector3(iconScale, iconScale, iconScale);
					m_dragIcon.transform.position = new Vector3(WPFMonoBehaviour.hudCamera.transform.position.x, WPFMonoBehaviour.hudCamera.transform.position.y, WPFMonoBehaviour.hudCamera.transform.position.z + 1f);
					GameObject icon = Instantiate<GameObject>(partDesc.part.m_constructionIconSprite.gameObject, new Vector3(1000f, 0f, 0f), Quaternion.identity);
					icon.transform.parent = m_dragIcon.transform;
					icon.transform.localScale = Vector3.one;
					icon.transform.localPosition = Vector3.zero;
					icon.AddComponent<AnimationPlayback>();
					icon.GetComponent<AnimationPlayback>().AddClip(WPFMonoBehaviour.gameData.m_partAppearAnimation, "PartAppear");
					icon.GetComponent<AnimationPlayback>().Play("PartAppear");
				}
				if (m_partShowTimer > 0.75f)
				{
					Vector3 iconStart = new Vector3(WPFMonoBehaviour.hudCamera.transform.position.x, WPFMonoBehaviour.hudCamera.transform.position.y, WPFMonoBehaviour.hudCamera.transform.position.z + 1f);
					GameObject partButton = m_constructionUI.FindPartButton(partDesc.part.Id);
					if (partButton == null)
					{
						return;
					}
					Vector3 partButtonPosition = partButton.transform.position;
					partButtonPosition.z = WPFMonoBehaviour.hudCamera.transform.position.z + 1f;
					partButtonPosition.z = WPFMonoBehaviour.hudCamera.transform.position.z + 1f;
					List<Vector3> spline = new List<Vector3>();
					spline.Add(iconStart);
					spline.Add(iconStart);
					spline.Add(new Vector3(0.4f * iconStart.x + 0.6f * partButtonPosition.x, 0.2f * iconStart.y + 0.8f * partButtonPosition.y, iconStart.z));
					spline.Add(partButtonPosition);
					float curveT = MathsUtil.EaseInOutQuad(m_partShowTimer - 0.75f, 0f, 1f, 0.5f);
					m_dragIcon.transform.position = Tutorial.PositionOnSpline(spline, curveT);
				}
			}
			else
			{
				if (m_unlockedPartIndex < m_unlockedParts.Count)
				{
					ConstructionUI.PartDesc partDesc2 = m_unlockedParts[m_unlockedPartIndex];
					m_constructionUI.AddUnlockedPart(partDesc2.part.Id, partDesc2.maxCount);
				}
				m_partShowTimer = 0f;
				m_unlockedPartIndex++;
				Destroy(m_dragIcon);
				m_dragIcon = null;
				if (m_unlockedPartIndex >= m_unlockedParts.Count)
				{
					m_unlockedPartBackground.transform.GetChild(0).GetComponent<AnimationPlayback>().Play("BringOutPartBox");
					Destroy(m_unlockedPartBackground, 1f);
					m_unlockedPartBackground = null;
					SetGameState(LevelManager.GameState.Building);
				}
			}
		}

		private void UpdateAutoBuild()
		{
			const float mechanicOffscreenOffset = 2.5f;
			const float mechanicTravelSeconds = 0.7f;
			const float mechanicDustIntervalSeconds = 0.125f;
			const float mechanicArrivalPhaseSeconds = 1f;
			const float partPlacementSeconds = 0.2f;
			m_autoBuildTimer += Time.deltaTime;
			if (m_autoBuildPhase == 0)
			{
				Vector3 gridCorner = m_constructionUI.RelativeLevelPositionToHudPosition(new Vector3((float)WPFMonoBehaviour.levelManager.GridXMax + 0.5f, -0.5f, 0f));
				Vector3 offscreenStart = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)Screen.width, 0f, 0f));
				offscreenStart.x += mechanicOffscreenOffset;
				offscreenStart.y = gridCorner.y;
				offscreenStart.z = gridCorner.z;
				if (m_autoBuildTimer <= ((!m_fastBuilding) ? mechanicTravelSeconds : m_mechanicAnimationTimerOverride))
				{
					float curveT = MathsUtil.EaseInOutQuad(m_autoBuildTimer, 0f, 1f, (!m_fastBuilding) ? mechanicTravelSeconds : m_mechanicAnimationTimerOverride);
					GameObject mechanic = GameObject.Find("PigMechanic");
					mechanic.transform.position = Vector3.Slerp(offscreenStart, gridCorner, curveT);
					m_mechanicDustTimer += Time.deltaTime;
					if (m_mechanicDustTimer > mechanicDustIntervalSeconds)
					{
						m_mechanicDustTimer = 0f;
						Vector3 mechanicScreen = WPFMonoBehaviour.hudCamera.WorldToScreenPoint(mechanic.transform.position + Vector3.down);
						Vector3 mechanicWorld = Camera.main.ScreenToWorldPoint(mechanicScreen);
						WPFMonoBehaviour.effectManager.CreateParticles(WPFMonoBehaviour.gameData.m_dustParticles, mechanicWorld, false);
					}
				}
				else if (m_autoBuildTimer > ((!m_fastBuilding) ? mechanicArrivalPhaseSeconds : m_mechanicAnimationTimerOverride))
				{
					m_autoBuildPhase = 1;
				}
			}
			else if (m_autoBuildPhase == 1)
			{
				if (m_autoBuildPart == null)
				{
					if (m_autoBuildTimer > ((!m_fastBuilding) ? partPlacementSeconds : m_animationTimerOverride))
					{
						m_autoBuildTimer = 0f;
						if (m_autoBuildIndex < m_autoBuildData.ContraptionDatasetList.Count)
						{
							ContraptionDataset.ContraptionDatasetUnit datasetUnit = m_autoBuildData.ContraptionDatasetList[m_autoBuildIndex];
							ConstructionUI.PartDesc partDesc = m_constructionUI.FindPartDesc(LegacyPartIds.ToId(datasetUnit.partType));
							if (partDesc != null)
							{
								partDesc.useCount++;
								EventManager.Send(new PartCountChanged(partDesc.part.Id, partDesc.CurrentCount));
							}
							m_autoBuildPart = partDesc;
							m_dragIcon = Instantiate<GameObject>(partDesc.part.m_constructionIconSprite.gameObject, new Vector3(1000f, 0f, 0f), Quaternion.identity);
							float iconScale = Vector3.Distance(m_constructionUI.GridPositionToGuiPosition(0, 0), m_constructionUI.GridPositionToGuiPosition(1, 0));
							m_dragIcon.transform.localScale = new Vector3(iconScale, iconScale, iconScale);
						}
						else
						{
							m_autoBuildPhase = 2;
						}
					}
				}
				else if (m_autoBuildTimer < ((!m_fastBuilding) ? partPlacementSeconds : m_animationTimerOverride))
				{
					ContraptionDataset.ContraptionDatasetUnit datasetUnit = m_autoBuildData.ContraptionDatasetList[m_autoBuildIndex];
					GameObject partButton = GameObject.Find("PartSelector").GetComponent<PartSelector>().FindPartButton(m_autoBuildPart);
					Vector3 partButtonPosition = partButton.transform.position;
					partButtonPosition.z = WPFMonoBehaviour.hudCamera.transform.position.z + 1f;
					Vector3 partIconPosition = m_constructionUI.RelativeLevelPositionToHudPosition(new Vector3((float)datasetUnit.x, (float)datasetUnit.y, 0f));
					partIconPosition.z = WPFMonoBehaviour.hudCamera.transform.position.z + 1f;
					List<Vector3> spline = new List<Vector3>();
					spline.Add(partButtonPosition);
					spline.Add(new Vector3(0.4f * partButtonPosition.x + 0.6f * partIconPosition.x, 0.2f * partButtonPosition.y + 0.8f * partIconPosition.y, partButtonPosition.z));
					spline.Add(partIconPosition);
					float curveT = MathsUtil.EaseInOutQuad(m_autoBuildTimer, 0f, 1f, partPlacementSeconds);
					m_dragIcon.transform.position = Tutorial.PositionOnSpline(spline, curveT);
				}
				else if (m_autoBuildTimer > ((!m_fastBuilding) ? partPlacementSeconds : m_animationTimerOverride))
				{
					Destroy(m_dragIcon);
					ContraptionDataset.ContraptionDatasetUnit datasetUnit = m_autoBuildData.ContraptionDatasetList[m_autoBuildIndex];
					BasePart placedPart = BuildPart(datasetUnit, m_autoBuildPart.part);
					placedPart.GetComponent<BasePart>().ChangeVisualConnections();
					ContraptionProto.RefreshNeighbours(placedPart.m_coordX, placedPart.m_coordY);
					Vector3 worldPosition = m_constructionUI.GridPositionToWorldPosition(datasetUnit.x, datasetUnit.y);
					worldPosition.z += -1f;
					WPFMonoBehaviour.effectManager.CreateParticles(WPFMonoBehaviour.gameData.m_constructionParticles, worldPosition, false);
					m_autoBuildIndex++;
					m_autoBuildPart = null;
					m_autoBuildTimer = 0f;
				}
			}
			else if (m_autoBuildPhase == 2)
			{
				Vector3 gridCorner = m_constructionUI.RelativeLevelPositionToHudPosition(new Vector3((float)WPFMonoBehaviour.levelManager.GridXMax + 0.5f, -0.5f, 0f));
				Vector3 offscreenStart = WPFMonoBehaviour.hudCamera.ScreenToWorldPoint(new Vector3((float)Screen.width, 0f, 0f));
				offscreenStart.x += mechanicOffscreenOffset;
				offscreenStart.y = gridCorner.y;
				offscreenStart.z = gridCorner.z;
				if (m_autoBuildTimer <= ((!m_fastBuilding) ? mechanicTravelSeconds : m_mechanicAnimationTimerOverride))
				{
					float curveT = MathsUtil.EaseInOutQuad(m_autoBuildTimer, 0f, 1f, (!m_fastBuilding) ? mechanicTravelSeconds : m_mechanicAnimationTimerOverride);
					GameObject mechanic = GameObject.Find("PigMechanic");
					mechanic.transform.position = Vector3.Slerp(gridCorner, offscreenStart, curveT);
					m_mechanicDustTimer += Time.deltaTime;
					if (m_mechanicDustTimer > mechanicDustIntervalSeconds)
					{
						m_mechanicDustTimer = 0f;
						Vector3 mechanicScreen = WPFMonoBehaviour.hudCamera.WorldToScreenPoint(mechanic.transform.position + Vector3.down);
						Vector3 mechanicWorld = Camera.main.ScreenToWorldPoint(mechanicScreen);
						WPFMonoBehaviour.effectManager.CreateParticles(WPFMonoBehaviour.gameData.m_dustParticles, mechanicWorld, false);
					}
				}
				else
				{
					SetGameState(LevelManager.GameState.Building);
					m_constructionUI.SetMoveButtonStates();
					Singleton<GuiManager>.Instance.IsEnabled = true;
				}
			}
		}

		public void SetAutoBuildOrder(ContraptionDataset data)
		{
			int targetPartIndex = -1;
			List<ContraptionDataset.ContraptionDatasetUnit> datasetUnits = data.ContraptionDatasetList;
			for (int unitIndex = 0; unitIndex < datasetUnits.Count; unitIndex++)
			{
				if (datasetUnits[unitIndex].partType == 10)
				{
					targetPartIndex = unitIndex;
					break;
				}
			}
			if (targetPartIndex != -1)
			{
				ContraptionDataset.ContraptionDatasetUnit lastUnit = datasetUnits[datasetUnits.Count - 1];
				datasetUnits[datasetUnits.Count - 1] = datasetUnits[targetPartIndex];
				datasetUnits[targetPartIndex] = lastUnit;
			}
		}

		public void PlayVictorySound()
		{
			m_audioManager.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.clearBuildGrid);
			m_audioManager.Play2dEffect(WPFMonoBehaviour.gameData.commonAudioCollection.victory);
		}

		private void OnApplicationFocus(bool focus)
		{
			if (ReplayFixture.IgnoreFocusLoss)
			{
				return;
			}
			Shop shop = Singleton<ShopManager>.Instance.GetShop();
			if (focus)
			{
				return;
			}
			if (shop != null && (shop.gameObject.activeInHierarchy))
			{
				return;
			}
			if ((gameState == LevelManager.GameState.Running || gameState == LevelManager.GameState.Building))
			{
				EventManager.Send(new UIEvent(UIEvent.Type.Pause));
			}
		}

		public void StopAmbient()
		{
			if (m_ambientSource != null)
			{
				Singleton<AudioManager>.Instance.StopLoopingEffect(m_ambientSource.GetComponent<AudioSource>());
			}
		}

		public void AddToTimeLimit(float time)
		{
			TimeReward = time;
			for (int timeLimitIndex = 0; timeLimitIndex < m_timeLimits.Count; timeLimitIndex++)
			{
				List<float> timeLimits = m_timeLimits;
				int index = timeLimitIndex;
				timeLimits[index] = timeLimits[index] + time;
				m_timeLimit += time;
			}
			for (int challengeIndex = 0; challengeIndex < m_challenges.Count; challengeIndex++)
			{
				if (m_challenges[challengeIndex].Type == Challenge.ChallengeType.Time)
				{
					(m_challenges[challengeIndex] as TimeChallenge).TargetTime += time;
				}
			}
		}

		public bool IsTimeChallengesCompleted()
		{
			for (int challengeIndex = 0; challengeIndex < m_challenges.Count; challengeIndex++)
			{
				if (m_challenges[challengeIndex].Type == Challenge.ChallengeType.Time && GameProgress.IsChallengeCompleted(Singleton<GameManager>.Instance.CurrentSceneName, m_challenges[challengeIndex].ChallengeNumber) && m_challenges[challengeIndex].IsCompleted())
				{
					return true;
				}
			}
			return false;
		}

		[HideInInspector]
		[SerializeField]
		private int m_constructionUiRows = 1;

		[HideInInspector]
		[SerializeField]
		private List<int> m_constructionGridRows = new List<int>();

		[HideInInspector]
		[SerializeField]
		private List<int> m_secondStarConstructionGridRows = new List<int>();

		[HideInInspector]
		[SerializeField]
		private List<PartCount> m_partTypeCounts = new List<PartCount>();

		[HideInInspector]
		[SerializeField]
		private bool m_newHighscore;

		[HideInInspector]
		[SerializeField]
		private GameObject m_levelCompleteTutorialBookPagePrefab;

		[HideInInspector]
		[SerializeField]
		private bool m_gridForSecondStar;

		[HideInInspector]
		[SerializeField]
		private int m_totalAvailableParts;

		[HideInInspector]
		[SerializeField]
		private int m_totalDestroyedParts;

		[SerializeField]
		private GameObject m_inGameGuiPrefab;

		[SerializeField]
		private Vector3 m_cameraOffset = new Vector3(0f, 0f, -10f);

		[SerializeField]
		private Vector3 m_constructionOffset = new Vector3(0f, 0f, -7f);

		[SerializeField]
		private Vector3 m_previewOffset = new Vector3(0f, 0f, -10f);

		// Level data and the prefab still set the few fields nothing reads.
#pragma warning disable CS0414
		[SerializeField]
		private float m_predictionOffset = 2f;
#pragma warning restore CS0414

		[SerializeField]
		private CameraLimits m_cameraLimits;

#pragma warning disable CS0414
		[SerializeField]
		private float m_previewZoomOut = 15f;
#pragma warning restore CS0414

		[SerializeField]
		private float m_previewMoveTime = 5f;

		[SerializeField]
		private float m_previewWaitTime = 5f;

		[SerializeField]
		private bool m_showPowerupTutorial;

		[SerializeField]
		private Texture2D m_blueprintTexture;

		[SerializeField]
		private ScoreLimits m_scoreLimits;

		[SerializeField]
		private GameObject m_gridCellPrefab;

		[FormerlySerializedAs("m_SuperGlueAllowed")]
		[LevelDataName("m_SuperGlueAllowed")]
		[SerializeField]
		private bool m_superGlueAllowed = true;

		[FormerlySerializedAs("m_SuperMagnetAllowed")]
		[LevelDataName("m_SuperMagnetAllowed")]
		[SerializeField]
		private bool m_superMagnetAllowed = true;

		[FormerlySerializedAs("m_TurboChargeAllowed")]
		[LevelDataName("m_TurboChargeAllowed")]
		[SerializeField]
		private bool m_turboChargeAllowed = true;

#pragma warning disable CS0414
		[SerializeField]
		private float m_tutorialDelayBeforeHint = 3f;

		[SerializeField]
		private float m_tutorialDelayAfterHint = 1.5f;
#pragma warning restore CS0414

		[SerializeField]
		private GameData m_gameData;

		[SerializeField]
		private GUIStyle m_buttonStyle;

		[SerializeField]
		private float m_previewSpeed;

		[SerializeField]
		private float m_previewTime;

		[SerializeField]
		private bool m_previewDragging;

		[SerializeField]
		private Vector2 m_previewLastMousePos;

		[SerializeField]
		private GameObject m_tutorialBookPagePrefab;

		[SerializeField]
		private TextAsset m_prebuiltContraption;

		[SerializeField]
		private TextAsset m_oneStarContraption;

		[SerializeField]
		private List<TextAsset> m_threeStarContraption = new List<TextAsset>();

		[SerializeField]
		private List<PartCount> m_partsToUnlockOnCompletion = new List<PartCount>();

		[SerializeField]
		private bool m_showOnlyEngineButton;

		[SerializeField]
		private bool m_disablePigCollisions;

		[SerializeField]
		private List<PartCount> m_extraPartsForSecondStar = new List<PartCount>();

		[SerializeField]
		private bool m_sandbox;

		[SerializeField]
		private bool m_raceLevel;

		[SerializeField]
		private bool m_collectPartBoxesSandbox;

		[SerializeField]
		private bool m_darkLevel;

		[SerializeField]
		private bool m_autoBuildUnlocked;

		[FormerlySerializedAs("m_CollectedDessertsCount")]
		[SerializeField]
		private int m_collectedDessertsCount;

		[FormerlySerializedAs("m_DessertsCount")]
		[LevelDataName("m_DessertsCount")]
		[SerializeField]
		private int m_dessertsCount = -1;

		[FormerlySerializedAs("animationTimerOverride")]
		[SerializeField]
		private float m_animationTimerOverride = 0.03f;

		[FormerlySerializedAs("mechanicAnimationTimerOverride")]
		[SerializeField]
		private float m_mechanicAnimationTimerOverride = 0.2f;



		private bool m_levelStartAdDidPause;

		private bool m_requireConnectedContraption;

		private GameState m_gameState;

		private GameState m_stateBeforeTutorial;

		private List<BasePart.PartType> m_partsInGoal = new List<BasePart.PartType>();

		private int m_starCollected;

		private float m_completionTime;

		private bool m_completedLevel;

		private ConstructionUI m_constructionUI;

		private bool m_timeStarted;

		private AudioManager m_audioManager;

		private LightManager m_lightManager;

		private int m_gridHeight;

		private int m_gridWidth;

		private int m_gridXmin;

		private int m_gridXmax;

		private Vector3 m_previewCenter;

		private float m_lastTimePlayedCollisionSound;

		private InGameGUI m_inGameGui;

		private List<Challenge> m_challenges = new List<Challenge>();

		private float m_timeLimit;

		private List<float> m_timeLimits = new List<float>();

		private bool m_useSecondStarParts;

		private float m_autoBuildTimer;

		private float m_mechanicDustTimer;

		private int m_autoBuildIndex;

		private int m_autoBuildPhase;

		private float m_partShowTimer;

		private int m_unlockedPartIndex = -1;

		private List<ConstructionUI.PartDesc> m_unlockedParts;

		private GameObject m_unlockedPartBackground;

		private ContraptionDataset m_autoBuildData;

		private ConstructionUI.PartDesc m_autoBuildPart;

		private GameObject m_dragIcon;

		private bool m_useBlueprint;

		private bool m_useSuperBlueprint;

		private List<GameObject> m_dynamicObjects = new List<GameObject>();

		private List<GameObject> m_temporaryDynamicObjects = new List<GameObject>();

		private List<GameObject> m_dynamicObjectClones = new List<GameObject>();

		private Dictionary<string, string> m_usedDessertPlaces = new Dictionary<string, string>();

		private Vector3 m_levelStart;

		private bool m_hasIceGround;

		private GameObject m_ambientSource;

		private bool m_fastBuilding;

		private bool m_firstTime = true;

		private GameMode m_gameMode;

		[SerializeField]
		private bool m_toolboxOpenUponShopActivation;

		[Serializable]
		public class CameraLimits
		{
			[FormerlySerializedAs("topLeft")]
			[LevelDataName("topLeft")]
			public Vector2 TopLeft;

			[FormerlySerializedAs("size")]
			[LevelDataName("size")]
			public Vector2 Size;
		}

		[Serializable]
		public class ScoreLimits
		{
			[FormerlySerializedAs("silverScore")]
			public int SilverScore;

			[FormerlySerializedAs("goldScore")]
			public int GoldScore;
		}

		[Serializable]
		public class PartCount
		{
			[FormerlySerializedAs("type")]
			[LevelDataName("type")]
			public BasePart.PartType PartType;

			[FormerlySerializedAs("count")]
			[LevelDataName("count")]
			public int Count;
		}

		public enum GameState
		{
			Undefined,
			Building,
			Preview,
			PreviewMoving,
			PreviewWhileBuilding,
			PreviewWhileRunning,
			Running,
			Continue,
			Completed,
			PausedWhileRunning,
			PausedWhileBuilding,
			IngamePurchase,
			AutoBuilding,
			TutorialBook,
			ShowingUnlockedParts,
			Purchasing,
			Snapshot,
			MechanicInfoScreen,
			MechanicGiftScreen,
			SuperAutoBuilding,
			CustomizingPart,
			LootCrateOpening,
			CakeRaceExploding,
			CakeRaceCompleted
		}

		private struct DessertPlacePair
		{
			public GameObject Dessert;

			public Transform Place;
		}
	}
}
