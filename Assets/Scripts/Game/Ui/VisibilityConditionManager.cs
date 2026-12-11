using System;
using RiseAndSwine.CakeRace;
using RiseAndSwine.Core;
using RiseAndSwine.Levels;
using RiseAndSwine.Online;
using RiseAndSwine.Rewards;
using RiseAndSwine.Saves;
using RiseAndSwine.Store;
using UnityEngine.SceneManagement;

namespace RiseAndSwine.Ui
{
	public class VisibilityConditionManager : Singleton<VisibilityConditionManager>
	{
		// December, the month the calendar-year conditions check for.
		private const int December = 12;

		private void Awake()
		{
			SetAsPersistant();
			conditionCount = Enum.GetNames(typeof(VisibilityCondition.Condition)).Length;
			previousConditions = new bool[conditionCount];
			InitializeConditions();
			InitializeEvents();
			SceneManager.sceneLoaded += OnSceneLoaded;
		}

		private void OnDestroy()
		{
			SceneManager.sceneLoaded -= OnSceneLoaded;
		}

		private void Update()
		{
			for (int i = 1; i < conditionCount; i++)
			{
				if (events[i] != null)
				{
					if (previousConditions[i] != check[i]())
					{
						previousConditions[i] = !previousConditions[i];
						events[i]((VisibilityCondition.Condition)i, previousConditions[i]);
					}
				}
			}
		}

		private void OnSceneLoaded(Scene scene, LoadSceneMode loadSceneMode)
		{
			if (m_levelManager == null)
			{
				m_levelManager = FindAnyObjectByType<LevelManager>();
			}
			InitializeConditions();
		}

		public void SubscribeToConditionChange(ConditionChange onChange, VisibilityCondition.Condition condition)
		{
			if (condition == VisibilityCondition.Condition.None)
			{
				throw new ArgumentException(string.Format("Invalid Condition '{0}'", condition));
			}
			if (m_levelManager == null)
			{
				m_levelManager = FindAnyObjectByType<LevelManager>();
			}
			InitializeConditions();
			ConditionChange[] array = events;
			array[(int)condition] = (ConditionChange)Delegate.Combine(array[(int)condition], onChange);
			previousConditions[(int)condition] = check[(int)condition]();
			onChange(condition, previousConditions[(int)condition]);
		}

		public void UnsubscribeToConditionChange(ConditionChange onChange, VisibilityCondition.Condition condition)
		{
			ConditionChange[] array = events;
			array[(int)condition] = (ConditionChange)Delegate.Remove(array[(int)condition], onChange);
		}

		private void InitializeConditions()
		{
			check = new ConditionCheck[conditionCount];
			string autoBuild = ProgressKeys.AutoBuildAvailable(Singleton<GameManager>.Instance.CurrentSceneName);
			bool chiefPigExploded = GameProgress.GetBool(ProgressKeys.ChiefPigExploded, false, GameProgress.Location.Local, null);
			bool isCheat = Singleton<BuildCustomizationLoader>.Instance.CheatsEnabled;
			bool isDebug = Singleton<BuildCustomizationLoader>.Instance.IsDevelopmentBuild;
			bool lessCheats = Singleton<BuildCustomizationLoader>.Instance.LessCheats;
			bool boughtFoD = GameProgress.GetSandboxUnlocked("S-F");
			check[0] = (() => false);
			check[1] = (() => m_levelManager != null && m_levelManager.ContraptionProto != null && m_levelManager.ContraptionProto.ValidateContraption() && m_levelManager.gameState != LevelManager.GameState.AutoBuilding && m_levelManager.gameState != LevelManager.GameState.SuperAutoBuilding && m_levelManager.gameState != LevelManager.GameState.ShowingUnlockedParts);
			check[2] = (() => m_levelManager != null && m_levelManager.ContraptionRunning != null && m_levelManager.ContraptionRunning.HasEngine && m_levelManager.ContraptionRunning.EnginePoweredPartTypeCount() > 1);
			check[(int)VisibilityCondition.Condition.HasRockets] = (() => true);
			check[(int)VisibilityCondition.Condition.IsPausedWhileRunning] = (() => m_levelManager != null && m_levelManager.gameState == LevelManager.GameState.PausedWhileRunning);
			check[(int)VisibilityCondition.Condition.HasContraption] = (() => m_levelManager != null && m_levelManager.ContraptionProto.DynamicPartCount() > 0);
			check[(int)VisibilityCondition.Condition.QuestModeCanBuild] = (() => false);
			check[(int)VisibilityCondition.Condition.IsPuzzleMode] = (() => true);
			check[(int)VisibilityCondition.Condition.ShowPauseMenuReplayButton] = (() => m_levelManager.gameState == LevelManager.GameState.PausedWhileRunning);
			check[(int)VisibilityCondition.Condition.HasMotorWheels] = (() => true);
			check[(int)VisibilityCondition.Condition.HasFans] = (() => true);
			check[(int)VisibilityCondition.Condition.HasPropellers] = (() => true);
			check[(int)VisibilityCondition.Condition.HasRotors] = (() => true);
			check[(int)VisibilityCondition.Condition.ShowBuyBluePrintButton] = (() => false);
			check[(int)VisibilityCondition.Condition.ShowAutoBuildButton] = (() => m_levelManager != null && m_levelManager.AutoBuildUnlocked && m_levelManager.gameState != LevelManager.GameState.AutoBuilding && m_levelManager.gameState != LevelManager.GameState.SuperAutoBuilding && m_levelManager.gameState != LevelManager.GameState.ShowingUnlockedParts && !GameProgress.GetBool(autoBuild, false, GameProgress.Location.Local, null) && GameProgress.GetBool(ProgressKeys.PermanentBlueprint, false, GameProgress.Location.Local, null));
			check[(int)VisibilityCondition.Condition.ShowTutorialButton] = (() => m_levelManager != null && m_levelManager.TutorialBookPage != null && m_levelManager.gameState != LevelManager.GameState.AutoBuilding && m_levelManager.gameState != LevelManager.GameState.SuperAutoBuilding && m_levelManager.gameState != LevelManager.GameState.ShowingUnlockedParts);
			check[(int)VisibilityCondition.Condition.IsAutoBuilding] = (() => (m_levelManager != null && m_levelManager.gameState == LevelManager.GameState.AutoBuilding) || m_levelManager.gameState == LevelManager.GameState.SuperAutoBuilding);
			check[(int)VisibilityCondition.Condition.CanClearContraption] = (() => m_levelManager != null && m_levelManager.ContraptionProto != null && m_levelManager.ContraptionProto.DynamicPartCount() > 0 && m_levelManager.gameState != LevelManager.GameState.AutoBuilding && m_levelManager.gameState != LevelManager.GameState.SuperAutoBuilding && m_levelManager.gameState != LevelManager.GameState.ShowingUnlockedParts);
			check[(int)VisibilityCondition.Condition.IsNotAutoBuilding] = (() => m_levelManager != null && m_levelManager.gameState != LevelManager.GameState.AutoBuilding && m_levelManager.gameState != LevelManager.GameState.SuperAutoBuilding);
			check[(int)VisibilityCondition.Condition.ShowBuildModeButtons] = (() => m_levelManager != null && m_levelManager.gameState != LevelManager.GameState.AutoBuilding && m_levelManager.gameState != LevelManager.GameState.SuperAutoBuilding && m_levelManager.gameState != LevelManager.GameState.ShowingUnlockedParts);
			check[(int)VisibilityCondition.Condition.ShopAvailable] = (() => true);
			check[(int)VisibilityCondition.Condition.ChiefPigExploded] = (() => chiefPigExploded);
			check[(int)VisibilityCondition.Condition.ShowSuperMechanicSwitch] = (() => m_levelManager != null && GameProgress.GetBool(autoBuild, false, GameProgress.Location.Local, null) && m_levelManager.gameState != LevelManager.GameState.AutoBuilding && m_levelManager.gameState != LevelManager.GameState.SuperAutoBuilding);
			check[(int)VisibilityCondition.Condition.IsSandbox] = (() => m_levelManager != null && m_levelManager.IsSandbox);
			check[(int)VisibilityCondition.Condition.ShowSchematicsButton] = (() => m_levelManager != null && m_levelManager.IsSandbox && m_levelManager.gameState != LevelManager.GameState.AutoBuilding && m_levelManager.gameState != LevelManager.GameState.SuperAutoBuilding && m_levelManager.gameState != LevelManager.GameState.ShowingUnlockedParts);
			// Android only: Game Center is an iOS feature, so conditions 28 and 32 stay false.
			check[(int)VisibilityCondition.Condition.GameCenterAvailable] = (() => false);
			check[(int)VisibilityCondition.Condition.IsFreeVersion] = (() => Singleton<BuildCustomizationLoader>.Instance.IsContentLimited);
			check[(int)VisibilityCondition.Condition.IsHDVersion] = (() => Singleton<BuildCustomizationLoader>.Instance.IsHDVersion);
			check[(int)VisibilityCondition.Condition.IsOdyssey] = (() => Singleton<BuildCustomizationLoader>.Instance.IsOdyssey);
			check[(int)VisibilityCondition.Condition.IsIOS] = (() => false);
			check[(int)VisibilityCondition.Condition.CheatsEnabled] = (() => isCheat);
			check[(int)VisibilityCondition.Condition.IsDebugBuild] = (() => isDebug);
			check[(int)VisibilityCondition.Condition.CollectedFreeShopLootcrate] = (() => FreeLootCrate.FreeShopLootCrateCollected);
			check[(int)VisibilityCondition.Condition.HasNewParts] = CustomizationManager.HasNewParts;
			check[(int)VisibilityCondition.Condition.LessCheats] = (() => lessCheats);
			check[(int)VisibilityCondition.Condition.HasNetwork] = (() => Singleton<NetworkManager>.IsInstantiated() && Singleton<NetworkManager>.Instance.HasNetworkAccess);
			check[(int)VisibilityCondition.Condition.BoughtFieldOfDreams] = (() => boughtFoD);
			check[(int)VisibilityCondition.Condition.DailyChallengeComplete] = (() => Singleton<DailyChallenge>.Instance.HasChallenge && Singleton<DailyChallenge>.Instance.Left == 0);
			check[(int)VisibilityCondition.Condition.IsCakeRaceMode] = (() => m_levelManager != null && m_levelManager.CurrentGameMode is CakeRaceMode);
			check[(int)VisibilityCondition.Condition.IsDecember] = (() => Singleton<TimeManager>.IsInstantiated() && Singleton<TimeManager>.Instance.CurrentTime.Month == December);
		}

		private void InitializeEvents()
		{
			events = new ConditionChange[conditionCount];
			for (int i = 1; i < conditionCount; i++)
			{
				events[i] = null;
			}
		}

		public bool GetState(VisibilityCondition.Condition condition)
		{
			return check[(int)condition]();
		}

		private LevelManager m_levelManager;

		private int conditionCount;

		private bool[] previousConditions;

		private ConditionCheck[] check;

		private ConditionChange[] events;

		private delegate bool ConditionCheck();

		public delegate void ConditionChange(VisibilityCondition.Condition condition, bool state);
	}
}
