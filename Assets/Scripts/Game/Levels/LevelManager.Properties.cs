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
	public sealed partial class LevelManager
	{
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
				return !m_sandbox && GetPartTypeCount(PartIds.Egg) > 0;
			}
		}

		public bool PumpkinRequired
		{
			get
			{
				return !m_sandbox && GetPartTypeCount(PartIds.Pumpkin) > 0;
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

		public List<ResourceId> PartsInGoal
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
	}
}
